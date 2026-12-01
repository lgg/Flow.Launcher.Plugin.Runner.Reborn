using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace RunnerReborn.Tests;

public class WindowPlacementTests
{
    private static WindowPlacementService.Rect R(int l,int t,int r,int b) => new() { Left=l, Top=t, Right=r, Bottom=b };
    private static WindowPlacementService.LaunchSnapshot Snapshot(params WindowPlacementService.Window[] prior)
    {
        var map = new Dictionary<IntPtr, WindowPlacementService.Window>();
        foreach (var w in prior) map[w.Handle] = w;
        return new(new("display", new IntPtr(100)), map, new IntPtr(100));
    }
    private static readonly int Root = int.MaxValue - 1;
    private static readonly int Other = int.MaxValue - 2;
    private static readonly IReadOnlyDictionary<int,long> NoChildren = new Dictionary<int,long>();

#if !HELPER_TESTS
    [Fact] public void SystemDefaultDoesNotInspectDesktop() => Assert.Null(WindowPlacementService.Capture(new Command()));
#endif
    [Fact] public void FitNegativeMonitor()
    {
        var result = WindowPlacementService.FitToWorkArea(R(100,100,900,700), R(0,0,1920,1040), R(-1280,0,0,1000));
        Assert.NotNull(result);
        Assert.Equal(-1180, result!.Value.Left);
        Assert.Equal(-380, result.Value.Right);
    }
    [Fact] public void ClampOversizeWindow()
    {
        var result = WindowPlacementService.FitToWorkArea(R(100,100,2100,1600), R(0,0,2560,1440), R(1920,40,3200,900));
        Assert.Equal(R(1920,40,3200,900), result!.Value);
    }
    [Fact] public void InvalidGeometry() => Assert.Null(WindowPlacementService.FitToWorkArea(R(0,0,0,0), R(0,0,100,100), R(0,0,100,100)));
    [Fact] public void DescendantAndCycle()
    {
        var parents = new Dictionary<int,int> { [3]=2,[2]=1,[4]=5,[5]=4 };
        Assert.True(WindowPlacementService.DescendsFrom(3,1,parents));
        Assert.False(WindowPlacementService.DescendsFrom(4,1,parents));
    }
    [Fact] public void NewRootWindowEligibleButUnrelatedIsNot()
    {
        var root = new WindowPlacementService.Window(new IntPtr(1),Root,1000,@"C:\a.exe","Main");
        var unrelated = new WindowPlacementService.Window(new IntPtr(2),Other,1000,@"C:\b.exe","Main");
        Assert.True(WindowPlacementService.IsEligible(root,Snapshot(),Root,1000,NoChildren,@"C:\a.exe",new IntPtr(2),false));
        Assert.False(WindowPlacementService.IsEligible(unrelated,Snapshot(),Root,1000,NoChildren,@"C:\a.exe",new IntPtr(2),true));
        Assert.False(WindowPlacementService.IsEligible(root,Snapshot(),Root,900,NoChildren,null,new IntPtr(2),false));
    }
    [Fact] public void ExistingWindowRequiresOptInAndActivation()
    {
        var existing = new WindowPlacementService.Window(new IntPtr(2),Other,900,@"C:\a.exe","Main");
        var snapshot = Snapshot(existing);
        Assert.False(WindowPlacementService.IsEligible(existing,snapshot,Root,1000,NoChildren,@"C:\a.exe",new IntPtr(2),false));
        Assert.True(WindowPlacementService.IsEligible(existing,snapshot,Root,1000,NoChildren,@"C:\a.exe",new IntPtr(2),true));
        Assert.False(WindowPlacementService.IsEligible(existing,snapshot,Root,1000,NoChildren,@"C:\a.exe",new IntPtr(3),true));
    }
    [Fact] public void ChildIdentityAndAmbiguousWindows()
    {
        var child = new WindowPlacementService.Window(new IntPtr(3),Other,1100,@"C:\child.exe","Main");
        var another = new WindowPlacementService.Window(new IntPtr(4),Other,1100,@"C:\child.exe","Main");
        Assert.True(WindowPlacementService.IsEligible(child,Snapshot(),Root,1000,new Dictionary<int,long>{[Other]=1100},null,IntPtr.Zero,false));
        Assert.Null(WindowPlacementService.SelectCandidate(new[]{child,another},IntPtr.Zero));
        Assert.Equal(another, WindowPlacementService.SelectCandidate(new[]{child,another},another.Handle));
    }
    [Fact] public void SnapshotDoesNotMoveAnyWindow()
    {
        var snapshot = WindowPlacementService.BeforeLaunch(new("test-device", IntPtr.Zero));
        Assert.NotNull(snapshot.Before);
    }
    [Fact] public void StrongProcessIdentityBeatsForegroundBrokerCandidate()
    {
        var root = new WindowPlacementService.Window(new IntPtr(1),Root,1000,@"C:\a.exe","Main");
        var other = new WindowPlacementService.Window(new IntPtr(2),Other,1000,@"C:\a.exe","Main");
        var snapshot = Snapshot();
        var candidates = new[] {
            (root, WindowPlacementService.Evidence(root,snapshot,Root,1000,NoChildren,@"C:\a.exe",other.Handle,false)),
            (other, WindowPlacementService.Evidence(other,snapshot,Root,1000,NoChildren,@"C:\a.exe",other.Handle,false))
        };
        Assert.Equal(root, WindowPlacementService.SelectBestCandidate(candidates,other.Handle));
    }

