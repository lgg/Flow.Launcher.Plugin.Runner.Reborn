using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class PlacementOrchestrationTests
{
    private static readonly int RootPid=int.MaxValue-10;
    private static readonly int ChildPid=int.MaxValue-11;
    private static readonly int ForeignPid=int.MaxValue-12;
    private const string Exe=@"C:\fixture\app.exe";
    private static Window W(int handle,int pid,long start=200,string? path=Exe,string cls="MainWindow") =>
        new(new IntPtr(handle),pid,start,path,cls);
    private static LaunchSnapshot Snapshot(params Window[] before)=>
        new(new Target("fixture-monitor",IntPtr.Zero),before.ToDictionary(w=>w.Handle),new IntPtr(99),100);

    private sealed class Harness
    {
        public (int Pid,long Started) Root=(RootPid,150);
        public Dictionary<int,int>? Parents=new(){[RootPid]=0};
        public Dictionary<int,long> Times=new(){[RootPid]=150};
        public IntPtr Foreground=new(1);
        public bool Exited;
        public Window[] Windows=Array.Empty<Window>();
        public Func<IEnumerable<Window>>? Observe;
        public bool MoveResult=true;
        public bool ConfirmResult=true;
        public bool Expired;
        public List<Window> Moves=new();
        public List<string> MoveDevices=new();
        public List<Window> ConfirmedWindows=new();
        public List<string> ConfirmDevices=new();
        public List<string> Reports=new();
        public int ConfirmCalls;
        public int Observations;
        public PlacementOperations Ops()=>new()
        {
            Root=_=>Root,
            Parents=()=>Parents,
            CreationTime=pid=>Times.GetValueOrDefault(pid),
            Foreground=()=>Foreground,
            HasExited=_=>Exited,
            Windows=()=>{Observations++;return Observe?.Invoke() ?? Windows;},
            Move=(w,device)=>{MoveDevices.Add(device);Moves.Add(w);return MoveResult;},
            Confirm=(w,device,token)=>{ConfirmCalls++;ConfirmedWindows.Add(w);ConfirmDevices.Add(device);return Task.FromResult(ConfirmResult);},
            Delay=_=>Task.CompletedTask,
            TimedOut=()=>Expired
        };
        public async Task Place(LaunchSnapshot snapshot,string exe=Exe,bool existing=false,PlacementCoordinator.Lease? lease=null,Action<string>? report=null)
        {
            await PlaceCoreAsync(snapshot,null,exe,existing,report ?? Reports.Add,Ops(),lease);
            Assert.All(MoveDevices,device=>Assert.Equal(snapshot.Target.Device,device));
            Assert.All(ConfirmDevices,device=>Assert.Equal(snapshot.Target.Device,device));
            Assert.All(ConfirmedWindows,window=>Assert.Equal(Assert.Single(Moves),window));
        }
    }

    [Fact] public async Task RemoteSupersessionDuringRealConfirmationSuppressesStaleDiagnostic()
    {
        using var parent=RemotePlacementGuard.Create();
        using var helper=RemotePlacementGuard.Open(parent.Token);
        Assert.NotNull(helper);
        var entered=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reports=new List<string>();
        int moves=0;
        var ops=new PlacementOperations
        {
            Root=_=>(RootPid,150),
            Parents=()=>new(){[RootPid]=0},
            CreationTime=_=>150,
            Foreground=()=>new IntPtr(1),
            HasExited=_=>false,
            Windows=()=>new[]{W(1,RootPid,150)},
            Move=(_,_)=>{moves++;return true;},
            Delay=_=>Task.CompletedTask,
            Confirm=async (_,_,token)=>{
                entered.TrySetResult(true);
                await Task.Delay(Timeout.Infinite,token);
                return false;
            }
        };
        var running=PlaceCoreAsync(Snapshot(),null,Exe,false,reports.Add,ops,remoteGuard:helper);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(parent.Supersede());
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1,moves);
        Assert.Empty(reports);
    }

    [Fact] public async Task VerifiedNewRootWinsOverUnrelatedForeground()
    {
        var h=new Harness();
        var root=W(1,RootPid,150);
        h.Windows=new[]{root,W(2,ForeignPid)};
        h.Foreground=new IntPtr(2);
        await h.Place(Snapshot());
        Assert.Equal(root,Assert.Single(h.Moves));
        Assert.Equal(2,h.Observations);
        Assert.Equal(1,h.ConfirmCalls);
        Assert.Empty(h.Reports);
    }

    [Fact] public async Task VerifiedDescendantSurvivesIntermediateExitBetweenPolls()
    {
        var h=new Harness();
        int intermediate=ChildPid-1;
        h.Parents=new(){[RootPid]=0,[intermediate]=RootPid,[ChildPid]=intermediate};
        h.Times=new(){[RootPid]=150,[intermediate]=160,[ChildPid]=170};
        var child=W(1,ChildPid,170);
        h.Observe=()=>
        {
            h.Parents=new(){[RootPid]=0,[ChildPid]=intermediate};
            h.Times.Remove(intermediate);
            return new[]{child};
        };
        await h.Place(Snapshot());
        Assert.Equal(child,Assert.Single(h.Moves));
    }

    [Fact] public async Task RecycledParentAndBatchConsoleNeverBecomeTarget()
    {
        var h=new Harness();
        h.Parents=new(){[RootPid]=0,[ChildPid]=RootPid};
        h.Times=new(){[RootPid]=150,[ChildPid]=170};
        var console=W(1,RootPid,150,@"C:\Windows\System32\cmd.exe","ConsoleWindowClass");
        var child=W(2,ChildPid,170,@"C:\fixture\gui.exe");
        h.Windows=new[]{console,child};
        h.Foreground=console.Handle;
        await h.Place(Snapshot(),@"C:\fixture\script.cmd");
        Assert.Equal(child,Assert.Single(h.Moves));

        var invalid=new Harness();
        invalid.Parents=new(){[RootPid]=0,[ChildPid]=RootPid};
        invalid.Times=new(){[RootPid]=500,[ChildPid]=170};
        invalid.Windows=new[]{child};
        await invalid.Place(Snapshot(),@"C:\fixture\script.cmd");
        Assert.Empty(invalid.Moves);
        Assert.Contains("No safely identifiable",Assert.Single(invalid.Reports));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExistingActivationRequiresOptInAfterBrokerExit(bool optIn)
    {
        var h=new Harness{Exited=true};
        var existing=W(1,ForeignPid,50);
        h.Windows=new[]{existing};
        await h.Place(Snapshot(existing),existing:optIn);
        Assert.Equal(optIn?1:0,h.Moves.Count);
        if (!optIn) Assert.Contains("No safely identifiable",Assert.Single(h.Reports));
    }

    [Fact] public async Task MissingShellRootReportsWithoutEnumeratingWindows()
    {
        var h=new Harness{Root=(0,0)};
        await h.Place(Snapshot(),"https://example.com");
        Assert.Equal(0,h.Observations);
        Assert.Contains("unavailable for this shell launch",Assert.Single(h.Reports));
    }

    [Fact] public async Task NewlyStartedForegroundShellRootCanBePlaced()
    {
        var h=new Harness();
        var root=W(1,RootPid,150,@"C:\fixture\viewer.exe");
        h.Windows=new[]{root};
        await h.Place(Snapshot(),@"C:\fixture\document.pdf");
        Assert.Equal(root,Assert.Single(h.Moves));
    }

    [Theory]
    [InlineData(false,true,"Could not move")]
    [InlineData(true,false,"did not remain")]
    public async Task NativeMoveAndConfirmationFailuresAreDistinguished(bool move,bool confirm,string message)
    {
        var h=new Harness{MoveResult=move,ConfirmResult=confirm};
        h.Windows=new[]{W(1,RootPid,150)};
        await h.Place(Snapshot());
        Assert.Single(h.Moves);
        Assert.Equal(move?1:0,h.ConfirmCalls);
        Assert.Contains(message,Assert.Single(h.Reports));
    }

    [Fact] public async Task SuccessfulLeaseMoveReleasesLeaseAndSupersedesNoOtherRequest()
    {
        var h=new Harness();
        h.Windows=new[]{W(1,RootPid,150)};
        using var ticket=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin("placement-fixture-lease",ticket)!;
        await h.Place(Snapshot(),lease:lease);
        Assert.Single(h.Moves);
        Assert.False(lease.TryRun(()=>true,out _));
    }

    [Fact] public async Task SupersededLeaseDoesNotObserveMoveOrReport()
    {
        var h=new Harness();
        using var ticket=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin("placement-fixture-cancel",ticket)!;
        using var newer=PlacementCoordinator.Register();
        Assert.True(PlacementCoordinator.Supersede("placement-fixture-cancel",newer));
        await h.Place(Snapshot(),lease:lease);
        Assert.Equal(0,h.Observations);
        Assert.Empty(h.Moves);
        Assert.Empty(h.Reports);
    }

    [Fact] public async Task FailedObservationAndThrowingDiagnosticsDoNotFaultPlacementTask()
    {
        var h=new Harness{Observe=()=>throw new InvalidOperationException("fixture observation")};
        await h.Place(Snapshot(),report:message=>
        {
            h.Reports.Add(message);
            throw new InvalidOperationException("fixture logger");
        });
        Assert.Contains("fixture observation",Assert.Single(h.Reports));
        Assert.Empty(h.Moves);
    }

    [Fact] public async Task TimeBudgetStopsObservationBeforeMove()
    {
        var h=new Harness();
        h.Observe=()=>{h.Expired=true;return new[]{W(1,RootPid,150)};};
        await h.Place(Snapshot());
        Assert.Empty(h.Moves);
        Assert.Equal(1,h.Observations);
        Assert.Contains("No safely identifiable",Assert.Single(h.Reports));
    }

    [Fact] public async Task PublicNativeEntryPointWithNoIdentifiableShellRootIsSafe()
    {
        var reports=new List<string>();
        await PlaceAsync(Snapshot(),null,"https://example.com",false,reports.Add);
        Assert.Contains("unavailable for this shell launch",Assert.Single(reports));
    }

    [Fact] public void NativeProcessIdentityAndParentSnapshotReadOnlyCurrentProcess()
    {
        using var current=Process.GetCurrentProcess();
        Assert.True(Started(current)>0);
        Assert.Equal(Started(current),ReadCreationTime(current.Id));
        var identity=ProcessIdentity((uint)current.Id);
        Assert.Equal(Started(current),identity.Started);
        Assert.False(string.IsNullOrWhiteSpace(identity.Path));
        Assert.Equal(current.MainModule!.FileName,identity.Path,ignoreCase:true);
        Assert.False(ProcessHasExited(current));
        Assert.True(ProcessHasExited(null));
        using var unassociated=new Process();
        Assert.False(ProcessHasExited(unassociated));
        Assert.Equal(0,Started(unassociated));
        Assert.Equal(0,ReadCreationTime(-1));
        Assert.Equal(0,ProcessIdentity(0).Started);
        var parents=ProcessParents();
        Assert.NotNull(parents);
        Assert.True(parents!.ContainsKey(current.Id));
    }

    [Fact] public async Task SupersedingDuringSecondObservationPreventsMoveAndDiagnostics()
    {
        var h=new Harness();
        string key=Guid.NewGuid().ToString();
        using var first=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,first)!;
        using var newer=PlacementCoordinator.Register();
        bool superseded=false;
        h.Observe=()=>
        {
            if(h.Observations==2)superseded=PlacementCoordinator.Supersede(key,newer);
            return new[]{W(1,RootPid,150)};
        };
        await h.Place(Snapshot(),lease:lease);
        Assert.True(superseded);
        Assert.Equal(2,h.Observations);
        Assert.Empty(h.Moves);
        Assert.Empty(h.Reports);
        Assert.False(lease.TryRun(()=>true,out _));
    }

    [Fact] public async Task SupersedingDuringConfirmationSuppressesStaleWarning()
    {
        string key=Guid.NewGuid().ToString();
        using var first=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,first)!;
        using var newer=PlacementCoordinator.Register();
        var reports=new List<string>();
        int moves=0,confirmations=0;
        bool superseded=false,observedCancellation=false;
        var operations=new PlacementOperations
        {
            Root=_=>(RootPid,150),
            Parents=()=>new(){[RootPid]=0},
            CreationTime=_=>150,
            Foreground=()=>new IntPtr(1),
            HasExited=_=>false,
            Windows=()=>new[]{W(1,RootPid,150)},
            Move=(_,_)=>{moves++;return true;},
            Confirm=(_,_,token)=>
            {
                confirmations++;
                superseded=PlacementCoordinator.Supersede(key,newer);
                observedCancellation=token.IsCancellationRequested;
                return Task.FromResult(false);
            },
            Delay=_=>Task.CompletedTask,
            TimedOut=()=>false
        };
        await PlaceCoreAsync(Snapshot(),null,Exe,false,reports.Add,operations,lease);
        Assert.Equal(1,moves);
        Assert.Equal(1,confirmations);
        Assert.True(superseded);
        Assert.True(observedCancellation);
        Assert.Empty(reports);
        Assert.False(lease.TryRun(()=>true,out _));
    }

    [Fact] public async Task MissingParentSnapshotCannotAuthorizeUnverifiedChild()
    {
        var h=new Harness{Parents=null};
        h.Windows=new[]{W(1,ChildPid,170)};
        await h.Place(Snapshot());
        Assert.Empty(h.Moves);
        Assert.Contains("No safely identifiable",Assert.Single(h.Reports));
    }

    [Theory]
    [InlineData("success",1,0)]
    [InlineData("move-failed",1,1)]
    [InlineData("confirm-failed",1,1)]
    [InlineData("no-window",0,1)]
    [InlineData("root-failure",0,1)]
    [InlineData("move-exception",1,1)]
    [InlineData("confirmation-exception",1,1)]
    [InlineData("cancelled",0,0)]
    public async Task PlacementAlwaysReleasesTransferredProcessAndLease(string mode,int expectedMoves,int expectedWarnings)
    {
        var process=new TrackingProcess();
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,ticket)!;
        using var newer=PlacementCoordinator.Register();
        if(mode=="cancelled") Assert.True(PlacementCoordinator.Supersede(key,newer));
        var reports=new List<string>();
        int moves=0,rootCalls=0;
        Process? observedProcess=null;
        var operations=new PlacementOperations
        {
            Root=p=>
            {
                rootCalls++;
                observedProcess=p;
                if(mode=="root-failure")throw new InvalidOperationException("fixture root");
                return (RootPid,150);
            },
            Parents=()=>new(){[RootPid]=0},
            CreationTime=_=>150,
            Foreground=()=>new IntPtr(1),
            HasExited=_=>false,
            Windows=()=>mode=="no-window"?Array.Empty<Window>():new[]{W(1,RootPid,150)},
            Move=(_,_)=>{moves++;if(mode=="move-exception")throw new InvalidOperationException("fixture move");return mode!="move-failed";},
            Confirm=(_,_,_)=>mode=="confirmation-exception"?Task.FromException<bool>(new IOException("fixture confirmation")):Task.FromResult(mode!="confirm-failed"),
            Delay=_=>Task.CompletedTask,
            TimedOut=()=>false
        };
        await PlaceCoreAsync(Snapshot(),process,Exe,false,reports.Add,operations,lease);
        Assert.Equal(expectedMoves,moves);
        Assert.Equal(expectedWarnings,reports.Count);
        Assert.Equal(mode=="cancelled"?0:1,rootCalls);
        if(mode!="cancelled")Assert.Same(process,observedProcess);
        if(expectedWarnings!=0)
        {
            string expected=mode switch
            {
                "move-failed"=>"Could not move",
                "confirm-failed"=>"did not remain",
                "no-window"=>"No safely identifiable",
                "root-failure"=>"fixture root",
                "move-exception"=>"fixture move",
                "confirmation-exception"=>"fixture confirmation",
                _=>throw new InvalidOperationException("Unexpected warning case")
            };
            Assert.Contains(expected,Assert.Single(reports));
        }
        Assert.Equal(1,process.DisposeCalls);
        Assert.False(lease.TryRun(()=>true,out _));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public async Task ProcessDisposalFailureCannotRetainLeaseOrFaultPlacement(bool canceled,bool throwingDiagnostic)
    {
        var process=new TrackingProcess{ThrowOnDispose=true};
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,ticket)!;
        using var newer=PlacementCoordinator.Register();
        if(canceled)Assert.True(PlacementCoordinator.Supersede(key,newer));
        var h=new Harness{Windows=new[]{W(1,RootPid,150)}};
        int reports=0;
        string? message=null;
        await PlaceCoreAsync(Snapshot(),process,Exe,false,text=>
        {
            reports++;message=text;
            if(throwingDiagnostic)throw new IOException("fixture logging failure");
        },h.Ops(),lease);
        Assert.Equal(1,process.DisposeCalls);
        Assert.Equal(canceled?0:1,h.Moves.Count);
        Assert.Equal(canceled?0:1,reports);
        if(!canceled)Assert.Contains("fixture disposal failure",message);
        Assert.False(lease.TryRun(()=>true,out _));
        using var next=PlacementCoordinator.Begin(key,newer)!;
        Assert.True(next.TryRun(()=>true,out bool moved));
        Assert.True(moved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task InvalidClassOnStrongRootCannotMaskVerifiedDescendant(string? invalidClass)
    {
        var h=new Harness
        {
            Parents=new(){[RootPid]=0,[ChildPid]=RootPid},
            Times=new(){[RootPid]=150,[ChildPid]=170},
            Windows=new[]{W(1,RootPid,150) with {ClassName=invalidClass},W(2,ChildPid,170)}
        };
        await h.Place(Snapshot());
        Assert.Equal(ChildPid,Assert.Single(h.Moves).Pid);
        Assert.Empty(h.Reports);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task OriginalOwnedProcessHandlePreservesCreationIdentityAfterExit(int code)
    {
        // Only start a finite, fixture-owned command; no UAC or GUI movement.
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"))
        {
            UseShellExecute=false,CreateNoWindow=true
        };
        info.ArgumentList.Add("/d");info.ArgumentList.Add("/c");
        info.ArgumentList.Add("exit");info.ArgumentList.Add(code.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var child=Process.Start(info) ?? throw new InvalidOperationException("Owned process did not start.");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            long created=Started(child);
            Assert.True(created>0);
            await child.WaitForExitAsync(timeout.Token);
            Assert.Equal(code,child.ExitCode);
            Assert.True(ProcessHasExited(child));
            Assert.Equal(created,Started(child));
        }
        finally
        {
            if(!child.HasExited)
            {
                child.Kill(entireProcessTree:true);
                child.WaitForExit(5000);
            }
        }
    }

    [Theory]
    [InlineData("missing-root",true)]
    [InlineData("unknown-start",true)]
    [InlineData("older-root",true)]
    [InlineData("fresh-live",false)]
    [InlineData("fresh-exited",true)]
    public async Task BrokerActivationRequiresAbsenceOfFreshLiveOrdinaryRoot(string mode,bool expected)
    {
        var h=new Harness();
        h.Root=mode switch
        {
            "missing-root"=>(0,0L),
            "unknown-start"=>(RootPid,0L),
            "older-root"=>(RootPid,50L),
            _=>(RootPid,150L)
        };
        h.Exited=mode=="fresh-exited";
        var activated=W(1,ForeignPid,50);
        h.Windows=new[]{activated};
        await h.Place(Snapshot());
        Assert.Equal(expected?1:0,h.Moves.Count);
        if(expected)Assert.Equal(activated,Assert.Single(h.Moves));
        else Assert.Contains("No safely identifiable",Assert.Single(h.Reports));
    }

    [Fact]
    public async Task DefaultPlacementTimeBudgetCanCompleteBeforeTimeoutWithoutInjectedClock()
    {
        var window=W(1,RootPid,150);
        int reads=0,moves=0,confirmations=0;
        var reports=new List<string>();
        var ops=new PlacementOperations
        {
            Root=_=>(RootPid,150L),Parents=()=>null,Foreground=()=>window.Handle,
            HasExited=_=>false,
            Windows=()=>{reads++;return new[]{window};},
            Move=(w,device)=>{Assert.Equal(window,w);Assert.Equal("fixture-monitor",device);moves++;return true;},
            Confirm=(w,device,token)=>{Assert.Equal(window,w);confirmations++;return Task.FromResult(true);},
            Delay=_=>Task.CompletedTask
        };
        await PlaceCoreAsync(Snapshot(),null,Exe,false,reports.Add,ops);
        Assert.Equal(2,reads);
        Assert.Equal(1,moves);
        Assert.Equal(1,confirmations);
        Assert.Empty(reports);
    }

    // The previous Cobertura run counted an incomplete state-machine branch
    // without an associated source line. All earlier placement orchestration
    // fixtures supplied completed tasks. Force actual suspension at each await
    // independently, including cleanup after asynchronous fault/cancellation.
    [Theory]
    [InlineData("poll-success")]
    [InlineData("poll-fault")]
    [InlineData("poll-cancel")]
    [InlineData("poll-foreign-cancel")]
    [InlineData("confirm-success")]
    [InlineData("confirm-false")]
    [InlineData("confirm-fault")]
    [InlineData("confirm-cancel")]
    [InlineData("confirm-foreign-cancel")]
    public async Task SuspendedPlacementRetainsLeaseAndProcessUntilAwaitCompletes(string mode)
    {
        bool poll=mode.StartsWith("poll-",StringComparison.Ordinal);
        bool canceled=mode is "poll-cancel" or "confirm-cancel";
        bool foreignCancellation=mode.EndsWith("-foreign-cancel",StringComparison.Ordinal);
        bool fault=mode.EndsWith("-fault",StringComparison.Ordinal);
        var process=new TrackingProcess();
        string key=Guid.NewGuid().ToString();
        using var first=PlacementCoordinator.Register();
        using var lease=PlacementCoordinator.Begin(key,first)!;
        using var newer=PlacementCoordinator.Register();
        var token=lease.Token;
        var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reports=new List<string>();
        var window=W(1,RootPid,150);
        int reads=0,moves=0,confirmations=0,delays=0;
        var ops=new PlacementOperations
        {
            Root=p=>{Assert.Same(process,p);return (RootPid,150L);},
            Parents=()=>null,
            Foreground=()=>window.Handle,
            HasExited=_=>false,
            Windows=()=>{reads++;return new[]{window};},
            Move=(w,device)=>
            {
                Assert.Equal(window,w);
                Assert.Equal("fixture-monitor",device);
                moves++;
                return true;
            },
            Confirm=(w,device,observedToken)=>
            {
                Assert.Equal(window,w);
                Assert.Equal("fixture-monitor",device);
                Assert.Equal(token,observedToken);
                confirmations++;
                return poll?Task.FromResult(true):gate.Task;
            },
            Delay=observedToken=>
            {
                Assert.Equal(token,observedToken);
                delays++;
                return poll?gate.Task:Task.CompletedTask;
            },
            TimedOut=()=>false
        };
        // Invocation itself returns at the incomplete await. The gate is
        // never released until that suspension has been observed.
        var placement=PlaceCoreAsync(Snapshot(),process,Exe,false,reports.Add,ops,lease);
        try
        {
            Assert.False(placement.IsCompleted);
            Assert.Equal(0,process.DisposeCalls);
            Assert.Equal(poll?0:2,reads);
            Assert.Equal(poll?0:1,moves);
            Assert.Equal(poll?0:1,confirmations);
            Assert.Equal(poll?1:2,delays);
            Assert.Empty(reports);
            Assert.True(lease.TryRun(()=>true,out bool retained));
            Assert.True(retained);
            if(canceled)
            {
                Assert.True(PlacementCoordinator.Supersede(key,newer));
                Assert.True(token.IsCancellationRequested);
                gate.SetCanceled(token);
            }
            else if(foreignCancellation)
            {
                // A canceled observation/confirmation is not necessarily our
                // request being superseded. Exercise the false catch filter.
                Assert.False(token.IsCancellationRequested);
                gate.SetCanceled(new CancellationToken(true));
            }
            else if(fault)gate.SetException(new IOException("fixture asynchronous failure"));
            else gate.SetResult(mode!="confirm-false");
            await placement.WaitAsync(TimeSpan.FromSeconds(10));
            bool pollAborted=poll&&(canceled||fault||foreignCancellation);
            Assert.Equal(pollAborted?0:2,reads);
            Assert.Equal(pollAborted?0:1,moves);
            Assert.Equal(pollAborted?0:1,confirmations);
            Assert.Equal(pollAborted?1:2,delays);
            if(fault)Assert.Contains("fixture asynchronous failure",Assert.Single(reports));
            else if(foreignCancellation)
            {
                Assert.False(token.IsCancellationRequested);
                Assert.StartsWith("Window placement failed:",Assert.Single(reports));
            }
            else if(mode=="confirm-false")Assert.Contains("did not remain",Assert.Single(reports));
            else Assert.Empty(reports);
            Assert.Equal(1,process.DisposeCalls);
            Assert.False(lease.TryRun(()=>true,out _));
            using var next=PlacementCoordinator.Begin(key,newer)!;
            Assert.True(next.TryRun(()=>true,out bool active));
            Assert.True(active);
        }
        finally
        {
            // Release the fixture even if an earlier assertion fails.
            gate.TrySetResult(true);
            await placement.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    // Exercise state changes while the polling await is suspended, including
    // normal task completion after cancellation (rather than a canceled task).
    // No real process, monitor or wall-clock polling is required.
    [Theory]
    [InlineData("timeout",false)]
    [InlineData("timeout",true)]
    [InlineData("supersede",true)]
    [InlineData("dispose",true)]
    [InlineData("fault",false)]
    [InlineData("foreign-cancel",false)]
    [InlineData("success",false)]
    [InlineData("success",true)]
    public async Task ResumedPollingRechecksBudgetAndLeaseBeforeMoving(string mode,bool withLease)
    {
        var process=new TrackingProcess();
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var lease=withLease?PlacementCoordinator.Begin(key,ticket):null;
        using var newer=PlacementCoordinator.Register();
        var token=lease?.Token??CancellationToken.None;
        var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reports=new List<string>();
        var window=W(1,RootPid,150);
        bool expired=false;
        int reads=0,moves=0,confirmations=0,delays=0;
        var ops=new PlacementOperations
        {
            Root=p=>{Assert.Same(process,p);return (RootPid,150L);},
            Parents=()=>null,Foreground=()=>window.Handle,HasExited=_=>false,
            Windows=()=>{reads++;return new[]{window};},
            Move=(w,device)=>{Assert.Equal(window,w);Assert.Equal("fixture-monitor",device);moves++;return true;},
            Confirm=(w,device,observed)=>{Assert.Equal(window,w);Assert.Equal("fixture-monitor",device);Assert.Equal(token,observed);confirmations++;return Task.FromResult(true);},
            Delay=observed=>{Assert.Equal(token,observed);delays++;return gate.Task;},
            TimedOut=()=>expired
        };
        var placement=PlaceCoreAsync(Snapshot(),process,Exe,false,reports.Add,ops,lease);
        try
        {
            Assert.False(placement.IsCompleted);
            Assert.Equal(1,delays);
            Assert.Equal(0,reads);
            Assert.Equal(0,process.DisposeCalls);
            if(mode=="timeout")expired=true;
            if(mode=="supersede")
            {
                Assert.True(PlacementCoordinator.Supersede(key,newer));
                Assert.True(token.IsCancellationRequested);
            }
            if(mode=="dispose")
            {
                lease!.Dispose();
                Assert.False(token.IsCancellationRequested);
            }
            if(mode=="fault")gate.SetException(new IOException("fixture resumed polling failure"));
            else if(mode=="foreign-cancel")gate.SetCanceled(new CancellationToken(true));
            else gate.SetResult(true);
            await placement.WaitAsync(TimeSpan.FromSeconds(10));
            bool observed=mode is "dispose" or "success";
            Assert.Equal(observed?2:0,reads);
            Assert.Equal(observed?2:1,delays);
            Assert.Equal(mode=="success"?1:0,moves);
            Assert.Equal(moves,confirmations);
            if(mode=="timeout")Assert.Contains("No safely identifiable",Assert.Single(reports));
            else if(mode=="fault")Assert.Contains("fixture resumed polling failure",Assert.Single(reports));
            else if(mode=="foreign-cancel")Assert.StartsWith("Window placement failed:",Assert.Single(reports));
            else Assert.Empty(reports);
            Assert.Equal(1,process.DisposeCalls);
            if(lease!=null)Assert.False(lease.TryRun(()=>true,out _));
            using var next=PlacementCoordinator.Begin(key,newer)!;
            Assert.True(next.TryRun(()=>true,out bool active));
            Assert.True(active);
        }
        finally
        {
            gate.TrySetResult(true);
            await placement.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public async Task ResumedConfirmationReportsFailureBeforeReleasingProcessAndLease(bool withLease,bool confirmed)
    {
        var process=new TrackingProcess{ThrowOnDispose=true};
        string key=Guid.NewGuid().ToString();
        using var ticket=PlacementCoordinator.Register();
        using var lease=withLease?PlacementCoordinator.Begin(key,ticket):null;
        var token=lease?.Token??CancellationToken.None;
        var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reports=new List<string>();
        var window=W(1,RootPid,150);
        int moves=0,confirmations=0;
        var ops=new PlacementOperations
        {
            Root=p=>{Assert.Same(process,p);return (RootPid,150L);},
            Parents=()=>null,Foreground=()=>window.Handle,HasExited=_=>false,
            Windows=()=>new[]{window},
            Move=(w,device)=>{Assert.Equal(window,w);moves++;return true;},
            Confirm=(w,device,observed)=>{Assert.Equal(window,w);Assert.Equal(token,observed);confirmations++;return gate.Task;},
            Delay=_=>Task.CompletedTask,TimedOut=()=>false
        };
        var placement=PlaceCoreAsync(Snapshot(),process,Exe,false,reports.Add,ops,lease);
        try
        {
            Assert.False(placement.IsCompleted);
            Assert.Equal(1,moves);
            Assert.Equal(1,confirmations);
            Assert.Equal(0,process.DisposeCalls);
            Assert.Empty(reports);
            gate.SetResult(confirmed);
            await placement.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(1,process.DisposeCalls);
            if(confirmed)Assert.Contains("fixture disposal failure",Assert.Single(reports));
            else
            {
                Assert.Equal(2,reports.Count);
                Assert.Contains("did not remain",reports[0]);
                Assert.Contains("fixture disposal failure",reports[1]);
            }
            if(lease!=null)Assert.False(lease.TryRun(()=>true,out _));
        }
        finally
        {
            gate.TrySetResult(true);
            await placement.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }
}
