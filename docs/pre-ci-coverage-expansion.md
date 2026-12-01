# Coverage expansion — source-only pass

## Verified baseline

[Successful hosted validation 46559973196](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46559973196), commit 0bccfebea573327705f783c39e2d3cbe50b91e79: 334/334 tests passed, 1,269/1,995 lines (63.61%), 1,389/2,160 branches (64.31%), 224/322 reported methods with hits (69.57%). These values describe that commit only.

The downloaded Cobertura report guided the expansion: Runner orchestration, Explorer COM discovery, WPF panel handlers, placement orchestration and native boundaries were the largest gaps. The original coverage filters are unchanged. No exclusion or percentage inflation was introduced.

## Additional source-defined cases

| Area | Added |
|---|---:|
| Runner and launch orchestration | 34 |
| Settings/host integration | 12 |
| Explorer discovery | 12 |
| Placement orchestration | 15 |
| Window movement and confirmation | 18 |
| WPF settings panel | 11 |
| Utility/model/converter coverage | 28 |
| Argument, path, registry and migration boundaries | 33 |
| Shared elevated helper | 11 |
| Icon management | 4 |
| Native owned-window fixtures | 4 |
| **Total** | **182** |

The suite now defines 516 cases across 26 test files. The discovery floor is 516. Existing 334 cases plus 182 new cases were counted from source; this is not a test execution result.

The new fixtures exercise real orchestration with injectable OS/host boundaries, avoiding external application launches, UAC prompts and foreign-window movement. Explorer's bounded coordinator and filtering, native window move calculations, WPF dialog handling, and elevated launch orchestration share the actual production code with tests. The parameterless RelayCommand constructor now rejects a null action consistently with its other overload. Temporary files, owned windows and uniquely named HKCU registry entries are confined to fixtures and cleaned up when tests execute.

## Remaining verification

- No new build, test execution or coverage measurement has been performed. The expanded source is not yet compile- or runtime-validated.
- The objective is the highest meaningful coverage, approaching 100% where feasible. Generated WPF glue, native OS failures, actual shell dialogs, real multi-monitor/UAC behavior and the helper executable entry-point adapter may require additional integration or manual verification.
- On the next explicitly approved run, inspect discovery counts, failures and the actual per-file Cobertura results before selecting additional gaps. Do not assume the new suite passes or reaches 100%.

## Execution lock

The push trigger was removed in 6889f752697249cbd78b198bab5b5c9b407d5feb. Validate Reborn is workflow_dispatch only on windows-2025. The release workflow was left unchanged. No CI runs were started during this pass; prior history contains exactly two runs. Keep PR #2 draft and do not merge or publish.

## Second source-only pass

The suite now defines **624 cases in 30 test files**, independently recounted from all 30 files (246 + 378). Added 108 cases to the previous 516-case suite:

| Area | Added |
|---|---:|
| Native display and window enumeration | 24 |
| Executable resolution and filesystem failure paths | 34 |
| Native process identity and parent snapshot | 25 |
| Monitor metadata, lookup and native Terminal positioning | 25 |
| **Total** | **108** |

Corrections: reject partial monitor enumeration when individual monitor information is unavailable; preserve the last successful list in the settings view model. Reject a remote working-directory base before local-only relative path normalization, since full-path normalization may query short names on network drives. Continue searching subsequent PATH directories after IO, access or security errors in a single entry. Native process and resolver adapters are immutable and reused in hot paths.

New fixtures exercise the production algorithms with controlled native return values, including short-circuit conditions, buffer retries, process-handle cleanup, complete vs partial snapshots, fallback monitor selection, and DPI restoration. No coverage exclusions were added or changed. Shared helper source is still linked into its independent project. The floor is now 624.

No new builds, test executions or coverage measurements. The original successful 334-case run remains the only verified baseline. Review the expanded suite and actual per-file coverage after explicit approval; do not infer 100% from the source-defined test count. The workflow remains manual-only, Windows 2025 hosted runner. No merge or release.

## Third source-only pass

The suite defines **740 cases in 32 test files**, independently recounted from all files (307 + 433). Added 116 cases since the previous 624-case pass, and 406 since the verified 334-case baseline.

| Area | Added |
|---|---:|
| Bounded settings-file reads, import, persistence and helper JSON | 43 |
| Icon cache expiry, bounds, profile and validation | 17 |
| Native Windows argv comparison | 28 |
| Real CMD argument preservation | 11 |
| Batch template and length validation | 5 |
| Placement polling, coordination and cancellation | 12 |
| **Total** | **116** |

Changes: extract bounded stream reading for deterministic short-read, truncation and growth fixtures; normalize malformed helper JSON exceptions to ArgumentException before probing the target; isolate automatic icon cache time and resolver dependencies for deterministic expiry and eviction tests; prevent local-only custom icon lookup from normalizing network-backed profile bases; catch security errors during local icon lookup; use the same file-URI normalization for imported relative references as the caller. The native argv and CMD fixtures exercise the actual Windows APIs and cmd wrapper when authorized. Placement fixtures cover cancellation during delay, observation and confirmation without timing races. Coverage filters remain unchanged.

