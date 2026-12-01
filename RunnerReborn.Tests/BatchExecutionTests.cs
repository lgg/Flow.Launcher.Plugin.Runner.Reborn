using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class BatchExecutionTests
{
    // A real cmd wrapper fixture owned by the test. No arbitrary external app or
    // elevated process is started. Run only on the authorized Windows runner.
    [Theory]
    [InlineData("https://example.com/a%20b?x=1&y=two words")]
    [InlineData("a,b")]
    [InlineData("a;b")]
    [InlineData("key=value")]
    [InlineData("https://example.com/?key=value")]
    [InlineData("a&b")]
    [InlineData("a|b")]
    [InlineData("a<b")]
    [InlineData("a>b")]
    [InlineData("a^b")]
    [InlineData("a(b)")]
    [InlineData("a!b")]
    [InlineData("a%TEMP%b")]
    [InlineData("two words")]
    [InlineData("C:\\some folder\\")]
    [InlineData("a,b;c=d&x|y")]

    public async Task DynamicBatchArgumentSurvivesActualCmdParsing(string value)
    {
        var directory=Directory.CreateTempSubdirectory("reborn %test% (batch) ");
        try
        {
            string path=Path.Combine(directory.FullName,"capture.cmd");
            File.WriteAllText(path,"@echo off\r\nsetlocal DisableDelayedExpansion\r\nset \"REBORN_CAPTURE_FIRST=%~1\"\r\nset \"REBORN_CAPTURE_SECOND=%~2\"\r\nset REBORN_CAPTURE_FIRST\r\nset REBORN_CAPTURE_SECOND\r\n");
            var expansion=CommandArguments.FormatBatch("{0} {1}",new[]{value,"sentinel"});
            var info=LaunchOptions.Build(path,expansion.Arguments,directory.FullName,false,true,expansion.Environment);
            info.RedirectStandardOutput=true;
            info.RedirectStandardError=true;
            using var process=Process.Start(info)!;
            var stdout=process.StandardOutput.ReadToEndAsync();
            var stderr=process.StandardError.ReadToEndAsync();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree:true);
                    process.WaitForExit(5000);
                }
                throw;
            }
            Assert.Equal(0,process.ExitCode);
            Assert.Equal(new[]{"REBORN_CAPTURE_FIRST="+value,"REBORN_CAPTURE_SECOND=sentinel"},
                (await stdout).Trim().Split(new[]{"\r\n","\n"},StringSplitOptions.None));
            Assert.Equal("",(await stderr).Trim());
        }
        finally { directory.Delete(true); }
    }
}
