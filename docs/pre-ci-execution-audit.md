# Eighth pre-CI audit — execution validation and Explorer ordering

Baseline: `526ec008be60955c2df8253295f1d7e6e34c2335`. Source-only review of draft PR #2. The owner prohibits compilation, automated test execution and CI until a dedicated Windows runner is authorized.

| ID | Priority | Finding | Source remediation |
| --- | --- | --- | --- |
| E01 | High | Elevated batch requests could pass helper-field validation but fail the actual child launch's length/environment validation only after the user accepted UAC. | Extract shared launch validation and run it before creating the elevated helper request, as well as when building the actual child launch. |
| E02 | Medium | The raw cmd wrapper length was checked using a fixed overhead allowance instead of the real system cmd path and generated wrapper. | Reuse the exact wrapper argument construction and include the system executable path in the preflight length check. The expanded-content check remains separate. |
| E03 | High | The fallback for minimized Explorer windows used COM collection order, not native window order, and could include windows absent from an incomplete enumeration. | Rank eligible windows by native enumeration order, preferring non-minimized windows, then deduplicate; discard incomplete native enumerations. |
| E04 | Medium | A command loaded from an existing host settings file could bypass the field validation performed by the settings editor and importer. | Revalidate the confirmed command before starting launch preparation. Invalid configuration is rejected with a user-facing message. |
| E05 | High | A directory accessible to the normal process may be unavailable to the elevated account; the helper silently omitted it and could inherit an unintended working directory. | Use a shared requested-directory/target-directory fallback in both processes, with an explicit warning if a requested directory becomes unavailable. |
| E06 | Medium | Settings-side batch-template validation examined a configured file URI without converting it to the local path used at launch. | Use file-URI-aware normalization when identifying explicitly configured batch files during save validation. |

## Source checks

- Reopened the launch and helper protocol, batch formatting and environment validation, settings UI/import, Explorer COM/native enumeration, path and monitor selection, packaging and manual-only workflows.
- Checked the shared working-directory and launch validation definitions and their call sites in the main project and the independently built helper.
- Added seven source-defined cases (five in LaunchOptionsTests, two in the new ExplorerPathsTests). Static inventory: **192 cases in 17 test files**. Build and packaging test-count thresholds match 192.
- No build, test, coverage measurement, package, release, or CI execution performed. GitHub reported PR #2 mergeable before this documentation commit and zero Actions runs.

## Remaining verification and decisions

The directory fallback is intentional: if a requested directory cannot be used, prefer the target's accessible directory, otherwise leave Windows' default directory behavior in effect and notify the user when a request was unavailable. Remote paths can still stall OS I/O, and cmd.exe has native UNC current-directory limitations. Batch-length preflight does not model arbitrary static shell expansions or script-internal reparsing. Explorer ranking preserves native order within visible and minimized groups; actual COM selection, Win32 window behavior, UAC, WPF and packaging need real Windows validation. No build correctness or runtime coverage claim is made from the source inspection.

Next verification gate: explicitly authorized Windows self-hosted runner, followed by separate manual issue #3.

Subsequent review: [convergence and severity review](pre-ci-convergence-audit.md).