All additions remain source-defined and have not been built or executed. The discovery floor is 740. The actual coverage of the expanded suite is unknown until an explicitly authorized Windows run; the last measured 334-case baseline is unchanged. No automatic triggers, merge or release.

## Fourth source-only pass

The suite defines **861 cases in 35 test files**, independently recounted from all files (355 + 506). Added 121 cases since the previous 740-case pass, and 527 since the verified 334-case baseline.

| Area | Added |
|---|---:|
| App Paths registry precedence, failure and remote policy | 27 |
| Monitor capture and final native window identity | 28 |
| Runner launch fallback, stale requests and diagnostics | 13 |
| Settings collection, filter, selection and display state | 9 |
| Exact launch protocol, command and environment limits | 44 |
| **Total** | **121** |

The registry lookup now uses the same deterministic search logic with injectable read/probe boundaries and continues after unsupported registry-view operations. Capture uses the production selection algorithm with injected observations; final window identity rejects nonpositive PID/creation-time and unavailable class evidence before any native lookup. Coverage filters remain unchanged. Tests cover exact count/length limits and one-unit overflow, not just normal input.

No new build, test execution or coverage measurement. The test count is source-derived, not a discovery result. The discovery floor is 861. The most recent measured coverage still describes the 334-case baseline only. Further validation must wait for explicit owner approval. No merge or release.

## Fifth source-only pass

The suite defines **944 cases in 36 test files**, independently recounted from all files (398 + 546). Added 83 cases since the previous 861-case pass, and 610 since the verified 334-case baseline.

| Area | Added |
|---|---:|
| Explorer window eligibility, COM lifetime and ranking | 11 |
| Icon validation cache metadata, eviction and recovery | 5 |
| Ordinary/elevated launch and placement process ownership | 16 |
| Window evidence, package matching, ancestry and geometry | 51 |
| **Total** | **83** |

Corrections: discard zero Explorer HWNDs before native ranking; record STA observations outside the discovery worker's exception-swallowing boundary so an assertion cannot accidentally pass when discovery returns null; use deterministic icon validation cache metadata and explicit invalidation tests; keep public xUnit theory signatures independent of the internal window-evidence enum. The process ownership fixtures use an unstarted Process subclass and assert disposal and lease transfer without launching any application. Coverage filters remain unchanged.

No builds, test executions or new coverage measurements were performed. The count is source-derived, not verified by test discovery. The minimum discovery floor is 944. Further source-only additions should address concrete uncovered behaviors rather than duplicate cases: new measured per-file coverage and compilation results are necessary to identify the remaining coverage gaps reliably. Obtain explicit owner authorization before any CI run. Actual UAC, multi-monitor hardware, WPF host integration and native API errors remain verification boundaries. No merge or release.

## Sixth source-only pass

The suite defines **1,022 cases in 36 test files**, independently recounted from all files (438 + 584). Added 78 cases since the previous 944-case pass, and 688 since the verified 334-case baseline.

| Area | Added |
|---|---:|
| Window identity recheck and cancellation during confirmation | 8 |
| Template metadata, formatting and exact limits | 33 |
| Terminal global options and command segments | 23 |
| Settings publication, persistence and retry | 7 |
| Query ranking, empty quoted aliases and autocomplete | 7 |
| **Total** | **78** |

Revalidate window identity immediately before native relocation writes, reducing the handle-reuse race during geometry collection. Check cancellation before and after confirmation delays, identity checks and completed monitor observations, restoring DPI context on failure. The new host-save fixture observes active results while the host is writing and verifies rollback or publication after persisted payload verification; assertions are outside the production exception boundary. No coverage filter changes.

No build, test execution or coverage measurement. The count is source-derived, and the minimum discovery floor is 1022. Static inspection cannot establish compilation or actual line/branch coverage. The remaining coverage gaps must ultimately be measured with the expanded suite on explicitly approved Windows CI; avoid adding duplicate scenarios just to increase counts. No merge or release.

## Seventh source-only pass

The suite defines **1,048 cases in 36 test files**, recounted independently (445 + 603). Added 26 cases since the preceding pass and 714 since the verified 334-case baseline.

| Area | Added |
|---|---:|
| Native move failure and restoration boundaries | 8 |
| Terminal alias, Task Manager and shell executable identity | 10 |
| Process identity failure without image or package lookup | 1 |
| Real ICO decoding, largest-frame selection and invalid assets | 7 |
| **Total** | **26** |

Test reliability: disable parallel xUnit collections because test classes share Runner's process-global host, active commands, icon storage/cache and environment variables. Explicit concurrency fixtures retain their own tasks and threads. Record supersession, cancellation and ownership observations outside production exception handlers; assert exact failure diagnostics instead of accepting any warning. This avoids tests falsely passing when a callback assertion is swallowed by a best-effort operation.

The existing summary script now also emits coverage-gaps.json, containing class-level uncovered source line numbers and incomplete branch evidence from the same Cobertura report. It preserves raw condition coverage and does not sum duplicate source lines across classes. The existing aggregate counters and coverage filters remain unchanged.

