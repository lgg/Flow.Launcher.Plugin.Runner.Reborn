using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;
using Wox.Plugin.Runner.Infrastructure;

namespace Wox.Plugin.Runner.Services;

public sealed record DisplayChoice(string Id, string Label);

internal static class WindowPlacementService
{
    private const uint Nearest = 2;
    private const uint Primary = 1;
    private const uint NoActivate = 0x0010, NoZOrder = 0x0004, AsyncWindowPos = 0x4000;
    private const uint GwOwner = 4;
    private const uint SnapshotProcesses = 2;
    private static readonly IntPtr InvalidHandle = new(-1);

    internal sealed record Target(string Device, IntPtr FlowWindow);
    internal sealed record Window(IntPtr Handle, int Pid, long Started, string? Path);
    internal sealed record LaunchSnapshot(Target Target, Dictionary<IntPtr, Window> Before, IntPtr Foreground);

    public static IReadOnlyList<DisplayChoice> Displays() => Forms.Screen.AllScreens
        .Select(s => new DisplayChoice(s.DeviceName, $"{s.DeviceName} — {s.Bounds.Width} × {s.Bounds.Height}{(s.Primary ? " (Primary)" : "")}"))
        .ToList();

    public static Target? Capture(Command command)
    {
        if (command.WindowPlacement == PlacementMode.SystemDefault) return null;
        var flow = GetFlowWindow();
        var handle = command.WindowPlacement switch
        {
            PlacementMode.FlowLauncher when flow != IntPtr.Zero => MonitorFromWindow(flow, Nearest),
            PlacementMode.MouseCursor => MonitorFromPoint(CursorPoint(), Nearest),
            PlacementMode.SpecificMonitor => FindMonitor(command.MonitorDevice),
            _ => MonitorFromPoint(default, Primary)
        };
        if (handle == IntPtr.Zero) handle = MonitorFromPoint(default, Primary);
        return TryInfo(handle, out var info) ? new Target(info.Device, flow) : null;
    }

    private static IntPtr GetFlowWindow()
    {
        var active = GetForegroundWindow();
        GetWindowThreadProcessId(active, out var pid);
        if (pid == Environment.ProcessId) return active;
        var app = Application.Current;
        if (app == null) return IntPtr.Zero;
        // Query actions normally run on the UI thread. Never use another application's foreground monitor.
        IntPtr Find()
        {
            var main = app.MainWindow;
            return main == null ? IntPtr.Zero : new WindowInteropHelper(main).Handle;
        }
        return app.Dispatcher.CheckAccess() ? Find() : app.Dispatcher.Invoke(Find);
    }

    public static LaunchSnapshot BeforeLaunch(Target target) =>
        new(target, SnapshotWindows().ToDictionary(w => w.Handle), GetForegroundWindow());

