using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Xunit;

namespace RunnerReborn.Tests;

public class RegistryResolutionTests
{
    private static readonly (RegistryHive,RegistryView)[] Order=
    {
        (RegistryHive.CurrentUser,RegistryView.Registry64),
        (RegistryHive.CurrentUser,RegistryView.Registry32),
        (RegistryHive.LocalMachine,RegistryView.Registry64),
        (RegistryHive.LocalMachine,RegistryView.Registry32)
    };

    [Theory]
    [InlineData("tool")]
    [InlineData("tool.exe")]
    [InlineData("tool.EXE")]
    public void AppPathsLookupAcceptsExecutableNamesAndStopsAtFirstValidEntry(string name)
    {
        var calls=new List<(RegistryHive,RegistryView)>();
        const string file=@"C:\fixture\%LITERAL%\tool.exe";
        var result=ExecutablePathResolver.FindRegisteredAppCore(name,false,(hive,view,key)=>
        {
            Assert.Equal("tool.exe",key,ignoreCase:true);
            calls.Add((hive,view));
            return "\""+file+"\"";
        },p=>p==file,_=>false,p=>p);
        Assert.Equal(file,result);
        Assert.Equal(Order.Take(1),calls);
    }

    [Theory]
    [InlineData("tool.bat")]
    [InlineData("tool.cmd")]
    [InlineData("tool.com")]
    [InlineData("tool.lnk")]
    public void NonExecutableExtensionsDoNotProbeAppPaths(string name)
        => Assert.Null(ExecutablePathResolver.FindRegisteredAppCore(name,false,
            (_,_,_)=>throw new InvalidOperationException("No registry lookup"),
            _=>throw new InvalidOperationException("No file probe"),_=>false,p=>p));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RegistryHiveAndViewPriorityIsStable(int winner)
    {
        var calls=new List<(RegistryHive,RegistryView)>();
        const string file=@"C:\fixture\tool.exe";
        var result=ExecutablePathResolver.FindRegisteredAppCore("tool",false,(hive,view,key)=>
        {
            calls.Add((hive,view));
            return calls.Count-1==winner?file:null;
        },p=>p==file,_=>false,p=>p);
        Assert.Equal(winner==4?null:file,result);
        Assert.Equal(Order.Take(Math.Min(winner+1,4)),calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative.exe")]
    [InlineData(@"C:relative.exe")]
    [InlineData(@"\relative.exe")]
    [InlineData("https://example.com/tool.exe")]
    public void InvalidRegistrationCannotMaskLaterValidRegistration(string? invalid)
    {
        int calls=0;
        const string good=@"C:\fixture\tool.exe";
        Assert.Equal(good,ExecutablePathResolver.FindRegisteredAppCore("tool",false,
            (_,_,_)=>++calls==1?invalid:good,p=>p==good,p=>{Assert.Equal(good,p);return false;},p=>p));
        Assert.Equal(2,calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemoteRegistrationIsOnlyProbedWhenAllowed(bool remote)
    {
        const string network=@"\\server\share\tool.exe",local=@"C:\fixture\tool.exe";
        int calls=0;
        var probes=new List<string>();
        Assert.Equal(remote?network:local,ExecutablePathResolver.FindRegisteredAppCore("tool",remote,
            (_,_,_)=>++calls==1?network:local,p=>{probes.Add(p);return true;},p=>p==network,p=>p));
        Assert.Equal(remote?1:2,calls);
        Assert.Equal(remote?network:local,Assert.Single(probes));
    }

    [Theory]
    [InlineData("security")]
    [InlineData("denied")]
    [InlineData("io")]
    [InlineData("argument")]
    [InlineData("unsupported")]
    public void FailedRegistryViewDoesNotAbortRemainingSearch(string kind)
    {
        int calls=0;
        const string file=@"C:\fixture\tool.exe";
        Exception Failure()=>kind switch
        {
            "security"=>new SecurityException(),
            "denied"=>new UnauthorizedAccessException(),
            "io"=>new IOException(),
            "argument"=>new ArgumentException(),
            _=>new NotSupportedException()
        };
        Assert.Equal(file,ExecutablePathResolver.FindRegisteredAppCore("tool",false,
            (_,_,_)=>++calls==1?throw Failure():file,_=>true,_=>false,p=>p));
        Assert.Equal(2,calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingFileOrCanonicalizationFailureContinuesToNextView(bool canonicalizationFailure)
    {
        const string first=@"C:\missing\tool.exe",second=@"C:\fixture\tool.exe";
        int calls=0;
        Assert.Equal(second,ExecutablePathResolver.FindRegisteredAppCore("tool",false,
            (_,_,_)=>++calls==1?first:second,p=>canonicalizationFailure || p==second,_=>false,
            p=>p==first?throw new IOException("fixture"):p));
        Assert.Equal(2,calls);
    }

    [Theory]
    [InlineData("C:\\fixture\\bad\0tool.exe",false)]
    [InlineData("C:\\fixture\\bad\0tool.exe",true)]
    [InlineData("\"C:\\fixture\\bad\0tool.exe\"",false)]
    [InlineData("\"C:\\fixture\\bad\0tool.exe\"",true)]
    [InlineData("\\\\server\\share\\bad\0tool.exe",false)]
    [InlineData("\\\\server\\share\\bad\0tool.exe",true)]
    public void EmbeddedNulRegistryValueNeverReachesNativeProbeAndCannotMaskValidEntry(string malformed,bool allowRemote)
    {
        const string good=@"C:\fixture\good.exe";
        int reads=0;
        var files=new List<string>();
        var drives=new List<string>();
        var canonicalized=new List<string>();
        var result=ExecutablePathResolver.FindRegisteredAppCore("tool",allowRemote,
            (_,_,_)=>++reads==1?malformed:good,
            p=>{files.Add(p);return true;},
            p=>{drives.Add(p);return false;},
            p=>{canonicalized.Add(p);return p;});
        Assert.Equal(good,result);
        Assert.Equal(2,reads);
        Assert.Equal(good,Assert.Single(files));
        Assert.Equal(good,Assert.Single(canonicalized));
        if(allowRemote)Assert.Empty(drives);
        else Assert.Equal(good,Assert.Single(drives));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative.exe")]
    [InlineData(@"C:relative.exe")]
    [InlineData("C:\\bad\0tool.exe")]
    [InlineData(@"\\server\share\tool.exe")]
    public void InvalidCanonicalRegistrationCannotMaskNextView(string invalid)
    {
        const string first=@"C:\first\tool.exe",good=@"C:\good\tool.exe";
        int calls=0;
        var result=ExecutablePathResolver.FindRegisteredAppCore("tool",false,
            (_,_,_)=>++calls==1?first:good,_=>true,
            p=>p.StartsWith(@"\\",StringComparison.Ordinal),p=>p==first?invalid:p);
        Assert.Equal(good,result);
        Assert.Equal(2,calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("bad\0name.exe")]
    [InlineData(@"sub\tool.exe")]
    [InlineData("sub/tool.exe")]
    [InlineData(@"C:tool.exe")]
    [InlineData("file:tool.exe")]
    [InlineData("tool?.exe")]
    [InlineData("tool*.exe")]
    [InlineData("tool|.exe")]
    [InlineData("tool\".exe")]
    public void AppPathsLookupRejectsNonBareNamesBeforeRegistryAccess(string name)
        => Assert.Null(ExecutablePathResolver.FindRegisteredAppCore(name,false,
            (_,_,_)=>throw new InvalidOperationException("No registry lookup"),
            _=>throw new InvalidOperationException("No file probe"),
            _=>throw new InvalidOperationException("No drive query"),
            _=>throw new InvalidOperationException("No normalization")));
}
