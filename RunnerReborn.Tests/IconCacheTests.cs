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
}
