# Development and release gates

## Architecture

- Runner: Flow Launcher query/result integration, capture target before asynchronous launch, user-facing launch errors.
- Infrastructure: Windows argument parsing/formatting/ranking, executable resolution, launch options, WPF converters and commands.
- Services: Explorer folder discovery, safe window selection and placement, icon management, legacy JSON migration.
- ViewModel: per-command settings, validation, import, saving, dirty tracking and Fluent WPF settings.
- RunnerReborn.PlacementHelper: independent .NET 10 LTS executable using the same placement and launch-options source, invoked only after an explicit administrator launch request.
- RunnerReborn.Tests: xUnit tests for pure logic, settings and safe non-moving Win32 snapshots.

Flow Launcher 2.1.4 and SDK 5.3.2 use .NET 9 (target net9.0-windows10.0.19041.0). Do not target the in-process plugin at a newer runtime than Flow can load. The standalone helper can use .NET 10 independently. See https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core and the host source https://github.com/Flow-Launcher/Flow.Launcher/blob/v2.1.4/Directory.Build.props.

## CI policy

Do not execute any builds or tests before owner authorization. All repository workflows are manual-only and use `[self-hosted, Windows, X64, runner-reborn-ci]` with no hosted fallback. The actual runner label must be confirmed by the owner. The validation workflow accepts only the approved reborn-v3 or master branch and serializes jobs using a shared concurrency group. Do not execute pull-request code from untrusted contributors on this runner.

1. Owner provides and authorizes the dedicated Windows runner, installs the required dependencies (including PowerShell 7 and .NET SDK/runtime) and sets repository variable `REBORN_CI_AUTHORIZED=true`.
2. Manually dispatch **Validate Reborn** on the approved development branch. It restores, builds, tests, collects coverage and produces a ZIP only after successful tests. The build records the SHA256 of the main plugin DLL, its copy in the test output, and the win-x64 helper DLL/executable before tests. After tests it verifies all hashes again, and publishes both projects without rebuilding. Packaging must match the recorded hashes and completed test summary, including source commit, run ID and attempt. Both summary generation and packaging use the single minimum test count in `scripts/validation-policy.psd1`. The ZIP structure and manifest metadata are verified before upload. SDKs 9 and 10 and the .NET 9 Windows Desktop runtime must already be installed on the dedicated runner; CI checks them without installing SDKs or system packages. The test project runs on .NET 9. The package includes the self-contained .NET 10 helper, MIT license and documentation.
3. Review actual TRX and Cobertura artifacts and the generated coverage-summary JSON/Markdown (line, branch and reported-method counts); fix failures and rerun only on the approved self-hosted runner. Coverage is restricted to the production plugin assembly; shared helper logic is compiled into that assembly and exercised by tests, while the independent helper entry point and real UAC/window relocation need manual validation. Do not claim a coverage value before results exist.
4. Complete the separate manual verification checklist. Merge the validated source into master. The release workflow checks the exact Git tree against the successful validation run.
5. After explicit release approval, set `REBORN_RELEASE_AUTHORIZED=true`, then manually dispatch **Publish validated Reborn release** from master with the successful validation run ID and version. It verifies the exact workflow attempt, artifact commit/tree, SHA256 and version before publishing. No new build or hosted runner is needed. Disable authorization variables after use.
6. Only then submit the Plugin Store manifest PR. External review and CDN propagation are not controlled by this repository.

Never run GitHub-hosted jobs as fallback. No automatic publishing is permitted.

## Release consistency

Keep plugin.json Version, project Version, assembly/file/informational versions, helper version, changelog, release tag and Store metadata aligned. Assembly/file versions use the fourth numeric component (3.0.0.0 for 3.0.0). The package script checks both plugin and Store manifest fields, main DLL hash and version, icon, helper, MIT license, and required ZIP entries before uploading the ZIP.

## Plugin Store submission

The [official manifest repository](https://github.com/Flow-Launcher/Flow.Launcher.PluginsManifest) requires unique ID, manifest fields, CDN icon URL, public release ZIP, an automated build/release workflow and policy compliance. The prepared JSON is a draft only; verify every URL after the release is published. The proposed target file is `plugins/Plugin Runner Reborn-B84A2F8D94C7428FADB32642E1805B61.json`. Do not submit until the owner approves. The separate administrator helper must be disclosed; external acceptance is not guaranteed.

Archive verification also checks the helper's self-contained runtime inventory and compares SHA-256 of the plugin DLL and helper DLL/EXE directly from the ZIP entry streams to the pre-test build record. See [the portability audit](pre-ci-portability-audit.md).

Build provenance also includes the actual test assembly (`Flow.Launcher.Plugin.Runner.Reborn.Tests.dll`), in addition to the test copy of the production plugin and both helper binaries. Verification rejects missing or changed test binaries before packaging.
