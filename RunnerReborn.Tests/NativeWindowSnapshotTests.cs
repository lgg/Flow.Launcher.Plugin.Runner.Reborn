using System;
using System.Runtime.InteropServices;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace RunnerReborn.Tests;

public class NativeWindowSnapshotTests
{
    // Hidden top-level window owned by the test. No foreign window is moved or activated.
    [Fact] public void SnapshotIncludesOwnedHiddenWindow()
    {
        var handle=CreateWindowEx(0,"STATIC","Runner Reborn hidden test fixture",0,0,0,16,16,
            IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero,handle);
        try
        {
            var snapshot=WindowPlacementService.BeforeLaunch(new("fixture-display",IntPtr.Zero));
            Assert.True(snapshot.Before.TryGetValue(handle,out var fixture));
            Assert.Equal(Environment.ProcessId,fixture!.Pid);
            Assert.False(WindowPlacementService.IsMovableWindow(handle));
            Assert.False(WindowPlacementService.IsMovableWindow(IntPtr.Zero));
        }
        finally { DestroyWindow(handle); }
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr CreateWindowEx(uint exStyle,string cls,string name,uint style,int x,int y,int width,int height,
        IntPtr parent,IntPtr menu,IntPtr instance,IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);
}
