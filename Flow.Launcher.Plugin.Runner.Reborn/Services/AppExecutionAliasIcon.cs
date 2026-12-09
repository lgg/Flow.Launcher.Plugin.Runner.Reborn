using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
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

    private static string? GetLogo(string aumid)
    {
        // WinRT can complete asynchronously. Run the entire operation on a
        // worker to avoid depending on the caller's WPF synchronization context.
        // Query/preview callers have a bounded wait; the existing automatic cache
        // also bounds retries on temporarily unavailable registrations.
        try
        {
            return Task.Run(async () =>
            {
                var app = AppInfo.GetFromAppUserModelId(aumid);
                if (app == null || !string.Equals(app.AppUserModelId, aumid, StringComparison.OrdinalIgnoreCase))
                    return null;
                using var random = await app.DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64)).OpenReadAsync();
                if (random.Size == 0 || random.Size > MaxLogoBytes) return null;
                using var stream = random.AsStreamForRead();
                return EncodeLogo(stream);
            }).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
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
            var frame = decoder.Frames[best];
            // Normalize to a bounded PNG so both the Flow host and WPF preview
            // receive the same icon, independent of the original asset format.
            double scale = Math.Min(1d, 64d / Math.Max(frame.PixelWidth, frame.PixelHeight));
            BitmapSource bitmap = scale < 1d
                ? new TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(scale, scale)) : frame;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var png = new MemoryStream();
            encoder.Save(png);
            return DataPrefix + Convert.ToBase64String(png.ToArray());
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or
            InvalidOperationException or FormatException or COMException) { return null; }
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
