using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class NativeEnumerationTests
{
    private static IntPtr H(int value)=>new(value);
    private static Rect R(int l,int t,int r,int b)=>new(){Left=l,Top=t,Right=r,Bottom=b};
    private static bool Enumerate(Func<IntPtr,bool> callback,params int[] handles)
    {
        foreach (int h in handles) if(!callback(H(h))) return false;
        return true;
    }

#if !HELPER_TESTS
    [Fact] public void DisplayEnumerationSortsLabelsAndIncludesStableIdsResolutionAndPrimaryFlag()
    {
        var dpi=new List<IntPtr>();
        bool Info(IntPtr handle,out MonitorInfo info)
        {
            info=new MonitorInfo
            {
                Device=handle==H(1)?@"\\.\DISPLAY2":@"\\.\DISPLAY1",
                Bounds=handle==H(1)?R(-1280,0,0,1024):R(0,0,1920,1080),
                Flags=handle==H(1)?0u:1u
            };
            return true;
        }
        var result=EnumerateDisplays(c=>Enumerate(c,1,2),Info,
            device=>device.EndsWith("1")?"Fixture monitor":null,
            device=>"stable:"+device,context=>{dpi.Add(context);return H(55);});
        Assert.Collection(result,
            d=>{Assert.Equal(@"stable:\\.\DISPLAY1",d.Id);Assert.Equal("DISPLAY1 — Fixture monitor · 1920 × 1080 (Primary)",d.Label);},
            d=>{Assert.Equal(@"stable:\\.\DISPLAY2",d.Id);Assert.Equal("DISPLAY2 · 1280 × 1024",d.Label);});
        Assert.Equal(new[]{H(-4),H(55)},dpi);
    }

    [Theory]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public void PartialDisplayEnumerationIsRejectedAndDpiRestored(bool nativeFails,bool detailsFail)
    {
        var dpi=new List<IntPtr>();
        bool Info(IntPtr handle,out MonitorInfo info)
        {
            info=new MonitorInfo{Device="fixture",Bounds=R(0,0,100,100)};
            return !detailsFail || handle!=H(2);
        }
        Assert.Throws<InvalidOperationException>(()=>EnumerateDisplays(c=>
        {
            Enumerate(c,1,2);
            return !nativeFails;
        },Info,_=>null,x=>x,context=>{dpi.Add(context);return H(55);}));
        Assert.Equal(new[]{H(-4),H(55)},dpi);
    }

    [Fact] public void EmptySuccessfulEnumerationAndUnavailableDpiContextAreAllowed()
    {
        var dpi=new List<IntPtr>();
        Assert.Empty(EnumerateDisplays(_=>true,(IntPtr h,out MonitorInfo info)=>
        {
            info=default;
            throw new InvalidOperationException("No monitor should be read");
        },_=>null,x=>x,context=>{dpi.Add(context);return IntPtr.Zero;}));
        Assert.Equal(new[]{H(-4)},dpi);
    }

    [Fact] public void DisplayDescriptionFailureStillRestoresDpi()
    {
        var dpi=new List<IntPtr>();
        Assert.Throws<InvalidOperationException>(()=>EnumerateDisplays(c=>Enumerate(c,1),
            (IntPtr h,out MonitorInfo info)=>{info=new MonitorInfo{Device="fixture"};return true;},
            _=>throw new InvalidOperationException("fixture"),x=>x,context=>{dpi.Add(context);return H(55);}));
        Assert.Equal(new[]{H(-4),H(55)},dpi);
    }

#endif
    [Theory]
    [InlineData("zero",false)]
    [InlineData("hidden",false)]
    [InlineData("owned",false)]
    [InlineData("style-error",false)]
    [InlineData("tool",false)]
    [InlineData("noactivate",false)]
    [InlineData("rect-failure",false)]
    [InlineData("zero-width",false)]
    [InlineData("zero-height",false)]
    [InlineData("cloaked",false)]
    [InlineData("dwm-failure",true)]
    [InlineData("normal",true)]
    public void MovabilityChecksAllNativePreconditions(string mode,bool expected)
    {
        int cloakReads=0;
        bool result=IsMovableCore(mode=="zero"?IntPtr.Zero:H(1),_=>mode!="hidden",
            _=>mode=="owned"?H(2):IntPtr.Zero,
            _=>(mode=="tool"?0x80:mode=="noactivate"?0x08000000:0,mode=="style-error"?5:0),
            (IntPtr h,out Rect rect)=>
            {
                rect=R(0,0,mode=="zero-width"?0:100,mode=="zero-height"?0:100);
                return mode!="rect-failure";
            },_=>{cloakReads++;return(mode=="dwm-failure"?-1:0,mode is "cloaked" or "dwm-failure"?1:0);});
        Assert.Equal(expected,result);
        Assert.Equal(mode is "cloaked" or "dwm-failure" or "normal"?1:0,cloakReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SnapshotFiltersLiveWindowsButRetainsBaselineAndCachesProcessIdentity(bool baseline)
    {
        var identityCalls=new List<uint>();
        var windows=SnapshotCore(baseline,c=>Enumerate(c,1,2,3,4,5,6,7,8),
            h=>h!=H(2),
            (IntPtr h,out uint pid)=>
            {
                pid=h==H(4)?0u:h==H(5)?50u:h==H(6)?60u:10u;
                return h==H(3)?0u:1u;
            },
            pid=>
            {
                identityCalls.Add(pid);
                return pid==50?(0,null,null):pid==60?throw new Win32Exception(5):(100L,@"C:\fixture.exe","package");
            },
            h=>h==H(7)?null:h==H(8)?"": "Main");
        Assert.Equal(baseline?new[]{1,2,5,6,7,8}:new[]{1},windows.Select(w=>w.Handle.ToInt32()));
        Assert.Equal(new uint[]{10,50,60},identityCalls);
        Assert.Equal("package",windows[0].PackageFamily);
        if(baseline)
        {
            Assert.Equal(0,windows.Single(w=>w.Handle==H(5)).Started);
            Assert.Null(windows.Single(w=>w.Handle==H(6)).Path);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedTopLevelEnumerationNeverReturnsPartialSnapshot(bool baseline)
    {
        Assert.Throws<InvalidOperationException>(()=>SnapshotCore(baseline,c=>{c(H(1));return false;},_=>true,
            (IntPtr h,out uint pid)=>{pid=1;return 1;},_=>(100,@"C:\fixture.exe",null),_=>"Main"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClassLookupExceptionKeepsOnlyBaselineHandle(bool baseline)
    {
        var windows=SnapshotCore(baseline,c=>Enumerate(c,1),_=>true,
            (IntPtr h,out uint pid)=>{pid=1;return 1;},_=>(100,@"C:\fixture.exe",null),_=>throw new ArgumentException("fixture"));
        if(baseline)
        {
            var window=Assert.Single(windows);
            Assert.Equal(H(1),window.Handle);
            Assert.Equal(0,window.Started);
        }
        else Assert.Empty(windows);
    }
}