No builds, tests, workflow dispatches or new coverage measurements were performed. The new report generation, ICO decoding fixtures and expanded suite are not runtime-validated. The helper's independent executable entry adapter, real host, UAC, actual monitor hardware and generated glue remain verification boundaries. The discovery floor is 1048. At this stage further static test-count increases are not evidence of additional coverage; use the next explicitly approved Windows run to identify and prioritize actual gaps. No merge or release.

## Eighth source-only pass

The suite defines **1,114 cases in 37 test files**, independently recounted (484 + 630). Added 66 cases since the preceding pass and 780 since the verified 334-case baseline.

| Area | Added |
|---|---:|
| Decoded filesystem paths, literal percent escaping and CMD reference length | 20 |
| Persistence failure contracts, field equality and truncated Unicode | 27 |
| Native elevated request serialization | 13 |
| Exact elevated wire limits and escaped JSON expansion | 3 |
| Search excludes invalid decoded file fields | 3 |
| **Total** | **66** |

Production changes: validate decoded NULs before drive, filesystem or relative normalization operations; reject invalid decoded file fields during import and command validation while preserving literal percent-escaped names and non-file URLs. The resolver, icon lookup and working-directory selection enforce the same boundary. Count case-insensitive CMD variable references in expanded command-length validation, including manually supplied helper requests. Persistence verification returns false for security failures and uses a shared deterministic reader seam. Avoid normalizing the target twice in the validity predicate.

New fixtures verify exact transport through Windows argv decoding, helper protocol limits (including JSON Unicode expansion), field-for-field saved configuration equality and predictable failure handling. The Windows URI decoding contract was statically checked against .NET 9 Uri.GetLocalPath source. No coverage filters were modified.

No builds, tests, coverage measurements or workflow dispatches performed. The source-defined count is not actual test discovery or measured coverage; the floor is now 1114. The independent helper entry adapter, real host, native integration and hardware remain runtime verification boundaries. Further source-only test expansion should address concrete uncovered behavior rather than duplicate cases. No merge or release.

## Follow-up dialog boundary and dedicated runner audit (2026-12-01)

Dialog creation/selection and legacy settings discovery now share the UI error boundary. A modal selection cannot overwrite a command selected after the dialog opened. Added four dialog-failure cases and one modal-reentrancy case; the source-defined minimum is 1119, not a discovered or executed count. CI and publication are explicitly gated to an owner-selected self-hosted Windows runner; no hosted fallback. .NET 9 end-of-support is documented as a host compatibility constraint. No builds, tests, coverage measurement, dispatch or publication in this pass.

## Separate helper assembly validation (source only)

Added a .NET 10 Windows test project referencing the actual independently compiled helper, reusing 551 source-defined cases in 17 shared behavioral fixture files (plus two support files) and adding three bounded release-executable smoke cases. The new helper suite floor is 554; these overlapping cases are not counted as new unique plugin tests. Plugin floor remains 1119. Separate Cobertura filters and report directories prevent conflation of metrics. The packaging gate now requires both passing suites and verifies both test assemblies and helper build/test copies. The smoke invokes the exact win-x64 self-contained helper only as the current user, using an owned temporary batch file, never UAC or relocation. The entry-point process is exercised but not assumed to be included in in-process coverage. No builds, tests, dispatch, or measured coverage in this pass.

## Cross-layer option matrix and native identity boundaries (source only)

Added 80 Flow query/action launch combinations spanning all five placement modes, ordinary/elevated, direct/batch, hide-console and move-existing settings; 12 retained-result invalidation cases covering every persisted command field; 24 Terminal fallback identity cases; and four malformed/escaped Explorer location cases. The Terminal fallback no longer accepts just a package-directory prefix: without a package-family identity, it requires the direct executable in the default protected WindowsApps directory and a correctly structured Microsoft package full name. Explorer rejects a decoded NUL before ranking so a malformed foreground entry cannot hide a valid folder. The plugin suite floor is 1239; the helper suite floor is 578 because the Terminal cases also execute against the actual independent helper assembly. No coverage filter changes to the main suite. No execution or coverage measurement.

## Additional native helper coverage and test compilation audit

The helper project also executes 118 existing path, window identity/geometry, native enumeration and owned-window snapshot cases. Plugin-only display capture and icon fixtures remain in the plugin suite via a narrow test-project compilation symbol; the production helper assembly is not modified for testing. A shared STA fixture retains the original bounded thread and exception propagation behavior. Removed a duplicate assembly-level xUnit CollectionBehavior attribute in PathResolutionTests.cs (already present in TestAssembly.cs), which would otherwise block compilation. Helper suite floor is 696, plugin floor remains 1239. No compilation, tests or CI execution.

## Validation script coverage (source only)

Added 76 isolated PowerShell scenarios covering both report scopes, duplicate and missing reports, distinct/identical collector copies, mismatched TRX counters/results, duplicate execution IDs, failed rows, incorrect production assembly, inconsistent counters, exact class-level gap reporting and per-field package-gate provenance failures. These are separate from xUnit discovery counts. The historical successful Cobertura and TRX artifact was inspected read-only to confirm the actual assembly-name and result-row formats. The report parser and package gate now fail closed on mismatched scope/assembly, missing or duplicate row IDs and non-passing rows. Synthetic fixtures write only to their own temporary directory and are never published as coverage. No script execution, build, test, dispatch or coverage measurement in this pass.

