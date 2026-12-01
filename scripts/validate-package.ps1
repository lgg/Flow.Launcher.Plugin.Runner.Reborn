# Pure archive validation shared by packaging and owned synthetic ZIP fixtures.
# No extraction, build, network operation or release is performed here.
function Assert-RebornPackageArchive {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string[]]$RequiredEntries,
        [Parameter(Mandatory)][System.Collections.IDictionary]$ExpectedHashes
    )
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $all = [System.Collections.Generic.Dictionary[string,bool]]::new([StringComparer]::OrdinalIgnoreCase)
        $files = [System.Collections.Generic.Dictionary[string,System.IO.Compression.ZipArchiveEntry]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $archive.Entries) {
            # PowerShell single-quoted strings do not escape backslashes.
            # Normalize one Windows separator, not a pair of separators.
            $normalized = $entry.FullName.Replace('\','/')
            $directory = $normalized.EndsWith('/')
            $name = if ($directory) { $normalized.Substring(0,$normalized.Length-1) } else { $normalized }
            if ([string]::IsNullOrWhiteSpace($name) -or $name.StartsWith('/')) { throw "Unsafe ZIP path: $normalized" }
            foreach ($part in $name.Split('/')) {
                if ([string]::IsNullOrEmpty($part) -or $part -in @('.','..') -or
                    $part.EndsWith('.') -or $part.EndsWith(' ') -or
                    $part -match '[<>:"|?*\x00-\x1f]' -or
                    $part -match '^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³]) *(\.|$)') {
                    throw "Unsafe ZIP path: $normalized"
                }
            }
            if (!$all.TryAdd($name,$directory)) { throw "Duplicate ZIP entry: $name" }
            if (!$directory) { $files.Add($name,$entry) }
        }
        foreach ($name in $all.Keys) {
            # A path cannot be a directory prefix and also a regular file.
            $separator = $name.IndexOf('/')
            while ($separator -ge 0) {
                if ($files.ContainsKey($name.Substring(0,$separator))) { throw "Conflicting ZIP file and directory: $name" }
                $separator = $name.IndexOf('/',$separator+1)
            }
        }
        foreach ($required in $RequiredEntries) {
            $name = $required.Replace('\','/')
            if (!$files.ContainsKey($name)) { throw "Required ZIP entry missing: $name" }
        }
        if ($files.ContainsKey('Flow.Launcher.Plugin.dll')) { throw 'Host SDK bundled in ZIP root' }
        foreach ($binary in $ExpectedHashes.Keys) {
            $name = ([string]$binary).Replace('\','/')
            if (!$files.ContainsKey($name) -or $files[$name].FullName.Replace('\','/') -cne $name) {
                throw "Missing or ambiguous binary ZIP entry: $name"
            }
            $stream = $files[$name].Open()
            try {
                $actualHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
                if ($actualHash -ne $ExpectedHashes[$binary]) { throw "Archived binary differs from validated build: $name" }
            }
            finally { $stream.Dispose() }
        }
    }
    finally { $archive.Dispose() }
}
