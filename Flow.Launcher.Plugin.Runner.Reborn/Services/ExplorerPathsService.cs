using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Flow.Launcher.Plugin.Runner.Reborn;

internal static class ExplorerPathsService
{
    private static readonly DiscoveryCoordinator Discovery = new();

    // Shell.Application is COM-based and may stall when Explorer is unresponsive.
    // Share one healthy STA worker; allow one replacement for a stuck worker.
    public static Task<string?> GetForemostPathAsync() =>
        Discovery.GetAsync(GetOpenExplorerPaths,TimeSpan.FromSeconds(2));

    internal sealed class DiscoveryCoordinator
    {
        private readonly object _gate = new();
        private Task<string?>? _discovery;
        private readonly List<Task<string?>> _workers=new();
        private readonly Func<long> _clock;
        private long _started;
        internal DiscoveryCoordinator(Func<long>? clock=null) => _clock=clock??(()=>Environment.TickCount64);
        internal const long RecoveryDelayMs=10000;

        internal async Task<string?> GetAsync(Func<List<string>> discover,TimeSpan timeout,Action<Thread>? startThread=null)
        {
            Task<string?> discovery;
            lock (_gate)
            {
                _workers.RemoveAll(task=>task.IsCompleted);
                if (_discovery == null || _discovery.IsCompleted || _clock()-_started>=RecoveryDelayMs)
                {
                    if(_workers.Count>=2)return null;
                    var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var thread = new Thread(() =>
                    {
                        try { completion.TrySetResult(discover().FirstOrDefault()); }
                        catch (Exception) { completion.TrySetResult(null); }
                    }) { IsBackground = true, Name = "Runner Reborn Explorer discovery" };
                    thread.SetApartmentState(ApartmentState.STA);
                    _discovery = completion.Task;
                    _workers.Add(_discovery);
                    _started=_clock();
                    try
                    {
                        if (startThread==null) thread.Start();
                        else startThread(thread);
                    }
                    catch (Exception) { completion.TrySetResult(null); }
                }
                discovery = _discovery;
            }
            try { return await discovery.WaitAsync(timeout).ConfigureAwait(false); }
            catch (TimeoutException) { return null; }
        }
    }

    private static object? CreateShell() => CreateShellCore(Type.GetTypeFromProgID,Activator.CreateInstance);

    internal static object? CreateShellCore(Func<string,Type?> find,Func<Type,object?> activate)
    {
        var type=find("Shell.Application");
        return type==null ? null : activate(type);
    }

    private static List<string> GetOpenExplorerPaths() =>
        DiscoverPaths(CreateShell,OrderNativePaths);

    internal static List<string> OrderNativePaths(IReadOnlyDictionary<IntPtr,string> paths) =>
        OrderPaths(paths,callback=>EnumWindows((hwnd,_)=>callback(hwnd),IntPtr.Zero),
            IsEligibleExplorerWindow,IsIconic);