## Process identity decision matrix (source only)

Added 101 source-defined cases in both assemblies: exhaustive shell-association, correlated descendant and broker evidence combinations, candidate priority independent of enumeration order, and malformed native FILETIME validation. Invalid zero, negative and out-of-range process creation timestamps now fail closed before image/package probes. Existing coverage exclusions were not changed. No execution or coverage measurement.

## Settings persistence and native argument composition matrix (source only)

Added 120 full editor/save/reload/import/query cases for every placement, icon and three execution-flag combination, seven case-sensitive persistence versus case-insensitive alias-deduplication checks, 40 native argv quote/backslash composition cases (also against the helper), and nine settings modal-selection lifetime cases. Plugin floor is 1516; helper floor is 837. Existing production coverage filters unchanged. No builds, tests, scripts or workflow dispatch.

## Real XAML bindings and physical monitor geometry (source only)

Added 36 monitor-movement cases across four desktop layouts, three window states and three geometry classes, with independently specified expected rectangles, workspace translation, identity checks and native write flags. They are linked into both test assemblies. Added 12 real XAML field-binding cases and one routed Add/Save/Delete case in the plugin suite. New floors: 1565 plugin and 873 helper. No automated execution, builds or coverage measurement.

## Filesystem identity and real batch composition (source only)

Added 63 cases to each assembly: six registry embedded-NUL cases, 34 extended DOS/UNC device-name identity cases, eight malformed picker results, seven literal-path round trips, and eight multi-argument owned cmd.exe fixtures. Registry paths with embedded NUL are rejected before drive/file/canonicalization probes. Picker results must be fully qualified literal paths without NUL. The existing actual Windows cmd fixture is extended to cover wildcard, sparse, repeated, optional, quoted, literal-percent and explicit-empty argument composition. New floors: 1628 plugin and 936 helper. No execution or coverage measurement.

## Packaging ZIP integrity (source only)

Extracted actual ZIP validation into a reusable, non-extracting contract and added 47 owned synthetic ZIP scenarios. Corrected single-backslash normalization, validated the fixed binary/icon manifest paths, and reject directory/file collisions, duplicate Windows path aliases, traversal, reserved device names, incomplete archives, unexpected host SDKs and binary hash/case mismatches. The manual-only workflow will run these fixtures with the existing 76 report/release-gate cases after authorization. No fixtures, build or workflow executed.

## Retained action and relocation ownership regressions (source only)

Added 39 cases: in-place mutation of all twelve persisted fields at three action/preparation boundaries, and optional relocation synchronous/faulted/canceled task failures. Flow results now retain an independent command snapshot instead of an editable object reference; existing current-configuration checks reject stale actions. Optional relocation worker startup failure releases caller-owned resources and does not misreport a successful application launch; returned-task failures are observed without a duplicate disposal. The plugin suite floor is 1667. No build, test, workflow or coverage measurement.

## Strict persistence and monitor-choice edit boundaries (source only)

Added 56 cases: malformed escaped Unicode for all seven text fields, escaped case-insensitive duplicate keys for every persisted field, exact 8 MB serialized/file byte limits including BOM, and display-choice lifetime across edits/reverts and multiple references. Handle deferred JSON decoding failure locally during import and saved-payload validation. Rebuild saved display choices when a draft monitor ID changes, retaining shared references and avoiding identical ItemsSource updates. Plugin suite floor 1723. No build, test, workflow or coverage measurement.

## Fail-closed placement identity, cleanup and helper parity (source only)

Added 26 shared cases for malformed HWND/PID/creation/class evidence, invalid descendant identities, invalid strong candidate masking a verified descendant, and process-disposal/diagnostic failures. Reject incomplete candidate identity before ranking; release the placement lease even if process handle disposal throws. Linked 58 previously plugin-only shared cases (launch options, decoded paths, general boundaries and malformed helper JSON) to the independently compiled helper suite; keep settings/icon-only assertions in the plugin. Plugin floor 1749, helper floor 1020. No coverage exclusions, compilation, tests or workflow execution.

## Elevated launch parity and checked workspace conversion (source only)

Added 21 shared cases for best-effort elevated preparation/worker/cleanup failures and exact native rectangle translation boundaries, plus two plugin environment-expansion invalidation cases. Elevated launch keeps original arguments on optional hint failure and distinguishes an already-started child from failed relocation; handles synchronous handoff errors without leaking the caller-owned process. Use long intermediates and reject workspace conversion outside Int32 instead of wrapping native window coordinates. Plugin floor 1772, helper floor 1041. No execution or coverage measurement.

Static follow-up: classify whitespace-only expanded launch targets as missing after preparation; use a whitespace environment value in the deterministic regression rather than depending on empty-variable platform semantics. Bound arbitrary Int64 coordinate offsets before addition and add four extreme cases to both suites. Final floors for this pass: 1776 plugin, 1045 helper. No execution.

## Cancellation reentrancy and post-launch cleanup (source only)

