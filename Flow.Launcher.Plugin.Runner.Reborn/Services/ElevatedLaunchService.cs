using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

// Shared source: the helper executable uses this exact orchestration code.
// Its only public entry point remains the explicitly consented UAC launch.
internal static class ElevatedLaunchService
{
    internal sealed class Operations
    {
        internal Func<string,bool> FileExists {get;init;} = File.Exists;
        internal Func<string,bool> DirectoryExists {get;init;} = Directory.Exists;
        internal Func<ProcessStartInfo,Process?> Start {get;init;} = Process.Start;
        internal Func<WindowPlacementService.Target,WindowPlacementService.LaunchSnapshot> Snapshot {get;init;} = WindowPlacementService.BeforeLaunch;
        internal Action<ProcessStartInfo,WindowPlacementService.LaunchSnapshot?> PositionHint {get;init;} =
            (start,snapshot)=>WindowPlacementService.ApplyNativePositionHint(start,snapshot);
        internal Func<WindowPlacementService.LaunchSnapshot,Process?,string,bool,Action<string>,Task> Place {get;init;} =
            (snapshot,process,executable,moveExisting,report)=>WindowPlacementService.PlaceAsync(snapshot,process,executable,moveExisting,report);
    }

    internal static async Task<int> RunAsync(string[] args,Action<string,string,uint> notify,Operations? operations=null)
    {
        var ops=operations ?? new Operations();
        try
        {
            var request=HelperLaunchRequest.Parse(args,ops.FileExists);
            var directory=LaunchOptions.SelectWorkingDirectory(request.Executable,request.WorkingDirectory,
                ops.DirectoryExists,out bool directoryUnavailable);
            if (directoryUnavailable)
                notify("The requested working directory is unavailable or unsupported by the elevated command.\n"+
                    (directory!=null ? "Using: "+directory : "Windows will use its default working directory."),
                    "Plugin Runner Reborn",0x30);
            var start=LaunchOptions.Build(request.Executable,request.Arguments,directory,
                elevate:false,hideConsole:request.HideConsole,batchEnvironment:request.BatchValues);
            if (string.IsNullOrEmpty(request.Monitor))
            {
                ops.Start(start)?.Dispose();
                return 0;
            }
            var target=new WindowPlacementService.Target(request.Monitor,IntPtr.Zero);
            WindowPlacementService.LaunchSnapshot? snapshot=null;
            try {snapshot=ops.Snapshot(target);}
            catch (Exception) { /* Launch is more important than a best-effort placement snapshot. */ }
            ops.PositionHint(start,snapshot);
            var process=ops.Start(start);
            if (snapshot==null)
            {
                process?.Dispose();
                notify("Window discovery was unavailable. The application was launched without relocation.","Plugin Runner Reborn",0x30);
                return 0;
            }
            string? warning=null;
            await ops.Place(snapshot,process,request.Executable,request.MoveExisting,message=>warning=message);
            if (warning!=null)
                notify(warning+"\nThe application may already be running.","Plugin Runner Reborn",0x30);
            return 0;
        }
        catch (Exception ex)
        {
            notify(ex.Message,"Plugin Runner Reborn — elevated launch failed",0x10);
            return 1;
        }
    }
}
