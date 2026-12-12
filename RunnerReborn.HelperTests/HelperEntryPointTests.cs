using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class HelperEntryPointTests
{
    [Theory]
    [InlineData("invalid",0)]
    [InlineData("invalid",1)]
    [InlineData("missing",0)]
    [InlineData("missing",1)]
    [InlineData("start",0)]
    [InlineData("start",1)]
    [InlineData("fallback",0)]
    [InlineData("fallback",1)]
    [InlineData("success",0)]
    [InlineData("success",1)]
    public async Task EntryAdapterPreservesExitCodeAndNativeMessageBoxArguments(string mode,int nativeResult)
    {
        bool failed=mode is "invalid" or "missing" or "start";
        var notices=new List<(IntPtr Owner,string Text,string Title,uint Type)>();
        var launches=new List<ProcessStartInfo>();
        var ops=new ElevatedLaunchService.Operations
        {
            FileExists=_=>mode!="missing",
            DirectoryExists=p=>mode!="fallback"||p==@"C:\fixture",
            Start=start=>
            {
                if(mode=="start")throw new IOException("fixture process error");
                launches.Add(start);return null;
            },
            Snapshot=_=>throw new InvalidOperationException("No monitor requested"),
            PositionHint=(_,_)=>throw new InvalidOperationException("No monitor requested"),
            Place=(_,_,_,_,_)=>throw new InvalidOperationException("No monitor requested")
        };
        var request=new HelperLaunchRequest("",@"C:\fixture\app.exe","argument",@"C:\work",false,false);
        int result=await global::Program.RunAsync(mode=="invalid"?Array.Empty<string>():request.ToArguments(),
            (owner,text,title,type)=>{notices.Add((owner,text,title,type));return nativeResult;},ops);
        Assert.Equal(failed?1:0,result);
        Assert.Equal(failed?0:1,launches.Count);
        if(mode=="success")Assert.Empty(notices);
        else
        {
            var notice=Assert.Single(notices);
            Assert.Equal(IntPtr.Zero,notice.Owner);
            Assert.False(string.IsNullOrWhiteSpace(notice.Text));
            Assert.Equal(failed?"Plugin Runner Reborn — elevated launch failed":"Plugin Runner Reborn",notice.Title);
            Assert.Equal(failed?0x10u:0x30u,notice.Type);
        }
        if(!failed)
        {
            var child=Assert.Single(launches);
            Assert.Equal(request.Executable,child.FileName);
            Assert.Equal("argument",child.Arguments);
            Assert.Equal("",child.Verb);
            Assert.Equal(mode=="fallback"?@"C:\fixture":@"C:\work",child.WorkingDirectory);
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task MissingRemotePlacementSignalLaunchesWithoutMoving()
    {
        int launches=0;
        var ops=new ElevatedLaunchService.Operations{
            FileExists=_=>true,DirectoryExists=_=>true,
            Start=_=>{launches++;return null;},
            Snapshot=_=>throw new InvalidOperationException("Stale placement must not capture"),
            PositionHint=(_,_)=>throw new InvalidOperationException("Stale placement must not inject hint"),
            Place=(_,_,_,_,_)=>throw new InvalidOperationException("Stale placement must not move"),
            PlaceGuarded=(_,_,_,_,_,_)=>throw new InvalidOperationException("Missing guard must not move")
        };
        var request=new HelperLaunchRequest("display",@"C:\fixture\app.exe","","",false,false,PlacementToken:Guid.NewGuid().ToString("N"));
        Assert.Equal(0,await global::Program.RunAsync(request.ToArguments(),(_,_,_,_)=>0,ops));
        Assert.Equal(1,launches);
    }
}
