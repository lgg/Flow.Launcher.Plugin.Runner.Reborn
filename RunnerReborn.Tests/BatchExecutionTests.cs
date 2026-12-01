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

    // Exercise ordering, wildcard composition, sparse/missing placeholders,
    // explicit empty arguments and shell quoting using a test-owned script.
    [Theory]
    [InlineData("wildcard")]
    [InlineData("sparse")]
    [InlineData("repeated")]
    [InlineData("optional")]
    [InlineData("quoted")]
    [InlineData("quoted-wildcard")]
    [InlineData("literal-percent")]
    [InlineData("empty")]
    public async Task ComposedBatchArgumentsSurviveActualCmdParsing(string mode)
    {
        var (template,terms,expected)=mode switch
        {
            "wildcard"=>("{*}",new[]{"one","two words","a&b"},new[]{"one","two words","a&b"}),
            "sparse"=>("{2} {0} {1}",new[]{"first","second","third"},new[]{"third","first","second"}),
            "repeated"=>("{0} {1} {0}",new[]{"a,b","c=d"},new[]{"a,b","c=d","a,b"}),
            "optional"=>("{0} {3} {1} {2}",new[]{"one","two","three"},new[]{"one","two","three"}),
            "quoted"=>("\"prefix {0}\" {1} {2}",new[]{"a&b","x;y","tail"},new[]{"prefix a&b","x;y","tail"}),
            "quoted-wildcard"=>("\"{*}\" sentinel tail",new[]{"a&b","two words"},new[]{"a&b two words","sentinel","tail"}),
            "literal-percent"=>("{0} {1} {2}",new[]{"%TEMP%","a!b","x^y"},new[]{"%TEMP%","a!b","x^y"}),
            _=>("{0} {1} {2}",new[]{"","middle","tail"},new[]{"__EMPTY__","middle","tail"})
        };
        var directory=Directory.CreateTempSubdirectory("reborn composed batch ");
        try
        {
            string path=Path.Combine(directory.FullName,"capture.cmd");
            File.WriteAllText(path,"@echo off\r\nsetlocal DisableDelayedExpansion\r\n"+
                "set \"REBORN_COMPOSE_FIRST=%~1\"\r\nset \"REBORN_COMPOSE_SECOND=%~2\"\r\nset \"REBORN_COMPOSE_THIRD=%~3\"\r\n"+
                "if not defined REBORN_COMPOSE_FIRST set \"REBORN_COMPOSE_FIRST=__EMPTY__\"\r\n"+
                "if not defined REBORN_COMPOSE_SECOND set \"REBORN_COMPOSE_SECOND=__EMPTY__\"\r\n"+
                "if not defined REBORN_COMPOSE_THIRD set \"REBORN_COMPOSE_THIRD=__EMPTY__\"\r\n"+
                "set REBORN_COMPOSE_FIRST\r\nset REBORN_COMPOSE_SECOND\r\nset REBORN_COMPOSE_THIRD\r\n");
            var expansion=CommandArguments.FormatBatch(template,terms);
            var info=LaunchOptions.Build(path,expansion.Arguments,directory.FullName,false,true,expansion.Environment);
            foreach(var key in System.Linq.Enumerable.ToArray(info.Environment.Keys))
                if(key.StartsWith("REBORN_COMPOSE_",StringComparison.OrdinalIgnoreCase))info.Environment.Remove(key);
            info.RedirectStandardOutput=true;
            info.RedirectStandardError=true;
            using var process=Process.Start(info) ?? throw new InvalidOperationException("Could not launch owned fixture.");
            var stdout=process.StandardOutput.ReadToEndAsync();
            var stderr=process.StandardError.ReadToEndAsync();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await process.WaitForExitAsync(timeout.Token); }
            finally
            {
                if(!process.HasExited)
                {
                    process.Kill(entireProcessTree:true);
                    process.WaitForExit(5000);
                }
            }
            Assert.Equal(0,process.ExitCode);
            Assert.Equal(new[]{"REBORN_COMPOSE_FIRST="+expected[0],"REBORN_COMPOSE_SECOND="+expected[1],"REBORN_COMPOSE_THIRD="+expected[2]},
                (await stdout).Trim().Split(new[]{"\r\n","\n"},StringSplitOptions.None));
            Assert.Equal("",(await stderr).Trim());
        }
        finally {directory.Delete(true);}
    }
}
