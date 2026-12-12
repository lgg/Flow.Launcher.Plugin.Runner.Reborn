using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn;
using Xunit;

namespace RunnerReborn.Tests;

public class ExplorerDiscoveryTests
{
    // Public fixture types are required by the production C# dynamic binder,
    // which is invoked from another assembly.
    public sealed class Shell
    {
        private readonly object? _windows;
        public Shell(object? windows)=>_windows=windows;
        public object? Windows()=>_windows;
    }

    public sealed class Windows
    {
        private readonly object?[] _items;
        public Windows(params object?[] items)=>_items=items;
        public int Count=>_items.Length;
        public object? Item(int index)
        {
            if (_items[index] is Exception e) throw e;
            return _items[index];
        }
    }

    public sealed class Entry
    {
        public object? FullName {get;init;}=@"C:\Windows\explorer.exe";
        public object? LocationURL {get;init;}="file:///C:/fixture";
        public object? HWND {get;init;}=42L;
    }

    private static List<string> Values(IReadOnlyDictionary<IntPtr,string> paths)=>paths.Values.ToList();

    [Fact] public void OnlyRealFileLocationsFromExplorerAreCollectedAndHandlesDeduplicated()
    {
        var entries=new Windows(
            null,
            new Entry{FullName=@"C:\Windows\other.exe"},
            new Entry{LocationURL="https://example.com"},
            new Entry{LocationURL="shell:Downloads"},
            new Entry{LocationURL="file:///C:/first%20folder",HWND=42},
            new Entry{LocationURL="file:///C:/second",HWND=42},
            new Entry{FullName=@"C:\Windows\EXPLORER.EXE",LocationURL="file://server/share/folder",HWND=43});
        var result=ExplorerPathsService.DiscoverPaths(()=>new Shell(entries),paths=>
        {
            Assert.Equal(2,paths.Count);
            Assert.Equal(@"C:\first folder",paths[new IntPtr(42)]);
            Assert.Equal(@"\\server\share\folder",paths[new IntPtr(43)]);
            return Values(paths);
        });
        Assert.Equal(2,result.Count);
    }

