using System;
using System.Collections.Generic;
using System.IO;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Infrastructure.ExecutablePathResolver;

namespace RunnerReborn.Tests;

public class DecodedPathTests
{
    [Theory]
    [InlineData("file:///C:/fixture/a%00.exe")]
    [InlineData("file://server/share/a%00.exe")]
    [InlineData("FILE:///C:/fixture/%00app.exe")]
    public void DecodedNulNeverReachesFilesystemOrDriveProbe(string path)
    {
        Assert.Contains('\0',NormalizeDirectory(path));
        var ops=new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file probe"),
            IsRemote=_=>throw new InvalidOperationException("No drive probe"),
            FullPath=_=>throw new InvalidOperationException("No normalization"),
            Directories=()=>throw new InvalidOperationException("No search"),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry")
        };
        Assert.Null(ResolveWith(path,null,false,false,ops));
        Assert.Null(ResolveWith(path,null,true,false,ops));
#if !HELPER_TESTS
        Assert.Null(CommandIconService.ResolveCustom(path));
#endif
    }

    [Theory]
    [InlineData("file:///C:/fixture/a%00")]
    [InlineData("file://server/share/a%00")]
    public void DecodedNulInBaseDirectoryIsRejectedBeforeRelativeNormalization(string path)
    {
        var ops=new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file probe"),
            IsRemote=_=>throw new InvalidOperationException("No drive probe"),
            FullPathRelative=(_,_)=>throw new InvalidOperationException("No normalization")
        };
        Assert.Null(ResolveWith(@".\tool.exe",path,false,false,ops));
        Assert.Null(ResolveWith(@".\tool.exe",path,true,false,ops));
        Assert.Null(ResolveWith(@".\tool.exe",NormalizeDirectory(path),true,true,ops));
    }

#if !HELPER_TESTS
    [Theory]
    [InlineData(nameof(Command.Path))]
    [InlineData(nameof(Command.WorkingDirectory))]
    [InlineData(nameof(Command.CustomIconPath))]
    public void EncodedNulInAnyConfiguredFileFieldIsRejectedDuringImportAndValidation(string field)
    {
        var command=new Command{Shortcut="t",Path=@"C:\fixture\app.exe"};
        typeof(Command).GetProperty(field)!.SetValue(command,"file:///C:/fixture/a%00.png");
        Assert.False(SettingsMigration.IsValidCommand(command));
        var result=SettingsMigration.ParseForImport(System.Text.Json.JsonSerializer.Serialize(new[]{command}));
        Assert.Empty(result.Commands);
        Assert.Equal(1,result.SkippedInvalid);
    }

    [Theory]
    [InlineData(nameof(Command.Path))]
    [InlineData(nameof(Command.WorkingDirectory))]
    [InlineData(nameof(Command.CustomIconPath))]
    public void LiteralPercentZeroZeroFilenameIsNotDecodedTwice(string field)
    {
        const string literal=@"C:\fixture\a%00.png";
        var command=new Command{Shortcut="t",Path=@"C:\fixture\app.exe"};
        string configured=FormatSelectedPath(literal);
        Assert.Contains("%2500",configured);
        Assert.Equal(literal,NormalizeDirectory(configured));
        typeof(Command).GetProperty(field)!.SetValue(command,configured);
        Assert.True(SettingsMigration.IsValidCommand(command));
        var result=SettingsMigration.ParseForImport(System.Text.Json.JsonSerializer.Serialize(new[]{command}));
        Assert.Equal(configured,typeof(Command).GetProperty(field)!.GetValue(Assert.Single(result.Commands)));
    }

#endif
    [Theory]
    [InlineData(@"C:\fixture\literal%00.exe")]
    [InlineData(@"\\server\share\literal%00.exe")]
    [InlineData(@"C:\fixture\工具 %20 #.exe")]
    public void SelectedFileUriRoundTripsExactlyOneDecodedPath(string literal)
    {
        string selected=FormatSelectedPath(literal);
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            Exists=p=>{probes.Add(p);return true;},
            FullPath=p=>p,
            IsRemote=_=>throw new InvalidOperationException("Remote policy not requested")
        };
        Assert.Equal(literal,ResolveWith(selected,null,true,false,ops));
        Assert.Equal(literal,Assert.Single(probes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedRequestedDirectoryIsNotProbedAndUsesLocalFallback(bool batch)
    {
        string executable=batch?@"C:\fixture\tool.cmd":@"C:\fixture\tool.exe";
        string requested=NormalizeDirectory("file:///C:/work/a%00");
        Assert.Contains('\0',requested);
        var result=LaunchOptions.SelectWorkingDirectory(executable,requested,
            path=>{Assert.Equal(@"C:\fixture",path);return true;},out bool unavailable);
        Assert.Equal(@"C:\fixture",result);
        Assert.True(unavailable);
    }

    [Fact] public void PercentEncodedNulInNonFileProtocolIsNotTreatedAsFilesystemText()
    {
        const string url="https://example.com/a%00b";
        Assert.Equal(url,NormalizeDirectory(url));
#if !HELPER_TESTS
        Assert.True(SettingsMigration.IsValidCommand(new Command{Shortcut="t",Path=url}));
#endif
        Assert.Equal(url,ResolveWith(url,null,false,false,new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file probe"),
            IsRemote=_=>throw new InvalidOperationException("No drive probe")
        }));
    }

    [Theory]
    [InlineData("RUNNER_REBORN_ARG_0")]
    [InlineData("runner_reborn_arg_0")]
    [InlineData("Runner_Reborn_Arg_0")]
    public void ExpandedBatchLengthCountsCaseInsensitiveReferences(string reference)
    {
        const string exe=@"C:\fixture.cmd";
        var values=new Dictionary<string,string>{{BatchEnvironment.ArgumentPrefix+"0",new string('x',BatchEnvironment.MaximumCmdLength-exe.Length-32)}};
        BatchEnvironment.ValidateCommandLength(exe,"%"+reference+"%",values);
        values[BatchEnvironment.ArgumentPrefix+"0"]+="x";
        Assert.Throws<FormatException>(()=>BatchEnvironment.ValidateCommandLength(exe,"%"+reference+"%",values));
    }
}