    public static async Task PlaceAsync(LaunchSnapshot snapshot, Process? launched, string executable,
        bool moveExisting, Action<string> diagnostic)
    {
        try
        {
            int root = launched?.Id ?? 0;
            long rootStart = launched == null ? 0 : Started(launched);
            string? expected = ExpectedWindowExecutable(executable);
            if (root == 0 && expected == null)
            { diagnostic("Window placement unavailable for this shell launch."); return; }
            var seenChildren = new Dictionary<int, long>();
            var timer = Stopwatch.StartNew();
            Window? candidate = null;
            IntPtr previous = IntPtr.Zero;
            int stable = 0;
            while (timer.Elapsed < TimeSpan.FromSeconds(8))
            {
                await Task.Delay(150).ConfigureAwait(false);
                var parents = ProcessParents();
                if (root != 0 && rootStart != 0)
                {
                    foreach (var child in parents.Keys)
                    {
                        if (child == root || seenChildren.ContainsKey(child)) continue;
                        if (!DescendsFrom(child, root, parents)) continue;
                        try
                        {
                            using var p = Process.GetProcessById(child);
                            long start = Started(p);
                            if (start >= rootStart) seenChildren[child] = start;
                        }
                        catch (ArgumentException) { }
                    }
                }
                var foreground = GetForegroundWindow();
                var eligible = SnapshotWindows().Where(w =>
                {
                    if (w.Handle == snapshot.Target.FlowWindow || w.Pid == Environment.ProcessId) return false;
                    bool isNew = !snapshot.Before.TryGetValue(w.Handle, out var old) || old.Pid != w.Pid || old.Started != w.Started;
                    bool sameProcess = w.Pid == root && rootStart != 0 && w.Started == rootStart;
                    bool child = seenChildren.TryGetValue(w.Pid, out var time) && time == w.Started;
                    bool exact = expected != null && MatchesExecutable(w.Path, expected);
                    // Shell/broker handoffs must have exact executable identity; an existing window
                    // is eligible only when the launch actually activated it.
                    if (isNew) return sameProcess || child || (exact && w.Handle == foreground);
                    return moveExisting && w.Handle == foreground && foreground != snapshot.Foreground && (sameProcess || exact);
                }).ToArray();
                candidate = eligible.Length == 1 ? eligible[0] :
                    eligible.FirstOrDefault(w => w.Handle == foreground);
                if (candidate == null) { previous = IntPtr.Zero; stable = 0; continue; }
                stable = candidate.Handle == previous ? stable + 1 : 1;
                previous = candidate.Handle;
                if (stable >= 2)
                {
                    if (!TryMove(candidate, snapshot.Target.Device))
                        diagnostic("Could not move the target window (access denied, disconnected display or unsupported window).");
                    return;
                }
            }
            diagnostic("No safely identifiable target window appeared within eight seconds.");
        }
        catch (Exception ex) { diagnostic("Window placement failed: " + ex.Message); }
        finally { launched?.Dispose(); }
    }

