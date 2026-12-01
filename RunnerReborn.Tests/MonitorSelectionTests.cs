using System;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class MonitorSelectionTests
{
    private static readonly IntPtr Flow = new(101), Cursor = new(102), Primary = new(103), Specific = new(104);
    private static IntPtr Pick(PlacementMode mode,IntPtr flow,string? monitor)
        => MonitorSelection.Choose(mode,flow,monitor,_=>Flow,()=>Cursor,id=>id=="available"?Specific:IntPtr.Zero,()=>Primary);

    [Fact] public void FlowUsesWindowNotCursor()=>Assert.Equal(Flow,Pick(PlacementMode.FlowLauncher,new IntPtr(7),"available"));
    [Fact] public void CursorModeUsesCursor()=>Assert.Equal(Cursor,Pick(PlacementMode.MouseCursor,new IntPtr(7),"available"));
    [Fact] public void PrimaryModeUsesPrimary()=>Assert.Equal(Primary,Pick(PlacementMode.PrimaryMonitor,new IntPtr(7),"available"));
    [Fact] public void SpecificModeUsesDevice()=>Assert.Equal(Specific,Pick(PlacementMode.SpecificMonitor,new IntPtr(7),"available"));
    [Fact] public void MissingDisplayOrFlowFallsBackToPrimary()
    {
        Assert.Equal(Primary,Pick(PlacementMode.SpecificMonitor,new IntPtr(7),"disconnected"));
        Assert.Equal(Primary,Pick(PlacementMode.FlowLauncher,IntPtr.Zero,"available"));
    }
    [Fact] public void DefaultAndUnknownModeAvoidAllNativeCalls()
    {
        IntPtr Fail()=>throw new InvalidOperationException();
        foreach(var mode in new[]{PlacementMode.SystemDefault,(PlacementMode)999})
            Assert.Equal(IntPtr.Zero,MonitorSelection.Choose(mode,new IntPtr(7),"available",_=>Fail(),Fail,_=>Fail(),Fail));
    }
    [Fact] public void FailedPhysicalCursorReadUsesLogicalCoordinates()
    {
        var chosen=MonitorSelection.FromCursor(()=> (false,0,0),()=> (true,-1200,40),
            (x,y)=>{Assert.Equal(-1200,x);Assert.Equal(40,y);return Cursor;});
        Assert.Equal(Cursor,chosen);
    }

    [Fact] public void FailedCursorReadsUsePrimaryInsteadOfOrigin()
    {
        var chosen=MonitorSelection.Choose(PlacementMode.MouseCursor,IntPtr.Zero,null,
            _=>throw new InvalidOperationException(),
            ()=>MonitorSelection.FromCursor(()=> (false,0,0),()=> (false,0,0),
                (_,_)=>throw new InvalidOperationException("Origin must not be used")),
            _=>throw new InvalidOperationException(),()=>Primary);
        Assert.Equal(Primary,chosen);
    }

    [Fact] public void SuccessfulPhysicalCursorReadDoesNotUseLogicalCoordinates()
    {
        Assert.Equal(Cursor,MonitorSelection.FromCursor(()=> (true,0,0),
            ()=>throw new InvalidOperationException(),
            (x,y)=>{Assert.Equal(0,x);Assert.Equal(0,y);return Cursor;}));
    }

    [Theory]
    [InlineData(PlacementMode.PrimaryMonitor,false)]
    [InlineData(PlacementMode.PrimaryMonitor,true)]
    [InlineData(PlacementMode.FlowLauncher,false)]
    [InlineData(PlacementMode.FlowLauncher,true)]
    [InlineData(PlacementMode.MouseCursor,false)]
    [InlineData(PlacementMode.MouseCursor,true)]
    [InlineData(PlacementMode.SpecificMonitor,false)]
    [InlineData(PlacementMode.SpecificMonitor,true)]
    public void MissingPrimaryIsNeverQueriedTwice(PlacementMode mode,bool available)
    {
        int primaryCalls=0;
        var chosen=MonitorSelection.Choose(mode,IntPtr.Zero,"missing",
            _=>throw new InvalidOperationException("No Flow HWND"),()=>IntPtr.Zero,_=>IntPtr.Zero,
            ()=>{primaryCalls++;return available?Primary:IntPtr.Zero;});
        Assert.Equal(available?Primary:IntPtr.Zero,chosen);
        Assert.Equal(1,primaryCalls);
    }


    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void FlowWindowLookupFallsBackOnlyWhenNativeMonitorIsMissing(bool windowMonitor,bool primaryMonitor)
    {
        int calls=0,primaryCalls=0;
        var chosen=MonitorSelection.Choose(PlacementMode.FlowLauncher,new IntPtr(7),"ignored",
            hwnd=>{calls++;Assert.Equal(new IntPtr(7),hwnd);return windowMonitor?Flow:IntPtr.Zero;},
            ()=>throw new InvalidOperationException("No cursor query"),
            _=>throw new InvalidOperationException("No saved display query"),
            ()=>{primaryCalls++;return primaryMonitor?Primary:IntPtr.Zero;});
        Assert.Equal(windowMonitor?Flow:primaryMonitor?Primary:IntPtr.Zero,chosen);
        Assert.Equal(1,calls);
        Assert.Equal(windowMonitor?0:1,primaryCalls);
    }

    [Theory]
    [InlineData(PlacementMode.FlowLauncher,false)]
    [InlineData(PlacementMode.FlowLauncher,true)]
    [InlineData(PlacementMode.MouseCursor,false)]
    [InlineData(PlacementMode.MouseCursor,true)]
    [InlineData(PlacementMode.SpecificMonitor,false)]
    [InlineData(PlacementMode.SpecificMonitor,true)]
    [InlineData(PlacementMode.PrimaryMonitor,false)]
    [InlineData(PlacementMode.PrimaryMonitor,true)]
    public void InvalidNativeSelectionUsesAtMostOnePrimaryFallback(PlacementMode mode,bool primaryAvailable)
    {
        int primaryCalls=0,selectionCalls=0;
        IntPtr Invalid(){selectionCalls++;return new IntPtr(-1);}
        var selected=MonitorSelection.Choose(mode,new IntPtr(7),"saved",
            _=>Invalid(),Invalid,_=>Invalid(),()=>
            {
                primaryCalls++;
                return primaryAvailable?Primary:new IntPtr(-1);
            });
        Assert.Equal(primaryAvailable?Primary:IntPtr.Zero,selected);
        Assert.Equal(1,primaryCalls);
        Assert.Equal(mode==PlacementMode.PrimaryMonitor?0:1,selectionCalls);
    }

    [Fact]
    public void InvalidFlowWindowHandleNeverReachesNativeMonitorQuery()
    {
        int primaryCalls=0;
        Assert.Equal(Primary,MonitorSelection.Choose(PlacementMode.FlowLauncher,new IntPtr(-1),"saved",
            _=>throw new InvalidOperationException("No invalid window query"),
            ()=>throw new InvalidOperationException("No cursor query"),
            _=>throw new InvalidOperationException("No saved device query"),
            ()=>{primaryCalls++;return Primary;}));
        Assert.Equal(1,primaryCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidMonitorFromCursorIsNormalizedToNoSelection(bool physical)
    {
        int logical=0;
        Assert.Equal(IntPtr.Zero,MonitorSelection.FromCursor(()=> (physical,-1200,40),
            ()=>{logical++;return (true,-1200,40);},
            (x,y)=>{Assert.Equal(-1200,x);Assert.Equal(40,y);return new IntPtr(-1);}));
        Assert.Equal(physical?0:1,logical);
    }
}
