using System;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class CommandIconService
{
    private static string? _storageDirectory;
    public static void ConfigureStorage(string? directory) => _storageDirectory = directory;

    public const string DefaultIcon = "Images/reborn.png";
    public static string Resolve(Command command)
    {
        if (command.IconMode == CommandIconMode.Default) return DefaultIcon;
        if (command.IconMode == CommandIconMode.Custom)
        {
            var custom = ResolveCustom(command.CustomIconPath);
            return custom ?? DefaultIcon;
        }
        var path = ExecutablePathResolver.Resolve(command.Path,command.WorkingDirectory);
        return path != null && File.Exists(path) ? path :
            path != null && ExecutablePathResolver.IsUrl(path) ? "Images/globe.png" : DefaultIcon;
    }

    public static string? ResolveCustom(string? configured)
    {
        try
        {
        var path = ExecutablePathResolver.Normalize(configured);
        if (string.IsNullOrEmpty(path)) return null;
        if (!Path.IsPathRooted(path))
        {
            var directory = _storageDirectory ?? Path.GetDirectoryName(typeof(CommandIconService).Assembly.Location)!;
            var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            path = Path.GetFullPath(Path.Combine(root, path));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        }
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return (ext == ".png" || ext == ".ico" || ext == ".exe") && File.Exists(path) ? path : null;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    public static string StoreIcon(string path)
    {
        var source = ResolveCustom(path) ?? throw new InvalidDataException("Choose an existing PNG, ICO or EXE file.");
        if (_storageDirectory == null) return source;
        var icons = Path.Combine(_storageDirectory, "Icons");
        Directory.CreateDirectory(icons);
        var ext = Path.GetExtension(source).ToLowerInvariant();
        byte[] data;
        if (ext == ".exe")
        {
            var bitmap = Preview(new Command { IconMode = CommandIconMode.Custom, CustomIconPath = source }) as BitmapSource
                ?? throw new InvalidDataException("No application icon could be extracted.");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            data = stream.ToArray();
            ext = ".png";
        }
        else
        {
            if (new FileInfo(source).Length > 16 * 1024 * 1024) throw new InvalidDataException("Icon exceeds 16 MB.");
            if (Preview(new Command { IconMode = CommandIconMode.Custom, CustomIconPath = source }) == null)
                throw new InvalidDataException("Icon cannot be decoded.");
            data = File.ReadAllBytes(source);
        }
        var name = Convert.ToHexString(SHA256.HashData(data)) + ext;
        var destination = Path.Combine(icons, name);
        if (!File.Exists(destination)) File.WriteAllBytes(destination, data);
        return Path.Combine("Icons", name);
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
