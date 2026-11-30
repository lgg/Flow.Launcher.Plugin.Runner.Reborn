using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class TerminalArgumentsTests
{
    [Theory]
    [InlineData("-w new")]
    [InlineData("--window new")]
    [InlineData("-w -1")]
    [InlineData("-w new new-tab -p \"PowerShell\"")]
    public void AddsPositionForExplicitNewWindow(string arguments)
    {
        Assert.True(TerminalArguments.RequestsNewWindow(arguments));
        Assert.Equal("--pos -1280,48 " + arguments, TerminalArguments.WithPosition(arguments,-1280,48));
    }

    [Theory]
    [InlineData("")]
    [InlineData("new-tab")]
    [InlineData("-w 0")]
    [InlineData("-w existing")]
    [InlineData("new-tab pwsh -w new")]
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
}
