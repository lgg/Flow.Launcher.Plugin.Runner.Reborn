using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class Program
{
    // No IPC, arbitrary HWND operations, stored credentials or automatic elevation.
    // Launched via the Windows UAC prompt only for a command explicitly marked Run as Administrator.
    private static async Task<int> Main(string[] args)
    {
        try
        {
            var request = HelperLaunchRequest.Parse(args);

            var directory=LaunchOptions.SelectWorkingDirectory(request.Executable,request.WorkingDirectory,
                Directory.Exists,out bool directoryUnavailable);
            if (directoryUnavailable)
                MessageBox(IntPtr.Zero,"The requested working directory is unavailable or unsupported by the elevated command.\n"+
                    (directory!=null ? "Using: "+directory : "Windows will use its default working directory."),
                    "Plugin Runner Reborn",0x30);
            var start=LaunchOptions.Build(request.Executable,request.Arguments,directory,
                elevate:false,hideConsole:request.HideConsole,batchEnvironment:request.BatchValues);
            if (string.IsNullOrEmpty(request.Monitor))
            {
                Process.Start(start)?.Dispose();
                return 0;
            }
            var target = new WindowPlacementService.Target(request.Monitor,IntPtr.Zero);
            WindowPlacementService.LaunchSnapshot? snapshot=null;
            try { snapshot=WindowPlacementService.BeforeLaunch(target); }
            catch (Exception) { /* Launch is more important than a best-effort placement snapshot. */ }
            WindowPlacementService.ApplyNativePositionHint(start,snapshot);
            var process=Process.Start(start);
            if (snapshot==null)
            {
                process?.Dispose();
                MessageBox(IntPtr.Zero,"Window discovery was unavailable. The application was launched without relocation.","Plugin Runner Reborn",0x30);
                return 0;
            }
            string? warning = null;
            await WindowPlacementService.PlaceAsync(snapshot,process,request.Executable,request.MoveExisting,
                message => warning = message);
            if (warning != null)
                MessageBox(IntPtr.Zero, warning + "\nThe application may already be running.", "Plugin Runner Reborn", 0x30);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox(IntPtr.Zero, ex.Message, "Plugin Runner Reborn — elevated launch failed", 0x10);
            return 1;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner, string text, string title, uint type);
}
