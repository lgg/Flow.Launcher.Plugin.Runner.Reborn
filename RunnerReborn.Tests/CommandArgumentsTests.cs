using System.Linq;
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

    [Theory]
    [InlineData(null,0,false)]
    [InlineData("",0,false)]
    [InlineData("{1024}",1025,false)]
    [InlineData("{1025}",0,false)]
    [InlineData("{0,4097}",0,false)]
    [InlineData("{0,-4097}",0,false)]
    [InlineData("{*} {0",0,false)]
    [InlineData("{{*}} {2}",3,false)]
    [InlineData("{*} {2}",3,true)]
    public void TemplateMetadataUsesSameValidationAsFormatter(string? template,int count,bool wildcard)
    {
        Assert.Equal(count,CommandArguments.Count(template));
        Assert.Equal(wildcard,CommandArguments.HasWildcard(template));
    }

    [Theory]
    [InlineData(null,0,50)]
    [InlineData("",1,1)]
    [InlineData("{2}",0,47)]
    [InlineData("{2}",2,49)]
    [InlineData("{2}",3,50)]
    [InlineData("{2}",4,1)]
    [InlineData("{1024}",0,11)]
    [InlineData("{*}",0,10)]
    [InlineData("{0,not-number}",1,1)]
    public void RankDistinguishesExactPartialExcessWildcardAndInvalidTemplates(string? template,int count,int expected)
        => Assert.Equal(expected,CommandArguments.Rank(template,count));

    [Theory]
    [InlineData("\uE0000\uE001")]
    [InlineData("\uE000")]
    [InlineData("prefix\uE00042\uE001suffix")]
    public void LiteralTemplateMarkerCannotBeConfusedWithSubstitution(string literal)
    {
        string template=literal+" {0} "+literal+"{1}";
        string[] expected={literal,"two words",literal+"value"};
        Assert.Equal(expected,CommandArguments.ParseNative(CommandArguments.Format(template,new[]{"two words","value"})));
    }

    [Theory]
    [InlineData("{0,4096}",4096)]
    [InlineData("{0,-4096}",4096)]
    [InlineData("{0,0}",1)]
    public void AlignmentAcceptsExactBounds(string template,int length)
    {
        string value=Assert.Single(CommandArguments.ParseNative(CommandArguments.Format(template,new[]{"x"})));
        Assert.Equal(length,value.Length);
        Assert.Equal("x",value.Trim());
    }

    [Theory]
    [InlineData("{0",false)]
    [InlineData("{0,4097}",false)]
    [InlineData("{1025}",false)]
    [InlineData("{0,}",false)]
    [InlineData("{0,\t}",false)]
    [InlineData("{0}\0",true)]
    public void MalformedTemplatesCannotBeAcceptedByEitherFormatter(string template,bool nul)
    {
        Assert.Throws<FormatException>(()=>CommandArguments.Format(template,new[]{"x"}));
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch(template,new[]{"x"}));
        Assert.Equal(0,CommandArguments.Count(template));
        if(nul)Assert.False(CommandArguments.HasWildcard(template));
    }

    [Fact] public void NativeFormatterEnforcesExactLimitAfterQuoting()
    {
        const int max=CommandArguments.MaximumCommandLineLength;
        string plain=new string('x',max);
        Assert.Equal(plain,CommandArguments.Format("{0}",new[]{plain}));
        string quoted=new string('x',max-3)+" ";
        Assert.Equal(max,CommandArguments.Format("{0}",new[]{quoted}).Length);
        Assert.Throws<FormatException>(()=>CommandArguments.Format("{0}",new[]{quoted+" "}));
        Assert.Throws<FormatException>(()=>CommandArguments.Format(plain+"x",null));
    }

    [Theory]
    [InlineData("a\0b")]
    [InlineData("\0")]
    public void EmbeddedNulCannotReachNativeOrBatchSubstitution(string value)
    {
        Assert.Throws<FormatException>(()=>CommandArguments.Format("{*}",new[]{value}));
        Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch("{*}",new[]{value}));
    }

    [Theory]
    [InlineData("\"a\"\"b\"","a\"b")]
    [InlineData("\"\"\"\"","\"")]
    [InlineData("\"left\"\"right tail\"","left\"right tail")]
    public void ConsecutiveQuotesInsideQuotedArgumentDecodeAsLiteral(string raw,string expected)
    {
        Assert.Equal(new[]{expected},CommandArguments.Parse(raw));
        Assert.Equal(new[]{expected},CommandArguments.ParseNative(raw));
    }

    [Theory]
    [InlineData("a\tb",2)]
    [InlineData("a b",2)]
    [InlineData("a\u00a0b",1)]
    [InlineData("a\nb",1)]
    public void NativeArgumentParsingUsesOnlySpaceAndTabAsSeparators(string raw,int count)
        => Assert.Equal(count,CommandArguments.ParseNative(raw).Length);

    [Fact]
    public void DynamicTemplateRetainsStaticTabsBetweenTokens()
    {
        var formatted=CommandArguments.Format("static\t{0}\t{1}",new[]{"two words","tail"});
        Assert.Equal("static\t\"two words\"\ttail",formatted);
        Assert.Equal(new[]{"static","two words","tail"},CommandArguments.ParseNative(formatted));
    }

    [Theory]
    [InlineData("\"a\"\"b\" {0}","a\"b")]
    [InlineData("\"\"\"\" {0}","\"")]
    [InlineData("\"a\"\"{0}\"","a\"tail")]
    [InlineData("\"a\"\"b{0}\"","a\"btail")]
    public void DoubledQuoteSyntaxAndDynamicSubstitutionPreserveExactNativeArguments(string template,string first)
    {
        var actual=CommandArguments.ParseNative(CommandArguments.Format(template,new[]{"tail"}));
        if(template.EndsWith(" {0}",StringComparison.Ordinal))
            Assert.Equal(new[]{first,"tail"},actual);
        else Assert.Equal(new[]{first},actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EmptyNativeQueryAndLiteralFormatterReturnEmpty(string? input)
    {
        Assert.Empty(CommandArguments.ParseNative(input));
        Assert.Equal("",CommandArguments.Format(input,Array.Empty<string>()));
    }

    [Fact]
    public void StaticPrefixInsideDynamicTokenCountsTowardCommandLengthLimit()
    {
        string prefix=new string('x',CommandArguments.MaximumCommandLineLength-8);
        // The dynamic values themselves fit the limit, but the reconstructed token does not.
        Assert.Throws<FormatException>(()=>CommandArguments.Format(prefix+"{0}",new[]{new string('y',9)}));
    }

    // d737b66: opaque marker parser's fail-closed error line 139.
    [Theory]
    [InlineData("0",1,false)]
    [InlineData("",1,true)]
    [InlineData("-1",1,true)]
    [InlineData("2147483648",1,true)]
    [InlineData(" 0",1,true)]
    [InlineData("0x",1,true)]
    [InlineData("1",1,true)]
    [InlineData("0",0,true)]
    public void DecodedMarkerIndexMustBeCanonicalIntegerWithinSubstitutionTable(string index,int count,bool fails)
    {
        const string prefix="literal";
        string decoded=prefix+index+'\uE001'+"suffix";
        if(fails)Assert.Throws<FormatException>(()=>CommandArguments.ReadMarkerIndex(decoded,prefix.Length,'\uE001',count,out _));
        else
        {
            Assert.Equal(0,CommandArguments.ReadMarkerIndex(decoded,prefix.Length,'\uE001',count,out int end));
            Assert.Equal(prefix.Length+index.Length,end);
        }
    }

    [Fact]
    public void MissingMarkerTerminatorCannotIndexSubstitutionTable()
        => Assert.Throws<FormatException>(()=>CommandArguments.ReadMarkerIndex("prefix0",6,'\uE001',1,out _));

    // d737b66 branch 233: expansion must be bounded before allocating an
    // unbounded intermediate string, even when every supplied value is empty.
    [Fact]
    public void OpaqueMarkerExpansionHasItsOwnIndependentSizeLimit()
    {
        var terms=Enumerable.Repeat("",50000);
        var ex=Assert.Throws<FormatException>(()=>CommandArguments.Format("\uE000 {*}",terms));
        Assert.Contains("Expanded argument template is too long",ex.Message);
    }

    [Fact]
    public void BatchExpansionCannotGrowBeyondBoundedIntermediateTemplate()
    {
        string template=new string('x',CommandArguments.MaximumCommandLineLength-3)+"{0}";
        var ex=Assert.Throws<FormatException>(()=>CommandArguments.FormatBatch(template,new[]{"value"}));
        Assert.Contains("Expanded argument template is too long",ex.Message);
    }

    [Theory]
    [InlineData(7,1)]
    [InlineData(8,0)]
    public void MetadataAlignmentExpansionSharesIntermediateSizeLimit(int repeats,int expected)
    {
        string template=string.Concat(Enumerable.Repeat("{0,4096}",repeats));
        Assert.Equal(expected,CommandArguments.Count(template));
        Assert.False(CommandArguments.HasWildcard(template));
    }

    [Theory]
    [InlineData("00")]
    [InlineData("01")]
    [InlineData("0\0")]
    [InlineData("1\0\0")]
    [InlineData("0 ")]
    [InlineData("+1")]
    public void NoncanonicalOpaqueMarkerIsNeverAcceptedAsAnotherIndex(string digits)
        => Assert.Throws<FormatException>(()=>CommandArguments.ReadMarkerIndex(
            "prefix"+digits+'\uE001',6,'\uE001',10,out _));

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(1024)]
    public void CanonicalMultiDigitMarkersDecodeAtExactOffsetAndTableBoundary(int expected)
    {
        string digits=expected.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string decoded="prefix"+digits+'\uE001'+"suffix";
        Assert.Equal(expected,CommandArguments.ReadMarkerIndex(decoded,6,'\uE001',expected+1,out int end));
        Assert.Equal(6+digits.Length,end);
        Assert.Throws<FormatException>(()=>CommandArguments.ReadMarkerIndex(decoded,6,'\uE001',expected,out _));
    }
}
