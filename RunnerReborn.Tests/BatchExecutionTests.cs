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
    [Fact] public async Task DynamicBatchArgumentSurvivesActualCmdParsing()
    {
        var directory=Directory.CreateTempSubdirectory("reborn %test% (batch) ");
        try
        {
            string path=Path.Combine(directory.FullName,"capture.cmd");
            File.WriteAllText(path,"@echo off\r\nsetlocal DisableDelayedExpansion\r\nset \"REBORN_CAPTURE=%~1\"\r\nset REBORN_CAPTURE\r\n");
            const string value="https://example.com/a%20b?x=1&y=two words";
            var expansion=CommandArguments.FormatBatch("{0}",new[]{value});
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
            Assert.Equal("REBORN_CAPTURE="+value,(await stdout).Trim());
            Assert.Equal("",(await stderr).Trim());
        }
        finally { directory.Delete(true); }
    }
}
