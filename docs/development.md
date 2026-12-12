# Development and release gates

## Architecture

- Runner: Flow Launcher query/result integration, capture target before asynchronous launch, user-facing launch errors.
- Infrastructure: Windows argument parsing/formatting/ranking, executable resolution, launch options, WPF converters and commands.
- Services: Explorer folder discovery, safe window selection and placement, icon management, legacy JSON migration.
- ViewModel: per-command settings, validation, import, saving, dirty tracking and Fluent WPF settings.
- RunnerReborn.PlacementHelper: independent .NET 10 LTS executable using the same placement and launch-options source, invoked only after an explicit administrator launch request.
- RunnerReborn.Tests: xUnit tests for pure logic, settings and safe non-moving Win32 snapshots.

Flow Launcher 2.1.4 and SDK 5.3.2 use .NET 9 (target net9.0-windows10.0.19041.0). Do not target the in-process plugin at a newer runtime than Flow can load. The standalone helper uses .NET 10 LTS independently. **Runtime lifecycle (2026-12-01):** Microsoft ended .NET 9 servicing on 2026-11-10; Flow 2.1.4 remains the current stable host and requires .NET 9 compatibility. This is a host-level security maintenance limitation, not a supported-runtime claim. Do not silently change the in-process target or advertise .NET 9 as supported. Re-evaluate the plugin target and minimum host version when Flow ships a stable supported-runtime host; the helper remains on .NET 10 LTS. See https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core and the host source https://github.com/Flow-Launcher/Flow.Launcher/blob/v2.1.4/Directory.Build.props.

## CI and release policy

Development is integrated in master and the v3.0.2 test package is owner-accepted. Both permanent workflows run on GitHub-hosted Windows 2025; no personal runner, runner labels, or repository authorization variables are required. The owner explicitly requests validation and releases; normal pushes and pull requests do not trigger builds or publications.

