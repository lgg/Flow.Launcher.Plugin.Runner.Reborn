using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace RunnerReborn.Tests;

public class PlacementPollingTests
{
    private static WindowPlacementService.Window W(int handle,int pid=42,long start=123) => new(new IntPtr(handle),pid,start,@"C:\fixture.exe","FixtureWindow");

    [Fact] public async Task WaitsForTwoConsecutiveObservations()
    {
        var w=W(10);
        var sequence=new Queue<WindowPlacementService.Window?>(new WindowPlacementService.Window?[]{null,w,null,w,w});
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>sequence.Dequeue(),()=>Task.CompletedTask,()=>false,5);
        Assert.Equal(w,result);
        Assert.Empty(sequence);
    }

    [Fact] public async Task ReusedHandleDoesNotCountAsStable()
    {
        var old=W(10,42,123); var replacement=W(10,43,124);
        var sequence=new Queue<WindowPlacementService.Window?>(new[]{old,replacement,replacement});
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>sequence.Dequeue(),()=>Task.CompletedTask,()=>false,3);
        Assert.Equal(replacement,result);
        Assert.Empty(sequence);
    }

    [Fact] public async Task BoundedObservationCountAndTimeout()
    {
        int calls=0;
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>{calls++;return null;},()=>Task.CompletedTask,()=>false,4);
        Assert.Null(result);
        Assert.Equal(4,calls);
        bool timedOut=false;
        result=await PlacementPolling.WaitForStableWindowAsync(()=>throw new InvalidOperationException(),()=>{timedOut=true;return Task.CompletedTask;},()=>timedOut,4);
        Assert.Null(result);
    }

    [Fact] public async Task CancellationPreventsObservation()
    {
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>
            PlacementPolling.WaitForStableWindowAsync(()=>throw new InvalidOperationException(),()=>Task.CompletedTask,()=>false,5,cts.Token));
    }

    [Fact] public void BatchConsoleIsNotTheTarget()
    {
        var console=W(5) with { ClassName="ConsoleWindowClass" };
        Assert.True(WindowPlacementService.IsIntermediateConsole(console,@"C:\code.cmd"));
        Assert.False(WindowPlacementService.IsIntermediateConsole(console,@"C:\Windows\System32\cmd.exe"));
        Assert.False(WindowPlacementService.IsIntermediateConsole(W(5),@"C:\code.cmd"));
    }
    [Fact] public async Task TimeoutDuringObservationDoesNotSelectWindow()
    {
        var w=W(10);
        int calls=0;
        bool expired=false;
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>
        {
            if (++calls==2) expired=true;
            return w;
        },()=>Task.CompletedTask,()=>expired,4);
        Assert.Null(result);
        Assert.Equal(2,calls);
    }
    [Fact] public async Task ChangedClassOnSameHandleRestartsStabilityCheck()
    {
        var old=W(10) with {ClassName="SplashWindow"};
        var replacement=W(10) with {ClassName="MainWindow"};
        var sequence=new Queue<WindowPlacementService.Window?>(new[]{old,replacement,replacement});
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>sequence.Dequeue(),()=>Task.CompletedTask,()=>false,3);
        Assert.Equal(replacement,result);
        Assert.Empty(sequence);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task UnknownWindowClassCannotEstablishStability(string? className)
    {
        var unknown=W(10) with {ClassName=className};
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>unknown,
            ()=>Task.CompletedTask,()=>false,3);
        Assert.Null(result);
    }

    [Fact] public async Task FailedClassReadBreaksConsecutiveObservations()
    {
        var known=W(10);
        var unknown=known with {ClassName=null};
        var sequence=new Queue<WindowPlacementService.Window?>(new[]{known,unknown,known,known});
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>sequence.Dequeue(),
            ()=>Task.CompletedTask,()=>false,4);
        Assert.Equal(known,result);
        Assert.Empty(sequence);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationDuringDelayOrObservationCannotReturnStableCandidate(bool duringDelay)
    {
        using var cts=new CancellationTokenSource();
        int reads=0,delays=0;
        var w=W(10);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>
            PlacementPolling.WaitForStableWindowAsync(()=>
            {
                reads++;
                if(!duringDelay && reads==2)cts.Cancel();
                return w;
            },()=>
            {
                delays++;
                if(duringDelay && delays==2)cts.Cancel();
                return Task.CompletedTask;
            },()=>false,4,cts.Token));
        Assert.Equal(2,delays);
        Assert.Equal(duringDelay?1:2,reads);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task NonpositiveObservationBudgetDoesNotPoll(int maximum)
    {
        Assert.Null(await PlacementPolling.WaitForStableWindowAsync(
            ()=>throw new InvalidOperationException("No observation"),
            ()=>throw new InvalidOperationException("No delay"),
            ()=>throw new InvalidOperationException("No clock read"),maximum));
    }

    [Fact] public async Task SameHandleAndPidWithDifferentCreationTimeRestartsStability()
    {
        var old=W(10,42,123);
        var newer=W(10,42,124);
        var sequence=new Queue<WindowPlacementService.Window?>(new[]{old,newer,newer});
        Assert.Equal(newer,await PlacementPolling.WaitForStableWindowAsync(
            ()=>sequence.Dequeue(),()=>Task.CompletedTask,()=>false,3));
        Assert.Empty(sequence);
    }

    [Fact] public async Task ExpiredBudgetBeforeFirstDelayDoesNotPoll()
    {
        Assert.Null(await PlacementPolling.WaitForStableWindowAsync(
            ()=>throw new InvalidOperationException("No observation"),
            ()=>throw new InvalidOperationException("No delay"),()=>true,4));
    }

    [Theory]
    [InlineData("zero-hwnd",false)]
    [InlineData("zero-hwnd",true)]
    [InlineData("zero-pid",false)]
    [InlineData("zero-pid",true)]
    [InlineData("negative-pid",false)]
    [InlineData("negative-pid",true)]
    [InlineData("zero-start",false)]
    [InlineData("zero-start",true)]
    [InlineData("negative-start",false)]
    [InlineData("negative-start",true)]
    [InlineData("null-class",false)]
    [InlineData("null-class",true)]
    [InlineData("empty-class",false)]
    [InlineData("empty-class",true)]
    [InlineData("nul-class",false)]
    [InlineData("nul-class",true)]
    public async Task RepeatedMalformedIdentityCannotEstablishStability(string mode,bool recover)
    {
        var valid=W(10);
        var invalid=mode switch
        {
            "zero-hwnd"=>valid with {Handle=IntPtr.Zero},
            "zero-pid"=>valid with {Pid=0},
            "negative-pid"=>valid with {Pid=-1},
            "zero-start"=>valid with {Started=0},
            "negative-start"=>valid with {Started=-1},
            "null-class"=>valid with {ClassName=null},
            "empty-class"=>valid with {ClassName=""},
            _=>valid with {ClassName="Fixture\0Window"}
        };
        var sequence=new Queue<WindowPlacementService.Window?>(recover?
            new[]{valid,invalid,invalid,valid,valid}:new[]{invalid,invalid});
        int count=sequence.Count;
        var result=await PlacementPolling.WaitForStableWindowAsync(()=>sequence.Dequeue(),
            ()=>Task.CompletedTask,()=>false,count);
        Assert.Equal(recover?valid:null,result);
        Assert.Empty(sequence);
        Assert.False(WindowPlacementService.HasValidWindowIdentity(invalid));
        Assert.True(WindowPlacementService.HasValidWindowIdentity(valid));
    }

}