    [Fact] public void HiddenOrInaccessibleOldWindowIsNotNew()
    {
        var old = new WindowPlacementService.Window(new IntPtr(2),Other,0,null);
        var visible = old with { Started=1000, Path=@"C:\a.exe", ClassName="Main" };
        Assert.False(WindowPlacementService.IsEligible(visible,Snapshot(old),Root,1000,NoChildren,@"C:\a.exe",visible.Handle,false));
        Assert.True(WindowPlacementService.IsEligible(visible,Snapshot(old),Root,1000,NoChildren,@"C:\a.exe",visible.Handle,true));
    }

    [Fact] public void UnrelatedDescendantNotActivatedIsSkipped()
    {
        var child = new WindowPlacementService.Window(new IntPtr(3),Other,1100,@"C:\updater.exe","Main");
        Assert.False(WindowPlacementService.IsEligible(child,Snapshot(),Root,1000,new Dictionary<int,long>{[Other]=1100},@"C:\a.exe",IntPtr.Zero,false));
    }
    [Fact] public void StorePackageFamilyWorksAcrossInstallDrives()
    {
        Assert.True(WindowPlacementService.MatchesExecutable(@"D:\WindowsApps\Microsoft.WindowsTerminal_123\WindowsTerminal.exe","terminal-package","Microsoft.WindowsTerminal_8wekyb3d8bbwe"));
        Assert.False(WindowPlacementService.MatchesExecutable(@"D:\unknown\WindowsTerminal.exe","terminal-package","Unrelated_123"));
        Assert.False(WindowPlacementService.MatchesExecutable(@"D:\WindowsApps\Microsoft.WindowsTerminal_123\helper.exe","terminal-package","Microsoft.WindowsTerminal_8wekyb3d8bbwe"));
    }
    [Fact] public void OrdinaryLiveRootDoesNotUseLooseForegroundMatch()
    {
        var other=new WindowPlacementService.Window(new IntPtr(2),Other,1000,@"C:\app.exe","Main");
        var snapshot=Snapshot();
        Assert.Equal(WindowPlacementService.MatchEvidence.None,WindowPlacementService.Evidence(other,snapshot,Root,1000,NoChildren,@"C:\app.exe",other.Handle,true,false));
        Assert.Equal(WindowPlacementService.MatchEvidence.NewActivation,WindowPlacementService.Evidence(other,snapshot,Root,1000,NoChildren,@"C:\app.exe",other.Handle,true,true));
    }
    [Fact] public void PackageSpecificAliasDoesNotMatchOtherTerminalEdition()
    {
        var basePath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps");
        var alias=System.IO.Path.Combine(basePath,"Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe","wt.exe");
        Assert.Equal("terminal-preview",WindowPlacementService.ExpectedWindowExecutable(alias));
        Assert.True(WindowPlacementService.MatchesExecutable(@"D:\WindowsApps\WindowsTerminal.exe","terminal-preview","Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe"));
        Assert.False(WindowPlacementService.MatchesExecutable(@"D:\WindowsApps\WindowsTerminal.exe","terminal-preview","Microsoft.WindowsTerminal_8wekyb3d8bbwe"));
    }
    [Fact] public void DescendantRejectsRecycledIntermediatePid()
    {
        var parents=new Dictionary<int,int>{{3,2},{2,1},{1,0}};
        var starts=new Dictionary<int,long>{{1,100},{2,300},{3,200}};
        Assert.False(WindowPlacementService.IsVerifiedDescendant(3,200,1,100,parents,new Dictionary<int,long>(),p=>starts.GetValueOrDefault(p)));
    }

