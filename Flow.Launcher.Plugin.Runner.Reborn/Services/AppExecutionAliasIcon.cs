using System;
using System.Buffers.Binary;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;
using Windows.ApplicationModel;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class AppExecutionAliasIcon
{
    internal const string DataPrefix = "data:image/png;base64,";
    internal const uint AliasTag = 0x8000001B;
    private const int MaxReparseBytes = 16 * 1024;
    private const int MaxLogoBytes = 16 * 1024 * 1024;
    internal const int IconSize = 64;
    private const uint FsctlGetReparsePoint = 0x000900A8;
    private const uint OpenReparsePoint = 0x00200000;

    // FSCTL_GET_REPARSE_POINT is documented; the APPEXECLINK payload is
    // version-specific. Accept only the observed version 3 layout and never
    // use its executable string for launching or filesystem access.
    internal static string? ReadAumid(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 12 || buffer.Length > MaxReparseBytes ||
            BinaryPrimitives.ReadUInt32LittleEndian(buffer) != AliasTag ||
            BinaryPrimitives.ReadUInt16LittleEndian(buffer[4..]) != buffer.Length - 8 ||
            BinaryPrimitives.ReadUInt32LittleEndian(buffer[8..]) != 3 ||
            (buffer.Length & 1) != 0) return null;

        string[] fields;
        try { fields = new UnicodeEncoding(false, false, true).GetString(buffer[12..]).Split('\0'); }
        catch (DecoderFallbackException) { return null; }
        if (fields.Length != 5 || fields[4].Length != 0 ||
            fields[0].Length == 0 || fields[2].Length == 0 || fields[3].Length == 0)
            return null;

        // AUMID is a registered package family name and application ID.
        string aumid = fields[1];
        if (aumid.Length > 130 ||
            !aumid.StartsWith(fields[0] + "!", StringComparison.OrdinalIgnoreCase) ||
            aumid.Length <= fields[0].Length + 1 ||
            aumid.IndexOf('!') != aumid.LastIndexOf('!')) return null;
        return aumid;
    }

    internal static string? ReadAliasIdentity(string path)
    {
        try
        {
            if (!Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return null;
            using var handle = CreateFileW(path, 0, 7, IntPtr.Zero, 3, OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid) return null;
            var bytes = new byte[MaxReparseBytes];
            return DeviceIoControl(handle, FsctlGetReparsePoint, IntPtr.Zero, 0, bytes,
                bytes.Length, out int returned, IntPtr.Zero) && returned >= 0 && returned <= bytes.Length
                ? ReadAumid(bytes.AsSpan(0, returned)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or System.Security.SecurityException) { return null; }
    }

    internal static string Resolve(string path, Func<string, string?> identity,
        Func<string, string?> logo)
    {
        var aumid = identity(path);
        if (aumid == null) return path;
        return logo(aumid) ?? CommandIconService.DefaultIcon;
    }

    internal static string Resolve(string path) => Resolve(path, ReadAliasIdentity, GetLogo);

    private static readonly LogoWorkCoordinator LogoWork=new();
    internal sealed class LogoWorkCoordinator
    {
        private readonly object _gate=new();
        private readonly Dictionary<string,Task<string?>> _running=new(StringComparer.OrdinalIgnoreCase);
        private const int Capacity=4;
        internal async Task<string?> GetAsync(string key,Func<Task<string?>> load,TimeSpan timeout)
        {
            Task<string?> task;
            lock(_gate)
            {
                foreach(var finished in _running.Where(x=>x.Value.IsCompleted).Select(x=>x.Key).ToArray())
                    _running.Remove(finished);
                if(!_running.TryGetValue(key,out task!))
                {
                    if(_running.Count>=Capacity)return null;
                    task=Task.Run(async ()=>{
                        try { return await load().ConfigureAwait(false); }
                        catch(Exception ex) when(ex is COMException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or TimeoutException or System.Security.SecurityException or OperationCanceledException) { return null; }
                    });
                    _running.Add(key,task);
                }
            }
            try { return await task.WaitAsync(timeout).ConfigureAwait(false); }
            catch(TimeoutException) {return null;}
        }
    }

    private static string? GetLogo(string aumid)
    {
        // WinRT can complete asynchronously. Run the entire operation on a
        // worker to avoid depending on the caller's WPF synchronization context.
        // Query/preview callers have a bounded wait; the existing automatic cache
        // also bounds retries on temporarily unavailable registrations.
        try
        {
            return LogoWork.GetAsync(aumid,async () =>
            {
                var app = AppInfo.GetFromAppUserModelId(aumid);
                if (app == null || !string.Equals(app.AppUserModelId, aumid, StringComparison.OrdinalIgnoreCase))
                    return null;
                using var random = await app.DisplayInfo.GetLogo(new Windows.Foundation.Size(128, 128)).OpenReadAsync();
                if (random.Size == 0 || random.Size > MaxLogoBytes) return null;
                using var stream = random.AsStreamForRead();
                return EncodeLogo(stream);
            },TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or InvalidOperationException or TimeoutException or
            System.Security.SecurityException) { return null; }
    }

    internal static string? EncodeLogo(Stream stream)
    {
        try
        {
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
            int best = CommandIconService.SelectBestFrame(decoder.Frames, frame => (frame.PixelWidth, frame.PixelHeight));
            if (best < 0) return null;
            var bitmap = NormalizeLogo(decoder.Frames[best]);
            if (bitmap == null) return null;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var png = new MemoryStream();
            encoder.Save(png);
            return DataPrefix + Convert.ToBase64String(png.ToArray());
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or
            InvalidOperationException or FormatException or COMException) { return null; }
    }

    internal static BitmapSource? NormalizeLogo(BitmapSource source)
    {
        int width = source.PixelWidth, height = source.PixelHeight;
        if (!CommandIconService.ValidSize(width, height)) return null;

        var converted = source.Format == PixelFormats.Bgra32 ? source :
            new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int stride = checked(width * 4);
        var pixels = new byte[checked(stride * height)];
        converted.CopyPixels(pixels, stride, 0);

        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[y * stride + x * 4 + 3] == 0) continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }
        if (right < 0) return null;

        // Work in 96-DPI pixels, not the package asset's physical size.
        // Flow's result Image uses DownOnly, so even small source assets
        // must occupy the normal logical icon size before reaching the host.
        var canonical = BitmapSource.Create(width, height, 96, 96,
            PixelFormats.Bgra32, null, pixels, stride);
        int contentWidth = right - left + 1, contentHeight = bottom - top + 1;
        BitmapSource content = new CroppedBitmap(canonical,
            new Int32Rect(left, top, contentWidth, contentHeight));
        double scale = (double)IconSize / Math.Max(contentWidth, contentHeight);
        if (scale != 1d)
        {
            // Keep each axis proportional, allowing a one-pixel minimum for
            // extremely narrow artwork rather than producing a zero-size image.
            int targetWidth = Math.Max(1, (int)Math.Round(contentWidth * scale));
            int targetHeight = Math.Max(1, (int)Math.Round(contentHeight * scale));
            content = new TransformedBitmap(content, new ScaleTransform(
                (double)targetWidth / contentWidth, (double)targetHeight / contentHeight));
        }

        // Detach pixels and write canonical DPI explicitly; PNG metadata must
        // never reintroduce the source's physical dimensions in the host.
        var output = content.Format == PixelFormats.Bgra32 ? content :
            new FormatConvertedBitmap(content, PixelFormats.Bgra32, null, 0);
        int outputStride = checked(output.PixelWidth * 4);
        var data = new byte[checked(outputStride * output.PixelHeight)];
        output.CopyPixels(data, outputStride, 0);
        var bitmap = BitmapSource.Create(output.PixelWidth, output.PixelHeight,
            96, 96, PixelFormats.Bgra32, null, data, outputStride);
        bitmap.Freeze();
        return bitmap;
    }

    internal static BitmapSource? DecodeLogo(string uri)
    {
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(uri[DataPrefix.Length..]));
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or FormatException or
            NotSupportedException or InvalidOperationException or COMException) { return null; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint control, IntPtr input,
        int inputSize, [Out] byte[] output, int outputSize, out int returned, IntPtr overlapped);
}
