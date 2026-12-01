using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class WindowMoveTests
{
    private static readonly Window Candidate=new(new IntPtr(101),42,123,@"C:\fixture.exe","Main");
    private static readonly IntPtr Source=new(11),TargetMonitor=new(12),PriorDpi=new(44);
    private static Rect R(int l,int t,int r,int b)=>new(){Left=l,Top=t,Right=r,Bottom=b};

    private sealed class NativeFixture
    {
        public bool Same=true,Info=true,Placement=true,RectAvailable=true,Minimized,Maximized,Write=true;
        public IntPtr Resolve=TargetMonitor,Current=Source,Dpi=PriorDpi;
        public Rect WindowRect=R(100,100,900,700);
        public Rect WorkspaceRect=R(80,60,880,660);
        public List<IntPtr> DpiCalls=new();
        public (int X,int Y,int Width,int Height,uint Flags)? Position;
        public WindowPlacementService.Placement? Restored;
        public int DelayCalls;
        public Func<IntPtr>? MonitorSequence;
        public Func<bool>? SameSequence;
        public Func<IntPtr>? ResolveSequence;
        public MoveOperations Ops()=>new()
        {
            SetDpi=value=>{DpiCalls.Add(value);return Dpi;},
            StillSame=_=>SameSequence?.Invoke() ?? Same,
            Resolve=_=>ResolveSequence?.Invoke() ?? Resolve,
            MonitorForWindow=(_,_)=>MonitorSequence?.Invoke() ?? Current,
            MonitorInfo=(IntPtr handle,out MonitorInfo info)=>
            {
                info=handle==Source
                    ?new MonitorInfo{Bounds=R(0,0,1920,1080),Work=R(20,40,1920,1040),Device="source"}
                    :new MonitorInfo{Bounds=R(-1280,0,0,1024),Work=R(-1280,30,0,980),Device="target"};
                return Info;
            },
            GetPlacement=(IntPtr handle,ref WindowPlacementService.Placement placement)=>
            {
                Assert.Equal(Marshal.SizeOf<WindowPlacementService.Placement>(),placement.Length);
                placement.ShowCmd=Maximized?3:Minimized?2:1;
                placement.Flags=2;
                placement.Normal=WorkspaceRect;
                return Placement;
            },
            Minimized=_=>Minimized,
            Maximized=_=>Maximized,
            GetRect=(IntPtr handle,out Rect rect)=>{rect=WindowRect;return RectAvailable;},
            SetPosition=(handle,after,x,y,width,height,flags)=>
            {
                Assert.Equal(Candidate.Handle,handle);
                Assert.Equal(IntPtr.Zero,after);
                Position=(x,y,width,height,flags);
                return Write;
            },
            SetPlacement=(IntPtr handle,ref WindowPlacementService.Placement placement)=>
            {
                Assert.Equal(Candidate.Handle,handle);
                Restored=placement;
                return Write;
            },
            Delay=token=>{token.ThrowIfCancellationRequested();DelayCalls++;return Task.CompletedTask;}
        };
    }

    [Fact] public void NormalWindowPreservesRelativePositionAndUsesNonActivatingAsyncMove()
    {
        var f=new NativeFixture();
        Assert.True(TryMoveCore(Candidate,"target",f.Ops()));
        Assert.Equal((-1200,90,800,600,0x4014u),f.Position!.Value);
        Assert.Null(f.Restored);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},f.DpiCalls);
    }

    [Theory]
    [InlineData(true,false,2)]
    [InlineData(false,true,3)]
    public void MinimizedAndMaximizedWindowsPreserveStateAndTranslateWorkspaceCoordinates(bool minimized,bool maximized,int show)
    {
        var f=new NativeFixture{Minimized=minimized,Maximized=maximized};
        Assert.True(TryMoveCore(Candidate,"target",f.Ops()));
        Assert.Null(f.Position);
        var placement=f.Restored!.Value;
        Assert.Equal(show,placement.ShowCmd);
        Assert.Equal(6,placement.Flags);
        Assert.Equal(R(-1200,60,-400,660),placement.Normal);
    }

    [Theory]
    [InlineData("identity")]
    [InlineData("no-target")]
    [InlineData("no-source")]
    [InlineData("monitor-info")]
    [InlineData("placement")]
    [InlineData("rect")]
    [InlineData("geometry")]
    public void FailedNativePrerequisitesNeverIssueMove(string failure)
    {
        var f=new NativeFixture();
        switch(failure)
        {
            case "identity": f.Same=false;break;
            case "no-target": f.Resolve=IntPtr.Zero;break;
            case "no-source": f.Current=IntPtr.Zero;break;
            case "monitor-info": f.Info=false;break;
            case "placement": f.Placement=false;break;
            case "rect": f.RectAvailable=false;break;
            case "geometry": f.WindowRect=R(10,10,10,10);break;
        }
        Assert.False(TryMoveCore(Candidate,"target",f.Ops()));
        Assert.Null(f.Position);
        Assert.Null(f.Restored);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},f.DpiCalls);
    }

    [Fact] public void AlreadyOnTargetNeedsNoRelocationAndFailedDpiChangeIsNotRestored()
    {
        var f=new NativeFixture{Current=TargetMonitor,Dpi=IntPtr.Zero};
        Assert.True(TryMoveCore(Candidate,"target",f.Ops()));
        Assert.Null(f.Position);
        Assert.Null(f.Restored);
        Assert.Equal(new[]{new IntPtr(-4)},f.DpiCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeWriteFailurePropagatesWithoutLosingDpiContext(bool maximized)
    {
        var f=new NativeFixture{Write=false,Maximized=maximized};
        Assert.False(TryMoveCore(Candidate,"target",f.Ops()));
        Assert.Equal(maximized,f.Restored.HasValue);
        Assert.Equal(!maximized,f.Position.HasValue);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},f.DpiCalls);
    }

    [Fact] public async Task ConfirmationRequiresTwoConsecutiveObservationsOnTarget()
    {
        var monitors=new Queue<IntPtr>(new[]{TargetMonitor,Source,TargetMonitor,TargetMonitor});
        var f=new NativeFixture{MonitorSequence=()=>monitors.Dequeue()};
        Assert.True(await ConfirmMonitorCoreAsync(Candidate,"target",CancellationToken.None,f.Ops()));
        Assert.Equal(4,f.DelayCalls);
        Assert.Empty(monitors);
        Assert.Equal(8,f.DpiCalls.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConfirmationFailsForMissingTargetOrWrongMonitor(bool targetMissing)
    {
        var f=new NativeFixture{Resolve=targetMissing?IntPtr.Zero:TargetMonitor,Current=Source};
        Assert.False(await ConfirmMonitorCoreAsync(Candidate,"target",CancellationToken.None,f.Ops()));
        Assert.Equal(5,f.DelayCalls);
    }

    [Fact] public async Task ConfirmationStopsWhenIdentityChanges()
    {
        int calls=0;
        var f=new NativeFixture{Current=TargetMonitor,SameSequence=()=>++calls==1};
        Assert.False(await ConfirmMonitorCoreAsync(Candidate,"target",CancellationToken.None,f.Ops()));
        Assert.Equal(2,f.DelayCalls);
        Assert.Equal(2,f.DpiCalls.Count);
    }

    [Fact] public async Task ConfirmationHonorsCancellation()
    {
        var f=new NativeFixture();
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>
            ConfirmMonitorCoreAsync(Candidate,"target",cts.Token,f.Ops()));
        Assert.Empty(f.DpiCalls);
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public void IdentityChangeWhileReadingGeometryPreventsEitherNativeWrite(bool minimized,bool maximized)
    {
        int identities=0;
        var f=new NativeFixture{Minimized=minimized,Maximized=maximized,SameSequence=()=>++identities==1};
        Assert.False(TryMoveCore(Candidate,"target",f.Ops()));
        Assert.Equal(2,identities);
        Assert.Null(f.Position);
        Assert.Null(f.Restored);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},f.DpiCalls);
    }

    [Theory]
    [InlineData("before-delay",0,0,0)]
    [InlineData("during-delay",1,0,0)]
    [InlineData("during-identity",1,1,0)]
    [InlineData("during-monitor",2,2,4)]
    public async Task ConfirmationCancellationCannotReturnSuccessOrPerformMoreNativeReads(
        string mode,int expectedDelays,int expectedIdentities,int expectedDpiCalls)
    {
        using var cts=new CancellationTokenSource();
        int delays=0,identities=0,monitors=0;
        var dpi=new List<IntPtr>();
        if(mode=="before-delay")cts.Cancel();
        var ops=new MoveOperations
        {
            Delay=_=>{delays++;if(mode=="during-delay")cts.Cancel();return Task.CompletedTask;},
            StillSame=_=>{identities++;if(mode=="during-identity")cts.Cancel();return true;},
            SetDpi=value=>{dpi.Add(value);return PriorDpi;},
            Resolve=_=>TargetMonitor,
            MonitorForWindow=(_,_)=>
            {
                monitors++;
                if(mode=="during-monitor"&&monitors==2)cts.Cancel();
                return TargetMonitor;
            }
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>
            ConfirmMonitorCoreAsync(Candidate,"target",cts.Token,ops));
        Assert.Equal(expectedDelays,delays);
        Assert.Equal(expectedIdentities,identities);
        Assert.Equal(expectedDpiCalls,dpi.Count);
        if(mode=="during-monitor")
            Assert.Equal(new[]{new IntPtr(-4),PriorDpi,new IntPtr(-4),PriorDpi},dpi);
        else Assert.Equal(0,monitors);
    }

    [Fact] public async Task ConfirmationRestoresDpiOnNativeFailure()
    {
        var dpi=new List<IntPtr>();
        var ops=new MoveOperations
        {
            Delay=_=>Task.CompletedTask,
            StillSame=_=>true,
            SetDpi=value=>{dpi.Add(value);return PriorDpi;},
            Resolve=_=>throw new InvalidOperationException("fixture monitor disappeared")
        };
        await Assert.ThrowsAsync<InvalidOperationException>(()=>
            ConfirmMonitorCoreAsync(Candidate,"target",CancellationToken.None,ops));
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},dpi);
    }

    [Fact] public void UnavailableTargetMonitorDetailsStopAfterSuccessfulSourceRead()
    {
        var reads=new List<IntPtr>();
        var dpi=new List<IntPtr>();
        var ops=new MoveOperations
        {
            SetDpi=value=>{dpi.Add(value);return PriorDpi;},
            StillSame=_=>true,
            Resolve=_=>TargetMonitor,
            MonitorForWindow=(_,_)=>Source,
            MonitorInfo=(IntPtr handle,out MonitorInfo info)=>
            {
                reads.Add(handle);
                info=new MonitorInfo{Bounds=R(0,0,100,100),Work=R(0,0,100,100)};
                return handle==Source;
            },
            GetPlacement=(IntPtr h,ref WindowPlacementService.Placement placement)=>
                throw new InvalidOperationException("No placement read with missing target")
        };
        Assert.False(TryMoveCore(Candidate,"target",ops));
        Assert.Equal(new[]{Source,TargetMonitor},reads);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},dpi);
    }

    [Theory]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public void InvalidRestoreRectangleDoesNotMoveMinimizedOrMaximizedWindow(bool minimized,bool maximized)
    {
        var f=new NativeFixture{Minimized=minimized,Maximized=maximized,WorkspaceRect=R(80,60,80,60)};
        Assert.False(TryMoveCore(Candidate,"target",f.Ops()));
        Assert.Null(f.Position);
        Assert.Null(f.Restored);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},f.DpiCalls);
    }

    [Theory]
    [InlineData("identity")]
    [InlineData("resolve")]
    [InlineData("monitor")]
    [InlineData("geometry")]
    [InlineData("write")]
    public void ThrowingNativeMoveAdapterStillRestoresDpi(string failure)
    {
        var dpi=new List<IntPtr>();
        InvalidOperationException Error()=>new("fixture "+failure);
        var ops=new MoveOperations
        {
            SetDpi=value=>{dpi.Add(value);return PriorDpi;},
            StillSame=_=>failure=="identity"?throw Error():true,
            Resolve=_=>failure=="resolve"?throw Error():TargetMonitor,
            MonitorForWindow=(_,_)=>failure=="monitor"?throw Error():Source,
            MonitorInfo=(IntPtr h,out MonitorInfo info)=>
            {
                info=new MonitorInfo{Bounds=R(0,0,100,100),Work=R(0,0,100,100)};
                return true;
            },
            GetPlacement=(IntPtr h,ref WindowPlacementService.Placement placement)=>true,
            Minimized=_=>false,
            Maximized=_=>false,
            GetRect=(IntPtr h,out Rect rect)=>
            {
                rect=R(0,0,50,50);
                if(failure=="geometry")throw Error();
                return true;
            },
            SetPosition=(_,_,_,_,_,_,_)=>throw Error()
        };
        Assert.Equal("fixture "+failure,Assert.Throws<InvalidOperationException>(()=>TryMoveCore(Candidate,"target",ops)).Message);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},dpi);
    }

    [Theory]
    [InlineData(0L,0L,true)]
    [InlineData(2147483547L,0L,true)]
    [InlineData(2147483548L,0L,false)]
    [InlineData(-2147483648L,0L,true)]
    [InlineData(-2147483649L,0L,false)]
    [InlineData(0L,2147483547L,true)]
    [InlineData(0L,2147483548L,false)]
    [InlineData(0L,-2147483648L,true)]
    [InlineData(0L,-2147483649L,false)]
    [InlineData(4294967295L,0L,false)]
    [InlineData(0L,-4294967295L,false)]
    [InlineData(long.MinValue,0L,false)]
    [InlineData(long.MaxValue,0L,false)]
    [InlineData(0L,long.MinValue,false)]
    [InlineData(0L,long.MaxValue,false)]
    public void WorkspaceTranslationRejectsCoordinatesOutsideInt32WithoutWrapping(long dx,long dy,bool valid)
    {
        var translated=TranslateRect(R(0,0,100,100),dx,dy);
        Assert.Equal(valid,translated.HasValue);
        if(valid)Assert.Equal(R((int)dx,(int)dy,(int)(dx+100),(int)(dy+100)),translated!.Value);
    }

    [Theory]
    [InlineData(false,2)]
    [InlineData(false,3)]
    [InlineData(true,2)]
    [InlineData(true,3)]
    public void OverflowInEitherWorkspaceConversionNeverIssuesNativeWrite(bool destination,int show)
    {
        var dpi=new List<IntPtr>();
        int writes=0;
        var sourceInfo=new MonitorInfo
        {
            Bounds=destination?R(0,0,200,200):R(0,0,100,100),
            Work=destination?R(0,0,200,200):R(100,0,200,100)
        };
        var targetInfo=new MonitorInfo
        {
            Bounds=destination?R(int.MaxValue-10,0,int.MaxValue,200):R(0,0,200,200),
            Work=R(0,0,200,200)
        };
        var ops=new MoveOperations
        {
            SetDpi=value=>{dpi.Add(value);return PriorDpi;},
            StillSame=_=>true,Resolve=_=>TargetMonitor,MonitorForWindow=(_,_)=>Source,
            MonitorInfo=(IntPtr handle,out MonitorInfo info)=>{info=handle==Source?sourceInfo:targetInfo;return true;},
            GetPlacement=(IntPtr handle,ref WindowPlacementService.Placement placement)=>
            {
                placement.ShowCmd=show;
                placement.Normal=destination?R(20,0,40,20):R(int.MaxValue-60,0,int.MaxValue-20,20);
                return true;
            },
            Minimized=_=>show==2,Maximized=_=>show==3,
            GetRect=(IntPtr handle,out Rect rect)=>throw new InvalidOperationException("Restore rectangle expected"),
            SetPosition=(_,_,_,_,_,_,_)=>{writes++;return true;},
            SetPlacement=(IntPtr handle,ref WindowPlacementService.Placement placement)=>{writes++;return true;}
        };
        Assert.False(TryMoveCore(Candidate,"target",ops));
        Assert.Equal(0,writes);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},dpi);
    }

    [Theory]
    [InlineData("alternating",false,5)]
    [InlineData("reconnect",true,3)]
    [InlineData("missing",true,4)]
    [InlineData("wrong-monitor",true,4)]
    [InlineData("last-observation",false,5)]
    public async Task ConfirmationRequiresConsecutiveMatchesOnTheSameResolvedMonitor(string mode,bool expected,int observations)
    {
        var other=new IntPtr(13);
        IntPtr[] targets=mode switch
        {
            "alternating"=>new[]{TargetMonitor,other,TargetMonitor,other,TargetMonitor},
            "reconnect"=>new[]{TargetMonitor,other,other},
            "missing"=>new[]{TargetMonitor,IntPtr.Zero,other,other},
            "wrong-monitor"=>new[]{TargetMonitor,TargetMonitor,other,other},
            _=>new[]{IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,TargetMonitor,other}
        };
        int reads=0;
        var f=new NativeFixture
        {
            ResolveSequence=()=>targets[reads++],
            MonitorSequence=()=>mode=="wrong-monitor"&&reads==2?Source:targets[reads-1]
        };
        Assert.Equal(expected,await ConfirmMonitorCoreAsync(Candidate,"target",CancellationToken.None,f.Ops()));
        Assert.Equal(observations,reads);
        Assert.Equal(observations,f.DelayCalls);
        Assert.Equal(observations*2,f.DpiCalls.Count);
    }

    [Theory]
    [InlineData("target-changed",1)]
    [InlineData("target-changed",2)]
    [InlineData("target-changed",3)]
    [InlineData("target-missing",1)]
    [InlineData("target-missing",2)]
    [InlineData("target-missing",3)]
    [InlineData("source-changed",1)]
    [InlineData("source-changed",2)]
    [InlineData("source-changed",3)]
    [InlineData("source-missing",1)]
    [InlineData("source-missing",2)]
    [InlineData("source-missing",3)]
    [InlineData("minimized-changed",1)]
    [InlineData("minimized-changed",2)]
    [InlineData("minimized-changed",3)]
    [InlineData("maximized-changed",1)]
    [InlineData("maximized-changed",2)]
    [InlineData("maximized-changed",3)]
    public void InterveningMonitorOrWindowStateChangePreventsStaleNativeWrite(string mode,int initialState)
    {
        int targets=0,sources=0,minimized=0,maximized=0,writes=0,identities=0;
        var dpi=new List<IntPtr>();
        bool Minimized()=>++minimized==1 || mode!="minimized-changed" ? initialState==2 : initialState!=2;
        bool Maximized()=>++maximized==1 || mode!="maximized-changed" ? initialState==3 : initialState!=3;
        var ops=new MoveOperations
        {
            SetDpi=value=>{dpi.Add(value);return PriorDpi;},
            StillSame=_=>{identities++;return true;},
            Resolve=_=>++targets==1?TargetMonitor:mode=="target-changed"?new IntPtr(13):
                mode=="target-missing"?IntPtr.Zero:TargetMonitor,
            MonitorForWindow=(_,_)=>++sources==1?Source:mode=="source-changed"?new IntPtr(14):
                mode=="source-missing"?IntPtr.Zero:Source,
            MonitorInfo=(IntPtr h,out MonitorInfo info)=>
            {
                info=h==Source
                    ?new MonitorInfo{Bounds=R(0,0,100,100),Work=R(0,0,100,100)}
                    :new MonitorInfo{Bounds=R(100,0,200,100),Work=R(100,0,200,100)};
                return true;
            },
            GetPlacement=(IntPtr h,ref WindowPlacementService.Placement placement)=>
            {
                placement.ShowCmd=initialState;
                placement.Normal=R(10,10,50,50);
                return true;
            },
            Minimized=_=>Minimized(),
            Maximized=_=>Maximized(),
            GetRect=(IntPtr h,out Rect rect)=>{rect=R(10,10,50,50);return true;},
            SetPosition=(_,_,_,_,_,_,_)=>{writes++;return true;},
            SetPlacement=(IntPtr h,ref WindowPlacementService.Placement placement)=>{writes++;return true;}
        };
        Assert.False(TryMoveCore(Candidate,"target",ops));
        Assert.Equal(0,writes);
        Assert.Equal(1,identities);
        Assert.Equal(2,targets);
        Assert.Equal(new[]{new IntPtr(-4),PriorDpi},dpi);
    }
}
