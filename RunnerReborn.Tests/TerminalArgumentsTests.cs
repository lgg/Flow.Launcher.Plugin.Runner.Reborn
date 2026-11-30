using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class TerminalArgumentsTests
{
    [Theory]
    [InlineData("-w new")]
    [InlineData("--window new")]
    [InlineData("-w -1")]
    [InlineData("--window=new")]
    [InlineData("--maximized -w new")]
    [InlineData("-fM --window=-1")]
    [InlineData("--size 80,25 -w new")]
    [InlineData("-w new new-tab -p \"PowerShell\"")]
    public void AddsPositionForExplicitNewWindow(string arguments)
    {
        Assert.True(TerminalArguments.RequestsNewWindow(arguments));
        Assert.Equal("--pos=-1280,48 " + arguments, TerminalArguments.WithPosition(arguments,-1280,48));
    }

    [Theory]
    [InlineData("")]
    [InlineData("new-tab")]
    [InlineData("-w 0")]
    [InlineData("-w existing")]
    [InlineData("new-tab pwsh -w new")]
    [InlineData("-w new -w 0")]
    [InlineData("--unknown -w new")]
    [InlineData("-- -w new")]
    [InlineData("-w new --unknown --pos=1,2")]
    [InlineData("-w new --size --pos=1,2")]
    [InlineData("-w new --help")]
    public void DoesNotChangeExistingOrAmbiguousRequests(string arguments)
    {
        Assert.False(TerminalArguments.RequestsNewWindow(arguments));
        Assert.Equal(arguments, TerminalArguments.WithPosition(arguments,10,20));
    }

    [Theory]
    [InlineData("-w new --pos 1,2")]
    [InlineData("-w new --pos=1,2")]
    [InlineData("-w new --window 0")]
    public void PreservesCallerOptions(string arguments) =>
        Assert.Equal(arguments,TerminalArguments.WithPosition(arguments,10,20));
    [Fact] public void ChildPositionOptionIsNotMistakenForTerminalPosition()
    {
        const string args="-w new new-tab pwsh --pos 1,2";
        Assert.Equal("--pos=10,20 "+args,TerminalArguments.WithPosition(args,10,20));
    }
    [Theory]
    [InlineData("-w new --unknown",false)]
    [InlineData("--unknown -w new",false)]
    [InlineData("-w new -w 0",false)]
    [InlineData("-w 0",true)]
    [InlineData("new-tab pwsh -w new",true)]
    public void ExistingWindowRelocationRequiresUnambiguousTerminalOptions(string arguments,bool allowed)
        => Assert.Equal(allowed,TerminalArguments.AllowsExistingWindowRelocation(arguments));
    [Theory]
    [InlineData("-w new;new-tab")]
    [InlineData("new-tab; -w new split-pane")]
    [InlineData("new-tab ; --window=new split-pane")]
    public void CompoundCommandsRecognizeNewWindow(string arguments)
    {
        Assert.True(TerminalArguments.RequestsNewWindow(arguments));
        Assert.False(TerminalArguments.AllowsExistingWindowRelocation(arguments));
        Assert.Equal("--pos=10,20 "+arguments,TerminalArguments.WithPosition(arguments,10,20));
    }

    [Fact] public void CompoundCommandPreservesLaterExplicitPosition()
    {
        const string args="-w new new-tab ; --pos=3,4 split-pane";
        Assert.True(TerminalArguments.RequestsNewWindow(args));
        Assert.Equal(args,TerminalArguments.WithPosition(args,10,20));
    }

    [Fact] public void ConflictingWindowTargetsAcrossCommandsAreAmbiguous()
    {
        const string args="-w new new-tab; -w 0 split-pane";
        Assert.False(TerminalArguments.RequestsNewWindow(args));
        Assert.False(TerminalArguments.AllowsExistingWindowRelocation(args));
        Assert.Equal(args,TerminalArguments.WithPosition(args,10,20));
    }

    [Fact] public void EscapedSemicolonIsNotACommandSeparator()
    {
        const string args=@"new-tab pwsh \; -w new";
        Assert.False(TerminalArguments.RequestsNewWindow(args));
        Assert.True(TerminalArguments.AllowsExistingWindowRelocation(args));
    }

    [Fact] public void NativeArgumentParsingDoesNotSplitNonWindowsWhitespace()
    {
        const string args="-w new\u00a0";
        Assert.Equal(new[]{"-w","new\u00a0"},CommandArguments.ParseNative(args));
        Assert.False(TerminalArguments.RequestsNewWindow(args));
    }
}
