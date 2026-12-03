using System;
using System.Runtime.InteropServices;
using System.Linq;
using Flow.Launcher.Plugin.Runner.Reborn;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace RunnerReborn.Tests;

public class NativeWindowSnapshotTests
{
    // Hidden top-level window owned by the test. No foreign window is moved or activated.
    [Fact] public void SnapshotIncludesOwnedHiddenWindow()
    {
        var handle=CreateWindowEx(0,"STATIC","Runner Reborn hidden test fixture",0,0,0,16,16,
            IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero,handle);
        try
        {
            var snapshot=WindowPlacementService.BeforeLaunch(new("fixture-display",IntPtr.Zero));
            Assert.True(snapshot.Before.TryGetValue(handle,out var fixture));
            Assert.Equal(Environment.ProcessId,fixture!.Pid);
            Assert.False(WindowPlacementService.IsMovableWindow(handle));
            Assert.False(WindowPlacementService.IsMovableWindow(IntPtr.Zero));
#if !HELPER_TESTS
            Assert.False(ExplorerPathsService.IsEligibleExplorerWindow(handle));
            Assert.False(ExplorerPathsService.IsEligibleExplorerWindow(IntPtr.Zero));
#endif
        }
        finally { DestroyWindow(handle); }
    }

    [Fact] public void VisibleOwnedFixtureCanBeIdentifiedAndDestroyedWindowCannotBeMoved()
    {
        StaFixture.Run(()=>
        {
            var handle=CreateWindowEx(0,"STATIC","Runner Reborn visible test fixture",0x80000000u,32,32,160,100,
                IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            Assert.NotEqual(IntPtr.Zero,handle);
            WindowPlacementService.Window? candidate=null;
            try
            {
                ShowWindow(handle,4); // SW_SHOWNOACTIVATE: do not steal foreground focus.
                Assert.True(IsWindowVisible(handle));
                var baseline=WindowPlacementService.BeforeLaunch(new("fixture-display",IntPtr.Zero));
                candidate=baseline.Before[handle];
                Assert.Equal(Environment.ProcessId,candidate.Pid);
                Assert.True(candidate.Started>0);
                Assert.Equal("Static",candidate.ClassName,ignoreCase:true);
                Assert.True(WindowPlacementService.IsMovableWindow(handle));
#if !HELPER_TESTS
                Assert.True(ExplorerPathsService.IsEligibleExplorerWindow(handle));
#endif
                var windows=new WindowPlacementService.PlacementOperations().Windows();
                Assert.Contains(windows,w=>w.Handle==handle && w.Pid==candidate.Pid && w.Started==candidate.Started);
                Assert.True(WindowPlacementService.StillSameWindow(candidate));
                Assert.False(WindowPlacementService.StillSameWindow(candidate with {Pid=int.MaxValue}));
                Assert.False(WindowPlacementService.StillSameWindow(candidate with {Started=candidate.Started+1}));
                Assert.False(WindowPlacementService.StillSameWindow(candidate with {ClassName="WrongFixtureClass"}));
                Assert.False(WindowPlacementService.StillSameWindow(candidate with {ClassName=null}));
                // Exercise the real native adapters on this owned fixture only.
                var native=new WindowPlacementService.MoveOperations();
                var monitor=native.MonitorForWindow(handle,2);
                if(monitor!=IntPtr.Zero && native.MonitorInfo(monitor,out var info))
                {
                    var placement=new WindowPlacementService.PlacementOperations();
                    Assert.True(placement.Move(candidate,info.Device)); // same monitor: no reposition
                    Assert.True(placement.Confirm(candidate,info.Device,System.Threading.CancellationToken.None).GetAwaiter().GetResult());
                }
            }
            finally { DestroyWindow(handle); }
            Assert.False(WindowPlacementService.StillSameWindow(candidate!));
        });
    }

    [Theory]
    [InlineData(0x00000080u)]
    [InlineData(0x08000000u)]
    public void VisibleToolAndNoActivateWindowsAreExcludedByNativeStyles(uint extendedStyle)
    {
        StaFixture.Run(()=>
        {
            var handle=CreateWindowEx(extendedStyle,"STATIC","Runner Reborn excluded fixture",0x80000000u,32,32,160,100,
                IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            Assert.NotEqual(IntPtr.Zero,handle);
            try
            {
                ShowWindow(handle,4);
                Assert.True(IsWindowVisible(handle));
                Assert.False(WindowPlacementService.IsMovableWindow(handle));
                Assert.DoesNotContain(new WindowPlacementService.PlacementOperations().Windows(),w=>w.Handle==handle);
                Assert.True(WindowPlacementService.BeforeLaunch(new("fixture-display",IntPtr.Zero)).Before.ContainsKey(handle));
            }
            finally {DestroyWindow(handle);}
        });
    }

#if !HELPER_TESTS
    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void FlowWindowLookupOnlyReadsExactHostWindowAndSkipsUncreatedHandles(bool firstCreated,bool secondCreated)
    {
        var windows=new[]{(Name:"Other.MainWindow",Handle:new IntPtr(900)),
            (Name:"Flow.Launcher.MainWindow",Handle:firstCreated?new IntPtr(1):IntPtr.Zero),
            (Name:"Flow.Launcher.MainWindow",Handle:secondCreated?new IntPtr(2):IntPtr.Zero)};
        int handles=0;
        var found=WindowPlacementService.FindFlowWindow(windows,w=>w.Name,w=>
        {
            Assert.Equal("Flow.Launcher.MainWindow",w.Name);
            handles++;
            return w.Handle;
        });
        Assert.Equal(firstCreated?new IntPtr(1):secondCreated?new IntPtr(2):IntPtr.Zero,found);
        Assert.Equal(firstCreated?1:2,handles);
    }

    [Theory]
    [InlineData("direct")]
    [InlineData("dispatch")]
    [InlineData("shutdown")]
    [InlineData("shutdown-after-dispatch")]
    [InlineData("timeout")]
    [InlineData("canceled")]
    [InlineData("invalid")]
    public void FlowWindowLookupNeverBlocksOrUsesForeignWindowWhenDispatcherUnavailable(string mode)
    {
        int finds=0,dispatches=0,shutdownChecks=0;
        var result=WindowPlacementService.ResolveFlowWindow(
            ()=>{finds++;return new IntPtr(7);},()=>mode=="direct",
            find=>
            {
                dispatches++;
                return mode switch
                {
                    "timeout"=>throw new TimeoutException(),
                    "canceled"=>throw new OperationCanceledException(),
                    "invalid"=>throw new InvalidOperationException(),
                    _=>find()
                };
            },()=>++shutdownChecks>= (mode=="shutdown"?1:mode=="shutdown-after-dispatch"?2:int.MaxValue));
        bool success=mode is "direct" or "dispatch";
        Assert.Equal(success?new IntPtr(7):IntPtr.Zero,result);
        Assert.Equal(success?1:0,finds);
        Assert.Equal(mode is "direct" or "shutdown"?0:1,dispatches);
    }

    // d737b66: real dispatcher + HWND adapter (formerly lines 99–105).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualWpfDispatcherReadsOnlyOwnedMatchingWindowAndSkipsForeignWindow(bool crossThread)
    {
        StaFixture.Run(()=>
        {
            var unrelated=new System.Windows.Window();
            var owned=new global::Flow.Launcher.MainWindow();
            var dispatcher=owned.Dispatcher;
            try
            {
                var unrelatedHandle=new System.Windows.Interop.WindowInteropHelper(unrelated).EnsureHandle();
                var expected=new System.Windows.Interop.WindowInteropHelper(owned).EnsureHandle();
                Assert.NotEqual(IntPtr.Zero,expected);
                Assert.NotEqual(expected,unrelatedHandle);
                int reads=0;
                IntPtr Find()=>WindowPlacementService.GetFlowWindowCore(dispatcher,()=>
                {
                    Assert.True(dispatcher.CheckAccess());
                    reads++;
                    return new System.Windows.Window[]{unrelated,owned};
                });
                IntPtr actual;
                if(!crossThread)actual=Find();
                else
                {
                    var frame=new System.Windows.Threading.DispatcherFrame();
                    var task=System.Threading.Tasks.Task.Run(Find);
                    _=task.ContinueWith(_=>dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)),
                        System.Threading.Tasks.TaskScheduler.Default);
                    System.Windows.Threading.Dispatcher.PushFrame(frame);
                    actual=task.GetAwaiter().GetResult();
                }
                Assert.Equal(expected,actual);
                Assert.Equal(1,reads);
            }
            finally {owned.Close();unrelated.Close();}
        });
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void RealWpfLookupSkipsUncreatedMatchingWindowAndReturnsOnlyExistingHandle(bool crossThread,bool hasCreatedWindow)
    {
        StaFixture.Run(()=>
        {
            var pending=new global::Flow.Launcher.MainWindow();
            var unrelated=new System.Windows.Window();
            var created=new global::Flow.Launcher.MainWindow();
            var dispatcher=pending.Dispatcher;
            try
            {
                Assert.Equal(IntPtr.Zero,new System.Windows.Interop.WindowInteropHelper(pending).Handle);
                var other=new System.Windows.Interop.WindowInteropHelper(unrelated).EnsureHandle();
                Assert.NotEqual(IntPtr.Zero,other);
                var expected=hasCreatedWindow?new System.Windows.Interop.WindowInteropHelper(created).EnsureHandle():IntPtr.Zero;
                if(hasCreatedWindow)Assert.NotEqual(IntPtr.Zero,expected);
                int reads=0;
                IntPtr Find()=>WindowPlacementService.GetFlowWindowCore(dispatcher,()=>
                {
                    Assert.True(dispatcher.CheckAccess());
                    reads++;
                    return new System.Windows.Window[]{pending,unrelated,created};
                });
                IntPtr actual;
                if(!crossThread)actual=Find();
                else
                {
                    var frame=new System.Windows.Threading.DispatcherFrame();
                    var task=System.Threading.Tasks.Task.Run(Find);
                    _=task.ContinueWith(_=>dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)),
                        System.Threading.Tasks.TaskScheduler.Default);
                    System.Windows.Threading.Dispatcher.PushFrame(frame);
                    actual=task.GetAwaiter().GetResult();
                }
                Assert.Equal(expected,actual);
                Assert.Equal(1,reads);
                Assert.Equal(IntPtr.Zero,new System.Windows.Interop.WindowInteropHelper(pending).Handle);
            }
            finally {created.Close();unrelated.Close();pending.Close();}
        });
    }

    [Fact]
    public void NativeLogicalCursorFallbackDoesNotInventCoordinatesWhenDesktopUnavailable()
    {
        int physical=0,monitors=0;
        var marker=new IntPtr(123);
        var selected=WindowPlacementService.CursorMonitorCore(()=>
        {
            physical++;
            return (false,int.MinValue,int.MinValue);
        },(x,y)=>
        {
            monitors++;
            // Logical cursor coordinates came from GetCursorPos, not the
            // failed physical read. No real window is moved or activated.
            Assert.NotEqual(int.MinValue,x);
            Assert.NotEqual(int.MinValue,y);
            return marker;
        });
        Assert.Equal(1,physical);
        Assert.InRange(monitors,0,1);
        Assert.Equal(monitors==1?marker:IntPtr.Zero,selected);
    }

    [Fact]
    public void RealDispatcherShutdownSkipsWindowCollectionEvenOnOwningThread()
    {
        StaFixture.Run(()=>
        {
            var dispatcher=System.Windows.Threading.Dispatcher.CurrentDispatcher;
            dispatcher.InvokeShutdown();
            Assert.True(dispatcher.HasShutdownStarted);
            Assert.Equal(IntPtr.Zero,WindowPlacementService.GetFlowWindowCore(dispatcher,
                ()=>throw new InvalidOperationException("No window collection on shut down dispatcher")));
        });
    }

    [Fact]
    public void NativeCursorMonitorAdapterMatchesDirectMonitorLookupForKnownPhysicalCoordinate()
    {
        int physical=0;
        var actual=WindowPlacementService.CursorMonitorCore(()=>
        {
            physical++;return (true,0,0);
        });
        // Use the real primary-monitor adapter only as independent reference
        // for the origin; Windows defines the primary monitor at (0,0).
        var primary=WindowPlacementService.Capture(new Command{WindowPlacement=PlacementMode.PrimaryMonitor});
        var ops=new WindowPlacementService.MoveOperations();
        Assert.Equal(1,physical);
        if(primary!=null)
        {
            Assert.NotEqual(IntPtr.Zero,actual);
            Assert.True(ops.MonitorInfo(actual,out var info));
            Assert.True(info.Bounds.Left<=0 && info.Bounds.Right>0);
            Assert.True(info.Bounds.Top<=0 && info.Bounds.Bottom>0);
            Assert.NotEqual(0u,info.Flags&1u);
        }
    }

    [Fact] public void MonitorEnumerationAndSpecificCaptureAgreeOnConnectedDisplayIdentifiers()
    {
        StaFixture.Run(()=>
        {
            var displays=WindowPlacementService.Displays();
            // The hosted agent may expose no desktop. The deterministic
            // monitor-selection fixtures cover fallback independently.
            foreach (var display in displays)
            {
                Assert.False(string.IsNullOrWhiteSpace(display.Id));
                Assert.False(string.IsNullOrWhiteSpace(display.Label));
                var selected=WindowPlacementService.Capture(new Command{WindowPlacement=PlacementMode.SpecificMonitor,MonitorDevice=display.Id});
                Assert.NotNull(selected);
                Assert.Equal(display.Id,selected!.Device,ignoreCase:true);
            }
            var primary=WindowPlacementService.Capture(new Command{WindowPlacement=PlacementMode.PrimaryMonitor});
            // No Flow application exists in the test process: never use another
            // process's foreground window as the launcher's identity.
            if(System.Windows.Application.Current==null)
            {
                var flow=WindowPlacementService.Capture(new Command{WindowPlacement=PlacementMode.FlowLauncher});
                // Without a Flow HWND, the new policy uses the cursor's monitor,
                // or no placement when the cursor cannot be observed. Its
                // transient GDI name must resolve to an enumerated display.
                Assert.Null(WindowPlacementService.CaptureVisibleFlowTarget());
                if(flow!=null)
                {
                    Assert.Equal(IntPtr.Zero,flow.FlowWindow);
                    Assert.Contains(displays,d=>d.Label.StartsWith(flow.Device.StartsWith(@"\\.\",StringComparison.Ordinal)
                        ? flow.Device[4..]+" " : flow.Device+" ",StringComparison.OrdinalIgnoreCase));
                    var resolved=WindowPlacementService.Capture(new Command{WindowPlacement=PlacementMode.SpecificMonitor,MonitorDevice=flow.Device});
                    Assert.NotNull(resolved);
                    Assert.Contains(displays,d=>string.Equals(d.Id,resolved!.Device,StringComparison.OrdinalIgnoreCase));
                }
            }
            var missing=WindowPlacementService.Capture(new Command{WindowPlacement=PlacementMode.SpecificMonitor,MonitorDevice="missing-"+Guid.NewGuid()});
            Assert.Equal(primary?.Device,missing?.Device);
            var cursor=WindowPlacementService.Capture(new Command{WindowPlacement=PlacementMode.MouseCursor});
            if(cursor!=null) Assert.False(string.IsNullOrWhiteSpace(cursor.Device));
        });
    }

#endif
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd,int command);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr CreateWindowEx(uint exStyle,string cls,string name,uint style,int x,int y,int width,int height,
        IntPtr parent,IntPtr menu,IntPtr instance,IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);
}