    [Fact] public void MalformedComEntriesDoNotDiscardOtherWindows()
    {
        var entries=new Windows(
            new COMException("fixture"),
            new object(),
            new Entry{FullName=123},
            new Entry{HWND="not a number"},
            new Entry{HWND="999999999999999999999999999999999"},
            new Entry{LocationURL="file:///C:/good",HWND=80});
        Assert.Equal(new[]{@"C:\good"},ExplorerPathsService.DiscoverPaths(()=>new Shell(entries),Values));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void MissingOrUnavailableComObjectsReturnNoPaths(int mode)
    {
        object? Create()=>mode switch
        {
            0=>null,
            1=>new Shell(null),
            2=>new object(),
            _=>throw new COMException("fixture shell unavailable")
        };
        Assert.Empty(ExplorerPathsService.DiscoverPaths(Create,_=>throw new InvalidOperationException("No paths to rank")));
    }

    [Fact] public void NativeOrderSkipsUnknownAndInvisibleHandlesAndPrefersVisiblePaths()
    {
        var paths=new Dictionary<IntPtr,string>
        {
            [new(1)]=@"C:\minimized",
            [new(2)]=@"C:\front",
            [new(3)]=@"C:\hidden",
            [new(4)]=@"C:\behind"
        };
        var result=ExplorerPathsService.OrderPaths(paths,callback=>
        {
            foreach(int h in new[]{1,99,2,3,4}) Assert.True(callback(new IntPtr(h)));
            return true;
        },h=>h!=new IntPtr(3),h=>h==new IntPtr(1));
        Assert.Equal(new[]{@"C:\front",@"C:\behind",@"C:\minimized"},result);
    }

    [Fact] public void IncompleteNativeEnumerationDoesNotGuessZOrder()
    {
        var paths=new Dictionary<IntPtr,string>{[new(1)]=@"C:\fixture"};
        Assert.Empty(ExplorerPathsService.OrderPaths(paths,callback=>{callback(new IntPtr(1));return false;},_=>true,_=>false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscoveryReturnsFirstPathOrNullForEmptyCollection(bool empty)
    {
        var coordinator=new ExplorerPathsService.DiscoveryCoordinator();
        ApartmentState? observed=null;
        int calls=0;
        var result=await coordinator.GetAsync(()=>
        {
            calls++;
            observed=Thread.CurrentThread.GetApartmentState();
            return empty?new List<string>():new List<string>{@"C:\first",@"C:\second"};
        },TimeSpan.FromSeconds(5));
        Assert.Equal(empty?null:@"C:\first",result);
        Assert.Equal(1,calls);
        Assert.Equal(ApartmentState.STA,observed);
    }

    [Fact] public async Task DiscoveryFailureAndThreadStartFailureReturnNull()
    {
        var coordinator=new ExplorerPathsService.DiscoveryCoordinator();
        Assert.Null(await coordinator.GetAsync(()=>throw new COMException("fixture"),TimeSpan.FromSeconds(5)));
        Assert.Null(await coordinator.GetAsync(()=>throw new InvalidOperationException("must not execute"),
            TimeSpan.FromSeconds(5),_=>throw new InvalidOperationException("thread start fixture")));
        Assert.Equal(@"C:\retry",await coordinator.GetAsync(()=>new(){@"C:\retry"},TimeSpan.FromSeconds(5)));
    }

    [Fact] public async Task StalledDiscoveryGetsOneBoundedReplacement()
    {
        long now=0;
        var coordinator=new ExplorerPathsService.DiscoveryCoordinator(()=>now);
        using var release=new ManualResetEventSlim();
        using var entered=new CountdownEvent(2);
        List<string> Block()
        {
            entered.Signal();
            if(!release.Wait(TimeSpan.FromSeconds(5)))throw new TimeoutException();
            return new(){@"C:\old"};
        }
        try
        {
            Assert.Null(await coordinator.GetAsync(Block,TimeSpan.FromMilliseconds(20)));
            now+=ExplorerPathsService.DiscoveryCoordinator.RecoveryDelayMs;
            Assert.Null(await coordinator.GetAsync(Block,TimeSpan.FromMilliseconds(20)));
            Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
            now+=ExplorerPathsService.DiscoveryCoordinator.RecoveryDelayMs;
            Assert.Null(await coordinator.GetAsync(()=>throw new InvalidOperationException("third worker must not start"),TimeSpan.FromMilliseconds(20)));
        }
        finally {release.Set();}
    }

    [Fact] public async Task StalledDiscoveryCanRecoverWithFreshResult()
    {
        long now=0;
        var coordinator=new ExplorerPathsService.DiscoveryCoordinator(()=>now);
        using var release=new ManualResetEventSlim();
        try
        {
            Assert.Null(await coordinator.GetAsync(()=>{release.Wait(TimeSpan.FromSeconds(5));return new(){@"C:\old"};},TimeSpan.FromMilliseconds(20)));
            now+=ExplorerPathsService.DiscoveryCoordinator.RecoveryDelayMs;
            Assert.Equal(@"C:\fresh",await coordinator.GetAsync(()=>new(){@"C:\fresh"},TimeSpan.FromSeconds(2)));
        }
        finally {release.Set();}
    }

    [Fact] public async Task TimedOutCallerDoesNotStartConcurrentComDiscovery()
    {
        using var entered=new ManualResetEventSlim();
        using var release=new ManualResetEventSlim();
        var coordinator=new ExplorerPathsService.DiscoveryCoordinator();
        int calls=0;
        List<string> Discover()
        {
            Interlocked.Increment(ref calls);
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            return new(){@"C:\shared"};
        }
        try
        {
            var first=coordinator.GetAsync(Discover,TimeSpan.FromMilliseconds(50));
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            Assert.Null(await first);
            var second=coordinator.GetAsync(Discover,TimeSpan.FromSeconds(5));
            release.Set();
            Assert.Equal(@"C:\shared",await second);
            Assert.Equal(1,calls);
            Assert.Equal(@"C:\fresh",await coordinator.GetAsync(()=>new(){@"C:\fresh"},TimeSpan.FromSeconds(5)));
        }
        finally {release.Set();}
    }

    [Theory]
    [InlineData("zero",false,0,0)]
    [InlineData("hidden",false,1,0)]
    [InlineData("cloaked",false,1,1)]
    [InlineData("dwm-failed",true,1,1)]
    [InlineData("visible",true,1,1)]
    public void ExplorerWindowEligibilityShortCircuitsNativeQueries(string mode,bool expected,int visibilityCalls,int cloakCalls)
    {
        int visible=0,cloak=0;
        var hwnd=mode=="zero"?IntPtr.Zero:new IntPtr(42);
        Assert.Equal(expected,ExplorerPathsService.IsEligibleExplorerWindowCore(hwnd,
            h=>{Assert.Equal(hwnd,h);visible++;return mode!="hidden";},
            h=>{Assert.Equal(hwnd,h);cloak++;return (mode=="dwm-failed"?-1:0,mode=="cloaked"||mode=="dwm-failed"?1:0);}));
        Assert.Equal(visibilityCalls,visible);
        Assert.Equal(cloakCalls,cloak);
    }

    [Fact] public void InvalidZeroHandlesNeverEnterNativeRanking()
    {
        var entries=new Windows(new Entry{HWND=0},new Entry{HWND=null},new Entry{HWND=42});
        var result=ExplorerPathsService.DiscoverPaths(()=>new Shell(entries),paths=>
        {
            Assert.Equal(new IntPtr(42),Assert.Single(paths).Key);
            return Values(paths);
        });
        Assert.Equal(new[]{@"C:\fixture"},result);
    }

    [Fact] public void EveryAcquiredComObjectIsReleasedBeforeNativeRanking()
    {
        var good=new Entry{HWND=42};
        var nonExplorer=new Entry{FullName=@"C:\fixture\other.exe"};
        var malformed=new object();
        var windows=new Windows(good,nonExplorer,malformed,null,new COMException("fixture"));
        var shell=new Shell(windows);
        var released=new List<object?>();
        var result=ExplorerPathsService.DiscoverPaths(()=>shell,paths=>
        {
            Assert.Equal(new object?[]{good,nonExplorer,malformed,null,null,windows,shell},released);
            return Values(paths);
        },released.Add);
        Assert.Equal(new[]{@"C:\fixture"},result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EarlyComFailureStillReleasesOuterObjects(bool collectionMissing)
    {
        var shell=collectionMissing?(object)new Shell(null):new object();
        var released=new List<object?>();
        Assert.Empty(ExplorerPathsService.DiscoverPaths(()=>shell,
            _=>throw new InvalidOperationException("No valid paths"),released.Add));
        Assert.Equal(new object?[]{null,shell},released);
    }

    [Fact] public void AllIneligibleOrUnobservedPathsProduceNoResultEvenWithCompleteEnumeration()
    {
        var paths=new Dictionary<IntPtr,string>{[new(1)]=@"C:\fixture",[new(2)]=@"C:\other"};
        int calls=0;
        Assert.Empty(ExplorerPathsService.OrderPaths(paths,callback=>
        {
            Assert.True(callback(new IntPtr(1)));
            Assert.True(callback(new IntPtr(99)));
            return true;
        },h=>{calls++;Assert.Equal(new IntPtr(1),h);return false;},
            _=>throw new InvalidOperationException("Ineligible window must not be ranked")));
        Assert.Equal(1,calls);
    }

    [Fact] public void NativeRankingDeduplicatesVisibleAndMinimizedVersionsOfSamePath()
    {
        var paths=new Dictionary<IntPtr,string>{[new(1)]=@"C:\folder",[new(2)]=@"C:\other",[new(3)]=@"c:\FOLDER"};
        var result=ExplorerPathsService.OrderPaths(paths,callback=>
        {
            foreach(int h in new[]{1,2,3})Assert.True(callback(new IntPtr(h)));
            return true;
        },_=>true,h=>h==new IntPtr(1));
        Assert.Equal(new[]{@"C:\other",@"c:\FOLDER"},result);
    }

    [Theory]
    [InlineData("file:///C:/bad%00folder")]
    [InlineData("file:///C:/%00")]
    [InlineData("file://server/share/bad%00folder")]
    public void MalformedDecodedForegroundPathCannotHideValidExplorerWindow(string malformed)
    {
        var entries=new Windows(new Entry{LocationURL=malformed,HWND=42},
            new Entry{LocationURL="file:///C:/valid",HWND=43});
        var result=ExplorerPathsService.DiscoverPaths(()=>new Shell(entries),paths=>
        {
            Assert.Equal(new IntPtr(43),Assert.Single(paths).Key);
            return Values(paths);
        });
        Assert.Equal(new[]{@"C:\valid"},result);
    }

    [Fact] public void LiteralPercentZeroZeroExplorerLocationIsDecodedOnlyOnce()
    {
        var entries=new Windows(new Entry{LocationURL="file:///C:/literal%2500folder"});
        Assert.Equal(new[]{@"C:\literal%00folder"},ExplorerPathsService.DiscoverPaths(()=>new Shell(entries),Values));
    }

    public sealed class FaultyEntry
    {
        private readonly Exception _failure;
        private readonly string _stage;
        public FaultyEntry(Exception failure,string stage){_failure=failure;_stage=stage;}
        public object FullName=>_stage=="fullname"?throw _failure:@"C:\Windows\explorer.exe";
        public object LocationURL=>_stage=="location"?throw _failure:"file:///C:/bad";
        public object HWND=>_stage=="hwnd"?throw _failure:42L;
    }

    [Theory]
    [InlineData("com","item")]
    [InlineData("com","fullname")]
    [InlineData("com","location")]
    [InlineData("com","hwnd")]
    [InlineData("binder","item")]
    [InlineData("binder","fullname")]
    [InlineData("binder","location")]
    [InlineData("binder","hwnd")]
    [InlineData("cast","item")]
    [InlineData("cast","fullname")]
    [InlineData("cast","location")]
    [InlineData("cast","hwnd")]
    [InlineData("format","item")]
    [InlineData("format","fullname")]
    [InlineData("format","location")]
    [InlineData("format","hwnd")]
    [InlineData("overflow","item")]
    [InlineData("overflow","fullname")]
    [InlineData("overflow","location")]
    [InlineData("overflow","hwnd")]
    [InlineData("argument","item")]
    [InlineData("argument","fullname")]
    [InlineData("argument","location")]
    [InlineData("argument","hwnd")]
    [InlineData("invalid-operation","item")]
    [InlineData("invalid-operation","fullname")]
    [InlineData("invalid-operation","location")]
    [InlineData("invalid-operation","hwnd")]
    public void ExpectedEntryAccessFailureDoesNotMaskOtherExplorerWindows(string kind,string stage)
    {
        Exception failure=kind switch
        {
            "com"=>new COMException("fixture"),
            "binder"=>new Microsoft.CSharp.RuntimeBinder.RuntimeBinderException("fixture"),
            "cast"=>new InvalidCastException("fixture"),
            "format"=>new FormatException("fixture"),
            "overflow"=>new OverflowException("fixture"),
            "argument"=>new ArgumentException("fixture"),
            _=>new InvalidOperationException("fixture")
        };
        var first=new Entry{LocationURL="file:///C:/first",HWND=41};
        var last=new Entry{LocationURL="file:///C:/last",HWND=43};
        object bad=stage=="item"?failure:new FaultyEntry(failure,stage);
        var collection=new Windows(first,bad,last);
        var shell=new Shell(collection);
        var released=new List<object?>();
        var paths=ExplorerPathsService.DiscoverPaths(()=>shell,values=>
        {
            Assert.Equal(new[]{new IntPtr(41),new IntPtr(43)},values.Keys);
            Assert.Equal(new object?[]{first,stage=="item"?null:bad,last,collection,shell},released);
            return Values(values);
        },released.Add);
        Assert.Equal(new[]{@"C:\first",@"C:\last"},paths);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(10)]
    public async Task ConcurrentWaitingCallersShareOneDiscoveryWithoutLosingTheirResult(int count)
    {
        var coordinator=new ExplorerPathsService.DiscoveryCoordinator();
        using var entered=new ManualResetEventSlim();
        using var release=new ManualResetEventSlim();
        int calls=0;
        List<string> Discover()
        {
            Interlocked.Increment(ref calls);
            entered.Set();
            if(!release.Wait(TimeSpan.FromSeconds(10)))throw new TimeoutException("fixture");
            return new(){@"C:\shared"};
        }
        try
        {
            var first=coordinator.GetAsync(Discover,TimeSpan.FromSeconds(5));
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            var waiters=Enumerable.Range(0,count-1).Select(_=>
                coordinator.GetAsync(Discover,TimeSpan.FromSeconds(5))).Prepend(first).ToArray();
            Assert.Equal(1,Volatile.Read(ref calls));
            release.Set();
            Assert.All(await Task.WhenAll(waiters),result=>Assert.Equal(@"C:\shared",result));
            Assert.Equal(1,Volatile.Read(ref calls));
            Assert.Equal(@"C:\fresh",await coordinator.GetAsync(()=>new(){@"C:\fresh"},TimeSpan.FromSeconds(5)));
        }
        finally {release.Set();}
    }

    public sealed class MalformedCollection
    {
        private readonly object? _count;
        public MalformedCollection(object? count)=>_count=count;
        public object? Count => _count is Exception ex ? throw ex : _count;
        public int Reads {get;private set;}
        public object Item(int index)
        {
            Reads++;
            throw new InvalidOperationException("Invalid count must not access entries");
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("text")]
    [InlineData("negative")]
    [InlineData("oversized")]
    [InlineData("overflow")]
    [InlineData("com")]
    [InlineData("binder")]
    [InlineData("cast")]
    [InlineData("format")]
    [InlineData("argument")]
    [InlineData("operation")]
    public void MalformedCollectionCountNeverRanksEntriesAndReleasesObjects(string kind)
    {
        object? value=kind switch
        {
            "null"=>null,
            "text"=>"invalid",
            "negative"=>-1,
            "oversized"=>10001,
            "overflow"=>new OverflowException("fixture"),
            "com"=>new COMException("fixture"),
            "binder"=>new Microsoft.CSharp.RuntimeBinder.RuntimeBinderException("fixture"),
            "cast"=>new InvalidCastException("fixture"),
            "format"=>new FormatException("fixture"),
            "argument"=>new ArgumentException("fixture"),
            _=>new InvalidOperationException("fixture")
        };
        var collection=new MalformedCollection(value);
        var shell=new Shell(collection);
        var released=new List<object?>();
        Assert.Empty(ExplorerPathsService.DiscoverPaths(()=>shell,
            _=>throw new InvalidOperationException("No valid paths"),released.Add));
        Assert.Equal(new object?[]{collection,shell},released);
        Assert.Equal(0,collection.Reads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedNativeHandlesCannotChangeTheirOriginalRanking(bool minimized)
    {
        var paths=new Dictionary<IntPtr,string>
        {
            [IntPtr.Zero]=@"C:\invalid",
            [new(1)]=@"C:\first",
            [new(2)]=@"C:\second"
        };
        var calls=new List<IntPtr>();
        var ordered=ExplorerPathsService.OrderPaths(paths,callback=>
        {
            foreach(int h in new[]{0,1,2,1,0,2})Assert.True(callback(new IntPtr(h)));
            return true;
        },h=>{Assert.NotEqual(IntPtr.Zero,h);return true;},h=>
        {
            calls.Add(h);
            return h==new IntPtr(1) && minimized;
        });
        Assert.Equal(new[]{new IntPtr(1),new IntPtr(2)},calls);
        Assert.Equal(minimized?new[]{@"C:\second",@"C:\first"}:new[]{@"C:\first",@"C:\second"},ordered);
    }


    [Fact]
    public async Task NativeExplorerDiscoveryReturnsOnlyUsableAbsolutePathOrNoResult()
    {
        // Read-only native COM smoke: the hosted desktop may have no Explorer
        // windows, and the production coordinator deliberately times out.
        var path=await ExplorerPathsService.GetForemostPathAsync().WaitAsync(TimeSpan.FromSeconds(10));
        if (path!=null)
        {
            Assert.True(Path.IsPathFullyQualified(path));
            Assert.DoesNotContain('\0',path);
        }
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void ShellActivationChecksRegistrationAndDoesNotInventMissingInstance(bool registered,bool instance)
    {
        object sentinel=new();
        int activations=0;
        var shell=ExplorerPathsService.CreateShellCore(name=>
        {
            Assert.Equal("Shell.Application",name);
            return registered?typeof(object):null;
        },type=>
        {
            activations++;
            Assert.Equal(typeof(object),type);
            return instance?sentinel:null;
        });
        Assert.Equal(registered?1:0,activations);
        Assert.Same(registered&&instance?sentinel:null,shell);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("managed")]
    [InlineData("com")]
    [InlineData("disconnected")]
    [InlineData("com-error")]
    [InlineData("invalid")]
    public void AutomationCleanupOnlyReleasesComObjectsAndToleratesDisconnect(string mode)
    {
        object? value=mode=="null"?null:new object();
        int checks=0,releases=0;
        ExplorerPathsService.ReleaseCore(value,v=>
        {
            checks++;
            Assert.Same(value,v);
            return mode!="managed";
        },v=>
        {
            releases++;
            Assert.Same(value,v);
            if(mode=="disconnected")throw new InvalidComObjectException("fixture");
            if(mode=="com-error")throw new COMException("fixture");
            if(mode=="invalid")throw new ArgumentException("fixture");
        });
        Assert.Equal(mode=="null"?0:1,checks);
        Assert.Equal(mode is "null" or "managed"?0:1,releases);
    }

    [Theory]
    [InlineData("boolean")]
    [InlineData("floating")]
    [InlineData("decimal")]
    [InlineData("numeric-text")]
    [InlineData("invalid-sentinel")]
    [InlineData("overflow")]
    [InlineData("object")]
    public void MalformedAutomationHandleCannotAliasAnActualWindow(string kind)
    {
        object raw=kind switch
        {
            "boolean"=>true,
            "floating"=>42.1d,
            "decimal"=>42m,
            "numeric-text"=>"42",
            "invalid-sentinel"=>-1L,
            "overflow"=>ulong.MaxValue,
            _=>new object()
        };
        var malformed=new Entry{LocationURL="file:///C:/bad",HWND=raw};
        var valid=new Entry{LocationURL="file:///C:/good",HWND=42};
        var result=ExplorerPathsService.DiscoverPaths(()=>new Shell(new Windows(malformed,valid)),paths=>
        {
            Assert.Equal(new IntPtr(42),Assert.Single(paths).Key);
            return Values(paths);
        });
        Assert.Equal(new[]{@"C:\good"},result);
    }

    [Theory]
    [InlineData("int")]
    [InlineData("uint")]
    [InlineData("long")]
    [InlineData("ulong")]
    [InlineData("short")]
    [InlineData("ushort")]
    public void IntegralAutomationHandlesPreserveExactIdentity(string kind)
    {
        object raw=kind switch
        {
            "int"=>(object)42,
            "uint"=>42u,
            "long"=>42L,
            "ulong"=>42UL,
            "short"=>(short)42,
            _=>(ushort)42
        };
        var result=ExplorerPathsService.DiscoverPaths(
            ()=>new Shell(new Windows(new Entry{HWND=raw})),paths=>
            {
                Assert.Equal(new IntPtr(42),Assert.Single(paths).Key);
                return Values(paths);
            });
        Assert.Equal(new[]{@"C:\fixture"},result);
    }

    [Theory]
    [InlineData("fullname",null)]
    [InlineData("fullname","")]
    [InlineData("fullname"," ")]
    [InlineData("fullname","C:\\bad\0\\explorer.exe")]
    [InlineData("location",null)]
    [InlineData("location","")]
    [InlineData("location"," ")]
    [InlineData("location","file:///C:/bad\0folder")]
    public void MalformedAutomationTextCannotSuppressValidWindowWithSameHandle(string field,string? value)
    {
        var malformed=field=="fullname"?new Entry{FullName=value}:new Entry{LocationURL=value};
        var valid=new Entry{LocationURL="file:///C:/valid",HWND=42L};
        var result=ExplorerPathsService.DiscoverPaths(()=>new Shell(new Windows(malformed,valid)),Values);
        Assert.Equal(new[]{@"C:\valid"},result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidNativeExplorerHandleNeverReachesVisibilityOrZOrderChecks(int value)
    {
        var handle=new IntPtr(value);
        Assert.False(ExplorerPathsService.IsEligibleExplorerWindowCore(handle,
            _=>throw new InvalidOperationException("No visibility read for invalid handle"),
            _=>throw new InvalidOperationException("No cloak read for invalid handle")));
        var paths=new Dictionary<IntPtr,string>{{handle,@"C:\invalid"}};
        Assert.Empty(ExplorerPathsService.OrderPaths(paths,callback=>
        {
            Assert.True(callback(handle));return true;
        },_=>throw new InvalidOperationException("No eligibility read for invalid handle"),
          _=>throw new InvalidOperationException("No minimization read for invalid handle")));
    }
}
