using System;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class MonitorSelection
{
    internal static IntPtr Choose(PlacementMode mode,IntPtr flowWindow,string? device,
        Func<IntPtr,IntPtr> fromWindow,Func<IntPtr> fromCursor,Func<string?,IntPtr> fromDevice,Func<IntPtr> primary)
    {
        if (!Enum.IsDefined(mode) || mode == PlacementMode.SystemDefault) return IntPtr.Zero;
        var selected = mode switch
        {
            PlacementMode.FlowLauncher when flowWindow != IntPtr.Zero => fromWindow(flowWindow),
            PlacementMode.MouseCursor => fromCursor(),
            PlacementMode.SpecificMonitor => fromDevice(device),
            _ => primary()
        };
        return selected != IntPtr.Zero ? selected : primary();
    }
}
