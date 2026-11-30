using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class ExecutablePathResolver
{
    private static readonly string[] DefaultExtensions = { ".exe", ".com", ".bat", ".cmd" };

    public static string Normalize(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        return Environment.ExpandEnvironmentVariables(text);
    }

    public static bool IsUrl(string path) =>
        !Path.IsPathRooted(path) && Uri.TryCreate(path, UriKind.Absolute, out var uri) && !uri.IsFile;

    public static bool CanResolve(string? path) => Resolve(path) != null;

    public static string? Resolve(string? path)
    {
        try { return ResolveCore(path); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string? ResolveCore(string? path)
    {
        var candidate = Normalize(path);
        if (string.IsNullOrWhiteSpace(candidate)) return null;
        if (IsUrl(candidate)) return candidate;
        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && uri.IsFile && candidate.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            candidate = uri.LocalPath;
        // Never resolve an unqualified executable from the plugin host's mutable working directory.
        if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate))
            return Path.GetFullPath(candidate);
        if (Path.IsPathRooted(candidate) || !string.IsNullOrEmpty(Path.GetDirectoryName(candidate))) return null;
        var extensions = Path.HasExtension(candidate) ? Array.Empty<string>() :
            (Environment.GetEnvironmentVariable("PATHEXT") ?? string.Join(";", DefaultExtensions))
                .Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var directory in SearchDirectories())
        {
            try
            {
                var full = Path.Combine(directory, candidate);
                if (File.Exists(full)) return Path.GetFullPath(full);
                foreach (var extension in extensions)
                {
                    var extended = full + "." + extension.Trim().TrimStart('.');
                    if (File.Exists(extended)) return Path.GetFullPath(extended);
                }
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }
        return null;
    }

    private static IEnumerable<string> SearchDirectories() =>
        new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) }
            .Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps") })
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            .Select(Normalize).Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase);

    public static string? WorkingDirectory(string? configured, string executable, Func<string?> explorer)
    {
        var path = Normalize(configured);
        if (string.Equals(path, "{explorer}", StringComparison.OrdinalIgnoreCase)) path = Normalize(explorer());
        if (!string.IsNullOrWhiteSpace(path)) return path;
        return IsUrl(executable) ? null : Path.GetDirectoryName(executable);
    }
}
