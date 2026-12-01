using System;
using System.Collections.Generic;
using System.IO;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class WindowEvidenceTests
{
    private static readonly int Root=int.MaxValue-10,Other=int.MaxValue-11;
    private const string Exe=@"C:\fixture\app.exe",Different=@"C:\fixture\other.exe";
    private static IntPtr H(int value)=>new(value);
    private static Window W(int handle,int pid,long started,string? path=Exe)=>new(H(handle),pid,started,path,"Main");
    private static LaunchSnapshot Snapshot(Window? old=null,long time=100,int foreground=99)=>
        new(new Target("fixture",H(98)),old==null?new():new(){[old.Handle]=old},H(foreground),time);

    [Theory]
    [InlineData("flow")]
    [InlineData("self")]
    [InlineData("unknown-time")]
    public void ExcludedWindowsCannotBeAuthorizedByOtherwiseMatchingEvidence(string mode)
    {
        var candidate=W(mode=="flow"?98:1,mode=="self"?Environment.ProcessId:Root,mode=="unknown-time"?0:150);
        Assert.Equal(MatchEvidence.None,Evidence(candidate,Snapshot(),candidate.Pid,candidate.Started,
            new Dictionary<int,long>{{candidate.Pid,candidate.Started}},Exe,candidate.Handle,true));
    }

    [Theory]
    [InlineData(false,false,false)]
    [InlineData(false,true,true)]
    [InlineData(true,false,true)]
    [InlineData(true,true,true)]
    public void NewlyObservedRootRequiresNewProcessOrActivation(bool startedAfterCapture,bool activated,bool eligible)
    {
        long time=startedAfterCapture?150:50;
        var candidate=W(1,Root,time);
        Assert.Equal(eligible?MatchEvidence.NewRoot:MatchEvidence.None,
            Evidence(candidate,Snapshot(),Root,time,new Dictionary<int,long>(),Exe,activated?H(1):H(99),false,false));
    }

    [Theory]
    [InlineData("new-pid",(int)MatchEvidence.NewRoot)]
    [InlineData("new-time",(int)MatchEvidence.NewRoot)]
    [InlineData("unknown-old-time",(int)MatchEvidence.None)]
    [InlineData("same-identity",(int)MatchEvidence.None)]
    public void BaselineHandleReuseRequiresPositiveIdentityEvidence(string mode,int expected)
    {
        var candidate=W(1,Root,150);
        var old=W(1,mode=="new-pid"?Other:Root,mode=="new-time"?120:mode=="unknown-old-time"?0:150);
        Assert.Equal((MatchEvidence)expected,Evidence(candidate,Snapshot(old),Root,150,new Dictionary<int,long>(),Exe,H(1),false,false));
    }

    [Theory]
    [InlineData(true,true,true)]
    [InlineData(false,true,false)]
    [InlineData(true,false,false)]
    [InlineData(false,false,false)]
    public void ExistingRootWindowRequiresOptInAndForegroundButNotNewActivation(bool optIn,bool foreground,bool eligible)
    {
        var candidate=W(1,Root,50);
        Assert.Equal(eligible?MatchEvidence.ExistingActivation:MatchEvidence.None,
            Evidence(candidate,Snapshot(candidate,foreground:1),Root,50,new Dictionary<int,long>(),Exe,
                foreground?H(1):H(2),optIn,false));
    }

    [Theory]
    [InlineData("exact",(int)MatchEvidence.NewDescendant)]
    [InlineData("no-expected",(int)MatchEvidence.NewDescendant)]
    [InlineData("activated-other",(int)MatchEvidence.NewDescendant)]
    [InlineData("unrelated-background",(int)MatchEvidence.None)]
    [InlineData("old-time",(int)MatchEvidence.None)]
    [InlineData("reused-pid",(int)MatchEvidence.None)]
    public void DescendantEvidenceRequiresCorrectCreationTimeAndExecutableOrActivation(string mode,int expected)
    {
        var candidate=W(1,Other,mode=="old-time"?80:170,mode is "activated-other" or "unrelated-background"?Different:Exe);
        var known=new Dictionary<int,long>{{Other,mode=="reused-pid"?169:candidate.Started}};
        Assert.Equal((MatchEvidence)expected,Evidence(candidate,Snapshot(),Root,120,known,mode=="no-expected"?null:Exe,
            mode=="activated-other"?H(1):H(99),false,false));
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("none")]
    [InlineData("ambiguous")]
    public void CandidateSelectionNeverFallsBackToWeakerOrUnidentifiedWindow(string mode)
    {
        var a=W(1,Root,150);var b=W(2,Root,150);var c=W(3,Other,160);
        (Window Window,MatchEvidence Evidence)[] candidates=mode switch
        {
            "empty"=>Array.Empty<(Window,MatchEvidence)>(),
            "none"=>new[]{(a,MatchEvidence.None)},
            _=>new[]{(a,MatchEvidence.NewRoot),(b,MatchEvidence.NewRoot),(c,MatchEvidence.NewActivation)}
        };
        Assert.Null(SelectBestCandidate(candidates,H(3)));
    }

    [Theory]
    [InlineData("stable","terminal-package",true)]
    [InlineData("preview","terminal-package",true)]
    [InlineData("stable","terminal-stable",true)]
    [InlineData("preview","terminal-stable",false)]
    [InlineData("stable","terminal-preview",false)]
    [InlineData("preview","terminal-preview",true)]
    [InlineData("lookalike","terminal-package",false)]
    public void TerminalInstallPathFallbackRecognizesOnlyKnownPackagePrefixes(string edition,string expected,bool matches)
    {
        string packages=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
        string folder=edition=="stable"?"Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe":
            edition=="preview"?"Microsoft.WindowsTerminalPreview_1.2.3.4_x64__8wekyb3d8bbwe":"Microsoft.WindowsTerminalFake_1.2.3";
        string path=Path.Combine(packages,folder,"WindowsTerminal.exe");
        Assert.Equal(matches,MatchesExecutable(path,expected));
        Assert.False(MatchesExecutable(Path.Combine(packages,folder,"helper.exe"),expected));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void KnownPackageFamilyCanIdentifyUnavailableImagePathButNotUnknownPackage(string? path)
    {
        Assert.True(MatchesExecutable(path,"terminal-package","Microsoft.WindowsTerminal_8wekyb3d8bbwe"));
        Assert.False(MatchesExecutable(path,"terminal-package","Unrelated_123"));
        Assert.False(MatchesExecutable(path,"terminal-package"));
        Assert.False(MatchesExecutable(path,Exe));
    }

    [Theory]
    [InlineData("zero-child")]
    [InlineData("zero-root")]
    [InlineData("older-child")]
    [InlineData("same-pid")]
    public void InvalidDescendantIdentityNeverReadsCurrentProcessTimes(string mode)
    {
        int child=mode=="same-pid"?1:3;
        long time=mode=="zero-child"?0:mode=="older-child"?99:200;
        long rootTime=mode=="zero-root"?0:100;
        Assert.False(IsVerifiedDescendant(child,time,1,rootTime,new Dictionary<int,int>{{3,1}},
            new Dictionary<int,long>(),_=>throw new InvalidOperationException("No valid identity")));
    }

    [Theory]
    [InlineData("unreadable-live",false)]
    [InlineData("exited-known",true)]
    [InlineData("reused-known",false)]
    [InlineData("known-too-old",false)]
    [InlineData("known-too-new",false)]
    [InlineData("live-known",true)]
    public void KnownParentMustHaveChronologicallyValidAndNonRecycledIdentity(string mode,bool expected)
    {
        var parents=new Dictionary<int,int>{{3,2}};
        if(mode=="unreadable-live")parents[2]=0;
        long known=mode=="known-too-old"?99:mode=="known-too-new"?201:150;
        long live=mode=="live-known"?150:mode=="reused-known"?160:0;
        Assert.Equal(expected,IsVerifiedDescendant(3,200,1,100,parents,new Dictionary<int,long>{{2,known}},_=>live));
    }

    [Fact] public void ParentCycleWithEqualTimestampsCannotBecomeVerifiedDescendant()
    {
        var parents=new Dictionary<int,int>{{3,2},{2,3}};
        Assert.False(IsVerifiedDescendant(3,200,1,100,parents,new Dictionary<int,long>(),_=>200));
    }

    [Theory]
    [InlineData("source-height")]
    [InlineData("target-width")]
    [InlineData("target-height")]
    [InlineData("old-width")]
    [InlineData("old-height")]
    [InlineData("width-overflow")]
    [InlineData("height-overflow")]
    public void InvalidGeometryIsRejectedBeforeClamping(string mode)
    {
        Rect old=new(){Left=0,Top=0,Right=100,Bottom=100};
        Rect source=old,target=old;
        switch(mode)
        {
            case "source-height":source.Bottom=0;break;
            case "target-width":target.Right=0;break;
            case "target-height":target.Bottom=0;break;
            case "old-width":old.Right=0;break;
            case "old-height":old.Bottom=0;break;
            case "width-overflow":old.Left=target.Left=int.MinValue;old.Right=target.Right=int.MaxValue;break;
            case "height-overflow":old.Top=target.Top=int.MinValue;old.Bottom=target.Bottom=int.MaxValue;break;
        }
        Assert.Null(FitToWorkArea(old,source,target));
    }

    [Theory]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe",true,false,true)]
    [InlineData("Microsoft.WindowsTerminalPreview_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe",false,true,true)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_arm64__8wekyb3d8bbwe","WindowsTerminal.exe",true,true,true)]
    [InlineData("Microsoft.WindowsTerminalPreview_1.2.3.4_x86__8wekyb3d8bbwe","WindowsTerminal.exe",true,true,true)]
    [InlineData("microsoft.windowsterminal_1.2.3.4_neutral__8WEKYB3D8BBWE","WINDOWSTERMINAL.EXE",true,false,true)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64_resource_8wekyb3d8bbwe","WindowsTerminal.exe",true,false,true)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe",false,true,false)]
    [InlineData("Microsoft.WindowsTerminalPreview_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe",true,false,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__wrongpublisher","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe","nested\\WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe","helper.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminalFake_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_bad_x64__8wekyb3d8bbwe","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2_x64__8wekyb3d8bbwe","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4___8wekyb3d8bbwe","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64_extra_resource_8wekyb3d8bbwe","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64_8wekyb3d8bbwe","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe",false,false,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe\\nested","WindowsTerminal.exe",true,true,false)]
    [InlineData("Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe.bak",true,true,false)]
    public void TerminalPathFallbackRequiresDirectExecutableAndMicrosoftPackageIdentity(string directory,string exe,bool stable,bool preview,bool expected)
    {
        const string root=@"C:\Program Files\WindowsApps";
        string actual=Path.Combine(root,directory,exe);
        Assert.Equal(expected,MatchesTerminalInstallPath(actual,stable,preview,root));
    }

    [Theory]
    [InlineData(@"C:\Program Files\WindowsAppsOther")]
    [InlineData(@"C:\WindowsApps")]
    [InlineData(@"D:\Program Files\WindowsApps")]
    public void TerminalPathFallbackDoesNotTrustMatchingPackageOutsideProtectedRoot(string unrelatedRoot)
    {
        string actual=Path.Combine(unrelatedRoot,"Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe","WindowsTerminal.exe");
        Assert.False(MatchesTerminalInstallPath(actual,true,true,@"C:\Program Files\WindowsApps"));
    }

    [Fact] public void SafeExtendedDosTerminalPathUsesSamePackageIdentity()
    {
        const string root=@"C:\Program Files\WindowsApps";
        const string actual=@"\\?\C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.2.3.4_x64__8wekyb3d8bbwe\WindowsTerminal.exe";
        Assert.True(MatchesTerminalInstallPath(actual,true,false,root));
    }

    [Theory]
    [InlineData("zero-handle",false)]
    [InlineData("zero-handle",true)]
    [InlineData("zero-pid",false)]
    [InlineData("zero-pid",true)]
    [InlineData("negative-pid",false)]
    [InlineData("negative-pid",true)]
    [InlineData("zero-time",false)]
    [InlineData("zero-time",true)]
    [InlineData("negative-time",false)]
    [InlineData("negative-time",true)]
    [InlineData("null-class",false)]
    [InlineData("null-class",true)]
    [InlineData("empty-class",false)]
    [InlineData("empty-class",true)]
    public void IncompleteCandidateIdentityNeverSuppliesPlacementEvidence(string mode,bool existing)
    {
        var candidate=W(1,Root,150);
        candidate=mode switch
        {
            "zero-handle"=>candidate with {Handle=IntPtr.Zero},
            "zero-pid"=>candidate with {Pid=0},
            "negative-pid"=>candidate with {Pid=-1},
            "zero-time"=>candidate with {Started=0},
            "negative-time"=>candidate with {Started=-1},
            "null-class"=>candidate with {ClassName=null},
            "empty-class"=>candidate with {ClassName=""},
            _=>throw new ArgumentOutOfRangeException(nameof(mode))
        };
        var baseline=new LaunchSnapshot(new Target("fixture",new IntPtr(99)),
            existing?new(){[candidate.Handle]=candidate}:new(),new IntPtr(98),100);
        Assert.Equal(MatchEvidence.None,Evidence(candidate,baseline,candidate.Pid,candidate.Started,
            new Dictionary<int,long>{{candidate.Pid,candidate.Started}},Exe,candidate.Handle,true,true));
    }

    [Theory]
    [InlineData(0,200,1,100)]
    [InlineData(-1,200,1,100)]
    [InlineData(3,200,0,100)]
    [InlineData(3,200,-1,100)]
    [InlineData(3,-1,1,100)]
    [InlineData(3,200,1,-1)]
    public void MalformedDescendantIdentityIsRejectedBeforeAnyNativeLookup(int pid,long started,int root,long rootStarted)
        => Assert.False(IsVerifiedDescendant(pid,started,root,rootStarted,new Dictionary<int,int>{{pid,root}},
            new Dictionary<int,long>(),_=>throw new InvalidOperationException("No valid identity")));

    [Theory]
    [InlineData("terminal-stable","Microsoft.WindowsTerminal_8wekyb3d8bbwe",true)]
    [InlineData("terminal-stable","Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe",false)]
    [InlineData("terminal-preview","Microsoft.WindowsTerminal_8wekyb3d8bbwe",false)]
    [InlineData("terminal-preview","Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe",true)]
    [InlineData("terminal-package","Microsoft.WindowsTerminal_8wekyb3d8bbwe",true)]
    [InlineData("terminal-package","Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe",true)]
    [InlineData("terminal-package","OtherPublisher_8wekyb3d8bbwe",false)]
    public void KnownTerminalFamilyMustMatchRequestedEditionAndExecutableName(string expected,string family,bool match)
    {
        Assert.Equal(match,MatchesExecutable(null,expected,family));
        Assert.Equal(match,MatchesExecutable(@"C:\fixture\WindowsTerminal.exe",expected,family));
        Assert.False(MatchesExecutable(@"C:\fixture\unrelated.exe",expected,family));
    }

    [Theory]
    [InlineData(0L,false,true)]
    [InlineData(0L,true,false)]
    [InlineData(100L,false,true)]
    [InlineData(100L,true,true)]
    [InlineData(101L,false,false)]
    [InlineData(101L,true,false)]
    public void RootParentCanBeTrustedOnlyWithMatchingCreationOrConfirmedExit(long live,bool listed,bool expected)
    {
        var parents=new Dictionary<int,int>{{Other,Root}};
        if(listed)parents[Root]=0;
        Assert.Equal(expected,IsVerifiedDescendant(Other,200,Root,100,parents,
            new Dictionary<int,long>(),pid=>{Assert.Equal(Root,pid);return live;}));
    }

    [Theory]
    [InlineData(0,0L,false,false)]
    [InlineData(0,0L,true,false)]
    [InlineData(0,0L,false,true)]
    [InlineData(0,0L,true,true)]
    [InlineData(-1,150L,false,false)]
    [InlineData(-1,150L,true,false)]
    [InlineData(-1,150L,false,true)]
    [InlineData(-1,150L,true,true)]
    public void UnknownBaselinePidCannotProveNewWindowEvenIfRootIsFresh(int oldPid,long oldTime,bool optIn,bool foreground)
    {
        var candidate=W(1,Root,150);
        var old=W(1,oldPid,oldTime);
        var snapshot=Snapshot(old);
        var evidence=Evidence(candidate,snapshot,Root,150,new Dictionary<int,long>(),Exe,
            foreground?H(1):H(2),optIn,false);
        Assert.Equal(optIn&&foreground?MatchEvidence.ExistingActivation:MatchEvidence.None,evidence);
        Assert.Equal(MatchEvidence.None,Evidence(candidate,snapshot,Root,150,new Dictionary<int,long>(),
            null,foreground?H(1):H(2),optIn,false,shellAssociation:true));
    }

    // Exercise the chronological invariant at the exact root-start boundary.
    [Theory]
    [InlineData(99L,false)]
    [InlineData(100L,true)]
    [InlineData(101L,true)]
    public void DescendantCanReachRootOnlyAtOrAfterRootCreation(long middleStarted,bool expected)
    {
        const int child=43,middle=42,root=41;
        var parents=new Dictionary<int,int>{{child,middle},{middle,root}};
        var reads=new List<int>();
        Assert.Equal(expected,IsVerifiedDescendant(child,200,root,100,parents,
            new Dictionary<int,long>(),pid=>
            {
                reads.Add(pid);
                return pid==middle?middleStarted:100;
            }));
        Assert.Equal(expected?new[]{middle,root}:new[]{middle},reads);
    }
}
