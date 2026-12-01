using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class BoundaryCoverageTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EmptyTemplatesAndQueriesAreSafe(string? text)
    {
        Assert.Empty(CommandArguments.Parse(text));
        Assert.Empty(CommandArguments.ParseNative(text));
        Assert.Equal("",CommandArguments.Format(text,null));
        Assert.Equal(0,CommandArguments.Count(text));
        Assert.False(CommandArguments.HasWildcard(text));
        Assert.Equal(50,CommandArguments.Rank(text,0));
        Assert.Equal(1,CommandArguments.Rank(text,1));
        var batch=CommandArguments.FormatBatch(text,null);
        Assert.Equal("",batch.Arguments);
        Assert.Empty(batch.Environment);
    }

    [Fact] public void MarkerInLiteralTemplateAndValueDoesNotBecomeAPlaceholder()
    {
        string template="\uE0000\uE001 {0}";
        string value="\uE0001\uE001";
        Assert.Equal(new[]{"\uE0000\uE001",value},CommandArguments.Parse(CommandArguments.Format(template,new[]{value})));
    }

    [Fact] public void ArgumentLengthChecksIncludeQuotesAndFinalStaticText()
    {
        int max=CommandArguments.MaximumCommandLineLength;
        Assert.Throws<FormatException>(()=>CommandArguments.Format(new string('x',max+1),null));
        Assert.Throws<FormatException>(()=>CommandArguments.Format("{0}",new[]{new string('"',max/2+1)}));
        Assert.Throws<FormatException>(()=>CommandArguments.Format("{0} "+new string('x',max-10),new[]{new string('y',20)}));
        Assert.Equal(new string('x',max),CommandArguments.Format("{0}",new[]{new string('x',max)}));
    }

    [Theory]
    [InlineData("{0,invalid}")]
    [InlineData("{0,-4097}")]
    [InlineData("{0,4097}")]
    [InlineData("{1025}")]
    public void MalformedTemplateIsNotRankedAsExactArgumentCount(string template)
    {
        Assert.Throws<FormatException>(()=>CommandArguments.Format(template,new[]{"x"}));
        Assert.Equal(0,CommandArguments.Count(template));
        Assert.False(CommandArguments.HasWildcard(template));
        Assert.Equal(1,CommandArguments.Rank(template,0));
    }

    [Fact] public void BatchFormatterRejectsTooManyOrOversizedEnvironmentValues()
    {
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch("{*}",Enumerable.Repeat("x",1026)));
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch("{0}",new[]{new string('x',32760)}));
        var values=Enumerable.Range(0,1026).ToDictionary(i=>BatchEnvironment.ArgumentPrefix+i,_=>"x");
        Assert.Throws<FormatException>(()=>BatchEnvironment.Validate(values));
        Assert.Throws<FormatException>(()=>BatchEnvironment.Validate(new Dictionary<string,string>{{BatchEnvironment.ArgumentPrefix+"0",new string('x',32760)}}));
        BatchEnvironment.Validate(null);
        BatchEnvironment.Validate(new Dictionary<string,string>());
    }

    [Theory]
    [InlineData("runner_reborn_arg_0","x")]
    [InlineData("RUNNER_REBORN_ARG_-1","x")]
    [InlineData("RUNNER_REBORN_ARG_1025","x")]
    [InlineData("RUNNER_REBORN_ARG_0","")]
    [InlineData("RUNNER_REBORN_ARG_0","x\"y")]
    [InlineData("RUNNER_REBORN_ARG_0","x\ny")]
    [InlineData("RUNNER_REBORN_ARG_0","x\0y")]
    public void BatchEnvironmentRejectsNoncanonicalKeysAndInvalidValues(string key,string value)
        => Assert.Throws<FormatException>(()=>BatchEnvironment.Validate(new Dictionary<string,string>{{key,value}}));

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":123}")]
    [InlineData("{\"RUNNER_REBORN_ARG_0\":null}")]
    public void HelperRejectsNonObjectOrNonStringBatchEnvironment(string payload)
        => Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"",@"C:\fixture.cmd","","","0","0",payload},_=>true));

    [Fact] public void ElevatedRequestLengthAndUnsupportedBatchEnvironmentAreValidatedBeforeLaunch()
    {
        const string exe=@"C:\fixture.exe";
        int limit=CommandArguments.MaximumCommandLineLength-CommandArguments.Quote(exe).Length-2;
        string args=new string('x',limit);
        LaunchOptions.Validate(exe,args,null,false,null);
        Assert.Throws<FormatException>(()=>LaunchOptions.BuildHelper(@"C:\helper.exe",null,exe,args,null,false,false));
        var values=new Dictionary<string,string>{{"RUNNER_REBORN_ARG_0","x"}};
        Assert.Throws<InvalidOperationException>(()=>LaunchOptions.Build(exe,"",null,false,false,values));
        Assert.Throws<InvalidOperationException>(()=>LaunchOptions.Build(@"C:\fixture.cmd","",null,true,false,values));
        Assert.Throws<ArgumentException>(()=>new HelperLaunchRequest(new string('x',1025),exe,"","",false,false).ToArguments());
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"",exe,"","","0","0","{}"},_=>true));
        Assert.Throws<ArgumentException>(()=>HelperLaunchRequest.Parse(new[]{"",@"C:\fixture.cmd","","","0","0",new string('x',32768)},_=>true));
    }

    [Fact] public void LocalOnlyResolutionRejectsRemotePathsWithoutCheckingNetwork()
    {
        Assert.Null(ExecutablePathResolver.Resolve(@"\\server\share\tool.exe",allowRemote:false));
        Assert.Null(ExecutablePathResolver.Resolve(@"\\?\UNC\server\share\tool.exe",allowRemote:false));
        Assert.False(ExecutablePathResolver.IsUrl(@"C:\folder"));
        Assert.Null(ExecutablePathResolver.Resolve("bad\0path"));
        Assert.True(ExecutablePathResolver.IsUncPath(@"//server/share"));
        Assert.False(ExecutablePathResolver.IsUncPath(@"\\.\C:\folder"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegistryAppPathsSupportLiteralAndExpandableValues(bool expand)
    {
        using var root=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,RegistryView.Registry64);
        string name="runner-reborn-fixture-"+Guid.NewGuid().ToString("N")+".exe";
        string subkey=@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+name;
        const string variable="REBORN_REGISTRY_FIXTURE";
        string? prior=Environment.GetEnvironmentVariable(variable);
        var folder=Directory.CreateTempSubdirectory("reborn registry ");
        try
        {
            var local=Directory.CreateDirectory(Path.Combine(folder.FullName,expand?"actual":"%"+variable+"%"));
            string file=Path.Combine(local.FullName,name);
            File.WriteAllText(file,"fixture, never executed");
            Environment.SetEnvironmentVariable(variable,expand?local.FullName:"unrelated");
            using(var key=root.CreateSubKey(subkey))
                key!.SetValue("",expand?"\"%"+variable+"%\\"+name+"\"":"\""+file+"\"",
                    expand?RegistryValueKind.ExpandString:RegistryValueKind.String);
            Assert.Equal(file,ExecutablePathResolver.Resolve(name),ignoreCase:true);
            Assert.Equal(file,ExecutablePathResolver.Resolve(Path.GetFileNameWithoutExtension(name)),ignoreCase:true);
        }
        finally
        {
            root.DeleteSubKeyTree(subkey,false);
            Environment.SetEnvironmentVariable(variable,prior);
            folder.Delete(true);
        }
    }

#if !HELPER_TESTS
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void LegacySettingsSearchUsesDocumentedPrecedenceWithoutTouchingRealProfiles(int firstAvailable)
    {
        const string current=@"C:\profile\Reborn",roaming=@"C:\roaming",local=@"C:\local";
        var candidates=new[]{
            @"C:\profile\Wox.Plugin.Runner\Settings.json",
            @"C:\profile\Wox.Plugin.Runner\Settings\commands.json",
            @"C:\roaming\FlowLauncher\Settings\Plugins\Wox.Plugin.Runner\Settings.json",
            @"C:\local\Wox.Plugin.Runner\commands.json"
        };
        var probes=new List<string>();
        var found=SettingsMigration.FindLegacyFile(current,path=>
        {
            probes.Add(path);
            return Array.IndexOf(candidates,path)>=firstAvailable;
        },roaming,local);
        Assert.Equal(firstAvailable==4?null:candidates[firstAvailable],found);
        Assert.Equal(candidates.Take(Math.Min(firstAvailable+1,4)),probes);
    }

    [Fact] public void SettingsFileSizeLimitAndReadEntryPoint()
    {
        var folder=Directory.CreateTempSubdirectory("reborn settings limits ");
        try
        {
            string file=Path.Combine(folder.FullName,"Settings.json");
            File.WriteAllText(file,"""[{"Shortcut":"t","Path":"tool.exe"}]""");
            Assert.Equal("t",Assert.Single(SettingsMigration.Read(file)).Shortcut);
            using(var stream=File.Create(file)) stream.SetLength(SettingsMigration.MaxSettingsBytes+1L);
            Assert.Throws<InvalidDataException>(()=>SettingsMigration.ReadForImport(file));
            Assert.False(SettingsMigration.VerifySaved(file,Array.Empty<Command>()));
        }
        finally {folder.Delete(true);}
    }

    [Fact] public void InvalidPersistedLaunchFieldsAreNotImported()
    {
        var c=new Command{Shortcut="t",Path="tool.exe",CustomIconPath="x\0y"};
        Assert.False(SettingsMigration.IsValidCommand(c));
        c.CustomIconPath=null!;
        c.ArgumentsFormat=null!;c.WorkingDirectory=null!;c.MonitorDevice=null!;
        Assert.True(SettingsMigration.IsValidCommand(c));
        c.Path="x\0y";
        Assert.False(SettingsMigration.IsValidCommand(c));
    }

#endif
    [Fact] public void DisposedPlacementTicketCannotStartOrSupersedeWork()
    {
        using var ticket=PlacementCoordinator.Register();
        ticket.Dispose();
        Assert.Throws<ObjectDisposedException>(()=>PlacementCoordinator.Begin("disposed-fixture",ticket));
        Assert.Throws<ObjectDisposedException>(()=>PlacementCoordinator.Supersede("disposed-fixture",ticket));
    }

#if !HELPER_TESTS
    [Fact] public void EmptyAliasInQuotedQueryCannotMatchFuzzyOrExact()
    {
        var c=new Command{Shortcut="t",Path="tool.exe"};
        Assert.Empty(CommandSearch.Find(new[]{c},"\"\" term",(_,_)=>throw new InvalidOperationException("No valid alias")));
        Assert.Equal("t",CommandSearch.AutoComplete(null,c,null));
    }
#endif
}
