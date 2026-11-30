using System;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace RunnerReborn.Tests;

public class PlacementCoordinatorTests
{
    [Fact] public void NewLaunchCancelsOldAndPreventsOldMove()
    {
        string key=Guid.NewGuid().ToString();
        using var first=PlacementCoordinator.Begin(key);
        using var second=PlacementCoordinator.Begin(key.ToUpperInvariant());
        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(first.TryRun(()=>throw new InvalidOperationException(),out _));
        Assert.True(second.TryRun(()=>true,out bool moved));
        Assert.True(moved);
        first.Dispose();
        Assert.True(second.TryRun(()=>false,out moved));
        Assert.False(moved);
    }

    [Fact] public void SystemDefaultSupersedesOnlyMatchingApplication()
    {
        string key=Guid.NewGuid().ToString();
        using var first=PlacementCoordinator.Begin(key);
        using var other=PlacementCoordinator.Begin(key+"-other");
        PlacementCoordinator.Supersede(key);
        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(other.Token.IsCancellationRequested);
        Assert.True(other.TryRun(()=>true,out _));
    }
}
