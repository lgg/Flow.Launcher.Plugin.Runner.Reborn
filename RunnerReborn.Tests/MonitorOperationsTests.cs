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

    [Theory]
    [InlineData(0,0,1920,1080,16,16,true,false)]
    [InlineData(0,0,1920,1080,16,16,true,true)]
    [InlineData(-1920,-1080,0,0,-1904,-1064,true,false)]
    [InlineData(-1920,-1080,0,0,-1904,-1064,true,true)]
    [InlineData(100,200,101,201,100,200,true,false)]
    [InlineData(100,200,101,201,100,200,true,true)]
    [InlineData(-100,-200,-90,-190,-91,-191,true,false)]
    [InlineData(-100,-200,-90,-190,-91,-191,true,true)]
    [InlineData(2147483640,2147483640,2147483647,2147483647,2147483646,2147483646,true,false)]
    [InlineData(2147483640,2147483640,2147483647,2147483647,2147483646,2147483646,true,true)]
    [InlineData(-2147483648,-2147483648,-2147483620,-2147483620,-2147483632,-2147483632,true,false)]
    [InlineData(-2147483648,-2147483648,-2147483620,-2147483620,-2147483632,-2147483632,true,true)]
    [InlineData(0,0,0,100,0,0,false,false)]
    [InlineData(0,0,0,100,0,0,false,true)]
    [InlineData(0,0,100,0,0,0,false,false)]
    [InlineData(0,0,100,0,0,0,false,true)]
    [InlineData(10,20,9,21,0,0,false,false)]
    [InlineData(10,20,9,21,0,0,false,true)]
    [InlineData(10,20,11,19,0,0,false,false)]
    [InlineData(10,20,11,19,0,0,false,true)]
    public void TerminalHintStaysWithinValidWorkAreaWithoutIntegerOverflow(int left,int top,int right,int bottom,int x,int y,bool valid,bool dpiAvailable)
    {
        var dpi=new List<IntPtr>();
        int reads=0;
        const string args="-w new new-tab";
        string actual=PrepareArgumentsCore(TerminalAlias,args,new Target("fixture",IntPtr.Zero),
            _=>H(5),(IntPtr h,out MonitorInfo info)=>
            {
                reads++;
                info=new MonitorInfo{Work=R(left,top,right,bottom)};
                return true;
            },context=>{dpi.Add(context);return dpiAvailable?H(8):IntPtr.Zero;});
        string expected=valid?"--pos="+x.ToString(System.Globalization.CultureInfo.InvariantCulture)+","+
            y.ToString(System.Globalization.CultureInfo.InvariantCulture)+" "+args:args;
        Assert.Equal(expected,actual);
        Assert.Equal(1,reads);
        Assert.Equal(dpiAvailable?new[]{H(-4),H(8)}:new[]{H(-4)},dpi);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnresolvedTerminalTargetNeverReachesMonitorInfoReader(bool dpiAvailable)
    {
        var dpi=new List<IntPtr>();
        const string args="-w new";
        Assert.Equal(args,PrepareArgumentsCore(TerminalAlias,args,new Target("fixture",IntPtr.Zero),
            _=>IntPtr.Zero,(IntPtr h,out MonitorInfo info)=>throw new InvalidOperationException("No monitor handle"),
            context=>{dpi.Add(context);return dpiAvailable?H(8):IntPtr.Zero;}));
        Assert.Equal(dpiAvailable?new[]{H(-4),H(8)}:new[]{H(-4)},dpi);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("display\0invalid")]
    public void MalformedSavedIdentifierDoesNotEnumerateNativeMonitors(string? id)
        => Assert.Equal(IntPtr.Zero,FindMonitorCore(id,_=>throw new InvalidOperationException("No enumeration"),
            (IntPtr handle,out MonitorInfo info)=>throw new InvalidOperationException("No info"),_=>throw new InvalidOperationException("No identifier")));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("bad\0device")]
    public void MonitorLookupSkipsZeroHandleAndMalformedDeviceWithoutCallingIdentifier(string? malformed)
    {
        var reads=new List<IntPtr>();
        var ids=new List<string>();
        var result=FindMonitorCore("stable",callback=>
        {
            foreach(var handle in new[]{IntPtr.Zero,H(1),H(2)})
                if(!callback(handle))return false;
            return true;
        },(IntPtr handle,out MonitorInfo info)=>
        {
            reads.Add(handle);
            info=new MonitorInfo{Device=handle==H(1)?malformed!:"fixture"};
            return true;
        },device=>{ids.Add(device);return "stable";});
        Assert.Equal(H(2),result);
        Assert.Equal(new[]{H(1),H(2)},reads);
        Assert.Equal("fixture",Assert.Single(ids));
    }

    [Theory]
    [InlineData("stable\0invalid")]
    [InlineData("\0")]
    public void InvalidNativeDisplayInterfaceIdUsesLegacyDeviceName(string id)
    {
        const string device=@"\\.\DISPLAY1";
        Assert.Equal(device,DisplayIdCore(device,(string name,uint index,ref DisplayDevice entry,uint flags)=>
        {
            entry.Id=id;return true;
        }));
    }


    [Fact]
    public async System.Threading.Tasks.Task NativeMoveAndConfirmationRejectInvalidIdentityWithoutWindowSideEffects()
    {
        var operations=new PlacementOperations();
        var invalid=new Window(IntPtr.Zero,0,0,null);
        Assert.Equal((0,0L),operations.Root(null));
        Assert.False(operations.Move(invalid,"fixture"));
        Assert.False(await operations.Confirm(invalid,"fixture",System.Threading.CancellationToken.None));
    }

    [Fact]
    public void NativeTerminalHintPreservesExplicitPositionEvenIfDisplayIsMissing()
    {
        // Only monitor queries are allowed; no Terminal launch or window move.
        var start=new System.Diagnostics.ProcessStartInfo(TerminalAlias,"--pos 12,34 new-tab");
        var snapshot=new LaunchSnapshot(new Target("reborn-missing-display",IntPtr.Zero),new Dictionary<IntPtr,Window>(),IntPtr.Zero);
        Assert.False(ApplyNativePositionHint(start,snapshot));
        Assert.Equal("--pos 12,34 new-tab",start.Arguments);
    }

    [Fact]
    public void DisplayChoiceRetainsStableIdAndLabel()
    {
        var display=new DisplayChoice("stable-id","Fixture display");
        Assert.Equal("stable-id",display.Id);
        Assert.Equal("Fixture display",display.Label);
        Assert.Equal(display,new DisplayChoice("stable-id","Fixture display"));
    }

    [Fact]
    public void NativeProcessRootAdapterReturnsCurrentProcessIdentity()
    {
        using var current=System.Diagnostics.Process.GetCurrentProcess();
        var root=new PlacementOperations().Root(current);
        Assert.Equal(current.Id,root.Pid);
        Assert.True(root.Started>0);
        Assert.Equal(Started(current),root.Started);
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("shell:Downloads")]
    [InlineData("mailto:fixture@example.com")]
    public void ProtocolsAreNeverIdentifiedAsWindowsTerminalAlias(string protocol)
    {
        Assert.Null(TerminalAliasFamily(protocol));
        Assert.False(IsTerminalAlias(protocol));
        Assert.Equal(protocol,PlacementKey(protocol));
    }

    [Fact]
    public void NativeHintFailureWithoutDiagnosticDoesNotChangeLaunchArguments()
    {
        var start=new System.Diagnostics.ProcessStartInfo(TerminalAlias,"new-tab");
        var snapshot=new LaunchSnapshot(new Target("fixture",IntPtr.Zero),new Dictionary<IntPtr,Window>(),IntPtr.Zero);
        Assert.False(ApplyNativePositionHint(start,snapshot,prepare:(_,_,_)=>throw new InvalidOperationException("fixture")));
        Assert.Equal("new-tab",start.Arguments);
    }

    [Theory]
    [InlineData(false,false,"-w new",false)]
    [InlineData(false,true,"-w new",true)]
    [InlineData(false,true,"--unknown",true)]
    [InlineData(true,false,"-w existing",false)]
    [InlineData(true,true,"-w new",false)]
    [InlineData(true,true,"--window=-1",false)]
    [InlineData(true,true,"--window=-2147483649",false)]
    [InlineData(true,true,"--unknown",false)]
    [InlineData(true,true,"-w existing",true)]
    [InlineData(true,true,"-w 0",true)]
    [InlineData(true,true,"new-tab pwsh -w new",true)]
    [InlineData(true,true,"",true)]
    public void SharedMoveExistingPolicyRequiresOptInAndRespectsTerminalNewWindowIntent(
        bool terminal,bool requested,string arguments,bool expected)
    {
        string path=terminal?TerminalAlias:@"C:\fixture\wt.exe";
        Assert.Equal(expected,AllowsExistingWindowMove(path,arguments,requested));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("relative")]
    [InlineData(@"C:profile")]
    [InlineData(@"\profile")]
    [InlineData("C:\\bad\0profile")]
    [InlineData("https://example.com")]
    public void MissingOrMalformedProfileCannotSupplyTrustedTerminalIdentity(string? root)
    {
        Assert.Null(TerminalAliasFamilyCore(@"C:\Microsoft\WindowsApps\wt.exe",()=>root));
        Assert.Null(TerminalAliasFamilyCore(@"Microsoft\WindowsApps\wt.exe",()=>root));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(@"Microsoft\WindowsApps\wt.exe")]
    [InlineData(@"C:wt.exe")]
    [InlineData("C:\\bad\0wt.exe")]
    [InlineData("https://example.com/wt.exe")]
    public void InvalidTerminalTargetDoesNotReadProfile(string path)
        => Assert.Null(TerminalAliasFamilyCore(path,
            ()=>throw new InvalidOperationException("No profile lookup for invalid target")));

    [Theory]
    [InlineData("argument")]
    [InlineData("io")]
    [InlineData("denied")]
    [InlineData("unsupported")]
    [InlineData("security")]
    public void UnavailableProfileCannotTurnOptionalTerminalRecognitionIntoLaunchFailure(string failure)
        => Assert.Null(TerminalAliasFamilyCore(@"C:\profile\Microsoft\WindowsApps\wt.exe",()=>throw (failure switch
        {
            "argument"=>new ArgumentException("fixture"),
            "io"=>new IOException("fixture"),
            "denied"=>new UnauthorizedAccessException("fixture"),
            "unsupported"=>new NotSupportedException("fixture"),
            _=>(Exception)new System.Security.SecurityException("fixture")
        })));

    [Theory]
    [InlineData(@"C:\profile\Microsoft\WindowsApps\wt.exe","terminal-package")]
    [InlineData(@"C:\PROFILE\Microsoft\WindowsApps\Microsoft.WindowsTerminal_8wekyb3d8bbwe\WT.EXE","terminal-stable")]
    [InlineData(@"\\?\C:\profile\Microsoft\WindowsApps\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\wt.exe","terminal-preview")]
    [InlineData(@"C:\elsewhere\Microsoft\WindowsApps\wt.exe",null)]
    public void TrustedTerminalAliasRequiresExactAbsoluteProfileLocation(string path,string? expected)
        => Assert.Equal(expected,TerminalAliasFamilyCore(path,()=>@"C:\profile"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("display\0suffix")]
    public void MonitorInfoRejectsMalformedIdentifierEvenWithValidGeometry(string? device)
    {
        Assert.False(TryInfoCore(H(1),out _,
            (IntPtr handle,ref MonitorInfo info)=>
            {
                info.Device=device!;
                info.Bounds=R(0,0,100,100);
                info.Work=R(0,0,100,90);
                return true;
            }));
    }

    [Fact]
    public void InvalidNativeMonitorSentinelCannotReachInfoLookupOrMatchSavedIdentifier()
    {
        Assert.False(TryInfoCore(H(-1),out _,
            (IntPtr h,ref MonitorInfo info)=>throw new InvalidOperationException("No native sentinel query")));
        Assert.Equal(H(2),FindMonitorCore("fixture",callback=>
        {
            Assert.True(callback(H(-1)));
            Assert.False(callback(H(2)));
            return false;
        },(IntPtr h,out MonitorInfo info)=>
        {
            Assert.Equal(H(2),h);
            info=new MonitorInfo{Device="fixture"};
            return true;
        },_=>throw new InvalidOperationException("Exact legacy device matched")));
    }

    [Theory]
    [InlineData(-1,9,9,1)]
    [InlineData(-1,-1,0,1)]
    [InlineData(-1,0,0,1)]
    [InlineData(0,-1,0,1)]
    [InlineData(7,-1,7,0)]
    public void InvalidNativeMonitorSentinelCannotBeReturnedAsResolvedDisplay(int found,int primary,int expected,int calls)
    {
        int fallbacks=0;
        Assert.Equal(H(expected),ResolveMonitorCore("fixture",_=>H(found),()=>{fallbacks++;return H(primary);}));
        Assert.Equal(calls,fallbacks);
    }
}
