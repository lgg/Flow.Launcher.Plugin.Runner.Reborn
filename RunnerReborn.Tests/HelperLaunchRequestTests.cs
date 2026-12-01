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
    [Fact] public void InvalidRequestCannotBeSerializedForElevation()
    {
        Assert.Throws<ArgumentException>(()=>new HelperLaunchRequest("a\0b",@"C:\tool.exe","","",false,false).ToArguments());
        Assert.Throws<ArgumentException>(()=>new HelperLaunchRequest("",@"C:\tool.exe","x\0y","",false,false).ToArguments());
        Assert.Throws<ArgumentException>(()=>new HelperLaunchRequest("",@"C:\tool.exe","","relative",false,false).ToArguments());
        Assert.Throws<ArgumentException>(()=>new HelperLaunchRequest("","relative.exe","","",false,false).ToArguments());
    }

    [Fact] public void DuplicateBatchEnvironmentPropertiesAreRejected()
    {
        var args=new[]{"",@"C:\tool.cmd","","","0","0","{\"RUNNER_REBORN_ARG_0\":\"one\",\"RUNNER_REBORN_ARG_0\":\"two\"}"};
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(args,_=>true));
        args[6]="{\"RUNNER_REBORN_ARG_0\":\"one\",\"runner_reborn_arg_0\":\"two\"}";
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(args,_=>true));
    }

    [Fact] public void NonBatchRequestCannotSerializeBatchEnvironment()
    {
        var values=new System.Collections.Generic.Dictionary<string,string>{{"RUNNER_REBORN_ARG_0","one"}};
        Assert.Throws<ArgumentException>(()=>new HelperLaunchRequest("",@"C:\tool.exe","","",false,false,values).ToArguments());
    }

    [Fact] public void BatchEnvironmentVariableIndicesMustBeCanonical()
    {
        var values=new System.Collections.Generic.Dictionary<string,string>{{"RUNNER_REBORN_ARG_00","one"}};
        Assert.Throws<FormatException>(()=>BatchEnvironment.Validate(values));
    }

    [Theory]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    public void InvalidUnicodeBatchValuesAreRejectedBeforeEitherLaunchMode(int surrogate)
    {
        string value="before"+(char)surrogate+"after";
        var values=new System.Collections.Generic.Dictionary<string,string>{{"RUNNER_REBORN_ARG_0",value}};
        const string args="%RUNNER_REBORN_ARG_0%";
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch("{0}",new[]{value}));
        Assert.Throws<FormatException>(()=>LaunchOptions.Build(@"C:\tool.cmd",args,null,false,true,values));
        Assert.Throws<FormatException>(()=>LaunchOptions.BuildHelper(@"C:\helper.exe",null,@"C:\tool.cmd",args,null,false,true,values));
        Assert.Throws<FormatException>(()=>new HelperLaunchRequest("",@"C:\tool.cmd",args,"",false,true,values).ToArguments());
    }

    [Fact] public void ValidUnicodeBatchValuesSurviveOrdinaryAndElevatedPreparation()
    {
        const string value="工具 😀 \ufffd текст";
        var expansion=CommandArguments.FormatBatch("{0}",new[]{value});
        var ordinary=LaunchOptions.Build(@"C:\tool.cmd",expansion.Arguments,null,false,true,expansion.Environment);
        var elevated=LaunchOptions.BuildHelper(@"C:\helper.exe",null,@"C:\tool.cmd",expansion.Arguments,null,false,true,expansion.Environment);
        var request=HelperLaunchRequest.Parse(System.Linq.Enumerable.ToArray(elevated.ArgumentList),_=>true);
        Assert.Equal(value,ordinary.Environment["RUNNER_REBORN_ARG_0"]);
        Assert.Equal(value,request.BatchValues!["RUNNER_REBORN_ARG_0"]);
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("{\"\\uD800\":\"value\"}")]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"\\uDC00\"}")]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"\\uD800\"}")]
    public void MalformedHelperJsonUsesValidationExceptionAndNeverProbesTarget(string json)
    {
        var args=new[]{"",@"C:\fixture.cmd","","","0","0",json};
        var error=Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(args,_=>throw new InvalidOperationException("No file probe")));
        Assert.Contains("JSON",error.Message);
    }

    [Fact] public void EscapedUnicodeInHelperEnvironmentSurvivesStrictParsing()
    {
        var request=HelperLaunchRequest.Parse(new[]{"",@"C:\fixture.cmd","","","0","0",
            """{"RUNNER_REBORN_ARG_0":"\uD83D\uDE00 \uFFFD"}"""},_=>true);
        Assert.Equal("😀 �",request.BatchValues!["RUNNER_REBORN_ARG_0"]);
    }

}
