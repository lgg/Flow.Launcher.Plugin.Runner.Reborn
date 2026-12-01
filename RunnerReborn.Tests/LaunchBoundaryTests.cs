using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Xunit;

namespace RunnerReborn.Tests;

public class LaunchBoundaryTests
{
    [Theory]
    [InlineData(@"C:\fixture\app.CMD",true)]
    [InlineData(@"C:\fixture\app.BAT",true)]
    [InlineData(@"C:\fixture\app.exe",false)]
    [InlineData(@"C:\fixture\app.cmd.exe",false)]
    [InlineData("https://example.com/tool.cmd",false)]
    [InlineData("shell:Downloads",false)]
    [InlineData("tool",false)]
    public void BatchClassificationDistinguishesExtensionsFromProtocols(string path,bool expected)
        => Assert.Equal(expected,LaunchOptions.IsBatch(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void EmptyWorkingDirectoryUsesExecutableDirectoryWithoutUnavailableWarning(string? directory)
    {
        var result=LaunchOptions.SelectWorkingDirectory(@"C:\app\tool.exe",directory,
            path=>{Assert.Equal(@"C:\app",path);return true;},out bool unavailable);
        Assert.Equal(@"C:\app",result);
        Assert.False(unavailable);
    }

    [Theory]
    [InlineData("relative")]
    [InlineData(@"C:relative")]
    [InlineData(@"\relative")]
    [InlineData("https://example.com")]
    public void InvalidRequestedDirectoryIsNotProbedAndReportsUnavailable(string directory)
    {
        Assert.Equal(@"C:\app",LaunchOptions.SelectWorkingDirectory(@"C:\app\tool.exe",directory,
            path=>{Assert.Equal(@"C:\app",path);return true;},out bool unavailable));
        Assert.True(unavailable);
    }

    [Fact] public void UrlWithValidExplicitWorkingDirectoryRetainsIt()
    {
        Assert.Equal(@"C:\work",LaunchOptions.SelectWorkingDirectory("https://example.com",@"C:\work",
            path=>{Assert.Equal(@"C:\work",path);return true;},out bool unavailable));
        Assert.False(unavailable);
    }

    [Theory]
    [InlineData("executable")]
    [InlineData("arguments")]
    [InlineData("directory")]
    public void EmbeddedNulIsRejectedBeforeBothOrdinaryAndElevatedPreparation(string field)
    {
        string exe=field=="executable"?"C:\\bad\0.exe":@"C:\fixture.exe";
        string args=field=="arguments"?"bad\0argument":"";
        string dir=field=="directory"?"C:\\bad\0directory":@"C:\work";
        Assert.Throws<FormatException>(()=>LaunchOptions.Build(exe,args,dir,false,false));
        Assert.Throws<FormatException>(()=>LaunchOptions.BuildHelper(@"C:\helper.exe",null,exe,args,dir,false,false));
    }

    [Theory]
    [InlineData("monitor")]
    [InlineData("executable")]
    [InlineData("arguments")]
    [InlineData("directory")]
    public void HelperRejectsOversizedIndividualFieldsBeforeTargetProbe(string field)
    {
        string monitor=field=="monitor"?new string('x',1025):"monitor";
        string executable=field=="executable"?@"C:\"+new string('x',32768):@"C:\fixture.exe";
        string arguments=field=="arguments"?new string('x',32768):"";
        string directory=field=="directory"?@"C:\"+new string('x',32768):@"C:\work";
        var request=new HelperLaunchRequest(monitor,executable,arguments,directory,false,false);
        Assert.Throws<ArgumentException>(()=>request.ToArguments());
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(
            new[]{monitor,executable,arguments,directory,"0","0"},_=>throw new InvalidOperationException("No target probe")));
    }

    [Theory]
    [InlineData("monitor")]
    [InlineData("executable")]
    [InlineData("arguments")]
    [InlineData("directory")]
    public void HelperRejectsEmbeddedNulInEveryTextFieldBeforeTargetProbe(string field)
    {
        string monitor=field=="monitor"?"m\0x":"monitor";
        string executable=field=="executable"?"C:\\bad\0.exe":@"C:\fixture.exe";
        string arguments=field=="arguments"?"a\0b":"";
        string directory=field=="directory"?"C:\\bad\0dir":@"C:\work";
        var request=new HelperLaunchRequest(monitor,executable,arguments,directory,false,false);
        Assert.Throws<ArgumentException>(()=>request.ToArguments());
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(
            new[]{monitor,executable,arguments,directory,"0","0"},_=>throw new InvalidOperationException("No target probe")));
    }

