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
    public void ValidationCacheRetainsPositiveAndNegativeResultsUntilMetadataChanges(bool valid)
    {
        var cache=new CommandIconService.IconValidationCache();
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
        var cache=new CommandIconService.IconValidationCache();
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
        var cache=new CommandIconService.IconValidationCache();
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
        var cache=new CommandIconService.IconValidationCache();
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
        var cache=new CommandIconService.IconValidationCache();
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
        var images=new CommandIconService.IconValidationCache();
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
        var cache=new CommandIconService.IconValidationCache();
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
        var cache=new CommandIconService.IconValidationCache();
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
            var cache=new CommandIconService.IconValidationCache();
            for(int j=0;j<128;j++)cache.IsValid(@"C:\icons\"+j+".png",10,20,_=>true);
            Assert.False(cache.IsValid(key,10,20,_=>
            {
                cache.IsValid(@"C:\icons\overflow.png",10,20,_=>true);
                return false;
            }));
            Assert.True(cache.IsValid(key,10,20,_=>true));
        }
    }
}
