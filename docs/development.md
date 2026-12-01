# Development and release gates

## Architecture

- Runner: Flow Launcher query/result integration, capture target before asynchronous launch, user-facing launch errors.
- Infrastructure: Windows argument parsing/formatting/ranking, executable resolution, launch options, WPF converters and commands.
- Services: Explorer folder discovery, safe window selection and placement, icon management, legacy JSON migration.
- ViewModel: per-command settings, validation, import, saving, dirty tracking and Fluent WPF settings.
- RunnerReborn.PlacementHelper: independent .NET 10 LTS executable using the same placement and launch-options source, invoked only after an explicit administrator launch request.
- RunnerReborn.Tests: xUnit tests for pure logic, settings and safe non-moving Win32 snapshots.

Flow Launcher 2.1.4 and SDK 5.3.2 use .NET 9 (target net9.0-windows10.0.19041.0). Do not target the in-process plugin at a newer runtime than Flow can load. The standalone helper uses .NET 10 LTS independently. **Runtime lifecycle (2026-12-01):** Microsoft ended .NET 9 servicing on 2026-11-10; Flow 2.1.4 remains the current stable host and requires .NET 9 compatibility. This is a host-level security maintenance limitation, not a supported-runtime claim. Do not silently change the in-process target or advertise .NET 9 as supported. Re-evaluate the plugin target and minimum host version when Flow ships a stable supported-runtime host; the helper remains on .NET 10 LTS. See https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core and the host source https://github.com/Flow-Launcher/Flow.Launcher/blob/v2.1.4/Directory.Build.props.

## CI policy

During the coverage expansion, all builds, tests and CI runs are paused until the owner explicitly authorizes the next run. Do not dispatch, rerun or introduce automatic push/PR triggers. The validation workflow on reborn-v3 is manual-only and targets a dedicated self-hosted Windows X64 runner. Separately owner-authorized one-off hosted diagnostic runs on isolated branches may measure coverage and produce local acceptance packages. They are not eligible for release authorization, and no hosted fallback is introduced into the permanent validation or publication workflows. The separate release workflow remains manual and gated; release execution is not authorized by validation approval.

1. After explicit owner approval, manually dispatch **Validate Reborn** on the approved development branch. Both branches require repository variables `REBORN_CI_AUTHORIZED=true`, `REBORN_WINDOWS_RUNNER_LABEL` (the owner-provided unique custom label) and `REBORN_WINDOWS_RUNNER_NAME` (the exact owner-provided runner name). Unset authorization or identity values skip the job; no hosted fallback exists. The runner must already have Git, PowerShell 7, .NET 9 and 10 SDKs and the .NET 9 Windows Desktop runtime. Use a dedicated runner, not one shared with untrusted PRs. Do not install SDKs or system packages; the workflow checks the runner's installed prerequisites.
2. Validation restores, builds, tests, collects coverage and packages only after successful tests. It records SHA256 hashes of the production plugin, test copy, test assembly and helper binaries before tests, verifies them afterward, and packages without rebuilding. Both suites have separate minimum counts in scripts/validation-policy.psd1. Packaging requires passing results from both scopes for the same source/run/attempt. Provenance also checks the framework-dependent helper DLL copied into the test output and the helper test assembly; the self-contained helper DLL/EXE are recorded independently and smoke-tested.
3. Review actual TRX, Coverlet JSON and Cobertura artifacts and coverage-summary JSON/Markdown. The main .NET 9 suite measures the production plugin assembly, including shared orchestration. A second .NET 10 suite directly references the helper assembly (not the plugin), reuses the platform-neutral and Win32 contract fixtures, and smoke-tests the exact self-contained Release helper using only owned batch files without UAC. Its TRX, Cobertura, summary and gaps are stored separately under HelperTestResults. Do not aggregate its overlapping shared-source cases or percentages with the plugin results. The external process smoke exercises the entry point but its execution is not assumed to be included in the in-process collector metrics. Real UAC and hardware-specific relocation still require separate verification. Never claim coverage before measurement. See [coverage expansion](pre-ci-coverage-expansion.md). Obtain fresh owner approval before another CI run.
4. Source integration may be merged after passing automated validation when the owner authorizes it for local acceptance; manual verification remains mandatory before public release. The release workflow checks the exact Git tree and workflow attempt against a successful eligible validation run.
5. Release requires separate explicit authorization. Set `REBORN_RELEASE_AUTHORIZED=true` only after separate approval. The release gate also checks the successful validation attempt's job runner name and labels. Do not dispatch either workflow until the owner authorizes it.
6. Only then submit the Plugin Store manifest PR.

## Release consistency

Keep plugin.json Version, project Version, assembly/file/informational versions, helper version, changelog, release tag and Store metadata aligned. Assembly/file versions use the fourth numeric component (3.0.0.0 for 3.0.0). The package script checks both plugin and Store manifest fields, main DLL hash and version, icon, helper, MIT license, and required ZIP entries before uploading the ZIP.

## Plugin Store submission

The [official manifest repository](https://github.com/Flow-Launcher/Flow.Launcher.PluginsManifest) requires unique ID, manifest fields, CDN icon URL, public release ZIP, an automated build/release workflow and policy compliance. The prepared JSON is a draft only; verify every URL after the release is published. The proposed target file is `plugins/Plugin Runner Reborn-B84A2F8D94C7428FADB32642E1805B61.json`. Do not submit until the owner approves. The separate administrator helper must be disclosed; external acceptance is not guaranteed.

Archive verification also checks the helper's self-contained runtime inventory and compares SHA-256 of the plugin DLL and helper DLL/EXE directly from the ZIP entry streams to the pre-test build record. See [the portability audit](pre-ci-portability-audit.md).

Build provenance also includes the actual test assembly (`Flow.Launcher.Plugin.Runner.Reborn.Tests.dll`), in addition to the test copy of the production plugin and both helper binaries. Verification rejects missing or changed test binaries before packaging.

Before restoring packages, the authorized workflow executes isolated synthetic report/release-gate fixtures in temporary storage. The report parser requires every TRX result row to pass with a unique execution ID and verifies the exact expected Cobertura assembly name for each scope. Both summaries must have consistent positive coverage counters and matching nonempty source/run/attempt provenance. Synthetic reports never enter the real coverage artifacts or the xUnit count.

The authorized workflow also executes `scripts/test-package-contracts.ps1` before compilation. It creates only temporary synthetic ZIPs and exercises the same archive validator used by packaging, including slash normalization, traversal and Windows alias rejection, required files and binary hashes. It never publishes or extracts an archive.

The coverage-gaps JSON includes `methodsWithoutHits` per emitted class, with the original method signature, reported line count and available source line numbers. Methods with no reported source lines remain explicitly identifiable; they are not assigned invented source locations. Inspect these alongside line/branch gaps after the first authorized validation.

On an explicitly authorized validation run, the two test suites are independent after a successful build/provenance step. A plugin test failure does not skip the helper suite; a successful individual suite may produce its own summary after provenance verification, while raw reports are uploaded even on failure. The overall run still fails on any test failure. Packaging requires overall success and both validated summaries; no failed result is treated as release evidence. No automatic dispatch or retry is introduced.

Validation summaries are success markers, not partial diagnostics: report processing removes any old derived files, rejects malformed counters instead of coercing them, and publishes the summary JSON only after all other report output succeeds. Raw collector evidence remains independent. The release gate accepts integral JSON counters only and continues to require matching scope, commit, run and attempt.
