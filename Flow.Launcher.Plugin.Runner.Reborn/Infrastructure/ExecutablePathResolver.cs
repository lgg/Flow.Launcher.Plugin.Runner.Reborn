using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class ExecutablePathResolver
{
    private static readonly ResolutionOperations NativeResolution = new();
    private static readonly string[] DefaultExtensions = { ".exe", ".com", ".bat", ".cmd" };

    internal static string UnquoteLiteralPath(string? value)
    {
        var text = (value ?? "").Trim();
        return text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1] : text;
    }

    public static string Normalize(string? value)
    {
        var text = UnquoteLiteralPath(value);
        // ExpandEnvironmentVariables crosses a native string boundary on Windows.
        // Preserve invalid input for callers to reject; never truncate it into a valid path.
        if (text.IndexOf('\0')>=0) return text;
        // Percent-encoded URL text is not an environment-variable path.
        // Leave an already absolute non-file URI untouched.
        return IsUrl(text) || (text.StartsWith("file:",StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(text,UriKind.Absolute,out _))
            ? text : Environment.ExpandEnvironmentVariables(text);
    }

    public static bool IsUrl(string path) =>
        !string.IsNullOrWhiteSpace(path) && path.IndexOf('\0')<0 && !Path.IsPathRooted(path) &&
        !(path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':') &&
        Uri.TryCreate(path, UriKind.Absolute, out var uri) && !uri.IsFile;

    public static bool CanResolve(string? path, string? workingDirectory = null) =>
        Resolve(path, workingDirectory) != null;

    public static string? Resolve(string? path, string? workingDirectory = null, bool allowRemote = true, bool workingDirectoryIsLiteral = false) =>
        ResolveWith(path,workingDirectory,allowRemote,workingDirectoryIsLiteral,NativeResolution);

    // Launch captures both templates before asynchronous Explorer discovery.
    // The captured executable text may itself contain literal percent signs
    // or significant whitespace; do not normalize it a second time.
    internal static string? ResolveCaptured(string path,string directory) =>
        ResolveWith(path,directory,true,true,NativeResolution,pathIsNormalized:true);

    internal sealed class ResolutionOperations
    {
        internal Func<string,bool> Exists {get;init;} = File.Exists;
        internal Func<string,bool> IsRemote {get;init;} = IsRemotePath;
        internal Func<string,string> FullPath {get;init;} = Path.GetFullPath;
        internal Func<string,string,string> FullPathRelative {get;init;} = Path.GetFullPath;
        internal Func<IEnumerable<string>> Directories {get;init;} = SearchDirectories;
        internal Func<string,bool,string?> RegisteredApp {get;init;} = FindRegisteredApp;
        internal Func<string?> PathExtensions {get;init;} = ()=>Environment.GetEnvironmentVariable("PATHEXT");
    }

    internal static string? ResolveWith(string? path,string? workingDirectory,bool allowRemote,
        bool workingDirectoryIsLiteral,ResolutionOperations ops,bool pathIsNormalized=false)
    {
        try { return ResolveCore(path,workingDirectory,allowRemote,workingDirectoryIsLiteral,ops,pathIsNormalized); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (SecurityException) { return null; }
    }

    internal static string[] Extensions(string? value)
    {
        var extensions = (value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(ext => "." + ext.Trim().TrimStart('.'))
            .Where(ext => ext.Length > 1 && ext.Skip(1).All(char.IsLetterOrDigit))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return extensions.Length == 0 ? DefaultExtensions.ToArray() : extensions;
    }

    private static string? ResolveCore(string? path, string? workingDirectory,bool allowRemote,bool workingDirectoryIsLiteral,ResolutionOperations ops,bool pathIsNormalized)
    {
        var candidate = pathIsNormalized ? path ?? "" : Normalize(path);
        if (string.IsNullOrWhiteSpace(candidate) || candidate.IndexOf('\0')>=0) return null;
        if (IsUrl(candidate)) return candidate;
        if (candidate.StartsWith("file:",StringComparison.OrdinalIgnoreCase))
        {
            // A malformed/relative file URI is not an executable name, nor
            // an App Paths registration. Accept only a fully qualified decoded path.
            if (!Uri.TryCreate(candidate,UriKind.Absolute,out var uri) || !uri.IsFile) return null;
            candidate=uri.LocalPath;
            if (!Path.IsPathFullyQualified(candidate)) return null;
        }
        // A syntactically valid file URI may decode a percent-escaped NUL.
        // Validate the actual filesystem string before any drive or file probe.
        if (string.IsNullOrWhiteSpace(candidate) || candidate.IndexOf('\0')>=0) return null;
        // PATHEXT is needed only after an exact extensionless probe misses.
        // Capture it once per resolution, and preserve the standard Windows
        // fallback if reading the process environment fails.
        string[]? extensions=Path.HasExtension(candidate)?Array.Empty<string>():null;
        string[] GetExtensions()
        {
            if (extensions!=null) return extensions;
            try { return extensions=Extensions(ops.PathExtensions()); }
            catch (Exception ex) when (IsResolutionFailure(ex))
            { return extensions=DefaultExtensions.ToArray(); }
        }

        string? Find(string full)
        {
            if (!IsUsableSearchDirectory(full) || (!allowRemote && ops.IsRemote(full))) return null;
            string? Checked(string file)
            {
                // An inaccessible extensionless file or one broken PATHEXT
                // candidate must not mask another executable in the same folder.
                try
                {
                    if (!ops.Exists(file)) return null;
                    return ValidateCanonicalPath(file,ops.FullPath(file),allowRemote,ops.IsRemote);
                }
                catch (Exception ex) when (IsResolutionFailure(ex)) { return null; }
            }
            var exact=Checked(full);
            if (exact!=null) return exact;
            foreach (var extension in GetExtensions())
            {
                var resolved=Checked(full+extension);
                if (resolved!=null) return resolved;
            }
            return null;
        }

        if (Path.IsPathFullyQualified(candidate)) return Find(candidate);
        if (Path.IsPathRooted(candidate)) return null; // Reject drive-relative paths such as C:foo.
        if (candidate.Contains(':')) return null; // No alternate-stream or malformed protocol search.
        // A working directory is not an implicit executable search directory.
        // In particular, {explorer} may refer to an untrusted download folder.
        // Require an explicit relative path such as .\\tool.exe to opt in.
        if (candidate.Contains(Path.DirectorySeparatorChar) || candidate.Contains(Path.AltDirectorySeparatorChar))
        {
            var directory=workingDirectoryIsLiteral ? workingDirectory ?? "" : NormalizeDirectory(workingDirectory);
            // GetFullPath can itself expand short names, so reject an offline
            // network base before normalizing the relative executable.
            if (directory.IndexOf('\0')>=0 || !Path.IsPathFullyQualified(directory) ||
                (!allowRemote && ops.IsRemote(directory))) return null;
            return Find(ops.FullPathRelative(candidate,directory));
        }

        try
        {
            foreach (var searchDirectory in ops.Directories())
            {
                try
                {
                    if (!IsUsableSearchDirectory(searchDirectory)) continue;
                    var found=Find(Path.Combine(searchDirectory,candidate));
                    if (found!=null) return found;
                }
                catch (Exception ex) when (IsResolutionFailure(ex)) { }
            }
        }
        // Directory enumeration itself may fail, not only individual file
        // probes. App Paths remains an independent resolution mechanism.
        catch (Exception ex) when (IsResolutionFailure(ex)) { }
        // ShellExecute also honors Windows App Paths registrations. Resolve the file first
        // so validation, launch and application identity all use the same path.
        return ops.RegisteredApp(candidate,allowRemote);
    }

    // Even a successful native canonicalization is not permission to accept an
    // invalid or newly remote name. Do not mask subsequent valid candidates.
    private static string? ValidateCanonicalPath(string original,string? canonical,bool allowRemote,Func<string,bool> isRemote)
    {
        if (!IsUsableSearchDirectory(canonical)) return null;
        if (!allowRemote && !string.Equals(original,canonical,StringComparison.OrdinalIgnoreCase) && isRemote(canonical!))
            return null;
        return canonical;
    }

    private static bool IsResolutionFailure(Exception ex) =>
        ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException or SecurityException;

    private static bool IsUsableSearchDirectory(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.IndexOf('\0')<0 && Path.IsPathFullyQualified(path);

    private static IEnumerable<string> SearchDirectories() =>
        SearchDirectoriesCore(Environment.SystemDirectory,Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetEnvironmentVariable("PATH"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps"));

    internal static IEnumerable<string> SearchDirectoriesCore(string system,string windows,string? path,string aliases) =>
        new[]{system,windows}
            .Concat((path ?? "").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries).SelectMany(PathEntryCandidates))
            .Concat(new[]{aliases})
            .Where(IsUsableSearchDirectory).Distinct(StringComparer.OrdinalIgnoreCase);

    // The process PATH is normally already expanded. Try its literal value
    // before supporting a manually supplied unexpanded environment template.
    internal static IEnumerable<string> PathEntryCandidates(string entry)
    {
        var literal=UnquoteLiteralPath(entry);
        yield return literal;
        var expanded=Normalize(entry);
        if (!string.Equals(literal,expanded,StringComparison.OrdinalIgnoreCase)) yield return expanded;
    }

    private static string? FindRegisteredApp(string name,bool allowRemote) =>
        FindRegisteredAppCore(name,allowRemote,ReadRegisteredApp,File.Exists,IsRemotePath,Path.GetFullPath);

    private static string? ReadRegisteredApp(RegistryHive hive,RegistryView view,string name)
    {
        using var root=RegistryKey.OpenBaseKey(hive,view);
        using var key=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+name);
        // GetValue expands REG_EXPAND_SZ itself; REG_SZ is literal.
        return key?.GetValue(null) as string;
    }

    internal static string? FindRegisteredAppCore(string name,bool allowRemote,
        Func<RegistryHive,RegistryView,string,string?> read,Func<string,bool> exists,
        Func<string,bool> isRemote,Func<string,string> fullPath)
    {
        // Only bare executable names may reach App Paths. In particular
        // reject colon-bearing URI text or registry path separators.
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            return null;
        if (!Path.HasExtension(name)) name += ".exe";
        if (!Path.GetExtension(name).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                // Expanding again can redirect a valid path containing percent signs.
                var value=UnquoteLiteralPath(read(hive,view,name));
                // Registry values are literal filesystem strings. Do not pass an
                // embedded NUL to native drive/file APIs, which may truncate it.
                if (value.IndexOf('\0')<0 && Path.IsPathFullyQualified(value) && (allowRemote || !isRemote(value)) && exists(value))
                {
                    var canonical=ValidateCanonicalPath(value,fullPath(value),allowRemote,isRemote);
                    if (canonical!=null) return canonical;
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }
        return null;
    }

    // Only collapse extended prefixes for ordinary paths whose segments do
    // not depend on the extended namespace's literal dot/space semantics.
    // This is a comparison key, never a replacement for the launch path.
    internal static string ExecutableIdentity(string path)
    {
        if (IsUrl(path) || path.Contains('/')) return path;
        string? ordinary=null;
        if (path.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase))
            ordinary=@"\\"+path[8..];
        else if (path.StartsWith(@"\\?\",StringComparison.Ordinal) && path.Length>=7 &&
            char.IsAsciiLetter(path[4]) && path[5]==':' && path[6]=='\\')
            ordinary=path[4..];
        if (ordinary==null) return path;
        var segments=ordinary.StartsWith(@"\\",StringComparison.Ordinal) ?
            ordinary[2..].Split('\\') : ordinary[3..].Split('\\');
        return segments.Any(part=>part.Length==0 || part.EndsWith('.') || part.EndsWith(' ') ||
            part.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || IsDosDeviceName(part)) ? path : ordinary;
    }

    private static bool IsDosDeviceName(string segment)
    {
        var stem=segment.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return true;
        return stem.Length==4 && (stem.StartsWith("COM",StringComparison.Ordinal) ||
            stem.StartsWith("LPT",StringComparison.Ordinal)) &&
            stem[3] is >= '1' and <= '9' or '¹' or '²' or '³';
    }

    internal static bool IsUncPath(string path)
    {
        static bool Slash(char ch)=>ch is '\\' or '/';
        if (path.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase)) return true;
        if (path.StartsWith(@"\\?\",StringComparison.Ordinal) || path.StartsWith(@"\\.\",StringComparison.Ordinal)) return false;
        return path.Length>=2 && Slash(path[0]) && Slash(path[1]);
    }

    internal static bool IsRemotePath(string path) => IsRemotePathCore(path,GetDriveType);

    internal static bool IsRemotePathCore(string path,Func<string,uint> driveType)
    {
        // Malformed strings must never be handed to the native drive query.
        if (path.IndexOf('\0')>=0) return true;
        // Extended DOS paths still name a local or mapped drive, not a UNC share.
        // Leave other device namespaces conservative, including extended UNC.
        if (path.StartsWith(@"\\?\",StringComparison.Ordinal) && path.Length>=7 &&
            char.IsAsciiLetter(path[4]) && path[5]==':' && path[6]=='\\')
            path=path[4..];
        if (IsUncPath(path) || path.StartsWith(@"\\",StringComparison.Ordinal)) return true;
        var root=Path.GetPathRoot(path);
        return !string.IsNullOrEmpty(root) && driveType(root)==4; // DRIVE_REMOTE
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    private static extern uint GetDriveType(string rootPath);

    // File dialogs return literal paths, whereas manually configured paths
    // are templates. A file URI is the existing unambiguous representation
    // for a literal path containing percent-delimited environment names.
    internal static string FormatSelectedPath(string path) =>
        FormatSelectedPathCore(path,Path.GetFullPath,NormalizeDirectory);

    // Keep native path canonicalization and the decoding verification at the
    // boundary. A selected path must never silently become another reference.
    internal static string FormatSelectedPathCore(string path,Func<string,string> fullPath,
        Func<string,string> decode)
    {
        if (string.IsNullOrEmpty(path) || path.IndexOf('\0')>=0 || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Expected a complete absolute file or directory path.");
        // Normalize trims unquoted outer whitespace. A selected literal
        // name ending in whitespace must retain it even without percent signs.
        if (!path.Contains('%')) return path.Trim()==path ? path : "\""+path+"\"";
        string full=fullPath(path);
        if (string.IsNullOrEmpty(full) || full.IndexOf('\0')>=0)
            throw new ArgumentException("Invalid canonical file or directory path.");
        // A file URI cannot preserve the special semantics of every extended
        // Windows namespace. Never silently turn such a selection into a
        // different file (e.g. a directory whose name ends with a dot).
        if (full.StartsWith(@"\\?\",StringComparison.Ordinal))
        {
            var withoutTrailingSeparator=Path.TrimEndingDirectorySeparator(full);
            var ordinary=ExecutableIdentity(withoutTrailingSeparator);
            if (string.Equals(ordinary,withoutTrailingSeparator,StringComparison.Ordinal))
                throw new ArgumentException("This selected extended path cannot be stored losslessly as a file URI. Choose a standard drive or UNC path.");
            full=ordinary+(full.Length>withoutTrailingSeparator.Length ? "\\" : "");
        }
        else if (full.StartsWith(@"\\.\",StringComparison.Ordinal))
            throw new ArgumentException("Device namespace paths containing percent signs cannot be stored as file URIs.");
        static string EscapeSegments(string value) =>
            string.Join("/",value.Split('\\').Select(Uri.EscapeDataString));
        string uri;
        if (full.StartsWith(@"\\",StringComparison.Ordinal))
        {
            int separator=full.IndexOf('\\',2);
            if (separator<=2 || separator==full.Length-1 || full[separator+1]=='\\')
                throw new ArgumentException("Expected a complete UNC server and share path.");
            string server=full[2..separator];
            if (server.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new ArgumentException("Invalid UNC server name.");
            uri="file://"+server+"/"+EscapeSegments(full[(separator+1)..]);
        }
        else
        {
            if (full.Length<3 || !char.IsAsciiLetter(full[0]) || full[1]!=':' || full[2]!='\\')
                throw new ArgumentException("Expected an absolute drive or UNC path.");
            uri="file:///"+full[..2]+"/"+EscapeSegments(full[3..]);
        }
        // Check the same decoding path used at launch before storing it.
        if (!string.Equals(decode(uri),full,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The selected path cannot be stored losslessly as a file URI.");
        return uri;
    }

    internal static string NormalizeDirectory(string? configured)
    {
        var path=Normalize(configured);
        if (path.IndexOf('\0')>=0) return path;
        return path.StartsWith("file:",StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(path,UriKind.Absolute,out var uri) && uri.IsFile ? uri.LocalPath : path;
    }

    public static string? WorkingDirectory(string? configured, string executable, Func<string?> explorer) =>
        WorkingDirectoryCore(configured,executable,explorer,Path.GetFullPath);

    internal static string? WorkingDirectoryCore(string? configured,string executable,Func<string?> explorer,
        Func<string,string,string> fullPath)
    {
        var path=NormalizeDirectory(configured);
        if (string.Equals(path,"{explorer}",StringComparison.OrdinalIgnoreCase)) path=explorer() ?? "";
        return WorkingDirectoryFromLiteral(path,executable,fullPath);
    }

    // The captured directory is already normalized (or a literal Explorer
    // path). Preserve percent signs and the selected directory across awaits.
    internal static string? WorkingDirectoryFromLiteral(string path,string executable,
        Func<string,string,string> fullPath)
    {
        var executableDirectory = IsUrl(executable) ? null : Path.GetDirectoryName(executable);
        if (string.IsNullOrWhiteSpace(path)) return executableDirectory;
        if (path.IndexOf('\0')>=0) return path; // retain for unavailable-directory diagnostic, never canonicalize
        if (Path.IsPathFullyQualified(path)) return path;
        // A non-file URI is not a relative filesystem directory. Keep it
        // intact for the unavailable-directory diagnostic, not as a fabricated
        // path underneath the executable's directory.
        if (!IsUrl(path) && !Path.IsPathRooted(path) && !string.IsNullOrWhiteSpace(executableDirectory) &&
            Path.IsPathFullyQualified(executableDirectory))
        {
            // Path.GetFullPath can throw for invalid or overlong combined
            // paths. Preserve the requested value so SelectWorkingDirectory
            // can report the failure and apply the documented fallback.
            try
            {
                var combined=fullPath(path,executableDirectory);
                if (IsUsableSearchDirectory(combined)) return combined;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or
                NotSupportedException or UnauthorizedAccessException or SecurityException) { }
        }
        return path; // Caller treats a remaining non-absolute directory as unavailable.
    }
}
