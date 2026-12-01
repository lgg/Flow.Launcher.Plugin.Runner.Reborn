using System;
using System.Linq;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class CommandSearchTests
{
    private static Command C(string alias,string template="") => new() { Shortcut=alias, Path="fixture.exe", ArgumentsFormat=template };
    private static int NoFuzzy(string a,string b) => throw new InvalidOperationException("Fuzzy should not be called");

    [Fact] public void CaseInsensitiveExactAndOriginalArguments()
    {
        var match=Assert.Single(CommandSearch.Find(new[]{C("Ta","{0}")},"TA \"two words\"",NoFuzzy));
        Assert.True(match.Exact);
        Assert.Equal("Ta",match.Command.Shortcut);
        Assert.Equal(new[]{"two words"},match.Terms);
        Assert.Equal(50,match.Score);
    }
    [Fact] public void BlankListsValidCommandsInOrder()
    {
        var commands=new[]{C("t"),C(""),C("da")};
        Assert.Equal(new[]{"t","da"},CommandSearch.Find(commands," \t",NoFuzzy).Select(m=>m.Command.Shortcut));
    }
    [Fact] public void DuplicateAliasesRankByArgumentCountThenConfiguredOrder()
    {
        var two=C("g","{0} {1}"); var wildcard=C("g","{*}"); var one=C("G","{0}"); var otherOne=C("g","{0}");
        var result=CommandSearch.Find(new[]{two,wildcard,one,otherOne},"g term",NoFuzzy);
        Assert.Equal(new[]{one,otherOne,two,wildcard},result.Select(m=>m.Command));
    }
    [Fact] public void FuzzyFallbackRetainsArgumentsAndFiltersZeroScores()
    {
        var result=CommandSearch.Find(new[]{C("task"),C("terminal")},"tas hello",(query,alias)=>alias=="task"?75:0);
        var match=Assert.Single(result);
        Assert.False(match.Exact);
        Assert.Equal(new[]{"hello"},match.Terms);
        Assert.Equal(75,match.Score);
    }
    [Fact] public void AutocompleteForGlobalAndExplicitKeyword()
    {
        Assert.Equal("ta",CommandSearch.AutoComplete("",C("ta")));
        Assert.Equal("r ta ",CommandSearch.AutoComplete("r",C("ta","{*}")));
    }
    [Fact] public void AutocompleteKeepsExistingArgumentsIncludingExplicitEmpty()
    {
        Assert.Equal("r ta \"two words\" \"\"",CommandSearch.AutoComplete("r",C("ta","{*}"),new[]{"two words",""}));
    }
    [Fact] public void InvalidLegacyAliasesAreNotExposedAsLaunchableResults()
    {
        var commands=new[]{C("t"),C("two words"),C("bad\0"),C("\"bad\"")};
        Assert.Single(CommandSearch.Find(commands,"",(a,b)=>0));
    }
    [Fact] public void OldResultCannotRunRemovedOrChangedCommand()
    {
        var original=new Command{Shortcut="t",Path="wt.exe"};
        Assert.True(CommandSearch.IsCurrent(new[]{new Command{Shortcut="t",Path="wt.exe"}},original));
        Assert.False(CommandSearch.IsCurrent(Array.Empty<Command>(),original));
        Assert.False(CommandSearch.IsCurrent(new[]{new Command{Shortcut="t",Path="wt.exe",RunAsAdministrator=true}},original));
        Assert.False(CommandSearch.IsCurrent(new[]{new Command{Shortcut="t",Path="other.exe"}},original));
    }
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\"\"")]
    [InlineData("bad\0path")]
    public void InvalidLegacyTargetDoesNotSuppressFuzzyFallback(string path)
    {
        var invalid=new Command{Shortcut="t",Path=path};
        var valid=C("terminal");
        var match=Assert.Single(CommandSearch.Find(new[]{invalid,valid},"t hello",
            (query,alias)=>alias=="terminal"?75:0));
        Assert.Same(valid,match.Command);
        Assert.Equal(new[]{"hello"},match.Terms);
        Assert.False(match.Exact);
    }

    [Fact] public void InvalidLaunchFieldsAreExcludedButUnresolvedFilesRemainSearchable()
    {
        var invalid=new Command{Shortcut="t",Path="wt.exe",WorkingDirectory="bad\0directory"};
        var invalidArgs=new Command{Shortcut="d",Path="taskmgr.exe",ArgumentsFormat="bad\0args"};
        var offline=new Command{Shortcut="off",Path=@"\\server\share\tool.exe"};
        var results=CommandSearch.Find(new[]{invalid,invalidArgs,offline},"",NoFuzzy);
        Assert.Same(offline,Assert.Single(results).Command);
        Assert.Equal(offline,Assert.Single(CommandSearch.Find(new[]{offline},"off",NoFuzzy)).Command);
    }

    [Fact] public void InvalidExactEntryDoesNotHideValidDuplicateAlias()
    {
        var invalid=new Command{Shortcut="t",Path=""};
        var valid=C("T");
        Assert.Same(valid,Assert.Single(CommandSearch.Find(new[]{invalid,valid},"t",NoFuzzy)).Command);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\" \"")]
    [InlineData("\"\t\" tail")]
    public void EmptyQuotedShortcutNeverInvokesFuzzySearch(string query)
        => Assert.Empty(CommandSearch.Find(new[]{C("t")},query,NoFuzzy));

    [Fact] public void FuzzyRankingPreservesConfigurationOrderForTiesAndRejectsNegativeScores()
    {
        var a=C("a");var b=C("b");var c=C("c");var d=C("d");
        var matches=CommandSearch.Find(new[]{a,b,c,d},"other \"\"",(q,alias)=>alias switch
        { "a"=>10,"b"=>20,"c"=>20,_=>-1 });
        Assert.Equal(new[]{b,c,a},matches.Select(m=>m.Command));
        Assert.All(matches,m=>{Assert.False(m.Exact);Assert.Equal(new[]{""},m.Terms);});
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void NullOrBlankKeywordDoesNotAddPrefixAndExplicitTermsRoundTrip(string? keyword)
    {
        var command=C("t","{*}");
        string[] terms={"","two words","a\"b",@"C:\some folder\"};
        string complete=CommandSearch.AutoComplete(keyword,command,terms);
        Assert.Equal(new[]{"t"}.Concat(terms),CommandArguments.Parse(complete));
        Assert.Equal("t ",CommandSearch.AutoComplete(keyword,command,Array.Empty<string>()));
    }

    [Theory]
    [InlineData(nameof(Command.Path))]
    [InlineData(nameof(Command.WorkingDirectory))]
    [InlineData(nameof(Command.CustomIconPath))]
    public void InvalidDecodedFileFieldCannotSuppressValidExactAlias(string field)
    {
        var malformed=C("t");
        typeof(Command).GetProperty(field)!.SetValue(malformed,"file:///C:/fixture/a%00.exe");
        var valid=C("T");
        Assert.Same(valid,Assert.Single(CommandSearch.Find(new[]{malformed,valid},"t",NoFuzzy)).Command);
    }

    [Fact]
    public void NullLegacyEntriesNeverMaskExactOrEmptyQueryResults()
    {
        var command=C("t");
        Assert.Same(command,Assert.Single(CommandSearch.Find(new[]{null!,command,null!},"",NoFuzzy)).Command);
        Assert.Same(command,Assert.Single(CommandSearch.Find(new[]{null!,command,null!},"t",NoFuzzy)).Command);
    }
}
