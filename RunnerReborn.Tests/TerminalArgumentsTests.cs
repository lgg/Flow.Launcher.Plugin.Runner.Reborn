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
}
