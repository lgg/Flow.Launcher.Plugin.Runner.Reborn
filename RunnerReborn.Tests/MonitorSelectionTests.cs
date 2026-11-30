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
}
