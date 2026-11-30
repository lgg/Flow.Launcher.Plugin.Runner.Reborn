param([switch]$Verify)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$provenance = Join-Path $root 'TestResults/build-provenance.json'
$plugin = Join-Path $root 'Output/Release/Flow.Launcher.Plugin.Runner.Reborn/Flow.Launcher.Plugin.Runner.Reborn.dll'
$testCopy = Join-Path $root 'RunnerReborn.Tests/bin/Release/net9.0-windows10.0.19041.0/Flow.Launcher.Plugin.Runner.Reborn.dll'
$testAssembly = Join-Path $root 'RunnerReborn.Tests/bin/Release/net9.0-windows10.0.19041.0/Flow.Launcher.Plugin.Runner.Reborn.Tests.dll'
$helper = Join-Path $root 'RunnerReborn.PlacementHelper/bin/Release/net10.0-windows/win-x64/RunnerReborn.PlacementHelper.dll'
$helperExe = Join-Path $root 'RunnerReborn.PlacementHelper/bin/Release/net10.0-windows/win-x64/RunnerReborn.PlacementHelper.exe'
foreach ($file in @($plugin,$testCopy,$testAssembly,$helper,$helperExe)) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Required build output not found: $file" }
}
$head = (git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine source revision' }
$pluginHash = (Get-FileHash -LiteralPath $plugin -Algorithm SHA256).Hash
$testHash = (Get-FileHash -LiteralPath $testCopy -Algorithm SHA256).Hash
if ($testHash -ne $pluginHash) { throw 'Test output contains a different plugin assembly' }
$current = [ordered]@{
    commit = $head
    pluginDllSha256 = $pluginHash
    testDllSha256 = $testHash
    testAssemblySha256 = (Get-FileHash -LiteralPath $testAssembly -Algorithm SHA256).Hash
    helperDllSha256 = (Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash
    helperExeSha256 = (Get-FileHash -LiteralPath $helperExe -Algorithm SHA256).Hash
    runId = $env:GITHUB_RUN_ID
    runAttempt = $env:GITHUB_RUN_ATTEMPT
}
if ($Verify) {
    $record = Get-Content -LiteralPath $provenance -Raw | ConvertFrom-Json
    foreach ($key in $current.Keys) {
        if ($record.$key -cne $current[$key]) { throw "Build output/provenance changed: $key" }
    }
} else {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $provenance) | Out-Null
    $current | ConvertTo-Json | Set-Content -LiteralPath $provenance -Encoding utf8
}
Write-Host "Build provenance verified for $head"
