using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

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

    [Fact]
    public void LogoIsBoundedFrozenAndSharedWithSettingsPreview()
    {
        FlowHostFixture.Sta(() =>
        {
            var original = BitmapSource.Create(128, 64, 96, 96, PixelFormats.Bgra32, null,
                new byte[128 * 64 * 4], 128 * 4);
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
            Assert.True(preview.IsFrozen);
            Assert.Null(AppExecutionAliasIcon.DecodeLogo(AppExecutionAliasIcon.DataPrefix + "!"));
            Assert.Null(AppExecutionAliasIcon.EncodeLogo(new MemoryStream(new byte[] { 1, 2, 3 })));
        });
    }
}
