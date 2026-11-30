using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class Program
{
    // No IPC, arbitrary HWND operations, stored credentials or automatic elevation.
    // Launched via the Windows UAC prompt only for a command explicitly marked Run as Administrator.
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length != 6 || !Path.IsPathFullyQualified(args[1]) ||
                !File.Exists(args[1]) || (args[4] != "0" && args[4] != "1") ||
                (args[5] != "0" && args[5] != "1"))
                throw new ArgumentException("Invalid launch request.");

            var start = new ProcessStartInfo(args[1], args[2]) { UseShellExecute = true };
            if (Directory.Exists(args[3])) start.WorkingDirectory = args[3];
            var ext = Path.GetExtension(args[1]);
            if (args[5] == "1" && (ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".bat", StringComparison.OrdinalIgnoreCase)))
                start.WindowStyle = ProcessWindowStyle.Hidden;
            var target = new WindowPlacementService.Target(args[0], IntPtr.Zero);
            var snapshot = WindowPlacementService.BeforeLaunch(target);
            var process = Process.Start(start);
            string? warning = null;
            await WindowPlacementService.PlaceAsync(snapshot, process, args[1], args[4] == "1",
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
