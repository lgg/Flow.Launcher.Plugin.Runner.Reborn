using System;
using System.Linq;
using System.Runtime.InteropServices;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace RunnerReborn.Tests;

public class NativeArgumentsTests
{
    [Fact] public void GeneratedWindowsCommandLineAgreesWithNativeArgv()
    {
        var expected=new[]{"two words",@"C:\folder\","a\"b","", "don't"};
        var commandLine="fixture.exe "+CommandArguments.Format("{*}",expected);
        var pointer=CommandLineToArgvW(commandLine,out int count);
        Assert.NotEqual(IntPtr.Zero,pointer);
        try
        {
            var actual=Enumerable.Range(1,count-1)
                .Select(i=>Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer,i*IntPtr.Size))).ToArray();
            Assert.Equal(expected,actual);
        }
        finally { LocalFree(pointer); }
    }

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine,out int argc);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr pointer);
    [Fact] public void AdjacentDynamicPartsMatchNativeArgv()
    {
        string arguments=CommandArguments.Format("{0}{1} \"prefix \"{2}",new[]{"a b","c d",@"C:\folder with spaces\"});
        var pointer=CommandLineToArgvW("fixture.exe "+arguments,out int count);
        Assert.NotEqual(IntPtr.Zero,pointer);
        try
        {
            var actual=Enumerable.Range(1,count-1)
                .Select(i=>Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer,i*IntPtr.Size))).ToArray();
            Assert.Equal(new[]{"a bc d",@"prefix C:\folder with spaces\"},actual);
        }
        finally { LocalFree(pointer); }
    }
    [Fact] public void MissingQuotedPathSegmentAgreesWithNativeArgv()
    {
        var pointer=CommandLineToArgvW("fixture.exe "+CommandArguments.Format("\"C:\\{0}\" --next",null),out int count);
        Assert.NotEqual(IntPtr.Zero,pointer);
        try
        {
            var actual=Enumerable.Range(1,count-1)
                .Select(i=>Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer,i*IntPtr.Size))).ToArray();
            Assert.Equal(new[]{@"C:\","--next"},actual);
        }
        finally { LocalFree(pointer); }
    }
}
