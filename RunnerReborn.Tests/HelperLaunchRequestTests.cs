using System;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class HelperLaunchRequestTests
{
    [Fact] public void ArgumentRoundTripPreservesAllFields()
    {
        var request = new HelperLaunchRequest("monitor-id",@"C:\app folder\tool.exe","\"a b\"",@"C:\work dir",true,false);
        Assert.Equal(request,HelperLaunchRequest.Parse(request.ToArguments(),_=>true));
    }

    [Fact] public void EmptyMonitorMeansNoRelocation()
    {
        var request=HelperLaunchRequest.Parse(new[]{"",@"C:\tool.cmd","","","0","1"},_=>true);
        Assert.Equal("",request.Monitor);
        Assert.False(request.MoveExisting);
        Assert.True(request.HideConsole);
    }

    [Fact] public void RejectsRelativeOrMissingExecutable()
    {
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"display","tool.exe","","","0","0"},_=>true));
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"display",@"C:\missing.exe","","","0","0"},_=>false));
    }

    [Fact] public void RejectsUnexpectedFieldsAndNonAbsoluteDirectory()
    {
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"1"},_=>true));
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"display",@"C:\app.exe","","relative","0","0"},_=>true));
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"display",@"C:\app.exe","","","2","0"},_=>true));
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"display",@"C:\app.exe","","","0","x"},_=>true));
    }
}