    [Fact] public void DescendantAcceptsKnownExitedIntermediateButNotUnknownOne()
    {
        var parents=new Dictionary<int,int>{{3,2}};
        Assert.True(WindowPlacementService.IsVerifiedDescendant(3,300,1,100,parents,new Dictionary<int,long>{{2,200}},_=>0));
        Assert.False(WindowPlacementService.IsVerifiedDescendant(3,300,1,100,parents,new Dictionary<int,long>(),_=>0));
    }

    [Fact] public void DescendantAcceptsExitedRootAndRejectsReusedRoot()
    {
        var parents=new Dictionary<int,int>{{3,1}};
        Assert.True(WindowPlacementService.IsVerifiedDescendant(3,300,1,100,parents,new Dictionary<int,long>(),_=>0));
        Assert.False(WindowPlacementService.IsVerifiedDescendant(3,300,1,100,parents,new Dictionary<int,long>(),_=>200));
    }
    [Fact] public void InvalidSourceWorkAreaIsRejected()
        => Assert.Null(WindowPlacementService.FitToWorkArea(R(0,0,10,10),R(10,0,0,100),R(0,0,100,100)));

    [Fact] public void ExtremeCoordinateOffsetsDoNotWrap()
    {
        var result=WindowPlacementService.FitToWorkArea(
            R(int.MaxValue-100,10,int.MaxValue-50,60),
            R(int.MinValue,0,int.MinValue+100,100),
            R(0,0,1920,1080));
        Assert.Equal(R(1870,10,1920,60),result!.Value);
    }
    [Fact] public void ProtocolPlacementRequiresNewForegroundRootWindow()
    {
        var root=new WindowPlacementService.Window(new IntPtr(1),Root,1000,@"C:\browser.exe","Main");
        var child=new WindowPlacementService.Window(new IntPtr(2),Other,1100,@"C:\browser.exe","Main");
        Assert.Equal(WindowPlacementService.MatchEvidence.NewRoot,
            WindowPlacementService.Evidence(root,Snapshot(),Root,1000,NoChildren,null,root.Handle,true,true,true));
        Assert.Equal(WindowPlacementService.MatchEvidence.None,
            WindowPlacementService.Evidence(root,Snapshot(root),Root,1000,NoChildren,null,root.Handle,true,true,true));
        Assert.Equal(WindowPlacementService.MatchEvidence.None,
            WindowPlacementService.Evidence(root,Snapshot(),Root,1000,NoChildren,null,IntPtr.Zero,true,true,true));
        Assert.Equal(WindowPlacementService.MatchEvidence.None,
            WindowPlacementService.Evidence(child,Snapshot(),Root,1000,new Dictionary<int,long>{{Other,1100}},null,child.Handle,true,true,true));
    }
    [Theory]
    [InlineData(@"C:\folder\document.pdf",true)]
    [InlineData(@"C:\folder\app.lnk",true)]
    [InlineData(@"C:\folder\script.ps1",true)]
    [InlineData("https://example.com",true)]
    [InlineData(@"C:\folder\app.exe",false)]
    [InlineData(@"C:\folder\app.com",false)]
    [InlineData(@"C:\folder\script.cmd",false)]
    public void ShellAssociationsRequireStricterRootEvidence(string path,bool expected)
        => Assert.Equal(expected,WindowPlacementService.RequiresExactShellRoot(path));

