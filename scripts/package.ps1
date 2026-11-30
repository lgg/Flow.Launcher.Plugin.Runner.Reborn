$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $package = Join-Path $root 'package'
    $zip = Join-Path $root 'Flow.Launcher.Plugin.Runner.Reborn.zip'
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }

    dotnet publish Flow.Launcher.Plugin.Runner.Reborn/Flow.Launcher.Plugin.Runner.Reborn.csproj -c Release -r win-x64 --self-contained false -o $package
    if ($LASTEXITCODE -ne 0) { throw 'Plugin publish failed' }
    dotnet publish RunnerReborn.PlacementHelper/RunnerReborn.PlacementHelper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o (Join-Path $package 'PlacementHelper')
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
    $fileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $package $manifest.ExecuteFileName)).FileVersion
    if ($fileVersion -ne ($manifest.Version + '.0')) { throw "File version mismatch: $fileVersion vs $($manifest.Version)" }

    Compress-Archive -Path (Join-Path $package '*') -DestinationPath $zip -Force
    $hash = (Get-FileHash -Algorithm SHA256 -Path $zip).Hash
    $metadata = [ordered]@{
        version = $manifest.Version
        commit = (git rev-parse HEAD).Trim()
        sha256 = $hash
    }
    $metadata | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $root 'artifact-metadata.json')
    Write-Host "Created $zip (SHA256 $hash)"
}
finally { Pop-Location }
