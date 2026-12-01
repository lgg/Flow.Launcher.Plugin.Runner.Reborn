using System;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace RunnerReborn.Tests;

public class PlacementCoordinatorTests
{
    [Fact] public void NewLaunchCancelsOldAndPreventsOldMove()
    {
        string key=Guid.NewGuid().ToString();
        using var firstTicket=PlacementCoordinator.Register();
        using var first=PlacementCoordinator.Begin(key,firstTicket)!;
        using var secondTicket=PlacementCoordinator.Register();
        using var second=PlacementCoordinator.Begin(key.ToUpperInvariant(),secondTicket)!;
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
        using var firstTicket=PlacementCoordinator.Register();
        using var first=PlacementCoordinator.Begin(key,firstTicket)!;
        using var otherTicket=PlacementCoordinator.Register();
        using var other=PlacementCoordinator.Begin(key+"-other",otherTicket)!;
        using var newer=PlacementCoordinator.Register();
        Assert.True(PlacementCoordinator.Supersede(key,newer));
        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(other.Token.IsCancellationRequested);
        Assert.True(other.TryRun(()=>true,out _));
    }

    [Fact] public void SlowOlderPreparationDoesNotCancelNewerRequest()
    {
        string key=Guid.NewGuid().ToString();
        using var older=PlacementCoordinator.Register();
        using var newer=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,newer)!;
        Assert.Null(PlacementCoordinator.Begin(key,older));
        Assert.False(PlacementCoordinator.Supersede(key,older));
        Assert.False(lease.Token.IsCancellationRequested);
    }

    [Fact] public void CompletedNewerRequestStillSupersedesPendingOlderPreparation()
    {
        string key=Guid.NewGuid().ToString();
        using var older=PlacementCoordinator.Register();
        using (var newer=PlacementCoordinator.Register())
        using (var lease=PlacementCoordinator.Begin(key,newer)!) { }
        Assert.Null(PlacementCoordinator.Begin(key,older));
        Assert.False(PlacementCoordinator.Supersede(key,older));
    }

    [Fact] public void CompletedSystemDefaultLaunchStillSupersedesPendingOlderPlacement()
    {
        string key=Guid.NewGuid().ToString();
        using var older=PlacementCoordinator.Register();
        using (var newer=PlacementCoordinator.Register())
            Assert.True(PlacementCoordinator.Supersede(key,newer));
        Assert.Null(PlacementCoordinator.Begin(key,older));
    }
    [Fact] public void RecheckBeforeHelperLaunchRejectsSupersededRequest()
    {
        string key=Guid.NewGuid().ToString();
        using var older=PlacementCoordinator.Register();
        Assert.True(PlacementCoordinator.Supersede(key,older));
        using (var newer=PlacementCoordinator.Register())
        using (var lease=PlacementCoordinator.Begin(key,newer)!)
        {
            Assert.False(PlacementCoordinator.Supersede(key,older));
            Assert.False(lease.Token.IsCancellationRequested);
        }
        // A newer completed request must still win until the older ticket ends.
        Assert.False(PlacementCoordinator.Supersede(key,older));
    }

    [Fact] public void ReplacingLeaseWithSameTicketDoesNotLeaveOldLeaseCurrent()
    {
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var first=PlacementCoordinator.Begin(key,ticket)!;
        using var second=PlacementCoordinator.Begin(key,ticket)!;
        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(first.TryRun(()=>throw new InvalidOperationException("Old lease"),out bool moved));
        Assert.False(moved);
        first.Dispose();first.Dispose();
        Assert.True(second.TryRun(()=>true,out moved));
        Assert.True(moved);
    }

    [Fact] public void TicketDisposalDoesNotInvalidateAlreadyTransferredLease()
    {
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,ticket)!;
        ticket.Dispose();
        Assert.Throws<ObjectDisposedException>(()=>PlacementCoordinator.Begin(key,ticket));
        Assert.Throws<ObjectDisposedException>(()=>PlacementCoordinator.Supersede(key,ticket));
        Assert.True(lease.TryRun(()=>true,out bool moved));
        Assert.True(moved);
        lease.Dispose();
        Assert.False(lease.TryRun(()=>throw new InvalidOperationException("Disposed lease"),out moved));
        Assert.False(moved);
    }

    [Fact] public void ThrowingMoveOperationDoesNotInvalidateCurrentLease()
    {
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,ticket)!;
        Assert.Throws<InvalidOperationException>(()=>lease.TryRun(()=>throw new InvalidOperationException("fixture"),out _));
        Assert.True(lease.TryRun(()=>true,out bool moved));
        Assert.True(moved);
    }

    [Theory]
    [InlineData("begin","begin",false)]
    [InlineData("begin","begin",true)]
    [InlineData("begin","supersede",false)]
    [InlineData("begin","supersede",true)]
    [InlineData("begin","throw",false)]
    [InlineData("begin","throw",true)]
    [InlineData("begin","dispose",false)]
    [InlineData("begin","dispose",true)]
    [InlineData("supersede","begin",false)]
    [InlineData("supersede","begin",true)]
    [InlineData("supersede","supersede",false)]
    [InlineData("supersede","supersede",true)]
    [InlineData("supersede","throw",false)]
    [InlineData("supersede","throw",true)]
    [InlineData("supersede","dispose",false)]
    [InlineData("supersede","dispose",true)]
    public void ReentrantOrThrowingCancellationCannotOverwriteNewerSlot(string replacement,string callback,bool unrelated)
    {
        string key=Guid.NewGuid().ToString();
        using var older=PlacementCoordinator.Register();
        using var initial=PlacementCoordinator.Begin(key,older)!;
        using var otherTicket=PlacementCoordinator.Register();
        using var other=PlacementCoordinator.Begin(key+"-other",otherTicket)!;
        using var next=PlacementCoordinator.Register();
        using var latest=PlacementCoordinator.Register();
        PlacementCoordinator.Lease? nested=null;
        PlacementCoordinator.Lease? middle=null;
        int callbacks=0;
        using var registration=initial.Token.Register(()=>
        {
            callbacks++;
            string target=unrelated?key+"-other":key;
            if(callback=="begin")nested=PlacementCoordinator.Begin(target,latest);
            else if(callback=="supersede")PlacementCoordinator.Supersede(target,latest);
            else if(callback=="dispose")initial.Dispose();
            else throw new InvalidOperationException("fixture cancellation callback");
        });
        try
        {
            bool nestedWins=!unrelated && (callback=="begin"||callback=="supersede");
            if(replacement=="begin")
            {
                middle=PlacementCoordinator.Begin(key,next);
                Assert.Equal(!nestedWins,middle!=null);
            }
            else Assert.Equal(!nestedWins,PlacementCoordinator.Supersede(key,next));
            Assert.Equal(1,callbacks);
            Assert.True(initial.Token.IsCancellationRequested);
            Assert.False(initial.TryRun(()=>true,out _));
            if(middle!=null)Assert.True(middle.TryRun(()=>true,out _));
            if(nested!=null)Assert.True(nested.TryRun(()=>true,out _));
            Assert.Equal(unrelated && (callback=="begin"||callback=="supersede"),other.Token.IsCancellationRequested);
            Assert.Null(PlacementCoordinator.Begin(key,older));
            if(nestedWins)Assert.False(PlacementCoordinator.Supersede(key,next));
        }
        finally {middle?.Dispose();nested?.Dispose();}
    }

    [Fact]
    public void CancelAfterDisposalIsIdempotentAndCannotAffectReplacement()
    {
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var first=PlacementCoordinator.Begin(key,ticket)!;
        first.Dispose();
        first.Cancel();
        using var next=PlacementCoordinator.Register();
        using var replacement=PlacementCoordinator.Begin(key,next)!;
        first.Cancel();
        Assert.False(replacement.Token.IsCancellationRequested);
        Assert.True(replacement.TryRun(()=>true,out bool moved));
        Assert.True(moved);
    }

    // d737b66 branch 70: a cancellation callback may dispose all tickets
    // and prune the newly published no-lease slot before Supersede returns.
    [Fact]
    public void ReentrantTicketDisposalCanPruneSupersededSlotWithoutBlockingNextInvocation()
    {
        string key=Guid.NewGuid().ToString();
        using var firstTicket=PlacementCoordinator.Register();
        using var first=PlacementCoordinator.Begin(key,firstTicket)!;
        using var next=PlacementCoordinator.Register();
        int calls=0;
        using var registration=first.Token.Register(()=>
        {
            calls++;
            firstTicket.Dispose();
            next.Dispose();
        });
        Assert.False(PlacementCoordinator.Supersede(key,next));
        Assert.Equal(1,calls);
        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(first.TryRun(()=>true,out _));
        using var latest=PlacementCoordinator.Register();
        using var active=PlacementCoordinator.Begin(key,latest)!;
        Assert.NotNull(active);
        Assert.True(active.TryRun(()=>true,out bool moved));
        Assert.True(moved);
    }
}
