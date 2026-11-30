using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Flow.Launcher.Plugin.Runner.Reborn;

internal static class ExplorerPathsService
{
    public static List<string> GetOpenExplorerPaths()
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
                        uri.IsFile && Directory.Exists(uri.LocalPath))
                        paths[new IntPtr(Convert.ToInt64(window.HWND))] = uri.LocalPath;
                }
                catch (COMException) { }
                catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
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
            if (paths.Remove(hwnd, out var path)) ordered.Add(path);
            return paths.Count > 0;
        }, IntPtr.Zero);
        ordered.AddRange(paths.Values);
        return ordered.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr data);
}
