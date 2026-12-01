using System;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class MonitorSelection
{
    internal static IntPtr FromCursor(Func<(bool Success,int X,int Y)> physical,
        Func<(bool Success,int X,int Y)> logical,Func<int,int,IntPtr> fromPoint)
    {
        var point=physical();
        if (!point.Success) point=logical();
        return point.Success ? fromPoint(point.X,point.Y) : IntPtr.Zero;
    }

    internal static IntPtr Choose(PlacementMode mode,IntPtr flowWindow,string? device,
        Func<IntPtr,IntPtr> fromWindow,Func<IntPtr> fromCursor,Func<string?,IntPtr> fromDevice,Func<IntPtr> primary)
    {
        if (!Enum.IsDefined(mode) || mode == PlacementMode.SystemDefault) return IntPtr.Zero;
        if (mode==PlacementMode.PrimaryMonitor || (mode==PlacementMode.FlowLauncher && flowWindow==IntPtr.Zero))
            return primary();
        var selected = mode switch
        {
            PlacementMode.FlowLauncher when flowWindow != IntPtr.Zero => fromWindow(flowWindow),
            PlacementMode.MouseCursor => fromCursor(),
            PlacementMode.SpecificMonitor => fromDevice(device),
            _ => IntPtr.Zero
        };
        return selected != IntPtr.Zero ? selected : primary();
    }
}
