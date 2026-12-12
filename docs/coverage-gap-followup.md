# Coverage gap follow-up — 2026-12-01

## Latest verified 3.1.0 release

Source `63df019e75d6dd0ffa0db1883212359896d6ce36`, [validation 48903952746](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/48903952746), [publication 48904313135](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/48904313135). Plugin: 3278 tests, 3302/3430 lines, 3141/3363 branches, 586/603 methods. Helper: 1762 tests, 1241/1241 lines, 1568/1568 branches, 217/217 methods. No failures or skips. Published ZIP SHA-256 `891E3B8A926B80D2FC96D7B7BE66285F95125D35FA85A50AE60F0FD7CC1DBAFB`. These are historical 3.1.0 measurements, not a claim about 3.1.1.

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

## Second targeted source-only pass

Reopened the original Cobertura XML and TRX archive from run [46680516898](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46680516898). The following work extends the first correction pass without a new measurement:

| Area | Regression additions / hardening |
| --- | --- |
| ExecutablePathResolver and App Paths | Validate the canonical result after a file match, skip malformed or newly remote results without masking later candidates, retain remote policy, stop NUL input before drive queries or relative canonicalization; cover captured blank paths and PATHEXT fallback. |
| WPF editor | Explicit two-way, property-changed bindings on all 12 editable command fields; assert active source, original control value, user-like real item selection, retained bindings, resulting draft and saved value. |
| Flow/native window identity | Match only the exact Flow main-window type, skip zero handles, use the primary fallback if dispatcher is shutting down/canceled/unavailable; bound the dispatcher queue wait to two seconds. Cover actual owned-window eligibility observations, original-root creation identity, default polling budget, protocol/Terminal classification and optional hint failure. |
| Command arguments | Doubled quotes with static and dynamic arguments, native blank query, reconstructed token length rather than substituted-value length alone. |
| Icons | Reject protocol references and invalid storage roots before filesystem probing/writing, recheck canonical profile remote policy, capture path/directory coherently for cache keys, capture storage root for one import operation, reject malformed source settings paths. |
| Drag-and-drop | Reset failed drag gestures, handle expected WPF/COM/provider exceptions without propagating them or modifying drafts, retain a usable next gesture. |
| Elevated helper and search | Reject directory/non-EXE helper targets before constructing a UAC launch; null legacy records cannot hide valid search results. |

| Scope | Prior source floor | Additional cases | Current source floor |
| --- | ---: | ---: | ---: |
| Plugin | 2557 | 98 | 2655 |
| Helper | 1457 | 44 | 1501 |
| PowerShell | 297 | 0 | 297 |
| Total | 4311 | 142 | 4453 |

Counts are source-defined attributes and linked contracts, not actual test discovery or passing results. The 11 new Flow-window tests are plugin-only under the existing conditional compilation. The previous historical baseline is unchanged; 17 failed test executions still require revalidation. No coverage exclusions or reduced assertions. Defensive impossible conditions (e.g. invalid generated marker indices or validated enum defaults), compiler-generated WPF glue, separate release process instrumentation, native cursor fallback and actual interactive multi-monitor/UAC/modal/drag behavior are not claimed covered by source inspection. No work was executed on any CI runner.

Commits: [be8607c](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/be8607c00ed347d2ed39c53ef4d60f1d2ed0cbee), [09b770c](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/09b770c9df22fc52920bcc3974e3816125de4186), [41b263f](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/41b263fd9a334e8a895a32b1ef6d7005346b7522).

## Third targeted source-only pass

Reexamined the archived Cobertura XML from the historical diagnostic run 46680516898, including its partially hit branch conditions, and inspected the current sources. The following additions address remaining deterministically testable behavior and boundary failures rather than repeating identical cases:

| Area | Source changes and regression scope |
| --- | --- |
| Icon decoding and fallback | Validate all frame dimensions before decoding; bound frame count, retain first frame on equal area, reject malformed frame metadata, avoid redundant default-icon decoding, reject relative resolved-import references. |
| Display refresh | Snapshot provider-owned collections, reject null/malformed observations without discarding last valid choices, deduplicate native identities while preserving exact saved case variants, ignore invalid saved NUL IDs. |
| Settings persistence | Explicit data errors for a null collection or null command; verify lossless serialization of optional legacy null text fields. |
| Executable resolution | Invalid file URIs cannot fall through to PATH or App Paths; reject non-bare registry lookup names before probing. |
| Existing-window policy | One shared policy independently called by Runner and the elevated helper; explicit opt-in and Terminal new-window/ambiguous options remain enforced. |
| Native boundary contracts | Default helper target probe uses owned temporary files and refuses absent targets or directories; Flow monitor lookup falls back only after missing native monitor. |

