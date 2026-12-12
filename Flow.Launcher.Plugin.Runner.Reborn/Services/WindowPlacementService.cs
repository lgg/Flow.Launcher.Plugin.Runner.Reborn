using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Threading;
using System.Text;
using Microsoft.Win32.SafeHandles;
#if !PLACEMENT_HELPER
using System.Windows;
using System.Windows.Interop;
#endif
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

public sealed record DisplayChoice(string Id, string Label);

internal static class WindowPlacementService
{
    private const uint Nearest = 2;
    private const uint Primary = 1;
    private const uint NoActivate = 0x0010, NoZOrder = 0x0004, AsyncWindowPos = 0x4000;
    private const uint GwOwner = 4;
    private const uint SnapshotProcesses = 2;
    private static readonly ProcessOperations NativeProcess = new();
    private static readonly IntPtr InvalidHandle = new(-1);

    internal sealed record Target(string Device, IntPtr FlowWindow);
    internal sealed record Window(IntPtr Handle, int Pid, long Started, string? Path, string? ClassName = null, string? PackageFamily = null);
    internal enum MatchEvidence { None, ExistingActivation, NewActivation, NewDescendant, NewRoot }
    internal sealed record LaunchSnapshot(Target Target, Dictionary<IntPtr, Window> Before, IntPtr Foreground, long CapturedAt = 0);

