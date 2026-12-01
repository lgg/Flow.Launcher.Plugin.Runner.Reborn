using System;
using System.Collections.Generic;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class PlacementDecisionMatrixTests
{
    private const int Root=int.MaxValue-50, Candidate=int.MaxValue-51;
    private const string Exe=@"C:\fixture\app.exe", OtherExe=@"C:\fixture\other.exe";
    private static readonly IntPtr Handle=new(100), Other=new(200);
    private static LaunchSnapshot Baseline(Window window,bool isNew)=>
        new(new Target("fixture",IntPtr.Zero),isNew?new():new(){[window.Handle]=window},Other,100);

    // A file/URL association can never transfer an unrelated existing window,
    // even if the ordinary executable broker rules would allow it.
    [Theory]
    [InlineData(false,false,false,false,false,false)]
    [InlineData(false,false,false,false,true,false)]
    [InlineData(false,false,false,true,false,false)]
    [InlineData(false,false,false,true,true,false)]
    [InlineData(false,false,true,false,false,false)]
    [InlineData(false,false,true,false,true,false)]
    [InlineData(false,false,true,true,false,false)]
    [InlineData(false,false,true,true,true,false)]
    [InlineData(false,true,false,false,false,false)]
    [InlineData(false,true,false,false,true,false)]
    [InlineData(false,true,false,true,false,false)]
    [InlineData(false,true,false,true,true,false)]
    [InlineData(false,true,true,false,false,false)]
    [InlineData(false,true,true,false,true,false)]
    [InlineData(false,true,true,true,false,false)]
    [InlineData(false,true,true,true,true,false)]
    [InlineData(true,false,false,false,false,false)]
    [InlineData(true,false,false,false,true,false)]
    [InlineData(true,false,false,true,false,false)]
    [InlineData(true,false,false,true,true,false)]
    [InlineData(true,false,true,false,false,false)]
    [InlineData(true,false,true,false,true,false)]
    [InlineData(true,false,true,true,false,false)]
    [InlineData(true,false,true,true,true,false)]
    [InlineData(true,true,false,false,false,false)]
    [InlineData(true,true,false,false,true,false)]
    [InlineData(true,true,false,true,false,false)]
    [InlineData(true,true,false,true,true,false)]
    [InlineData(true,true,true,false,false,false)]
    [InlineData(true,true,true,false,true,false)]
    [InlineData(true,true,true,true,false,true)]
    [InlineData(true,true,true,true,true,true)]
    public void ShellAssociationsRequireNewExactFreshActivatedRoot(bool isNew,bool sameRoot,bool fresh,bool activated,bool optIn,bool eligible)
    {
        long time=fresh?101:99;
        var window=new Window(Handle,sameRoot?Root:Candidate,time,Exe,"Main");
        Assert.Equal(eligible?MatchEvidence.NewRoot:MatchEvidence.None,
            Evidence(window,Baseline(window,isNew),Root,time,new Dictionary<int,long>{{Candidate,time}},
                Exe,activated?Handle:Other,optIn,true,true));
    }

    // Known child PID alone is not enough: reject reused PID, pre-launch
    // process and unrelated background child. Broker matching is disabled here.
    [Theory]
    [InlineData(false,false,"none",false,false)]
    [InlineData(false,false,"none",true,false)]
    [InlineData(false,false,"exact",false,false)]
    [InlineData(false,false,"exact",true,false)]
    [InlineData(false,false,"different",false,false)]
    [InlineData(false,false,"different",true,false)]
    [InlineData(false,true,"none",false,false)]
    [InlineData(false,true,"none",true,false)]
    [InlineData(false,true,"exact",false,false)]
    [InlineData(false,true,"exact",true,false)]
    [InlineData(false,true,"different",false,false)]
    [InlineData(false,true,"different",true,false)]
    [InlineData(true,false,"none",false,false)]
    [InlineData(true,false,"none",true,false)]
    [InlineData(true,false,"exact",false,false)]
    [InlineData(true,false,"exact",true,false)]
    [InlineData(true,false,"different",false,false)]
    [InlineData(true,false,"different",true,false)]
    [InlineData(true,true,"none",false,true)]
    [InlineData(true,true,"none",true,true)]
    [InlineData(true,true,"exact",false,true)]
    [InlineData(true,true,"exact",true,true)]
    [InlineData(true,true,"different",false,false)]
    [InlineData(true,true,"different",true,true)]
    public void DescendantsRequireVerifiedCreationTimeAndExecutableOrActivation(bool sameTime,bool fresh,string target,bool activated,bool eligible)
    {
        long time=fresh?101:99;
        var window=new Window(Handle,Candidate,time,Exe,"Main");
        string? expected=target=="none"?null:target=="exact"?Exe:OtherExe;
        Assert.Equal(eligible?MatchEvidence.NewDescendant:MatchEvidence.None,
            Evidence(window,Baseline(window,true),Root,90,new Dictionary<int,long>{{Candidate,sameTime?time:time+1}},
                expected,activated?Handle:Other,true,false));
    }

    [Theory]
    [InlineData(false,false,false,false,false,"None")]
    [InlineData(false,false,false,false,true,"None")]
    [InlineData(false,false,false,true,false,"None")]
    [InlineData(false,false,false,true,true,"None")]
    [InlineData(false,false,true,false,false,"None")]
    [InlineData(false,false,true,false,true,"None")]
    [InlineData(false,false,true,true,false,"None")]
    [InlineData(false,false,true,true,true,"None")]
    [InlineData(false,true,false,false,false,"None")]
    [InlineData(false,true,false,false,true,"None")]
    [InlineData(false,true,false,true,false,"None")]
    [InlineData(false,true,false,true,true,"None")]
    [InlineData(false,true,true,false,false,"None")]
    [InlineData(false,true,true,false,true,"None")]
    [InlineData(false,true,true,true,false,"None")]
    [InlineData(false,true,true,true,true,"ExistingActivation")]
    [InlineData(true,false,false,false,false,"None")]
    [InlineData(true,false,false,false,true,"None")]
    [InlineData(true,false,false,true,false,"None")]
    [InlineData(true,false,false,true,true,"None")]
    [InlineData(true,false,true,false,false,"None")]
    [InlineData(true,false,true,false,true,"None")]
    [InlineData(true,false,true,true,false,"None")]
    [InlineData(true,false,true,true,true,"None")]
    [InlineData(true,true,false,false,false,"None")]
    [InlineData(true,true,false,false,true,"None")]
    [InlineData(true,true,false,true,false,"None")]
    [InlineData(true,true,false,true,true,"None")]
    [InlineData(true,true,true,false,false,"None")]
    [InlineData(true,true,true,false,true,"None")]
    [InlineData(true,true,true,true,false,"NewActivation")]
    [InlineData(true,true,true,true,true,"NewActivation")]
    public void BrokerRequiresExactExecutableActivationPermissionAndExistingOptIn(bool isNew,bool exact,bool activated,bool allowBroker,bool optIn,string expected)
    {
        var window=new Window(Handle,Candidate,101,exact?Exe:OtherExe,"Main");
        Assert.Equal(Enum.Parse<MatchEvidence>(expected),
            Evidence(window,Baseline(window,isNew),Root,100,new Dictionary<int,long>(),
                Exe,activated?Handle:Other,optIn,allowBroker));
    }

    [Theory]
    [InlineData("root",true)]
    [InlineData("root",false)]
    [InlineData("child",true)]
    [InlineData("child",false)]
    [InlineData("broker",true)]
    [InlineData("broker",false)]
    public void StrongestEvidenceWinsRegardlessOfEnumerationOrder(string strongest,bool reverse)
    {
        var root=new Window(Handle,Root,101,Exe,"Root");
        var child=new Window(new IntPtr(101),Candidate,102,Exe,"Child");
        var broker=new Window(new IntPtr(102),Candidate-1,103,Exe,"Broker");
        var candidates=new[]{
            (root,strongest=="root"?MatchEvidence.NewRoot:MatchEvidence.None),
            (child,strongest=="broker"?MatchEvidence.None:MatchEvidence.NewDescendant),
            (broker,MatchEvidence.NewActivation)
        };
        if(reverse) Array.Reverse(candidates);
        Assert.Equal(strongest=="root"?root:strongest=="child"?child:broker,
            SelectBestCandidate(candidates,broker.Handle));
    }
}