    private static string? ExpectedWindowExecutable(string path)
    {
        if (ExecutablePathResolver.IsUrl(path)) return null;
        var name = Path.GetFileName(path);
        if (name.Equals("wt.exe", StringComparison.OrdinalIgnoreCase)) return "terminal-package";
        if (name.Equals("taskmgr.exe", StringComparison.OrdinalIgnoreCase)) return Path.Combine(Environment.SystemDirectory, "Taskmgr.exe");
        return Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    private static bool MatchesExecutable(string? actual, string expected)
    {
        if (string.IsNullOrEmpty(actual)) return false;
        if (expected == "terminal-package")
        {
            if (!Path.GetFileName(actual).Equals("WindowsTerminal.exe", StringComparison.OrdinalIgnoreCase)) return false;
            var parent = Path.GetDirectoryName(actual) ?? "";
            var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + "\\";
            return parent.StartsWith(packages + "Microsoft.WindowsTerminal_", StringComparison.OrdinalIgnoreCase) ||
                   parent.StartsWith(packages + "Microsoft.WindowsTerminalPreview_", StringComparison.OrdinalIgnoreCase);
        }
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static long Started(Process p)
    { try { return p.StartTime.ToUniversalTime().Ticks; } catch { return 0; } }

    private static IEnumerable<Window> SnapshotWindows()
    {
        var result = new List<Window>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GwOwner) != IntPtr.Zero || !GetWindowRect(hwnd, out var rect)
                || rect.Right <= rect.Left || rect.Bottom <= rect.Top) return true;
            if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            try
            {
                using var p = Process.GetProcessById((int)pid);
                string? path = null;
                try { path = p.MainModule?.FileName; } catch { }
                long started = Started(p);
                if (started != 0) result.Add(new Window(hwnd, (int)pid, started, path));
            }
            catch (ArgumentException) { }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static Dictionary<int, int> ProcessParents()
    {
        var result = new Dictionary<int, int>();
        var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);
        if (snapshot == InvalidHandle) return result;
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            if (Process32First(snapshot, ref entry))
                do { result[(int)entry.ProcessId] = (int)entry.ParentId; } while (Process32Next(snapshot, ref entry));
        }
        finally { CloseHandle(snapshot); }
        return result;
    }

    private static bool DescendsFrom(int pid, int root, Dictionary<int, int> parents)
    {
        var visited = new HashSet<int>();
        while (parents.TryGetValue(pid, out int parent) && parent != 0 && visited.Add(pid))
        { if (parent == root) return true; pid = parent; }
        return false;
    }

    private static bool TryMove(Window candidate, string device)
    {
        var previousContext = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            GetWindowThreadProcessId(candidate.Handle, out var pid);
            if (pid != candidate.Pid) return false;
            using var process = Process.GetProcessById(candidate.Pid);
            if (Started(process) != candidate.Started) return false;
            IntPtr target = FindMonitor(device);
            if (target == IntPtr.Zero) target = MonitorFromPoint(default, Primary);
            IntPtr source = MonitorFromWindow(candidate.Handle, Nearest);
            if (target == source) return true;
            if (!TryInfo(source, out var a) || !TryInfo(target, out var b)) return false;
            var placement = new Placement { Length = Marshal.SizeOf<Placement>() };
            if (!GetWindowPlacement(candidate.Handle, ref placement)) return false;
            bool normal = placement.ShowCmd == 1;
            Rect old;
            if (normal)
            {
                if (!GetWindowRect(candidate.Handle, out old)) return false;
            }
            else
            {
                old = placement.Normal;
                // WINDOWPLACEMENT uses workspace coordinates for ordinary top-level windows.
                int dx = a.Work.Left - a.Bounds.Left, dy = a.Work.Top - a.Bounds.Top;
                old.Left += dx; old.Right += dx; old.Top += dy; old.Bottom += dy;
            }
            int width = Math.Min(old.Right - old.Left, b.Work.Right - b.Work.Left);
            int height = Math.Min(old.Bottom - old.Top, b.Work.Bottom - b.Work.Top);
            if (width <= 0 || height <= 0) return false;
            int x = Math.Clamp(b.Work.Left + old.Left - a.Work.Left, b.Work.Left, b.Work.Right - width);
            int y = Math.Clamp(b.Work.Top + old.Top - a.Work.Top, b.Work.Top, b.Work.Bottom - height);
            if (normal) return SetWindowPos(candidate.Handle, IntPtr.Zero, x, y, width, height, NoActivate | NoZOrder | AsyncWindowPos);
            int tx = b.Work.Left - b.Bounds.Left, ty = b.Work.Top - b.Bounds.Top;
            placement.Normal = new Rect { Left = x - tx, Top = y - ty, Right = x + width - tx, Bottom = y + height - ty };
            placement.Flags |= 4; // WPF_ASYNCWINDOWPLACEMENT: avoid hanging on a foreign UI thread
            return SetWindowPlacement(candidate.Handle, ref placement);
        }
        finally { if (previousContext != IntPtr.Zero) SetThreadDpiAwarenessContext(previousContext); }
    }

    private static Point CursorPoint() { GetCursorPos(out var p); return p; }
    private static IntPtr FindMonitor(string? device)
    {
        IntPtr found = IntPtr.Zero;
        if (string.IsNullOrWhiteSpace(device)) return found;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            if (!TryInfo(h, out var info) || !string.Equals(info.Device, device, StringComparison.OrdinalIgnoreCase)) return true;
            found = h; return false;
        }, IntPtr.Zero);
        return found;
    }

    private static bool TryInfo(IntPtr handle, out MonitorInfo info)
    { info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" }; return handle != IntPtr.Zero && GetMonitorInfo(handle, ref info); }

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Placement { public int Length, Flags, ShowCmd; public Point Min, Max; public Rect Normal; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct MonitorInfo
    { public int Size; public Rect Bounds, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId; public IntPtr Heap; public uint ModuleId, Threads, ParentId;
        public int Priority; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
    }
    private delegate bool EnumWindowProc(IntPtr hwnd, IntPtr data);
    private delegate bool EnumMonitorProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowProc proc, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, EnumMonitorProc proc, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32First(IntPtr handle, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32Next(IntPtr handle, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
