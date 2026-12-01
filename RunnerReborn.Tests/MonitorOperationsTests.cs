using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class MonitorOperationsTests
{
    private static IntPtr H(int n)=>new(n);
    private static Rect R(int l,int t,int r,int b)=>new(){Left=l,Top=t,Right=r,Bottom=b};
    private static string TerminalAlias=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","wt.exe");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void MissingDisplayIdentifierDoesNotEnumerate(string? device)
    {
        Assert.Equal(IntPtr.Zero,FindMonitorCore(device,_=>throw new InvalidOperationException("No enumeration"),
            (IntPtr h,out MonitorInfo info)=>throw new InvalidOperationException("No read"),_=>throw new InvalidOperationException("No ID")));
    }

    [Theory]
    [InlineData(@"\\.\display2",true)]
    [InlineData("stable-2",true)]
    [InlineData("missing",false)]
    public void LookupAcceptsLegacyDeviceNameOrStableIdAndSkipsUnreadableMonitors(string device,bool found)
    {
        var reads=new List<IntPtr>();
        var ids=new List<string>();
        var handle=FindMonitorCore(device,callback=>
        {
            for(int i=1;i<=3;i++)if(!callback(H(i)))return false;
            return true;
        },(IntPtr h,out MonitorInfo info)=>
        {
            reads.Add(h);
            info=new MonitorInfo{Device=@"\\.\DISPLAY"+h.ToInt32()};
            return h!=H(1);
        },name=>{ids.Add(name);return "stable-"+name[^1];});
        Assert.Equal(found?H(2):IntPtr.Zero,handle);
        Assert.Equal(found?new[]{H(1),H(2)}:new[]{H(1),H(2),H(3)},reads);
        if(device.StartsWith(@"\\",StringComparison.Ordinal))Assert.Empty(ids);
        else Assert.Equal(found?1:2,ids.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolutionUsesPrimaryOnlyWhenNoMatch(bool missing)
    {
        int fallback=0;
        var result=ResolveMonitorCore("fixture",device=>
        {
            Assert.Equal("fixture",device);
            return missing?IntPtr.Zero:H(4);
        },()=>{fallback++;return H(9);});
        Assert.Equal(missing?H(9):H(4),result);
        Assert.Equal(missing?1:0,fallback);
    }

    [Theory]
    [InlineData("zero",false)]
    [InlineData("read-failure",false)]
    [InlineData("bounds-width",false)]
    [InlineData("bounds-height",false)]
    [InlineData("work-width",false)]
    [InlineData("work-height",false)]
    [InlineData("valid",true)]
    public void MonitorInfoRequiresNativeSuccessAndPositiveGeometry(string mode,bool expected)
    {
        int reads=0;
        bool result=TryInfoCore(mode=="zero"?IntPtr.Zero:H(1),out var info,
            (IntPtr h,ref MonitorInfo m)=>
            {
                reads++;
                Assert.Equal(H(1),h);
                Assert.Equal(Marshal.SizeOf<MonitorInfo>(),m.Size);
                Assert.Equal("",m.Device);
                m.Device="fixture";
                m.Bounds=R(-100,-100,mode=="bounds-width"?-100:100,mode=="bounds-height"?-100:100);
                m.Work=R(-90,-90,mode=="work-width"?-90:90,mode=="work-height"?-90:90);
                return mode!="read-failure";
            });
        Assert.Equal(expected,result);
        Assert.Equal(mode=="zero"?0:1,reads);
        if(expected)Assert.Equal("fixture",info.Device);
    }

    [Theory]
    [InlineData(false,null)]
    [InlineData(true,"")]
    [InlineData(true," ")]
    [InlineData(true,"stable-id")]
    public void DeviceMetadataUsesInterfaceIdOrOriginalDeviceName(bool success,string? id)
    {
        const string device=@"\\.\DISPLAY1";
        bool Read(string name,uint index,ref DisplayDevice entry,uint flags)
        {
            Assert.Equal(device,name);
            Assert.Equal(0u,index);
            Assert.Equal(1u,flags);
            Assert.Equal(Marshal.SizeOf<DisplayDevice>(),entry.Size);
            Assert.Equal("",entry.Name);
            Assert.Equal("",entry.Id);
            entry.Id=id!;
            entry.Description="Fixture description";
            return success;
        }
        Assert.Equal(success&&!string.IsNullOrWhiteSpace(id)?id:device,DisplayIdCore(device,Read));
        Assert.Equal(success?"Fixture description":null,DisplayDescriptionCore(device,Read));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonTerminalOrAbsentTargetDoesNotInspectDisplay(bool noTarget)
    {
        Assert.Equal("-w new",PrepareArgumentsCore(noTarget?TerminalAlias:@"C:\fixture\app.exe","-w new",
            noTarget?null:new Target("display",IntPtr.Zero),
            _=>throw new InvalidOperationException("No resolve"),
            (IntPtr h,out MonitorInfo info)=>throw new InvalidOperationException("No read"),
            _=>throw new InvalidOperationException("No DPI change")));
    }

    [Theory]
    [InlineData("new",true)]
    [InlineData("new",false)]
    [InlineData("0",true)]
    public void TerminalHintUsesTargetWorkAreaAndRestoresDpi(string window,bool valid)
    {
        var dpi=new List<IntPtr>();
        string args="-w "+window;
        string result=PrepareArgumentsCore(TerminalAlias,args,new Target("fixture",IntPtr.Zero),
            id=>{Assert.Equal("fixture",id);return H(5);},
            (IntPtr h,out MonitorInfo info)=>
            {
                Assert.Equal(H(5),h);
                info=new MonitorInfo{Work=R(-1280,32,0,1024)};
                return valid;
            },context=>{dpi.Add(context);return H(8);});
        Assert.Equal(valid&&window=="new"?"--pos=-1264,48 "+args:args,result);
        Assert.Equal(new[]{H(-4),H(8)},dpi);
    }

    [Fact] public void TerminalHintFailureRestoresDpiBeforePropagating()
    {
        var dpi=new List<IntPtr>();
        Assert.Throws<InvalidOperationException>(()=>PrepareArgumentsCore(TerminalAlias,"-w new",new Target("fixture",IntPtr.Zero),
            _=>throw new InvalidOperationException("fixture"),(IntPtr h,out MonitorInfo info)=>throw new InvalidOperationException("No read"),
            context=>{dpi.Add(context);return H(8);}));
        Assert.Equal(new[]{H(-4),H(8)},dpi);
    }
}
