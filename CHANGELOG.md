# Changelog

## 3.1.4

- Synchronize Web Search editor revisions, keep recovered drafts independently owned, support Ctrl+S and show a single authoritative save state.
- Preserve the exact competing settings file on a late external write conflict; never confirm that draft as saved.
- Bound asynchronous command icon retrieval to four concurrent workers and a shared 200 ms query budget, with prompt cancellation and fallback icons.
- Propagate remote placement cancellation through confirmation and suppress superseded helper diagnostics.
- Add regression tests for concurrent editors, file transactions, cancellation and keyboard saving.

## 3.1.3

- Make Web Search Save and Discard react to actual unsaved changes in every field and search source, including order and icon edits. Show explicit save state, disable redundant saves and preserve retry/recovery after failures.

## 3.1.2

- Fix settings navigation with an explicit, host-independent tab header template; constrain narrow layouts and long icon labels.
- Bound URL expansion, keep file hashing and parsing on one handle, explain result limits, and suppress autocomplete whenever a matching search source is private.
- Limit WinRT icon work, allow one bounded Explorer discovery recovery and move Web Search imports off the UI thread with cancellation.
- Coordinate elevated window relocation through cancellable session-local guards; preserve previous command settings on failed host writes.
- Pin workflow action revisions and safely resume partial release publication using the verified ZIP.
- Add regression coverage for tab visibility, privacy, limits, recovery, cancellation and release contracts.

## 3.1.1

- Recover oversized damaged Web Search settings while preserving the original and rejecting stale writes.
- Limit combined web results to 200 per query, preserving primary searches and command results.
- Reject stale copy-URL actions after a source changes or is disabled.
- Normalize imported autocomplete provider names and clarify backup, recovery and manual verification guidance.
- Add regression tests for all five audit findings.

## 3.1.0

- Add an optional integrated Web Search module with its own settings tab, standard sources, configurable search URLs, icons, private mode, global search, copy URL and four autocomplete providers.
- Import built-in Web Searches settings and preserve the original file. Combine exact command matches and web search entries without competing for the host's exclusive keyword registration.
- Keep command settings independent and preserve the existing plugin identity.
- Add regression fixtures for mixed queries, provider parsing, private mode, URL encoding and migration.

## 3.0.5

- Recognize a shortcut matching Runner's own action keyword while retaining the complete command list.
- Add saved shortcut behavior options for matching keyword lists and exact-match scoring. Preserve argument ranking, configured aliases and host keyword ownership.
- Document exclusive keyword routing in Flow Launcher and add regression tests for query handling and confirmed settings saves.

## 3.0.4

- Fix undersized MSIX application icons in Flow Launcher results and settings. Request a higher-resolution logo, remove fully transparent outer padding, preserve proportions and internal transparency, and normalize the visible artwork to a 64-pixel longest edge at 96 DPI, including small source images.
- Reject fully transparent and oversized logos instead of displaying an invisible or unsafe image. Existing EXE, custom icon and URL behavior is unchanged.
- Add regression cases for source DPI, small and padded artwork, aspect ratio, transparency and the encoded PNG's logical dimensions.

## 3.0.3

- Resolve registered MSIX app execution aliases to their actual application identity and request the logo from Windows; support Windows Terminal and other registered apps without app-specific paths or bundled icons.
- Share a normalized, bounded icon between Flow search results and settings previews; refresh through the existing automatic icon cache and preserve ordinary executable, URL and custom icon behavior.
- Add regression cases for ambiguous alias names, malformed reparse metadata, unavailable logos, cache refresh and image normalization.

## 3.0.2 (stable release)

