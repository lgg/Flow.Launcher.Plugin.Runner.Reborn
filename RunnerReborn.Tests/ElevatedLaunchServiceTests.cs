using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class ElevatedLaunchServiceTests
{
    private sealed class Fixture
    {
        internal bool FileAvailable=true,DirectoryAvailable=true,SnapshotFails,StartFails,WarnPlacement;
        internal string? AvailableDirectory;
        internal List<ProcessStartInfo> Starts=new();
        internal List<(string Message,string Title,uint Type)> Notices=new();
        internal int SnapshotCalls,HintCalls,PlacementCalls;
        internal bool? MoveExisting;
        internal string? PlacementDevice;
        internal int? StartsAtPlacement;
        internal ElevatedLaunchService.Operations Ops()=>new()
        {
            FileExists=_=>FileAvailable,
            DirectoryExists=dir=>DirectoryAvailable || dir==AvailableDirectory,
            Start=start=>
            {
                if(StartFails)throw new IOException("fixture process start failed");
                Starts.Add(start);return null;
            },
            Snapshot=target=>
            {
                SnapshotCalls++;
                if(SnapshotFails)throw new InvalidOperationException("fixture snapshot unavailable");
                return new WindowPlacementService.LaunchSnapshot(target,new Dictionary<IntPtr,WindowPlacementService.Window>(),IntPtr.Zero);
            },
            PositionHint=(start,snapshot)=>{HintCalls++;},
            Place=(snapshot,process,executable,move,report)=>
            {
                PlacementCalls++;
                MoveExisting=move;
                PlacementDevice=snapshot.Target.Device;
                StartsAtPlacement=Starts.Count;
                if(WarnPlacement)report("fixture move refused");
                process?.Dispose();
                return Task.CompletedTask;
            }
        };
        internal Task<int> Run(string[] args)=>ElevatedLaunchService.RunAsync(args,(m,t,k)=>Notices.Add((m,t,k)),Ops());
    }
    private static string[] Request(string monitor="",string executable=@"C:\fixture\app.exe",string directory=@"C:\work",bool move=false)=>
        new HelperLaunchRequest(monitor,executable,"argument",directory,move,false).ToArguments();

    [Fact] public async Task NoMonitorStartsExactlyOneChildWithoutRequestingAnotherElevation()
    {
        var f=new Fixture();
        Assert.Equal(0,await f.Run(Request()));
        var start=Assert.Single(f.Starts);
        Assert.Equal(@"C:\fixture\app.exe",start.FileName);
        Assert.Equal("argument",start.Arguments);
        Assert.Equal(@"C:\work",start.WorkingDirectory);
        Assert.Equal("",start.Verb);
        Assert.Equal(0,f.SnapshotCalls);
        Assert.Equal(0,f.HintCalls);
        Assert.Equal(0,f.PlacementCalls);
        Assert.Empty(f.Notices);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ElevatedDirectoryFallbackIsReportedWithoutPreventingValidLaunch(bool fallback)
    {
        var f=new Fixture{DirectoryAvailable=false,AvailableDirectory=fallback?@"C:\fixture":null};
        Assert.Equal(0,await f.Run(Request()));
        Assert.Equal(fallback?@"C:\fixture":"",Assert.Single(f.Starts).WorkingDirectory);
        var notice=Assert.Single(f.Notices);
        Assert.Equal(0x30u,notice.Type);
        Assert.Contains(fallback?@"Using: C:\fixture":"Windows will use",notice.Message);
    }

    [Fact] public async Task SnapshotFailureStillStartsChildAndReportsNoPlacement()
    {
        var f=new Fixture{SnapshotFails=true};
        Assert.Equal(0,await f.Run(Request("display")));
        Assert.Single(f.Starts);
        Assert.Equal(1,f.SnapshotCalls);
        Assert.Equal(1,f.HintCalls);
        Assert.Equal(0,f.PlacementCalls);
        Assert.Contains("without relocation",Assert.Single(f.Notices).Message);
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,true)]
    public async Task PlacementRunsOnlyAfterChildStartsAndPassesOptInAndWarning(bool move,bool warn)
    {
        var f=new Fixture{WarnPlacement=warn};
        Assert.Equal(0,await f.Run(Request("display",move:move)));
        Assert.Single(f.Starts);
        Assert.Equal(1,f.SnapshotCalls);
        Assert.Equal(1,f.HintCalls);
        Assert.Equal(1,f.PlacementCalls);
        Assert.Equal(move,f.MoveExisting!.Value);
        Assert.Equal("display",f.PlacementDevice);
        Assert.Equal(1,f.StartsAtPlacement);
        if(warn)Assert.Contains("application may already be running",Assert.Single(f.Notices).Message);
        else Assert.Empty(f.Notices);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("missing")]
    [InlineData("start")]
    public async Task InvalidRequestsMissingFilesAndProcessErrorsReturnFailure(string mode)
    {
        var f=new Fixture{FileAvailable=mode!="missing",StartFails=mode=="start"};
        Assert.Equal(1,await f.Run(mode=="invalid"?new[]{"invalid"}:Request()));
        Assert.Empty(f.Starts);
        Assert.Equal(0,f.PlacementCalls);
        Assert.Equal(0x10u,Assert.Single(f.Notices).Type);
    }

    [Fact] public async Task BatchChildPreservesJsonValuesAndUsesHiddenConsoleWrapper()
    {
        var f=new Fixture();
        var expansion=CommandArguments.FormatBatch("{0}",new[]{"two words"});
        var request=new HelperLaunchRequest("",@"C:\fixture\script.cmd",expansion.Arguments,@"C:\work",false,true,expansion.Environment);
        Assert.Equal(0,await f.Run(request.ToArguments()));
        var start=Assert.Single(f.Starts);
        Assert.False(start.UseShellExecute);
        Assert.True(start.CreateNoWindow);
        Assert.Equal("two words",start.Environment["RUNNER_REBORN_ARG_0"]);
        Assert.Equal(request.Executable,start.Environment[BatchEnvironment.FileVariable]);
    }

    [Fact] public async Task UnsupportedUncBatchDirectoryWithoutLocalFallbackFailsBeforeStart()
    {
        var f=new Fixture{DirectoryAvailable=false};
        Assert.Equal(1,await f.Run(Request(executable:@"\\server\share\script.cmd",directory:@"\\server\share")));
        Assert.Empty(f.Starts);
        Assert.Contains("UNC",Assert.Single(f.Notices).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ElevatedLaunchWithoutUsableSnapshotDisposesProcess(bool snapshotFails)
    {
        var process=new TrackingProcess();
        var notices=new List<(string Message,uint Type)>();
        var hints=new List<WindowPlacementService.LaunchSnapshot?>();
        int snapshotCalls=0,placeCalls=0;
        var ops=new ElevatedLaunchService.Operations
        {
            FileExists=_=>true,DirectoryExists=_=>true,
            Start=_=>process,
            Snapshot=_=>{snapshotCalls++;throw new IOException("fixture snapshot");},
            PositionHint=(_,snapshot)=>hints.Add(snapshot),
            Place=(_,_,_,_,_)=>{placeCalls++;throw new InvalidOperationException("No relocation");}
        };
        Assert.Equal(0,await ElevatedLaunchService.RunAsync(Request(snapshotFails?"display":""),(m,_,t)=>notices.Add((m,t)),ops));
        Assert.Equal(1,process.DisposeCalls);
        Assert.Equal(snapshotFails?1:0,notices.Count);
        Assert.Equal(snapshotFails?1:0,snapshotCalls);
        Assert.Equal(snapshotFails?1:0,hints.Count);
        Assert.All(hints,hint=>Assert.Null(hint));
        Assert.Equal(0,placeCalls);
    }

    [Fact] public async Task ElevatedLaunchTransfersProcessToPlacementAfterSuccessfulStart()
    {
        var process=new TrackingProcess();
        bool started=false;
        bool? startedAtHint=null,startedAtPlacement=null;
        int? disposalsAtPlacement=null;
        var hints=new List<WindowPlacementService.LaunchSnapshot?>();
        var notices=new List<string>();
        Process? transferred=null;
        var ops=new ElevatedLaunchService.Operations
        {
            FileExists=_=>true,DirectoryExists=_=>true,
            Start=_=>{started=true;return process;},
            Snapshot=target=>new WindowPlacementService.LaunchSnapshot(target,new Dictionary<IntPtr,WindowPlacementService.Window>(),IntPtr.Zero),
            PositionHint=(_,snapshot)=>{startedAtHint=started;hints.Add(snapshot);},
            Place=(snapshot,p,exe,move,report)=>
            {
                startedAtPlacement=started;
                transferred=p;
                disposalsAtPlacement=process.DisposeCalls;
                p?.Dispose();
                return Task.CompletedTask;
            }
        };
        Assert.Equal(0,await ElevatedLaunchService.RunAsync(Request("display"),(message,_,_)=>notices.Add(message),ops));
        Assert.Same(process,transferred);
        Assert.Equal(1,process.DisposeCalls);
        Assert.Equal(false,startedAtHint);
        Assert.Equal(true,startedAtPlacement);
        Assert.Equal(0,disposalsAtPlacement);
        Assert.NotNull(Assert.Single(hints));
        Assert.Empty(notices);
    }

    [Theory]
    [InlineData("hint")]
    [InlineData("synchronous-place")]
    [InlineData("faulted-place")]
    [InlineData("canceled-place")]
    [InlineData("disposal-no-monitor")]
    [InlineData("disposal-no-snapshot")]
    public async Task PostPreparationOrOptionalPlacementFailureDoesNotMisreportSuccessfulChildLaunch(string mode)
    {
        var notices=new List<(string Message,string Title,uint Type)>();
        bool noMonitor=mode=="disposal-no-monitor";
        bool noSnapshot=mode=="disposal-no-snapshot";
        var process=new TrackingProcess{ThrowOnDispose=noMonitor||noSnapshot};
        int starts=0,placements=0;
        Process? handedOff=null;
        var ops=new ElevatedLaunchService.Operations
        {
            FileExists=_=>true,DirectoryExists=_=>true,
            Snapshot=target=>noSnapshot?throw new IOException("fixture snapshot"):new WindowPlacementService.LaunchSnapshot(target,new Dictionary<IntPtr,WindowPlacementService.Window>(),IntPtr.Zero),
            PositionHint=(start,_) =>
            {
                if(mode=="hint")
                {
                    start.Arguments="partially modified";
                    throw new IOException("fixture hint");
                }
            },
            Start=start=>
            {
                starts++;Assert.Equal("argument",start.Arguments);
                Assert.Equal("",start.Verb);return process;
            },
            Place=(snapshot,p,exe,move,report)=>
            {
                placements++;handedOff=p;
                if(mode=="synchronous-place")throw new IOException("fixture placement startup");
                p!.Dispose();
                return mode switch
                {
                    "faulted-place"=>Task.FromException(new IOException("fixture worker fault")),
                    "canceled-place"=>Task.FromCanceled(new System.Threading.CancellationToken(true)),
                    _=>Task.CompletedTask
                };
            }
        };
        Assert.Equal(0,await ElevatedLaunchService.RunAsync(Request(noMonitor?"":"display"),(m,t,k)=>notices.Add((m,t,k)),ops));
        Assert.Equal(1,starts);
        Assert.Equal(1,process.DisposeCalls);
        Assert.Equal(noMonitor||noSnapshot?0:1,placements);
        Assert.Same(noMonitor||noSnapshot?null:process,handedOff);
        Assert.Equal(noSnapshot?2:1,notices.Count);
        Assert.All(notices,n=>Assert.Equal(0x30u,n.Type));
        string fragment=mode switch
        {
            "hint"=>"fixture hint",
            "synchronous-place"=>"fixture placement startup",
            "faulted-place"=>"fixture worker fault",
            "canceled-place"=>"worker failed",
            _=>"fixture disposal failure"
        };
        Assert.Contains(notices,n=>n.Message.Contains(fragment));
    }

    [Theory]
    [InlineData("invalid-request",false)]
    [InlineData("invalid-request",true)]
    [InlineData("missing-file",false)]
    [InlineData("missing-file",true)]
    [InlineData("start-failure",false)]
    [InlineData("start-failure",true)]
    [InlineData("directory-fallback",false)]
    [InlineData("directory-fallback",true)]
    [InlineData("snapshot-failure",false)]
    [InlineData("snapshot-failure",true)]
    [InlineData("hint-failure",false)]
    [InlineData("hint-failure",true)]
    [InlineData("placement-start",false)]
    [InlineData("placement-start",true)]
    [InlineData("placement-task",false)]
    [InlineData("placement-task",true)]
    [InlineData("disposal",false)]
    [InlineData("disposal",true)]
    public async Task NotificationFailureCannotChangeActualLaunchOutcome(string mode,bool throws)
    {
        bool fail=mode is "invalid-request" or "missing-file" or "start-failure";
        bool monitor=mode is "snapshot-failure" or "hint-failure" or "placement-start" or "placement-task";
        int startCalls=0;
        var notices=new List<uint>();
        var process=new TrackingProcess{ThrowOnDispose=mode=="disposal"};
        var ops=new ElevatedLaunchService.Operations
        {
            FileExists=_=>mode!="missing-file",
            DirectoryExists=p=>mode!="directory-fallback"||p==@"C:\fixture",
            Start=start=>
            {
                startCalls++;
                if(mode=="start-failure")throw new IOException("start failed");
                if(mode=="directory-fallback")Assert.Equal(@"C:\fixture",start.WorkingDirectory);
                return process;
            },
            Snapshot=target=>mode=="snapshot-failure"?throw new IOException("snapshot failed"):
                new WindowPlacementService.LaunchSnapshot(target,new Dictionary<IntPtr,WindowPlacementService.Window>(),IntPtr.Zero),
            PositionHint=(_,_)=>{if(mode=="hint-failure")throw new IOException("hint failed");},
            Place=(_,p,_,_,_)=>
            {
                if(mode=="placement-start")throw new IOException("placement start failed");
                p!.Dispose();
                return mode=="placement-task"?Task.FromException(new IOException("worker failed")):Task.CompletedTask;
            }
        };
        var args=mode=="invalid-request"?Array.Empty<string>():Request(monitor?"display":"");
        int result=await ElevatedLaunchService.RunAsync(args,(message,title,type)=>
        {
            notices.Add(type);
            if(throws)throw new IOException("fixture notification failed");
        },ops);
        Assert.Equal(fail?1:0,result);
        Assert.Equal(mode is "invalid-request" or "missing-file"?0:1,startCalls);
        Assert.Equal(fail?0:1,process.DisposeCalls);
        Assert.Equal(fail?0x10u:0x30u,Assert.Single(notices));
    }

    [Theory]
    [InlineData("generic","-w new",false,false)]
    [InlineData("generic","-w new",true,false)]
    [InlineData("generic","--window=-2",false,false)]
    [InlineData("generic","--window=-2",true,false)]
    [InlineData("generic","--unknown -w new",false,false)]
    [InlineData("generic","--unknown -w new",true,false)]
    [InlineData("generic","-w named",false,false)]
    [InlineData("generic","-w named",true,true)]
    [InlineData("generic","new-tab pwsh -w new",false,false)]
    [InlineData("generic","new-tab pwsh -w new",true,true)]
    [InlineData("generic","-w 0",false,false)]
    [InlineData("generic","-w 0",true,true)]
    [InlineData("stable","-w new",false,false)]
    [InlineData("stable","-w new",true,false)]
    [InlineData("stable","--window=-2",false,false)]
    [InlineData("stable","--window=-2",true,false)]
    [InlineData("stable","--unknown -w new",false,false)]
    [InlineData("stable","--unknown -w new",true,false)]
    [InlineData("stable","-w named",false,false)]
    [InlineData("stable","-w named",true,true)]
    [InlineData("stable","new-tab pwsh -w new",false,false)]
    [InlineData("stable","new-tab pwsh -w new",true,true)]
    [InlineData("stable","-w 0",false,false)]
    [InlineData("stable","-w 0",true,true)]
    [InlineData("preview","-w new",false,false)]
    [InlineData("preview","-w new",true,false)]
    [InlineData("preview","--window=-2",false,false)]
    [InlineData("preview","--window=-2",true,false)]
    [InlineData("preview","--unknown -w new",false,false)]
    [InlineData("preview","--unknown -w new",true,false)]
    [InlineData("preview","-w named",false,false)]
    [InlineData("preview","-w named",true,true)]
    [InlineData("preview","new-tab pwsh -w new",false,false)]
    [InlineData("preview","new-tab pwsh -w new",true,true)]
    [InlineData("preview","-w 0",false,false)]
    [InlineData("preview","-w 0",true,true)]
    [InlineData("ordinary","-w new",false,false)]
    [InlineData("ordinary","-w new",true,true)]
    [InlineData("ordinary","--window=-2",false,false)]
    [InlineData("ordinary","--window=-2",true,true)]
    [InlineData("ordinary","--unknown -w new",false,false)]
    [InlineData("ordinary","--unknown -w new",true,true)]
    [InlineData("ordinary","-w named",false,false)]
    [InlineData("ordinary","-w named",true,true)]
    [InlineData("ordinary","new-tab pwsh -w new",false,false)]
    [InlineData("ordinary","new-tab pwsh -w new",true,true)]
    [InlineData("ordinary","-w 0",false,false)]
    [InlineData("ordinary","-w 0",true,true)]
    public async Task ElevatedPlacementIndependentlyEnforcesTerminalExistingWindowPolicy(string kind,string arguments,bool requested,bool expected)
    {
        string aliases=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps");
        string executable=kind switch
        {
            "generic"=>Path.Combine(aliases,"wt.exe"),
            "stable"=>Path.Combine(aliases,"Microsoft.WindowsTerminal_8wekyb3d8bbwe","wt.exe"),
            "preview"=>Path.Combine(aliases,"Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe","wt.exe"),
            _=>@"C:\fixture\wt.exe"
        };
        var fixture=new Fixture();
        var request=new HelperLaunchRequest("display",executable,arguments,@"C:\work",requested,false);
        Assert.Equal(0,await fixture.Run(request.ToArguments()));
        var start=Assert.Single(fixture.Starts);
        Assert.Equal(executable,start.FileName);
        Assert.Equal(arguments,start.Arguments);
        Assert.Equal(1,fixture.PlacementCalls);
        Assert.Equal(expected,fixture.MoveExisting!.Value);
        Assert.Empty(fixture.Notices);
    }


    [Fact]
    public async Task NativeDefaultOperationsRejectInvalidRequestBeforeAnyLaunch()
    {
        var notices=new List<(string Message,string Title,uint Type)>();
        int code=await ElevatedLaunchService.RunAsync(Array.Empty<string>(),(m,t,k)=>notices.Add((m,t,k)));
        Assert.Equal(1,code);
        Assert.Equal(0x10u,Assert.Single(notices).Type);
    }
}