Added 16 shared cancellation callback cases and five plugin cleanup cases. Publish replacement slots before canceling older work so reentrant callbacks cannot overwrite a newer slot; isolate callback exceptions. Plugin process disposal and diagnostic failures after a successful start do not report failed launch. Floors: 1797 plugin and 1061 helper. No execution.

## PATH search and helper wire protocol (source only)

Added 86 shared cases for invalid search roots/canonical outputs, actual search directory priority, flag and field-count rejection, malformed/duplicate environment JSON, and all helper protocol flag combinations. Guard absolute non-NUL paths before drive/file probes; extract deterministic search-directory enumeration using real normalization. New floors: 1883 plugin, 1147 helper. No execution.

## Explorer COM fault isolation and native observation invariants (source only)

Added 31 plugin-only cases for expected per-entry COM/binder/value failures at four access points and concurrent waiters sharing one STA discovery. Added 13 shared cases for duplicate/zero HWNDs, malformed PID/timestamp observations and fail-closed identity checks. Isolate expected argument/state errors per Explorer item; de-duplicate native HWND observations and reject invalid PID/handle before reads/ranking, preserving an unknown timestamp in the baseline. Floors: 1927 plugin, 1160 helper. No execution.

## Method-level coverage evidence (source only)

Coverage gap reports now retain emitted methods without any reported hit, signatures, source lines and explicit empty-line cases, even when class-level lines and branches are fully hit. Added four script cases across both report scopes and strengthened the existing positive report fixtures to verify overloaded methods are distinguished. 127 total script scenarios (80 report/release + 47 ZIP). No coverage report fabricated or execution performed.

Static follow-up to cancellation regression: `Begin` and `Supersede` now report a request as stale if a synchronous cancellation callback replaced its newly published slot before the call returned. This also prevents a stale request from treating a successful pre-check as permission to request an elevated monitor hint. Strengthened the same 16 shared cases; no count change, no execution.

## Helper entry adapter and notification failure isolation (source only)

Added 18 shared diagnostic-failure cases plus 10 helper-only entry adapter cases. The native MessageBox adapter forwards exact owner/title/type and exit status; notification failures no longer prevent a valid launch or fault its result. The actual OS entry point remains covered by separate release-executable smoke fixtures, not counted as in-process coverage. Plugin floor 1945, helper floor 1188. No execution.

## Native process identity and parent snapshot contracts (source only)

Added 26 shared cases for invalid PID/handle, corrupt or duplicate process snapshot entries, idle and upper-bound PID, malformed executable names after either native image read, and invalid package family values. Reject invalid native identities and ambiguous parent snapshots before use. Notification tests assert captured message flags outside the intentionally exception-isolating callback. Floors: 1971 plugin, 1214 helper. No execution.

## Icon cache invalidation during in-flight work (source only)

Added 11 plugin cases for positive/negative cache loads, clear/invalidate while resolving, and deterministic concurrent invalidation without blocking native image decoding or executable resolution. Cache mutations are serialized while IO stays outside the lock; a generation check prevents republishing observations from before invalidation and enforces the existing entry bounds. Plugin floor 1982, helper floor unchanged. No execution.

## Reentrant draft edits during host persistence (source only)

Added 14 plugin integration cases across successful/unconfirmed host writes with edits, reverts, deletions, additions, reorder, replacement, and discard during persistence. Capture the precise draft objects and values submitted to the host, update dirty baselines only to confirmed values, and recompute whole-collection dirty status after either outcome. Later edits remain pending rather than being marked saved. Plugin floor 1996, helper floor unchanged. No execution.

## Nested settings save guard (source only)

Added 12 plugin integration cases for direct and command-based nested save calls, both confirmed and failed writes, with and without a concurrent draft edit. A pending host save now disables/rejects nested saves and releases its guard in finally. This prevents a second transaction overwriting the first snapshot or reporting false confirmation. Plugin floor 2008; helper floor 1214. No execution.

## Host diagnostic failure matrix (source only)

Added 55 plugin integration cases across monitor capture, snapshot, directory fallback, missing helper, relocation, missing target, process/Explorer error, stale result, malformed template and UAC cancellation, with independently failing host message/warning/exception-logging callbacks. Diagnostics now remain best effort on every launch outcome; successful launches are not aborted by a warning and genuine errors still return false. Plugin floor 2063; helper floor 1214. No execution.

## Deferred settings reload and host diagnostic failure contracts (source only)

Added 33 plugin integration cases: reload/discard during confirmed, corrupt, and throwing saves; diagnostic callbacks throwing after validation, persistence, refresh and successful saves. Reload during an in-flight host write now waits until its actual outcome is known (in the synchronous Save finally, not a background task), preventing draft baselines from adopting tentative values. Settings notification and logging failures do not misreport persistence or erase display choices. Updated the existing reentrant discard expectation to require the final confirmed configuration on both success and failure. Plugin floor 2096; helper floor 1214. No execution.

## Native Terminal position boundary contracts (source only)

Added 22 shared cases for negative and extreme native coordinates, tiny and invalid monitor work areas, unavailable monitor handles, and available/unavailable previous DPI context. Terminal's optional 16-pixel position inset is clamped within the observed work area using long intermediates; invalid geometry or absent handles leave the original arguments unchanged. Plugin floor 2118; helper floor 1236. No execution.

