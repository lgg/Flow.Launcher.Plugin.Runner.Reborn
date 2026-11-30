using System;
using System.Diagnostics;
using System.IO;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class LaunchOptionsTests
{
    [Fact] public void GuiAndElevation()
    {
        var normal = LaunchOptions.Build(@"C:\app.exe", "arg", @"C:\", false, true);
        Assert.True(normal.UseShellExecute);
        Assert.False(normal.CreateNoWindow);
        Assert.Equal(ProcessWindowStyle.Normal, normal.WindowStyle);
        var admin = LaunchOptions.Build(@"C:\app.exe", "arg", @"C:\", true, false);
        Assert.Equal("runas", admin.Verb);
    }

    [Fact] public void HiddenBatchUsesNoConsoleInsteadOfHidingGui()
    {
        var path = @"C:\folder %test%\start.cmd";
        var info = LaunchOptions.Build(path, "\"two words\"", @"C:\", false, true);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "cmd.exe"), info.FileName, ignoreCase: true);
        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Equal(ProcessWindowStyle.Normal, info.WindowStyle);
        Assert.Equal(path, info.Environment["RUNNER_REBORN_BATCH_FILE"]);
        Assert.Equal("/d /v:off /s /c \"\"%RUNNER_REBORN_BATCH_FILE%\" \"two words\"\"", info.Arguments);
    }

    [Fact] public void AdminFallbackAndHelperArguments()
    {
        var fallback = LaunchOptions.Build(@"C:\x.bat", "", null, true, true);
        Assert.True(fallback.UseShellExecute);
        Assert.Equal("runas", fallback.Verb);
        Assert.Equal(ProcessWindowStyle.Normal, fallback.WindowStyle);
        var helper = LaunchOptions.BuildHelper(@"C:\helper.exe", "display-id", @"C:\two words\x.exe",
            "\"quoted text\"", @"C:\", true, false);
        Assert.Equal("runas", helper.Verb);
        Assert.Equal(@"C:\", helper.WorkingDirectory);
        Assert.Equal(new[] { "display-id", @"C:\two words\x.exe", "\"quoted text\"", @"C:\", "1", "0" }, helper.ArgumentList);
        Assert.Equal("", LaunchOptions.BuildHelper(@"C:\helper.exe", null, @"C:\x.bat", "", null, false, true).ArgumentList[0]);
    }
    [Fact] public void VisibleBatchUsesSameExplicitWrapperWithoutHidingConsole()
    {
        var info=LaunchOptions.Build(@"C:\folder %test%\start.cmd","\"\"",null,false,false);
        Assert.Equal(Path.Combine(Environment.SystemDirectory,"cmd.exe"),info.FileName,ignoreCase:true);
        Assert.False(info.UseShellExecute);
        Assert.False(info.CreateNoWindow);
        Assert.Equal(@"C:\folder %test%\start.cmd",info.Environment["RUNNER_REBORN_BATCH_FILE"]);
    }
}
