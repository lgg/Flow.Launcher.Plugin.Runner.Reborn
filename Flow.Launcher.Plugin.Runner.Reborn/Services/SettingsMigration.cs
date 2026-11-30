using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class SettingsMigration
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private const int MaxSettingsBytes = 8 * 1024 * 1024;

    private static string ReadText(string path)
    {
        using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if (stream.Length > MaxSettingsBytes) throw new InvalidDataException("Settings file is too large.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static List<Command> Read(string path) => Parse(ReadText(path));

    internal sealed record ImportResult(List<Command> Commands,int SkippedInvalid);

    internal static ImportResult ReadForImport(string path) => ParseForImport(ReadText(path));

    public static List<Command> Parse(string json) => ParseForImport(json).Commands;

    internal static ImportResult ParseForImport(string json)
    {
        var raw = Deserialize(json);
        var valid = raw.Where(c => c != null && !string.IsNullOrWhiteSpace(c.Shortcut) &&
            !string.IsNullOrWhiteSpace(c.Path)).Select(c => Normalize(c!)).ToList();
        return new(valid,raw.Count-valid.Count);
    }

    private static List<Command?> Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object &&
            !root.EnumerateObject().Any(p => p.Name.Equals("Commands", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("This file does not contain Runner commands.");
        var commands = root.ValueKind == JsonValueKind.Array
            ? JsonSerializer.Deserialize<List<Command?>>(json, Options)
            : JsonSerializer.Deserialize<Settings>(json, Options)?.Commands?.Cast<Command?>().ToList();
        if (commands == null) throw new InvalidDataException("No commands found.");
        return commands;
    }

    internal static Command Normalize(Command command)
    {
        command.Shortcut ??= "";
        command.Description ??= "";
        command.Path ??= "";
        command.WorkingDirectory ??= "";
        command.ArgumentsFormat ??= "";
        command.CustomIconPath ??= "";
        command.MonitorDevice ??= "";
        if (!Enum.IsDefined(command.WindowPlacement)) command.WindowPlacement = PlacementMode.SystemDefault;
        if (!Enum.IsDefined(command.IconMode)) command.IconMode = CommandIconMode.Automatic;
        return command;
    }

    // Saving/editing must preserve spelling and case; only import deduplication
    // uses case-insensitive shortcuts because command matching is case-insensitive.
    public static bool SameCommand(Command? a, Command? b) => Compare(a, b, StringComparison.Ordinal);
    public static bool SameForImport(Command? a, Command? b) => Compare(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool Compare(Command? a, Command? b, StringComparison comparison) =>
        a != null && b != null &&
        string.Equals(a.Shortcut, b.Shortcut, comparison) &&
        a.Description == b.Description && a.Path == b.Path && a.ArgumentsFormat == b.ArgumentsFormat &&
        a.RunAsAdministrator == b.RunAsAdministrator && a.WorkingDirectory == b.WorkingDirectory &&
        a.WindowPlacement == b.WindowPlacement && a.MonitorDevice == b.MonitorDevice &&
        a.MoveExistingWindow == b.MoveExistingWindow && a.HideConsoleWindow == b.HideConsoleWindow &&
        a.IconMode == b.IconMode && a.CustomIconPath == b.CustomIconPath;

    // Flow 2.1.4's synchronous storage API logs and swallows I/O exceptions.
    // Confirm the actual persisted payload before declaring the operation successful.
    internal static bool VerifySaved(string path, IReadOnlyList<Command> expected)
    {
        try
        {
            // Do not filter or normalize the persisted payload: otherwise an extra
            // invalid entry or incorrect enum could be mistaken for a successful save.
            var actual = Deserialize(ReadText(path));
            return actual.Count == expected.Count && actual.Zip(expected, SameCommand).All(equal => equal);
        }
        catch (InvalidDataException) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (JsonException) { return false; }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    public static string? FindLegacyFile(string? currentSettingsDirectory)
    {
        if (!string.IsNullOrWhiteSpace(currentSettingsDirectory))
        {
            var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(currentSettingsDirectory));
            if (!string.IsNullOrWhiteSpace(parent))
            {
                var sibling = Path.Combine(parent, "Wox.Plugin.Runner", "Settings.json");
                if (File.Exists(sibling)) return sibling;
                var older = Path.Combine(parent,"Wox.Plugin.Runner","Settings","commands.json");
                if (File.Exists(older)) return older;
            }
        }
        var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "FlowLauncher", "Settings", "Plugins", "Wox.Plugin.Runner", "Settings.json");
        if (File.Exists(standard)) return standard;
        var legacyWox = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Wox.Plugin.Runner","commands.json");
        return File.Exists(legacyWox) ? legacyWox : null;
    }
}
