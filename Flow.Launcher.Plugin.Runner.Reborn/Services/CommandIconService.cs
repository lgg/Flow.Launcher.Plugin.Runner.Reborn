using System;
using System.Collections.Concurrent;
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
    private const int MaxImageBytes = 16 * 1024 * 1024;
    private static string? _storageDirectory;
    private static readonly ConcurrentDictionary<string, (long Length, long WriteTicks, bool Valid)> Validation =
        new(StringComparer.OrdinalIgnoreCase);

    public static void ConfigureStorage(string? directory)
    {
        _storageDirectory = directory;
        Validation.Clear();
    }

    public const string DefaultIcon = "Images/reborn.png";
    private static string PluginDirectory => Path.GetDirectoryName(typeof(CommandIconService).Assembly.Location)!;

    public static string Resolve(Command command)
    {
        if (command.IconMode == CommandIconMode.Default) return DefaultIcon;
        if (command.IconMode == CommandIconMode.Custom)
            return ResolveCustom(command.CustomIconPath) ?? DefaultIcon;
        var path = ExecutablePathResolver.Resolve(command.Path,command.WorkingDirectory);
        return path != null && File.Exists(path) ? path :
            path != null && ExecutablePathResolver.IsUrl(path) ? "Images/globe.png" : DefaultIcon;
    }

    private static string? FindCustomPath(string? configured)
    {
        try
        {
            var path = ExecutablePathResolver.Normalize(configured);
            if (string.IsNullOrEmpty(path)) return null;
            if (!Path.IsPathFullyQualified(path))
            {
                if (Path.IsPathRooted(path)) return null;
                var directory = _storageDirectory ?? PluginDirectory;
                var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                path = Path.GetFullPath(Path.Combine(root,path));
                if (!path.StartsWith(root,StringComparison.OrdinalIgnoreCase)) return null;
            }
            var ext = Path.GetExtension(path).ToLowerInvariant();
            return (ext == ".png" || ext == ".ico" || ext == ".exe") && File.Exists(path) ? path : null;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static string? ResolveCustom(string? configured)
    {
        var path = FindCustomPath(configured);
        if (path == null) return null;
        try
        {
            var file = new FileInfo(path);
            long length = file.Length;
            long writeTicks = file.LastWriteTimeUtc.Ticks;
            if (Validation.TryGetValue(path,out var cached) &&
                cached.Length == length && cached.WriteTicks == writeTicks)
                return cached.Valid ? path : null;
            bool valid = LoadImage(path) != null;
            if (Validation.Count >= 128) Validation.Clear();
            Validation[path] = (length,writeTicks,valid);
            return valid ? path : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static string StoreIcon(string path)
    {
        var source = ResolveCustom(path) ?? throw new InvalidDataException("Choose a valid PNG, ICO or EXE file with a decodable icon.");
        if (_storageDirectory == null) return source;
        var icons = Path.Combine(_storageDirectory,"Icons");
        Directory.CreateDirectory(icons);
        var ext = Path.GetExtension(source).ToLowerInvariant();
        byte[] data;
        if (ext == ".exe")
        {
            var bitmap = LoadImage(source) ?? throw new InvalidDataException("No application icon could be extracted.");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            data = stream.ToArray();
            ext = ".png";
        }
        else
        {
            if (new FileInfo(source).Length > MaxImageBytes) throw new InvalidDataException("Icon exceeds 16 MB.");
            data = File.ReadAllBytes(source);
        }
        var name = Convert.ToHexString(SHA256.HashData(data)) + ext;
        var destination = Path.Combine(icons,name);
        // Repair a corrupt cached asset without ever exposing a partially written image.
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp,data);
            File.Move(temp,destination,true);
            Validation.TryRemove(destination,out _);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return Path.Combine("Icons",name);
    }

    public static ImageSource? Preview(Command command)
    {
        var path = Resolve(command);
        if (!Path.IsPathFullyQualified(path)) path = Path.Combine(PluginDirectory,path);
        return LoadImage(path) ?? LoadImage(Path.Combine(PluginDirectory,DefaultIcon));
    }

    private static BitmapSource? LoadImage(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            BitmapSource image;
            if (Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase))
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon == null) return null;
                image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            }
            else
            {
                if (new FileInfo(path).Length > MaxImageBytes) return null;
                using var stream = File.OpenRead(path);
                image = BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                if ((long)image.PixelWidth * image.PixelHeight > 4096L * 4096L) return null;
            }
            image.Freeze();
            return image;
        }
        catch (Exception) { return null; }
    }
}
