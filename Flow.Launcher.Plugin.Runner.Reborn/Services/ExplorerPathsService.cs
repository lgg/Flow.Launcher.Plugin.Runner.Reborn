using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Flow.Launcher.Plugin.Runner.Reborn;

internal static class ExplorerPathsService
{
    private static readonly object DiscoveryLock = new();
    private static Task<string?>? _discovery;

    // Shell.Application is COM-based and may stall when Explorer is unresponsive.
    // Use one background STA discovery at a time; a timeout never blocks the launcher UI.
    public static async Task<string?> GetForemostPathAsync()
    {
        Task<string?> discovery;
        lock (DiscoveryLock)
        {
            if (_discovery == null || _discovery.IsCompleted)
            {
                var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                var thread = new Thread(() =>
                {
                    try { completion.TrySetResult(GetOpenExplorerPaths().FirstOrDefault()); }
                    catch (Exception) { completion.TrySetResult(null); }
                }) { IsBackground = true, Name = "Runner Reborn Explorer discovery" };
                thread.SetApartmentState(ApartmentState.STA);
                _discovery = completion.Task;
                try { thread.Start(); }
                catch (Exception) { completion.TrySetResult(null); }
            }
            discovery = _discovery;
        }
        try { return await discovery.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
        catch (TimeoutException) { return null; }
    }

    private static List<string> GetOpenExplorerPaths()
    {
        object? shell = null, collection = null;
        var paths = new Dictionary<IntPtr, string>();
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type == null) return new();
            shell = Activator.CreateInstance(type);
            if (shell == null) return new();
            collection = ((dynamic)shell).Windows();
            if (collection == null) return new();
            dynamic windows = collection;
            int count = windows.Count;
            for (int i = 0; i < count; i++)
            {
                object? item = null;
                try
                {
                    item = windows.Item(i);
                    if (item == null) continue;
                    dynamic window = item;
                    if (!string.Equals(Path.GetFileName((string)window.FullName), "explorer.exe", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (Uri.TryCreate((string)window.LocationURL, UriKind.Absolute, out var uri) &&
                        uri.IsFile && Path.IsPathFullyQualified(uri.LocalPath))
                        paths.TryAdd(new IntPtr(Convert.ToInt64(window.HWND)),uri.LocalPath);
                }
                catch (COMException) { }
                catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
                catch (InvalidCastException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
                finally { Release(item); }
            }
        }
        catch (COMException) { }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        finally { Release(collection); Release(shell); }
        var ordered = new List<string>();
        if (paths.Count == 0) return ordered;
        EnumWindows((hwnd, _) =>
        {
            if (IsEligibleExplorerWindow(hwnd) && !IsIconic(hwnd) && paths.Remove(hwnd,out var path)) ordered.Add(path);
            return paths.Count > 0;
        }, IntPtr.Zero);
        // Fall back to a visible minimized Explorer window, not hidden/unrelated Shell entries.
        foreach (var pair in paths) if (IsEligibleExplorerWindow(pair.Key)) ordered.Add(pair.Value);
        return ordered.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Do not probe every open folder with Directory.Exists. An unrelated offline
    // network window could stall the entire COM discovery before ranking.
    // The chosen working directory is checked by the launch worker.
    private static bool IsEligibleExplorerWindow(IntPtr hwnd) =>
        hwnd!=IntPtr.Zero && IsWindowVisible(hwnd) &&
        (DwmGetWindowAttribute(hwnd,14,out int cloaked,sizeof(int))!=0 || cloaked==0);

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);

    private static void Release(object? value)
    {
        try { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
        catch (InvalidComObjectException) { }
    }

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr data);
}
