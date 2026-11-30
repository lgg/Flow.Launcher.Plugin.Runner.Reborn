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
}