## Settings drag/drop and owned process lifetime (source only)

Added 29 plugin UI cases for strict two-axis drag thresholds, stale or foreign draft sources, typed WPF DataObject payloads and target-container resolution, and unsaved draft preservation on failed close-time saves. The actual Drop event uses the tested typed-data handler; stale sources cannot start or reorder a drag. Added two shared native smoke cases for creation-time identity retained on the original process handle after an owned cmd process exits. No foreign window movement or UAC. Floors: 2149 plugin, 1238 helper. No execution.

## Native drive classification and working-directory failure paths (source only)

Added 47 shared deterministic scenarios for all native drive classifications with ordinary and extended DOS roots, UNC/device paths, rootless paths, expected canonicalization exceptions, malformed canonical results and literal or Explorer-derived working-directory selection. Real adapters continue to use GetDriveType and Path.GetFullPath; invalid canonical directory output is retained as an unavailable original request instead of being passed to launch. Floors 2196 plugin and 1285 helper. No execution.

## Monitor identity and fallback adapter contracts (source only)

Added 41 plugin cases, including 10 shared helper cases. Primary fallback is queried at most once, absent/invalid handles and device names cannot become targets, malformed interface IDs fall back to the observed native device name, repeated enumeration handles are deduplicated and display size formatting uses wide arithmetic. Incomplete monitor lists remain rejected to preserve the last successful settings choices. Existing capture and enumeration fixtures were reviewed against the new guards. Floors: 2237 plugin, 1295 helper. No execution.

## Detached editor selection and confirmed dirty baseline (source only)

Added 21 plugin integration cases for delayed selections after deletion/replacement/reload, deletion of unrelated or absent drafts, and dirty-state observations during confirmed or failed host writes. Reject detached selections, clear them when their collection changes, and compare the editor against the last confirmed settings while the host temporarily holds a pending payload. Strengthened the existing modal-dialog stale selection fixtures. Floors 2258 plugin and 1295 helper. No execution.

## Explorer collection metadata and repeated invalid window observations (source only)

Added 13 plugin-only Explorer cases and 16 shared identity polling cases. Invalid or implausibly large automation collection counts are rejected before indexing; expected metadata exceptions retain the existing safe fallback and release both outer COM objects. Native Z-order ranking ignores duplicate and zero handles. Identity validation is shared between candidate evidence, final native revalidation and the stability poll; repeated malformed observations cannot establish stability. The 10,000-entry sanity bound avoids monopolizing the one discovery worker on corrupted metadata. Floors: 2287 plugin, 1311 helper. No execution.

## Monitor topology and window-state changes during native placement (source only)

Added 23 shared cases for alternating, disconnected, reconnected and mismatching monitor handles during confirmation, and changed target/source or minimized/maximized state while preparing geometry. Confirmation now requires consecutive matches on the same resolved native monitor; stale geometry is rejected before native writes. The existing final window identity check remains immediately before writes. Floors: 2310 plugin and 1334 helper. No execution.

## First authorized run: independent diagnostic evidence (source only)

Adjusted the manual validation workflow to run the helper suite even when the plugin suite fails, provided build provenance succeeded and the run was not cancelled. Verify provenance after the suites and summarize each successful scope independently. Raw TRX/coverage artifacts remain uploaded on failures; a failed suite cannot produce a validated summary. Package step requires success of both summaries and overall workflow success. No continue-on-error, auto-run, retry, or change to authorization/runner gates. No workflow execution or measured coverage.

## Symmetric helper serialization and malformed wire fields (source only)

Added 23 shared scenarios covering null wire/request fields, exact serialized JSON field length boundaries and invalid helper executable locations. The sender rejects oversized JSON rather than emitting a payload the receiver rejects; the existing total command-line limit remains separately enforced. Invalid helper locations cannot construct a runas request. Updated the existing Unicode expansion regression to assert symmetric rejection. Floors: 2333 plugin and 1357 helper. No execution.

## Settings dialog failure and confirmation recovery (source only)

Added 14 plugin-only integration cases for failure in file/folder/icon/import dialogs, notification failure after unsuccessful and successful imports, and close-time confirmation errors followed by explicit save or discard. Dialog notifications no longer change the actual editor outcome. A failed close prompt preserves the draft instead of propagating an exception or treating failure as consent to discard. Floors: 2347 plugin and 1357 helper. No execution.

## Strict report counters and stale validation evidence (source only)

Added 170 PowerShell fixtures across both production scopes: malformed JSON summary counter types, missing/negative/fractional/overflow/non-numeric XML counters, and a late output failure. Strengthened all existing negative report fixtures by pre-seeding stale summaries/gap reports. Remove old derived reports before processing, parse actual XML counters as invariant nonnegative Int32 values, reject PowerShell coercion in the package gate, and publish the successful summary only after all other output is written using a same-directory temporary file. Report/release fixtures: 250; ZIP fixtures: 47; total 297. No workflow, build or test execution.

## Test-oracle integrity (source only)

