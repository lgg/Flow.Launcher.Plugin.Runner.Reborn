# Source-only until the owner authorizes validation. Fixtures use only a
# temporary ZIP and dummy text bytes; never invoke packaging or publication.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'validate-package.ps1')
$root = Join-Path ([System.IO.Path]::GetTempPath()) ('reborn-zip-fixtures-' + [Guid]::NewGuid().ToString('N'))
$required = @('plugin.json','Flow.Launcher.Plugin.Runner.Reborn.dll','Images\reborn.png',
    'Images/globe.png','PlacementHelper/RunnerReborn.PlacementHelper.exe','PlacementHelper/RunnerReborn.PlacementHelper.dll',
    'PlacementHelper/RunnerReborn.PlacementHelper.runtimeconfig.json','PlacementHelper/RunnerReborn.PlacementHelper.deps.json',
    'PlacementHelper/coreclr.dll','PlacementHelper/hostfxr.dll','PlacementHelper/hostpolicy.dll','License.txt')
$canonical = @($required | ForEach-Object { $_.Replace('\','/') })
$hashes = [ordered]@{}
foreach ($name in @('Flow.Launcher.Plugin.Runner.Reborn.dll','PlacementHelper/RunnerReborn.PlacementHelper.dll','PlacementHelper/RunnerReborn.PlacementHelper.exe')) {
    $hashes[$name] = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("fixture:$name")))
}
$script:cases = 0

function Assert-Fixture([string[]]$Entries,[string]$ExpectedFailure,[string]$Tampered = '') {
    $zip = Join-Path $root ([Guid]::NewGuid().ToString('N')+'.zip')
    $archive = [System.IO.Compression.ZipFile]::Open($zip,[System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $Entries) {
            $entry = $archive.CreateEntry($name)
            if ($name.EndsWith('/') -or $name.EndsWith('\')) { continue }
            $canonicalName = $name.Replace('\','/')
            $text = if ($canonicalName -ceq $Tampered) { 'changed bytes' } else { "fixture:$canonicalName" }
            $bytes = [Text.Encoding]::UTF8.GetBytes($text)
            $stream = $entry.Open()
            try { $stream.Write($bytes,0,$bytes.Length) }
            finally { $stream.Dispose() }
        }
    }
    finally { $archive.Dispose() }
    $message = $null
    try { Assert-RebornPackageArchive -Path $zip -RequiredEntries $required -ExpectedHashes $hashes }
    catch { $message = $_.Exception.Message }
    if ([string]::IsNullOrEmpty($ExpectedFailure)) {
        if ($null -ne $message) { throw "Expected valid package; got '$message'." }
    } elseif ($null -eq $message -or !$message.Contains($ExpectedFailure,[StringComparison]::Ordinal)) {
        throw "Expected failure containing '$ExpectedFailure'; got '$message'."
    }
    # The validator must always release the file, including on failure.
    Remove-Item -LiteralPath $zip -ErrorAction Stop
    $script:cases++
}

try {
    New-Item -ItemType Directory -Path $root | Out-Null
    Assert-Fixture $canonical ''
    Assert-Fixture @($canonical | ForEach-Object { $_.Replace('/','\') }) ''
    Assert-Fixture (@('Images/','PlacementHelper/') + $canonical) ''
    foreach ($missing in $canonical) {
        Assert-Fixture @($canonical | Where-Object { $_ -cne $missing }) 'Required ZIP entry missing'
    }
    foreach ($binary in $hashes.Keys) {
        Assert-Fixture $canonical 'Archived binary differs' $binary
    }
    foreach ($duplicate in @('plugin.json','PLUGIN.JSON','Images\reborn.png','Images/REBORN.PNG')) {
        Assert-Fixture ($canonical + $duplicate) 'Duplicate ZIP entry'
    }
    foreach ($unsafe in @('../outside.txt','..\outside.txt','folder/../outside.txt','folder\..\outside.txt',
        '/absolute.txt','\absolute.txt','C:/absolute.txt','folder/file.txt:stream','folder//file.txt',
        'folder/./file.txt','folder./file.txt','folder /file.txt','folder/file.txt.','folder/file.txt ',
        'folder/NUL.exe','folder/COM¹.txt','folder/LPT9.log','folder/CONIN$.txt','folder/a?b.txt','folder/a*b.txt')) {
        Assert-Fixture ($canonical + $unsafe) 'Unsafe ZIP path'
    }
    Assert-Fixture ($canonical + 'Images') 'Conflicting ZIP file and directory'
    Assert-Fixture ($canonical + 'Images/reborn.png/') 'Duplicate ZIP entry'
    Assert-Fixture ($canonical + 'FLOW.LAUNCHER.PLUGIN.DLL') 'Host SDK bundled'
    Assert-Fixture @($canonical | ForEach-Object { if ($_ -ceq 'Flow.Launcher.Plugin.Runner.Reborn.dll') { $_.ToUpperInvariant() } else { $_ } }) 'Missing or ambiguous binary ZIP entry'
    # Directory entries do not satisfy required regular-file entries.
    Assert-Fixture @($canonical | ForEach-Object { if ($_ -ceq 'License.txt') { 'License.txt/' } else { $_ } }) 'Required ZIP entry missing'
    Write-Host "Package ZIP contract fixtures passed: $script:cases"
}
finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