    [Fact] public void NativeComExecutableHasAnExplicitIdentity()
        => Assert.Equal(@"C:\folder\app.com",WindowPlacementService.ExpectedWindowExecutable(@"C:\folder\app.com"));
    private static ProcessStartInfo TerminalStart(string arguments) =>
        LaunchOptions.Build(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft","WindowsApps","wt.exe"),arguments,null,false,false);

    [Fact] public void MissingSnapshotNeverAppliesNativePositionHint()
    {
        var start=TerminalStart("-w new");
        Assert.False(WindowPlacementService.ApplyNativePositionHint(start,null,
            prepare:(_,_,_)=>throw new InvalidOperationException("Must not prepare a hint without a baseline")));
        Assert.Equal("-w new",start.Arguments);
    }

    [Fact] public void SnapshotAllowsOptionalHintButPreservesExplicitPosition()
    {
        var start=TerminalStart("-w new");
        Assert.True(WindowPlacementService.ApplyNativePositionHint(start,Snapshot(),
            prepare:(_,args,_)=>TerminalArguments.WithPosition(args,-1280,48)));
        Assert.Equal("--pos=-1280,48 -w new",start.Arguments);
        start=TerminalStart("-w new --pos=3,4");
        Assert.False(WindowPlacementService.ApplyNativePositionHint(start,Snapshot(),
            prepare:(_,args,_)=>TerminalArguments.WithPosition(args,-1280,48)));
        Assert.Equal("-w new --pos=3,4",start.Arguments);
    }

    [Fact] public void OptionalHintCannotTurnValidLaunchIntoLengthError()
    {
        var start=TerminalStart("-w new");
        int limit=CommandArguments.MaximumCommandLineLength-CommandArguments.Quote(start.FileName).Length-2;
        start.Arguments="-w new "+new string('x',limit-7);
        var original=start.Arguments;
        LaunchOptions.Validate(start.FileName,original,start.WorkingDirectory,false,null);
        Assert.False(WindowPlacementService.ApplyNativePositionHint(start,Snapshot(),
            prepare:(_,args,_)=>TerminalArguments.WithPosition(args,100,100)));
        Assert.Equal(original,start.Arguments);
    }

    [Fact] public void HintPreparationFailureLeavesOriginalArguments()
    {
        var start=TerminalStart("-w new");
        string? warning=null;
        Assert.False(WindowPlacementService.ApplyNativePositionHint(start,Snapshot(),message=>warning=message,
            (_,_,_)=>throw new InvalidOperationException("fixture failure")));
        Assert.Contains("fixture failure",warning);
        Assert.Equal("-w new",start.Arguments);
    }
    [Fact] public void HintDiagnosticFailureCannotAbortLaunchPreparation()
    {
        var start=TerminalStart("-w new");
        Assert.False(WindowPlacementService.ApplyNativePositionHint(start,Snapshot(),
            _=>throw new InvalidOperationException("logger failure"),
            (_,_,_)=>throw new InvalidOperationException("optional hint failure")));
        Assert.Equal("-w new",start.Arguments);
    }
    [Fact] public void ExtendedDosAndUncPathsUseSamePlacementIdentity()
    {
        Assert.True(WindowPlacementService.MatchesExecutable(@"C:\app\tool.exe",@"\\?\C:\app\tool.exe"));
        Assert.True(WindowPlacementService.MatchesExecutable(@"\\server\share\tool.exe",@"\\?\UNC\server\share\tool.exe"));
        Assert.Equal(WindowPlacementService.PlacementKey(@"C:\app\tool.exe"),
            WindowPlacementService.PlacementKey(@"\\?\C:\app\tool.exe"));
        Assert.False(WindowPlacementService.MatchesExecutable(@"C:\app\tool.exe",@"\\?\C:\app.\tool.exe"));
    }

    [Fact] public void ExtendedTerminalAliasRetainsPackageIdentity()
    {
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft","WindowsApps","wt.exe");
        Assert.Equal("terminal-package",WindowPlacementService.TerminalAliasFamily(@"\\?\"+path));
        Assert.Equal("terminal-package",WindowPlacementService.PlacementKey(@"\\?\"+path));
    }
    [Theory]
    [InlineData(@"\\?\C:\app\NUL.exe")]
    [InlineData(@"\\?\C:\app\COM¹.exe")]
    [InlineData(@"\\?\C:\app\file.exe:stream")]
    public void LiteralExtendedDeviceOrStreamNameIsNotCollapsed(string path)
        => Assert.Equal(path,ExecutablePathResolver.ExecutableIdentity(path));
    [Theory]
    [InlineData(0,0,true)]
    [InlineData(0,5,false)]
    [InlineData(0,1400,false)]
    [InlineData(0x00040000,0,true)]
    [InlineData(0x00000080,0,false)]
    [InlineData(0x08000000,0,false)]
    [InlineData(0x08000080,0,false)]
    public void UnknownOrExcludedExtendedStylesDoNotAuthorizeMovement(int style,int error,bool allowed)
        => Assert.Equal(allowed,WindowPlacementService.AllowsExtendedWindowStyle(style,error));

    [Theory]
    [InlineData(null,null,false)]
    [InlineData("","",false)]
    [InlineData("MainWindow",null,false)]
    [InlineData(null,"MainWindow",false)]
    [InlineData("MainWindow","MainWindow",true)]
    [InlineData("MainWindow","ConsoleWindowClass",false)]
    public void FinalClassIdentityRequiresTwoKnownEqualNames(string? expected,string? observed,bool same)
        => Assert.Equal(same,WindowPlacementService.HasSameWindowClass(expected,observed));

    [Theory]
    [InlineData("stable","terminal-stable")]
    [InlineData("preview","terminal-preview")]
    [InlineData("generic","terminal-package")]
    [InlineData("ordinary",null)]
    public void TerminalAliasFamilyRecognizesExactWindowsAppsLocations(string kind,string? expected)
    {
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps");
        string path=kind switch
        {
            "stable"=>Path.Combine(root,"Microsoft.WindowsTerminal_8wekyb3d8bbwe","wt.exe"),
            "preview"=>Path.Combine(root,"Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe","wt.exe"),
            "generic"=>Path.Combine(root,"wt.exe"),
            _=>Path.Combine(root,"other","wt.exe")
        };
        Assert.Equal(expected,WindowPlacementService.TerminalAliasFamily(path));
        Assert.Equal(expected!=null,WindowPlacementService.IsTerminalAlias(path));
        Assert.Equal(expected==null?path:"terminal-package",WindowPlacementService.PlacementKey(path));
        Assert.Equal(expected ?? path,WindowPlacementService.ExpectedWindowExecutable(path));
    }

    [Fact] public void SystemTaskManagerIdentityUsesCanonicalSystemDirectorySpelling()
    {
        string path=Path.Combine(Environment.SystemDirectory,"TASKMGR.EXE");
        Assert.Equal(Path.Combine(Environment.SystemDirectory,"Taskmgr.exe"),WindowPlacementService.ExpectedWindowExecutable(path));
        Assert.Equal(@"C:\fixture\TASKMGR.EXE",WindowPlacementService.ExpectedWindowExecutable(@"C:\fixture\TASKMGR.EXE"));
    }

    [Theory]
    [InlineData(@"C:\fixture\document.txt")]
    [InlineData(@"C:\fixture\script.bat")]
    [InlineData(@"C:\fixture\script.cmd")]
    [InlineData("mailto:example@example.com")]
    public void ShellAndBatchTargetsDoNotPromiseExecutableIdentity(string path)
        => Assert.Null(WindowPlacementService.ExpectedWindowExecutable(path));

    [Fact] public void NonTerminalSnapshotDoesNotRequestNativePositionHint()
    {
        var start=LaunchOptions.Build(@"C:\fixture\tool.exe","-w new",null,false,false);
        Assert.False(WindowPlacementService.ApplyNativePositionHint(start,Snapshot(),
            prepare:(_,_,_)=>throw new InvalidOperationException("No Terminal hint for ordinary executable")));
        Assert.Equal("-w new",start.Arguments);
    }
}
