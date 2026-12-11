using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class SettingsMigration
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    internal const int MaxSettingsBytes = 8 * 1024 * 1024;

    private static string ReadText(string path)
    {
        using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        return ReadText(stream);
    }

    // Shared bounded reader; tests can model short reads and a changing
    // length without depending on a concurrent writer or a real network file.
    internal static string ReadText(Stream stream)
    {
        long length=stream.Length;
        if (length<0 || length>MaxSettingsBytes) throw new InvalidDataException("Settings file is too large or has an invalid length.");
        var bytes=new byte[(int)length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte()!=-1) throw new InvalidDataException("Settings file changed while being read.");
        return DecodeSettings(bytes);
    }

    // StreamReader's default UTF encodings substitute replacement characters
    // for malformed bytes. Never silently change command paths or arguments.
    // Preserve the legacy BOM detection order (UTF-32 before UTF-16).
    internal static string DecodeSettings(ReadOnlySpan<byte> bytes)
    {
        Encoding encoding=new UTF8Encoding(false,true);
        int offset=0;
        if (bytes.StartsWith(new byte[]{0xFF,0xFE,0x00,0x00}))
        { encoding=new UTF32Encoding(false,false,true);offset=4; }
        else if (bytes.StartsWith(new byte[]{0x00,0x00,0xFE,0xFF}))
        { encoding=new UTF32Encoding(true,false,true);offset=4; }
        else if (bytes.StartsWith(new byte[]{0xFF,0xFE}))
        { encoding=new UnicodeEncoding(false,false,true);offset=2; }
        else if (bytes.StartsWith(new byte[]{0xFE,0xFF}))
        { encoding=new UnicodeEncoding(true,false,true);offset=2; }
        else if (bytes.StartsWith(new byte[]{0xEF,0xBB,0xBF})) offset=3;
        try { return encoding.GetString(bytes[offset..]); }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("Settings file contains invalid Unicode bytes.",ex);
        }
    }

    public static List<Command> Read(string path) => Parse(ReadText(path));

    internal sealed record ImportResult(List<Command> Commands,int SkippedInvalid);

    internal static ImportResult ReadForImport(string path) => ParseForImport(ReadText(path));

    public static List<Command> Parse(string json) => ParseForImport(json).Commands;

    internal static ImportResult ParseForImport(string json) =>
        ParseForImportCore(json,element=>element.Deserialize<Command>(Options));

    internal static ImportResult ParseForImportCore(string json,Func<JsonElement,Command?> deserialize)
    {
        using var document=JsonDocument.Parse(json);
        var entries=CommandArray(document.RootElement);
        var valid=new List<Command>();
        int skipped=0;
        foreach (var element in entries.EnumerateArray())
        {
            if (IsInvalidSettingsObject(element))
            { skipped++;continue; }
            Command? command;
            try { command=deserialize(element); }
            catch (JsonException) { skipped++;continue; }
            catch (InvalidOperationException) { skipped++;continue; } // deferred JSON string decoding
            if (command==null || !IsValidCommand(command)) { skipped++;continue; }
            valid.Add(Normalize(command));
        }
        return new(valid,skipped);
    }

    private static JsonElement CommandArray(JsonElement root)
    {
        if (root.ValueKind==JsonValueKind.Array) return root;
        if (root.ValueKind==JsonValueKind.Object)
        {
            // Reject duplicate command containers rather than guessing which is authoritative.
            try
            {
                var matches=root.EnumerateObject().Where(p=>p.Name.Equals("Commands",StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length==1 && matches[0].Value.ValueKind==JsonValueKind.Array)
                    return matches[0].Value;
            }
            catch (InvalidOperationException ex)
            {
                // JsonDocument validates escape syntax before decoding names;
                // an unpaired surrogate can fail only when Name is accessed.
                throw new InvalidDataException("Invalid Unicode in the settings object property name.",ex);
            }
        }
        throw new InvalidDataException("This file must contain one Runner command array.");
    }

    private static bool IsInvalidSettingsObject(JsonElement element)
    {
        if (element.ValueKind!=JsonValueKind.Object) return true;
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { return element.EnumerateObject().Any(p=>!seen.Add(p.Name)); }
        catch (InvalidOperationException)
        {
            // An undecodable property name is just as invalid as a duplicate.
            // Reject only this record during import and reject the entire
            // persisted payload during save verification.
            return true;
        }
    }

    private static Settings DeserializeSaved(string json,Func<JsonElement,Settings?> deserialize)
    {
        // Match Flow's JsonStorage<Settings> loader, not the permissive importer.
        // An array or a lower-case "commands" key is not a valid host payload.
        using var document=JsonDocument.Parse(json);
        var root=document.RootElement;
        if (IsInvalidSettingsObject(root) ||
            !root.TryGetProperty("Commands",out var entries) || entries.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("Invalid host settings object.");
        foreach (var entry in entries.EnumerateArray())
            if (IsInvalidSettingsObject(entry))
                throw new InvalidDataException("Invalid or ambiguous saved command.");
        Settings loaded;
        try
        {
            loaded=deserialize(root)
                ?? throw new InvalidDataException("No host settings found.");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException("Invalid Unicode or value in saved settings.",ex);
        }
        if (loaded.Commands==null) throw new InvalidDataException("No saved commands found.");
        return loaded;
    }

    internal static bool IsValidCommand(Command command) =>
        CommandSearch.IsValidShortcut(command.Shortcut) && !string.IsNullOrWhiteSpace(command.Path) &&
        command.Path.IndexOf('\0')<0 &&
        IsValidTargetPath(command.Path) &&
        (command.WorkingDirectory?.IndexOf('\0')??-1)<0 && !HasDecodedNul(command.WorkingDirectory) &&
        (command.ArgumentsFormat?.IndexOf('\0')??-1)<0 &&
        (command.MonitorDevice?.IndexOf('\0')??-1)<0 &&
        (command.CustomIconPath?.IndexOf('\0')??-1)<0 && !HasDecodedNul(command.CustomIconPath);

    private static bool IsValidTargetPath(string configured)
    {
        var normalized=ExecutablePathResolver.NormalizeDirectory(configured);
        return !string.IsNullOrWhiteSpace(normalized) && normalized.IndexOf('\0')<0;
    }

    private static bool HasDecodedNul(string? configured) =>
        ExecutablePathResolver.NormalizeDirectory(configured).IndexOf('\0')>=0;

    // Reject malformed or oversized settings before writing to host storage.
    // The default JSON encoder replaces unpaired UTF-16 surrogates, so a
    // post-write comparison alone cannot prevent an altered file on disk.
    internal static void ValidateSavePayload(Settings settings)
    {
        var strict=new UTF8Encoding(false,true);
        void ValidateText(string? value,string field)
        {
            if (value==null) return;
            try { strict.GetByteCount(value); }
            catch (EncoderFallbackException ex)
            { throw new InvalidDataException("Invalid Unicode in command field "+field+". Correct the text before saving.",ex); }
        }
        if (settings.Commands==null)
            throw new InvalidDataException("Settings must contain a command collection.");
        foreach (var command in settings.Commands)
        {
            if (command==null) throw new InvalidDataException("Settings cannot contain a null command.");
            if (!Enum.IsDefined(command.WindowPlacement) || !Enum.IsDefined(command.IconMode))
                throw new InvalidDataException("Settings cannot contain an unknown placement or icon mode.");
            ValidateText(command.Shortcut,nameof(Command.Shortcut));
            ValidateText(command.Description,nameof(Command.Description));
            ValidateText(command.Path,nameof(Command.Path));
            ValidateText(command.WorkingDirectory,nameof(Command.WorkingDirectory));
            ValidateText(command.ArgumentsFormat,nameof(Command.ArgumentsFormat));
            ValidateText(command.MonitorDevice,nameof(Command.MonitorDevice));
            ValidateText(command.CustomIconPath,nameof(Command.CustomIconPath));
        }
        if (JsonSerializer.SerializeToUtf8Bytes(settings,new JsonSerializerOptions{WriteIndented=true}).Length>MaxSettingsBytes)
            throw new InvalidDataException("Settings exceed the supported 8 MB size. Reduce the configuration before saving.");
    }

    internal static IEqualityComparer<Command> ImportComparer {get;}=new ImportCommandComparer();

    private sealed class ImportCommandComparer : IEqualityComparer<Command>
    {
        public bool Equals(Command? a,Command? b)=>ReferenceEquals(a,b) || SameForImport(a,b);
        public int GetHashCode(Command c)
        {
            var hash=new HashCode();
            hash.Add(c.Shortcut,StringComparer.OrdinalIgnoreCase);
            hash.Add(c.Description);hash.Add(c.Path);hash.Add(c.ArgumentsFormat);
            hash.Add(c.RunAsAdministrator);hash.Add(c.WorkingDirectory);hash.Add(c.WindowPlacement);
            hash.Add(c.MonitorDevice);hash.Add(c.MoveExistingWindow);hash.Add(c.HideConsoleWindow);
            hash.Add(c.IconMode);hash.Add(c.CustomIconPath);
            return hash.ToHashCode();
        }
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
    internal static bool VerifySaved(string path, IReadOnlyList<Command> expected,
        bool? includeKeywordMatch=null,bool? prioritizeExactShortcuts=null) =>
        VerifySavedCore(()=>ReadText(path),expected,null,includeKeywordMatch,prioritizeExactShortcuts);

    // Share persistence verification with deterministic failure fixtures.
    internal static bool VerifySavedCore(Func<string> read,IReadOnlyList<Command> expected,
        Func<JsonElement,Settings?>? deserialize=null,bool? includeKeywordMatch=null,bool? prioritizeExactShortcuts=null)
    {
        try
        {
            // Do not filter or normalize the persisted payload: otherwise an extra
            // invalid entry or incorrect enum could be mistaken for a successful save.
            var actual = DeserializeSaved(read(),deserialize ?? (root=>root.Deserialize<Settings>()));
            return actual.Commands.Count == expected.Count && actual.Commands.Zip(expected, SameCommand).All(equal => equal) &&
                (!includeKeywordMatch.HasValue || actual.IncludeKeywordMatch==includeKeywordMatch.Value) &&
                (!prioritizeExactShortcuts.HasValue || actual.PrioritizeExactShortcuts==prioritizeExactShortcuts.Value);
        }
        catch (InvalidDataException) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (JsonException) { return false; }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
        catch (System.Security.SecurityException) { return false; }
    }

    public static string? FindLegacyFile(string? currentSettingsDirectory) =>
        FindLegacyFile(currentSettingsDirectory,File.Exists,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    internal static string? FindLegacyFile(string? currentSettingsDirectory,Func<string,bool> exists,
        string applicationData,string localApplicationData,Func<string,string?>? parentDirectory=null)
    {
        // Host metadata and special-folder APIs may provide empty or malformed
        // roots. Never look for migration data relative to the process cwd.
        static bool UsableRoot(string? path) => !string.IsNullOrWhiteSpace(path) &&
            path.IndexOf('\0')<0 && Path.IsPathFullyQualified(path);
        string? Probe(string? root,params string[] parts)
        {
            if (!UsableRoot(root)) return null;
            try
            {
                var candidate=Path.Combine(new[]{root!}.Concat(parts).ToArray());
                return exists(candidate)?candidate:null;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or
                UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
            { return null; }
        }

        string? parent=null;
        if (UsableRoot(currentSettingsDirectory))
        {
            try { parent=(parentDirectory ?? Path.GetDirectoryName)(Path.TrimEndingDirectorySeparator(currentSettingsDirectory!)); }
            catch (Exception ex) when (ex is ArgumentException or IOException or
                UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException) { }
        }
        return Probe(parent,"Wox.Plugin.Runner","Settings.json")
            ?? Probe(parent,"Wox.Plugin.Runner","Settings","commands.json")
            ?? Probe(applicationData,"FlowLauncher","Settings","Plugins","Wox.Plugin.Runner","Settings.json")
            ?? Probe(localApplicationData,"Wox.Plugin.Runner","commands.json");
    }
}
