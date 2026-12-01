using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn;

namespace RunnerReborn.Tests;

public class ExplorerPathsTests
{
    [Fact] public void VisibleWindowsRankBeforeMinimizedInNativeOrder()
    {
        var windows=new[]{(@"C:\min-first",true),(@"C:\front",false),(@"C:\min-second",true),(@"C:\behind",false)};
        Assert.Equal(new[]{@"C:\front",@"C:\behind",@"C:\min-first",@"C:\min-second"},ExplorerPathsService.RankPaths(windows));
    }

    [Fact] public void DuplicatePathsRetainHighestRankedOccurrence()
    {
        var windows=new[]{(@"C:\folder",true),(@"C:\other",false),(@"c:\FOLDER",false)};
        Assert.Equal(new[]{@"C:\other",@"c:\FOLDER"},ExplorerPathsService.RankPaths(windows));
    }

    [Fact]
    public void NativeExplorerOrderingUsesActualOwnedVisibleWindowAndIgnoresInvalidHandle()
    {
        StaFixture.Run(()=>
        {
            var handle=CreateWindowEx(0,"STATIC","Reborn Explorer ordering fixture",0x80000000u,
                32,32,100,100,System.IntPtr.Zero,System.IntPtr.Zero,System.IntPtr.Zero,System.IntPtr.Zero);
            Assert.NotEqual(System.IntPtr.Zero,handle);
            try
            {
                ShowWindow(handle,4); // no foreground activation
                Assert.True(ExplorerPathsService.IsEligibleExplorerWindow(handle));
                var paths=new System.Collections.Generic.Dictionary<System.IntPtr,string>
                {
                    [handle]=@"C:\fixture",
                    [new System.IntPtr(-1)]=@"C:\invalid"
                };
                Assert.Equal(@"C:\fixture",Assert.Single(ExplorerPathsService.OrderNativePaths(paths)));
            }
            finally { DestroyWindow(handle); }
        });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern System.IntPtr CreateWindowEx(uint exStyle,string cls,string name,uint style,
        int x,int y,int width,int height,System.IntPtr parent,System.IntPtr menu,System.IntPtr instance,System.IntPtr parameter);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(System.IntPtr hwnd,int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyWindow(System.IntPtr hwnd);
}
