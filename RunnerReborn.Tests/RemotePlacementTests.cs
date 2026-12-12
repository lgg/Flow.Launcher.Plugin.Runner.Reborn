using System;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class RemotePlacementTests
{
    [Fact]
    public void LaterRequestCancelsOpenedHelperWithoutAffectingOtherTargets()
    {
        var coordinator=new RemotePlacementCoordinator();
        Assert.True(coordinator.Advance("app",1,true,out var token));
        using var helper=RemotePlacementGuard.Open(token!);
        Assert.NotNull(helper);
        Assert.True(helper!.TryRun(()=>true,out bool first));Assert.True(first);
        Assert.True(coordinator.Advance("other",2,false,out _));
        Assert.True(helper.IsCurrent);
        Assert.True(coordinator.Advance("app",3,false,out _));
        Assert.False(helper.IsCurrent);
        Assert.False(helper.TryRun(()=>throw new InvalidOperationException(),out _));
        Assert.False(coordinator.Advance("app",2,true,out _));
        Assert.Null(RemotePlacementGuard.Open("invalid"));
    }
}