- Fix selector chevrons overlapping the selected text: reserve a right-hand column independent of the host ToggleButton style, with a full-width clickable area.
- Add layout regression checks for all three selectors at narrow and wide sizes.
- Document ordinary Task Manager's existing-window option, safe in-place updates and actual v3.0.1 verification results.
- Keep the existing plugin ID, settings format and launch behavior unchanged. [Windows diagnostic run 47091388197](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47091388197) passed all 5,270 checks and measured 100% lines, branches and reported methods in both assemblies. [Test ZIP](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47091388197/artifacts/15710953699) verified; owner accepted the final desktop build; GitHub-hosted release publication and Store submission remain tracked in [#5](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/issues/5).

## 3.0.1 (verified test build)

- Fix excessive vertical gaps around the settings command list, while retaining bounded scrolling and virtualization.
- Capture the visible Flow Launcher monitor at query and selection time, retaining the per-result target when the launcher hides; preserve explicit placement choices.
- Replace system ComboBox chrome and item templates with Flow theme-aware closed controls, dropdown backgrounds, foreground, hover, selection and focus states; all three selectors share the same style.
- Preserve the independent plugin ID and existing settings.
- [Windows diagnostic run 47084239976](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47084239976) passed 5,268 checks; both assemblies have 100% lines and methods, with plugin branches 2,750/2,751 and helper branches 1,568/1,568. The owner confirmed ordinary/elevated same-monitor placement and Task Manager with the existing-window option.

## 3.0.0 (historical test build)

- Independent Plugin Runner Reborn identity maintained by @lgg; original MIT license and contributor credits retained.
- Case-insensitive shortcuts, Windows command-line tokenization and optional positional parameters (upstream #36, #31, #30; adapted from PRs #58, #60, #61).
- Unified executable and working directory handling (upstream #63).
- Per-command batch console visibility (upstream #29 / PR #62) and custom icons (upstream #44).
- Per-command monitor selection, native startup positioning for explicit new Windows Terminal windows, identity-ranked Win32 relocation and opt-in existing window relocation.
- Explicit JSON import of original Runner settings; original settings are not modified. Verified saved-file payload, case-sensitive edits, portable icon storage and safe Explorer timeout.
- Updated Flow Launcher SDK and .NET target; .NET 10 LTS standalone elevated helper; manual-only self-hosted validation, packaging and explicitly authorized release from the verified artifact.

Elevation regression audit: apply native Terminal hints only after the actual launch process has a valid baseline, retain original arguments when optional hints fail validation, and recheck elevated placement ordering before helper launch.

Counterexample audit: preserve absent argument token boundaries across adjacent quotes and backslashes, separate intermediate marker and final argv size limits, and discard injected Terminal position hints after failed snapshots.

Convergence audit: preserve literal executable/directory selections and uncopied icon references containing percent signs; keep manual environment-variable templates intact.

Execution audit: preflight actual elevated batch launches, account for generated cmd wrapper length, preserve native Explorer ordering, validate loaded commands before execution, and share working-directory fallback across elevation.

Launch-boundary audit: preserve literal Explorer and selected icon paths, support file-URI working directories, validate helper fields before elevation and on receipt, reject duplicate/noncanonical batch variables and recheck command freshness immediately before process launch.

Portability audit: copy relative source-profile icons, avoid unrelated Explorer directory probes, restore settings watermark and list virtualization, tighten shell-association window evidence, verify archived binary hashes and runtime inventory.

Contract audit: fix coordinator call signature, suppress stale native positioning hints, verify host JSON shape, reject duplicate fields, bound retained substitutions, require complete process snapshots and conservative protocol placement.

Boundary audit: prevent working-directory executable shadowing and stale-result launches, isolate batch environment names, tighten native Terminal option detection and Win32 snapshot/move validation, avoid SDK installation in development CI.

Final pre-CI regression audit: resolved branch conflicts, corrected adjacent argv rendering, added invocation-order coordination and verified process ancestry, isolated confirmed settings, improved partial imports and strengthened build-output provenance.

Additional deep audit: argument quoting/limits and native argv fixtures, batch-value separation, repeated-launch cancellation, robust settings verification, icon decode bounds and network-aware query caching, Terminal global option/package detection, graceful fallback for placement failures, exact validated assembly/ZIP and workflow attempt provenance.

Automated Windows verification: [run 46747359248](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46747359248) passed 3,184 plugin tests, 1,762 helper tests and 297 PowerShell contract checks. Both production assemblies achieved 100% measured lines, branches and reported methods (only the generated WPF reflection bridge is excluded). At that historical baseline, manual desktop acceptance and public release were still pending; see v3.0.2 for current status.

Public v3.0.2 release: [GitHub Release](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/tag/v3.0.2) / [ZIP](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/download/v3.0.2/Flow.Launcher.Plugin.Runner.Reborn.zip) / [successful hosted publication workflow](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47095200114). Exact owner-tested archive promoted with unchanged SHA-256. Plugin Store approval pending.
