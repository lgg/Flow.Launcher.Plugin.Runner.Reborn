$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $package = Join-Path $root 'package'
    $zip = Join-Path $root 'Flow.Launcher.Plugin.Runner.Reborn.zip'
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }

    # Match the pre-test build record, not a hash freshly taken after tests.
    & (Join-Path $PSScriptRoot 'build-provenance.ps1') -Verify
    $provenance = Get-Content -LiteralPath (Join-Path $root 'TestResults/build-provenance.json') -Raw | ConvertFrom-Json
    $coverage = Get-Content -LiteralPath (Join-Path $root 'TestResults/coverage-summary.json') -Raw | ConvertFrom-Json
    $policy = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'validation-policy.psd1')
    $minimumExpectedTests = [int]$policy.MinimumExpectedTests
    if ($minimumExpectedTests -le 0 -or $coverage.minimumExpectedTests -ne $minimumExpectedTests -or
        $coverage.executedTests -lt $minimumExpectedTests -or $coverage.passedTests -ne $coverage.executedTests -or
        $coverage.totalTests -ne $coverage.executedTests -or $coverage.failedTests -ne 0 -or
        $coverage.commit -cne $provenance.commit -or $coverage.runId -cne $provenance.runId -or
        $coverage.runAttempt -cne $provenance.runAttempt) { throw 'Validated test summary is missing, incomplete or from a different source/run' }
    if ($coverage.scope -cne 'Plugin') { throw 'Plugin coverage report scope mismatch' }
    $helperCoverage = Get-Content -LiteralPath (Join-Path $root 'HelperTestResults/coverage-summary.json') -Raw | ConvertFrom-Json
    $minimumExpectedHelperTests = [int]$policy.MinimumExpectedHelperTests
    if ($helperCoverage.scope -cne 'Helper' -or $minimumExpectedHelperTests -le 0 -or
        $helperCoverage.minimumExpectedTests -ne $minimumExpectedHelperTests -or
        $helperCoverage.executedTests -lt $minimumExpectedHelperTests -or
        $helperCoverage.passedTests -ne $helperCoverage.executedTests -or
        $helperCoverage.totalTests -ne $helperCoverage.executedTests -or $helperCoverage.failedTests -ne 0 -or
        $helperCoverage.commit -cne $provenance.commit -or $helperCoverage.runId -cne $provenance.runId -or
        $helperCoverage.runAttempt -cne $provenance.runAttempt) { throw 'Helper validation is missing, incomplete or from a different source/run' }
    $builtHash = $provenance.pluginDllSha256
    dotnet publish Flow.Launcher.Plugin.Runner.Reborn/Flow.Launcher.Plugin.Runner.Reborn.csproj -c Release --no-build --no-restore --self-contained false -o $package
    if ($LASTEXITCODE -ne 0) { throw 'Plugin publish failed' }
    dotnet publish RunnerReborn.PlacementHelper/RunnerReborn.PlacementHelper.csproj -c Release -r win-x64 --no-build --no-restore --self-contained true -p:PublishSingleFile=false -o (Join-Path $package 'PlacementHelper')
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
    $packedHelper = Join-Path $package 'PlacementHelper/RunnerReborn.PlacementHelper.dll'
    $packedHelperExe = Join-Path $package 'PlacementHelper/RunnerReborn.PlacementHelper.exe'
    if ((Get-FileHash -LiteralPath $packedHelper -Algorithm SHA256).Hash -ne $provenance.helperDllSha256 -or
        (Get-FileHash -LiteralPath $packedHelperExe -Algorithm SHA256).Hash -ne $provenance.helperExeSha256) { throw 'Packaged helper differs from the recorded Release build' }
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
        foreach ($required in @('plugin.json',$manifest.ExecuteFileName,$manifest.IcoPath.Replace('\','/'),'Images/globe.png','PlacementHelper/RunnerReborn.PlacementHelper.exe','PlacementHelper/RunnerReborn.PlacementHelper.dll','PlacementHelper/RunnerReborn.PlacementHelper.runtimeconfig.json','PlacementHelper/RunnerReborn.PlacementHelper.deps.json','PlacementHelper/coreclr.dll','PlacementHelper/hostfxr.dll','PlacementHelper/hostpolicy.dll','License.txt')) {
            if (!$seen.Contains($required)) { throw "Required ZIP entry missing: $required" }
        }
        $expectedHashes = [ordered]@{}
        $expectedHashes[[string]$manifest.ExecuteFileName] = $builtHash
        $expectedHashes['PlacementHelper/RunnerReborn.PlacementHelper.dll'] = $provenance.helperDllSha256
        $expectedHashes['PlacementHelper/RunnerReborn.PlacementHelper.exe'] = $provenance.helperExeSha256
        foreach ($path in $expectedHashes.Keys) {
            $entry = @($archive.Entries | Where-Object { $_.FullName.Replace('\','/') -ceq $path })
            if ($entry.Count -ne 1) { throw "Missing or ambiguous binary ZIP entry: $path" }
            $stream = $entry[0].Open()
            try {
                $actualHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
                if ($actualHash -ne $expectedHashes[$path]) { throw "Archived binary differs from validated build: $path" }
            }
            finally { $stream.Dispose() }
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
        helperDllSha256 = $provenance.helperDllSha256
        helperExeSha256 = $provenance.helperExeSha256
        runId = $env:GITHUB_RUN_ID
        runAttempt = $env:GITHUB_RUN_ATTEMPT
    }
    $metadata | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $root 'artifact-metadata.json')
    Write-Host "Created $zip (SHA256 $hash)"
}
finally { Pop-Location }