| Scope | Prior source floor | Additional cases | Current source floor |
| --- | ---: | ---: | ---: |
| Plugin | 2655 | 87 | 2742 |
| Helper | 1501 | 32 | 1533 |
| PowerShell | 297 | 0 | 297 |
| Total | 4453 | 119 | 4572 |

The counts were checked against the GitHub compare diff and helper project linked-file list. The 32 shared rows are counted separately for each test assembly. Source changes are not a new successful validation. Coverage of generated WPF helper glue, separate release-process instrumentation, defensive unreachable paths and physical Windows desktop behaviors remains distinct; do not claim a new percentage or that the 17 old failures pass before authorized execution. No workflow configuration changes.

Commits: [da00603](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/da00603233b74cc7a076380ba646f294f0795e7e), [ecda01f](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/ecda01fe8fbbc6815bbef6bd2fd001b34c5cb52a).

## Fourth targeted source-only pass

Reviewed current source and regression fixtures against the historical coverage-gap inventory. This pass addresses concrete fallback and automation input problems, without fabricating a new uncovered-line inventory or adding duplicate tests solely to increase counts.

| Area | Source changes and regression scope |
| --- | --- |
| Executable resolution | Isolate expected file probe and canonicalization failures per candidate; a broken extensionless, COM or other PATHEXT candidate must not mask a usable next extension. Fifteen shared cases cover five expected exception families and their fallback behavior. |
| Settings migration | Accept only absolute, NUL-free migration roots; never probe relative to the process cwd if a special-folder lookup or profile path is missing or malformed. Continue through documented migration precedence after expected I/O and access failures. Thirty cases cover invalid roots and unavailable candidates. |
| Explorer discovery | Reject malformed source/location strings and nonintegral automation HWND values before ranking; preserve supported integral types and skip invalid handles without masking a valid later observation. Twenty-one cases cover malformed and supported values. |

| Scope | Prior source floor | Additional cases | Current source floor |
| --- | ---: | ---: | ---: |
| Plugin | 2742 | 66 | 2808 |
| Helper | 1533 | 15 | 1548 |
| PowerShell | 297 | 0 | 297 |
| Total | 4572 | 81 | 4653 |

The counts are verified from source diffs, not test discovery. Current-tree compilation, the 17 historical failures, and actual new line/branch/method coverage remain unverified. The next meaningful coverage iteration requires a fresh authorized report; generated WPF glue, native desktop operations and separately executed release helper instrumentation have not been artificially excluded. No workflow configuration changes or CI dispatches.

Commits: [f002b3e](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/f002b3e617a5b312414fb10eda460bc8266149d0), [526745c](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/526745c135f83f8a3b05e0651e83090621b117aa).

## Fifth targeted source-only pass

Reviewed the current native process identity and top-level snapshot boundaries. The production plugin and elevated helper share these source files; both test assemblies independently exercise their implementations.