    // The injected boundary represents COM activation and Z-order enumeration,
    // not an alternative implementation of the Explorer filtering algorithm.
    internal static List<string> DiscoverPaths(Func<object?> createShell,
        Func<IReadOnlyDictionary<IntPtr,string>,List<string>> orderPaths,Action<object?>? release=null)
    {
        release ??= Release;
        object? shell = null, collection = null;
        var paths = new Dictionary<IntPtr, string>();
        try
        {
            shell = createShell();
            if (shell == null) return new();
            collection = ((dynamic)shell).Windows();
            if (collection == null) return new();
            dynamic windows = collection;
            int count = windows.Count;
            // A corrupted automation collection must not monopolize the
            // single discovery worker with billions of nonexistent items.
            if (count<0 || count>10000) return new();
            for (int i = 0; i < count; i++)
            {
                object? item = null;
                try
                {
                    item = windows.Item(i);
                    if (item == null) continue;
                    dynamic window = item;
                    string? fullName=(string?)window.FullName;
                    if (string.IsNullOrWhiteSpace(fullName) || fullName.IndexOf('\0')>=0 ||
                        !string.Equals(Path.GetFileName(fullName),"explorer.exe",StringComparison.OrdinalIgnoreCase))
                        continue;
                    string? location=(string?)window.LocationURL;
                    if (string.IsNullOrWhiteSpace(location) || location.IndexOf('\0')>=0) continue;
                    if (Uri.TryCreate(location,UriKind.Absolute,out var uri) && uri.IsFile)
                    {
                        // Reject a decoded NUL before ranking. Otherwise a malformed
                        // foreground Shell entry masks a usable Explorer window.
                        string path=uri.LocalPath;
                        if (path.IndexOf('\0')>=0 || !Path.IsPathFullyQualified(path)) continue;
                        // Automation HWND is an integral SHANDLE_PTR. A
                        // coercion from bool, float, or arbitrary text could
                        // turn malformed input into another window's handle.
                        object? rawHandle=window.HWND;
                        if (rawHandle is not (int or uint or long or ulong or short or ushort)) continue;
                        var handle=new IntPtr(Convert.ToInt64(rawHandle));
                        if (handle!=IntPtr.Zero && handle!=new IntPtr(-1)) paths.TryAdd(handle,path);
                    }
                }
                catch (COMException) { }
                catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
                catch (InvalidCastException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                finally { release(item); }
            }
        }
        catch (COMException) { }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        catch (InvalidCastException) { }
        catch (FormatException) { }
        catch (OverflowException) { }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        finally { release(collection); release(shell); }
        return paths.Count==0 ? new() : orderPaths(paths);
    }

    internal static List<string> OrderPaths(IReadOnlyDictionary<IntPtr,string> paths,
        Func<Func<IntPtr,bool>,bool> enumerate,Func<IntPtr,bool> eligible,Func<IntPtr,bool> isIconic)
    {
        var ordered=new List<(string Path,bool Minimized)>();
        var seen=new HashSet<IntPtr>();
        bool complete=enumerate(hwnd =>
        {
            if (hwnd!=IntPtr.Zero && hwnd!=new IntPtr(-1) && seen.Add(hwnd) &&
                paths.TryGetValue(hwnd,out var path) && eligible(hwnd))
                ordered.Add((path,isIconic(hwnd)));
            return true;
        });
        // An incomplete enumeration cannot establish Z order. Do not select
        // arbitrary COM entries that Windows did not enumerate.
        return complete ? RankPaths(ordered) : new();
    }

    internal static List<string> RankPaths(IEnumerable<(string Path,bool Minimized)> windows)
    {
        // OrderBy is stable: preserve native Z order within each state.
        return windows.OrderBy(window=>window.Minimized).Select(window=>window.Path)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Do not probe every open folder with Directory.Exists. An unrelated offline
    // network window could stall the entire COM discovery before ranking.
    // The chosen working directory is checked by the launch worker.
    internal static bool IsEligibleExplorerWindow(IntPtr hwnd) =>
        IsEligibleExplorerWindowCore(hwnd,IsWindowVisible,h=>
        {
            int status=DwmGetWindowAttribute(h,14,out int cloaked,sizeof(int));
            return (status,cloaked);
        });

    internal static bool IsEligibleExplorerWindowCore(IntPtr hwnd,Func<IntPtr,bool> visible,
        Func<IntPtr,(int Status,int Cloaked)> cloak)
    {
        if (hwnd==IntPtr.Zero || hwnd==new IntPtr(-1) || !visible(hwnd)) return false;
        var (status,cloaked)=cloak(hwnd);
        return status!=0 || cloaked==0;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);

    private static void Release(object? value) => ReleaseCore(value,Marshal.IsComObject,v=>Marshal.ReleaseComObject(v));

    internal static void ReleaseCore(object? value,Func<object,bool> isCom,Action<object> release)
    {
        // An already disconnected automation object must not prevent release
        // of the other acquired objects or discard a valid Explorer result.
        try { if (value!=null && isCom(value)) release(value); }
        catch (InvalidComObjectException) { }
        catch (COMException) { }
        catch (ArgumentException) { }
    }

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr data);
}
