using System;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class MonitorSelection
{
    internal static bool IsValidHandle(IntPtr handle) =>
        handle!=IntPtr.Zero && handle!=new IntPtr(-1);

    internal static IntPtr NormalizeHandle(IntPtr handle) =>
        IsValidHandle(handle)?handle:IntPtr.Zero;

    internal static IntPtr FromCursor(Func<(bool Success,int X,int Y)> physical,
        Func<(bool Success,int X,int Y)> logical,Func<int,int,IntPtr> fromPoint)
    {
        var point=physical();
        if (!point.Success) point=logical();
        return point.Success ? NormalizeHandle(fromPoint(point.X,point.Y)) : IntPtr.Zero;
    }

    internal static IntPtr Choose(PlacementMode mode,IntPtr flowWindow,string? device,
        Func<IntPtr,IntPtr> fromWindow,Func<IntPtr> fromCursor,Func<string?,IntPtr> fromDevice,Func<IntPtr> primary)
    {
        // One switch handles the entire enum, including unknown values. The
        // fallback is evaluated exactly once and only for a missing selection.
        IntPtr Primary()=>NormalizeHandle(primary());
        IntPtr OrPrimary(IntPtr selected)=>IsValidHandle(selected)?selected:Primary();
        return mode switch
        {
            PlacementMode.FlowLauncher => !IsValidHandle(flowWindow)?Primary():OrPrimary(fromWindow(flowWindow)),
            PlacementMode.MouseCursor => OrPrimary(fromCursor()),
            PlacementMode.SpecificMonitor => OrPrimary(fromDevice(device)),
            PlacementMode.PrimaryMonitor => Primary(),
            _ => IntPtr.Zero
        };
    }
}