| Area | Source changes and regression scope |
| --- | --- |
| Process image identity | Validate returned length against the actual text and original capacity in both initial and retry buffers. Fourteen cases cover valid, inconsistent and malformed lengths. |
| Package identity | Six cases validate length including the NUL terminator, rejecting a truncated or inconsistent package identity. The native contract is documented by [Microsoft GetPackageFamilyName](https://learn.microsoft.com/windows/win32/api/appmodel/nf-appmodel-getpackagefamilyname) and [QueryFullProcessImageNameW](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-queryfullprocessimagenamew). |
| Snapshot boundaries | Twelve cases verify expected native PID failures, partially written out parameters, invalid HWND sentinel and malformed class text. Keep a baseline observation even if no PID is available; exclude unverified live candidates. |
| Correlation policy | Eight cases verify that an unknown baseline PID cannot prove new-window creation, even when the candidate belongs to a freshly observed root. Explicit existing-window opt-in remains distinct, and shell association still requires positive new-root evidence. |

| Scope | Prior source floor | Additional cases | Current source floor |
| --- | ---: | ---: | ---: |
| Plugin | 2808 | 40 | 2848 |
| Helper | 1548 | 40 | 1588 |
| PowerShell | 297 | 0 | 297 |
| Total | 4653 | 80 | 4733 |

The counts are verified from source diffs, not test discovery. No additional build, test, workflow execution or release. No coverage exclusions. Actual current coverage, compilation and the 17 historical failures require fresh authorized validation. Do not infer the remaining exact line/branch gaps from the old report after the substantial source changes; physical desktop behavior remains a separate verification requirement.

Commits: [c9d5d7f](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/c9d5d7f7c4503452a3107e8d58ba96340a4fffe2), [652882e](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/652882ecfecb6d458112afdf3834220c60b02d20), [2e52796](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/2e52796016830c842e52da31d34478b54ad93a87).

## Sixth targeted source-only pass

Reviewed current source and regression fixtures; addressed concrete failure boundaries and transaction integrity rather than claiming new measurements from the old report.

| Area | Source changes and regression scope |
| --- | --- |
| Working directory | Treat expected directory-probe errors as unavailable and preserve documented executable-directory or shell-default fallback. Twenty shared cases cover five exception families across ordinary executable, batch, and URL launch paths. |
| Settings transaction | Validate and capture the absolute settings directory before asking the host to save; verify that the destination, collection identity, command order, and payload still match the original draft snapshots. Fourteen cases cover malformed metadata and host mutation during persistence, active configuration rollback and a successful retry. The rollback is in memory; a host write that changed disk is not claimed to have been undone. |
| Icon resolution | Contain expected lookup, metadata and decoder exceptions; reject invalid resolved paths and impossible file metadata before decoding or caching. Twenty-one cases check rejection, no unintended file probe and successful retry. |

| Scope | Prior source floor | Additional cases | Current source floor |
| --- | ---: | ---: | ---: |
| Plugin | 2848 | 55 | 2903 |
| Helper | 1588 | 20 | 1608 |
| PowerShell | 297 | 0 | 297 |
| Total | 4733 | 75 | 4808 |

Counts verified from GitHub source diffs and linked helper project, not actual test discovery. No additional build, test, workflow execution or release. No coverage exclusions. Actual current coverage, compilation and the 17 historical failures require fresh authorized validation. The historical diagnostic is not a reliable map of exact current coverage gaps after the subsequent additions.

Commits: [5e6725b](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/5e6725b39faaba81a339f235e18d122ecb0dad1b), [f7e33b6](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/f7e33b60610c06903b58a5070b0c327dc01dd1c5).

## Seventh targeted source-only pass

Reviewed search and settings preflight contracts. These are concrete input-validation fixes rather than a new measured coverage result.

| Area | Source changes and regression scope |
| --- | --- |
| Search | Ten cases check embedded NUL rejection before enumeration/fuzzy matching and the exact native command-line input length boundary. Valid exact and fuzzy search at the boundary remains supported. |
| Settings | Twelve cases verify that undefined placement or icon modes cannot be saved from an editor or directly through save preflight; the invalid draft is selected and can be corrected. Legacy import retains existing normalization behavior. |

| Scope | Prior source floor | Additional cases | Current source floor |
| --- | ---: | ---: | ---: |
| Plugin | 2903 | 22 | 2925 |
| Helper | 1608 | 0 | 1608 |
| PowerShell | 297 | 0 | 297 |
| Total | 4808 | 22 | 4830 |

Counts verified from GitHub source diffs, not test discovery. No additional build, test, workflow execution or release. No coverage exclusions. Actual current coverage, compilation and the 17 historical failures require fresh authorized validation. Further coverage-targeted changes require a current report rather than inferring gaps from the substantially older diagnostic.

Commits: [e68916f](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/e68916f2bb2a48a4425c2cfa487143c5ed7328d8), [4ba4f63](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/4ba4f63eb94ed1d7a63d30f3aa8909694505b1ef).

## Eighth targeted source-only pass

Reviewed current executable resolution and native monitor/Terminal recognition boundaries. Both production assemblies use the same source; added independent shared-contract cases to each test assembly.

| Area | Source changes and regression scope |
| --- | --- |
| Executable resolution | Read PATHEXT only after an exact extensionless probe fails, capture the result once, use the standard fallback if environment access fails, and retain independent App Paths lookup when obtaining or iterating PATH directories fails. Twenty-seven cases cover the exact path and five expected exception families. |
| Terminal alias recognition | Require an absolute NUL-free target and LocalApplicationData root. A missing or malformed profile or expected folder lookup failure cannot create a trusted relative alias or turn optional recognition into a launch failure. Preserve exact generic/stable/preview alias matching and safe extended DOS aliases. Twenty-three cases. |
| Monitor identity | Reject malformed native device identifiers even with valid geometry, and reject the invalid handle sentinel before native monitor reads or matching. Five cases. |

| Scope | Prior source floor | Additional cases | Current source floor |
| --- | ---: | ---: | ---: |
| Plugin | 2925 | 55 | 2980 |
| Helper | 1608 | 55 | 1663 |
| PowerShell | 297 | 0 | 297 |
| Total | 4830 | 110 | 4940 |

Counts verified from GitHub source diffs and linked helper project, not actual test discovery. No additional build, test, workflow execution or release. No coverage exclusions. Actual current coverage, compilation and the 17 historical failures require fresh authorized validation. The historical diagnostic is not a reliable map of current coverage gaps after 793 additional planned executions. Native interactive desktop verification remains distinct.

Commits: [3951b26](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/3951b26df18d5c494ab299225fb238767ec54172), [d75748e](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/d75748e108bf66e1f3e064a352b8e4fb10b57a2f).

## Measured-gap-only follow-up after d737b66

Baseline: successful [run 46698466019](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46698466019), tested commit d737b668ed6b44186f0286336065945b4ee57253. [Exact coverage-gaps.json and Cobertura XML](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46698466019/artifacts/15514921327) are authoritative for the old source line numbers below. Plugin: 2529/2576 lines, 2673/2740 branches, 465/474 methods with hits. Helper: 1219/1231 lines, 1538/1558 branches, 214/216 methods with hits. All 4940 executions passed.

| Original source file | Uncovered lines in d737b66 | Targeted response (source-reviewed, not measured) |
| --- | --- | --- |
| Infrastructure/ExecutablePathResolver.cs | 66–70, 160, 344, 349 (8) | Registry and relative canonicalization failures exercise the outer catch families; per-directory drive errors exercise the inner catch and continued search. The picker URI adapter is verified for malformed canonical paths and non-lossless decoding. Also cover incomplete UNC, relative streams, drive-less file URIs and null captured base. |
| Services/SettingsMigration.cs | 79, 140, 142, 296, 297 (5) | Inject only decoder/parent-path boundaries to exercise deferred exceptions, null decoder results, exact valid settings and fallback after parent lookup errors. Existing real JSON/Unicode cases remain. |
| Services/ExplorerPathsService.cs | 64 (1) | Invoke actual EnumWindows via native path ordering with a visible owned fixture and invalid HWND sentinel, no foreign window manipulation. |
| ViewModel/RunnerSettingsViewModel.cs | 102 (1) | Reload/discard while a modified selected command is pinned by the filter; verify fresh draft, detached subscriptions and selection. |
| ViewModel/RunnerSettings.xaml.cs | 39, 161, 180, 181, 224–228, 277 (10) | Default folder adapter with modal boundary substituted; real routed preview/move/drop handlers and actual generated ListBoxItem; positive/rejected drop, press/release/threshold, actual ContentElement parent. Fix move when source permits only copy/link. Native modal dialog/interactive OLE operation itself is not opened by fixtures. |
| Services/WindowPlacementService.cs | 99–105, 820 (8) | Real WPF Dispatcher and hidden owned HWND of matching host type, direct and cross-thread lookup; native GetCursorPos after forced physical-read failure. Actual Flow Application.Current non-null wrapper and its Windows collection access remain host integration boundaries; do not create a process-global Application singleton in the test process. |
| Infrastructure/CommandArguments.cs | 139, 255 (2) | Explicit opaque-marker parser contract (invalid/missing/overflow/out-of-range markers). Remove duplicate caret guard only after establishing placeholder entry already rejects it, including empty wildcard; existing unsafe caret fixtures retained. Remove unused false closing-quote argument (all callers enclose in quotes). |
| Infrastructure/MonitorSelection.cs | 26 (1) | Single exhaustive switch preserves default/unknown handling and exactly-once primary fallback, eliminating unreachable duplicate dispatch guard. Existing selection tests retained. |
| obj/Release/GeneratedInternalTypeHelper.g.cs | 25, 26, 33, 40, 41, 47–50, 57, 58 (11) | Generated WPF helper unchanged and not excluded from coverage. Not part of requested 36 own-source lines. |

Additional measured branch targets: resolver 93/136/142, icon roots 155/169/272, editor lifecycle 135/145, placement coordinator 70. All counts below are source case counts, not a coverage prediction.

| Scope | Last passing run | Added | New expected floor |
| --- | ---: | ---: | ---: |
| Plugin | 2980 | 76 | 3056 |
| Helper | 1663 | 40 | 1703 |
| PowerShell | 297 | 0 | 297 |
| Total | 4940 | 116 | 5056 |

Remaining integration limitations: actual native modal/OLE operation and actual Flow host application window collection; helper Program.Main is covered by release executable smoke execution in a child process but not instrumented by the current in-process collector, and private DisplayDescription is unused by helper. No report/filter exclusions or threshold relaxation. Some invariant-protected branches (e.g. rootStarted <= started after preceding validation) remain defensive. Exact current uncovered lines and percentages require one separately authorized final measurement. This pass did not build, run tests, dispatch workflows or release.

Commits: [03c448c](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/03c448c16b1266ab92f8fa0a77b38479b4796449), [0b947ea](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/0b947ea8b89c8b95de201cff4ef81ea9c248b80b), [5de17eb](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/5de17ebc6888417512e63ba3414a535cdcfac401), [f79019d](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/f79019d621a4df55dd423182f6e6f982a670cd37).

## Measured branch follow-up

Source-only continuation using the exact [validated d737b66 coverage gaps](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46698466019/artifacts/15514921327), not an estimated coverage report. The following original branch numbers refer to the tested commit, not shifted current source lines.

| Original source target | Response in this pass |
| --- | --- |
| CommandArguments.cs 137, 233, 256 | Negative marker index is already excluded by NumberStyles.None. Intermediate opaque-marker, batch and aligned metadata expansion limits have direct tests, including no-substitute alignment. Prior caret/quote and invalid-marker fixtures retained. |
| ExecutablePathResolver.cs 182 | Unexpected errors at five real resolution boundaries propagate rather than being mistaken for recoverable filesystem errors. |
| Runner.cs 209 | Six scenarios exercise genuine second helper serialization after a concurrent invocation supersedes placement; changed or removed commands never launch and equivalent confirmed commands retain launch semantics. Both normal EXE and batch helper transports use the actual serialization implementation. |
| CommandIconService.cs 327, 367, 370, 386 | Validate native extraction null/throw, missing file, excessive dimensions, valid frozen scaled pixels and invalid output-size boundary. Preserve HICON lifetime until the detached copy completes. Verify expected decoder exceptions recover and unexpected callback errors do not poison cache. |
| RunnerSettings.xaml.cs 219, 224–228 | WPF initializes Effects to AllowedEffects; rejecting a drop without clearing Effects falsely reports acceptance. Rejected copy/link/foreign/invalid/same-item drops now return None. Unexpected pointer-read errors clear stale gesture before propagating; all four drag boundaries tested. |
| RunnerSettings.xaml line 1 | Repeated real InitializeComponent invocation preserves the original controls and does not duplicate handlers. No generated helper changes or reflection-based calls just to inflate coverage. |
| RunnerSettingsViewModel.cs 119, 135, 323, 369, 375, 419 | Real filter rejects non-command input, equivalent null/empty search avoids redundant refresh, visible/hidden/pinned/absent import selection tested, contextless editor retains unconfirmed draft. |
| SettingsMigration.cs 110 | Single invalid-object check handles nonobjects and duplicate/undecodable property names, preserving strict save/import behavior. Existing malformed-shape fixtures exercise the consolidated check. |
| WindowPlacementService.cs 623 | Parent traversal already establishes rootStarted <= started at every iteration; remove duplicate comparison, test exact and adjacent boundary times. Friendly display-description native wrapper belongs only to plugin settings UI; no longer compile this unused adapter into the helper (shared decoder contract unchanged). |
| PlacementHelper Program.cs 11 | Friend test assembly directly calls the actual Main entry point under instrumentation using a validated owned batch request and bounded completion. Existing independent release EXE smoke fixtures retained. No elevation/foreign window movement. |

Source counts from GitHub comparison and linked helper project:

| Scope | Previous source floor | Added | Current floor |
| --- | ---: | ---: | ---: |
| Plugin | 3056 | 47 | 3103 |
| Helper | 1703 | 13 | 1716 |
| PowerShell | 297 | 0 | 297 |
| Total | 5056 | 60 | 5116 |

Limitations: none of the post-d737b66 source-only changes have been compiled or run. New native/WPF fixtures need Windows validation; the true Flow Application.Current non-null wrapper and real interactive modal/OLE/UAC boundaries remain distinct integration requirements. Some nullable collection guards are only defensive given the editor's current lifetime; do not mutate private fields or remove valid guards just for coverage. The 11 generated WPF helper lines remain in scope. No coverage exclusions or threshold relaxation. Actual remaining lines, branches and methods require a single fresh authorized run; do not claim a new measured percentage from these source counts.

Commits: [500b3c4](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/500b3c48c31e0b3d99f03d9a1a41b07fbd67c13c), [3d5c38b](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/3d5c38ba39ded1d10e4b6b52e6139bbcda6c6a35), [d0f0dbd](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/d0f0dbdc7b1aca5a6c12b92fa20b8bc5454dd79a), [697ade6](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/697ade6ea72e1f657426d2fa6ee5024eb71028ed), [4ed4eb6](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/4ed4eb6b7a54ebd03889dbd180d1688aa2147ec7).

## Exact-gap verification pass

Reopened the same [successful d737b66 artifact](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46698466019/artifacts/15514921327), including both exact coverage-gaps.json files. This is a source review of the already-targeted 36 own-source lines, not a new collector result. The eight-file mapping above remains the baseline. The additional fixtures exercise the remaining weak points in that mapping rather than adding unrelated matrices:

| Original target | Strengthened regression or fix |
| --- | --- |
| ExecutablePathResolver.cs 344, 349 and branches 338, 343, 348 | Reject empty/NUL canonical results, incomplete UNC shares, invalid server characters and non-letter drive roots before URI decoding. Test eleven malformed/valid canonical identity and literal escaping cases with the actual serialization core. |
| ExplorerPathsService.cs 64 | Native HWND enumeration fixture retained; explicitly reject zero and -1 before visibility, cloak and Z-order ranking callbacks. Two deterministic cases. |
| WindowPlacementService.cs 99–105, 820 | Real dispatcher shutdown skips the window collection. Native logical cursor fallback checks that failed physical sentinel coordinates cannot escape into the monitor query; actual MonitorFromPoint at origin is exercised independently of cursor position. Invalid native monitor/Flow HWND never reaches metadata lookup, cannot be published, and uses primary fallback exactly once; DPI restoration is checked. |
| MonitorSelection.cs 26 (old redundant dispatch guard) | Monitor selection now normalizes both zero and -1. Eleven cases prove invalid handles cannot bypass the primary fallback or escape as selected monitors. |
| RunnerSettings.xaml.cs 93 (related to targeted WPF handler lines) | Three cases drive real collection-view removal notifications before the VM has cleared detached selection. The modal picker cannot write to the detached command; no prompt, persistence, or mutation on stale result. |

The previous targeted tests remain in place for the other old line gaps (resolver exception boundaries, settings decoder and parent lookup, filter pin reset, folder/drag/drop handlers, content ancestry and argument marker parsing). The actual host Application.Current non-null adapter, native modal dialog and interactive OLE/UAC remain integration boundaries; the test process deliberately does not instantiate a global WPF Application or request elevation. Generated WPF helper remains unchanged and included in coverage. No coverage filter or threshold changes. The new source is not compiled or executed; no inference of 100% coverage is made.

| Scope | Previous source floor | Added | Current floor |
| --- | ---: | ---: | ---: |
| Plugin | 3103 | 39 | 3142 |
| Helper | 1716 | 16 | 1732 |
| PowerShell | 297 | 0 | 297 |
| Total | 5116 | 55 | 5171 |

Commits: [6c73f08](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/6c73f08f548a861e351d88f222ef17d765d6cd5e), [36fec0d](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/36fec0d2aaf581adde3c864c443beb00a7ef8e83). Counts verified from GitHub source differences and conditional helper compilation. Actual new coverage requires one separately authorized measurement.

## Targeted fixture reachability review

This continuation addresses the original measured lines, not newly inferred coverage. Baseline is [run 46698466019 on d737b66](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46698466019); the new source has not been executed.

| Original target | Review and change |
| --- | --- |
| CommandArguments.cs 139 | Numeric TryParse alone accepts some noncanonical representations such as leading zeros and trailing NUL characters. Require exact invariant-decimal marker identity before table indexing. Six invalid-marker cases and three valid multi-digit boundary cases. |
| RunnerSettings.xaml.cs 180–181 and 224–228 (routed handlers) | Raise the actual tunneling Mouse.PreviewMouseDown event on a generated ListBoxItem and actual bubbling MouseMove on the same container; WPF itself produces the button-specific event. Do not manually inject a Source on a direct event. Add right-button rejection to prove the left-button handler is not called. Existing drop and reorder fixtures retained. |
| WindowPlacementService.cs 99–105 | Four real STA/Dispatcher cases: owning thread and cross-thread lookup, with or without a created matching HWND, skipping an uncreated matching window and an unrelated created window. No process-global WPF Application is created. |
| SettingsMigration.cs 296–297 | Four malformed successful parent-directory results (null, empty, relative, embedded NUL) verify no relative probe and fallback to the actual absolute local profile candidate. Existing expected exception-family cases retained. |

Source counts verified from the GitHub compare and linked helper project: 18 plugin additions (all InlineData) and 9 helper additions; 3160 + 1741 + 297 = 5198 planned executions, up 258 from the last successful measured run. Commit [1352a7c](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/1352a7c12b66bab939237f9b55b620326581cda1). No coverage exclusions, workflow changes, compilation or test execution. Remaining uncertainty is actual execution coverage, particularly the real Flow Application.Current non-null adapter and OS modal/interactive OLE boundaries. Additional fixtures for already-addressed lines cannot establish 100% without a new collector report; preserve the generated WPF helper in the denominator.

## Final measured-gap pass after 6840c11

Authoritative baseline: successful [run 46741380633](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46741380633), commit 6840c11a652be34fc97c9d59487c1d22d4583b2a, [coverage artifact](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46741380633/artifacts/15539277066). All 3160 plugin, 1741 helper and 297 PowerShell executions passed (5198/5198). The baseline included the WPF-generated helper: plugin 2595/2607 lines, 2741/2758 branch outcomes, 485/490 methods with hits; helper 1241/1241 lines, 1567/1568 branch outcomes, 217/217 methods with hits. Excluding only the identified generated WPF helper, the comparable authored baseline is 2595/2596 lines (99.96%), 2741/2758 branches (99.38%), 485/485 methods (100%). All line numbers below refer to that measured commit.

| Original measured gap | Response (source-only, unmeasured) |
| --- | --- |
| WindowPlacementService.cs:101 and branch 98 | Real WPF Application with actual Application.Windows collection, matching hidden HWND and uncreated/foreign windows. Test actual production GetFlowWindow with no application, empty collection, populated collection, owning/worker thread and closed window. The single once-per-AppDomain lifetime fixture is ordered last (test assembly already disables parallelization), shuts down normally and verifies Application.Current is cleared. No private framework state mutation. |
| RunnerSettings.xaml.cs branches 99, 177, 199, 255 | Consolidate membership checks into the shared ContainsDraft boundary, preserving rejection of null/unloaded or detached collections. Previously passing actual picker, mouse and drop fixtures continue to exercise the handler paths. Additional membership/collection-lifetime fixtures verify null, present and absent drafts. |
| RunnerSettingsViewModel.cs branches 91, 101, 103 | Replace private nullable setter with explicit non-null ReplaceCommands operation. Its only callers construct a fresh collection on load/discard/import; neither same-instance nor null assignment can occur. Keep old subscription cleanup, edit-pin preservation/reset and explicit notifications. |
| RunnerSettingsViewModel.cs branches 158, 199, 217, 236, 242 | Subscription handlers only exist after installation of the non-null draft and view; remove redundant null tests within that invariant, retaining pre-load guards at public entry points and membership boundary. Preserve detached selection clearing, dirty-state comparison and filter refresh. |
| RunnerSettingsViewModel.cs branch 292 | SaveChanges captures and validates non-null draft before invoking SaveChangesCore; the private method now receives that validated collection rather than rechecking an impossible null. |
| RunnerSettingsViewModel.cs branch 398 | Real contextless editor reads LegacySettingsFile through the standard profile fallback, compared to the same actual resolver without a host directory. |
| RunnerSettingsViewModel.cs branch 422 | After ReplaceCommands installs a non-null view, selection retention uses that view. Preserve existing hidden/visible/pinned/absent import fixtures, add load/import membership test. |
| PlaceCoreAsync state machine, one unlocalized branch in both assemblies | Cobertura class/method counters report 21/22 branch outcomes but the 20 source-mapped outcomes are all covered. Exact hidden IL branch is not localized by the report. Nine shared tests deliberately suspend each await independently using gated incomplete tasks, then exercise success, negative confirmation, fault, active-request cancellation and foreign cancellation (false catch filter). Assert process/lease retention during suspension and exactly-once cleanup after completion; no real process launch, arbitrary sleep or elevation. |
| obj/Release/GeneratedInternalTypeHelper.g.cs, 11 lines / 5 methods | WPF markup compiler generates this generic reflection bridge for internal types/properties/events. There is no authored decision logic in the reported class (zero branches). For meaningful authored-code measurement, exclude only `[Flow.Launcher.Plugin.Runner.Reborn]XamlGeneratedNamespace.GeneratedInternalTypeHelper` in plugin coverage.runsettings. Do not exclude XAML initialization, other generated types, CompilerGeneratedAttribute, async state machines or handwritten code. Existing real XAML binding and event tests remain. Previous raw baseline retained above for transparency. |

Source counts verified from GitHub comparison and linked helper project:

| Scope | Last measured passing | Added | New expected floor |
| --- | ---: | ---: | ---: |
| Plugin | 3160 | 12 | 3172 |
| Helper | 1741 | 9 | 1750 |
| PowerShell | 297 | 0 | 297 |
| Total | 5198 | 21 | 5219 |

Commits: [e59cfde](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/e59cfdef2d11b527829a3c6ed73b9770898d9243), [51a6178](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/51a61783d26985563e93357df7d3863600efeaf5), [9b0501b](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/commit/9b0501b74e6fbc8a6ae46d36ced00747d4a52ade). The test code and changed invariants were reviewed statically. No compilation, test execution, CI, packaging, release, threshold relaxation or broader exclusions. Actual authored line, branch and method coverage is not yet measured; the unlocalized state-machine outcome and Windows Application fixture require the next separately authorized run. Physical multi-monitor, UAC, actual installed Flow Launcher and dedicated runner release validation remain separate acceptance requirements.

## Final asynchronous edge and branch-evidence follow-up

Added twelve shared cases to both test assemblies: pending polling resuming after timeout, supersession with a normally completing await, lease disposal without cancellation, fault and foreign cancellation without a lease, and successful completion with or without a lease. Four further combinations within those twelve cases check asynchronous confirmation and throwing process disposal with and without a lease, preserving diagnostic order and exactly-once cleanup. These target the still-unlocalized async state-machine outcome, not a new measured gap. The plugin and helper now also retain the native Coverlet JSON alongside Cobertura, so the next authorized artifact can expose branch IL offsets and outcomes even where Cobertura has no matching line. Existing coverage filters remain unchanged; no workflow triggers or thresholds changed except the expected test-count floors (3184 plugin, 1762 helper, 297 PowerShell; 5243 planned executions). No build, test, CI or release execution. Actual coverage remains unverified until separately authorized measurement.

## Confirmed 100% diagnostic coverage

[Hosted run 46747359248](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46747359248) tested source `f6bc82164fd58f32cd99bfe4d548c7d22e81c125`. Both assemblies built successfully, all 5,243 checks passed (3,184 plugin, 1,762 helper, 297 PowerShell), no xUnit failures/skips. Plugin: 2594/2594 lines, 2726/2726 branches, 486/486 emitted methods with hits. Helper: 1241/1241 lines, 1568/1568 branches, 217/217 emitted methods with hits. Both coverage-gaps reports were empty. The only explicit exclusion is the generated WPF reflection bridge. Real desktop acceptance and the dedicated-runner public release gate remain pending.

## Desktop acceptance follow-up (v3.0.1 and v3.0.2)

[Hosted run 47084239976](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47084239976) tested `a56c79102539d47891432feebc05cb385ec59254`: plugin 3209/3209 tests, 2614/2614 lines, 2750/2751 branches, 490/490 reported methods; helper 1762/1762 tests, 1241/1241 lines, 1568/1568 branches, 217/217 reported methods. All 297 PowerShell checks passed, total 5268. One incomplete branch entry remains in WindowPlacementService.cs; no new exclusions. Package artifact [15708555866](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47084239976/artifacts/15708555866) was built successfully. Owner reported successful ordinary and elevated same-monitor placement including ordinary Task Manager with existing-window relocation enabled. v3.0.2 fixes the selector arrow and adds two UI geometry cases (plugin floor 3211); these changes have not been built or measured. No new CI or release in this source-only pass.

The raw Coverlet JSON from artifact 15708725540 pinpoints the remaining branch in CaptureVisibleFlowTarget(), line 88, IL offset 6, path 0, ordinal 0, zero hits. The offset is consistent with the leading compiler-generated method-group delegate cache check, not a source-level placement decision. Use an explicitly constructed static readonly Flow-window reader delegate; keep the native observation per invocation, the real wrapper tests and all selection/fallback fixtures. No coverage filter or threshold change. Fresh measurement required.

## Confirmed v3.0.2 coverage and package

[Hosted run 47091388197](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47091388197) tested source `4df46b852b5a65865138e9963c1325153e326d88`. Plugin: 3211/3211 tests, 2615/2615 lines, 2749/2749 branches, 490/490 reported methods. Helper: 1762/1762 tests, 1241/1241 lines, 1568/1568 branches, 217/217 reported methods. Both gap reports empty. All 297 PowerShell checks passed, total 5270; zero xUnit failures/skips. The explicit cached delegate removed the reported gap without any new coverage exclusions. [Verified test package](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47091388197/artifacts/15710953699), inner ZIP SHA-256 `CDBFC8AA9DF0184C84DCA60355BBE06EEA6145893445A232C45A7AD8A65851C9`. This follow-up updates documentation only after the measured source; production code, tests, build and package scripts and metadata are unchanged. Final physical-desktop recheck and dedicated-runner public release validation remain pending.

## Owner acceptance (2026-12-03)

The owner reported that the final v3.0.2 build works and looks correct after desktop testing. No outstanding code defect was reported. This completes the owner's desktop-feedback scope, not every exhaustive compatibility combination. Remaining public release and Store work: [#5](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/issues/5). Historical validation figures and coverage scope above are unchanged.

## Public release promotion (2026-12-03)

[Hosted publication run 47095200114](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47095200114) verified provenance, archive integrity and SHA-256 and published [stable v3.0.2](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/tag/v3.0.2). The public asset digest matches the original tested ZIP (CDBFC8AA9DF0184C84DCA60355BBE06EEA6145893445A232C45A7AD8A65851C9). No source or binary rebuild; workflow and documentation changes only. The former self-hosted-only release policy is superseded by GitHub-hosted validation and publication.
