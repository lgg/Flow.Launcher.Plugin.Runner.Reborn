using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class Program
{
    // No IPC, arbitrary HWND operations, stored credentials or automatic elevation.
    // Launched via the Windows UAC prompt only for a command explicitly marked Run as Administrator.
    // Internal visibility permits the friend test assembly to exercise the
    // real entry point under its collector; the executable contract is unchanged.
    internal static Task<int> Main(string[] args) =>
        RunAsync(args,MessageBox);

    // Keep the OS notification boundary explicit. The helper's entry-point
    // adapter can be exercised without showing dialogs or requesting UAC.
    internal static Task<int> RunAsync(string[] args,Func<IntPtr,string,string,uint,int> show,
        ElevatedLaunchService.Operations? operations=null) =>
        ElevatedLaunchService.RunAsync(args,(message,title,type)=>show(IntPtr.Zero,message,title,type),operations);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner,string text,string title,uint type);
}
