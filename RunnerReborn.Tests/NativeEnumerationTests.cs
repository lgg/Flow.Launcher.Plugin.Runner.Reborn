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
            (IntPtr h,out MonitorInfo info)=>{info=new MonitorInfo{Device="fixture",Bounds=R(0,0,100,100)};return true;},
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
        Assert.Equal(baseline?new[]{1,2,3,4,5,6,7,8}:new[]{1},windows.Select(w=>w.Handle.ToInt32()));
        Assert.Equal(new uint[]{10,50,60},identityCalls);
        Assert.Equal("package",windows[0].PackageFamily);
        if(baseline)
        {
            Assert.Equal(0,windows.Single(w=>w.Handle==H(3)).Pid);
            Assert.Equal(0,windows.Single(w=>w.Handle==H(4)).Pid);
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

    [Theory]
    [InlineData("zero-handle",false)]
    [InlineData("zero-handle",true)]
    [InlineData("duplicate-handle",false)]
    [InlineData("duplicate-handle",true)]
    [InlineData("zero-pid",false)]
    [InlineData("zero-pid",true)]
    [InlineData("oversized-pid",false)]
    [InlineData("oversized-pid",true)]
    [InlineData("negative-start",false)]
    [InlineData("negative-start",true)]
    [InlineData("zero-start",false)]
    [InlineData("zero-start",true)]
    public void MalformedOrRepeatedNativeObservationCannotCreateFalseCandidate(string mode,bool baseline)
    {
        int first=mode=="zero-handle"?0:1;
        int reads=0,identities=0,classes=0;
        var windows=SnapshotCore(baseline,callback=>Enumerate(callback,first,first,2),_=>true,
            (IntPtr handle,out uint pid)=>
            {
                reads++;
                pid=handle==H(2)?42u:mode=="zero-pid"?0u:mode=="oversized-pid"?uint.MaxValue:41u;
                return 1;
            },pid=>
            {
                identities++;
                return (pid==41 && mode=="negative-start"?-1L:pid==41 && mode=="zero-start"?0L:100L,@"C:\fixture.exe",null);
            },_=>{classes++;return "Main";});
        bool firstValid=mode=="duplicate-handle" || baseline && mode!="zero-handle";
        Assert.Equal(firstValid?new[]{1,2}:new[]{2},windows.Select(w=>w.Handle.ToInt32()));
        Assert.Equal(mode=="zero-handle"?1:2,reads);
        Assert.Equal(mode is "zero-handle" or "zero-pid" or "oversized-pid"?1:2,identities);
        Assert.Equal(mode=="duplicate-handle" || baseline && (mode=="negative-start" || mode=="zero-start")?2:1,classes);
        if(firstValid && mode!="duplicate-handle")Assert.Equal(0L,windows[0].Started);
    }

    [Fact]
    public void ZeroHandleIsRejectedBeforeNativeIdentityLookups()
    {
        var candidate=new Window(IntPtr.Zero,42,100,@"C:\fixture.exe","Main");
        Assert.False(StillSameWindowCore(candidate,
            _=>throw new InvalidOperationException("No movability lookup"),
            (IntPtr h,out uint pid)=>throw new InvalidOperationException("No PID lookup"),
            _=>throw new InvalidOperationException("No process lookup"),
            _=>throw new InvalidOperationException("No class lookup")));
    }

#if !HELPER_TESTS
    [Theory]
    [InlineData("zero")]
    [InlineData("null-device")]
    [InlineData("blank-device")]
    [InlineData("nul-device")]
    [InlineData("invalid-width")]
    [InlineData("invalid-height")]
    public void InvalidDisplayObservationRejectsIncompleteListWithoutFormattingInvalidMetadata(string mode)
    {
        var dpi=new List<IntPtr>();
        int reads=0,descriptions=0,ids=0;
        Assert.Throws<InvalidOperationException>(()=>EnumerateDisplays(c=>Enumerate(c,1,mode=="zero"?0:2),
            (IntPtr h,out MonitorInfo info)=>
            {
                reads++;
                info=new MonitorInfo{Device=h==H(1)?"fixture":mode=="null-device"?null!:
                    mode=="blank-device"?" ":mode=="nul-device"?"bad\0device":"second",
                    Bounds=h==H(1)?R(0,0,100,100):R(0,0,mode=="invalid-width"?0:100,mode=="invalid-height"?0:100)};
                return true;
            },device=>{descriptions++;Assert.Equal("fixture",device);return null;},
            device=>{ids++;return device;},context=>{dpi.Add(context);return H(55);}));
        Assert.Equal(mode=="zero"?1:2,reads);
        Assert.Equal(1,descriptions);Assert.Equal(1,ids);
        Assert.Equal(new[]{H(-4),H(55)},dpi);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("bad\0id")]
    [InlineData("stable")]
    public void DisplayEnumerationDeduplicatesHandlesAndFormatsWideGeometryWithoutOverflow(string? id)
    {
        int reads=0;
        var result=EnumerateDisplays(c=>Enumerate(c,1,1),
            (IntPtr h,out MonitorInfo info)=>
            {
                reads++;
                info=new MonitorInfo{Device=@"\\.\DISPLAY1",
                    Bounds=R(int.MinValue,-20,int.MaxValue,20),Flags=1};
                return true;
            },_=>null,_=>id!,_=>IntPtr.Zero);
        var display=Assert.Single(result);
        Assert.Equal(1,reads);
        Assert.Equal(id=="stable"?id:@"\\.\DISPLAY1",display.Id);
        Assert.Contains("4294967295 × 40",display.Label);
    }
#endif


    [Theory]
    [InlineData("argument",false)]
    [InlineData("invalid",false)]
    [InlineData("win32",false)]
    [InlineData("argument",true)]
    [InlineData("invalid",true)]
    [InlineData("win32",true)]
    [InlineData("partial",false)]
    [InlineData("partial",true)]
    public void ExpectedNativePidReadFailureRetainsOnlyUnknownBaselineHandle(string kind,bool baseline)
    {
        int identities=0;
        var windows=SnapshotCore(baseline,c=>Enumerate(c,1,2),_=>true,
            (IntPtr h,out uint pid)=>
            {
                pid=kind=="partial"?41u:0u;
                if(h==H(1))throw kind switch
                {
                    "argument"=>new ArgumentException("fixture"),
                    "invalid"=>new InvalidOperationException("fixture"),
                    _=>new Win32Exception(5)
                };
                pid=42;return 1;
            },pid=>{identities++;Assert.Equal(42u,pid);return (100L,@"C:\fixture.exe",null);},_=>"Main");
        Assert.Equal(baseline?new[]{1,2}:new[]{2},windows.Select(w=>w.Handle.ToInt32()));
        Assert.Equal(1,identities);
        if(baseline)
        {
            Assert.Equal(0,windows[0].Pid);
            Assert.Equal(0L,windows[0].Started);
            Assert.Null(windows[0].Path);
            Assert.False(HasValidWindowIdentity(windows[0]));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidClassTextCannotSupplyPositiveWindowIdentity(bool baseline)
    {
        var windows=SnapshotCore(baseline,c=>Enumerate(c,1,2),_=>true,
            (IntPtr h,out uint pid)=>{pid=42;return 1;},
            _=>(100L,@"C:\fixture.exe",null),h=>h==H(1)?"Main\0truncated":"Main");
        Assert.Equal(baseline?new[]{1,2}:new[]{2},windows.Select(w=>w.Handle.ToInt32()));
        if(baseline)
        {
            Assert.Null(windows[0].ClassName);
            Assert.False(HasValidWindowIdentity(windows[0]));
        }
        Assert.True(HasValidWindowIdentity(windows[^1]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidSentinelWindowHandleNeverReachesNativeAdapters(bool baseline)
    {
        Assert.Empty(SnapshotCore(baseline,c=>Enumerate(c,-1),
            _=>throw new InvalidOperationException("No movability lookup"),
            (IntPtr h,out uint pid)=>throw new InvalidOperationException("No PID lookup"),
            _=>throw new InvalidOperationException("No process lookup"),_=>throw new InvalidOperationException("No class lookup")));
        Assert.False(HasValidWindowIdentity(new Window(H(-1),42,100,@"C:\fixture.exe","Main")));
        Assert.False(IsMovableCore(H(-1),_=>throw new InvalidOperationException("No visibility lookup"),
            _=>throw new InvalidOperationException("No owner lookup"),
            _=>throw new InvalidOperationException("No style lookup"),
            (IntPtr h,out Rect rect)=>throw new InvalidOperationException("No rect lookup"),
            _=>throw new InvalidOperationException("No cloak lookup")));
    }
}