Strengthened existing elevated launch and placement fixtures to record callback observations and assert them after production exception handling, instead of asserting inside optional diagnostic/placement callbacks that may catch those exceptions. Flow host proxy records unsupported calls and callback assertion exceptions and verifies them after fixture cleanup. No new case count or production runtime behavior change; this is to reduce false positives in the accumulated suite. No execution.

## Captured working-directory lifetime (source only)

Added 16 plugin integration cases for absolute and explicit-relative exe/cmd targets, a literal percent-delimited Explorer folder, environment template changes during discovery, and missing Explorer results. Normalize the configured directory exactly once before awaiting discovery; pass the captured directory as a literal to both executable resolution and working-directory selection. This avoids redirecting the launch to a different directory after a variable change and prevents an unavailable Explorer capture from silently becoming a different relative executable. Existing directory-selection rules and helper protocol unchanged. Floors: 2363 plugin, 1357 helper; 297 script cases. No execution.

## Icon cache ordering, capacity and failed storage recovery (source only)

Added 20 plugin cases: nested older/newer observations (including equal clock ticks and changed image metadata), refreshing an existing entry at capacity, eviction during an in-flight lookup, and actual local storage conflicts/locked destination repair. Sequence ordering prevents slow observations from overwriting newer cached results; replacing existing entries does not evict unrelated items, and capacity eviction invalidates pending writes. Failed import keeps a lossless reference to the original icon; failed atomic replacement leaves no temporary files and can be retried after unlocking. No real user profile touched by fixtures. Floors 2383 plugin, 1357 helper; 297 script cases. No execution.

## Captured executable identity, independent elevated placement policy and verified icon reuse (source only)

Added 62 plugin cases, including 48 shared helper cases. Capture executable templates before the same asynchronous Explorer boundary as working-directory templates, retaining their normalized text without a second environment expansion. The elevated helper independently enforces the existing Terminal new-window/ambiguous-option policy even when the incoming wire flag requests relocation. When an existing content-addressed icon is verified byte-for-byte, invalidate stale negative metadata-cache observations so an externally repaired asset is immediately usable. New floors: 2445 plugin, 1405 helper and 297 PowerShell scenarios. No build, test, workflow execution or measured coverage; filters and authorization gates unchanged.


## Post-diagnostic corrective coverage pass (2026-12-01)

The owner-authorized hosted diagnostic run [46680516898](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46680516898) measured the source at `36d25b6`. The plugin reported 2326/2400 lines, 2382/2494 branches and 427/449 methods with hits; the helper reported 1149/1169 lines, 1426/1470 branches and 196/207 methods with hits. Both suites executed completely, but 17 test executions failed. The PowerShell contract fixtures passed 297/297. See [the targeted corrective work and remaining measurement boundaries](coverage-gap-followup.md).

The current source-defined floors after the corrective pass are 2557 plugin cases, 1457 helper cases and 297 PowerShell fixtures (4311 total planned executions). These are counts from the source diff and linked fixtures, **not** a new measured coverage result. No build, test, workflow dispatch or release was performed for this corrective pass.

## Second targeted post-diagnostic pass (2026-12-01; source only)

