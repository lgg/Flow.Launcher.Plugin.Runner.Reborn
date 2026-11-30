using System;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class CommandArgumentsTests
{
    [Fact] public void BlankInput() => Assert.Empty(CommandArguments.Parse(" \t "));
    [Fact] public void PlainAndQuoted()
        => Assert.Equal(new[] { "send", "Hello World", "one", "don't" }, CommandArguments.Parse("send \"Hello World\"\tone don't"));
    [Fact] public void EmptyAndIncomplete()
        => Assert.Equal(new[] { "send", "", "unfinished text" }, CommandArguments.Parse("send \"\" \"unfinished text"));
    [Fact] public void EscapedQuote()
        => Assert.Equal(new[] { "a\"b" }, CommandArguments.Parse("\"a\\\"b\""));
    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("two words")]
    [InlineData("C:\\some folder\\")]
    [InlineData("a\"b")]
    [InlineData("a\tb")]
    [InlineData("don't")]
    [InlineData("C:\\")]
    public void WindowsQuoteRoundTrip(string value)
        => Assert.Equal(new[] { value }, CommandArguments.Parse(CommandArguments.Quote(value)));
    [Fact] public void Positional() => Assert.Equal("-h \"my server\" -p 22",
        CommandArguments.Format("-h {0} -p {1}", new[] { "my server", "22" }));
    [Fact] public void AlreadyQuoted() => Assert.Equal("\"C:\\some folder\\\\\"",
        CommandArguments.Format("\"{0}\"", new[] { "C:\\some folder\\" }));
    [Fact] public void MissingAndEmptyDiffer()
    {
        Assert.Equal("hello ", CommandArguments.Format("{0} {1}", new[] { "hello" }));
        Assert.Equal("hello \"\"", CommandArguments.Format("{0} {1}", new[] { "hello", "" }));
        Assert.Equal(" ", CommandArguments.Format("{0} {1}", null));
    }
    [Fact] public void Wildcard() => Assert.Equal("one \"two words\"",
        CommandArguments.Format("{*}", new[] { "one", "two words" }));
    [Fact] public void QuotedWildcard() => Assert.Equal("\"https://example.com/one two words\"",
        CommandArguments.Format("\"https://example.com/{*}\"", new[] { "one", "two words" }));
    [Fact] public void SparseAndRepeated() => Assert.Equal("third first third",
        CommandArguments.Format("{2} {0} {2}", new[] { "first", "second", "third" }));
    [Fact] public void LiteralBraces() => Assert.Equal("{0} { Get-ChildItem }",
        CommandArguments.Format("{{0}} { Get-ChildItem }", new[] { "ignored" }));
    [Fact] public void UrlPreserved() => Assert.Equal("/play \"https://example.com/watch?v=abc&x=1\"",
        CommandArguments.Format("/play \"{0}\"", new[] { "https://example.com/watch?v=abc&x=1" }));
    [Fact] public void Alignment() => Assert.Equal("\"  a\"", CommandArguments.Format("{0,3}", new[] { "a" }));
    [Theory]
    [InlineData("{0")]
    [InlineData("{1234567890}")]
    [InlineData("{0,999999}")]
    [InlineData("{*bad}")]
    public void MalformedTemplateThrows(string template)
        => Assert.Throws<FormatException>(() => CommandArguments.Format(template, new[] { "a" }));
    [Fact] public void CountAndRank()
    {
        Assert.Equal(3, CommandArguments.Count("{0} {2} {2}"));
        Assert.Equal(0, CommandArguments.Count("{{0}}"));
        Assert.False(CommandArguments.HasWildcard("{{*}}"));
        Assert.True(CommandArguments.HasWildcard("{*}"));
        Assert.True(CommandArguments.Rank("{0}", 1) > CommandArguments.Rank("{0} {1}", 1));
        Assert.True(CommandArguments.Rank("{*}", 25) > CommandArguments.Rank("{0}", 25));
    }
    [Fact] public void UnquotedPlaceholderAfterLiteralBackslash()
    {
        var formatted=CommandArguments.Format(@"C:\{0}",new[]{"two words"});
        Assert.Equal(new[]{@"C:\two words"},CommandArguments.Parse(formatted));
    }

    [Fact] public void QuotedValueBeforeLiteralEscapedBackslash()
    {
        var formatted=CommandArguments.Format("\"{0}\\\\\"",new[]{@"C:\folder\"});
        Assert.Equal(new[]{@"C:\folder\\"},CommandArguments.Parse(formatted));
    }

    [Fact] public void WildcardFirstArgumentAfterLiteralBackslash()
    {
        var formatted=CommandArguments.Format(@"C:\{*}",new[]{"two words","other"});
        Assert.Equal(new[]{@"C:\two words","other"},CommandArguments.Parse(formatted));
    }
    [Fact] public void AdjacentQuotedPlaceholdersPreserveSlashBeforeQuote()
    {
        var formatted=CommandArguments.Format("\"{0}{1}\"",new[]{@"C:\folder\","\"suffix"});
        Assert.Equal(new[]{@"C:\folder\"+"\"suffix"},CommandArguments.Parse(formatted));
    }

    [Fact] public void EmptyPlaceholderDoesNotLosePreviousTrailingSlash()
    {
        var formatted=CommandArguments.Format("\"{0}{1}\"",new[]{@"C:\folder\"});
        Assert.Equal(new[]{@"C:\folder\"},CommandArguments.Parse(formatted));
    }

    [Fact] public void BoundsExpansionSize()
    {
        Assert.Throws<FormatException>(()=>CommandArguments.Format("{0,4096}{0,4096}{0,4096}{0,4096}{0,4096}{0,4096}{0,4096}{0,4096}",new[]{"a"}));
        Assert.Throws<FormatException>(()=>CommandArguments.Format("{*}",new[]{new string('x',32768)}));
    }
    [Fact] public void NestedJsonAndScriptBracesAreNotCollapsed()
    {
        const string template="--json \"{\\\"outer\\\":{\\\"inner\\\":1}}\"";
        Assert.Equal(template,CommandArguments.Format(template,null));
        Assert.Equal("{{script}}",CommandArguments.Format("{{script}}",null));
        Assert.Equal("{*} {0}",CommandArguments.Format("{{*}} {{0}}",new[]{"ignored"}));
    }
    [Fact] public void AdjacentUnquotedSubstitutionsAreOneArgument()
    {
        Assert.Equal(new[]{"one twothree four"},CommandArguments.Parse(CommandArguments.Format("{0}{1}",new[]{"one two","three four"})));
        Assert.Equal(new[]{"first value second"},CommandArguments.Parse(CommandArguments.Format("\"first \"{0}",new[]{"value second"})));
        Assert.Equal(new[]{"one two suffix"},CommandArguments.Parse(CommandArguments.Format("{0}\" suffix\"",new[]{"one two"})));
    }

    [Fact] public void StaticTokensRemainByteForByteUnchanged()
    {
        const string prefix="--json \"{\\\"outer\\\":1}\"  ";
        Assert.Equal(prefix+"\"two words\"",CommandArguments.Format(prefix+"{0}",new[]{"two words"}));
    }

    [Fact] public void MarkerLikeInputIsNotExpandedRecursively()
    {
        Assert.Equal(new[]{"\uE0000\uE001"},CommandArguments.Parse(CommandArguments.Format("{0}",new[]{"\uE0000\uE001"})));
    }
    [Fact] public void RepeatedLargeValuesAreRejectedDuringSubstitution()
        => Assert.Throws<FormatException>(()=>CommandArguments.Format("{0}{0}{0}",new[]{new string('x',16000)}));
    [Theory]
    [InlineData("\"C:\\{0}\" --next")]
    [InlineData("\"C:\\{*}\" --next")]
    [InlineData("C:\\{0}\"\" --next")]
    public void MissingSubstitutionCannotEscapeFollowingQuote(string template)
    {
        Assert.Equal(new[]{@"C:\","--next"},CommandArguments.Parse(CommandArguments.Format(template,null)));
    }
    [Theory]
    [InlineData("\"left\"{0}\"right\"")]
    [InlineData("\"left\"{*}\"right\"")]
    public void MissingSubstitutionCannotJoinAdjacentQuoteSpans(string template)
        => Assert.Equal(new[]{"leftright"},CommandArguments.Parse(CommandArguments.Format(template,null)));

    [Fact] public void MissingStandaloneTokensAndExplicitEmptyValuesRemainDistinct()
    {
        Assert.Equal("  ",CommandArguments.Format("{0} {1}{2} {*}",null));
        Assert.Equal(new[]{""},CommandArguments.Parse(CommandArguments.Format("{0}{1}",new[]{""})));
        Assert.Equal(new[]{""},CommandArguments.Parse(CommandArguments.Format("\"{0}\"",null)));
        Assert.Equal(new[]{""},CommandArguments.Parse(CommandArguments.Format("\"{*}\"",null)));
    }
    [Fact] public void InternalMarkersDoNotConsumeTheFinalCommandLineLimit()
    {
        var template=string.Concat(System.Linq.Enumerable.Repeat("{0}",7000));
        Assert.Equal("",CommandArguments.Format(template,null));
        Assert.Equal(new string('x',7000),CommandArguments.Format(template,new[]{"x"}));
    }
}
