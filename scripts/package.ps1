$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $package = Join-Path $root 'package'
    $zip = Join-Path $root 'Flow.Launcher.Plugin.Runner.Reborn.zip'
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }

    # Publish exactly the main plugin assembly built and used by the preceding tests.
    $builtDll = Join-Path $root 'Output/Release/Flow.Launcher.Plugin.Runner.Reborn/Flow.Launcher.Plugin.Runner.Reborn.dll'
    if (!(Test-Path -LiteralPath $builtDll)) { throw 'Validated Release build is missing' }
    $builtHash = (Get-FileHash -LiteralPath $builtDll -Algorithm SHA256).Hash
    dotnet publish Flow.Launcher.Plugin.Runner.Reborn/Flow.Launcher.Plugin.Runner.Reborn.csproj -c Release --no-build --no-restore --self-contained false -o $package
    if ($LASTEXITCODE -ne 0) { throw 'Plugin publish failed' }
    dotnet publish RunnerReborn.PlacementHelper/RunnerReborn.PlacementHelper.csproj -c Release -r win-x64 --no-restore --self-contained true -p:PublishSingleFile=false -o (Join-Path $package 'PlacementHelper')
    if ($LASTEXITCODE -ne 0) { throw 'Elevated placement helper publish failed' }

    Copy-Item License.txt, README.md, CHANGELOG.md -Destination $package
    $manifest = Get-Content (Join-Path $package 'plugin.json') -Raw | ConvertFrom-Json
    if ($manifest.ID -ne 'B84A2F8D94C7428FADB32642E1805B61') { throw 'Unexpected plugin ID' }
    if ($manifest.Name -ne 'Plugin Runner Reborn' -or $manifest.Author -ne 'lgg (@lgg)') { throw 'Metadata mismatch' }
    if ($manifest.Website -ne 'https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn') { throw 'Repository URL mismatch' }
    if (!(Test-Path (Join-Path $package $manifest.ExecuteFileName))) { throw 'Plugin assembly missing' }
    if (!(Test-Path (Join-Path $package $manifest.IcoPath))) { throw 'Plugin icon missing' }
    if (!(Test-Path (Join-Path $package 'PlacementHelper/RunnerReborn.PlacementHelper.exe'))) { throw 'Placement helper missing' }
    if (Test-Path (Join-Path $package 'Flow.Launcher.Plugin.dll')) { throw 'Host SDK must not be bundled in plugin root' }
    $packedDll = Join-Path $package $manifest.ExecuteFileName
    if ((Get-FileHash -LiteralPath $packedDll -Algorithm SHA256).Hash -ne $builtHash) { throw 'Packaged DLL differs from validated Release build' }
    $store = Get-Content docs/plugin-store-manifest.json -Raw | ConvertFrom-Json
    foreach ($field in @('ID','Name','Description','Author','Version','Language','Website','MinimumAppVersion')) {
        if ($store.$field -cne $manifest.$field) { throw "Store manifest mismatch: $field" }
    }
    $expectedDownload = "$($manifest.Website)/releases/download/v$($manifest.Version)/Flow.Launcher.Plugin.Runner.Reborn.zip"
    if ($store.UrlDownload -cne $expectedDownload) { throw 'Store download URL/version mismatch' }
    $fileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $package $manifest.ExecuteFileName)).FileVersion
    if ($fileVersion -ne ($manifest.Version + '.0')) { throw "File version mismatch: $fileVersion vs $($manifest.Version)" }

    Compress-Archive -Path (Join-Path $package '*') -DestinationPath $zip -Force
    $archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $names = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
        $seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($name in $names) {
            if (!$seen.Add($name)) { throw "Duplicate ZIP entry: $name" }
            if ($name.StartsWith('/') -or $name.Contains(':') -or ($name.Split('/') -contains '..')) { throw "Unsafe ZIP path: $name" }
        }
        foreach ($required in @('plugin.json',$manifest.ExecuteFileName,$manifest.IcoPath.Replace('\','/'),'PlacementHelper/RunnerReborn.PlacementHelper.exe','License.txt')) {
            if (!$seen.Contains($required)) { throw "Required ZIP entry missing: $required" }
        }
        if ($seen.Contains('Flow.Launcher.Plugin.dll')) { throw 'Host SDK bundled in ZIP root' }
    }
    finally { $archive.Dispose() }
    $hash = (Get-FileHash -Algorithm SHA256 -Path $zip).Hash
    $metadata = [ordered]@{
        version = $manifest.Version
        commit = (git rev-parse HEAD).Trim()
        sha256 = $hash
        pluginDllSha256 = $builtHash
        runId = $env:GITHUB_RUN_ID
        runAttempt = $env:GITHUB_RUN_ATTEMPT
    }
    $metadata | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $root 'artifact-metadata.json')
    Write-Host "Created $zip (SHA256 $hash)"
}
finally { Pop-Location }
