# Coverage gap follow-up — 2026-12-01

## Measured baseline (historical)

Source: `36d25b6f61a5ac8b8664af515eec634c1e557c60`, [hosted diagnostic run 46680516898](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46680516898), [raw TRX and Cobertura ZIP](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46680516898/artifacts/15504883684).

| Assembly | Lines hit | Branches hit | Emitted methods with hits | Tests |
| --- | ---: | ---: | ---: | ---: |
| Plugin | 2326/2400 (96.92%) | 2382/2494 (95.51%) | 427/449 (95.10%) | 2429/2445 passed |
| Helper | 1149/1169 (98.29%) | 1426/1470 (97.01%) | 196/207 (94.69%) | 1404/1405 passed |
| PowerShell contracts | n/a | n/a | n/a | 297/297 passed |

The two test projects executed 17 failing cases in total; these raw counters are diagnostic evidence, not successful validation or a release authorization. Coverage counters use the original filters and denominators; do not compare a hand-estimated new percentage with this run.

## Corrective source changes

| Failing group | Executions | Change |
| --- | ---: | --- |
| Real WPF editor bindings | 12 | Attach the actual XAML control to an invisible HWND on its STA, run layout and dispatcher, assert an active binding and the actual source before editing; retain all persistence assertions. |
| Routed settings selection and delete | 2 | Load the collection before binding, opt out of implicit collection-current-item synchronization, preserve the two-way SelectedItem binding with SetCurrentValue; exercise selection, add, save and delete in a live presentation source. |
| Embedded NUL path | 2 | Reject/preserve NUL before native environment-variable expansion or URI decoding can truncate it; test raw, quoted, URL and file URI forms in both assemblies. |
| Locked cached icon | 1 | Recognize the two documented filesystem exception families observed for read/replace sharing violations; retain checks for intact old data, no partial temp file and recovery after unlock. |

The corrections are proposed and committed, but their passing status cannot be established without a new authorized Windows run. There were no test removals or coverage filter changes.

## Remaining baseline line-gap inventory and targeted regression work

The actual XML has line-level branch annotations (the `branch` attribute uses `True`/`False`). Class-level source lines can overlap; below is a source inventory, not a recalculation of aggregate coverage.

| Baseline source | Plugin missed lines | Helper missed lines | Follow-up |
| --- | ---: | ---: | --- |
| GeneratedInternalTypeHelper.g.cs | 11 | — | Compiler-generated WPF glue. Retain the reporting scope; do not invoke generated private reflection helpers solely for a percentage. |
| RunnerSettings.xaml.cs | 15 | — | File and folder selection adapter acceptance/cancellation, active list selection/delete, actual routed refresh, logical-only ancestry; real modal prompts and OS drag loop require a desktop. |
| ExplorerPathsService.cs | 13 | — | Read-only native discovery smoke, missing COM registration, null activation and disconnected/invalid COM release cases. |
| CommandIconService.cs | 11 | — | Deterministic path canonicalization and filesystem failures, metadata/decoder failures, import failure containment, malformed profile bases, cache expiry and recovery with unchanged metadata. |
| WindowPlacementService.cs | 13 | 11 | Default native move/confirmation rejection, same-monitor confirmation on an owned fixture, Terminal hint with explicit position, native root identity, expected process access failures, invalid class handle and safe Flow-window fallback. |
| SettingsMigration.cs | 3 | — | Existing malformed Unicode/import/verification regression fixtures exercise rejection; some alternate exception handlers are runtime-specific defensive fallbacks. |
| CommandArguments.cs | 3 | 3 | Consecutive quoted characters, native separators, static tabs in dynamic templates. Internal marker-integrity and duplicate caret guards remain fail-closed defenses; do not manufacture invalid internal state. |
| ExecutablePathResolver.cs | 3 | 4 | Raw NUL validation, captured executable literal percent identity, trailing separator of extended paths, device namespace rejection, default PATHEXT. |
| RunnerSettingsViewModel.cs | 1 | — | Unloaded editor add/delete/import guard, active selector integration and display refresh. |
| MonitorSelection.cs | 1 | — | Existing cases cover each supported mode, invalid enum and fallback. The defensive switch default is unreachable after enum validation for the current enum. |
| Helper Program.Main | — | 1 | Self-contained executable smoke already exercises the entry point in a separate process; test-host Cobertura does not instrument the release process. |
| DisplayChoice.Id | — | 1 | Shared fixture verifies the record identity and label. |

Additional branch-focused tests cover broker activation only when a fresh live ordinary process does not own the launch, stable/preview Terminal family matching, stale elevated Explorer preparation, default operations rejecting invalid elevated requests, idempotent disposed lease cancellation, and null legacy command collections.

## New source-defined counts and next validation

| Scope | Previous cases | New cases | Current floor |
| --- | ---: | ---: | ---: |
| Plugin xUnit | 2445 | 112 | 2557 |
| Helper xUnit | 1405 | 52 | 1457 |
| PowerShell fixtures | 297 | 0 | 297 |
| Total executions | 4147 | 164 | 4311 |

Plugin: 375 Facts + 2182 InlineData rows. Helper: 212 Facts + 1245 InlineData rows, including 1444 shared cases compiled against the separate helper assembly, 3 release executable smoke cases and 10 entry-adapter cases. These counts are source-defined and discovery is not yet verified.

Commits:
- [27501f9](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/27501f9dccb75cb6360abcfd5ce8ebb3f19d07e6): WPF and NUL corrections, first native regression group.
- [5853fa1](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/5853fa105468bed2650a35abb62e10540ac5a0eb): icon and filesystem failure boundaries, cache recovery, native adapters.
- [3fee95c](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/3fee95c8a11cfdb64cfd474c18bc859e7245c611): remaining UI, COM, process identity and broker scenarios.

No new CI/build/test executions were authorized in this corrective pass. No automatic workflow trigger, release, merge, or coverage exclusions were introduced. The next authorized validation must compile both assemblies, execute every expected case, require zero failures/skips, record actual new counters and inspect any remaining uncovered executable behavior. Physical multi-monitor, UAC, actual drag/drop and interactive modal tests remain separate manual requirements.
