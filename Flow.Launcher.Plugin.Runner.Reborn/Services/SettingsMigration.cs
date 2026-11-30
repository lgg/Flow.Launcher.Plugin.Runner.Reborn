using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class SettingsMigration
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static List<Command> Read(string path)
    {
        if (new FileInfo(path).Length > 8 * 1024 * 1024) throw new InvalidDataException("Settings file is too large.");
        return Parse(File.ReadAllText(path));
    }

    public static List<Command> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object &&
            !root.EnumerateObject().Any(p => p.Name.Equals("Commands", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("This file does not contain Runner commands.");
        var commands = root.ValueKind == JsonValueKind.Array
            ? JsonSerializer.Deserialize<List<Command>>(json, Options)
            : JsonSerializer.Deserialize<Settings>(json, Options)?.Commands?.ToList();
        if (commands == null) throw new InvalidDataException("No commands found.");
        return commands.Where(c => c != null && !string.IsNullOrWhiteSpace(c.Shortcut) &&
            !string.IsNullOrWhiteSpace(c.Path)).ToList();
    }

    public static bool SameCommand(Command? a, Command? b) =>
        a != null && b != null &&
        string.Equals(a.Shortcut, b.Shortcut, StringComparison.OrdinalIgnoreCase) &&
        a.Description == b.Description && a.Path == b.Path && a.ArgumentsFormat == b.ArgumentsFormat &&
        a.RunAsAdministrator == b.RunAsAdministrator && a.WorkingDirectory == b.WorkingDirectory &&
        a.WindowPlacement == b.WindowPlacement && a.MonitorDevice == b.MonitorDevice &&
        a.MoveExistingWindow == b.MoveExistingWindow && a.HideConsoleWindow == b.HideConsoleWindow &&
        a.IconMode == b.IconMode && a.CustomIconPath == b.CustomIconPath;

    public static string? FindLegacyFile(string? currentSettingsDirectory)
    {
        if (!string.IsNullOrWhiteSpace(currentSettingsDirectory))
        {
            var parent = Path.GetDirectoryName(currentSettingsDirectory);
            if (!string.IsNullOrWhiteSpace(parent))
            {
                var sibling = Path.Combine(parent, "Wox.Plugin.Runner", "Settings.json");
                if (File.Exists(sibling)) return sibling;
            }
        }
        var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "FlowLauncher", "Settings", "Plugins", "Wox.Plugin.Runner", "Settings.json");
        if (File.Exists(standard)) return standard;
        return null;
    }
}
