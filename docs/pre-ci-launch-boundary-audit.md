# Seventh pre-CI audit — literal paths and launch boundary

Baseline: `2400f5c1a013083536ef0fef99ae74e50d61a52d`. Source-only review of the existing draft PR #2. The owner prohibits build, automated test execution and CI until a dedicated Windows runner is authorized.

| ID | Priority | Finding | Source remediation |
| --- | --- | --- | --- |
| L01 | High | A directory returned by Explorer was passed through environment-variable expansion again, potentially redirecting an explicit relative executable or its working directory to another location. | Distinguish literal Explorer paths from configured templates in both resolution and working-directory selection. |
| L02 | Medium | A configured file URI was supported for executable paths but not for working directories. | Convert file-URI working directories to local filesystem paths consistently. |
| L03 | Medium | Icon files selected by the file dialog or resolved from imported settings were normalized again, potentially replacing literal percent-delimited filenames; importing relative assets from a volume root also constructed a redundant directory separator. | Treat selected/resolved icon files as literal paths, avoid double normalization and preserve the correct source-root boundary. |
| L04 | High | Helper request serialization and deserialization did not share full field validation; malformed fields could reach the UAC launch boundary before rejection. | Use shared validation for path qualification, embedded NUL, field lengths and target/environment compatibility before serialization and after parsing. |
| L05 | Medium | Helper JSON could silently accept duplicate environment properties; noncanonical numeric aliases of reserved argument names were accepted. | Reject duplicate keys case-insensitively and require canonical reserved variable names. |
| L06 | High | A command could become stale while validating its working directory or collecting the pre-launch window snapshot, after the previous freshness guard. | Repeat the confirmed-settings check directly before both normal Process.Start and elevated-helper Process.Start. |

## Source checks

- Reviewed current Runner, resolver, icon import/storage, helper protocol and shared-source dependencies, command search and argument rendering, settings and WPF styles, monitor selection/window evidence and polling, CI provenance/package/publish scripts, and regression fixtures.
- Checked Flow Launcher 2.1.4 host source: result ExecuteAsync completes before the launcher hides its main window. Host JsonStorage saves through a temporary file and atomic replacement, with a backup; no independent storage writer was added.
- Added seven source-defined cases in three existing test files. Direct inventory: **185 cases in 16 test files**. Build and packaging discovery gates both require at least 185 cases.
- Checked the four freshness-guard call sites and shared helper validation call sites against the current definitions.

## Remaining verification and decisions

Literal filesystem paths from Explorer and icon browsing are not expanded as templates; user-entered configured paths retain environment-variable syntax. File URIs are accepted for working directories. The extra freshness check narrows but cannot eliminate a race once Windows has begun a launch or the UAC prompt is already shown. Selected remote working directories and actual shell launches can still incur OS I/O delays. Native Windows argv, WPF, Explorer COM, UAC, actual monitor geometry, self-contained helper packaging, compilation, test execution and coverage remain unverified. No builds, tests, CI dispatches, package creation or releases were performed.

The next distinct validation gate remains the dedicated, explicitly authorized Windows runner, followed by separate manual issue #3.

Subsequent review: [execution validation and Explorer ordering audit](pre-ci-execution-audit.md).
