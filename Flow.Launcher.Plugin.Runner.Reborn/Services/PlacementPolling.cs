using System;
using System.Threading;
using System.Threading.Tasks;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class PlacementPolling
{
    // Bounded by both time and a maximum observation count. Stability means the
    // same HWND, process ID, creation time and window class were observed twice in a row.
    internal static async Task<WindowPlacementService.Window?> WaitForStableWindowAsync(
        Func<WindowPlacementService.Window?> observe, Func<Task> delay, Func<bool> timedOut,
        int maximumObservations, CancellationToken cancellationToken = default)
    {
        WindowPlacementService.Window? prior = null;
        for (int i = 0; i < maximumObservations && !timedOut(); i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await delay().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (timedOut()) break;
            var current = observe();
            cancellationToken.ThrowIfCancellationRequested();
            if (timedOut()) break;
            if (current!=null && !WindowPlacementService.HasValidWindowIdentity(current)) current=null;
            if (current != null && prior != null &&
                current.Handle == prior.Handle && current.Pid == prior.Pid && current.Started == prior.Started &&
                WindowPlacementService.HasSameWindowClass(prior.ClassName,current.ClassName))
                return current;
            prior = current;
        }
        return null;
    }
}
