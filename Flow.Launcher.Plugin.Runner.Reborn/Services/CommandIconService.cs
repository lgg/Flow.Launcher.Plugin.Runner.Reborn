using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class CommandIconService
{
    public const string DefaultIcon = "Images/reborn.png";
    public static string Resolve(Command command)
    {
        if (command.IconMode == CommandIconMode.Default) return DefaultIcon;
        if (command.IconMode == CommandIconMode.Custom)
        {
            var custom = ResolveCustom(command.CustomIconPath);
            return custom ?? DefaultIcon;
        }
        var path = ExecutablePathResolver.Resolve(command.Path);
        return path != null && File.Exists(path) ? path :
            path != null && ExecutablePathResolver.IsUrl(path) ? "Images/globe.png" : DefaultIcon;
    }

    public static string? ResolveCustom(string? configured)
    {
        try
        {
        var path = ExecutablePathResolver.Normalize(configured);
        if (string.IsNullOrEmpty(path)) return null;
        if (!Path.IsPathRooted(path)) path = Path.Combine(Path.GetDirectoryName(typeof(CommandIconService).Assembly.Location)!, path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return (ext == ".png" || ext == ".ico" || ext == ".exe") && File.Exists(path) ? path : null;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    public static ImageSource? Preview(Command command)
    {
        try
        {
            var path = Resolve(command);
            if (!Path.IsPathRooted(path))
                path = Path.Combine(Path.GetDirectoryName(typeof(CommandIconService).Assembly.Location)!, path);
            if (!File.Exists(path)) return null;
            BitmapSource image;
            if (Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon == null) return null;
                image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            else
            {
                using var stream = File.OpenRead(path);
                image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            }
            image.Freeze();
            return image;
        }
        catch { return null; }
    }
}
