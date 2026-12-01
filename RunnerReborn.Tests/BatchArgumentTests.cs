using System;
using System.Linq;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class BatchArgumentTests
{
    [Fact] public void MetacharactersAndPercentEncodingArePassedThroughEnvironment()
    {
        var expansion=CommandArguments.FormatBatch("{0} {1}",new[]{"a&b","https://example.com/a%20b"});
        Assert.Equal(2,expansion.Environment.Count);
        Assert.Equal("a&b",expansion.Environment["RUNNER_REBORN_ARG_0"]);
        Assert.Equal("https://example.com/a%20b",expansion.Environment["RUNNER_REBORN_ARG_1"]);
        Assert.Equal("\"%RUNNER_REBORN_ARG_0%\" \"%RUNNER_REBORN_ARG_1%\"",expansion.Arguments);
        var start=LaunchOptions.Build(@"C:\tool.cmd",expansion.Arguments,@"C:\",false,false,expansion.Environment);
        Assert.False(start.UseShellExecute);
        Assert.False(start.CreateNoWindow);
        Assert.Equal("a&b",start.Environment["RUNNER_REBORN_ARG_0"]);
    }

    [Fact] public void ExistingQuoteAndStaticEnvironmentArePreserved()
    {
        var expansion=CommandArguments.FormatBatch("\"{0}\" %TEMP%",new[]{"two words"});
        Assert.Equal("\"%RUNNER_REBORN_ARG_0%\" %TEMP%",expansion.Arguments);
    }

    [Theory]
    [InlineData("embedded\"quote")]
    [InlineData("two\nlines")]
    [InlineData("two\rlines")]
    public void AmbiguousShellValuesAreRejected(string value) =>
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch("{0}",new[]{value}));

    [Fact] public void ElevatedHelperPreservesOnlyPermittedArgumentVariables()
    {
        var expansion=CommandArguments.FormatBatch("{*}",new[]{"a&b"});
        var request=new HelperLaunchRequest("monitor",@"C:\tool.cmd",expansion.Arguments,@"C:\",false,true,expansion.Environment);
        var decoded=HelperLaunchRequest.Parse(request.ToArguments(),_=>true);
        Assert.Equal("a&b",decoded.BatchValues!["RUNNER_REBORN_ARG_0"]);
        Assert.Throws<FormatException>(()=>BatchEnvironment.Validate(new System.Collections.Generic.Dictionary<string,string>{{"PATH","other"}}));
    }

    [Fact] public void CmdLengthLimitIsCheckedBeforeLaunch()
    {
        var expansion=CommandArguments.FormatBatch("{0}",new[]{new string('x',8191)});
        Assert.Throws<FormatException>(()=>LaunchOptions.Build(@"C:\tool.cmd",expansion.Arguments,null,false,true,expansion.Environment));
    }
    [Fact] public void ExplicitEmptyArgumentDoesNotBecomeAnUndefinedVariable()
    {
        var expansion=CommandArguments.FormatBatch("{0} \"{1}\"",new[]{"",""});
        Assert.Equal("\"\" \"\"",expansion.Arguments);
        Assert.Empty(expansion.Environment);
    }

    [Fact] public void NullCharacterIsRejectedBeforeLaunching()
    {
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch("{0}",new[]{"a\0b"}));
        Assert.Throws<FormatException>(()=>LaunchOptions.Build(@"C:\tool.exe","a\0b",null,false,false));
    }
    [Fact] public void EscapedOpeningQuoteCannotExposeDynamicMetacharacters()
    {
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch("^{0}",new[]{"a&b"}));
        var expansion=CommandArguments.FormatBatch("^\"{0}",new[]{"a&b"});
        Assert.Equal("^\"\"%RUNNER_REBORN_ARG_0%\"",expansion.Arguments);
    }
    [Theory]
    [InlineData("%RUNNER_REBORN_ARG_0% {0}")]
    [InlineData("%runner_reborn_batch_file%")]
    [InlineData("!RUNNER_REBORN_ARG_0!")]
    public void StaticTemplateCannotCollideWithGeneratedVariableNames(string template)
        => Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch(template,new[]{"value"}));

    [Fact] public void WrapperDoesNotInheritReservedArgumentValues()
    {
        const string key="RUNNER_REBORN_ARG_99";
        string? original=Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key,"stale value");
            var expansion=CommandArguments.FormatBatch("{0}",new[]{"current"});
            var info=LaunchOptions.Build(@"C:\tool.cmd",expansion.Arguments,null,false,false,expansion.Environment);
            Assert.False(info.Environment.ContainsKey(key));
            Assert.Equal("current",info.Environment["RUNNER_REBORN_ARG_0"]);
        }
        finally { Environment.SetEnvironmentVariable(key,original); }
    }
    [Theory]
    [InlineData("a,b")]
    [InlineData("a;b")]
    [InlineData("key=value")]
    [InlineData("https://example.com/?key=value")]
    public void BatchParameterDelimitersAreQuoted(string value)
    {
        var expansion=CommandArguments.FormatBatch("{0} {1}",new[]{value,"sentinel"});
        Assert.Equal("\"%RUNNER_REBORN_ARG_0%\" %RUNNER_REBORN_ARG_1%",expansion.Arguments);
        Assert.Equal(value,expansion.Environment["RUNNER_REBORN_ARG_0"]);
        var quoted=CommandArguments.FormatBatch("\"{0}\"",new[]{value});
        Assert.Equal("\"%RUNNER_REBORN_ARG_0%\"",quoted.Arguments);
    }
    [Theory]
    [InlineData("^{0}")]
    [InlineData("^{*}")]
    [InlineData("prefix ^{1}")]
    public void UnsafeCaretTemplatesAreRejectedEvenWithoutValues(string template)
    {
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch(template,Array.Empty<string>()));
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch(template,new[]{"one","two"}));
    }

    [Fact] public void EscapedCaretAndQuotedCaretRemainValidTemplates()
    {
        Assert.Equal("^^",CommandArguments.FormatBatch("^^{0}",Array.Empty<string>()).Arguments);
        Assert.Equal("\"^\"",CommandArguments.FormatBatch("\"^{0}\"",Array.Empty<string>()).Arguments);
        Assert.Equal("^^%RUNNER_REBORN_ARG_0%",CommandArguments.FormatBatch("^^{0}",new[]{"value"}).Arguments);
    }

    [Theory]
    [InlineData("!RUNNER_REBORN_BATCH_FILE!")]
    [InlineData("%RUNNER_REBORN_ARG_")]
    [InlineData("!runner_reborn_arg_")]
    public void ReservedTemplateNamespacesAreRejectedEvenWithoutDynamicTerms(string template)
        => Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch(template,Array.Empty<string>()));

    [Fact] public void QuotedWildcardJoinsTermsThroughSeparateEnvironmentValues()
    {
        var expansion=CommandArguments.FormatBatch("\"{*}\"",new[]{"one","two words",""});
        Assert.Equal("\"%RUNNER_REBORN_ARG_0%%RUNNER_REBORN_ARG_1%%RUNNER_REBORN_ARG_2%%RUNNER_REBORN_ARG_3%\"",expansion.Arguments);
        Assert.Equal("one",expansion.Environment["RUNNER_REBORN_ARG_0"]);
        Assert.Equal(" ",expansion.Environment["RUNNER_REBORN_ARG_1"]);
        Assert.Equal("two words",expansion.Environment["RUNNER_REBORN_ARG_2"]);
        Assert.Equal(" ",expansion.Environment["RUNNER_REBORN_ARG_3"]);
        Assert.Equal(4,expansion.Environment.Count);
    }

    [Fact] public void RepeatedEnvironmentReferencesAreIncludedInExpandedCommandLength()
    {
        var expansion=CommandArguments.FormatBatch("{0} {0} {0}",new[]{new string('x',3000)});
        Assert.Equal(3,expansion.Environment.Count);
        Assert.Throws<FormatException>(()=>BatchEnvironment.ValidateCommandLength(@"C:\fixture.cmd",expansion.Arguments,expansion.Environment));
        var values=new System.Collections.Generic.Dictionary<string,string>{{BatchEnvironment.ArgumentPrefix+"0",new string('x',3000)}};
        Assert.Throws<FormatException>(()=>BatchEnvironment.ValidateCommandLength(@"C:\fixture.cmd",
            "%RUNNER_REBORN_ARG_0% %RUNNER_REBORN_ARG_0% %RUNNER_REBORN_ARG_0%",values));
    }
}