    #if !PLACEMENT_HELPER
    public static IReadOnlyList<DisplayChoice> Displays() =>
        EnumerateDisplays(callback=>EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(monitor,_,_,_)=>callback(monitor),IntPtr.Zero),
            TryInfo,DisplayDescription,DisplayId,SetThreadDpiAwarenessContext);

    internal static IReadOnlyList<DisplayChoice> EnumerateDisplays(Func<Func<IntPtr,bool>,bool> enumerate,
        ReadMonitorInfo read,Func<string,string?> describe,Func<string,string> identify,Func<IntPtr,IntPtr> setDpi)
    {
        var result = new List<DisplayChoice>();
        var handles=new HashSet<IntPtr>();
        var context = setDpi(new IntPtr(-4));
        try
        {
            bool incompleteInfo=false;
            bool complete=enumerate(monitor =>
            {
                if (monitor==IntPtr.Zero || monitor==InvalidHandle) { incompleteInfo=true; return true; }
                if (!handles.Add(monitor)) return true;
                if (!read(monitor,out var info) || !IsMonitorIdentifier(info.Device) ||
                    info.Bounds.Right<=info.Bounds.Left || info.Bounds.Bottom<=info.Bounds.Top)
                { incompleteInfo=true; return true; }
                var display = describe(info.Device);
                string name = info.Device.StartsWith(@"\\.\",StringComparison.Ordinal) ? info.Device[4..] : info.Device;
                string description = string.IsNullOrWhiteSpace(display) ? "" : $" — {display}";
                var id=identify(info.Device);
                result.Add(new DisplayChoice(IsMonitorIdentifier(id)?id:info.Device,
                    $"{name}{description} · {(long)info.Bounds.Right-info.Bounds.Left} × {(long)info.Bounds.Bottom-info.Bounds.Top}{((info.Flags & 1)!=0 ? " (Primary)" : "")}"));
                return true;
            });
            if (!complete || incompleteInfo) throw new InvalidOperationException("Windows did not complete monitor enumeration or provide all monitor details.");
        }
        finally { if (context != IntPtr.Zero) setDpi(context); }
        return result.OrderBy(d=>d.Label,StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static Target? Capture(Command command)
    {
        if (command.WindowPlacement==PlacementMode.FlowLauncher)
        {
            // An invocation target is ephemeral, not a saved display preference.
            // Use the exact GDI device name so a duplicated/ambiguous interface
            // identifier cannot redirect the launch to the first display.
            // If Flow cannot be identified, use cursor as a best-effort fallback,
            // not an unconditional primary-monitor default.
            return CaptureCore(command,GetFlowWindow,hwnd=>MonitorFromWindow(hwnd,0),CursorMonitor,
                FindMonitor,CursorMonitor,TryInfo,device=>device,SetThreadDpiAwarenessContext);
        }
        return CaptureCore(command,GetFlowWindow,hwnd=>MonitorFromWindow(hwnd,Nearest),CursorMonitor,
            FindMonitor,()=>MonitorFromPoint(default,Primary),TryInfo,DisplayId,SetThreadDpiAwarenessContext);
    }

    // Reuse a single immutable adapter set across queries. Explicit delegate
    // construction avoids the compiler's lazy method-group cache check on
    // every capture; the actual native observations remain per invocation.
    private static readonly Func<IntPtr> VisibleFlowWindowReader = new Func<IntPtr>(GetFlowWindow);

    internal static Target? CaptureVisibleFlowTarget() =>
        CaptureVisibleFlowTargetCore(VisibleFlowWindowReader,IsWindowVisible,GetForegroundWindow,
            hwnd=>MonitorFromWindow(hwnd,0),TryInfo,SetThreadDpiAwarenessContext);

    internal static Target? CaptureVisibleFlowTargetCore(Func<IntPtr> flowWindow,Func<IntPtr,bool> visible,
        Func<IntPtr> foreground,Func<IntPtr,IntPtr> fromWindow,ReadMonitorInfo read,Func<IntPtr,IntPtr> setDpi)
    {
        var handle=flowWindow();
        if (!MonitorSelection.IsValidHandle(handle) || !visible(handle) || foreground()!=handle) return null;
        return CaptureCore(new Command{WindowPlacement=PlacementMode.FlowLauncher},()=>handle,fromWindow,
            ()=>IntPtr.Zero,_=>IntPtr.Zero,()=>IntPtr.Zero,read,device=>device,setDpi);
    }

    internal static Target? CaptureCore(Command command,Func<IntPtr> flowWindow,Func<IntPtr,IntPtr> fromWindow,
        Func<IntPtr> cursor,Func<string?,IntPtr> find,Func<IntPtr> primary,
        ReadMonitorInfo read,Func<string,string> identify,Func<IntPtr,IntPtr> setDpi)
    {
        if (!Enum.IsDefined(command.WindowPlacement) || command.WindowPlacement == PlacementMode.SystemDefault) return null;
        var flow = command.WindowPlacement == PlacementMode.FlowLauncher
            ? MonitorSelection.NormalizeHandle(flowWindow()) : IntPtr.Zero;
        var previousContext=setDpi(new IntPtr(-4));
        try
        {
            var handle=MonitorSelection.Choose(command.WindowPlacement,flow,command.MonitorDevice,
                fromWindow,cursor,find,primary);
            // Choose normalizes both native failure sentinels to zero.
            if (handle==IntPtr.Zero || !read(handle,out var info) || !IsMonitorIdentifier(info.Device)) return null;
            var id=identify(info.Device);
            return new Target(IsMonitorIdentifier(id)?id:info.Device,flow);
        }
        finally { if (previousContext!=IntPtr.Zero) setDpi(previousContext); }
    }

    internal static IntPtr GetFlowWindow()
    {
        var app = Application.Current;
        if (app == null) return IntPtr.Zero;
        // Query actions normally run on the UI thread. Never use another application's foreground monitor.
        // An unavailable or shutting-down host must fall back, not hang the launch worker.
        return GetFlowWindowCore(app.Dispatcher,()=>app.Windows.OfType<System.Windows.Window>());
    }

    // Use the real WPF dispatcher/interop adapters with a supplied window
    // collection. This avoids creating a process-global Application in tests.
    internal static IntPtr GetFlowWindowCore(System.Windows.Threading.Dispatcher dispatcher,
        Func<IEnumerable<System.Windows.Window>> windows) =>
        ResolveFlowWindow(
            ()=>FindFlowWindow(windows(),window=>window.GetType().FullName,
                window=>new WindowInteropHelper(window).Handle),
            dispatcher.CheckAccess,
            find=>dispatcher.Invoke(find,System.Windows.Threading.DispatcherPriority.Send,
                CancellationToken.None,TimeSpan.FromSeconds(2)),
            ()=>dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished);

    internal static IntPtr FindFlowWindow<T>(IEnumerable<T> windows,Func<T,string?> typeName,
        Func<T,IntPtr> getHandle)
    {
        foreach (var window in windows)
            if (string.Equals(typeName(window),"Flow.Launcher.MainWindow",StringComparison.Ordinal))
            {
                var handle=getHandle(window);
                if (MonitorSelection.IsValidHandle(handle)) return handle;
            }
        return IntPtr.Zero;
    }

    internal static IntPtr ResolveFlowWindow(Func<IntPtr> find,Func<bool> checkAccess,
        Func<Func<IntPtr>,IntPtr> dispatch,Func<bool> shuttingDown)
    {
        if (shuttingDown()) return IntPtr.Zero;
        try { return checkAccess() ? find() : dispatch(()=>shuttingDown()?IntPtr.Zero:find()); }
        catch (TimeoutException) { return IntPtr.Zero; }
        catch (OperationCanceledException) { return IntPtr.Zero; }
        catch (InvalidOperationException) { return IntPtr.Zero; }
    }

    #endif

    public static LaunchSnapshot BeforeLaunch(Target target)
    {
        var foreground = GetForegroundWindow();
        var before = SnapshotWindows(includeHidden: true).ToDictionary(w => w.Handle);
        return new(target, before, foreground, DateTime.UtcNow.Ticks);
    }

    internal sealed class PlacementOperations
    {
        internal Func<Process?,(int Pid,long Started)> Root {get;init;} =
            p=>(p?.Id ?? 0,p==null ? 0 : Started(p));
        internal Func<Dictionary<int,int>?> Parents {get;init;} = ProcessParents;
        internal Func<int,long> CreationTime {get;init;} = ReadCreationTime;
        internal Func<IntPtr> Foreground {get;init;} = GetForegroundWindow;
        internal Func<Process?,bool> HasExited {get;init;} = ProcessHasExited;
        internal Func<IEnumerable<Window>> Windows {get;init;} = ()=>SnapshotWindows();
        internal Func<Window,string,bool> Move {get;init;} = TryMove;
        internal Func<Window,string,CancellationToken,Task<bool>> Confirm {get;init;} = ConfirmMonitorAsync;
        internal Func<CancellationToken,Task> Delay {get;init;} = token=>Task.Delay(200,token);
        internal Func<bool>? TimedOut {get;init;}
    }

    public static Task PlaceAsync(LaunchSnapshot snapshot, Process? launched, string executable,
        bool moveExisting, Action<string> diagnostic, PlacementCoordinator.Lease? lease = null) =>
        PlaceCoreAsync(snapshot,launched,executable,moveExisting,diagnostic,new PlacementOperations(),lease);

    internal static Task PlaceGuardedAsync(LaunchSnapshot snapshot,Process? launched,string executable,
        bool moveExisting,Action<string> diagnostic,RemotePlacementGuard guard) =>
        PlaceCoreAsync(snapshot,launched,executable,moveExisting,diagnostic,new PlacementOperations(),null,guard);

    // Tests substitute only observations and native side effects; they use
    // the same correlation, polling, lease and failure-handling code.
    internal static async Task PlaceCoreAsync(LaunchSnapshot snapshot, Process? launched, string executable,
        bool moveExisting, Action<string> diagnostic, PlacementOperations ops, PlacementCoordinator.Lease? lease = null, RemotePlacementGuard? remoteGuard=null)
    {
        using var remoteCancellation=remoteGuard?.WatchCancellation();
        var cancellation = lease?.Token ?? remoteCancellation?.Token ?? CancellationToken.None;
        void Report(string message)
        {
            if (cancellation.IsCancellationRequested || (remoteGuard!=null && !remoteGuard.IsCurrent)) return;
            try { diagnostic(message); } catch (Exception) { /* Notification must not fault the background task. */ }
        }
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if(remoteGuard!=null && !remoteGuard.IsCurrent)return;
            var (root,rootStart)=ops.Root(launched);
            string? expected = ExpectedWindowExecutable(executable);
            // Documents, shortcuts and protocols do not identify their eventual
            // shell handler. Only accept the exact newly started foreground root.
            bool shellAssociation=RequiresExactShellRoot(executable);
            if (root == 0 && expected == null)
            { Report("Window placement unavailable for this shell launch."); return; }
            var seenChildren = new Dictionary<int, long>();
            var timer = Stopwatch.StartNew();
            Window? Observe()
            {
                if(remoteGuard!=null && !remoteGuard.IsCurrent)return null;
                if (!shellAssociation && root != 0 && rootStart != 0 && ops.Parents() is { } parents)
                {
                    var liveStarts=new Dictionary<int,long>();
                    long CurrentStart(int pid)
                    {
                        if (!liveStarts.TryGetValue(pid,out long value))
                            liveStarts[pid]=value=ops.CreationTime(pid);
                        return value;
                    }
                    var knownParents=seenChildren.Keys.ToArray();
                    foreach (var child in parents.Keys)
                    {
                        if (child==root || (!DescendsFrom(child,root,parents) &&
                            !knownParents.Any(known=>DescendsFrom(child,known,parents)))) continue;
                        long start=CurrentStart(child);
                        if (start==0 || start<snapshot.CapturedAt || start<rootStart) continue;
                        if (seenChildren.TryGetValue(child,out var previous) && previous==start) continue;
                        if (IsVerifiedDescendant(child,start,root,rootStart,parents,seenChildren,CurrentStart))
                            seenChildren[child]=start;
                    }
                }
                var foreground = ops.Foreground();
                // Only use loose executable/activation correlation for a real shell/broker
                // hand-off, not while a newly started ordinary root process is still alive.
                bool allowBroker = root == 0 || rootStart == 0 || rootStart < snapshot.CapturedAt ||
                    IsTerminalAlias(executable) || ops.HasExited(launched);
                var ranked = ops.Windows().Where(w => !IsIntermediateConsole(w, executable))
                    .Select(w => (Window: w, Evidence: Evidence(w, snapshot, root, rootStart, seenChildren,
                        expected, foreground, moveExisting,allowBroker,shellAssociation))).Where(m => m.Evidence != MatchEvidence.None).ToArray();
                return SelectBestCandidate(ranked, foreground);

            }
            var candidate = await PlacementPolling.WaitForStableWindowAsync(Observe,
                () => ops.Delay(cancellation), ()=>(remoteGuard!=null && !remoteGuard.IsCurrent) || (ops.TimedOut?.Invoke() ?? timer.Elapsed >= TimeSpan.FromSeconds(8)), 40,cancellation).ConfigureAwait(false);
            if (candidate != null)
            {
                cancellation.ThrowIfCancellationRequested();
                bool moved;
                if (lease != null)
                {
                    if (!lease.TryRun(()=>ops.Move(candidate,snapshot.Target.Device),out moved)) return;
                }
                else if(remoteGuard!=null)
                {
                    if(!remoteGuard.TryRun(()=>ops.Move(candidate,snapshot.Target.Device),out moved))return;
                }
                else moved=ops.Move(candidate,snapshot.Target.Device);
                if (!moved)
                    Report("Could not move the target window (access denied, disconnected display or unsupported window).");
                else if (!await ops.Confirm(candidate,snapshot.Target.Device,cancellation).ConfigureAwait(false))
                    Report("Windows accepted the relocation request, but the application did not remain on the target display.");
                return;
            }
            if(remoteGuard==null || remoteGuard.IsCurrent)Report("No safely identifiable target window appeared within eight seconds.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) { Report("Window placement failed: " + ex.Message); }
        finally
        {
            try { launched?.Dispose(); }
            catch (Exception ex) { Report("Could not release launched process handle: "+ex.Message); }
            finally { lease?.Dispose(); }
        }
    }

    internal static bool IsIntermediateConsole(Window window, string executable) =>
        LaunchOptions.IsBatch(executable) && string.Equals(window.ClassName, "ConsoleWindowClass", StringComparison.Ordinal);

    internal static MatchEvidence Evidence(Window w, LaunchSnapshot snapshot, int root, long rootStart,
        IReadOnlyDictionary<int, long> children, string? expected, IntPtr foreground, bool moveExisting, bool allowBroker = true, bool shellAssociation = false)
    {
        if (!HasValidWindowIdentity(w) || w.Handle==snapshot.Target.FlowWindow ||
            w.Pid==Environment.ProcessId) return MatchEvidence.None;
        // A pre-existing hidden window becoming visible is not a new window. When the old
        // process was inaccessible, do not assume PID/handle reuse based on missing data.
        // A baseline handle without a readable PID is still an observed
        // pre-existing handle; missing data alone cannot prove HWND reuse.
        bool isNew = !snapshot.Before.TryGetValue(w.Handle, out var old) ||
            (old.Pid>0 && (old.Pid != w.Pid ||
                (old.Started>0 && old.Started != w.Started)));
        bool sameProcess = w.Pid == root && rootStart != 0 && w.Started == rootStart;
        bool child = children.TryGetValue(w.Pid, out var time) && time == w.Started;
        bool exact = expected != null && MatchesExecutable(w.Path, expected, w.PackageFamily);
        bool activated = w.Handle == foreground && foreground != snapshot.Foreground;
        if (shellAssociation)
            return isNew && sameProcess && rootStart>=snapshot.CapturedAt && activated
                ? MatchEvidence.NewRoot : MatchEvidence.None;
        if (isNew)
        {
            if (sameProcess && (rootStart >= snapshot.CapturedAt || activated)) return MatchEvidence.NewRoot;
            if (child && w.Started >= snapshot.CapturedAt && (expected == null || exact || activated))
                return MatchEvidence.NewDescendant;
            if (allowBroker && exact && activated) return MatchEvidence.NewActivation;
        }
        else if (moveExisting && ((sameProcess && w.Handle == foreground) || (allowBroker && exact && activated)))
            return MatchEvidence.ExistingActivation;
        return MatchEvidence.None;
    }

    internal static bool IsEligible(Window w, LaunchSnapshot snapshot, int root, long rootStart,
        IReadOnlyDictionary<int, long> children, string? expected, IntPtr foreground, bool moveExisting) =>
        Evidence(w, snapshot, root, rootStart, children, expected, foreground, moveExisting) != MatchEvidence.None;

    internal static Window? SelectBestCandidate((Window Window, MatchEvidence Evidence)[] candidates, IntPtr foreground)
    {
        if (candidates.Length == 0) return null;
        var strongest = candidates.Max(c => c.Evidence);
        if (strongest == MatchEvidence.None) return null;
        return SelectCandidate(candidates.Where(c => c.Evidence == strongest).Select(c => c.Window).ToArray(), foreground);
    }

    internal static Window? SelectCandidate(Window[] eligible, IntPtr foreground) =>
        eligible.Length == 1 ? eligible[0] : eligible.FirstOrDefault(w => w.Handle == foreground);

    internal static bool RequiresExactShellRoot(string path)
    {
        if (ExecutablePathResolver.IsUrl(path)) return true;
        if (LaunchOptions.IsBatch(path)) return false;
        var extension=Path.GetExtension(path);
        return !extension.Equals(".exe",StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".com",StringComparison.OrdinalIgnoreCase);
    }

    internal static string? ExpectedWindowExecutable(string path)
    {
        if (ExecutablePathResolver.IsUrl(path)) return null;
        var name = Path.GetFileName(path);
        var terminal=TerminalAliasFamily(path);
        if (terminal!=null) return terminal;
        if (name.Equals("taskmgr.exe", StringComparison.OrdinalIgnoreCase) && string.Equals(path, Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"), StringComparison.OrdinalIgnoreCase)) return Path.Combine(Environment.SystemDirectory, "Taskmgr.exe");
        return RequiresExactShellRoot(path) || LaunchOptions.IsBatch(path) ? null : path;
    }

    internal static bool MatchesExecutable(string? actual, string expected, string? packageFamily = null)
    {
        if (expected is "terminal-package" or "terminal-stable" or "terminal-preview")
        {
            bool stable=expected!="terminal-preview", preview=expected!="terminal-stable";
            if (!string.IsNullOrEmpty(packageFamily))
            {
                bool accepted=(stable && string.Equals(packageFamily,"Microsoft.WindowsTerminal_8wekyb3d8bbwe",StringComparison.OrdinalIgnoreCase)) ||
                    (preview && string.Equals(packageFamily,"Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe",StringComparison.OrdinalIgnoreCase));
                return accepted && (string.IsNullOrEmpty(actual) || Path.GetFileName(actual).Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase));
            }
            if (string.IsNullOrEmpty(actual)) return false;
            if (!Path.GetFileName(actual).Equals("WindowsTerminal.exe", StringComparison.OrdinalIgnoreCase)) return false;
            return MatchesTerminalInstallPath(actual,stable,preview,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps"));
        }
        return !string.IsNullOrEmpty(actual) && string.Equals(
            ExecutablePathResolver.ExecutableIdentity(actual),ExecutablePathResolver.ExecutableIdentity(expected),StringComparison.OrdinalIgnoreCase);
    }

    // Without a package-family identity, require the direct executable of a
    // properly named Microsoft package in the protected default WindowsApps
    // directory. A mere folder-name prefix could also match a different
    // publisher, a malformed package directory or a nested unrelated binary.
    internal static bool MatchesTerminalInstallPath(string actual,bool stable,bool preview,string packages)
    {
        actual=ExecutablePathResolver.ExecutableIdentity(actual);
        if (!Path.GetFileName(actual).Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase)) return false;
        var parent=Path.GetDirectoryName(actual);
        if (string.IsNullOrEmpty(parent) || !string.Equals(Path.GetDirectoryName(parent),
            Path.TrimEndingDirectorySeparator(packages),StringComparison.OrdinalIgnoreCase)) return false;
        var parts=Path.GetFileName(parent).Split('_');
        if (parts.Length!=5 || !parts[4].Equals("8wekyb3d8bbwe",StringComparison.OrdinalIgnoreCase) ||
            !Version.TryParse(parts[1],out var version) || version.Revision<0 ||
            string.IsNullOrEmpty(parts[2])) return false;
        return (stable && parts[0].Equals("Microsoft.WindowsTerminal",StringComparison.OrdinalIgnoreCase)) ||
               (preview && parts[0].Equals("Microsoft.WindowsTerminalPreview",StringComparison.OrdinalIgnoreCase));
    }

    internal static bool ProcessHasExited(Process? process) => ProcessHasExitedCore(process,p=>p.HasExited);

    internal static bool ProcessHasExitedCore(Process? process,Func<Process,bool> read)
    {
        if (process == null) return true;
        try { return read(process); }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    internal static long Started(Process p) => StartedCore(p,process=>
    {
        bool success=GetProcessTimes(process.SafeHandle,out long created,out _,out _,out _);
        return (success,created);
    });

    internal static long StartedCore(Process p,Func<Process,(bool Success,long Created)> read)
    {
        // Process.Start retains the original process handle even if a broker exits
        // immediately. Never recover the root's identity by reopening its PID.
        try
        {
            var (success,created)=read(p);
            return success ? CreationTicks(created) : 0;
        }
        catch (InvalidOperationException) { return 0; }
        catch (System.ComponentModel.Win32Exception) { return 0; }
    }

    // A missing or malformed FILETIME is not positive process identity.
    // Fail closed rather than treating zero as 1601 or throwing during polling.
    private static long CreationTicks(long created)
    {
        if (created<=0) return 0;
        try { return DateTime.FromFileTimeUtc(created).Ticks; }
        catch (ArgumentOutOfRangeException) { return 0; }
    }

    internal delegate (bool Success,int Error) ReadImageName(IntPtr handle,StringBuilder name,ref int length);
    internal delegate int ReadPackageName(IntPtr handle,ref uint length,StringBuilder? name);

    internal sealed class ProcessOperations
    {
        internal Func<uint,IntPtr> Open {get;init;} = pid=>OpenProcess(0x1000,false,pid);
        internal Action<IntPtr> Close {get;init;} = handle=>CloseHandle(handle);
        internal Func<IntPtr,(bool Success,long Created)> Times {get;init;} = handle=>
        {
            bool success=GetProcessTimes(handle,out long created,out _,out _,out _);
            return (success,created);
        };
        internal ReadImageName ImageName {get;init;} = (IntPtr handle,StringBuilder name,ref int length)=>
        {
            bool success=QueryFullProcessImageName(handle,0,name,ref length);
            return (success,Marshal.GetLastPInvokeError());
        };
        internal ReadPackageName PackageName {get;init;} = GetPackageFamilyName;
    }

    internal static long ReadCreationTime(int pid) => ReadCreationTimeCore(pid,NativeProcess);

    internal static long ReadCreationTimeCore(int pid,ProcessOperations ops)
    {
        if (pid<=0) return 0;
        var handle=ops.Open((uint)pid);
        if (handle==IntPtr.Zero || handle==InvalidHandle) return 0;
        try
        {
            var (success,created)=ops.Times(handle);
            return success ? CreationTicks(created) : 0;
        }
        finally { ops.Close(handle); }
    }

    internal static (long Started, string? Path, string? PackageFamily) ProcessIdentity(uint pid) =>
        ProcessIdentityCore(pid,NativeProcess);

    internal static (long Started,string? Path,string? PackageFamily) ProcessIdentityCore(uint pid,ProcessOperations ops)
    {
        if (pid==0 || pid>int.MaxValue) return default;
        var handle=ops.Open(pid);
        if (handle==IntPtr.Zero || handle==InvalidHandle) return default;
        try
        {
            var (success,created)=ops.Times(handle);
            long started=success ? CreationTicks(created) : 0;
            if (started==0) return default;
            // Avoid allocating a 64 KB buffer per process on every observation.
            var text=new StringBuilder(1024);
            int size=text.Capacity;
            string? path=null;
            var image=ops.ImageName(handle,text,ref size);
            if (image.Success) path=ReadImageResult(text,size,1024);
            else if (image.Error==122)
            {
                text=new StringBuilder(32768);
                size=text.Capacity;
                if (ops.ImageName(handle,text,ref size).Success) path=ReadImageResult(text,size,32768);
            }
            if (path!=null && (string.IsNullOrWhiteSpace(path) || path.IndexOf('\0')>=0 ||
                !Path.IsPathFullyQualified(path))) path=null;
            string? family=null;
            if (path==null || Path.GetFileName(path).Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase))
            {
                uint length=0;
                if (ops.PackageName(handle,ref length,null)==122 && length>0 && length<1024)
                {
                    uint capacity=length;
                    var value=new StringBuilder((int)capacity);
                    if (ops.PackageName(handle,ref length,value)==0)
                    {
                        // GetPackageFamilyName counts the terminating NUL.
                        // A truncated or inconsistent buffer is not identity.
                        var name=value.ToString();
                        if (length>0 && length<=capacity && length==(uint)name.Length+1 &&
                            !string.IsNullOrWhiteSpace(name) && name.IndexOf('\0')<0) family=name;
                    }
                }
            }
            return (started,path,family);
        }
        finally { ops.Close(handle); }
    }

    // QueryFullProcessImageName counts characters excluding its terminator.
    // Do not accept a mismatched reported length as positive executable identity.
    private static string? ReadImageResult(StringBuilder text,int length,int capacity) =>
        length>0 && length<capacity && length==text.Length ? text.ToString() : null;

    // GetWindowLongW returns zero both for a valid empty extended style
    // and for failure. With SetLastError=true, .NET clears and captures the
    // native error for this call. Unknown style must not authorize movement.
    internal static bool AllowsExtendedWindowStyle(int style,int error) =>
        (style!=0 || error==0) && (style&0x08000080)==0; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW

    internal static bool IsMovableWindow(IntPtr hwnd) =>
        IsMovableCore(hwnd,IsWindowVisible,h=>GetWindow(h,GwOwner),
            h=>{int style=GetWindowLong(h,-20);return (style,Marshal.GetLastPInvokeError());},
            GetWindowRect,h=>{int status=DwmGetWindowAttribute(h,14,out int cloaked,sizeof(int));return (status,cloaked);});

    internal static bool IsMovableCore(IntPtr hwnd,Func<IntPtr,bool> visible,Func<IntPtr,IntPtr> owner,
        Func<IntPtr,(int Style,int Error)> readStyle,ReadWindowRect readRect,Func<IntPtr,(int Status,int Cloaked)> readCloak)
    {
        if (hwnd==IntPtr.Zero || hwnd==InvalidHandle || !visible(hwnd) || owner(hwnd)!=IntPtr.Zero) return false;
        var (style,error)=readStyle(hwnd);
        if (!AllowsExtendedWindowStyle(style,error) || !readRect(hwnd,out var rect) ||
            rect.Right<=rect.Left || rect.Bottom<=rect.Top) return false;
        var (status,cloaked)=readCloak(hwnd);
        return status!=0 || cloaked==0;
    }

    private static IEnumerable<Window> SnapshotWindows(bool includeHidden=false) =>
        SnapshotCore(includeHidden,callback=>EnumWindows((hwnd,_)=>callback(hwnd),IntPtr.Zero),
            IsMovableWindow,GetWindowThreadProcessId,ProcessIdentity,ReadClassName);

    internal delegate uint ReadWindowPid(IntPtr hwnd,out uint pid);

    internal static string? ReadClassName(IntPtr hwnd)
    {
        var name=new StringBuilder(256);
        return GetClassName(hwnd,name,name.Capacity)>0 ? name.ToString() : null;
    }

    internal static IReadOnlyList<Window> SnapshotCore(bool includeHidden,
        Func<Func<IntPtr,bool>,bool> enumerate,Func<IntPtr,bool> movable,ReadWindowPid readPid,
        Func<uint,(long Started,string? Path,string? PackageFamily)> readIdentity,Func<IntPtr,string?> readClass)
    {
        var result=new List<Window>();
        var handles=new HashSet<IntPtr>();
        var identities=new Dictionary<uint,(long Started,string? Path,string? PackageFamily)>();
        bool complete=enumerate(hwnd =>
        {
            if (hwnd==IntPtr.Zero || hwnd==InvalidHandle || !handles.Add(hwnd)) return true;
            uint pid=0;
            bool pidVerified=false;
            try
            {
                if (!includeHidden && !movable(hwnd)) return true;
                if (readPid(hwnd,out pid)==0 || pid==0 || pid>int.MaxValue)
                {
                    if (includeHidden) result.Add(new Window(hwnd,0,0,null));
                    return true;
                }
                pidVerified=true;
                if (!identities.TryGetValue(pid,out var identity))
                    identities[pid]=identity=readIdentity(pid);
                if (identity.Started>0 || includeHidden)
                {
                    string? className=readClass(hwnd);
                    // Retain every known baseline handle, but a failed class
                    // lookup must not authorize movement (or hide a console).
                    if (string.IsNullOrEmpty(className) || className.IndexOf('\0')>=0)
                    {
                        if (!includeHidden) return true;
                        className=null;
                    }
                    // A malformed negative timestamp carries no positive
                    // identity, but the baseline must retain the handle/PID.
                    result.Add(new Window(hwnd,(int)pid,Math.Max(0,identity.Started),identity.Path,className,identity.PackageFamily));
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // In the baseline, retain the handle/PID even if detailed identity
                // could not be collected. Never misclassify it as a new window.
                if (includeHidden) result.Add(new Window(hwnd,pidVerified?(int)pid:0,0,null));
            }
            return true;
        });
        if (!complete) throw new InvalidOperationException("Windows did not complete top-level window enumeration.");
        return result;
    }

    internal delegate bool ReadFirstProcess(IntPtr handle,ref ProcessEntry entry);
    internal delegate (bool Success,int Error) ReadNextProcess(IntPtr handle,ref ProcessEntry entry);

    internal static Dictionary<int,int>? ProcessParents() =>
        ProcessParentsCore(()=>CreateToolhelp32Snapshot(SnapshotProcesses,0),Process32First,
            (IntPtr handle,ref ProcessEntry entry)=>
            {
                bool success=Process32Next(handle,ref entry);
                return (success,Marshal.GetLastPInvokeError());
            },handle=>CloseHandle(handle));

    internal static Dictionary<int,int>? ProcessParentsCore(Func<IntPtr> open,ReadFirstProcess first,
        ReadNextProcess next,Action<IntPtr> close)
    {
        const int noMoreFiles=18;
        var result=new Dictionary<int,int>();
        var snapshot=open();
        if (snapshot==InvalidHandle || snapshot==IntPtr.Zero) return null;
        try
        {
            var entry=new ProcessEntry {Size=(uint)Marshal.SizeOf<ProcessEntry>(),FileName=""};
            if (!first(snapshot,ref entry)) return null;
            (bool Success,int Error) status;
            do
            {
                // An invalid or duplicate PID invalidates the snapshot.
                // A partially trusted map could falsely prove that a parent
                // has exited and permit moving an unrelated window.
                if (entry.ProcessId>int.MaxValue || entry.ParentId>int.MaxValue ||
                    !result.TryAdd((int)entry.ProcessId,(int)entry.ParentId)) return null;
                status=next(snapshot,ref entry);
            }
            while (status.Success);
            // An error in the middle of enumeration is not evidence that a
            // missing parent exited. Discard partial snapshots entirely.
            return status.Error==noMoreFiles ? result : null;
        }
        finally { close(snapshot); }
    }

    internal static bool DescendsFrom(int pid, int root, Dictionary<int, int> parents)
    {
        var visited = new HashSet<int>();
        while (parents.TryGetValue(pid, out int parent) && parent != 0 && visited.Add(pid))
        { if (parent == root) return true; pid = parent; }
        return false;
    }

    // Toolhelp's parent PID is historical and can point to an unrelated process
    // after that PID is recycled. Verify creation-time ordering for every live
    // edge; trust an exited intermediary only if previously correlated.
    internal static bool IsVerifiedDescendant(int pid,long started,int root,long rootStarted,
        IReadOnlyDictionary<int,int> parents,IReadOnlyDictionary<int,long> known,Func<int,long> currentStart)
    {
        if (pid<=0 || root<=0 || started<=0 || rootStarted<=0 || started<rootStarted || pid==root) return false;
        var visited=new HashSet<int>();
        while (visited.Add(pid) && parents.TryGetValue(pid,out int parent) && parent>0)
        {
            long live=currentStart(parent);
            if (parent==root)
                // The initial check and every parent traversal enforce
                // started >= rootStarted, so this is already established.
                return live==rootStarted || (live==0 && !parents.ContainsKey(parent));
            if (known.TryGetValue(parent,out long correlated) &&
                correlated>=rootStarted && correlated<=started &&
                (live==correlated || (live==0 && !parents.ContainsKey(parent))))
                return true;
            if (live==0 || live>started || live<rootStarted) return false;
            pid=parent;
            started=live;
        }
        return false;
    }

    internal delegate bool ReadMonitorInfo(IntPtr handle,out MonitorInfo info);
    internal delegate bool ReadWindowPlacement(IntPtr handle,ref Placement placement);
    internal delegate bool ReadWindowRect(IntPtr handle,out Rect rect);
    internal delegate bool WriteWindowPlacement(IntPtr handle,ref Placement placement);
    internal delegate bool PositionWindow(IntPtr handle,IntPtr after,int x,int y,int width,int height,uint flags);

    internal sealed class MoveOperations
    {
        internal Func<IntPtr,IntPtr> SetDpi {get;init;} = SetThreadDpiAwarenessContext;
        internal Func<Window,bool> StillSame {get;init;} = StillSameWindow;
        internal Func<string,IntPtr> Resolve {get;init;} = ResolveMonitor;
        internal Func<IntPtr,uint,IntPtr> MonitorForWindow {get;init;} = MonitorFromWindow;
        internal ReadMonitorInfo MonitorInfo {get;init;} = TryInfo;
        internal ReadWindowPlacement GetPlacement {get;init;} = GetWindowPlacement;
        internal Func<IntPtr,bool> Minimized {get;init;} = IsIconic;
        internal Func<IntPtr,bool> Maximized {get;init;} = IsZoomed;
        internal ReadWindowRect GetRect {get;init;} = GetWindowRect;
        internal PositionWindow SetPosition {get;init;} = SetWindowPos;
        internal WriteWindowPlacement SetPlacement {get;init;} = SetWindowPlacement;
        internal Func<CancellationToken,Task> Delay {get;init;} = token=>Task.Delay(150,token);
    }

    private static Task<bool> ConfirmMonitorAsync(Window candidate,string device,CancellationToken cancellation) =>
        ConfirmMonitorCoreAsync(candidate,device,cancellation,new MoveOperations());

    internal static async Task<bool> ConfirmMonitorCoreAsync(Window candidate,string device,CancellationToken cancellation,MoveOperations ops)
    {
        int consecutive=0;
        IntPtr previousTarget=IntPtr.Zero;
        for (int i=0;i<5;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            await ops.Delay(cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            if (!ops.StillSame(candidate)) return false;
            cancellation.ThrowIfCancellationRequested();
            var previous=ops.SetDpi(new IntPtr(-4));
            try
            {
                var target=ops.Resolve(device);
                bool onTarget=target!=IntPtr.Zero && ops.MonitorForWindow(candidate.Handle,Nearest)==target;
                // A monitor reconnect or fallback can change the resolved
                // handle. Observations from different displays are not proof
                // of stable placement on the same display.
                consecutive=onTarget ? (target==previousTarget ? consecutive+1 : 1) : 0;
                previousTarget=onTarget ? target : IntPtr.Zero;
            }
            finally { if (previous!=IntPtr.Zero) ops.SetDpi(previous); }
            cancellation.ThrowIfCancellationRequested();
            if (consecutive>=2) return true;
        }
        return false;
    }

    // Unknown class names are not evidence of identity, even when both
    // observations failed in the same way.
    internal static bool HasValidWindowIdentity(Window candidate) =>
        candidate.Handle!=IntPtr.Zero && candidate.Handle!=InvalidHandle && candidate.Pid>0 && candidate.Started>0 &&
        !string.IsNullOrEmpty(candidate.ClassName) && candidate.ClassName.IndexOf('\0')<0;

    internal static bool HasSameWindowClass(string? expected,string? observed) =>
        !string.IsNullOrEmpty(expected) && expected.IndexOf('\0')<0 &&
        string.Equals(expected,observed,StringComparison.Ordinal);

    internal static bool StillSameWindow(Window candidate) =>
        StillSameWindowCore(candidate,IsMovableWindow,GetWindowThreadProcessId,ReadCreationTime,ReadClassName);

    internal static bool StillSameWindowCore(Window candidate,Func<IntPtr,bool> movable,ReadWindowPid readPid,
        Func<int,long> readCreation,Func<IntPtr,string?> readClass)
    {
        if (!HasValidWindowIdentity(candidate)) return false;
        if (!movable(candidate.Handle)) return false;
        if (readPid(candidate.Handle,out var pid)==0 ||
            pid!=candidate.Pid || readCreation((int)pid)!=candidate.Started) return false;
        return HasSameWindowClass(candidate.ClassName,readClass(candidate.Handle));
    }

    private static bool TryMove(Window candidate,string device) =>
        TryMoveCore(candidate,device,new MoveOperations());

    internal static bool TryMoveCore(Window candidate,string device,MoveOperations ops)
    {
        var previousContext = ops.SetDpi(new IntPtr(-4));
        try
        {
            if (!ops.StillSame(candidate)) return false;
            IntPtr target = ops.Resolve(device);
            IntPtr source = ops.MonitorForWindow(candidate.Handle, Nearest);
            if (target == IntPtr.Zero || source == IntPtr.Zero) return false;
            if (target == source) return true;
            if (!ops.MonitorInfo(source, out var a) || !ops.MonitorInfo(target, out var b)) return false;
            var placement = new Placement { Length = Marshal.SizeOf<Placement>() };
            if (!ops.GetPlacement(candidate.Handle, ref placement)) return false;
            bool minimized=ops.Minimized(candidate.Handle);
            bool maximized=ops.Maximized(candidate.Handle);
            bool normal=!minimized && !maximized;
            Rect old;
            if (normal)
            {
                if (!ops.GetRect(candidate.Handle, out old)) return false;
            }
            else
            {
                old = placement.Normal;
                // WINDOWPLACEMENT uses workspace coordinates for ordinary top-level windows.
                long dx=(long)a.Work.Left-a.Bounds.Left,dy=(long)a.Work.Top-a.Bounds.Top;
                var physical=TranslateRect(old,dx,dy);
                if (physical==null) return false;
                old=physical.Value;
            }
            var bounds = FitToWorkArea(old, a.Work, b.Work);
            if (bounds == null) return false;
            var fit = bounds.Value;
            int x = fit.Left, y = fit.Top, width = fit.Right - fit.Left, height = fit.Bottom - fit.Top;
            // Geometry is tied to both monitor handles and window state.
            // Avoid applying stale coordinates after display reconnects or
            // an intervening user move/minimize/maximize.
            if (ops.Resolve(device)!=target || ops.MonitorForWindow(candidate.Handle,Nearest)!=source ||
                ops.Minimized(candidate.Handle)!=minimized || ops.Maximized(candidate.Handle)!=maximized)
                return false;
            // Windows may recycle the HWND during those queries.
            if (!ops.StillSame(candidate)) return false;
            if (normal) return ops.SetPosition(candidate.Handle, IntPtr.Zero, x, y, width, height, NoActivate | NoZOrder | AsyncWindowPos);
            long tx=(long)b.Work.Left-b.Bounds.Left,ty=(long)b.Work.Top-b.Bounds.Top;
            var workspace=TranslateRect(fit,-tx,-ty);
            if (workspace==null) return false;
            placement.Normal=workspace.Value;
            placement.Flags |= 4; // WPF_ASYNCWINDOWPLACEMENT: avoid hanging on a foreign UI thread
            return ops.SetPlacement(candidate.Handle, ref placement);
        }
        finally { if (previousContext != IntPtr.Zero) ops.SetDpi(previousContext); }
    }

    // WINDOWPLACEMENT conversions must not wrap on malformed native
    // coordinates or extreme work-area offsets.
    internal static Rect? TranslateRect(Rect rect,long dx,long dy)
    {
        // No Int32 coordinate can be translated by more than the entire
        // Int32 range. Bound the offset before even adding in Int64.
        if (dx<-(long)uint.MaxValue || dx>uint.MaxValue ||
            dy<-(long)uint.MaxValue || dy>uint.MaxValue) return null;
        long left=(long)rect.Left+dx, right=(long)rect.Right+dx;
        long top=(long)rect.Top+dy, bottom=(long)rect.Bottom+dy;
        if (left<int.MinValue || left>int.MaxValue || right<int.MinValue || right>int.MaxValue ||
            top<int.MinValue || top>int.MaxValue || bottom<int.MinValue || bottom>int.MaxValue) return null;
        return new Rect{Left=(int)left,Top=(int)top,Right=(int)right,Bottom=(int)bottom};
    }

    internal static Rect? FitToWorkArea(Rect old,Rect source,Rect target)
    {
        if (source.Right<=source.Left || source.Bottom<=source.Top) return null;
        long width=Math.Min((long)old.Right-old.Left,(long)target.Right-target.Left);
        long height=Math.Min((long)old.Bottom-old.Top,(long)target.Bottom-target.Top);
        if (width<=0 || height<=0 || width>int.MaxValue || height>int.MaxValue) return null;
        long x=Math.Clamp((long)target.Left+old.Left-source.Left,(long)target.Left,target.Right-width);
        long y=Math.Clamp((long)target.Top+old.Top-source.Top,(long)target.Top,target.Bottom-height);
        return new Rect {Left=(int)x,Top=(int)y,Right=(int)(x+width),Bottom=(int)(y+height)};
    }

    internal delegate bool ReadDisplayDevice(string device,uint index,ref DisplayDevice entry,uint flags);

#if !PLACEMENT_HELPER
    // Friendly monitor descriptions are needed by the settings UI, not
    // by the elevated helper, which only resolves monitor identifiers.
    private static string? DisplayDescription(string device) => DisplayDescriptionCore(device,EnumDisplayDevices);
#endif

    internal static string? DisplayDescriptionCore(string device,ReadDisplayDevice read)
    {
        var entry = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>(), Name = "", Description = "", Id = "", Key = "" };
        return read(device,0,ref entry,1) ? entry.Description : null;
    }

    private static bool IsMonitorIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.IndexOf('\0')<0;

    private static string DisplayId(string device) => DisplayIdCore(device,EnumDisplayDevices);

    internal static string DisplayIdCore(string device,ReadDisplayDevice read)
    {
        // Monitor interface path is less sensitive to DISPLAY1/DISPLAY2 renumbering.
        var entry = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>(), Name = "", Description = "", Id = "", Key = "" };
        return read(device,0,ref entry,1) && IsMonitorIdentifier(entry.Id)
            ? entry.Id : device;
    }

#if !PLACEMENT_HELPER
    private static IntPtr CursorMonitor() => CursorMonitorCore(
        ()=>{bool ok=GetPhysicalCursorPos(out var p);return (ok,p.X,p.Y);});

    internal static IntPtr CursorMonitorCore(Func<(bool Success,int X,int Y)> physical,
        Func<int,int,IntPtr>? fromPoint=null) => MonitorSelection.FromCursor(
        physical,()=>{bool ok=GetCursorPos(out var p);return (ok,p.X,p.Y);},
        fromPoint ?? ((x,y)=>MonitorFromPoint(new Point{X=x,Y=y},Nearest)));
#endif

    private static IntPtr ResolveMonitor(string? device) =>
        ResolveMonitorCore(device,FindMonitor,()=>MonitorFromPoint(default,Primary));

    internal static IntPtr ResolveMonitorCore(string? device,Func<string?,IntPtr> find,Func<IntPtr> primary)
    {
        var monitor = find(device);
        if (monitor!=IntPtr.Zero && monitor!=InvalidHandle) return monitor;
        var fallback=primary();
        return fallback==InvalidHandle?IntPtr.Zero:fallback;
    }

    // For explicitly requested new Terminal windows, native placement is preferable to
    // relocating a window after startup. Other arguments are kept byte-for-byte unchanged.
    // Both the plugin and the elevated helper call this only after taking
    // their own baseline. The optional hint must never prevent an otherwise
    // valid launch. The delegate is injectable for source-level regression fixtures.
    internal static bool ApplyNativePositionHint(ProcessStartInfo start,LaunchSnapshot? snapshot,
        Action<string>? diagnostic=null,Func<string,string,Target?,string>? prepare=null)
    {
        if (snapshot==null || !IsTerminalAlias(start.FileName)) return false;
        try
        {
            var hinted=(prepare ?? PrepareArguments)(start.FileName,start.Arguments,snapshot.Target);
            if (string.Equals(hinted,start.Arguments,StringComparison.Ordinal)) return false;
            LaunchOptions.Validate(start.FileName,hinted,start.WorkingDirectory,false,null);
            start.Arguments=hinted;
            return true;
        }
        catch (Exception ex)
        {
            try { diagnostic?.Invoke("Native placement hint unavailable; using original arguments: "+ex.Message); }
            catch (Exception) { /* A diagnostic must not turn a best-effort hint into a launch failure. */ }
            return false;
        }
    }

    private static string PrepareArguments(string executable,string arguments,Target? target) =>
        PrepareArgumentsCore(executable,arguments,target,ResolveMonitor,TryInfo,SetThreadDpiAwarenessContext);

    internal static string PrepareArgumentsCore(string executable,string arguments,Target? target,
        Func<string?,IntPtr> resolve,ReadMonitorInfo read,Func<IntPtr,IntPtr> setDpi)
    {
        if (target == null || !IsTerminalAlias(executable)) return arguments;
        var previousContext = setDpi(new IntPtr(-4));
        try
        {
            var handle=resolve(target.Device);
            if (handle==IntPtr.Zero || !read(handle,out var monitor)) return arguments;
            var work=monitor.Work;
            if (work.Right<=work.Left || work.Bottom<=work.Top) return arguments;
            // Keep the preferred inset inside even a very small work area
            // and avoid Int32 overflow at the native coordinate boundary.
            int x=(int)Math.Min((long)work.Left+16,(long)work.Right-1);
            int y=(int)Math.Min((long)work.Top+16,(long)work.Bottom-1);
            return TerminalArguments.WithPosition(arguments,x,y);
        }
        finally { if (previousContext != IntPtr.Zero) setDpi(previousContext); }
    }

    internal static string PlacementKey(string path) => IsTerminalAlias(path) ? "terminal-package" : ExecutablePathResolver.ExecutableIdentity(path);

    internal static bool IsTerminalAlias(string path) => TerminalAliasFamily(path)!=null;

    // Both launch processes apply the same policy independently. Keep the
    // decision in one shared implementation to prevent future policy drift.
    internal static bool AllowsExistingWindowMove(string executable,string arguments,bool requested) =>
        requested && (!IsTerminalAlias(executable) || TerminalArguments.AllowsExistingWindowRelocation(arguments));

    internal static string? TerminalAliasFamily(string path) =>
        TerminalAliasFamilyCore(path,()=>Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    internal static string? TerminalAliasFamilyCore(string path,Func<string?> profile)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOf('\0')>=0 ||
            ExecutablePathResolver.IsUrl(path) || !Path.IsPathFullyQualified(path)) return null;
        path=ExecutablePathResolver.ExecutableIdentity(path);
        // Missing profile metadata must not turn a relative WindowsApps
        // directory into a trusted Terminal execution-alias location.
        string? root;
        try { root=profile(); }
        catch (Exception ex) when (ex is ArgumentException or IOException or
            UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        { return null; }
        if (string.IsNullOrWhiteSpace(root) || root.IndexOf('\0')>=0 ||
            !Path.IsPathFullyQualified(root)) return null;
        var aliases=Path.Combine(root,"Microsoft","WindowsApps");
        if (string.Equals(path,Path.Combine(aliases,"wt.exe"),StringComparison.OrdinalIgnoreCase)) return "terminal-package";
        if (string.Equals(path,Path.Combine(aliases,"Microsoft.WindowsTerminal_8wekyb3d8bbwe","wt.exe"),StringComparison.OrdinalIgnoreCase)) return "terminal-stable";
        if (string.Equals(path,Path.Combine(aliases,"Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe","wt.exe"),StringComparison.OrdinalIgnoreCase)) return "terminal-preview";
        return null;
    }
    private static IntPtr FindMonitor(string? device) =>
        FindMonitorCore(device,callback=>EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,
            (h,_,_,_)=>callback(h),IntPtr.Zero),TryInfo,DisplayId);

    internal static IntPtr FindMonitorCore(string? device,Func<Func<IntPtr,bool>,bool> enumerate,
        ReadMonitorInfo read,Func<string,string> identify)
    {
        IntPtr found=IntPtr.Zero;
        if (!IsMonitorIdentifier(device)) return found;
        // A false enumeration result also means our callback stopped after
        // a match. Only a directly observed matching handle is returned.
        enumerate(h=>
        {
            if (h==IntPtr.Zero || h==InvalidHandle || !read(h,out var info) || !IsMonitorIdentifier(info.Device) ||
                (!string.Equals(info.Device,device,StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(identify(info.Device),device,StringComparison.OrdinalIgnoreCase))) return true;
            found=h;return false;
        });
        return found;
    }

    internal delegate bool ReadNativeMonitorInfo(IntPtr handle,ref MonitorInfo info);

    private static bool TryInfo(IntPtr handle,out MonitorInfo info) => TryInfoCore(handle,out info,GetMonitorInfo);

    internal static bool TryInfoCore(IntPtr handle,out MonitorInfo info,ReadNativeMonitorInfo read)
    {
        info=new MonitorInfo {Size=Marshal.SizeOf<MonitorInfo>(),Device=""};
        return handle!=IntPtr.Zero && handle!=InvalidHandle && read(handle,ref info) &&
            IsMonitorIdentifier(info.Device) &&
            info.Bounds.Right>info.Bounds.Left && info.Bounds.Bottom>info.Bounds.Top &&
            info.Work.Right>info.Work.Left && info.Work.Bottom>info.Work.Top;
    }

    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct Placement { public int Length, Flags, ShowCmd; public Point Min, Max; public Rect Normal; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct MonitorInfo
    { public int Size; public Rect Bounds, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct ProcessEntry
    {
        public uint Size, Usage, ProcessId; public IntPtr Heap; public uint ModuleId, Threads, ParentId;
        public int Priority; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice entry, uint flags);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr handle, uint flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackageFamilyName(IntPtr process, ref uint length, StringBuilder? name);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr handle, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(SafeProcessHandle handle, out long created, out long exited, out long kernel, out long user);
    private delegate bool EnumWindowProc(IntPtr hwnd, IntPtr data);
    private delegate bool EnumMonitorProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maximum);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowProc proc, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true, SetLastError = true)] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out Point point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, EnumMonitorProc proc, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32First(IntPtr handle, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32Next(IntPtr handle, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
