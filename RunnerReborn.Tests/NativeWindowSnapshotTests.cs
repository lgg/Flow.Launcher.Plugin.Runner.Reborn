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
                Assert.Equal(primary?.Device,flow?.Device);
                if(flow!=null)Assert.Equal(IntPtr.Zero,flow.FlowWindow);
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