    [Theory]
    [InlineData("tool.exe")]
    [InlineData(@"C:tool.exe")]
    [InlineData(@"\tool.exe")]
    [InlineData("https://example.com")]
    public void ElevatedHelperOnlyAcceptsFullyQualifiedFileTargets(string target)
        => Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(
            new[]{"",target,"","","0","0"},_=>throw new InvalidOperationException("No target probe")));

    [Fact] public void EmptyOptionalEnvironmentIsOmittedFromSerializedRequest()
    {
        var request=new HelperLaunchRequest("",@"C:\fixture.cmd","","",false,false,new Dictionary<string,string>());
        Assert.Equal(6,request.ToArguments().Length);
        var parsed=HelperLaunchRequest.Parse(new[]{"",@"C:\fixture.cmd","","","0","0","{}"},_=>true);
        Assert.NotNull(parsed.BatchValues);
        Assert.Empty(parsed.BatchValues!);
        Assert.Equal(6,parsed.ToArguments().Length);
    }

    [Fact] public void ExactlyMaximumMonitorLengthIsAllowedInHelperProtocol()
    {
        var request=new HelperLaunchRequest(new string('m',1024),@"C:\fixture.exe","","",true,true);
        Assert.Equal(request,HelperLaunchRequest.Parse(request.ToArguments(),_=>true));
    }

    [Fact] public void NativeCommandLengthIncludesExecutableQuotesAtExactLimit()
    {
        const string executable=@"C:\some folder\fixture.exe";
        int limit=CommandArguments.MaximumCommandLineLength-CommandArguments.Quote(executable).Length-2;
        LaunchOptions.Validate(executable,new string('x',limit),null,false,null);
        Assert.Throws<FormatException>(()=>LaunchOptions.Validate(executable,new string('x',limit+1),null,false,null));
    }

    [Theory]
    [InlineData("RUNNER_REBORN_ARG_0",true)]
    [InlineData("runner_reborn_arg_999",true)]
    [InlineData("Runner_Reborn_Batch_File",true)]
    [InlineData("RUNNER_REBORN_BATCH_FILE_EXTRA",false)]
    [InlineData("PATH",false)]
    [InlineData("X_RUNNER_REBORN_ARG_0",false)]
    public void ReservedNamespaceDoesNotRemoveUnrelatedEnvironmentVariables(string key,bool expected)
        => Assert.Equal(expected,BatchEnvironment.IsReserved(key));

    [Fact] public void ExactBatchEnvironmentSizeLimitAndOneCharacterOverflow()
    {
        const string key=BatchEnvironment.ArgumentPrefix+"0";
        int max=32767-key.Length-2;
        var values=new Dictionary<string,string>{{key,new string('x',max)}};
        BatchEnvironment.Validate(values);
        values[key]+="x";
        Assert.Throws<FormatException>(()=>BatchEnvironment.Validate(values));
    }

    [Fact] public void ExactBatchEnvironmentCountAndLastIndexAreAccepted()
    {
        var values=Enumerable.Range(0,1025).ToDictionary(i=>BatchEnvironment.ArgumentPrefix+i.ToString(CultureInfo.InvariantCulture),_=>"x");
        BatchEnvironment.Validate(values);
        values[BatchEnvironment.ArgumentPrefix+"1025"]="x";
        Assert.Throws<FormatException>(()=>BatchEnvironment.Validate(values));
    }

    [Fact] public void UnusedEnvironmentValueDoesNotInflateCommandLength()
    {
        var values=new Dictionary<string,string>{{BatchEnvironment.ArgumentPrefix+"0",new string('x',10000)}};
        BatchEnvironment.Validate(values);
        BatchEnvironment.ValidateCommandLength(@"C:\fixture.cmd","literal",values);
    }

    [Fact] public void ExpandedBatchLengthAllowsExactLimitAndRejectsOneExtraCharacter()
    {
        const string executable=@"C:\fixture.cmd",key=BatchEnvironment.ArgumentPrefix+"0";
        var values=new Dictionary<string,string>{{key,new string('x',BatchEnvironment.MaximumCmdLength-executable.Length-32)}};
        BatchEnvironment.ValidateCommandLength(executable,"%"+key+"%",values);
        values[key]+="x";
        Assert.Throws<FormatException>(()=>BatchEnvironment.ValidateCommandLength(executable,"%"+key+"%",values));
    }

    [Fact] public void ShortSubstitutionReducesConservativeRawReferenceLength()
    {
        const string executable=@"C:\fixture.cmd",key=BatchEnvironment.ArgumentPrefix+"0";
        int literal=BatchEnvironment.MaximumCmdLength-executable.Length-32-1;
        string arguments=new string('x',literal)+"%"+key+"%";
        var values=new Dictionary<string,string>{{key,"y"}};
        BatchEnvironment.ValidateCommandLength(executable,arguments,values);
        Assert.Throws<FormatException>(()=>BatchEnvironment.ValidateCommandLength(executable,arguments,null));
    }

    [Theory]
    [InlineData(@"C:\helper.exe","")]
    [InlineData(@"C:\some helper folder\helper.exe","display with spaces")]
    public void ElevatedProtocolAcceptsExactConservativeWireLimitAndRejectsOneExtraCharacter(string helper,string monitor)
    {
        const string executable=@"C:\fixture.exe",directory=@"C:\work folder\";
        var sample=new HelperLaunchRequest(monitor,executable,"x",directory,false,false).ToArguments();
        int overhead=CommandArguments.Quote(helper).Length+2+
            sample.Sum(value=>CommandArguments.Quote(value).Length+1)-1;
        string maximum=new string('x',CommandArguments.MaximumCommandLineLength-overhead);
        var start=LaunchOptions.BuildHelper(helper,monitor,executable,maximum,directory,false,false);
        Assert.Equal(maximum,start.ArgumentList[2]);
        Assert.Throws<FormatException>(()=>LaunchOptions.BuildHelper(helper,monitor,executable,maximum+"x",directory,false,false));
    }

    [Fact] public void UnicodeJsonExpansionIsCountedBeforeRequestingElevation()
    {
        string value=new string('\u4e00',6000);
        const string executable=@"C:\fixture.cmd";
        var expansion=CommandArguments.FormatBatch("{0}",new[]{value});
        LaunchOptions.Validate(executable,expansion.Arguments,null,false,expansion.Environment);
        var request=new HelperLaunchRequest("",executable,expansion.Arguments,"",false,true,expansion.Environment);
        string json=System.Text.Json.JsonSerializer.Serialize(expansion.Environment);
        Assert.True(json.Length>CommandArguments.MaximumCommandLineLength);
        Assert.Throws<FormatException>(()=>request.ToArguments());
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(
            new[]{"",executable,expansion.Arguments,"","0","1",json},
            _=>throw new InvalidOperationException("No target probe")));
        Assert.Throws<FormatException>(()=>LaunchOptions.BuildHelper(@"C:\helper.exe",null,executable,
            expansion.Arguments,null,false,true,expansion.Environment));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("helper.exe")]
    [InlineData(@"C:helper.exe")]
    [InlineData(@"\helper.exe")]
    [InlineData("https://example.com/helper.exe")]
    [InlineData("C:\\bad\0helper.exe")]
    public void InvalidHelperLocationCannotConstructElevatedStartInfo(string? helper)
    {
        var error=Assert.Throws<ArgumentException>(()=>LaunchOptions.BuildHelper(
            helper!,null,@"C:\fixture.exe","",null,false,false));
        Assert.Equal("helper",error.ParamName);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"\\server\share\")]
    [InlineData(@"C:\helper.exe\")]
    [InlineData(@"C:\helper.cmd")]
    [InlineData(@"C:\helper")]
    [InlineData(@"C:\helper.dll")]
    public void DirectoryOrNonExecutableCannotBeUsedAsElevatedHelper(string helper)
        => Assert.Equal("helper",Assert.Throws<ArgumentException>(()=>LaunchOptions.BuildHelper(
            helper,null,@"C:\fixture\app.exe","",null,false,false)).ParamName);

    [Theory]
    [InlineData("argument",0)]
    [InlineData("io",0)]
    [InlineData("denied",0)]
    [InlineData("unsupported",0)]
    [InlineData("security",0)]
    [InlineData("argument",1)]
    [InlineData("io",1)]
    [InlineData("denied",1)]
    [InlineData("unsupported",1)]
    [InlineData("security",1)]
    [InlineData("argument",2)]
    [InlineData("io",2)]
    [InlineData("denied",2)]
    [InlineData("unsupported",2)]
    [InlineData("security",2)]
    [InlineData("argument",3)]
    [InlineData("io",3)]
    [InlineData("denied",3)]
    [InlineData("unsupported",3)]
    [InlineData("security",3)]
    public void ExpectedWorkingDirectoryProbeErrorsUseDocumentedFallback(string kind,int mode)
    {
        const string requested=@"D:\work",fallback=@"C:\fixture";
        string target=mode==2?"https://example.com":fallback+(mode==3?@"\tool.cmd":@"\tool.exe");
        var probes=new List<string>();
        var actual=LaunchOptions.SelectWorkingDirectory(target,requested,path=>
        {
            probes.Add(path);
            if(path==fallback && mode==0)return true;
            if(path==fallback && mode==3)return true;
            throw kind switch
            {
                "argument"=>new ArgumentException("fixture"),
                "io"=>new IOException("fixture"),
                "denied"=>new UnauthorizedAccessException("fixture"),
                "unsupported"=>new NotSupportedException("fixture"),
                _=>new System.Security.SecurityException("fixture")
            };
        },out bool unavailable);
        Assert.True(unavailable);
        Assert.Equal(mode is 0 or 3?fallback:null,actual);
        Assert.Equal(mode==2?new[]{requested}:new[]{requested,fallback},probes);
    }
}
