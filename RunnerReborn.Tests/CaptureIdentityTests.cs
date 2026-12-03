using System;
using System.Collections.Generic;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class CaptureIdentityTests
{
    private static IntPtr H(int value)=>new(value);

    [Theory]
    [InlineData(0,false,0,false,false)]
    [InlineData(-1,false,0,false,false)]
    [InlineData(10,false,10,false,false)]
    [InlineData(10,true,20,false,false)]
    [InlineData(10,true,10,false,false)]
    [InlineData(10,true,10,true,false)]
    [InlineData(10,true,10,true,true)]
    public void VisibleFlowCaptureRequiresOwnedVisibleForegroundWindowAndUsesExactDevice(
        int flow,bool visible,int foreground,bool monitor,bool readable)
    {
        int monitorReads=0,infoReads=0;
        var target=CaptureVisibleFlowTargetCore(()=>H(flow),_=>visible,()=>H(foreground),
            hwnd=>{Assert.Equal(H(flow),hwnd);monitorReads++;return monitor?H(22):IntPtr.Zero;},
            (IntPtr handle,out MonitorInfo info)=>
            {
                Assert.Equal(H(22),handle);infoReads++;
                info=new MonitorInfo{Device=@"\\.\DISPLAY3"};
                return readable;
            },_=>IntPtr.Zero);
        bool eligible=flow==10&&visible&&foreground==10;
        Assert.Equal(eligible?1:0,monitorReads);
        Assert.Equal(eligible&&monitor?1:0,infoReads);
        if(eligible&&monitor&&readable)
        {
            Assert.NotNull(target);
            Assert.Equal(@"\\.\DISPLAY3",target!.Device);
            Assert.Equal(H(10),target.FlowWindow);
        }
        else Assert.Null(target);
    }

    [Theory]
    [InlineData(PlacementMode.SystemDefault)]
    [InlineData((PlacementMode)999)]
    public void DefaultAndInvalidCaptureModesNeverInvokeNativeAdapters(PlacementMode mode)
    {
        IntPtr Fail()=>throw new InvalidOperationException("No native operation");
        Assert.Null(CaptureCore(new Command{WindowPlacement=mode},Fail,_=>Fail(),Fail,_=>Fail(),Fail,
            (IntPtr handle,out MonitorInfo info)=>throw new InvalidOperationException("No monitor info"),
            _=>throw new InvalidOperationException("No identifier"),_=>Fail()));
    }

    [Theory]
    [InlineData(PlacementMode.FlowLauncher,true,true,11,101)]
    [InlineData(PlacementMode.FlowLauncher,false,true,14,0)]
    [InlineData(PlacementMode.FlowLauncher,true,false,14,101)]
    [InlineData(PlacementMode.MouseCursor,true,true,12,0)]
    [InlineData(PlacementMode.MouseCursor,true,false,14,0)]
    [InlineData(PlacementMode.SpecificMonitor,true,true,13,0)]
    [InlineData(PlacementMode.SpecificMonitor,true,false,14,0)]
    [InlineData(PlacementMode.PrimaryMonitor,true,true,14,0)]
    public void CaptureSelectsRequestedMonitorAndRetainsOnlyFlowWindowIdentity(
        PlacementMode mode,bool flowAvailable,bool monitorAvailable,int expectedMonitor,int expectedFlow)
    {
        var calls=new List<string>();
        var dpi=new List<IntPtr>();
        var target=CaptureCore(new Command{WindowPlacement=mode,MonitorDevice="saved"},
            ()=>{calls.Add("flow");return flowAvailable?H(101):IntPtr.Zero;},
            hwnd=>{Assert.Equal(H(101),hwnd);calls.Add("window");return monitorAvailable?H(11):IntPtr.Zero;},
            ()=>{calls.Add("cursor");return monitorAvailable?H(12):IntPtr.Zero;},
            id=>{Assert.Equal("saved",id);calls.Add("specific");return monitorAvailable?H(13):IntPtr.Zero;},
            ()=>{calls.Add("primary");return H(14);},
            (IntPtr handle,out MonitorInfo info)=>
            {
                calls.Add("read");
                Assert.Equal(H(expectedMonitor),handle);
                info=new MonitorInfo{Device="fixture-"+expectedMonitor};
                return true;
            },device=>"stable:"+device,context=>{dpi.Add(context);return H(55);});
        Assert.NotNull(target);
        Assert.Equal("stable:fixture-"+expectedMonitor,target!.Device);
        Assert.Equal(H(expectedFlow),target.FlowWindow);
        Assert.Equal(new[]{H(-4),H(55)},dpi);
        Assert.Equal(mode==PlacementMode.FlowLauncher,calls.Contains("flow"));
        Assert.Equal(mode==PlacementMode.FlowLauncher&&flowAvailable,calls.Contains("window"));
        Assert.Equal(mode==PlacementMode.MouseCursor,calls.Contains("cursor"));
        Assert.Equal(mode==PlacementMode.SpecificMonitor,calls.Contains("specific"));
        Assert.Equal(expectedMonitor==14,calls.Contains("primary"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedMonitorDetailsReturnNullAndOnlyRestoreValidDpiContext(bool dpiAvailable)
    {
        var dpi=new List<IntPtr>();
        var target=CaptureCore(new Command{WindowPlacement=PlacementMode.PrimaryMonitor},
            ()=>H(101),_=>H(11),()=>H(12),_=>H(13),()=>H(14),
            (IntPtr h,out MonitorInfo info)=>{info=default;return false;},
            _=>throw new InvalidOperationException("No valid device"),context=>
            {
                dpi.Add(context);
                return dpiAvailable?H(55):IntPtr.Zero;
            });
        Assert.Null(target);
        Assert.Equal(dpiAvailable?new[]{H(-4),H(55)}:new[]{H(-4)},dpi);
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("read")]
    [InlineData("identifier")]
    public void CaptureExceptionsRestoreDpiContext(string failure)
    {
        var dpi=new List<IntPtr>();
        Assert.Throws<InvalidOperationException>(()=>CaptureCore(
            new Command{WindowPlacement=PlacementMode.PrimaryMonitor},
            ()=>H(101),_=>H(11),()=>H(12),_=>H(13),
            ()=>failure=="selection"?throw new InvalidOperationException("selection"):H(14),
            (IntPtr h,out MonitorInfo info)=>
            {
                info=new MonitorInfo{Device="fixture"};
                if(failure=="read")throw new InvalidOperationException("read");
                return true;
            },device=>failure=="identifier"?throw new InvalidOperationException("identifier"):device,
            context=>{dpi.Add(context);return H(55);}));
        Assert.Equal(new[]{H(-4),H(55)},dpi);
    }

    [Theory]
    [InlineData("invalid-pid",false,0,0,0,0)]
    [InlineData("unknown-start",false,0,0,0,0)]
    [InlineData("unknown-class",false,0,0,0,0)]
    [InlineData("empty-class",false,0,0,0,0)]
    [InlineData("not-movable",false,1,0,0,0)]
    [InlineData("pid-read-failed",false,1,1,0,0)]
    [InlineData("pid-reused",false,1,1,0,0)]
    [InlineData("time-read-failed",false,1,1,1,0)]
    [InlineData("time-changed",false,1,1,1,0)]
    [InlineData("class-read-failed",false,1,1,1,1)]
    [InlineData("class-changed",false,1,1,1,1)]
    [InlineData("class-case-changed",false,1,1,1,1)]
    [InlineData("valid",true,1,1,1,1)]
    public void FinalIdentityCheckShortCircuitsOnEachMissingOrChangedObservation(string mode,bool expected,
        int expectedMovable,int expectedPid,int expectedTime,int expectedClass)
    {
        var candidate=new Window(H(5),mode=="invalid-pid"?0:42,mode=="unknown-start"?0:123,
            @"C:\fixture.exe",mode=="unknown-class"?null:mode=="empty-class"?"":"Main");
        int movable=0,pids=0,times=0,classes=0;
        bool actual=StillSameWindowCore(candidate,h=>{Assert.Equal(H(5),h);movable++;return mode!="not-movable";},
            (IntPtr h,out uint pid)=>
            {
                pids++;pid=mode=="pid-reused"?43u:42u;
                return mode=="pid-read-failed"?0u:1u;
            },pid=>{times++;Assert.Equal(42,pid);return mode=="time-read-failed"?0:mode=="time-changed"?124:123;},
            h=>{classes++;return mode=="class-read-failed"?null:mode=="class-changed"?"Other":mode=="class-case-changed"?"main":"Main";});
        Assert.Equal(expected,actual);
        Assert.Equal((expectedMovable,expectedPid,expectedTime,expectedClass),(movable,pids,times,classes));
    }

    [Theory]
    [InlineData("zero-handle",false)]
    [InlineData("zero-handle",true)]
    [InlineData("empty-device",false)]
    [InlineData("empty-device",true)]
    [InlineData("invalid-device",false)]
    [InlineData("invalid-device",true)]
    [InlineData("empty-id",false)]
    [InlineData("empty-id",true)]
    [InlineData("invalid-id",false)]
    [InlineData("invalid-id",true)]
    [InlineData("valid",false)]
    [InlineData("valid",true)]
    public void CaptureRejectsMissingNativeIdentityAndFallsBackToKnownDeviceName(string mode,bool dpiAvailable)
    {
        var dpi=new List<IntPtr>();
        int reads=0,ids=0;
        var target=CaptureCore(new Command{WindowPlacement=PlacementMode.PrimaryMonitor},
            ()=>throw new InvalidOperationException("No Flow window"),_=>IntPtr.Zero,()=>IntPtr.Zero,_=>IntPtr.Zero,
            ()=>mode=="zero-handle"?IntPtr.Zero:H(4),
            (IntPtr handle,out MonitorInfo info)=>
            {
                reads++;
                info=new MonitorInfo{Device=mode=="empty-device"?" ":mode=="invalid-device"?"display\0invalid":"fixture"};
                return true;
            },device=>
            {
                ids++;
                Assert.Equal("fixture",device);
                return mode=="empty-id"?"":mode=="invalid-id"?"stable\0invalid":"stable";
            },context=>{dpi.Add(context);return dpiAvailable?H(55):IntPtr.Zero;});
        bool valid=mode is "empty-id" or "invalid-id" or "valid";
        Assert.Equal(mode=="zero-handle"?0:1,reads);
        Assert.Equal(valid?1:0,ids);
        if(valid)Assert.Equal(new Target(mode=="valid"?"stable":"fixture",IntPtr.Zero),target);
        else Assert.Null(target);
        Assert.Equal(dpiAvailable?new[]{H(-4),H(55)}:new[]{H(-4)},dpi);
    }


    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidEnumeratedMonitorCannotReachMetadataAndDpiIsRestored(int handle)
    {
        var dpi=new List<IntPtr>();
        Assert.Throws<InvalidOperationException>(()=>EnumerateDisplays(callback=>
        {
            Assert.True(callback(H(handle)));
            return true;
        },(IntPtr monitor,out MonitorInfo info)=>throw new ArgumentException("No invalid monitor query"),
          _=>throw new ArgumentException("No description"),
          _=>throw new ArgumentException("No identifier"),
          context=>{dpi.Add(context);return H(55);}));
        Assert.Equal(new[]{H(-4),H(55)},dpi);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureWithInvalidFlowHandleUsesPrimaryAndDoesNotPublishSentinel(bool available)
    {
        int primary=0,reads=0;
        var dpi=new List<IntPtr>();
        var target=CaptureCore(new Command{WindowPlacement=PlacementMode.FlowLauncher},
            ()=>H(-1),_=>throw new ArgumentException("No invalid Flow HWND"),
            ()=>throw new ArgumentException("No cursor"),
            _=>throw new ArgumentException("No saved monitor"),
            ()=>{primary++;return available?H(14):H(-1);},
            (IntPtr handle,out MonitorInfo info)=>
            {
                Assert.Equal(H(14),handle);
                reads++;
                info=new MonitorInfo{Device="fixture"};
                return true;
            },device=>"stable:"+device,context=>{dpi.Add(context);return H(55);});
        Assert.Equal(1,primary);
        Assert.Equal(available?1:0,reads);
        Assert.Equal(new[]{H(-4),H(55)},dpi);
        if(available)
        {
            Assert.NotNull(target);
            Assert.Equal(IntPtr.Zero,target!.FlowWindow);
            Assert.Equal("stable:fixture",target.Device);
        }
        else Assert.Null(target);
    }

    [Fact]
    public void FlowLookupSkipsInvalidMatchingHandleAndUsesNextValidWindow()
    {
        var windows=new[]{(Name:"Flow.Launcher.MainWindow",Handle:H(-1)),
            (Name:"Flow.Launcher.MainWindow",Handle:H(5))};
        Assert.Equal(H(5),FindFlowWindow(windows,w=>w.Name,w=>w.Handle));
    }
}
