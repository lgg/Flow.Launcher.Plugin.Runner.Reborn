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


    [Theory]
    [InlineData(4,"")]
    [InlineData(5,"")]
    [InlineData(4,"2")]
    [InlineData(5,"2")]
    [InlineData(4,"-1")]
    [InlineData(5,"-1")]
    [InlineData(4,"true")]
    [InlineData(5,"true")]
    [InlineData(4,"false")]
    [InlineData(5,"false")]
    [InlineData(4,"01")]
    [InlineData(5,"01")]
    [InlineData(4," 1")]
    [InlineData(5," 1")]
    [InlineData(4,"1 ")]
    [InlineData(5,"1 ")]
    [InlineData(4,"１")]
    [InlineData(5,"１")]
    [InlineData(4,"0\n")]
    [InlineData(5,"0\n")]
    public void NoncanonicalFlagCannotReachTargetProbe(int field,string value)
    {
        var args=new[]{"display",@"C:\fixture.exe","","","0","0"};
        args[field]=value;
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(args,_=>throw new InvalidOperationException("No target probe")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(9)]
    public void IncorrectFieldCountNeverReadsMissingFieldsOrProbesTarget(int count)
    {
        var args=new string[count];
        Array.Fill(args,"0");
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(args,_=>throw new InvalidOperationException("No target probe")));
    }

    [Theory]
    [InlineData("null",false)]
    [InlineData("[]",false)]
    [InlineData("true",false)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":null}",false)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":42}",false)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":[]}",false)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":{}}",false)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"a\",\"runner_reborn_arg_0\":\"b\"}",false)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"a\",\"RUNNER_REBORN_ARG_\\u0030\":\"b\"}",false)]
    [InlineData("{\"RUNNER_REBORN_ARG_00\":\"a\"}",true)]
    [InlineData("{\"RUNNER_REBORN_ARG_1025\":\"a\"}",true)]
    [InlineData("{\"RUNNER_REBORN_BATCH_FILE\":\"a\"}",true)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"\"}",true)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"a\\nb\"}",true)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"a\\u0000b\"}",true)]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":\"a\\\"b\"}",true)]
    [InlineData("{\"runner_reborn_arg_0\":\"a\"}",true)]
    public void MalformedOrUnpermittedEnvironmentFailsBeforeTargetProbe(string json,bool formatError)
    {
        var args=new[]{"",@"C:\fixture.cmd","","","0","0",json};
        Action parse=()=>HelperLaunchRequest.Parse(args,_=>throw new InvalidOperationException("No target probe"));
        if(formatError)Assert.Throws<FormatException>(parse);
        else Assert.Throws<ArgumentException>(parse);
    }

    [Theory]
    [InlineData(false,false,false,false)]
    [InlineData(false,false,false,true)]
    [InlineData(false,false,true,false)]
    [InlineData(false,false,true,true)]
    [InlineData(false,true,false,false)]
    [InlineData(false,true,false,true)]
    [InlineData(false,true,true,false)]
    [InlineData(false,true,true,true)]
    [InlineData(true,false,false,false)]
    [InlineData(true,false,false,true)]
    [InlineData(true,false,true,false)]
    [InlineData(true,false,true,true)]
    [InlineData(true,true,false,false)]
    [InlineData(true,true,false,true)]
    [InlineData(true,true,true,false)]
    [InlineData(true,true,true,true)]
    public void EveryProtocolFlagCombinationRoundTripsWithExactTargetAndEnvironment(bool batch,bool monitor,bool move,bool hide)
    {
        string exe=batch?@"C:\fixture %TEMP%\owned.cmd":@"C:\fixture %TEMP%\owned.exe";
        string directory=@"C:\fixture work";
        string arguments=batch?"\"%RUNNER_REBORN_ARG_0%\"":"\"工具 😀\"";
        var env=batch?new System.Collections.Generic.Dictionary<string,string>{{"RUNNER_REBORN_ARG_0","工具 😀 & %TEMP%"}}:null;
        var request=new HelperLaunchRequest(monitor?"display-id":"",exe,arguments,directory,move,hide,env);
        var wire=request.ToArguments();
        Assert.Equal(batch?7:6,wire.Length);
        Assert.Equal(move?"1":"0",wire[4]);
        Assert.Equal(hide?"1":"0",wire[5]);
        int probes=0;
        var parsed=HelperLaunchRequest.Parse(wire,path=>{probes++;Assert.Equal(exe,path);return true;});
        Assert.Equal(1,probes);
        Assert.Equal(request.Monitor,parsed.Monitor);
        Assert.Equal(exe,parsed.Executable);
        Assert.Equal(arguments,parsed.Arguments);
        Assert.Equal(directory,parsed.WorkingDirectory);
        Assert.Equal(move,parsed.MoveExisting);
        Assert.Equal(hide,parsed.HideConsole);
        if(batch)Assert.Equal(env!["RUNNER_REBORN_ARG_0"],parsed.BatchValues!["RUNNER_REBORN_ARG_0"]);
        else Assert.Null(parsed.BatchValues);
        Assert.Equal(wire,parsed.ToArguments());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void NullTextFieldsAreRejectedByBothProtocolDirections(int index)
    {
        var fields=new[]{"display",@"C:\fixture.exe","argument",@"C:\work","0","1"};
        fields[index]=null!;
        Assert.Throws<ArgumentException>(()=>new HelperLaunchRequest(
            fields[0],fields[1],fields[2],fields[3],false,true).ToArguments());
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(fields,
            _=>throw new InvalidOperationException("No target probe")));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void NullWireFieldsNeverReachTargetOrJsonProbe(int index)
    {
        var fields=new[]{"",@"C:\fixture.cmd","","","0","0","{}"};
        if(index<0)fields=null!;
        else fields[index]=null!;
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(fields,
            _=>throw new InvalidOperationException("No target probe")));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void SerializedEnvironmentFieldHasSymmetricLengthLimit(int offset)
    {
        const string key="RUNNER_REBORN_ARG_0";
        // Unicode escaping expands one character to six JSON characters.
        // Adjust with ASCII so the requested boundary is exact.
        int max=CommandArguments.MaximumCommandLineLength;
        var values=new System.Collections.Generic.Dictionary<string,string>{{key,""}};
        int overhead=System.Text.Json.JsonSerializer.Serialize(values).Length;
        int remaining=max+offset-overhead;
        values[key]=new string('\u4e00',remaining/6)+new string('x',remaining%6);
        string json=System.Text.Json.JsonSerializer.Serialize(values);
        Assert.Equal(max+offset,json.Length);
        var request=new HelperLaunchRequest("",@"C:\fixture.cmd","","",false,false,values);
        if(offset>0)
        {
            Assert.Throws<FormatException>(()=>request.ToArguments());
            Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(
                new[]{"",@"C:\fixture.cmd","","","0","0",json},
                _=>throw new InvalidOperationException("No target probe")));
        }
        else
        {
            var fields=request.ToArguments();
            Assert.Equal(json,fields[6]);
            var decoded=HelperLaunchRequest.Parse(fields,_=>true);
            Assert.Equal(values[key],decoded.BatchValues![key]);
        }
    }

    [Fact]
    public void NullArgumentArrayIsRejectedWithoutProbingTarget()
        => Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(null!,_=>throw new InvalidOperationException("No target probe")));

    [Theory]
    [InlineData("exe",true)]
    [InlineData("exe",false)]
    [InlineData("cmd",true)]
    [InlineData("cmd",false)]
    [InlineData("directory",false)]
    public void DefaultTargetProbeUsesActualFileExistenceWithoutLaunching(string kind,bool exists)
    {
        var folder=System.IO.Directory.CreateTempSubdirectory("reborn-helper-file-");
        try
        {
            string target=System.IO.Path.Combine(folder.FullName,kind=="directory"?"fixture":"fixture."+kind);
            if(kind=="directory")System.IO.Directory.CreateDirectory(target);
            else if(exists)System.IO.File.WriteAllText(target,"fixture only; never execute");
            var request=new HelperLaunchRequest("",target,"",folder.FullName,false,false);
            var fields=request.ToArguments();
            if(exists)Assert.Equal(request,HelperLaunchRequest.Parse(fields));
            else Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(fields));
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public void PlacementTokenRoundTripsAndMalformedTokenIsRejected()
    {
        var token=Guid.NewGuid().ToString("N");
        var request=new HelperLaunchRequest("display",@"C:\app.exe","","",false,false,PlacementToken:token);
        Assert.Equal(token,HelperLaunchRequest.Parse(request.ToArguments(),_=>true).PlacementToken);
        var invalid=request.ToArguments();invalid[^1]="placement:invalid";
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(invalid,_=>true));
    }
}
