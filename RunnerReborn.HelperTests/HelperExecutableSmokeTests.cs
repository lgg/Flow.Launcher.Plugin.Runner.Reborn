using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Xunit;

namespace RunnerReborn.Tests;

public class HelperExecutableSmokeTests
{
    // This exercises the actual self-contained release helper, as an ordinary
    // process (no runas, UAC, foreign window discovery or relocation).
    // Only the test's own batch file and temporary output are involved.
    [Theory]
    [InlineData("two words")]
    [InlineData("a&b")]
    [InlineData("a%TEMP%b")]
    public async Task ReleaseHelperEntryPointTransportsOwnedBatchArguments(string value)
    {
        string helper=Environment.GetEnvironmentVariable("REBORN_HELPER_EXE") ??
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..",
                "RunnerReborn.PlacementHelper","bin","Release","net10.0-windows","win-x64",
                "RunnerReborn.PlacementHelper.exe"));
        Assert.True(File.Exists(helper),"Build the self-contained Release helper before running this suite.");
        var directory=Directory.CreateTempSubdirectory("reborn helper smoke ");
        try
        {
            string script=Path.Combine(directory.FullName,"owned capture.cmd");
            string output=Path.Combine(directory.FullName,"result.txt");
            File.WriteAllText(script,"@echo off\r\nsetlocal DisableDelayedExpansion\r\n"+
                "set \"REBORN_HELPER_CAPTURE=%~1\"\r\n> \"%~dp0result.txt\" set REBORN_HELPER_CAPTURE\r\n");
            var expansion=CommandArguments.FormatBatch("{0}",new[]{value});
            var request=new HelperLaunchRequest("",script,expansion.Arguments,directory.FullName,false,true,expansion.Environment);
            var info=new ProcessStartInfo(helper){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=directory.FullName};
            foreach(var arg in request.ToArguments()) info.ArgumentList.Add(arg);
            using var process=Process.Start(info) ?? throw new InvalidOperationException("Helper could not start.");
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
                Assert.Equal(0,process.ExitCode);
                // The helper deliberately does not wait for its launched app.
                // Wait for the owned batch to finish writing instead.
                while(true)
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    try
                    {
                        if(File.Exists(output))
                        {
                            string actual=File.ReadAllText(output);
                            if(actual.EndsWith("\r\n",StringComparison.Ordinal) || actual.EndsWith("\n",StringComparison.Ordinal))
                            {
                                Assert.Equal("REBORN_HELPER_CAPTURE="+value,actual.TrimEnd('\r','\n'));
                                break;
                            }
                        }
                    }
                    catch(IOException) { /* writer has not closed the file yet */ }
                    await Task.Delay(50,timeout.Token);
                }
            }
            finally
            {
                // Unexpected UI/error dialog must not leave the test blocked.
                if(!process.HasExited)
                {
                    process.Kill(entireProcessTree:true);
                    process.WaitForExit(5000);
                }
            }
        }
        finally {directory.Delete(true);}
    }

    // Exercise the real entry point inside the instrumented helper assembly.
    // The existing release EXE tests still independently verify the packaged
    // binary. No runas/UAC or placement; the only child is our own batch file.
    [Fact]
    public async Task InstrumentedEntryPointLaunchesOwnedBatchAndReturnsSuccess()
    {
        var directory=Directory.CreateTempSubdirectory("reborn instrumented entry ");
        try
        {
            string script=Path.Combine(directory.FullName,"owned capture.cmd");
            string output=Path.Combine(directory.FullName,"result.txt");
            const string value="instrumented entry point";
            File.WriteAllText(script,"@echo off\r\nsetlocal DisableDelayedExpansion\r\n"+
                "set \"REBORN_HELPER_CAPTURE=%~1\"\r\n> \"%~dp0result.txt\" set REBORN_HELPER_CAPTURE\r\n");
            var expansion=CommandArguments.FormatBatch("{0}",new[]{value});
            var request=new HelperLaunchRequest("",script,expansion.Arguments,directory.FullName,false,true,expansion.Environment);
            // Validate the request before calling Main, whose real native
            // error notification could otherwise open an interactive dialog.
            var args=request.ToArguments();
            var parsed=HelperLaunchRequest.Parse(args,File.Exists);
            Assert.Equal(script,parsed.Executable);
            Assert.Equal("",parsed.Monitor);
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            Assert.Equal(0,await Task.Run(()=>global::Program.Main(args)).WaitAsync(timeout.Token));
            while(true)
            {
                timeout.Token.ThrowIfCancellationRequested();
                try
                {
                    if(File.Exists(output))
                    {
                        string actual=File.ReadAllText(output);
                        if(actual.EndsWith("\n",StringComparison.Ordinal))
                        {
                            Assert.Equal("REBORN_HELPER_CAPTURE="+value,actual.TrimEnd('\r','\n'));
                            break;
                        }
                    }
                }
                catch(IOException) { /* owned writer has not closed the file */ }
                await Task.Delay(50,timeout.Token);
            }
        }
        finally {directory.Delete(true);}
    }
}
