using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class LaunchCombinationTests
{
    // All placement/administrator/batch/console/existing-window combinations
    // pass through the real Flow query/action and production launch orchestration.
    // OS launches, UAC, actual monitor discovery and relocation are substituted.
    [Theory]
    [InlineData(PlacementMode.SystemDefault,false,false,false,false)]
    [InlineData(PlacementMode.SystemDefault,false,false,false,true)]
    [InlineData(PlacementMode.SystemDefault,false,false,true,false)]
    [InlineData(PlacementMode.SystemDefault,false,false,true,true)]
    [InlineData(PlacementMode.SystemDefault,false,true,false,false)]
    [InlineData(PlacementMode.SystemDefault,false,true,false,true)]
    [InlineData(PlacementMode.SystemDefault,false,true,true,false)]
    [InlineData(PlacementMode.SystemDefault,false,true,true,true)]
    [InlineData(PlacementMode.SystemDefault,true,false,false,false)]
    [InlineData(PlacementMode.SystemDefault,true,false,false,true)]
    [InlineData(PlacementMode.SystemDefault,true,false,true,false)]
    [InlineData(PlacementMode.SystemDefault,true,false,true,true)]
    [InlineData(PlacementMode.SystemDefault,true,true,false,false)]
    [InlineData(PlacementMode.SystemDefault,true,true,false,true)]
    [InlineData(PlacementMode.SystemDefault,true,true,true,false)]
    [InlineData(PlacementMode.SystemDefault,true,true,true,true)]
    [InlineData(PlacementMode.FlowLauncher,false,false,false,false)]
    [InlineData(PlacementMode.FlowLauncher,false,false,false,true)]
    [InlineData(PlacementMode.FlowLauncher,false,false,true,false)]
    [InlineData(PlacementMode.FlowLauncher,false,false,true,true)]
    [InlineData(PlacementMode.FlowLauncher,false,true,false,false)]
    [InlineData(PlacementMode.FlowLauncher,false,true,false,true)]
    [InlineData(PlacementMode.FlowLauncher,false,true,true,false)]
    [InlineData(PlacementMode.FlowLauncher,false,true,true,true)]
    [InlineData(PlacementMode.FlowLauncher,true,false,false,false)]
    [InlineData(PlacementMode.FlowLauncher,true,false,false,true)]
    [InlineData(PlacementMode.FlowLauncher,true,false,true,false)]
    [InlineData(PlacementMode.FlowLauncher,true,false,true,true)]
    [InlineData(PlacementMode.FlowLauncher,true,true,false,false)]
    [InlineData(PlacementMode.FlowLauncher,true,true,false,true)]
    [InlineData(PlacementMode.FlowLauncher,true,true,true,false)]
    [InlineData(PlacementMode.FlowLauncher,true,true,true,true)]
    [InlineData(PlacementMode.MouseCursor,false,false,false,false)]
    [InlineData(PlacementMode.MouseCursor,false,false,false,true)]
    [InlineData(PlacementMode.MouseCursor,false,false,true,false)]
    [InlineData(PlacementMode.MouseCursor,false,false,true,true)]
    [InlineData(PlacementMode.MouseCursor,false,true,false,false)]
    [InlineData(PlacementMode.MouseCursor,false,true,false,true)]
    [InlineData(PlacementMode.MouseCursor,false,true,true,false)]
    [InlineData(PlacementMode.MouseCursor,false,true,true,true)]
    [InlineData(PlacementMode.MouseCursor,true,false,false,false)]
    [InlineData(PlacementMode.MouseCursor,true,false,false,true)]
    [InlineData(PlacementMode.MouseCursor,true,false,true,false)]
    [InlineData(PlacementMode.MouseCursor,true,false,true,true)]
    [InlineData(PlacementMode.MouseCursor,true,true,false,false)]
    [InlineData(PlacementMode.MouseCursor,true,true,false,true)]
    [InlineData(PlacementMode.MouseCursor,true,true,true,false)]
    [InlineData(PlacementMode.MouseCursor,true,true,true,true)]
    [InlineData(PlacementMode.PrimaryMonitor,false,false,false,false)]
    [InlineData(PlacementMode.PrimaryMonitor,false,false,false,true)]
    [InlineData(PlacementMode.PrimaryMonitor,false,false,true,false)]
    [InlineData(PlacementMode.PrimaryMonitor,false,false,true,true)]
    [InlineData(PlacementMode.PrimaryMonitor,false,true,false,false)]
    [InlineData(PlacementMode.PrimaryMonitor,false,true,false,true)]
    [InlineData(PlacementMode.PrimaryMonitor,false,true,true,false)]
    [InlineData(PlacementMode.PrimaryMonitor,false,true,true,true)]
    [InlineData(PlacementMode.PrimaryMonitor,true,false,false,false)]
    [InlineData(PlacementMode.PrimaryMonitor,true,false,false,true)]
    [InlineData(PlacementMode.PrimaryMonitor,true,false,true,false)]
    [InlineData(PlacementMode.PrimaryMonitor,true,false,true,true)]
    [InlineData(PlacementMode.PrimaryMonitor,true,true,false,false)]
    [InlineData(PlacementMode.PrimaryMonitor,true,true,false,true)]
    [InlineData(PlacementMode.PrimaryMonitor,true,true,true,false)]
    [InlineData(PlacementMode.PrimaryMonitor,true,true,true,true)]
    [InlineData(PlacementMode.SpecificMonitor,false,false,false,false)]
    [InlineData(PlacementMode.SpecificMonitor,false,false,false,true)]
    [InlineData(PlacementMode.SpecificMonitor,false,false,true,false)]
    [InlineData(PlacementMode.SpecificMonitor,false,false,true,true)]
    [InlineData(PlacementMode.SpecificMonitor,false,true,false,false)]
    [InlineData(PlacementMode.SpecificMonitor,false,true,false,true)]
    [InlineData(PlacementMode.SpecificMonitor,false,true,true,false)]
    [InlineData(PlacementMode.SpecificMonitor,false,true,true,true)]
    [InlineData(PlacementMode.SpecificMonitor,true,false,false,false)]
    [InlineData(PlacementMode.SpecificMonitor,true,false,false,true)]
    [InlineData(PlacementMode.SpecificMonitor,true,false,true,false)]
    [InlineData(PlacementMode.SpecificMonitor,true,false,true,true)]
    [InlineData(PlacementMode.SpecificMonitor,true,true,false,false)]
    [InlineData(PlacementMode.SpecificMonitor,true,true,false,true)]
    [InlineData(PlacementMode.SpecificMonitor,true,true,true,false)]
    [InlineData(PlacementMode.SpecificMonitor,true,true,true,true)]
    public async Task ConfiguredLaunchOptionsComposeWithoutChangingTargetOrArguments(
        PlacementMode mode,bool elevate,bool batch,bool hide,bool move)
    {
        using var f=new FlowHostFixture();
        string file=f.FileTarget(batch?"owned script.cmd":"owned application.exe");
        var command=new Command
        {
            Shortcut="Launch",Path=file,ArgumentsFormat="{0} {1}",IconMode=CommandIconMode.Default,
            WindowPlacement=mode,MonitorDevice="saved-display",RunAsAdministrator=elevate,
            HideConsoleWindow=hide,MoveExistingWindow=move
        };
        f.Publish(command);
        bool hasTarget=mode!=PlacementMode.SystemDefault;
        string device=mode==PlacementMode.SpecificMonitor?"saved-display":"captured-"+mode;
        int captureCalls=0,snapshotCalls=0,helperChecks=0,relocations=0;
        WindowPlacementService.Target? captured=null,relocatedTarget=null;
        bool? relocatedMove=null;
        string? relocatedExecutable=null;
        f.Runner.CaptureTarget=c=>
        {
            captureCalls++;
            captured=c.WindowPlacement==PlacementMode.SystemDefault?null:new WindowPlacementService.Target(device,IntPtr.Zero);
            return captured;
        };
        f.Runner.CaptureSnapshot=target=>
        {
            snapshotCalls++;
            return new WindowPlacementService.LaunchSnapshot(target,new Dictionary<IntPtr,WindowPlacementService.Window>(),IntPtr.Zero);
        };
        f.Runner.HelperExists=_=>{helperChecks++;return true;};
        f.Runner.RelocateWindow=(snapshot,process,executable,moveExisting,report,lease)=>
        {
            relocations++;
            relocatedTarget=snapshot.Target;
            relocatedMove=moveExisting;
            relocatedExecutable=executable;
            process?.Dispose();
            lease?.Dispose();
            return Task.CompletedTask;
        };
        var result=Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("lAuNcH \"two words\" end")));
        Assert.True(await result.AsyncAction(null!));
        var start=Assert.Single(f.Starts);
        bool usesHelper=elevate&&(hasTarget||batch);
        Assert.Equal(1,captureCalls);
        Assert.Equal(usesHelper?1:0,helperChecks);
        Assert.Equal(hasTarget&&!elevate?1:0,snapshotCalls);
        Assert.Equal(hasTarget&&!elevate?1:0,relocations);
        Assert.Equal(0,f.Host.FuzzyCalls);
        Assert.Empty(f.Host.Messages);
        Assert.Empty(f.Host.Exceptions);
        Assert.Empty(f.Host.Warnings);
        if(usesHelper)
        {
            Assert.Equal("runas",start.Verb);
            Assert.True(start.UseShellExecute);
            Assert.EndsWith("RunnerReborn.PlacementHelper.exe",start.FileName);
            var request=HelperLaunchRequest.Parse(start.ArgumentList.ToArray(),path=>path==file);
            Assert.Equal(file,request.Executable);
            Assert.Equal(f.Folder.FullName,request.WorkingDirectory);
            Assert.Equal(hasTarget?device:"",request.Monitor);
            Assert.Equal(hide,request.HideConsole);
            if(hasTarget) Assert.Equal(move,request.MoveExisting);
            var child=LaunchOptions.Build(request.Executable,request.Arguments,request.WorkingDirectory,
                false,request.HideConsole,request.BatchValues);
            VerifyChild(child,file,batch,hide);
        }
        else
        {
            Assert.Equal(elevate?"runas":"",start.Verb);
            VerifyChild(start,file,batch,hide);
        }
        if(hasTarget&&!elevate)
        {
            Assert.Same(captured,relocatedTarget);
            Assert.Equal(file,relocatedExecutable);
            Assert.True(relocatedMove.HasValue);
            Assert.Equal(move,relocatedMove.Value);
        }
    }

    private static void VerifyChild(System.Diagnostics.ProcessStartInfo child,string file,bool batch,bool hide)
    {
        Assert.Equal(Path.GetDirectoryName(file),child.WorkingDirectory);
        if(batch)
        {
            Assert.False(child.UseShellExecute);
            Assert.Equal(hide,child.CreateNoWindow);
            Assert.Equal(Path.Combine(Environment.SystemDirectory,"cmd.exe"),child.FileName);
            Assert.Equal(file,child.Environment[BatchEnvironment.FileVariable]);
            Assert.Equal("two words",child.Environment["RUNNER_REBORN_ARG_0"]);
            Assert.Equal("end",child.Environment["RUNNER_REBORN_ARG_1"]);
            Assert.Equal(LaunchOptions.BatchWrapperArguments("\"%RUNNER_REBORN_ARG_0%\" %RUNNER_REBORN_ARG_1%"),child.Arguments);
        }
        else
        {
            Assert.True(child.UseShellExecute);
            Assert.False(child.CreateNoWindow);
            Assert.Equal(file,child.FileName);
            Assert.Equal("\"two words\" end",child.Arguments);
        }
    }

    [Theory]
    [InlineData(nameof(Command.Shortcut))]
    [InlineData(nameof(Command.Description))]
    [InlineData(nameof(Command.Path))]
    [InlineData(nameof(Command.WorkingDirectory))]
    [InlineData(nameof(Command.ArgumentsFormat))]
    [InlineData(nameof(Command.RunAsAdministrator))]
    [InlineData(nameof(Command.HideConsoleWindow))]
    [InlineData(nameof(Command.WindowPlacement))]
    [InlineData(nameof(Command.MonitorDevice))]
    [InlineData(nameof(Command.MoveExistingWindow))]
    [InlineData(nameof(Command.IconMode))]
    [InlineData(nameof(Command.CustomIconPath))]
    public async Task EveryPersistedFieldChangeInvalidatesRetainedFlowResult(string field)
    {
        using var f=new FlowHostFixture();
        string file=f.FileTarget("owned.exe");
        var original=new Command{Shortcut="t",Path=file,IconMode=CommandIconMode.Default};
        f.Publish(original);
        var retained=Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t")));
        var replacement=new Command{Shortcut="t",Path=file,IconMode=CommandIconMode.Default};
        switch(field)
        {
            case nameof(Command.Shortcut):replacement.Shortcut="d";break;
            case nameof(Command.Description):replacement.Description="changed";break;
            case nameof(Command.Path):replacement.Path=f.FileTarget("replacement.exe");break;
            case nameof(Command.WorkingDirectory):replacement.WorkingDirectory=f.Folder.FullName;break;
            case nameof(Command.ArgumentsFormat):replacement.ArgumentsFormat="{0}";break;
            case nameof(Command.RunAsAdministrator):replacement.RunAsAdministrator=true;break;
            case nameof(Command.HideConsoleWindow):replacement.HideConsoleWindow=true;break;
            case nameof(Command.WindowPlacement):replacement.WindowPlacement=PlacementMode.PrimaryMonitor;break;
            case nameof(Command.MonitorDevice):replacement.MonitorDevice="other";break;
            case nameof(Command.MoveExistingWindow):replacement.MoveExistingWindow=true;break;
            case nameof(Command.IconMode):replacement.IconMode=CommandIconMode.Automatic;break;
            case nameof(Command.CustomIconPath):replacement.CustomIconPath="changed.png";break;
            default:throw new ArgumentOutOfRangeException(nameof(field));
        }
        f.Publish(replacement);
        Assert.False(await retained.AsyncAction(null!));
        Assert.Empty(f.Starts);
        Assert.Equal("Command changed",Assert.Single(f.Host.Messages).Title);
    }
}