1. For future releases, manually dispatch **Validate Reborn** on master after synchronizing versions. Alternatively, when the owner explicitly requests validation and publication, commit the new version to `.github/validate-release-request.json` on master. Only that path triggers validation on push; successful validation of the exact requested source triggers the existing publisher with the validation run ID. Ordinary pushes and pull requests still do not build or publish. It provisions .NET 9 and 10 using setup-dotnet, restores, builds, runs both test suites, records coverage and verifies pre-/post-test binary hashes. Packaging uses the exact tested binaries, with matching source/run/attempt metadata, and does not rebuild.
2. Review separate plugin and helper coverage and all contract checks. Real UAC and hardware-specific relocation are separate desktop checks; do not aggregate overlapping shared-source cases or infer manual outcomes from coverage.
3. Dispatch **Publish validated Reborn release** on master with the successful validation run ID and version, or explicitly commit those values in `.github/release-request.json`. The latter path is a release request, not an ordinary push trigger. For the explicit validation request path the publisher runs only on successful master validation and requires the exact validated tree. The publisher accepts a successful Validate Reborn run from this repository and verifies the source tree (only the request file may differ), required steps, artifact identity, metadata, ZIP hash, archive contents and manifest version. It refuses mismatched tags and conflicting uploaded ZIPs. A matching partial publication can be resumed using the exact verified ZIP without rebuilding; new releases remain drafts until the ZIP digest is verified. Only a zero-byte starter asset in a recognized draft can be removed.
4. First v3.0.2 release only: the owner authorized promotion of the exact tested artifact from run 47091388197, artifact 15710953699, source `4df46b852b5a65865138e9963c1325153e326d88`, SHA-256 `CDBFC8AA9DF0184C84DCA60355BBE06EEA6145893445A232C45A7AD8A65851C9`. The exception is pinned to that run, attempt, workflow commit, version, artifact and hash; only known documentation and release-workflow changes are allowed since the tested source. Other diagnostic builds are not eligible. No repeat build is needed for this already-tested ZIP.
5. Confirm the public release/tag/asset and then submit the Plugin Store manifest PR. Remaining work: [#5](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/issues/5).

## Release consistency

Keep plugin.json Version, project Version, assembly/file/informational versions, helper version, changelog, release tag and Store metadata aligned. Assembly/file versions use the fourth numeric component (3.0.2.0 for 3.0.2). The package script checks both plugin and Store manifest fields, main DLL hash and version, icon, helper, MIT license, and required ZIP entries before uploading the ZIP.

## Plugin Store submission

The [official manifest repository](https://github.com/Flow-Launcher/Flow.Launcher.PluginsManifest) requires unique ID, manifest fields, CDN icon URL, public release ZIP, an automated build/release workflow and policy compliance. The prepared JSON is a draft only; verify every URL after the release is published. The proposed target file is `plugins/Plugin Runner Reborn-B84A2F8D94C7428FADB32642E1805B61.json`. Do not submit until the owner approves. The separate administrator helper must be disclosed; external acceptance is not guaranteed.

Archive verification also checks the helper's self-contained runtime inventory and compares SHA-256 of the plugin DLL and helper DLL/EXE directly from the ZIP entry streams to the pre-test build record. See [the portability audit](pre-ci-portability-audit.md).

Build provenance also includes the actual test assembly (`Flow.Launcher.Plugin.Runner.Reborn.Tests.dll`), in addition to the test copy of the production plugin and both helper binaries. Verification rejects missing or changed test binaries before packaging.

Before restoring packages, the authorized workflow executes isolated synthetic report/release-gate fixtures in temporary storage. The report parser requires every TRX result row to pass with a unique execution ID and verifies the exact expected Cobertura assembly name for each scope. Both summaries must have consistent positive coverage counters and matching nonempty source/run/attempt provenance. Synthetic reports never enter the real coverage artifacts or the xUnit count.

The authorized workflow also executes `scripts/test-package-contracts.ps1` before compilation. It creates only temporary synthetic ZIPs and exercises the same archive validator used by packaging, including slash normalization, traversal and Windows alias rejection, required files and binary hashes. It never publishes or extracts an archive.

The coverage-gaps JSON includes `methodsWithoutHits` per emitted class, with the original method signature, reported line count and available source line numbers. Methods with no reported source lines remain explicitly identifiable; they are not assigned invented source locations. Inspect these alongside line/branch gaps after the first authorized validation.

On an explicitly authorized validation run, the two test suites are independent after a successful build/provenance step. A plugin test failure does not skip the helper suite; a successful individual suite may produce its own summary after provenance verification, while raw reports are uploaded even on failure. The overall run still fails on any test failure. Packaging requires overall success and both validated summaries; no failed result is treated as release evidence. There is no automatic retry; the explicit versioned release request is the only push-triggered validation.

Validation summaries are success markers, not partial diagnostics: report processing removes any old derived files, rejects malformed counters instead of coercing them, and publishes the summary JSON only after all other report output succeeds. Raw collector evidence remains independent. The release gate accepts integral JSON counters only and continues to require matching scope, commit, run and attempt.

First public release completed: [v3.0.2](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/tag/v3.0.2), [publication run 47095200114](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47095200114). The published asset SHA-256 is CDBFC8AA9DF0184C84DCA60355BBE06EEA6145893445A232C45A7AD8A65851C9, identical to the validated inner ZIP. No rebuild. Future releases use the hosted workflows described above.

### Packaged application icons

Automatic icon resolution reads the actual local app execution alias using the documented Win32 reparse-point API, accepts only the observed version 3 APPEXECLINK payload (not a published payload contract), and queries the registered AUMID through `AppInfo.GetFromAppUserModelId` / `AppDisplayInfo.GetLogo`. Unknown payload versions fall back to ordinary file icon handling. No package enumeration, executable launch, path guessing or elevated access is required. The in-memory automatic cache expires after 15 seconds; the normalized PNG is passed through Flow's inline image path and reused in the settings preview. Flow 2.1.4 result images use Uniform / DownOnly, so packaged logos must have a canonical logical size: trim only fully transparent outer rows/columns, scale the longest visible dimension to 64 pixels (including upscaling small assets), detach at 96 DPI and preserve interior alpha. Request a 128-pixel Windows logo for quality; do not alter ordinary executable or custom icon sizing. Verify on a Windows desktop with Terminal Stable/Preview and switch the active `wt.exe` alias before manual acceptance.

Workflow Actions are pinned to full commit SHAs. Review and test new upstream revisions before updating those pins. The release contract fixtures exercise partial uploads, idempotent retries and rejection of mismatched tags/assets.