Reopened the raw Cobertura and all 17 failing TRX results from the hosted diagnostic. Added 98 plugin cases, including 44 linked helper cases (142 additional planned executions). Source floors: 2655 plugin, 1501 helper and 297 PowerShell scenarios, totaling 4453. Explicit two-way WPF field bindings and stronger control/source/persistence assertions; canonical executable and profile validation; bounded host dispatcher lookup; drag-and-drop failure containment; elevated helper executable validation. See [coverage gap follow-up](coverage-gap-followup.md#second-targeted-source-only-pass). No builds/tests/CI were executed; measured coverage remains the historical `36d25b6` baseline.

## Third post-diagnostic source-only pass (2026-12-01)

Reexamined the historical raw Cobertura XML at `36d25b6` and the current development sources. Added 87 plugin cases (1 Fact + 86 InlineData), including 32 linked helper cases (119 additional planned executions). Expected floors: 2742 plugin, 1533 helper and 297 PowerShell scenarios, totaling 4572. Actual discovery, pass/fail and coverage are not yet measured. Details: [coverage gap follow-up](coverage-gap-followup.md#third-targeted-source-only-pass). No build, test, workflow dispatch, coverage exclusions or release.

## Fourth post-diagnostic source-only pass (2026-12-01)

Added 66 plugin cases, including 15 shared helper rows (81 additional planned executions). The expected floors are 2808 plugin, 1548 helper and 297 PowerShell scenarios, totaling 4653. Hardened per-candidate executable search, migration-root lookup and Explorer automation input. See [coverage gap follow-up](coverage-gap-followup.md#fourth-targeted-source-only-pass). Counts checked against the GitHub compare diff and linked test project. No build, test, workflow execution or measured coverage in this pass.

## Fifth post-diagnostic source-only pass (2026-12-01)

Added 40 shared native identity and snapshot cases, separately compiled for both plugin and helper (80 additional planned executions). Expected floors: 2848 plugin, 1588 helper and 297 PowerShell scenarios, totaling 4733. Verified native output-length conventions against Microsoft Win32 documentation; preserve unknown baseline HWND observations and reject invalid or partially written PID/class data rather than treating missing information as proof of a newly created window. See [coverage gap follow-up](coverage-gap-followup.md#fifth-targeted-source-only-pass). Counts checked from source diff and linked test project. No build/test/CI execution or new coverage measurement.

## Sixth post-diagnostic source-only pass (2026-12-01)

Added 55 plugin cases, including 20 shared helper rows (75 additional planned executions). Expected floors: 2903 plugin, 1608 helper and 297 PowerShell scenarios, totaling 4808. Hardened working-directory fallback, exact settings transaction verification, and icon lookup/metadata boundaries. See [coverage gap follow-up](coverage-gap-followup.md#sixth-targeted-source-only-pass). Counts checked from source diff and linked test project. No build/test/CI execution or new coverage measurement.

## Seventh post-diagnostic source-only pass (2026-12-01)

Added 22 plugin cases; expected floors: 2925 plugin, 1608 helper and 297 PowerShell scenarios, totaling 4830. Reject embedded NUL or excessive search input before command enumeration and host fuzzy matching; reject undefined placement/icon modes before persistence while preserving legacy import normalization. See [coverage gap follow-up](coverage-gap-followup.md#seventh-targeted-source-only-pass). Counts checked from source diff and linked test project. No build/test/CI execution or new coverage measurement.

## Eighth post-diagnostic source-only pass (2026-12-01)

Added 55 shared regression cases, independently compiled into both test assemblies (110 additional planned executions). Expected floors: 2980 plugin, 1663 helper and 297 PowerShell scenarios, totaling 4940. Deferred PATHEXT lookup, retained App Paths fallback after directory enumeration failures, and required valid absolute profile metadata and monitor identifiers. See [coverage gap follow-up](coverage-gap-followup.md#eighth-targeted-source-only-pass). Counts checked from source diff and linked test project. No build/test/CI execution or new coverage measurement.

## Measured-gap-only follow-up after the successful hosted diagnostic (2026-12-01)

[Hosted run 46698466019](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46698466019) on d737b66 passed all 4940 executions. Instead of adding speculative matrices, this pass used its exact Cobertura gap report ([artifact](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46698466019/artifacts/15514921327)). All eight own-source files containing the 36 uncovered plugin lines were reviewed and received targeted tests or an explicit invariant-preserving simplification. Added 76 plugin and 40 shared helper cases (116 additional planned executions). Source floors: 3056 plugin, 1703 helper, 297 PowerShell = 5056. See [line-by-line mapping](coverage-gap-followup.md#measured-gap-only-follow-up-after-d737b66). No build, test, workflow execution or new coverage measurement after the successful diagnostic. No generated-code exclusions.

## Measured branch follow-up (2026-12-01, source-only)

Continued directly from the actual successful d737b66 Cobertura report. Added 47 plugin and 13 helper executions, including one real in-process helper entry-point smoke fixture. Expected discovery floors: 3103 plugin, 1716 helper and 297 PowerShell scenarios = 5116. The prior 5056-case source floor was not executed. See [measured branch follow-up](coverage-gap-followup.md#measured-branch-follow-up). No build/test/CI execution, package, release, or coverage-filter change.

## Exact measured-gap verification pass (2026-12-01, source-only)

Reopened the successful d737b66 diagnostic and compared all 36 own-source uncovered plugin lines with the already-added targeted fixtures. Added 39 plugin and 16 shared helper executions (55 additional planned executions), concentrating on canonical picker rejection, native handle/monitor fallback, real dispatcher shutdown and collection-view reentrancy. Expected floors: 3142 plugin, 1732 helper, 297 PowerShell = 5171. No test discovery, build, CI or new measured coverage; the last observed result remains 4940/4940. See [exact-gap verification](coverage-gap-followup.md#exact-gap-verification-pass).

## Targeted fixture reachability review (source-only)

Rechecked the existing d737b66 line-gap fixtures for actual event routing and guard reachability. Added 18 plugin and 9 shared helper cases (27 planned executions): strict canonical marker decoding, real WPF mouse routing including right-button rejection, native window lookup with uncreated matching windows, and invalid legacy-parent fallback. Discovery floors: 3160 plugin, 1741 helper, 297 PowerShell = 5198. No build, test or CI execution. [Review details](coverage-gap-followup.md#targeted-fixture-reachability-review).

## Final measured-gap pass after successful 6840c11 diagnostic (source-only)

[Hosted run 46741380633](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46741380633) passed all 5198 executions. Its exact coverage artifact left one authored plugin line, 17 plugin branch outcomes and one helper branch outcome. This pass targets those specific gaps rather than increasing test counts broadly. Added 12 plugin cases and 9 shared helper cases: 3172 plugin, 1750 helper and 297 PowerShell = 5219 planned executions. The owner authorized treating framework-generated WPF bridge code separately from authored code: the plugin collector now excludes only the exact `XamlGeneratedNamespace.GeneratedInternalTypeHelper` class (11 lines and five methods in the previous report). All authored code, XAML bindings/initialization and async state machines remain in scope. See [final measured-gap mapping](coverage-gap-followup.md#final-measured-gap-pass-after-6840c11). No post-6840c11 build, test, workflow or release execution; 100% is the target, not a measured result.
