using System;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class RemotePlacementTests
{
    [Fact]
    public async Task SupersedingRemoteGuardCancelsConfirmationWait()
    {
        using var parent=RemotePlacementGuard.Create();
        using var helper=RemotePlacementGuard.Open(parent.Token);
        Assert.NotNull(helper);
        using var watch=helper!.WatchCancellation();
        Assert.False(watch.Token.IsCancellationRequested);
        var wait=Task.Delay(Timeout.Infinite,watch.Token);
        Assert.True(parent.Supersede());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>wait.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(watch.Token.IsCancellationRequested);
        using var alreadyCancelled=helper.WatchCancellation();
        Assert.True(alreadyCancelled.Token.IsCancellationRequested);
    }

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
