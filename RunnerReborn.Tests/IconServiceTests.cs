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
}
