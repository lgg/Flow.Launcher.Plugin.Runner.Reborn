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
    [Fact] public void ElevatedBatchLengthIsValidatedBeforeConsent()
    {
        var expansion=CommandArguments.FormatBatch("{0}",new[]{new string('x',8191)});
        Assert.Throws<FormatException>(()=>LaunchOptions.BuildHelper(@"C:\helper.exe","display",@"C:\tool.cmd",
            expansion.Arguments,null,false,false,expansion.Environment));
    }

    [Fact] public void WrapperLengthIncludesActualCmdExecutablePath()
    {
        var prefix=CommandArguments.Quote(Path.Combine(Environment.SystemDirectory,"cmd.exe")).Length+1+
            LaunchOptions.BatchWrapperArguments("x").Length-1;
        string arguments=new string('x',BatchEnvironment.MaximumCmdLength-prefix+1);
        Assert.Throws<FormatException>(()=>LaunchOptions.Build(@"C:\t.cmd",arguments,null,false,false));
    }
    [Fact] public void UnavailableDirectoryFallsBackToTargetDirectory()
    {
        var path=LaunchOptions.SelectWorkingDirectory(@"C:\app\tool.exe",@"Z:\offline",
            dir=>dir==@"C:\app",out bool unavailable);
        Assert.True(unavailable);
        Assert.Equal(@"C:\app",path);
    }

    [Fact] public void ValidRequestedDirectoryTakesPrecedence()
    {
        var path=LaunchOptions.SelectWorkingDirectory(@"C:\app\tool.exe",@"D:\work",
            _=>true,out bool unavailable);
        Assert.False(unavailable);
        Assert.Equal(@"D:\work",path);
    }

    [Fact] public void UrlAndMissingTargetDirectoryHaveNoImplicitFallback()
    {
        Assert.Null(LaunchOptions.SelectWorkingDirectory("https://example.com",@"Z:\offline",_=>false,out bool unavailable));
        Assert.True(unavailable);
        Assert.Null(LaunchOptions.SelectWorkingDirectory(@"C:\app\tool.exe",null,_=>false,out unavailable));
        Assert.False(unavailable);
    }
    [Fact] public void BatchUncDirectoryUsesLocalExecutableDirectoryWithoutProbingShare()
    {
        var selected=LaunchOptions.SelectWorkingDirectory(@"C:\app\tool.cmd",@"\\server\share",
            dir=>{Assert.Equal(@"C:\app",dir);return true;},out bool unavailable);
        Assert.True(unavailable);
        Assert.Equal(@"C:\app",selected);
    }

    [Fact] public void UncBatchWithoutLocalWorkingDirectoryFailsExplicitly()
    {
        Assert.Throws<InvalidOperationException>(()=>LaunchOptions.SelectWorkingDirectory(
            @"\\server\share\tool.cmd",null,_=>throw new Exception("UNC must not be probed"),out _));
        Assert.Throws<InvalidOperationException>(()=>LaunchOptions.Build(
            @"C:\tool.cmd","",@"\\server\share",false,true));
        Assert.Throws<InvalidOperationException>(()=>LaunchOptions.BuildHelper(
            @"C:\helper.exe",null,@"C:\tool.cmd","",@"\\server\share",false,true));
    }

    [Fact] public void UncBatchWithMappedDriveAndGuiWithUncDirectoryAreSupported()
    {
        Assert.Equal(@"Z:\work",LaunchOptions.SelectWorkingDirectory(
            @"\\server\share\tool.cmd",@"Z:\work",_=>true,out bool unavailable));
        Assert.False(unavailable);
        Assert.Equal(@"\\server\share",LaunchOptions.SelectWorkingDirectory(
            @"C:\app.exe",@"\\server\share",_=>true,out unavailable));
        Assert.False(unavailable);
    }
    [Theory]
    [InlineData("^{0}")]
    [InlineData("^{*}")]
    public void ConfiguredBatchTemplateRejectsCaretBeforeMissingSubstitution(string template)
    {
        Assert.Throws<FormatException>(()=>LaunchOptions.ValidateConfiguredTemplate(@"C:\unresolved.cmd",null,template));
        LaunchOptions.ValidateConfiguredTemplate(@"C:\unresolved.exe",null,template);
    }
}
