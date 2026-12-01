using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class Program
{
    // No IPC, arbitrary HWND operations, stored credentials or automatic elevation.
    // Launched via the Windows UAC prompt only for a command explicitly marked Run as Administrator.
    private static Task<int> Main(string[] args) =>
        ElevatedLaunchService.RunAsync(args,(message,title,type)=>MessageBox(IntPtr.Zero,message,title,type));

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner,string text,string title,uint type);
}
