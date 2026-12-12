using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Xunit;

namespace RunnerReborn.Tests;

public class RunnerIntegrationTests
{
    private static Command Cmd(string path,string alias="t",string template="") =>
        new(){Shortcut=alias,Path=path,ArgumentsFormat=template,IconMode=CommandIconMode.Default};
    private static Result ResultFor(FlowHostFixture f,string query="t") => Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor(query)));
    private static async Task<bool> Invoke(FlowHostFixture f,string query="t") => await ResultFor(f,query).AsyncAction(null!);
    private static WindowPlacementService.Target Target()=>new("fixture-display",IntPtr.Zero);
    private static WindowPlacementService.LaunchSnapshot Snapshot(WindowPlacementService.Target target) =>
        new(target,new Dictionary<IntPtr,WindowPlacementService.Window>(),IntPtr.Zero);

    [Theory]
    [InlineData(false,false,false)]
    [InlineData(false,true,false)]
    [InlineData(true,false,false)]
    [InlineData(true,true,false)]
    [InlineData(false,false,true)]
    [InlineData(false,true,true)]
    [InlineData(true,false,true)]
    [InlineData(true,true,true)]
    public async Task FlowMonitorAtSelectionOrQuerySurvivesHiddenLauncher(bool live,bool queried,bool elevated)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.WindowPlacement=PlacementMode.FlowLauncher;c.RunAsAdministrator=elevated;
        f.Publish(c);
        var query=new WindowPlacementService.Target("query-display",new IntPtr(10));
        var selection=new WindowPlacementService.Target("selection-display",new IntPtr(10));
        var fallback=new WindowPlacementService.Target("fallback-display",IntPtr.Zero);
        int reads=0;
        f.Runner.CaptureVisibleFlowTarget=()=>++reads==1?(queried?query:null):(live?selection:null);
        f.Runner.CaptureTarget=_=>fallback;
        f.Runner.HelperExists=_=>elevated;
        WindowPlacementService.Target? received=null;
        f.Runner.CaptureSnapshot=target=>{received=target;return Snapshot(target);};
        f.Runner.RelocateWindow=(_,_,_,_,_,lease)=>{lease!.Dispose();return Task.CompletedTask;};
        Assert.True(await Invoke(f));
        var expected=live?selection:queried?query:fallback;
        Assert.Equal(2,reads);
        if(elevated)
        {
            Assert.Contains(expected.Device,Assert.Single(f.Starts).ArgumentList);
        }
        else Assert.Equal(expected,received);
    }

    [Theory]
    [InlineData(PlacementMode.SystemDefault)]
    [InlineData(PlacementMode.MouseCursor)]
    [InlineData(PlacementMode.PrimaryMonitor)]
    [InlineData(PlacementMode.SpecificMonitor)]
    public async Task NonFlowModesNeverReuseOtherResultMonitor(PlacementMode mode)
    {
        using var f=new FlowHostFixture();
        var flow=Cmd(f.FileTarget("flow.exe"),"same");
        flow.WindowPlacement=PlacementMode.FlowLauncher;
        var other=Cmd(f.FileTarget("other.exe"),"same");
        other.WindowPlacement=mode;
        f.Publish(flow,other);
        var flowTarget=new WindowPlacementService.Target("flow",new IntPtr(10));
        var selectedTarget=mode==PlacementMode.SystemDefault?null:new WindowPlacementService.Target("chosen",IntPtr.Zero);
        int reads=0;
        f.Runner.CaptureVisibleFlowTarget=()=>{reads++;return flowTarget;};
        f.Runner.CaptureTarget=command=>{Assert.Equal(mode,command.WindowPlacement);return selectedTarget;};
        WindowPlacementService.Target? received=null;
        f.Runner.CaptureSnapshot=target=>{received=target;return Snapshot(target);};
        f.Runner.RelocateWindow=(_,_,_,_,_,lease)=>{lease!.Dispose();return Task.CompletedTask;};
        var results=f.Runner.Query(FlowHostFixture.QueryFor("same"));
        Assert.Equal(2,results.Count);
        Assert.True(await results[1].AsyncAction(null!));
        Assert.Equal(1,reads);
        Assert.Equal(selectedTarget,received);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedVisibleFlowObservationFallsBackWithoutPreventingLaunch(bool throws)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.WindowPlacement=PlacementMode.FlowLauncher;
        f.Publish(c);
        f.Runner.CaptureVisibleFlowTarget=()=>throws?throw new IOException("fixture capture"):null;
        f.Runner.CaptureTarget=_=>null;
        f.Runner.CaptureSnapshot=_=>throw new InvalidOperationException("No target");
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
        Assert.Contains(f.Host.Warnings,w=>w.Contains("Flow monitor unavailable"));
        Assert.Equal(throws?2:0,f.Host.Warnings.Count(w=>w.Contains("Visible Flow monitor capture failed")));
    }

    [Fact] public void InitNormalizesAndDropsNullLegacyRecords()
    {
        var command=Cmd("wt.exe");
        command.Description=null!;
        command.WindowPlacement=(PlacementMode)999;
        using var f=new FlowHostFixture(null!,command);
        Assert.Same(command,Assert.Single(f.Host.Settings.Commands));
        Assert.Equal("",command.Description);
        Assert.Equal(PlacementMode.SystemDefault,command.WindowPlacement);
        Assert.Equal("t",ResultFor(f).Title);
    }

    [Fact] public void QueryBuildsTitlesPreviewIconsAutocompleteAndFuzzyFallback()
    {
        var a=Cmd(@"C:\example\tool.exe","t","{0}");
        a.Description="Terminal";
        var b=Cmd("https://example.com","site");
        using var f=new FlowHostFixture(a,b);
        Assert.Equal(2,f.Runner.Query(FlowHostFixture.QueryFor("")).Count);
        var exact=ResultFor(f,"T \"two words\"");
        Assert.Equal("Terminal → two words",exact.Title);
        Assert.Equal("[t] Run with arguments: two words",exact.SubTitle);
        Assert.Equal("r t \"two words\"",exact.AutoCompleteText);
        Assert.Equal(CommandIconService.DefaultIcon,exact.IcoPath);
        Assert.Equal(0,f.Host.FuzzyCalls);
        Assert.Equal("[t] "+a.Path,ResultFor(f).SubTitle);
        f.Host.Fuzzy=(_,alias)=>alias=="site"?75:0;
        var fuzzy=ResultFor(f,"st");
        Assert.Equal("site",fuzzy.Title);
        Assert.Equal(75,fuzzy.Score);
        Assert.Equal(2,f.Host.FuzzyCalls);
        Assert.Equal("site",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("site",""))).AutoCompleteText);
    }

    [Theory]
    [InlineData(null,"No path specified")]
    [InlineData("","No path specified")]
    [InlineData("short.exe","short.exe")]
    public void PathPreviewShortAndMissing(string? value,string expected)=>Assert.Equal(expected,Runner.GetPathPreview(value));

    [Fact] public void OwnKeywordMatchAndSettingsSurviveConfirmedSave()
    {
        FlowHostFixture.Sta(() =>
        {
            using var f=new FlowHostFixture(Cmd("fixture.exe","other"),Cmd("fixture.exe","a"));
            var vm=new Flow.Launcher.Plugin.Runner.Reborn.ViewModel.RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var results=f.Runner.Query(FlowHostFixture.QueryFor("","a"));
            Assert.Equal(new[]{"a","other"},results.Select(r=>r.Title));
            Assert.True(results[0].Score>results[1].Score);
            vm.IncludeKeywordMatch=false;
            vm.PrioritizeExactShortcuts=false;
            Assert.True(vm.HasUnsavedChanges);
            f.Host.SkipSave=true;
            vm.SaveChanges();
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(f.Host.Settings.IncludeKeywordMatch);
            Assert.Equal("a",f.Runner.Query(FlowHostFixture.QueryFor("","a"))[0].Title);
            f.Host.SkipSave=false;
            vm.SaveChanges();
            Assert.False(vm.HasUnsavedChanges);
            Assert.False(f.Host.Settings.IncludeKeywordMatch);
            Assert.False(f.Host.Settings.PrioritizeExactShortcuts);
            Assert.Equal("other",f.Runner.Query(FlowHostFixture.QueryFor("","a"))[0].Title);
            vm.LoadCommands();
            Assert.False(vm.IncludeKeywordMatch);
            Assert.False(vm.PrioritizeExactShortcuts);
        });
    }

    [Fact] public void PathPreviewPreservesBothEnds()
    {
        string path=new string('a',70)+new string('b',70);
        Assert.Equal(new string('a',28)+"..."+new string('b',28),Runner.GetPathPreview(path));
    }

    [Fact] public async Task ValidDirectLaunchUsesResolvedPathArgumentsAndDirectory()
    {
        using var f=new FlowHostFixture();
        string file=f.FileTarget("tool.exe");
        f.Publish(Cmd(file,template:"{0} {1}"));
        Assert.True(await Invoke(f,"t \"two words\" end"));
        var start=Assert.Single(f.Starts);
        Assert.Equal(file,start.FileName);
        Assert.Equal("\"two words\" end",start.Arguments);
        Assert.Equal(f.Folder.FullName,start.WorkingDirectory);
        Assert.True(start.UseShellExecute);
        Assert.Empty(f.Host.Messages);
    }

    [Fact] public async Task UrlUsesShellWithoutInspectingAnExecutable()
    {
        using var f=new FlowHostFixture(Cmd("https://example.com"));
        Assert.True(await Invoke(f));
        Assert.Equal("https://example.com",Assert.Single(f.Starts).FileName);
    }

    [Fact] public async Task MissingExecutableKeepsLauncherOpen()
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(Path.Combine(f.Folder.FullName,"missing.exe")));
        Assert.False(await Invoke(f));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title.Contains("File Not Found"));
        Assert.Single(f.Host.Warnings);
    }

    [Fact] public async Task MissingDirectoryUsesExecutableDirectoryWithWarning()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.WorkingDirectory=Path.Combine(f.Folder.FullName,"absent");
        f.Publish(c);
        Assert.True(await Invoke(f));
        Assert.Equal(f.Folder.FullName,Assert.Single(f.Starts).WorkingDirectory);
        Assert.Contains(f.Host.Messages,m=>m.Title=="Working Directory Unavailable");
    }

    [Fact] public async Task ExplorerRelativeTargetUsesCapturedDirectory()
    {
        using var f=new FlowHostFixture();
        string file=f.FileTarget("tool.exe");
        var c=Cmd(@".\tool.exe");
        c.WorkingDirectory="{explorer}";
        f.Publish(c);
        f.Runner.ExplorerDirectory=()=>Task.FromResult<string?>(f.Folder.FullName);
        Assert.True(await Invoke(f));
        Assert.Equal(file,Assert.Single(f.Starts).FileName);
        Assert.Equal(f.Folder.FullName,f.Starts[0].WorkingDirectory);
    }

    [Fact] public async Task ExplorerFailureIsReportedWithoutLaunching()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.WorkingDirectory="{explorer}";
        f.Publish(c);
        f.Runner.ExplorerDirectory=()=>Task.FromException<string?>(new IOException("fixture Explorer failure"));
        Assert.False(await Invoke(f));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title.Contains("Cannot Prepare"));
        Assert.IsType<IOException>(Assert.Single(f.Host.Exceptions));
    }

    [Fact] public async Task RetainedResultCannotLaunchRemovedOrChangedCommand()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        f.Publish(c);
        var old=ResultFor(f);
        f.Publish(Cmd(c.Path,template:"different"));
        Assert.False(await old.AsyncAction(null!));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title=="Command changed");
    }

    [Fact] public async Task InvalidatedDuringPreparationIsCheckedAgain()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.WorkingDirectory="{explorer}";
        f.Publish(c);
        f.Runner.ExplorerDirectory=()=>{f.Publish();return Task.FromResult<string?>(f.Folder.FullName);};
        Assert.False(await Invoke(f));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title=="Command changed");
    }

    [Fact] public async Task InvalidLegacyMutationIsRejectedAtActionTime()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        f.Publish(c);
        var result=ResultFor(f);
        c.Path="";
        Assert.False(await result.AsyncAction(null!));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title=="Command changed");
    }

    [Fact] public async Task MalformedTemplateIsReportedBeforeProcessStart()
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("tool.exe"),template:"{0"));
        Assert.False(await Invoke(f,"t value"));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title.Contains("Invalid Arguments Format"));
    }

    [Theory]
    [InlineData(1223,null)]
    [InlineData(2,"Error: Cannot Start Process")]
    [InlineData(5,"Error: Failed to Start Process")]
    public async Task Win32FailuresUseNativeErrorCode(int error,string? title)
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("tool.exe")));
        f.Runner.StartProcess=_=>throw new Win32Exception(error,"fixture");
        Assert.False(await Invoke(f));
        if (title==null)
        {
            Assert.Empty(f.Host.Messages);
            Assert.Empty(f.Host.Exceptions);
        }
        else
        {
            Assert.Equal(title,Assert.Single(f.Host.Messages).Title);
            Assert.IsType<Win32Exception>(Assert.Single(f.Host.Exceptions));
        }
    }

    [Theory]
    [InlineData(true,"Error: Invalid Arguments Format")]
    [InlineData(false,"Error: Unexpected Error")]
    public async Task LaunchExceptionsAreReported(bool format,string title)
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("tool.exe")));
        f.Runner.StartProcess=_=>throw (format ? new FormatException("fixture") : new InvalidOperationException("fixture"));
        Assert.False(await Invoke(f));
        Assert.Equal(title,Assert.Single(f.Host.Messages).Title);
        Assert.Single(f.Host.Exceptions);
    }

    [Fact] public async Task CaptureFailureDoesNotPreventLaunch()
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("tool.exe")));
        f.Runner.CaptureTarget=_=>throw new InvalidOperationException("capture fixture");
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
        Assert.Contains(f.Host.Warnings,w=>w.Contains("Monitor capture failed"));
    }

    [Fact] public async Task SnapshotFailureDoesNotPreventLaunchOrRetainLease()
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("tool.exe")));
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=_=>throw new InvalidOperationException("snapshot fixture");
        f.Runner.RelocateWindow=(_,_,_,_,_,_)=>throw new InvalidOperationException("must not relocate");
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
        Assert.Contains(f.Host.Warnings,w=>w.Contains("Window snapshot unavailable"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuccessfulSnapshotTransfersLeaseAndPreservesMoveOptIn(bool moveExisting)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.MoveExistingWindow=moveExisting;
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=Snapshot;
        bool called=false;
        f.Runner.RelocateWindow=(snapshot,process,executable,move,report,lease)=>
        {
            try
            {
                called=true;
                Assert.Equal("fixture-display",snapshot.Target.Device);
                Assert.Equal(c.Path,executable);
                Assert.Equal(moveExisting,move);
                Assert.NotNull(lease);
                Assert.False(lease!.Token.IsCancellationRequested);
                report("fixture diagnostic");
                return Task.CompletedTask;
            }
            finally {process?.Dispose();lease?.Dispose();}
        };
        Assert.True(await Invoke(f));
        Assert.True(called);
        Assert.Single(f.Starts);
        Assert.Contains(f.Host.Warnings,w=>w=="fixture diagnostic");
    }

    [Fact] public async Task ElevatedDefaultExeUsesDirectRunas()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.RunAsAdministrator=true;
        f.Publish(c);
        Assert.True(await Invoke(f));
        var start=Assert.Single(f.Starts);
        Assert.Equal("runas",start.Verb);
        Assert.Equal(c.Path,start.FileName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ElevatedPlacementOrBatchUsesHelperRequest(bool batch)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget(batch?"fixture.cmd":"fixture.exe"),template:"{0}");
        c.RunAsAdministrator=true;
        c.HideConsoleWindow=true;
        c.MoveExistingWindow=true;
        f.Publish(c);
        f.Runner.CaptureTarget=_=>batch?null:Target();
        f.Runner.HelperExists=_=>true;
        Assert.True(await Invoke(f,"t \"two words\""));
        var start=Assert.Single(f.Starts);
        Assert.EndsWith("RunnerReborn.PlacementHelper.exe",start.FileName);
        Assert.Equal("runas",start.Verb);
        var request=HelperLaunchRequest.Parse(start.ArgumentList.ToArray(),_=>true);
        Assert.Equal(c.Path,request.Executable);
        Assert.Equal(batch?"":"fixture-display",request.Monitor);
        Assert.True(request.MoveExisting);
        Assert.True(request.HideConsole);
        if(batch) Assert.Equal("two words",request.BatchValues!["RUNNER_REBORN_ARG_0"]);
        else Assert.Equal("\"two words\"",request.Arguments);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingHelperDoesNotLoseDynamicBatchValues(bool dynamic)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("fixture.cmd"),template:dynamic?"{0}":"");
        c.RunAsAdministrator=true;
        f.Publish(c);
        Assert.Equal(!dynamic,await Invoke(f,dynamic?"t value":"t"));
        if (dynamic)
        {
            Assert.Empty(f.Starts);
            Assert.Contains(f.Host.Messages,m=>m.Title=="Cannot launch elevated batch command");
        }
        else
        {
            Assert.Equal("runas",Assert.Single(f.Starts).Verb);
            Assert.Contains(f.Host.Warnings,w=>w.Contains("helper missing"));
        }
    }

    [Fact] public async Task OrdinaryBatchUsesCmdWrapperWithDynamicValues()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("fixture.cmd"),template:"{0}");
        c.HideConsoleWindow=true;
        f.Publish(c);
        Assert.True(await Invoke(f,"t \"a&b\""));
        var start=Assert.Single(f.Starts);
        Assert.False(start.UseShellExecute);
        Assert.True(start.CreateNoWindow);
        Assert.Equal(c.Path,start.Environment[BatchEnvironment.FileVariable]);
        Assert.Equal("a&b",start.Environment["RUNNER_REBORN_ARG_0"]);
    }

    [Fact] public async Task NewerInvocationDuringSnapshotCancelsOldPlacementButNotLaunch()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        bool superseded=false;
        int snapshots=0;
        f.Runner.CaptureSnapshot=target=>
        {
            snapshots++;
            using var newer=PlacementCoordinator.Register();
            superseded=PlacementCoordinator.Supersede(WindowPlacementService.PlacementKey(c.Path),newer);
            return Snapshot(target);
        };
        f.Runner.RelocateWindow=(_,_,_,_,_,_)=>throw new InvalidOperationException("Superseded placement must not run");
        Assert.True(await Invoke(f));
        Assert.True(superseded);
        Assert.Equal(1,snapshots);
        Assert.Single(f.Starts);
        Assert.Empty(f.Host.Warnings);
    }

    [Fact] public async Task NewerInvocationDuringHelperDiscoverySuppressesOldMonitorRequest()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.RunAsAdministrator=true;c.MoveExistingWindow=true;
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.HelperExists=_=>
        {
            using var newer=PlacementCoordinator.Register();
            Assert.True(PlacementCoordinator.Supersede(WindowPlacementService.PlacementKey(c.Path),newer));
            return true;
        };
        Assert.True(await Invoke(f));
        var request=HelperLaunchRequest.Parse(Assert.Single(f.Starts).ArgumentList.ToArray(),_=>true);
        Assert.Equal("",request.Monitor);
        Assert.False(request.MoveExisting);
    }

    [Fact] public async Task CommandRemovedDuringHelperDiscoveryDoesNotStartElevatedProcess()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.RunAsAdministrator=true;
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.HelperExists=_=>{f.Publish();return true;};
        Assert.False(await Invoke(f));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title=="Command changed");
    }

    [Fact] public async Task EquivalentReplacementDoesNotInvalidateRetainedResult()
    {
        using var f=new FlowHostFixture();
        string file=f.FileTarget("tool.exe");
        f.Publish(Cmd(file));
        var result=ResultFor(f);
        f.Publish(Cmd(file));
        Assert.True(await result.AsyncAction(null!));
        Assert.Equal(file,Assert.Single(f.Starts).FileName);
    }

    [Fact] public async Task ExplorerUnavailableFallsBackToExecutableDirectory()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.WorkingDirectory="{EXPLORER}";
        f.Publish(c);
        int reads=0;
        f.Runner.ExplorerDirectory=()=>{reads++;return Task.FromResult<string?>(null);};
        Assert.True(await Invoke(f));
        Assert.Equal(1,reads);
        Assert.Equal(f.Folder.FullName,Assert.Single(f.Starts).WorkingDirectory);
    }

    [Fact] public async Task ExplicitRelativeTargetDoesNotGuessWhenExplorerIsUnavailable()
    {
        using var f=new FlowHostFixture();
        f.FileTarget("tool.exe");
        var c=Cmd(@".\tool.exe");
        c.WorkingDirectory="{explorer}";
        f.Publish(c);
        Assert.False(await Invoke(f));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title.Contains("File Not Found"));
    }

    [Fact] public async Task UrlWithUnavailableWorkingDirectoryUsesDefaultShellDirectory()
    {
        using var f=new FlowHostFixture();
        var c=Cmd("https://example.com");
        c.WorkingDirectory=System.IO.Path.Combine(f.Folder.FullName,"missing");
        f.Publish(c);
        Assert.True(await Invoke(f));
        Assert.Equal("",Assert.Single(f.Starts).WorkingDirectory);
        Assert.Contains(f.Host.Messages,m=>m.Title=="Working Directory Unavailable" &&
            m.Detail.Contains("Windows will use its default working directory"));
    }

    [Fact] public async Task ElevatedExecutableWithoutHelperUsesDirectFallbackAndReportsLostPlacement()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.RunAsAdministrator=true;
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=_=>throw new InvalidOperationException("No ordinary snapshot");
        f.Runner.RelocateWindow=(_,_,_,_,_,_)=>throw new InvalidOperationException("No relocation");
        Assert.True(await Invoke(f));
        var start=Assert.Single(f.Starts);
        Assert.Equal(c.Path,start.FileName);
        Assert.Equal("runas",start.Verb);
        Assert.Contains(f.Host.Warnings,w=>w.Contains("helper missing"));
        Assert.Contains(f.Host.Messages,m=>m.Title=="Plugin Runner Reborn" && m.Detail.Contains("Elevated helper missing"));
    }

    [Fact] public async Task CommandRemovedDuringSnapshotDoesNotLaunchAndReleasesPlacementLease()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=target=>{f.Publish();return Snapshot(target);};
        Assert.False(await Invoke(f));
        Assert.Empty(f.Starts);
        Assert.Contains(f.Host.Messages,m=>m.Title=="Command changed");
        // A subsequent invocation remains usable.
        f.Publish(c);
        f.Runner.CaptureSnapshot=Snapshot;
        f.Runner.RelocateWindow=(_,_,_,_,_,lease)=>{lease!.Dispose();return Task.CompletedTask;};
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(1223)]
    public async Task FailedLaunchWithPlacementDoesNotBlockSubsequentInvocation(int error)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=Snapshot;
        int moves=0;
        f.Runner.RelocateWindow=(_,_,_,_,_,lease)=>{moves++;lease!.Dispose();return Task.CompletedTask;};
        f.Runner.StartProcess=_=>throw new Win32Exception(error,"fixture");
        Assert.False(await Invoke(f));
        Assert.Equal(0,moves);
        f.Runner.StartProcess=start=>{f.Starts.Add(start);return null;};
        Assert.True(await Invoke(f));
        Assert.Equal(1,moves);
        Assert.Single(f.Starts);
    }

    [Theory]
    [InlineData("taskmgr.exe",true)]
    [InlineData("TASKMGR.EXE",true)]
    [InlineData("tool.exe",false)]
    public async Task PlacementDiagnosticOnlyProvidesTaskManagerSpecificAdviceForMatchingExecutable(string name,bool expected)
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget(name)));
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=Snapshot;
        f.Runner.RelocateWindow=(_,_,_,_,report,lease)=>
        {
            try {report("fixture relocation failure");return Task.CompletedTask;}
            finally {lease!.Dispose();}
        };
        Assert.True(await Invoke(f));
        Assert.Equal(expected,f.Host.Messages.Any(m=>m.Title=="Task Manager placement"));
        Assert.Contains("fixture relocation failure",f.Host.Warnings);
    }

    [Fact] public async Task OlderExplorerRequestStillLaunchesWithoutOverridingNewerPlacement()
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("tool.exe"));
        c.WorkingDirectory="{explorer}";
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.ExplorerDirectory=()=>
        {
            using var newer=PlacementCoordinator.Register();
            Assert.True(PlacementCoordinator.Supersede(WindowPlacementService.PlacementKey(c.Path),newer));
            return Task.FromResult<string?>(f.Folder.FullName);
        };
        f.Runner.CaptureSnapshot=_=>throw new InvalidOperationException("Old request must not capture");
        f.Runner.RelocateWindow=(_,_,_,_,_,_)=>throw new InvalidOperationException("Old request must not relocate");
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
        Assert.Empty(f.Host.Warnings);
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public async Task DirectLaunchAndHelperWithoutPlacementDisposeReturnedProcess(bool elevated,bool helper)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget(helper?"fixture.cmd":"fixture.exe"));
        c.RunAsAdministrator=elevated||helper;
        f.Publish(c);
        f.Runner.HelperExists=_=>helper;
        var process=new TrackingProcess();
        f.Runner.StartProcess=start=>{f.Starts.Add(start);return process;};
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
        Assert.Equal(1,process.DisposeCalls);
    }

    [Fact] public async Task PlacementReceivesOwnedProcessAndRunnerDoesNotDisposeItPrematurely()
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("fixture.exe")));
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=Snapshot;
        var process=new TrackingProcess();
        f.Runner.StartProcess=start=>{f.Starts.Add(start);return process;};
        PlacementCoordinator.Lease? transferred=null;
        Process? received=null;
        f.Runner.RelocateWindow=(_,p,_,_,_,lease)=>
        {
            received=p;
            transferred=lease;
            return Task.CompletedTask;
        };
        try
        {
            Assert.True(await Invoke(f));
            Assert.Same(process,received);
            Assert.NotNull(transferred);
            Assert.Equal(0,process.DisposeCalls);
            Assert.True(transferred!.TryRun(()=>true,out bool result));
            Assert.True(result);
        }
        finally {transferred?.Dispose();process.Dispose();}
        Assert.Equal(1,process.DisposeCalls);
    }

    [Fact] public async Task SnapshotFailureDisposesLaunchedProcessWithoutTransferringOwnership()
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("fixture.exe")));
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=_=>throw new IOException("fixture snapshot");
        var process=new TrackingProcess();
        f.Runner.StartProcess=start=>{f.Starts.Add(start);return process;};
        f.Runner.RelocateWindow=(_,_,_,_,_,_)=>throw new InvalidOperationException("No transfer");
        Assert.True(await Invoke(f));
        Assert.Equal(1,process.DisposeCalls);
        Assert.Contains(f.Host.Warnings,w=>w.Contains("fixture snapshot"));
    }

    // Retained Flow actions must use the exact configuration that was shown
    // to the user, not a mutable reference to a later host edit.
    [Theory]
    [InlineData("Shortcut","before-action")]
    [InlineData("Shortcut","during-explorer")]
    [InlineData("Shortcut","during-snapshot")]
    [InlineData("Description","before-action")]
    [InlineData("Description","during-explorer")]
    [InlineData("Description","during-snapshot")]
    [InlineData("Path","before-action")]
    [InlineData("Path","during-explorer")]
    [InlineData("Path","during-snapshot")]
    [InlineData("WorkingDirectory","before-action")]
    [InlineData("WorkingDirectory","during-explorer")]
    [InlineData("WorkingDirectory","during-snapshot")]
    [InlineData("ArgumentsFormat","before-action")]
    [InlineData("ArgumentsFormat","during-explorer")]
    [InlineData("ArgumentsFormat","during-snapshot")]
    [InlineData("RunAsAdministrator","before-action")]
    [InlineData("RunAsAdministrator","during-explorer")]
    [InlineData("RunAsAdministrator","during-snapshot")]
    [InlineData("HideConsoleWindow","before-action")]
    [InlineData("HideConsoleWindow","during-explorer")]
    [InlineData("HideConsoleWindow","during-snapshot")]
    [InlineData("WindowPlacement","before-action")]
    [InlineData("WindowPlacement","during-explorer")]
    [InlineData("WindowPlacement","during-snapshot")]
    [InlineData("MonitorDevice","before-action")]
    [InlineData("MonitorDevice","during-explorer")]
    [InlineData("MonitorDevice","during-snapshot")]
    [InlineData("MoveExistingWindow","before-action")]
    [InlineData("MoveExistingWindow","during-explorer")]
    [InlineData("MoveExistingWindow","during-snapshot")]
    [InlineData("IconMode","before-action")]
    [InlineData("IconMode","during-explorer")]
    [InlineData("IconMode","during-snapshot")]
    [InlineData("CustomIconPath","before-action")]
    [InlineData("CustomIconPath","during-explorer")]
    [InlineData("CustomIconPath","during-snapshot")]
    public async Task InPlaceCommandMutationInvalidatesRetainedActionAtEveryPreparationBoundary(string field,string stage)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget("original.exe"));
        c.WorkingDirectory="{explorer}";
        f.Publish(c);
        var retained=ResultFor(f);
        void Mutate()
        {
            switch(field)
            {
                case "Shortcut":c.Shortcut="other";break;
                case "Description":c.Description="changed";break;
                case "Path":c.Path=f.FileTarget("changed.exe");break;
                case "WorkingDirectory":c.WorkingDirectory=f.Folder.FullName;break;
                case "ArgumentsFormat":c.ArgumentsFormat="{0}";break;
                case "RunAsAdministrator":c.RunAsAdministrator=true;break;
                case "HideConsoleWindow":c.HideConsoleWindow=true;break;
                case "WindowPlacement":c.WindowPlacement=PlacementMode.PrimaryMonitor;break;
                case "MonitorDevice":c.MonitorDevice="other";break;
                case "MoveExistingWindow":c.MoveExistingWindow=true;break;
                case "IconMode":c.IconMode=CommandIconMode.Custom;break;
                case "CustomIconPath":c.CustomIconPath="changed.png";break;
                default:throw new ArgumentOutOfRangeException(nameof(field));
            }
        }
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.ExplorerDirectory=()=>
        {
            if(stage=="during-explorer")Mutate();
            return Task.FromResult<string?>(f.Folder.FullName);
        };
        f.Runner.CaptureSnapshot=target=>
        {
            if(stage=="during-snapshot")Mutate();
            return Snapshot(target);
        };
        f.Runner.RelocateWindow=(_,_,_,_,_,_)=>throw new InvalidOperationException("Stale command must not relocate");
        if(stage=="before-action")Mutate();
        Assert.False(await retained.AsyncAction(null!));
        Assert.Empty(f.Starts);
        Assert.Equal("Command changed",Assert.Single(f.Host.Messages).Title);
        Assert.Empty(f.Host.Exceptions);
    }

    [Theory]
    [InlineData("synchronous")]
    [InlineData("faulted-task")]
    [InlineData("canceled-task")]
    public async Task OptionalRelocationFailureDoesNotUndoSuccessfulProcessLaunch(string failure)
    {
        using var f=new FlowHostFixture();
        f.Publish(Cmd(f.FileTarget("fixture.exe")));
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.CaptureSnapshot=Snapshot;
        var process=new TrackingProcess();
        PlacementCoordinator.Lease? transferred=null;
        f.Runner.StartProcess=start=>{f.Starts.Add(start);return process;};
        f.Runner.RelocateWindow=(_,p,_,_,_,lease)=>
        {
            transferred=lease;
            Assert.Same(process,p);
            if(failure=="synchronous")throw new IOException("fixture synchronous failure");
            // Once a task is returned the worker is responsible for both handles.
            p!.Dispose();
            lease!.Dispose();
            return failure=="faulted-task"
                ?Task.FromException(new IOException("fixture asynchronous failure"))
                :Task.FromCanceled(new System.Threading.CancellationToken(true));
        };
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
        Assert.Equal(1,process.DisposeCalls);
        Assert.NotNull(transferred);
        Assert.False(transferred!.TryRun(()=>throw new InvalidOperationException("Disposed lease"),out _));
        Assert.Contains(f.Host.Warnings,w=>w.Contains(failure=="synchronous"?"could not start":"worker failed"));
        Assert.Empty(f.Host.Messages);
        Assert.Empty(f.Host.Exceptions);
    }

    [Theory]
    [InlineData("before-action","Invalid command")]
    [InlineData("during-capture","Error: Command Path Missing")]
    public async Task EnvironmentExpansionBecomingBlankCannotLaunchAnEmptyTarget(string stage,string expectedTitle)
    {
        string variable="REBORN_LAUNCH_FIXTURE_"+Guid.NewGuid().ToString("N");
        string? prior=Environment.GetEnvironmentVariable(variable);
        try
        {
            using var f=new FlowHostFixture();
            Environment.SetEnvironmentVariable(variable,f.FileTarget("fixture.exe"));
            f.Publish(Cmd("%"+variable+"%"));
            var result=ResultFor(f);
            if(stage=="before-action")Environment.SetEnvironmentVariable(variable," ");
            else f.Runner.CaptureTarget=_=>
            {
                // Empty expansion is handled separately from a missing file.
                Environment.SetEnvironmentVariable(variable," ");
                return null;
            };
            Assert.False(await result.AsyncAction(null!));
            Assert.Empty(f.Starts);
            Assert.Equal(expectedTitle,Assert.Single(f.Host.Messages).Title);
        }
        finally {Environment.SetEnvironmentVariable(variable,prior);}
    }

    [Theory]
    [InlineData("direct")]
    [InlineData("elevated")]
    [InlineData("helper")]
    [InlineData("snapshot-failure")]
    [InlineData("placement-start-failure")]
    public async Task DisposalFailureAfterProcessStartDoesNotReportLaunchFailure(string mode)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget(mode=="helper"?"fixture.cmd":"fixture.exe"));
        c.RunAsAdministrator=mode=="elevated"||mode=="helper";
        f.Publish(c);
        f.Runner.HelperExists=_=>mode=="helper";
        var process=new TrackingProcess{ThrowOnDispose=true};
        f.Runner.StartProcess=start=>{f.Starts.Add(start);return process;};
        if(mode=="snapshot-failure"||mode=="placement-start-failure")
        {
            f.Runner.CaptureTarget=_=>Target();
            f.Runner.CaptureSnapshot=target=>mode=="snapshot-failure"?throw new IOException("fixture snapshot"):Snapshot(target);
            f.Runner.RelocateWindow=(_,_,_,_,_,_)=>throw new IOException("fixture worker startup");
        }
        Assert.True(await Invoke(f));
        Assert.Single(f.Starts);
        Assert.Equal(1,process.DisposeCalls);
        Assert.Contains(f.Host.Warnings,w=>w.Contains("fixture disposal failure"));
        Assert.Empty(f.Host.Exceptions);
        Assert.Empty(f.Host.Messages);
    }

    [Theory]
    [InlineData("capture",0)]
    [InlineData("capture",1)]
    [InlineData("capture",2)]
    [InlineData("capture",4)]
    [InlineData("capture",7)]
    [InlineData("snapshot",0)]
    [InlineData("snapshot",1)]
    [InlineData("snapshot",2)]
    [InlineData("snapshot",4)]
    [InlineData("snapshot",7)]
    [InlineData("directory",0)]
    [InlineData("directory",1)]
    [InlineData("directory",2)]
    [InlineData("directory",4)]
    [InlineData("directory",7)]
    [InlineData("missing-helper",0)]
    [InlineData("missing-helper",1)]
    [InlineData("missing-helper",2)]
    [InlineData("missing-helper",4)]
    [InlineData("missing-helper",7)]
    [InlineData("relocation",0)]
    [InlineData("relocation",1)]
    [InlineData("relocation",2)]
    [InlineData("relocation",4)]
    [InlineData("relocation",7)]
    [InlineData("missing-file",0)]
    [InlineData("missing-file",1)]
    [InlineData("missing-file",2)]
    [InlineData("missing-file",4)]
    [InlineData("missing-file",7)]
    [InlineData("start-error",0)]
    [InlineData("start-error",1)]
    [InlineData("start-error",2)]
    [InlineData("start-error",4)]
    [InlineData("start-error",7)]
    [InlineData("prepare-error",0)]
    [InlineData("prepare-error",1)]
    [InlineData("prepare-error",2)]
    [InlineData("prepare-error",4)]
    [InlineData("prepare-error",7)]
    [InlineData("stale",0)]
    [InlineData("stale",1)]
    [InlineData("stale",2)]
    [InlineData("stale",4)]
    [InlineData("stale",7)]
    [InlineData("invalid-template",0)]
    [InlineData("invalid-template",1)]
    [InlineData("invalid-template",2)]
    [InlineData("invalid-template",4)]
    [InlineData("invalid-template",7)]
    [InlineData("uac-cancel",0)]
    [InlineData("uac-cancel",1)]
    [InlineData("uac-cancel",2)]
    [InlineData("uac-cancel",4)]
    [InlineData("uac-cancel",7)]
    public async Task HostDiagnosticFailuresNeverReplaceActualLaunchOutcome(string mode,int flags)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(mode=="missing-file"?System.IO.Path.Combine(f.Folder.FullName,"missing.exe"):
            f.FileTarget(mode=="relocation"?"taskmgr.exe":"fixture.exe"));
        if(mode=="directory")c.WorkingDirectory=System.IO.Path.Combine(f.Folder.FullName,"missing-directory");
        if(mode=="missing-helper")c.RunAsAdministrator=true;
        if(mode=="prepare-error")c.WorkingDirectory="{explorer}";
        if(mode=="invalid-template")c.ArgumentsFormat="{0";
        f.Publish(c);
        var retained=ResultFor(f);
        f.Host.FailMessages=(flags&1)!=0;
        f.Host.FailWarnings=(flags&2)!=0;
        f.Host.FailExceptionLogging=(flags&4)!=0;
        if(mode=="stale")f.Publish();
        if(mode=="capture")f.Runner.CaptureTarget=_=>throw new IOException("fixture capture");
        if(mode is "snapshot" or "missing-helper" or "relocation")
        {
            f.Runner.CaptureTarget=_=>Target();
            f.Runner.CaptureSnapshot=target=>mode=="snapshot"?throw new IOException("fixture snapshot"):Snapshot(target);
            f.Runner.RelocateWindow=(_,p,_,_,report,lease)=>
            {
                try {report("fixture relocation");return Task.CompletedTask;}
                finally {p?.Dispose();lease?.Dispose();}
            };
        }
        if(mode=="prepare-error")f.Runner.ExplorerDirectory=()=>throw new IOException("fixture explorer");
        if(mode=="start-error"||mode=="uac-cancel")
            f.Runner.StartProcess=start=>{f.Starts.Add(start);throw new Win32Exception(mode=="uac-cancel"?1223:5);};

        bool success=mode is "capture" or "snapshot" or "directory" or "missing-helper" or "relocation";
        Assert.Equal(success,await retained.AsyncAction(null!));
        Assert.Equal(success||mode is "start-error" or "uac-cancel"?1:0,f.Starts.Count);
        if(mode=="uac-cancel")
        {
            Assert.Empty(f.Host.Messages);
            Assert.Empty(f.Host.Warnings);
            Assert.Empty(f.Host.Exceptions);
        }
        else if(mode is "capture" or "snapshot")
        {
            Assert.Single(f.Host.Warnings);
            Assert.Empty(f.Host.Messages);
        }
        else
        {
            string expected=mode switch
            {
                "directory"=>"Working Directory Unavailable",
                "missing-helper"=>"Plugin Runner Reborn",
                "relocation"=>"Task Manager placement",
                "missing-file"=>"Error: File Not Found",
                "start-error"=>"Error: Failed to Start Process",
                "prepare-error"=>"Error: Cannot Prepare Command",
                "stale"=>"Command changed",
                _=>"Error: Invalid Arguments Format"
            };
            Assert.Equal(expected,Assert.Single(f.Host.Messages).Title);
        }
        Assert.Equal(mode is "start-error" or "prepare-error"?1:0,f.Host.Exceptions.Count);
    }

    [Theory]
    [InlineData("exe",false,"other-directory")]
    [InlineData("exe",false,"blank")]
    [InlineData("exe",false,"unexpanded")]
    [InlineData("exe",true,"other-directory")]
    [InlineData("exe",true,"blank")]
    [InlineData("exe",true,"unexpanded")]
    [InlineData("cmd",false,"other-directory")]
    [InlineData("cmd",false,"blank")]
    [InlineData("cmd",false,"unexpanded")]
    [InlineData("cmd",true,"other-directory")]
    [InlineData("cmd",true,"blank")]
    [InlineData("cmd",true,"unexpanded")]
    public async Task ExplorerDirectoryTemplateIsResolvedOnceAndCapturedPathRemainsLiteral(string extension,bool relative,string change)
    {
        using var f=new FlowHostFixture();
        string variable="REBORN_DIRECTORY_FIXTURE_"+Guid.NewGuid().ToString("N");
        string? prior=Environment.GetEnvironmentVariable(variable);
        string name="tool."+extension;
        string original=Path.Combine(f.Folder.FullName,"captured %"+variable+"%");
        string alternate=Path.Combine(f.Folder.FullName,"alternate");
        Directory.CreateDirectory(original);
        Directory.CreateDirectory(alternate);
        string target=Path.Combine(original,name);
        File.WriteAllText(target,"fixture only; never execute");
        File.WriteAllText(Path.Combine(alternate,name),"different fixture");
        try
        {
            Environment.SetEnvironmentVariable(variable,"{explorer}");
            var c=Cmd(relative?@".\"+name:target);
            // Preserve a literal percent-delimited name in an absolute target.
            if(!relative)c.Path=ExecutablePathResolver.FormatSelectedPath(target);
            c.WorkingDirectory="%"+variable+"%";
            f.Publish(c);
            int reads=0;
            f.Runner.ExplorerDirectory=()=>
            {
                reads++;
                Environment.SetEnvironmentVariable(variable,change switch
                {
                    "other-directory"=>alternate,
                    "blank"=>" ",
                    _=>null
                });
                return Task.FromResult<string?>(original);
            };
            Assert.True(await Invoke(f));
            Assert.Equal(1,reads);
            var start=Assert.Single(f.Starts);
            Assert.Equal(original,start.WorkingDirectory);
            if(extension=="cmd")Assert.Equal(target,start.Environment[BatchEnvironment.FileVariable]);
            else Assert.Equal(target,start.FileName);
            Assert.Empty(f.Host.Messages);
            Assert.Empty(f.Host.Warnings);
            Assert.Empty(f.Host.Exceptions);
        }
        finally {Environment.SetEnvironmentVariable(variable,prior);}
    }

    [Theory]
    [InlineData("exe",false)]
    [InlineData("exe",true)]
    [InlineData("cmd",false)]
    [InlineData("cmd",true)]
    public async Task MissingCapturedExplorerDoesNotSwitchToChangedEnvironmentDirectory(string extension,bool relative)
    {
        using var f=new FlowHostFixture();
        string variable="REBORN_MISSING_DIRECTORY_"+Guid.NewGuid().ToString("N");
        string? prior=Environment.GetEnvironmentVariable(variable);
        string name="tool."+extension;
        string original=f.FileTarget(name);
        string alternate=Path.Combine(f.Folder.FullName,"alternate");
        Directory.CreateDirectory(alternate);
        File.WriteAllText(Path.Combine(alternate,name),"different fixture");
        try
        {
            Environment.SetEnvironmentVariable(variable,"{explorer}");
            var c=Cmd(relative?@".\"+name:original);
            c.WorkingDirectory="%"+variable+"%";
            f.Publish(c);
            int reads=0;
            f.Runner.ExplorerDirectory=()=>
            {
                reads++;
                Environment.SetEnvironmentVariable(variable,alternate);
                return Task.FromResult<string?>(null);
            };
            Assert.Equal(!relative,await Invoke(f));
            Assert.Equal(1,reads);
            if(relative)
            {
                Assert.Empty(f.Starts);
                Assert.Equal("Error: File Not Found",Assert.Single(f.Host.Messages).Title);
            }
            else
            {
                var start=Assert.Single(f.Starts);
                Assert.Equal(f.Folder.FullName,start.WorkingDirectory);
                if(extension=="cmd")Assert.Equal(original,start.Environment[BatchEnvironment.FileVariable]);
                else Assert.Equal(original,start.FileName);
                Assert.Empty(f.Host.Messages);
            }
            Assert.Empty(f.Host.Exceptions);
        }
        finally {Environment.SetEnvironmentVariable(variable,prior);}
    }

    [Theory]
    [InlineData("exe",false,"alternate")]
    [InlineData("exe",false,"blank")]
    [InlineData("exe",false,"unset")]
    [InlineData("exe",true,"alternate")]
    [InlineData("exe",true,"blank")]
    [InlineData("exe",true,"unset")]
    [InlineData("cmd",false,"alternate")]
    [InlineData("cmd",false,"blank")]
    [InlineData("cmd",false,"unset")]
    [InlineData("cmd",true,"alternate")]
    [InlineData("cmd",true,"blank")]
    [InlineData("cmd",true,"unset")]
    public async Task ExecutableTemplateIsCapturedBeforeExplorerDiscovery(string extension,bool relative,string change)
    {
        using var f=new FlowHostFixture();
        string variable="REBORN_EXECUTABLE_CAPTURE_"+Guid.NewGuid().ToString("N");
        string? prior=Environment.GetEnvironmentVariable(variable);
        string name="original."+extension,other="alternate."+extension;
        string original=f.FileTarget(name),alternate=f.FileTarget(other);
        try
        {
            Environment.SetEnvironmentVariable(variable,relative?@".\"+name:original);
            var c=Cmd("%"+variable+"%");
            c.WorkingDirectory="{explorer}";
            f.Publish(c);
            int reads=0;
            f.Runner.ExplorerDirectory=()=>
            {
                reads++;
                Environment.SetEnvironmentVariable(variable,change switch
                {
                    "alternate"=>relative?@".\"+other:alternate,
                    "blank"=>" ",
                    _=>null
                });
                return Task.FromResult<string?>(f.Folder.FullName);
            };
            Assert.True(await Invoke(f));
            Assert.Equal(1,reads);
            var start=Assert.Single(f.Starts);
            Assert.Equal(f.Folder.FullName,start.WorkingDirectory);
            if(extension=="cmd")Assert.Equal(original,start.Environment[BatchEnvironment.FileVariable]);
            else Assert.Equal(original,start.FileName);
            Assert.Empty(f.Host.Messages);
            Assert.Empty(f.Host.Warnings);
            Assert.Empty(f.Host.Exceptions);
        }
        finally {Environment.SetEnvironmentVariable(variable,prior);}
    }


    [Fact]
    public void InitRepairsNullLegacyCommandCollectionWithoutPublishingInvalidResults()
    {
        using var f=new FlowHostFixture(Cmd("https://example.com"));
        f.Host.Settings.Commands=null!;
        f.Runner.Init(f.Context);
        Assert.NotNull(f.Host.Settings.Commands);
        Assert.Empty(f.Host.Settings.Commands);
        Assert.Empty(f.Runner.Query(FlowHostFixture.QueryFor("")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SupersededElevatedExplorerLaunchDoesNotSendOldMonitorTarget(bool batch)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget(batch?"fixture.cmd":"fixture.exe"),template:"{0}");
        c.RunAsAdministrator=true;c.MoveExistingWindow=true;c.WorkingDirectory="{explorer}";
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.ExplorerDirectory=()=>
        {
            using var newer=PlacementCoordinator.Register();
            Assert.True(PlacementCoordinator.Supersede(WindowPlacementService.PlacementKey(c.Path),newer));
            return Task.FromResult<string?>(f.Folder.FullName);
        };
        int helperChecks=0;
        f.Runner.HelperExists=_=>{helperChecks++;return true;};
        f.Runner.CaptureSnapshot=_=>throw new InvalidOperationException("Old request must not capture");
        Assert.True(await Invoke(f,"t value"));
        var start=Assert.Single(f.Starts);
        Assert.Equal("runas",start.Verb);
        Assert.Equal(batch?1:0,helperChecks);
        if(batch)
        {
            var request=HelperLaunchRequest.Parse(start.ArgumentList.ToArray(),_=>true);
            Assert.Equal("",request.Monitor);
            Assert.Equal("value",request.BatchValues!["RUNNER_REBORN_ARG_0"]);
        }
        else Assert.Equal(c.Path,start.FileName);
    }

    // d737b66 branch 209: the second serialization can overlap a settings
    // change after a concurrent invocation forced a monitor-less request.
    [Theory]
    [InlineData(false,"removed")]
    [InlineData(false,"changed")]
    [InlineData(false,"equivalent")]
    [InlineData(true,"removed")]
    [InlineData(true,"changed")]
    [InlineData(true,"equivalent")]
    public async Task SupersededHelperRequestIsRevalidatedAfterMonitorlessSerialization(bool batch,string outcome)
    {
        using var f=new FlowHostFixture();
        var c=Cmd(f.FileTarget(batch?"fixture.cmd":"fixture.exe"),template:"{0}");
        c.RunAsAdministrator=true;
        c.MoveExistingWindow=true;
        f.Publish(c);
        f.Runner.CaptureTarget=_=>Target();
        f.Runner.HelperExists=_=>true;
        var requests=new List<HelperLaunchRequest>();
        f.Runner.BuildHelperStart=(helper,monitor,executable,args,directory,move,hide,values)=>
        {
            var start=LaunchOptions.BuildHelper(helper,monitor,executable,args,directory,move,hide,values);
            var request=HelperLaunchRequest.Parse(start.ArgumentList.ToArray(),_=>true);
            requests.Add(request);
            if(requests.Count==1)
            {
                using var newer=PlacementCoordinator.Register();
                Assert.True(PlacementCoordinator.Supersede(WindowPlacementService.PlacementKey(c.Path),newer));
            }
            else
            {
                if(outcome=="removed")f.Publish();
                else
                {
                    var updated=c.Snapshot();
                    if(outcome=="changed")updated.Description="new configuration";
                    f.Publish(updated);
                }
            }
            return start;
        };
        bool expected=outcome=="equivalent";
        Assert.Equal(expected,await Invoke(f,"t value"));
        Assert.Equal(2,requests.Count);
        Assert.Equal(Target().Device,requests[0].Monitor);
        Assert.True(requests[0].MoveExisting);
        Assert.Equal("",requests[1].Monitor);
        Assert.False(requests[1].MoveExisting);
        if(batch)Assert.Equal("value",requests[1].BatchValues!["RUNNER_REBORN_ARG_0"]);
        if(expected)
        {
            var started=HelperLaunchRequest.Parse(Assert.Single(f.Starts).ArgumentList.ToArray(),_=>true);
            Assert.Equal("",started.Monitor);
            Assert.Equal(requests[1].Arguments,started.Arguments);
            Assert.Empty(f.Host.Messages);
        }
        else
        {
            Assert.Empty(f.Starts);
            Assert.Equal("Command changed",Assert.Single(f.Host.Messages).Title);
        }
    }

    [Fact]
    public void FailedHostWritePreservesExactPreviousSettingsWithoutOverwritingExternalFile()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture(new Command{Shortcut="a",Path="https://example.org/"});
            var panel=f.CreateCommandsPanel();
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            var path=System.IO.Path.Combine(f.Folder.FullName,"Settings.json");
            var original=System.Text.Json.JsonSerializer.Serialize(f.Host.Settings);
            System.IO.File.WriteAllText(path,original);
            vm.IncludeKeywordMatch=false;
            f.Host.TransformSavedPayload=_=>"{ broken";
            vm.SaveChanges();
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(f.Host.Settings.IncludeKeywordMatch);
            Assert.Equal("{ broken",System.IO.File.ReadAllText(path));
            var backup=Assert.Single(System.IO.Directory.GetFiles(f.Folder.FullName,"Settings.json.reborn-recovery-*"));
            Assert.Equal(original,System.IO.File.ReadAllText(backup));
        });
    }
}
