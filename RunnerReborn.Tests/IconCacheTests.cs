using System;
using System.IO;
using System.Collections.Generic;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class IconCacheTests
{
    [Theory]
    [InlineData(null,"Images/reborn.png")]
    [InlineData("https://example.com","Images/globe.png")]
    [InlineData(@"C:\fixture\app.exe",@"C:\fixture\app.exe")]
    public void AutomaticCacheClassifiesResolvedTargetAndHonorsExpiry(string? target,string expected)
    {
        var cache=new CommandIconService.AutomaticIconCache();
        var command=new Command{Path="tool",WorkingDirectory=@"C:\fixture"};
        int calls=0;
        string? Resolve(string? path,string? directory)
        {
            calls++;
            Assert.Equal(command.Path,path);
            Assert.Equal(command.WorkingDirectory,directory);
            return calls==1?target:@"C:\fixture\changed.exe";
        }
        Assert.Equal(expected,cache.Resolve(command,100,Resolve));
        Assert.Equal(expected,cache.Resolve(command,15099,Resolve));
        Assert.Equal(1,calls);
        Assert.Equal(@"C:\fixture\changed.exe",cache.Resolve(command,15100,Resolve));
        Assert.Equal(2,calls);
    }

    [Fact] public void CacheKeysIncludeWorkingDirectoryAndPreservePathSpelling()
    {
        var cache=new CommandIconService.AutomaticIconCache();
        int calls=0;
        string Resolve(string? path,string? directory)=>@"C:\fixture\"+(++calls)+".exe";
        var command=new Command{Path=@".\tool.exe",WorkingDirectory=@"C:\a"};
        Assert.Equal(@"C:\fixture\1.exe",cache.Resolve(command,1,Resolve));
        command.WorkingDirectory=@"C:\b";
        Assert.Equal(@"C:\fixture\2.exe",cache.Resolve(command,2,Resolve));
        command.Path=@".\Tool.exe";
        Assert.Equal(@"C:\fixture\3.exe",cache.Resolve(command,3,Resolve));
        command.Path=@".\tool.exe";command.WorkingDirectory=@"C:\a";
        Assert.Equal(@"C:\fixture\1.exe",cache.Resolve(command,4,Resolve));
        Assert.Equal(3,calls);
    }

    [Fact] public void CacheIsBoundedAndClearInvalidatesExistingEntries()
    {
        var cache=new CommandIconService.AutomaticIconCache();
        int calls=0;
        string Resolve(string? path,string? directory)=>@"C:\fixture\"+(++calls)+".exe";
        var first=new Command{Path="first"};
        Assert.Equal(@"C:\fixture\1.exe",cache.Resolve(first,0,Resolve));
        for(int i=1;i<256;i++)cache.Resolve(new Command{Path="tool"+i},0,Resolve);
        Assert.Equal(256,calls);
        Assert.Equal(@"C:\fixture\1.exe",cache.Resolve(first,1,Resolve));
        cache.Resolve(new Command{Path="overflow"},1,Resolve);
        Assert.Equal(@"C:\fixture\258.exe",cache.Resolve(first,2,Resolve));
        cache.Clear();
        Assert.Equal(@"C:\fixture\259.exe",cache.Resolve(first,3,Resolve));
    }

    [Fact] public void LegacyNullTextAndEmptyTextShareAutomaticKey()
    {
        var cache=new CommandIconService.AutomaticIconCache();
        var legacy=new Command{Path=null!,WorkingDirectory=null!};
        Assert.Equal(CommandIconService.DefaultIcon,cache.Resolve(legacy,0,(path,dir)=>
        {
            Assert.Null(path);Assert.Null(dir);return null;
        }));
        Assert.Equal(CommandIconService.DefaultIcon,cache.Resolve(new Command(),1,
            (_,_)=>throw new InvalidOperationException("Cache should retain unresolved result")));
    }

    [Theory]
    [InlineData(@"\\server\share\short~1")]
    [InlineData(@"\\?\UNC\server\share\short~1")]
    public void RemoteProfileDoesNotResolveRelativeCustomIcon(string profile)
    {
        try
        {
            CommandIconService.ConfigureStorage(profile);
            Assert.Null(CommandIconService.ResolveCustom(@"Icons\fixture.png"));
            Assert.Equal(CommandIconService.DefaultIcon,CommandIconService.Resolve(new Command
            {IconMode=CommandIconMode.Custom,CustomIconPath=@"Icons\fixture.png"}));
        }
        finally {CommandIconService.ConfigureStorage(null);}
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(@"C:icon.png")]
    [InlineData(@"..\icon.png")]
    [InlineData("https://example.com/icon.png")]
    [InlineData("file:///C:/icon.png")]
    public void InvalidOrNonRelativeImportedReferencesCannotBindToLocalProfile(string path)
    {
        string settings=Path.Combine(Path.GetTempPath(),"reborn-source","Settings.json");
        Assert.Null(CommandIconService.ImportedRelativeIconPath(settings,path));
    }

    [Theory]
    [InlineData(CommandIconMode.Automatic)]
    [InlineData(CommandIconMode.Default)]
    public void ImportDoesNotInspectUnusedCustomIconReference(CommandIconMode mode)
    {
        var command=new Command{IconMode=mode,CustomIconPath=@"\\server\share\fixture.png"};
        Assert.True(CommandIconService.ImportRelativeIcon(command,"invalid\0settings"));
        Assert.Equal(@"\\server\share\fixture.png",command.CustomIconPath);
    }

    [Fact] public void ValidationCacheInvalidatesWhenFileLengthChanges()
    {
        FlowHostFixture.Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-icon-refresh-");
            try
            {
                string path=Path.Combine(folder.FullName,"icon.png");
                var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(1,1,96,96,
                    System.Windows.Media.PixelFormats.Bgra32,null,new byte[]{0,0,255,255},4);
                var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using(var output=File.Create(path))encoder.Save(output);
                CommandIconService.ConfigureStorage(folder.FullName);
                Assert.Equal(path,CommandIconService.ResolveCustom(path));
                Assert.Equal(path,CommandIconService.ResolveCustom(path));
                File.WriteAllText(path,"invalid");
                Assert.Null(CommandIconService.ResolveCustom(path));
                Assert.Null(CommandIconService.ResolveCustom(path));
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidationCacheRetainsPositiveAndNegativeResultsWithinLifetimeUntilMetadataChanges(bool valid)
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        int reads=0;
        bool Load(string path){reads++;return reads==1?valid:!valid;}
        const string path=@"C:\fixture\icon.png";
        Assert.Equal(valid,cache.IsValid(path,128,100,Load));
        Assert.Equal(valid,cache.IsValid(path.ToUpperInvariant(),128,100,Load));
        Assert.Equal(1,reads);
        Assert.Equal(!valid,cache.IsValid(path,128,101,Load));
        Assert.Equal(2,reads);
        Assert.Equal(!valid,cache.IsValid(path,129,101,Load));
        Assert.Equal(3,reads);
        Assert.Equal(!valid,cache.IsValid(path,129,101,Load));
        Assert.Equal(3,reads);
    }

    [Fact] public void ValidationCacheExplicitInvalidationDoesNotDropUnrelatedEntries()
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        const string a=@"C:\a.png",b=@"C:\b.png";
        Assert.True(cache.IsValid(a,10,20,_=>true));
        Assert.False(cache.IsValid(b,10,20,_=>false));
        cache.Invalidate(a.ToUpperInvariant());
        Assert.False(cache.IsValid(a,10,20,_=>false));
        Assert.False(cache.IsValid(b,10,20,_=>throw new InvalidOperationException("Unrelated cached entry")));
        cache.Clear();
        Assert.True(cache.IsValid(b,10,20,_=>true));
    }

    [Fact] public void ValidationCacheBoundsEntriesAndDoesNotEvictOnCacheHit()
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        int reads=0;
        bool Load(string _){reads++;return true;}
        for(int i=0;i<128;i++)Assert.True(cache.IsValid(@"C:\icons\"+i+".png",10,20,Load));
        Assert.Equal(128,reads);
        Assert.True(cache.IsValid(@"C:\icons\0.png",10,20,Load));
        Assert.Equal(128,reads);
        Assert.True(cache.IsValid(@"C:\icons\overflow.png",10,20,Load));
        Assert.True(cache.IsValid(@"C:\icons\0.png",10,20,Load));
        Assert.Equal(130,reads);
    }

    [Fact] public void ThrowingImageLoaderCannotCacheAnUnverifiedResult()
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        const string path=@"C:\fixture.png";
        Assert.Throws<IOException>(()=>cache.IsValid(path,10,20,_=>throw new IOException("fixture")));
        Assert.True(cache.IsValid(path,10,20,_=>true));
        Assert.True(cache.IsValid(path,10,20,_=>throw new InvalidOperationException("Already verified")));
    }

    [Theory]
    [InlineData("clear",false)]
    [InlineData("clear",true)]
    [InlineData("invalidate",false)]
    [InlineData("invalidate",true)]
    [InlineData("invalidate-other",false)]
    [InlineData("invalidate-other",true)]
    public void InFlightImageValidationCannotRepopulateCacheAfterInvalidation(string mode,bool originalValid)
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        const string path=@"C:\fixture\icon.png",other=@"C:\fixture\other.png";
        Assert.True(cache.IsValid(other,1,1,_=>true));
        bool result=cache.IsValid(path,128,100,_=>
        {
            if(mode=="clear")cache.Clear();
            else cache.Invalidate(mode=="invalidate"?path:other);
            return originalValid;
        });
        Assert.Equal(originalValid,result);
        int reads=0;
        Assert.Equal(!originalValid,cache.IsValid(path,128,100,_=>{reads++;return !originalValid;}));
        Assert.Equal(!originalValid,cache.IsValid(path,128,100,_=>throw new InvalidOperationException("Cache hit")));
        Assert.Equal(1,reads);
        Assert.Equal(mode=="invalidate",cache.IsValid(other,1,1,_=>false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\fixture\old.exe")]
    [InlineData("https://example.com")]
    public void InFlightAutomaticResolutionCannotRepopulateClearedCache(string? original)
    {
        var cache=new CommandIconService.AutomaticIconCache();
        var command=new Command{Path="fixture"};
        var first=cache.Resolve(command,0,(_,_)=>{cache.Clear();return original;});
        Assert.Equal(original==null?CommandIconService.DefaultIcon:
            original.StartsWith("https:")?"Images/globe.png":original,first);
        Assert.Equal(@"C:\fixture\new.exe",cache.Resolve(command,1,(_,_)=>@"C:\fixture\new.exe"));
        Assert.Equal(@"C:\fixture\new.exe",cache.Resolve(command,2,(_,_)=>throw new InvalidOperationException("Cache hit")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async System.Threading.Tasks.Task InvalidationDoesNotWaitForAnInFlightDecode(bool automatic)
    {
        using var entered=new System.Threading.ManualResetEventSlim();
        using var release=new System.Threading.ManualResetEventSlim();
        var images=new CommandIconService.IconValidationCache(()=>0);
        var targets=new CommandIconService.AutomaticIconCache();
        var command=new Command{Path="fixture"};
        const string path=@"C:\fixture\icon.png";
        void Block()
        {
            entered.Set();
            if(!release.Wait(TimeSpan.FromSeconds(10)))throw new TimeoutException("fixture");
        }
        var pending=System.Threading.Tasks.Task.Run(()=>
        {
            if(automatic)targets.Resolve(command,0,(_,_)=>{Block();return null;});
            else images.IsValid(path,128,100,_=>{Block();return false;});
        });
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            await System.Threading.Tasks.Task.Run(()=>
            {
                if(automatic)targets.Clear();
                else images.Invalidate(path);
            }).WaitAsync(TimeSpan.FromSeconds(5));
            if(automatic)Assert.Equal(@"C:\fixture\fresh.exe",targets.Resolve(command,1,(_,_)=>@"C:\fixture\fresh.exe"));
            else Assert.True(images.IsValid(path,128,100,_=>true));
        }
        finally {release.Set();await pending;}
        if(automatic)Assert.Equal(@"C:\fixture\fresh.exe",targets.Resolve(command,2,(_,_)=>throw new InvalidOperationException("Fresh result retained")));
        else Assert.True(images.IsValid(path,128,100,_=>throw new InvalidOperationException("Fresh result retained")));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void EarlierValidationCompletionCannotReplaceNewerObservation(bool oldValid,bool changedMetadata)
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        const string path=@"C:\fixture\icon.png";
        long newLength=changedMetadata?129:128;
        long newWrite=changedMetadata?101:100;
        int reads=0;
        bool old=cache.IsValid(path,128,100,_=>
        {
            reads++;
            Assert.Equal(!oldValid,cache.IsValid(path.ToUpperInvariant(),newLength,newWrite,_=>{reads++;return !oldValid;}));
            return oldValid;
        });
        Assert.Equal(oldValid,old);
        Assert.Equal(!oldValid,cache.IsValid(path,newLength,newWrite,_=>throw new InvalidOperationException("Retain newer observation")));
        Assert.Equal(2,reads);
    }

    [Theory]
    [InlineData("null",false)]
    [InlineData("null",true)]
    [InlineData("exe",false)]
    [InlineData("exe",true)]
    [InlineData("url",false)]
    [InlineData("url",true)]
    public void EarlierAutomaticResolutionCannotReplaceNewerResult(string oldKind,bool sameTick)
    {
        var cache=new CommandIconService.AutomaticIconCache();
        var command=new Command{Path="fixture"};
        const string newer=@"C:\fixture\new.exe";
        string? oldPath=oldKind switch
        {
            "exe"=>@"C:\fixture\old.exe",
            "url"=>"https://example.com",
            _=>null
        };
        string expected=oldKind switch
        {
            "exe"=>oldPath!,
            "url"=>"Images/globe.png",
            _=>CommandIconService.DefaultIcon
        };
        long newTick=sameTick?100:101;
        var old=cache.Resolve(command,100,(_,_) =>
        {
            Assert.Equal(newer,cache.Resolve(command,newTick,(_,_)=>newer));
            return oldPath;
        });
        Assert.Equal(expected,old);
        Assert.Equal(newer,cache.Resolve(command,newTick+14999,(_,_)=>throw new InvalidOperationException("Retain newer resolution")));
    }

    [Fact]
    public void RefreshingExistingImageAtCapacityPreservesOtherEntries()
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        const string first=@"C:\icons\0.png",last=@"C:\icons\127.png";
        for(int j=0;j<128;j++)cache.IsValid(@"C:\icons\"+j+".png",10,20,_=>true);
        Assert.False(cache.IsValid(first,11,21,_=>false));
        Assert.True(cache.IsValid(last,10,20,_=>throw new InvalidOperationException("Unrelated cached entry")));
        Assert.False(cache.IsValid(first,11,21,_=>throw new InvalidOperationException("Refreshed entry")));
    }

    [Fact]
    public void RefreshingExpiredAutomaticEntryAtCapacityPreservesUnexpiredEntries()
    {
        var cache=new CommandIconService.AutomaticIconCache();
        var first=new Command{Path="first"};
        cache.Resolve(first,0,(_,_)=>null);
        for(int j=1;j<256;j++)cache.Resolve(new Command{Path="tool"+j},1,(_,_)=>null);
        const string changed=@"C:\fixture\changed.exe";
        Assert.Equal(changed,cache.Resolve(first,15000,(_,_)=>changed));
        Assert.Equal(CommandIconService.DefaultIcon,cache.Resolve(new Command{Path="tool255"},15000,
            (_,_)=>throw new InvalidOperationException("Unexpired cached entry")));
        Assert.Equal(changed,cache.Resolve(first,15001,(_,_)=>throw new InvalidOperationException("Refreshed entry")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CapacityEvictionCannotBeUndoneByOlderInFlightLookup(bool automatic)
    {
        const string key=@"C:\fixture\old.png";
        if(automatic)
        {
            var cache=new CommandIconService.AutomaticIconCache();
            var old=new Command{Path=key};
            for(int j=0;j<256;j++)cache.Resolve(new Command{Path="tool"+j},0,(_,_)=>null);
            Assert.Equal(CommandIconService.DefaultIcon,cache.Resolve(old,1,(_,_) =>
            {
                cache.Resolve(new Command{Path="overflow"},1,(_,_)=>null);
                return null;
            }));
            Assert.Equal(@"C:\fixture\fresh.exe",cache.Resolve(old,2,(_,_)=>@"C:\fixture\fresh.exe"));
        }
        else
        {
            var cache=new CommandIconService.IconValidationCache(()=>0);
            for(int j=0;j<128;j++)cache.IsValid(@"C:\icons\"+j+".png",10,20,_=>true);
            Assert.False(cache.IsValid(key,10,20,_=>
            {
                cache.IsValid(@"C:\icons\overflow.png",10,20,_=>true);
                return false;
            }));
            Assert.True(cache.IsValid(key,10,20,_=>true));
        }
    }

    [Theory]
    [InlineData(true,14999)]
    [InlineData(true,15000)]
    [InlineData(false,1999)]
    [InlineData(false,2000)]
    public void MetadataIdenticalIconIsRecheckedAtExpiry(bool valid,long elapsed)
    {
        long now=100;
        var cache=new CommandIconService.IconValidationCache(()=>now);
        const string path=@"C:\icons\stable.png";
        Assert.Equal(valid,cache.IsValid(path,128,100,_=>valid));
        now+=elapsed;
        int reads=0;
        var refreshed=cache.IsValid(path,128,100,_=>{reads++;return !valid;});
        bool expired=elapsed>=(valid?15000:2000);
        Assert.Equal(expired?!valid:valid,refreshed);
        Assert.Equal(expired?1:0,reads);
    }

    private static Exception PathFailure(string kind) => kind switch
    {
        "argument"=>new ArgumentException("fixture"),
        "unsupported"=>new NotSupportedException("fixture"),
        "io"=>new IOException("fixture"),
        "access"=>new UnauthorizedAccessException("fixture"),
        "security"=>new System.Security.SecurityException("fixture"),
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };

    [Theory]
    [InlineData("argument",0)]
    [InlineData("unsupported",0)]
    [InlineData("io",0)]
    [InlineData("access",0)]
    [InlineData("security",0)]
    [InlineData("argument",1)]
    [InlineData("unsupported",1)]
    [InlineData("io",1)]
    [InlineData("access",1)]
    [InlineData("security",1)]
    [InlineData("argument",2)]
    [InlineData("unsupported",2)]
    [InlineData("io",2)]
    [InlineData("access",2)]
    [InlineData("security",2)]
    public void CustomIconPathFailuresCannotEscapeSearchOrProbeLaterStages(string kind,int stage)
    {
        int canonical=0,probes=0;
        var ops=new CommandIconService.IconPathOperations
        {
            IsRemote=_=>false,
            FullPath=path=>{if(canonical++==stage)throw PathFailure(kind);return path;},
            Exists=_=>{probes++;throw PathFailure(kind);}
        };
        Assert.Null(CommandIconService.FindCustomPathCore("asset.png",false,false,@"C:\profile",ops));
        Assert.Equal(stage<2?0:1,probes);
        Assert.Equal(Math.Min(stage+1,2),canonical);
    }

    [Theory]
    [InlineData("io",false)]
    [InlineData("access",false)]
    [InlineData("security",false)]
    [InlineData("io",true)]
    [InlineData("access",true)]
    [InlineData("security",true)]
    public void IconMetadataOrDecoderFailureDoesNotCacheUnverifiedResult(string kind,bool decoderFails)
    {
        const string path=@"C:\profile\asset.png";
        var cache=new CommandIconService.IconValidationCache(()=>0);
        int loads=0;
        Assert.Null(CommandIconService.ResolveCustomCore(path,_=>path,_=>
        {
            if(!decoderFails)throw PathFailure(kind);
            return (12L,34L);
        },cache,_=>{loads++;throw PathFailure(kind);}));
        Assert.Equal(decoderFails?1:0,loads);
        Assert.Equal(path,CommandIconService.ResolveCustomCore(path,_=>path,_=>(12L,34L),cache,_=>{loads++;return true;}));
        Assert.Equal(decoderFails?2:1,loads);
    }

    [Theory]
    [InlineData("argument",false)]
    [InlineData("unsupported",false)]
    [InlineData("io",false)]
    [InlineData("access",false)]
    [InlineData("security",false)]
    [InlineData("argument",true)]
    [InlineData("unsupported",true)]
    [InlineData("io",true)]
    [InlineData("access",true)]
    [InlineData("security",true)]
    public void ImportedIconCanonicalizationFailureCannotBindToDestination(string kind,bool relativeFailure)
    {
        int relativeCalls=0;
        Assert.Null(CommandIconService.ImportedRelativeIconPathCore(@"C:\profile\settings.json","asset.png",
            path=>relativeFailure?path:throw PathFailure(kind),
            (_,_)=>{relativeCalls++;throw PathFailure(kind);}));
        Assert.Equal(relativeFailure?1:0,relativeCalls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    [InlineData(@"C:profile")]
    [InlineData("C:\\profile\0other")]
    public void MalformedProfileRootNeverReachesCanonicalizationOrFileProbe(string profile)
    {
        var ops=new CommandIconService.IconPathOperations
        {
            FullPath=_=>throw new InvalidOperationException("No canonicalization"),
            IsRemote=_=>throw new InvalidOperationException("No drive query"),
            Exists=_=>throw new InvalidOperationException("No file probe")
        };
        Assert.Null(CommandIconService.FindCustomPathCore("asset.png",false,false,profile,ops));
    }

    [Fact]
    public void RootOnlySettingsPathCannotBecomeCurrentDriveIconReference()
    {
        Assert.Null(CommandIconService.ImportedRelativeIconPathCore(@"C:\","asset.png",p=>p,
            (_,_)=>throw new InvalidOperationException("No relative resolution")));
    }

    [Theory]
    [InlineData("https://example.com/asset.png",false)]
    [InlineData("https://example.com/asset.png",true)]
    [InlineData("shell:asset.png",false)]
    [InlineData("shell:asset.png",true)]
    [InlineData("mailto:asset.png",false)]
    [InlineData("mailto:asset.png",true)]
    public void ProtocolIconReferencesNeverBecomeProfileRelativeFiles(string path,bool literal)
    {
        var ops=new CommandIconService.IconPathOperations
        {
            FullPath=_=>throw new InvalidOperationException("No canonicalization"),
            IsRemote=_=>throw new InvalidOperationException("No drive query"),
            Exists=_=>throw new InvalidOperationException("No file probe")
        };
        Assert.Null(CommandIconService.FindCustomPathCore(path,false,literal,@"C:\profile",ops));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CanonicalProfileLocationIsCheckedBeforeRelativeIconProbe(bool allowRemote)
    {
        const string profile=@"C:\profile",canonical=@"\\server\share\profile";
        int normalized=0,probes=0;
        var ops=new CommandIconService.IconPathOperations
        {
            FullPath=p=>{normalized++;return p==profile?canonical:p;},
            IsRemote=p=>p.StartsWith(@"\\",StringComparison.Ordinal),
            Exists=p=>{probes++;Assert.Equal(canonical+@"\asset.png",p);return true;}
        };
        Assert.Equal(allowRemote?canonical+@"\asset.png":null,
            CommandIconService.FindCustomPathCore("asset.png",allowRemote,false,profile,ops));
        Assert.Equal(allowRemote?2:1,normalized);
        Assert.Equal(allowRemote?1:0,probes);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("C:\\profile\\settings\0.json")]
    public void InvalidImportSettingsPathCannotBecomeAProfileRelativeLookup(string path)
        => Assert.Null(CommandIconService.ImportedRelativeIconPathCore(path,"asset.png",
            _=>throw new InvalidOperationException("No source normalization"),
            (_,_)=>throw new InvalidOperationException("No relative normalization")));

    [Theory]
    [InlineData("relative")]
    [InlineData("")]
    [InlineData("C:\\bad\0profile")]
    public void InvalidCanonicalProfileIsRejectedBeforeCombiningIconPath(string canonical)
    {
        int canonicalizations=0;
        var ops=new CommandIconService.IconPathOperations
        {
            FullPath=_=>{canonicalizations++;return canonical;},
            IsRemote=_=>false,
            Exists=_=>throw new InvalidOperationException("No file probe")
        };
        Assert.Null(CommandIconService.FindCustomPathCore("asset.png",false,false,@"C:\profile",ops));
        Assert.Equal(1,canonicalizations);
    }

    [Theory]
    [InlineData(0,0,false)]
    [InlineData(0,16,false)]
    [InlineData(16,0,false)]
    [InlineData(-1,16,false)]
    [InlineData(16,-1,false)]
    [InlineData(1,1,true)]
    [InlineData(4096,4096,true)]
    [InlineData(4097,4096,false)]
    [InlineData(4096,4097,false)]
    [InlineData(int.MaxValue,int.MaxValue,false)]
    [InlineData(int.MinValue,16,false)]
    [InlineData(16,int.MinValue,false)]
    public void IconFrameDimensionsAreBoundedBeforePixelAllocation(int width,int height,bool valid)
        => Assert.Equal(valid,CommandIconService.ValidSize(width,height));

    [Theory]
    [InlineData(0,-1,0)]
    [InlineData(1,0,1)]
    [InlineData(64,63,64)]
    [InlineData(65,-1,0)]
    public void DecoderFrameCountIsBoundedBeforeReadingDimensions(int count,int expected,int readsExpected)
    {
        var frames=new int[count];
        for(int i=0;i<count;i++)frames[i]=i+1;
        int reads=0;
        Assert.Equal(expected,CommandIconService.SelectBestFrame(frames,size=>{reads++;return (size,size);}));
        Assert.Equal(readsExpected,reads);
    }

    [Theory]
    [InlineData(0,16,16)]
    [InlineData(1,16,16)]
    [InlineData(2,16,16)]
    [InlineData(0,0,16)]
    [InlineData(1,4097,16)]
    [InlineData(2,16,4097)]
    public void EveryFrameIsValidatedAndTiedAreasPreserveFirstBestFrame(int index,int width,int height)
    {
        var frames=new[]{(Width:16,Height:16),(Width:16,Height:16),(Width:16,Height:16)};
        frames[index]=(width,height);
        bool valid=width>0 && width<=4096 && height>0 && height<=4096;
        int reads=0;
        Assert.Equal(valid?0:-1,CommandIconService.SelectBestFrame(frames,f=>{reads++;return f;}));
        Assert.Equal(valid?3:index+1,reads);
    }

    [Theory]
    [InlineData("relative.ico")]
    [InlineData(@"C:relative.ico")]
    [InlineData("https://example.com/icon.ico")]
    [InlineData("C:\\bad\0icon.ico")]
    public void InvalidResolvedImportPathCannotBindToProfileAsset(string source)
    {
        var command=new Command{CustomIconPath="existing.ico",IconMode=CommandIconMode.Custom};
        Assert.False(CommandIconService.ImportResolvedIcon(command,source));
        Assert.Equal("",command.CustomIconPath);
    }

    [Theory]
    [InlineData("argument",0)]
    [InlineData("unsupported",0)]
    [InlineData("io",0)]
    [InlineData("access",0)]
    [InlineData("security",0)]
    [InlineData("argument",1)]
    [InlineData("unsupported",1)]
    [InlineData("argument",2)]
    [InlineData("unsupported",2)]
    public void ExpectedIconResolutionErrorsRemainRecoverableAtEveryBoundary(string kind,int stage)
    {
        const string path=@"C:\fixture\icon.png";
        var cache=new CommandIconService.IconValidationCache(()=>0);
        int reads=0,loads=0;
        Assert.Null(CommandIconService.ResolveCustomCore(path,_=>stage==0?throw PathFailure(kind):path,
            _=>{reads++;return stage==1?throw PathFailure(kind):(12L,34L);},
            cache,_=>{loads++;if(stage==2)throw PathFailure(kind);return true;}));
        Assert.Equal(stage==0?0:1,reads);
        Assert.Equal(stage==2?1:0,loads);
        Assert.Equal(path,CommandIconService.ResolveCustomCore(path,_=>path,_=>(12L,34L),
            cache,_=>{loads++;return true;}));
        Assert.Equal(stage==2?2:1,loads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("relative.png")]
    [InlineData(@"C:relative.png")]
    [InlineData(@"\relative.png")]
    [InlineData("https://example.com/icon.png")]
    [InlineData("C:\\bad\0icon.png")]
    public void InvalidResolvedIconNeverReachesMetadataOrDecoder(string? path)
    {
        var cache=new CommandIconService.IconValidationCache(()=>0);
        Assert.Null(CommandIconService.ResolveCustomCore("fixture",_=>path,
            _=>throw new InvalidOperationException("No metadata"),cache,
            _=>throw new InvalidOperationException("No decode")));
    }

    [Theory]
    [InlineData(-1L,0L)]
    [InlineData(0L,0L)]
    [InlineData(12L,-1L)]
    [InlineData(12L,long.MaxValue)]
    public void InvalidIconMetadataNeverCachesDecoderResult(long length,long ticks)
    {
        const string path=@"C:\fixture\icon.png";
        var cache=new CommandIconService.IconValidationCache(()=>0);
        Assert.Null(CommandIconService.ResolveCustomCore(path,_=>path,_=>(length,ticks),cache,
            _=>throw new InvalidOperationException("No decode for invalid metadata")));
        int loads=0;
        Assert.Equal(path,CommandIconService.ResolveCustomCore(path,_=>path,_=>(12L,34L),
            cache,_=>{loads++;return true;}));
        Assert.Equal(1,loads);
    }

    [Fact]
    public void NullLiteralIconReferenceDoesNotProbeStorageOrDecoder()
    {
        var ops=new CommandIconService.IconPathOperations
        {
            IsRemote=_=>throw new InvalidOperationException("No drive lookup"),
            FullPath=_=>throw new InvalidOperationException("No canonicalization"),
            Exists=_=>throw new InvalidOperationException("No file probe")
        };
        Assert.Null(CommandIconService.FindCustomPathCore(null,false,true,@"C:\profile",ops));
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\profile\")]
    [InlineData(@"C:\profile")]
    public void RelativeIconLookupRetainsExactlyOneDirectorySeparator(string root)
    {
        string expected=Path.Combine(root,"asset.png");
        var probes=new List<string>();
        var ops=new CommandIconService.IconPathOperations
        {
            IsRemote=_=>false,
            FullPath=p=>p,
            Exists=p=>{probes.Add(p);return true;}
        };
        Assert.Equal(expected,CommandIconService.FindCustomPathCore("asset.png",false,false,root,ops));
        Assert.Equal(expected,Assert.Single(probes));
    }

    [Theory]
    [InlineData(@"C:\settings.json",@"C:\asset.png")]
    [InlineData(@"C:\profile\settings.json",@"C:\profile\asset.png")]
    public void ImportedRelativeIconCanUseDriveRootOrProfileDirectoryWithoutDoublingSeparator(string settings,string expected)
        => Assert.Equal(expected,CommandIconService.ImportedRelativeIconPathCore(settings,"asset.png",p=>p,
            (relative,root)=>Path.Combine(root,relative)));

    // d737b66 branch 327: an unexpected callback/programming error is not
    // an ordinary icon import error and must not be cached as a negative.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void UnexpectedIconBoundaryErrorIsNotMisclassifiedOrCached(int stage)
    {
        const string path=@"C:\fixture\icon.png";
        var cache=new CommandIconService.IconValidationCache(()=>0);
        var error=new InvalidOperationException("unexpected callback failure");
        Assert.Same(error,Assert.Throws<InvalidOperationException>(()=>
            CommandIconService.ResolveCustomCore(path,_=>stage==0?throw error:path,
                _=>stage==1?throw error:(12L,34L),cache,_=>stage==2?throw error:true)));
        int loads=0;
        Assert.Equal(path,CommandIconService.ResolveCustomCore(path,_=>path,_=>(12L,34L),
            cache,_=>{loads++;return true;}));
        Assert.Equal(1,loads);
    }

    [Fact]
    public void InvalidDataAndFormatErrorsFromIconDecoderRemainRecoverable()
    {
        const string path=@"C:\fixture\icon.png";
        foreach(var error in new Exception[]{new InvalidDataException("bad data"),new FormatException("bad format")})
        {
            var cache=new CommandIconService.IconValidationCache(()=>0);
            Assert.Null(CommandIconService.ResolveCustomCore(path,_=>path,_=>(12L,34L),cache,_=>throw error));
            Assert.Equal(path,CommandIconService.ResolveCustomCore(path,_=>path,_=>(12L,34L),cache,_=>true));
        }
    }
}
