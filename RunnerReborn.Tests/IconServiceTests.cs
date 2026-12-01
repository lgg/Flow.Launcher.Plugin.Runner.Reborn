using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace RunnerReborn.Tests;

public class IconServiceTests
{
    private static void Sta(Action action)
    {
        ExceptionDispatchInfo? failure=null;
        var thread=new Thread(()=>{try{action();}catch(Exception ex){failure=ExceptionDispatchInfo.Capture(ex);}}){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)),"STA fixture timed out");
        failure?.Throw();
    }

    [Fact] public void InvalidImageFallsBackAndIsNotImported()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn invalid icon ");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                var path=Path.Combine(folder.FullName,"broken.png");
                File.WriteAllText(path,"not a PNG");
                Assert.Null(CommandIconService.ResolveCustom(path));
                Assert.Equal(CommandIconService.DefaultIcon,CommandIconService.Resolve(new Command{IconMode=CommandIconMode.Custom,CustomIconPath=path}));
                Assert.Throws<InvalidDataException>(()=>CommandIconService.StoreIcon(path));
            }
            finally { CommandIconService.ConfigureStorage(null); folder.Delete(true); }
        });
    }

    [Fact] public void StoredIconSurvivesSourceRemovalAndUsesRelativePath()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn portable icon ");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                var path=Path.Combine(folder.FullName,"source.png");
                var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,255,0,255},4);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var stream=File.Create(path))encoder.Save(stream);
                var stored=CommandIconService.StoreIcon(path);
                Assert.False(Path.IsPathRooted(stored));
                Assert.EndsWith(".png",stored);
                Assert.Equal(stored,CommandIconService.StoreIcon(path));
                File.Delete(path);
                Assert.Equal(Path.Combine(folder.FullName,stored),CommandIconService.ResolveCustom(stored),ignoreCase:true);
                Assert.NotNull(CommandIconService.Preview(new Command{IconMode=CommandIconMode.Custom,CustomIconPath=stored}));
                Assert.Null(CommandIconService.ResolveCustom(@"..\outside.png"));
            }
            finally { CommandIconService.ConfigureStorage(null); folder.Delete(true); }
        });
    }
    [Fact] public void PngWithWrongExtensionOrNonImageIsNotAccepted()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn icon format ");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                var path=Path.Combine(folder.FullName,"wrong.png");
                var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,0,255},4);
                var encoder=new BmpBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var stream=File.Create(path))encoder.Save(stream);
                Assert.Null(CommandIconService.ResolveCustom(path));
            }
            finally { CommandIconService.ConfigureStorage(null); folder.Delete(true); }
        });
    }
    [Fact] public void RelativeImportedIconUsesSourceProfileAndSurvivesItsRemoval()
    {
        Sta(()=>
        {
            var source=Directory.CreateTempSubdirectory("reborn source ");
            var destination=Directory.CreateTempSubdirectory("reborn destination ");
            try
            {
                CommandIconService.ConfigureStorage(destination.FullName);
                Directory.CreateDirectory(Path.Combine(source.FullName,"Icons"));
                var path=Path.Combine(source.FullName,"Icons","fixture.png");
                var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,255,255},4);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream=File.Create(path)) encoder.Save(stream);
                var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath=@"Icons\fixture.png"};
                Assert.True(CommandIconService.ImportRelativeIcon(command,Path.Combine(source.FullName,"Settings.json")));
                Assert.False(Path.IsPathRooted(command.CustomIconPath));
                File.Delete(path);
                Assert.NotNull(CommandIconService.ResolveCustom(command.CustomIconPath));
            }
            finally { CommandIconService.ConfigureStorage(null); source.Delete(true); destination.Delete(true); }
        });
    }

    [Fact] public void ImportedRelativeIconCannotTraverseOutsideProfile()
    {
        var settings=Path.Combine(Path.GetTempPath(),"reborn-source","Settings.json");
        Assert.Null(CommandIconService.ImportedRelativeIconPath(settings,@"..\outside.png"));
        Assert.Null(CommandIconService.ImportedRelativeIconPath(settings,@"C:\outside.png"));
    }

    [Fact] public void MissingImportedIconDoesNotBindToDestinationRelativeName()
    {
        var folder=Directory.CreateTempSubdirectory("reborn missing icon ");
        try
        {
            var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath=@"Icons\missing.png"};
            Assert.False(CommandIconService.ImportRelativeIcon(command,Path.Combine(folder.FullName,"Settings.json")));
            Assert.Equal(Path.Combine(folder.FullName,"Icons","missing.png"),command.CustomIconPath,ignoreCase:true);
        }
        finally { folder.Delete(true); }
    }
    [Fact] public void BrowseUsesLiteralFileNameWithoutEnvironmentExpansion()
    {
        Sta(()=>
        {
            const string key="REBORN_LITERAL_ICON_TEST";
            var old=Environment.GetEnvironmentVariable(key);
            var folder=Directory.CreateTempSubdirectory("reborn literal icon ");
            try
            {
                Environment.SetEnvironmentVariable(key,"different");
                CommandIconService.ConfigureStorage(folder.FullName);
                var path=Path.Combine(folder.FullName,"%"+key+"%.png");
                var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,255,255},4);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream=File.Create(path)) encoder.Save(stream);
                var stored=CommandIconService.StoreIcon(path);
                Assert.NotNull(CommandIconService.ResolveCustom(stored));
            }
            finally
            {
                CommandIconService.ConfigureStorage(null);
                Environment.SetEnvironmentVariable(key,old);
                folder.Delete(true);
            }
        });
    }
    [Fact] public void UnstoredSelectedIconKeepsLiteralPercentName()
    {
        Sta(()=>
        {
            const string key="REBORN_UNSTORED_ICON";
            var old=Environment.GetEnvironmentVariable(key);
            var folder=Directory.CreateTempSubdirectory("reborn icon reference ");
            try
            {
                CommandIconService.ConfigureStorage(null);
                Environment.SetEnvironmentVariable(key,"other");
                var path=Path.Combine(folder.FullName,"%"+key+"%.png");
                var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,255,255},4);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream=File.Create(path)) encoder.Save(stream);
                var configured=CommandIconService.StoreIcon(path);
                Assert.Equal(path,CommandIconService.ResolveCustom(configured),ignoreCase:true);
            }
            finally
            {
                CommandIconService.ConfigureStorage(null);
                Environment.SetEnvironmentVariable(key,old);
                folder.Delete(true);
            }
        });
    }
    [Fact] public void AbsoluteImportedIconIsValidatedWithoutRewritingReference()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn absolute icon ");
            try
            {
                var path=Path.Combine(folder.FullName,"icon.png");
                var settings=Path.Combine(folder.FullName,"Settings.json");
                var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath=path};
                Assert.False(CommandIconService.ImportRelativeIcon(command,settings));
                File.WriteAllText(path,"not an image");
                Assert.False(CommandIconService.ImportRelativeIcon(command,settings));
                var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,255,255},4);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream=File.Create(path)) encoder.Save(stream);
                Assert.True(CommandIconService.ImportRelativeIcon(command,settings));
                Assert.Equal(path,command.CustomIconPath);
            }
            finally { folder.Delete(true); }
        });
    }

    [Fact] public void EmptyCustomIconIsReportedUnavailableOnImport()
    {
        var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath=""};
        Assert.False(CommandIconService.ImportRelativeIcon(command,"Settings.json"));
        command.IconMode=CommandIconMode.Default;
        Assert.True(CommandIconService.ImportRelativeIcon(command,"Settings.json"));
    }
    [Fact] public void UnrepresentableRemoteIconDoesNotAbortImportOrRebind()
    {
        var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath=@"Icons\fixture.png"};
        Assert.False(CommandIconService.ImportResolvedIcon(command,@"\\?\UNC\server\share\%TEMP%\folder.\fixture.png"));
        Assert.Equal("",command.CustomIconPath);
        Assert.Equal(CommandIconMode.Custom,command.IconMode);
        Assert.Equal(CommandIconService.DefaultIcon,CommandIconService.Resolve(command));
    }

    [Fact] public void RejectedRelativeIconCannotRebindToDestination()
    {
        var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath=@"..\outside.png"};
        Assert.False(CommandIconService.ImportRelativeIcon(command,Path.Combine(Path.GetTempPath(),"reborn-source","Settings.json")));
        Assert.Equal("",command.CustomIconPath);
        Assert.Equal(CommandIconMode.Custom,command.IconMode);
    }

    [Fact] public void OrdinaryRemoteIconKeepsAbsoluteReferenceWithoutProbingShare()
    {
        var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath=@"Icons\fixture.png"};
        const string source=@"\\server\share\Icons\fixture.png";
        Assert.False(CommandIconService.ImportResolvedIcon(command,source));
        Assert.Equal(source,command.CustomIconPath);
    }

    [Fact] public void AutomaticIconSelectsExecutableUrlFallbackAndCacheInvalidation()
    {
        var folder=Directory.CreateTempSubdirectory("reborn automatic icons ");
        try
        {
            CommandIconService.ConfigureStorage(folder.FullName);
            string file=Path.Combine(folder.FullName,"fixture.exe");
            File.WriteAllText(file,"fixture");
            var c=new Command{Path=file};
            Assert.Equal(file,CommandIconService.Resolve(c),ignoreCase:true);
            File.Delete(file);
            Assert.Equal(file,CommandIconService.Resolve(c),ignoreCase:true);
            CommandIconService.ConfigureStorage(folder.FullName);
            Assert.Equal(CommandIconService.DefaultIcon,CommandIconService.Resolve(c));
            c.Path="https://example.com";
            Assert.Equal("Images/globe.png",CommandIconService.Resolve(c));
            c.IconMode=CommandIconMode.Default;
            Assert.Equal(CommandIconService.DefaultIcon,CommandIconService.Resolve(c));
        }
        finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
    }

    [Fact] public void LargeImageIsScaledAndCorruptedStoredCopyIsRepaired()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn scaled icons ");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                string source=Path.Combine(folder.FullName,"large.png");
                var bitmap=BitmapSource.Create(1024,512,96,96,PixelFormats.Bgr24,null,new byte[1024*512*3],1024*3);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var stream=File.Create(source)) encoder.Save(stream);
                string stored=CommandIconService.StoreIcon(source);
                string absolute=Path.Combine(folder.FullName,stored);
                var image=Assert.IsAssignableFrom<BitmapSource>(CommandIconService.Preview(new Command{IconMode=CommandIconMode.Custom,CustomIconPath=stored}));
                Assert.Equal(512,image.PixelWidth);
                Assert.Equal(256,image.PixelHeight);
                byte[] original=File.ReadAllBytes(absolute);
                var damaged=(byte[])original.Clone();
                damaged[0]^=0xff;
                File.WriteAllBytes(absolute,damaged);
                Assert.Equal(stored,CommandIconService.StoreIcon(source));
                Assert.Equal(original,File.ReadAllBytes(absolute));
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }

    [Fact] public void OversizedIconDimensionsAndFileSizeAreRejected()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn icon limits ");
            try
            {
                string dimensions=Path.Combine(folder.FullName,"dimensions.png");
                var bitmap=BitmapSource.Create(4097,1,96,96,PixelFormats.Bgra32,null,new byte[4097*4],4097*4);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var stream=File.Create(dimensions)) encoder.Save(stream);
                Assert.Null(CommandIconService.ResolveCustom(dimensions));
                Assert.Throws<InvalidDataException>(()=>CommandIconService.StoreIcon(dimensions));
                string size=Path.Combine(folder.FullName,"oversized.png");
                using(var stream=File.Create(size))stream.SetLength(16*1024*1024+1L);
                Assert.Null(CommandIconService.ResolveCustom(size));
                Assert.Throws<InvalidDataException>(()=>CommandIconService.StoreIcon(size));
            }
            finally {folder.Delete(true);}
        });
    }

    [Fact] public void AssociatedExecutableIconCanBeReadWithoutLaunchingIt()
    {
        Sta(()=>
        {
            string executable=Path.Combine(Environment.SystemDirectory,"cmd.exe");
            Assert.Equal(executable,CommandIconService.ResolveCustom(executable),ignoreCase:true);
            Assert.NotNull(CommandIconService.Preview(new Command{IconMode=CommandIconMode.Custom,CustomIconPath=executable}));
            Assert.Null(CommandIconService.ResolveCustom(@"C:relative.png"));
            Assert.Null(CommandIconService.ResolveCustom(""));
        });
    }

    // Conventional ICO/DIB frames generated in the fixture, independent
    // of installed applications and third-party assets.
    private static void WriteIco(string path,params int[] sizes)
    {
        using var output=File.Create(path);
        using var writer=new BinaryWriter(output);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)sizes.Length);
        int offset=6+16*sizes.Length;
        foreach(int size in sizes)
        {
            int maskStride=((size+31)/32)*4;
            int length=40+size*size*4+maskStride*size;
            writer.Write((byte)size);writer.Write((byte)size);
            writer.Write((byte)0);writer.Write((byte)0);
            writer.Write((ushort)1);writer.Write((ushort)32);
            writer.Write((uint)length);writer.Write((uint)offset);
            offset+=length;
        }
        foreach(int size in sizes)
        {
            int pixelBytes=size*size*4;
            int maskBytes=((size+31)/32)*4*size;
            writer.Write((uint)40);
            writer.Write(size);writer.Write(size*2);
            writer.Write((ushort)1);writer.Write((ushort)32);
            writer.Write((uint)0);writer.Write((uint)(pixelBytes+maskBytes));
            writer.Write(0);writer.Write(0);writer.Write((uint)0);writer.Write((uint)0);
            for(int i=0;i<size*size;i++)writer.Write(0xFF0066CCu);
            writer.Write(new byte[maskBytes]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiFrameIcoUsesLargestFrameRegardlessOfEntryOrder(bool largestFirst)
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-ico-");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                string source=Path.Combine(folder.FullName,"source.ico");
                WriteIco(source,largestFirst?new[]{32,16}:new[]{16,32});
                Assert.Equal(source,CommandIconService.ResolveCustom(source),ignoreCase:true);
                string stored=CommandIconService.StoreIcon(source);
                Assert.EndsWith(".png",stored);
                File.Delete(source);
                var preview=Assert.IsAssignableFrom<BitmapSource>(CommandIconService.Preview(
                    new Command{IconMode=CommandIconMode.Custom,CustomIconPath=stored}));
                Assert.Equal(32,preview.PixelWidth);
                Assert.Equal(32,preview.PixelHeight);
                Assert.True(preview.IsFrozen);
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }

    [Fact] public void SingleFrameIcoIsNormalizedWithoutUpscaling()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-single-ico-");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                string source=Path.Combine(folder.FullName,"source.ico");
                WriteIco(source,16);
                string stored=CommandIconService.StoreIcon(source);
                var preview=Assert.IsAssignableFrom<BitmapSource>(CommandIconService.Preview(
                    new Command{IconMode=CommandIconMode.Custom,CustomIconPath=stored}));
                Assert.Equal(16,preview.PixelWidth);
                Assert.Equal(16,preview.PixelHeight);
                Assert.Equal(PixelFormats.Bgra32,preview.Format);
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }

    [Theory]
    [InlineData(".bmp")]
    [InlineData(".dat")]
    [InlineData("")]
    public void UnsupportedExtensionCannotBeImportedEvenWhenContentIsAValidIcon(string extension)
    {
        var folder=Directory.CreateTempSubdirectory("reborn-icon-extension-");
        try
        {
            string path=Path.Combine(folder.FullName,"fixture"+extension);
            WriteIco(path,16);
            Assert.Null(CommandIconService.ResolveCustom(path));
            Assert.Throws<InvalidDataException>(()=>CommandIconService.StoreIcon(path));
        }
        finally {folder.Delete(true);}
    }

    [Fact] public void TruncatedIconDirectoryNeverProducesAnImportedAsset()
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-invalid-ico-");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                string source=Path.Combine(folder.FullName,"broken.ico");
                WriteIco(source,16);
                using(var stream=File.OpenWrite(source))stream.SetLength(10);
                Assert.Null(CommandIconService.ResolveCustom(source));
                Assert.Throws<InvalidDataException>(()=>CommandIconService.StoreIcon(source));
                Assert.False(Directory.Exists(Path.Combine(folder.FullName,"Icons")));
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void FailedStorageImportRetainsLosslessSourceReferenceAndCanBeRetried(bool percentName,bool occupiedProfileRoot)
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-icon-storage-");
            try
            {
                string variable="REBORN_ICON_STORAGE_"+Guid.NewGuid().ToString("N");
                string source=Path.Combine(folder.FullName,percentName?"%"+variable+"%.ico":"source.ico");
                WriteIco(source,16);
                byte[] original=File.ReadAllBytes(source);
                string profile=Path.Combine(folder.FullName,"profile");
                string blocker=occupiedProfileRoot?profile:Path.Combine(profile,"Icons");
                if(!occupiedProfileRoot)Directory.CreateDirectory(profile);
                File.WriteAllText(blocker,"occupied fixture");
                CommandIconService.ConfigureStorage(profile);
                var command=new Command{IconMode=CommandIconMode.Custom,CustomIconPath="relative.ico"};
                Assert.False(CommandIconService.ImportResolvedIcon(command,source));
                Assert.Equal(source,CommandIconService.ResolveCustom(command.CustomIconPath),ignoreCase:true);
                Assert.Equal(original,File.ReadAllBytes(source));
                Assert.Equal("occupied fixture",File.ReadAllText(blocker));
                File.Delete(blocker);
                Assert.True(CommandIconService.ImportResolvedIcon(command,source));
                Assert.False(Path.IsPathRooted(command.CustomIconPath));
                Assert.NotNull(CommandIconService.ResolveCustom(command.CustomIconPath));
                File.Delete(source);
                Assert.NotNull(CommandIconService.ResolveCustom(command.CustomIconPath));
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LockedCorruptDestinationDoesNotLeavePartialFilesAndCanBeRepairedAfterUnlock(bool sameLength)
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-icon-locked-");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                string source=Path.Combine(folder.FullName,"source.ico");
                WriteIco(source,16);
                string stored=CommandIconService.StoreIcon(source);
                string absolute=Path.Combine(folder.FullName,stored);
                byte[] original=File.ReadAllBytes(absolute);
                byte[] damaged=sameLength?new byte[original.Length]:new byte[]{0};
                File.WriteAllBytes(absolute,damaged);
                using(var locked=new FileStream(absolute,FileMode.Open,FileAccess.Read,FileShare.None))
                {
                    // Windows reports sharing violations as IOException for reads
                    // and can report ACCESS_DENIED when replacing a locked file.
                    var error=Record.Exception(()=>CommandIconService.StoreIcon(source));
                    Assert.True(error is IOException or UnauthorizedAccessException,
                        $"Expected a filesystem sharing/access failure, got {error}");
                    Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(absolute)!,"*.tmp"));
                }
                Assert.Equal(damaged,File.ReadAllBytes(absolute));
                Assert.Equal(stored,CommandIconService.StoreIcon(source));
                Assert.Equal(original,File.ReadAllBytes(absolute));
                Assert.NotNull(CommandIconService.ResolveCustom(stored));
                Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(absolute)!,"*.tmp"));
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReusingVerifiedStoredIconInvalidatesStaleNegativeCache(bool absoluteReference)
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-icon-reuse-");
            try
            {
                CommandIconService.ConfigureStorage(folder.FullName);
                string source=Path.Combine(folder.FullName,"source.ico");
                WriteIco(source,16);
                string stored=CommandIconService.StoreIcon(source);
                string absolute=Path.Combine(folder.FullName,stored);
                string reference=absoluteReference?absolute:stored;
                byte[] original=File.ReadAllBytes(absolute);
                var timestamp=new DateTime(2020,1,1,0,0,0,DateTimeKind.Utc);
                File.WriteAllBytes(absolute,new byte[original.Length]);
                File.SetLastWriteTimeUtc(absolute,timestamp);
                var observed=File.GetLastWriteTimeUtc(absolute);
                Assert.Null(CommandIconService.ResolveCustom(reference));
                File.WriteAllBytes(absolute,original);
                File.SetLastWriteTimeUtc(absolute,observed);
                Assert.Equal(observed,File.GetLastWriteTimeUtc(absolute));
                // Metadata is unchanged: the cached negative observation is stale.
                Assert.Null(CommandIconService.ResolveCustom(reference));
                Assert.Equal(stored,CommandIconService.StoreIcon(source));
                Assert.Equal(absolute,CommandIconService.ResolveCustom(reference),ignoreCase:true);
            }
            finally {CommandIconService.ConfigureStorage(null);folder.Delete(true);}
        });
    }


    [Theory]
    [InlineData("relative")]
    [InlineData("empty")]
    [InlineData("nul")]
    [InlineData("drive-relative")]
    public void MalformedStorageLocationCannotWriteOrChangeSelectedIcon(string mode)
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-bad-storage-");
            string relative="reborn-bad-profile-"+Guid.NewGuid().ToString("N");
            try
            {
                string source=Path.Combine(folder.FullName,"source.ico");
                WriteIco(source,16);
                byte[] original=File.ReadAllBytes(source);
                string invalid=mode switch
                {
                    "relative"=>relative,
                    "empty"=>"",
                    "nul"=>folder.FullName+"\0suffix",
                    _=>"C:"+relative
                };
                CommandIconService.ConfigureStorage(invalid);
                var error=Assert.Throws<InvalidDataException>(()=>CommandIconService.StoreIcon(source));
                Assert.Contains("storage directory",error.Message);
                Assert.Equal(original,File.ReadAllBytes(source));
                Assert.False(Directory.Exists(Path.Combine(folder.FullName,"Icons")));
                Assert.False(Directory.Exists(relative));
            }
            finally
            {
                CommandIconService.ConfigureStorage(null);
                folder.Delete(true);
                if(Directory.Exists(relative))Directory.Delete(relative,true);
            }
        });
    }

    [Theory]
    [InlineData("custom-hit",true,1)]
    [InlineData("custom-missing",true,2)]
    [InlineData("custom-and-default-missing",false,2)]
    [InlineData("default-hit",true,1)]
    [InlineData("default-missing",false,1)]
    [InlineData("relative-globe",true,1)]
    public void IconPreviewFallbackDecodesOnlyNecessaryImages(string mode,bool expected,int expectedCalls)
    {
        Sta(()=>
        {
            const string plugin=@"C:\fixture\plugin";
            string fallback=Path.Combine(plugin,CommandIconService.DefaultIcon);
            const string custom=@"C:\fixture\custom.png";
            string path=mode.StartsWith("default",StringComparison.Ordinal)?CommandIconService.DefaultIcon:
                mode=="relative-globe"?"Images/globe.png":custom;
            var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[4],4);
            var calls=new System.Collections.Generic.List<string>();
            var image=CommandIconService.PreviewCore(path,plugin,file=>
            {
                calls.Add(file);
                if(mode=="custom-and-default-missing" || mode=="default-missing")return null;
                if(mode=="custom-missing" && file!=fallback)return null;
                return bitmap;
            });
            Assert.Same(expected?bitmap:null,image);
            Assert.Equal(expectedCalls,calls.Count);
            Assert.Equal(Path.IsPathFullyQualified(path)?path:Path.Combine(plugin,path),calls[0]);
            if(expectedCalls==2)Assert.Equal(fallback,calls[1]);
        });
    }

    // d737b66 branches 367, 370, 386: exercise the actual image loader,
    // substituting only the Windows associated-icon extraction boundary.
    [Theory]
    [InlineData("missing")]
    [InlineData("no-icon")]
    [InlineData("oversized")]
    [InlineData("valid")]
    [InlineData("native-error")]
    public void ShellIconExtractionRejectsMissingOrUnsafeImagesWithoutMaterializingPixels(string mode)
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn icon adapter ");
            try
            {
                string file=Path.Combine(folder.FullName,"owned.exe");
                if(mode!="missing")File.WriteAllText(file,"fixture");
                int calls=0,conversions=0;
                IntPtr observedHandle=IntPtr.Zero;
                var loaded=CommandIconService.LoadImageCore(file,32,path=>
                {
                    Assert.Equal(file,path);
                    calls++;
                    if(mode=="no-icon")return null;
                    if(mode=="native-error")throw new IOException("native icon unavailable");
                    return (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
                },handle=>
                {
                    conversions++;
                    observedHandle=handle;
                    // A very wide one-row image is inexpensive to create but
                    // exceeds the dimensional guard before pixel copying.
                    int width=mode=="oversized"?4097:64;
                    int height=mode=="oversized"?1:32;
                    return BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,new byte[width*height*4],width*4);
                });
                Assert.Equal(mode=="missing"?0:1,calls);
                Assert.Equal(mode is "oversized" or "valid"?1:0,conversions);
                if(conversions!=0)Assert.NotEqual(IntPtr.Zero,observedHandle);
                if(mode=="valid")
                {
                    Assert.NotNull(loaded);
                    Assert.Equal(32,loaded!.PixelWidth);
                    Assert.True(loaded.IsFrozen);
                }
                else Assert.Null(loaded);
            }
            finally {folder.Delete(true);}
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(4097)]
    public void InvalidOutputSizeIsRejectedBeforeAssociatedIconExtraction(int size)
    {
        Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn icon size ");
            try
            {
                string path=Path.Combine(folder.FullName,"owned.exe");
                File.WriteAllText(path,"fixture");
                int calls=0;
                Assert.Null(CommandIconService.LoadImageCore(path,size,_=>{calls++;return null;}));
                Assert.Equal(0,calls);
            }
            finally {folder.Delete(true);}
        });
    }
}
