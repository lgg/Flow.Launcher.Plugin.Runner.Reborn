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
        internal Func<WindowPlacementService.LaunchSnapshot,Process?,string,bool,Action<string>,RemotePlacementGuard,Task> PlaceGuarded {get;init;} =
            WindowPlacementService.PlaceGuardedAsync;
        internal Func<WindowPlacementService.LaunchSnapshot,Process?,string,bool,Action<string>,Task> Place {get;init;} =
            (snapshot,process,executable,moveExisting,report)=>WindowPlacementService.PlaceAsync(snapshot,process,executable,moveExisting,report);
    }

    internal static async Task<int> RunAsync(string[] args,Action<string,string,uint> notify,Operations? operations=null)
    {
        var ops=operations ?? new Operations();
        // Notification is best effort. A failure displaying a diagnostic
        // must not suppress a valid launch or replace its actual exit code.
        void Notify(string message,string title,uint type)
        {
            try { notify(message,title,type); }
            catch (Exception) { }
        }
        void Warn(string message)=>Notify(message,"Plugin Runner Reborn",0x30);
        void DisposeAfterLaunch(Process? process)
        {
            try { process?.Dispose(); }
            catch (Exception ex) { Warn("The application was started, but its process handle could not be released: "+ex.Message); }
        }
        try
        {
            var request=HelperLaunchRequest.Parse(args,ops.FileExists);
            using var guard=request.PlacementToken==null?null:RemotePlacementGuard.Open(request.PlacementToken);
            var directory=LaunchOptions.SelectWorkingDirectory(request.Executable,request.WorkingDirectory,
                ops.DirectoryExists,out bool directoryUnavailable);
            if (directoryUnavailable)
                Notify("The requested working directory is unavailable or unsupported by the elevated command.\n"+
                    (directory!=null ? "Using: "+directory : "Windows will use its default working directory."),
                    "Plugin Runner Reborn",0x30);
            var start=LaunchOptions.Build(request.Executable,request.Arguments,directory,
                elevate:false,hideConsole:request.HideConsole,batchEnvironment:request.BatchValues);
            if (string.IsNullOrEmpty(request.Monitor) || (request.PlacementToken!=null && (guard==null || !guard.IsCurrent)))
            {
                DisposeAfterLaunch(ops.Start(start));
                return 0;
            }
            var target=new WindowPlacementService.Target(request.Monitor,IntPtr.Zero);
            WindowPlacementService.LaunchSnapshot? snapshot=null;
            try {snapshot=ops.Snapshot(target);}
            catch (Exception) { /* Launch is more important than a best-effort placement snapshot. */ }
            string? hintFailure=null;
            // Keep the original arguments if optional native preparation fails.
            string originalArguments=start.Arguments;
            try {ops.PositionHint(start,snapshot);}
            catch (Exception ex)
            {
                start.Arguments=originalArguments;
                hintFailure="Native placement hint unavailable: "+ex.Message;
            }
            if(guard!=null && !guard.IsCurrent)
            {
                start.Arguments=originalArguments;
                DisposeAfterLaunch(ops.Start(start));return 0;
            }
            var process=ops.Start(start);
            if (snapshot==null)
            {
                DisposeAfterLaunch(process);
                if(guard==null || guard.IsCurrent)Warn("Window discovery was unavailable. The application was launched without relocation.");
                return 0;
            }
            string? warning=hintFailure;
            Task placement;
            try
            {
                // The wire flag is an opt-in, not authorization to relocate an
                // unrelated existing Terminal window. Enforce the same argument
                // policy independently in the elevated process.
                bool moveExisting=WindowPlacementService.AllowsExistingWindowMove(
                    request.Executable,request.Arguments,request.MoveExisting);
                placement=guard==null?ops.Place(snapshot,process,request.Executable,moveExisting,message=>warning=message):
                    ops.PlaceGuarded(snapshot,process,request.Executable,moveExisting,message=>warning=message,guard);
            }
            catch (Exception ex)
            {
                // A worker that throws synchronously has not accepted ownership.
                DisposeAfterLaunch(process);
                if(guard==null || guard.IsCurrent)Warn("Window placement could not start: "+ex.Message+"\nThe application may already be running.");
                return 0;
            }
            try { await placement.ConfigureAwait(false); }
            catch (Exception ex) { warning="Window placement worker failed: "+ex.Message; }
            if (warning!=null && (guard==null || guard.IsCurrent))
                Warn(warning+"\nThe application may already be running.");
            return 0;
        }
        catch (Exception ex)
        {
            Notify(ex.Message,"Plugin Runner Reborn — elevated launch failed",0x10);
            return 1;
        }
    }
}
