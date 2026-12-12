using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class QueryIconWorkTests
{
    [Fact]
    public async Task CancelledWaitersDoNotReleaseNativeWorkerCapacity()
    {
        var work=new CommandIconService.QueryIconWork();
        using var release=new ManualResetEventSlim();
        using var entered=new CountdownEvent(4);
        using var cancel=new CancellationTokenSource();
        string Load(Command command){entered.Signal();release.Wait(TimeSpan.FromSeconds(10));return "icon";}
        Command Cmd(int i)=>new(){Path="path"+i};
        var tasks=Enumerable.Range(0,4).Select(i=>work.ResolveAsync(Cmd(i),Load,cancel.Token)).ToArray();
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            cancel.Cancel();
            foreach(var task in tasks)await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>task);
            Assert.Equal(CommandIconService.DefaultIcon,await work.ResolveAsync(Cmd(5),_=>throw new InvalidOperationException(),CancellationToken.None));
            var shared=work.ResolveAsync(Cmd(0),_=>throw new InvalidOperationException(),CancellationToken.None);
            release.Set();
            Assert.Equal("icon",await shared.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally {release.Set();}
    }

    [Fact]
    public async Task AsyncQueryReturnsFallbackAndHonorsHostCancellation()
    {
        using var f=new FlowHostFixture(new Command{Shortcut="fixture",Path="https://example.org/"});
        var entered=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Runner.ResolveQueryIcon=async (_,token)=>{
            entered.TrySetResult(true);
            await Task.Delay(Timeout.Infinite,token);return "never";
        };
        var results=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("fixture",""),CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(CommandIconService.DefaultIcon,Assert.Single(results).IcoPath);
        using var cancel=new CancellationTokenSource();
        entered=new(TaskCreationOptions.RunContinuationsAsynchronously);
        var query=f.Runner.QueryAsync(FlowHostFixture.QueryFor("fixture",""),cancel.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>query);
    }
}
