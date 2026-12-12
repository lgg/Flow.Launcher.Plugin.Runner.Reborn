using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

using System.Threading;
using System.Threading.Tasks;

namespace RunnerReborn.Tests;

public class AppExecutionAliasIconTests
{
    private static byte[] Payload(string family, string app, uint version = 3, uint tag = AppExecutionAliasIcon.AliasTag)
    {
        byte[] fields = Encoding.Unicode.GetBytes(family + "\0" + app + "\0C:\\Package\\app.exe\0" + "0\0");
        var data = new byte[12 + fields.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, tag);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), (ushort)(data.Length - 8));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), version);
        fields.CopyTo(data, 12);
        return data;
    }

    [Theory]
    [InlineData("Vendor.TerminalStable_abc", "App")]
    [InlineData("Vendor.TerminalPreview_abc", "App")]
    [InlineData("Other.PackagedApp_xyz", "SecondApplication")]
    public void IdentityComesFromTheActualAlias(string family, string app)
    {
        string id = family + "!" + app;
        Assert.Equal(id, AppExecutionAliasIcon.ReadAumid(Payload(family, id)));
    }

    [Theory]
    [InlineData("wrong-tag")]
    [InlineData("unknown-version")]
    [InlineData("short-header")]
    [InlineData("truncated")]
    [InlineData("wrong-length")]
    [InlineData("odd-length")]
    [InlineData("wrong-family")]
    [InlineData("missing-app")]
    [InlineData("double-bang")]
    [InlineData("unterminated")]
    [InlineData("invalid-utf16")]
    public void UnrecognizedOrMalformedPayloadNeverGuessesAnApplication(string mode)
    {
        const string family = "Vendor.App_abc";
        byte[] data = Payload(family, family + "!App");
        switch (mode)
        {
            case "wrong-tag": data = Payload(family, family + "!App", tag: 0xA000000C); break;
            case "unknown-version": data = Payload(family, family + "!App", version: 4); break;
            case "short-header": data = data[..8]; break;
            case "truncated": data = data[..^2]; break;
            case "wrong-length": data[4] = 0; break;
            case "odd-length": data = data[..^1]; BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), (ushort)(data.Length - 8)); break;
            case "wrong-family": data = Payload(family, "Other.App_abc!App"); break;
            case "missing-app": data = Payload(family, family + "!"); break;
            case "double-bang": data = Payload(family, family + "!App!Other"); break;
            case "unterminated": data[^2] = 65; break;
            case "invalid-utf16": data[12] = 0; data[13] = 0xD8; break;
        }
        Assert.Null(AppExecutionAliasIcon.ReadAumid(data));
    }

    [Fact]
    public void OrdinaryExecutableAndUnavailablePackageHaveDistinctFallbacks()
    {
        const string path = @"C:\fixture\app.exe";
        Assert.Equal(path, AppExecutionAliasIcon.Resolve(path, _ => null,
            _ => throw new InvalidOperationException("No package lookup for a regular file")));
        Assert.Equal(CommandIconService.DefaultIcon,
            AppExecutionAliasIcon.Resolve(path, _ => "Vendor.App_abc!App", _ => null));
        Assert.Null(AppExecutionAliasIcon.ReadAliasIdentity(Path.Combine(Environment.SystemDirectory, "cmd.exe")));
    }

    [Fact]
    public void AutomaticCacheUsesResolvedIdentityAndRefreshesAfterExpiry()
    {
        const string path = @"C:\fixture\wt.exe";
        var cache = new CommandIconService.AutomaticIconCache();
        var command = new Command { Path = "wt.exe" };
        string active = "Vendor.Stable_abc!App";
        int calls = 0;
        string Icon(string file) => AppExecutionAliasIcon.Resolve(file, _ => active, id => { calls++; return id; });
        Assert.Equal(active, cache.Resolve(command, 0, (_, _) => path, Icon));
        active = "Vendor.Preview_abc!App";
        Assert.Equal("Vendor.Stable_abc!App", cache.Resolve(command, 14999, (_, _) => path, Icon));
        Assert.Equal(active, cache.Resolve(command, 15000, (_, _) => path, Icon));
        Assert.Equal(2, calls);
        Assert.Equal("Images/globe.png", cache.Resolve(new Command { Path = "web" }, 0,
            (_, _) => "https://example.com", Icon));
        Assert.Equal(2, calls);
    }

    private static byte[] CreatePixels(int width, int height, int left, int top,
        int contentWidth, int contentHeight, byte alpha = 255)
    {
        var pixels = new byte[width * height * 4];
        for (int y = top; y < top + contentHeight; y++)
        for (int x = left; x < left + contentWidth; x++)
        {
            int offset = (y * width + x) * 4;
            pixels[offset] = 128;
            pixels[offset + 1] = 64;
            pixels[offset + 2] = 32;
            pixels[offset + 3] = alpha;
        }
        return pixels;
    }

    [Theory]
    [InlineData(64, 64, 20, 24, 24, 12, 96, 64, 32)]
    [InlineData(16, 16, 0, 0, 16, 16, 96, 64, 64)]
    [InlineData(64, 64, 0, 0, 64, 64, 300, 64, 64)]
    [InlineData(128, 128, 17, 9, 20, 40, 192, 32, 64)]
    [InlineData(64, 64, 0, 0, 64, 64, 96, 64, 64)]
    [InlineData(256, 1, 0, 0, 256, 1, 96, 64, 1)]
    [InlineData(1, 256, 0, 0, 1, 256, 96, 1, 64)]
    public void IconOccupiesCanonicalLogicalSizeWithoutTransparentOuterPadding(
        int width, int height, int left, int top, int contentWidth, int contentHeight,
        int dpi, int expectedWidth, int expectedHeight)
    {
        FlowHostFixture.Sta(() =>
        {
            var source = BitmapSource.Create(width, height, dpi, dpi, PixelFormats.Bgra32, null,
                CreatePixels(width, height, left, top, contentWidth, contentHeight), width * 4);
            var result = Assert.IsAssignableFrom<BitmapSource>(AppExecutionAliasIcon.NormalizeLogo(source));
            Assert.Equal(expectedWidth, result.PixelWidth);
            Assert.Equal(expectedHeight, result.PixelHeight);
            Assert.Equal(96d, result.DpiX, 2);
            Assert.Equal(96d, result.DpiY, 2);
            Assert.Equal(expectedWidth, result.Width, 2);
            Assert.Equal(expectedHeight, result.Height, 2);
            Assert.True(result.IsFrozen);
            var data = new byte[result.PixelWidth * result.PixelHeight * 4];
            result.CopyPixels(data, result.PixelWidth * 4, 0);
            Assert.Equal((byte)255, data[3]);
            Assert.Equal((byte)255, data[^1]);
        });
    }

    [Fact]
    public void TransparentImageFallsBackInsteadOfPublishingAnInvisibleIcon()
    {
        FlowHostFixture.Sta(() =>
        {
            var source = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null,
                new byte[16 * 16 * 4], 16 * 4);
            Assert.Null(AppExecutionAliasIcon.NormalizeLogo(source));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var input = new MemoryStream();
            encoder.Save(input);
            input.Position = 0;
            Assert.Null(AppExecutionAliasIcon.EncodeLogo(input));
        });
    }

    [Fact]
    public void NormalizationPreservesInternalTransparencyAndFaintEdges()
    {
        FlowHostFixture.Sta(() =>
        {
            var data = CreatePixels(70, 70, 3, 3, 64, 64);
            int center = (35 * 70 + 35) * 4;
            data[center + 3] = 0;
            data[(3 * 70 + 3) * 4 + 3] = 1;
            var source = BitmapSource.Create(70, 70, 192, 192, PixelFormats.Bgra32, null, data, 70 * 4);
            var result = Assert.IsAssignableFrom<BitmapSource>(AppExecutionAliasIcon.NormalizeLogo(source));
            var output = new byte[64 * 64 * 4];
            result.CopyPixels(output, 64 * 4, 0);
            Assert.Equal((byte)1, output[3]);
            Assert.Equal((byte)0, output[(32 * 64 + 32) * 4 + 3]);
            Assert.Equal((byte)255, output[^1]);
        });
    }

    [Fact]
    public void OversizedImageIsRejectedBeforeCopyingPixels()
    {
        FlowHostFixture.Sta(() =>
        {
            var source = BitmapSource.Create(4097, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[4097 * 4], 4097 * 4);
            Assert.Null(AppExecutionAliasIcon.NormalizeLogo(source));
        });
    }

    [Fact]
    public void LogoIsBoundedFrozenAndSharedWithSettingsPreview()
    {
        FlowHostFixture.Sta(() =>
        {
            var original = BitmapSource.Create(128, 64, 96, 96, PixelFormats.Bgra32, null,
                CreatePixels(128, 64, 0, 0, 128, 64), 128 * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(original));
            using var input = new MemoryStream();
            encoder.Save(input);
            input.Position = 0;
            var uri = Assert.IsType<string>(AppExecutionAliasIcon.EncodeLogo(input));
            Assert.StartsWith(AppExecutionAliasIcon.DataPrefix, uri);
            var preview = Assert.IsAssignableFrom<BitmapSource>(CommandIconService.PreviewCore(uri,
                @"C:\fixture", _ => throw new InvalidOperationException("Must not treat inline PNG as a path")));
            Assert.Equal(64, preview.PixelWidth);
            Assert.Equal(32, preview.PixelHeight);
            Assert.InRange(preview.Width, 63.9, 64.1);
            Assert.InRange(preview.Height, 31.9, 32.1);
            Assert.True(preview.IsFrozen);
            Assert.Null(AppExecutionAliasIcon.DecodeLogo(AppExecutionAliasIcon.DataPrefix + "!"));
            Assert.Null(AppExecutionAliasIcon.EncodeLogo(new MemoryStream(new byte[] { 1, 2, 3 })));
        });
    }

    [Fact]
    public async Task LogoWorkersShareIdentityAndHaveHardConcurrencyLimit()
    {
        var coordinator=new AppExecutionAliasIcon.LogoWorkCoordinator();
        var completion=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls=0;
        Task<string?> Load(){Interlocked.Increment(ref calls);return completion.Task;}
        var first=coordinator.GetAsync("same",Load,TimeSpan.FromSeconds(5));
        var duplicate=coordinator.GetAsync("SAME",Load,TimeSpan.FromSeconds(5));
        var other=new[]{coordinator.GetAsync("2",Load,TimeSpan.FromSeconds(5)),coordinator.GetAsync("3",Load,TimeSpan.FromSeconds(5)),coordinator.GetAsync("4",Load,TimeSpan.FromSeconds(5))};
        try
        {
            Assert.Null(await coordinator.GetAsync("overflow",Load,TimeSpan.FromSeconds(5)));
            Assert.Null(await coordinator.GetAsync("same",Load,TimeSpan.FromMilliseconds(10)));
            completion.SetResult("icon");
            Assert.Equal("icon",await first);Assert.Equal("icon",await duplicate);
            foreach(var task in other)Assert.Equal("icon",await task);
            Assert.Equal(4,calls);
            Assert.Equal("fresh",await coordinator.GetAsync("overflow",()=>Task.FromResult<string?>("fresh"),TimeSpan.FromSeconds(5)));
        }
        finally {completion.TrySetResult(null);}
    }
}
