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

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("plain")]
    [InlineData("two words")]
    [InlineData("one\ttwo")]
    [InlineData("one\u00a0two")]
    [InlineData("one\n two")]
    [InlineData("don't")]
    [InlineData("\"")]
    [InlineData("\"\"")]
    [InlineData("a\"b")]
    [InlineData("\\")]
    [InlineData("\\\\")]
    [InlineData("\\\"")]
    [InlineData("\\\\\"")]
    [InlineData("C:\\folder\\")]
    [InlineData("C:\\folder with spaces\\")]
    [InlineData("C:\\folder with spaces\\\\")]
    [InlineData("工具 😀")]
    [InlineData("\uE0000\uE001")]
    [InlineData("https://example.com/a%20b?key=value&x=1")]
    public void PositionalAndAdjacentSubstitutionsPreserveNativeArgumentBoundaries(string value)
    {
        var expected=new[]{value,"prefix:"+value+":suffix","end"};
        string args=CommandArguments.Format("{0} prefix:{0}:suffix end",new[]{value});
        var pointer=CommandLineToArgvW("fixture.exe "+args,out int count);
        Assert.NotEqual(IntPtr.Zero,pointer);
        try
        {
            var actual=Enumerable.Range(1,count-1)
                .Select(index=>Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer,index*IntPtr.Size))).ToArray();
            Assert.Equal(expected,actual);
            Assert.Equal(expected,CommandArguments.ParseNative(args));
        }
        finally {LocalFree(pointer);}
    }

    [Theory]
    [InlineData("{0,-4}","x","x   ")]
    [InlineData("{0,4}","x","   x")]
    [InlineData("{0,1}","long","long")]
    [InlineData("\"{0,4}\"","x","   x")]
    [InlineData("{0:ignored}","x","x")]
    [InlineData("{0,4:ignored}","x","   x")]
    public void AlignedStringFormattingPreservesNativeArgument(string template,string value,string expected)
    {
        string args=CommandArguments.Format(template,new[]{value});
        var pointer=CommandLineToArgvW("fixture.exe "+args,out int count);
        Assert.NotEqual(IntPtr.Zero,pointer);
        try
        {
            Assert.Equal(2,count);
            Assert.Equal(expected,Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer,IntPtr.Size)));
        }
        finally {LocalFree(pointer);}
    }
}
