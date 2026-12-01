# v3.0.0 pre-CI implementation audit

Status: source implementation and static cross-checks completed for the approved code-first scope. **No build, test execution, coverage measurement, package creation or release publication has been performed.** Runtime behavior and build correctness remain unverified until the dedicated Windows runner is authorized.

## Roadmap traceability

| Requirement | Implementation | Regression test source |
| --- | --- | --- |
| Upstream #36 / PR #58 | CommandSearch: case-insensitive exact match, fuzzy fallback, ranking and autocomplete | CommandSearchTests |
| Upstream #31 / PR #60 | CommandArguments: Windows double-quote/backslash parser and quoted template expansion | CommandArgumentsTests |
| Upstream #30 / PR #61 | Missing/empty positional values, wildcard and count-based ranking | CommandArgumentsTests, CommandSearchTests |
| Upstream #63 | ExecutablePathResolver: consistent normalization, PATH/PATHEXT, App Paths, explicit relative paths, URL handling and work directory fallback | PathResolutionTests |
| Upstream #29 / PR #62 | LaunchOptions: CREATE_NO_WINDOW for batch wrappers; explicit elevated helper; safe visible-console fallback | LaunchOptionsTests, HelperLaunchRequestTests, PlacementPollingTests |
| Upstream #44 | CommandIconService: automatic/custom/default, decoded icon validation, portable content-addressed PNG/ICO assets, preview and fallback | IconServiceTests, SettingsTests, PathResolutionTests |
| Monitor modes and disconnect fallback | MonitorSelection, WindowPlacementService, Command and settings UI | MonitorSelectionTests, SettingsTests |
| Reliable new/existing window detection | WindowPlacementService: pre-launch HWND/process snapshot including hidden windows, stronger PID/start identity priority, constrained broker fallback, package family identity, native Terminal position and work-area geometry | WindowPlacementTests, PlacementPollingTests, TerminalArgumentsTests, NativeWindowSnapshotTests |
| Elevated execution | HelperLaunchRequest, LaunchOptions and independently built UAC helper with no arbitrary HWND/PID operations | HelperLaunchRequestTests, LaunchOptionsTests; actual UAC manual |
| Legacy migration and saves | SettingsMigration: explicit non-destructive JSON import, preserved old settings, normalized fields, case-sensitive save comparison, verification of Flow's actual persisted payload | SettingsTests |
| Identity and compatibility | Unique plugin GUID; new namespace/project/assembly/links, v3.0.0; host SDK 5.3.2 and net9.0-windows10.0.19041.0; independent .NET 10 LTS helper; MIT license retained | Manifest/project/reference static checks; actual installation pending |
| Release and coverage | Manual-only self-hosted build, test, coverage, package and release workflows; source tree/hash/version gates; store manifest draft | Actual workflow execution pending |

## Static inspection

- Read all 23 production C# files, both XAML files and independent helper entry point; reviewed project/solution references, SDK target and relevant Flow Launcher 2.1.4 API and storage source.
- Scanned source for remaining TODO/FIXME/NotImplementedException markers and old Wox namespace references. Old Wox path strings are intentionally retained in SettingsMigration for finding legacy configurations.
- Cross-checked project linked sources and resources, solution project paths, settings XAML Click handlers and selected-command bindings, plugin/store manifest fields, assembly/file version, icon and workflow runner/trigger definitions. No mismatches were found by these limited static checks.
- Prepared **209 source-defined test cases across 17 test files** (Fact methods plus InlineData rows; actual discovery and execution counts are unknown until CI). Includes pure tests, a safe native snapshot fixture, native argv comparison, a self-owned batch execution fixture and STA image fixtures. No fixture has been executed. Coverage is restricted to the main production assembly; linked helper logic is covered there, while actual helper entry point/UAC and real monitor moves remain manual validation.
- Original upstream issues and PRs were reviewed/adapted in the fork. The upstream repository was not modified.

See [deep code audit](deep-code-audit.md) and [final pre-CI regression audit](final-pre-ci-audit.md) and [boundary audit](pre-ci-boundary-audit.md) for additional defects found and fixed after the initial implementation review.

## Remaining verification / limitations

1. Confirm dedicated Windows runner labels, availability and explicit authorization. Workflow default label is runner-reborn-ci, not yet confirmed.
2. Run restore, compile, tests, coverage and package; review failures and fix them on that runner. No coverage percentage or green build claim can be made yet.
3. Validate real Flow Launcher 2.1.4+ installation and Windows 10 22H2/11 multi-monitor behavior. Task Manager may self-elevate even for a normal launch; Windows can deny non-elevated relocation. Use an explicitly configured admin command when required, not silent elevation. Windows Terminal/Happ/single-instance and protected windows remain subject to actual behavior. Same-application concurrent activation can still be ambiguous; generic window placement is best effort.
4. Validate settings and portable icons migration, mixed DPI, all placement modes, UAC, actual ZIP contents and upgrade/uninstall. A hidden test fixture requires a usable Windows desktop context.
5. The in-process plugin must match the .NET 9 Flow host even though that runtime has reached end of support. The independent helper uses .NET 10 LTS. Actual runtime compatibility remains a build/manual gate.
6. Merge the validated tree, obtain separate release approval, publish the verified artifact and submit a Plugin Store PR. Store approval, security scanning and CDN propagation are external dependencies. No release or store submission is performed during this stage.

See [manual verification](manual-testing.md) and [development/release gates](development.md).

Latest follow-up: [ordinary/elevated placement parity audit](pre-ci-elevation-regression-audit.md) (209 source-defined cases).
