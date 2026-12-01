# Deep pre-CI code audit — Reborn v3.0.0

Scope: independent follow-up review of the entire development branch after initial roadmap implementation, starting at `97f17f143038cbd9d4d631a8986dad429af21194`. Changes are consolidated in draft PR #2. The owner prohibits compilation, automated test execution, and CI until a dedicated Windows runner is authorized.

## Findings and remediation

| ID | Priority | Finding | Source remediation |
| --- | --- | --- | --- |
| A01 | High | Quotes inserted after a literal backslash, consecutive placeholders and trailing slashes could corrupt argv. | Track raw and substituted slash runs independently; quote inserted values correctly. Add native CommandLineToArgvW comparison source. |
| A02 | High | Double-brace collapsing could corrupt static nested JSON/script text. Unbounded aligned/repeated substitutions could create huge command lines. | Only unescape placeholder-shaped double braces; preserve ordinary braces; cap command-line and expansion size; reject NUL. |
| A03 | High | Older asynchronous placement requests could move a later window from the same application. | Process-local keyed cancellation leases, atomic final movement authorization, cancellation-aware polling/confirmation and safe diagnostics. |
| A04 | High | Unavailable monitor capture or pre-launch snapshot could prevent the application from launching. | Catch placement-only failures and continue with normal launch. Apply the same rule to the helper. |
| A05 | High | Batch dynamic values were embedded directly in cmd syntax, allowing accidental shell interpretation of metacharacters and percent sequences. | Separate dynamic values via per-launch environment entries, preserve static template syntax, disable delayed expansion, validate helper payload and lengths; reject embedded quote/line-break/NUL values. Add actual cmd fixture source. |
| A06 | High | Save verification filtered invalid persisted entries and normalized values, allowing mismatches to be accepted. | Verify raw deserialized command count/order/fields; report unconfirmed writes and retain draft, restore active settings on failure. |
| A07 | High | Icon dimensions were checked only after full decoder materialization; storing original bytes used a second unverified read. | Inspect frame size/type before materializing pixels; detach/normalize imported icons to bounded PNG, content-addressed atomic storage and cache validation. |
| A08 | High | Packaging recompiled the main DLL after tests, without proving that the release DLL matched the validated build. | Publish the existing Release build without rebuilding or restoring; compare SHA256; inspect ZIP entries and manifest fields. |
| A09 | Medium | URL path normalization could expand literal percent sequences as environment variables. | Preserve existing absolute URI text, including file URIs; reject drive-relative paths as URIs. |
| A10 | Medium | Terminal detection recognized only the generic execution alias and leading -w new; could miss package-specific aliases or global options. | Read recognized top-level options, distinguish stable/preview package families, use equals-form --pos for negative coordinates, leave explicit positions intact. |
| A11 | Medium | Monitor selection mixed DPI contexts and did not reject invalid work areas. | Capture in per-monitor DPI context, validate monitor rectangles, preserve primary fallback, avoid unnecessary process enumeration. |
| A12 | Medium | Autocomplete discarded existing input; fuzzy matches did not disclose their arguments. | Preserve parsed arguments when completing an alias and display them consistently. |
| A13 | Medium | Import silently skipped incomplete entries; normalized ViewModel values could differ from the dirty baseline. | Report imported/duplicate/incomplete counts, normalize baseline, preserve spelling on save. |
| A14 | Medium | Rebuilding display and command lists could reset selection or lose a disconnected display; collection Reset could leak subscriptions. | Stable display choice cache, include disconnected saved IDs, stable ListCollectionView, pin command during editing, reconcile event subscriptions, focus invalid entries. |
| A15 | Medium | Query icon resolution could wait on network PATH entries or repeatedly resolve the same command. | Skip remote paths for search icon lookup; bounded TTL cache; actual launch resolves independently. Save warnings distinguish paths not verified locally. |
| A16 | Medium | Explorer discovery could select a hidden window or abort on a malformed COM entry. | Prefer visible non-minimized windows, preserve per-window ordering, handle per-entry conversion and COM cleanup errors. |
| A17 | Medium | Release artifact selection did not identify exact rerun attempt; stale output and incomplete test discovery were not explicitly rejected. | Attempt-specific artifact names/directories and metadata; exact workflow path, source tree, run ID and attempt verification; require 131 discovered/executed/passed source-defined tests and nonempty production coverage. |
| A18 | Low | Repeated saves serialized computed argument counters; output path was dependent on exact solution platform spelling. | Ignore computed counters in JSON; use a configuration-based output path. |

All findings above have corresponding source changes; priorities reflect potential impact, not observed runtime failures. No automated test result has been inferred from source inspection.

## Static verification performed

- Reopened production code, helper code, XAML, project/solution references, test sources, manifests, PowerShell and workflow files. Compared Flow Launcher 2.1.4 API and storage behavior with its source. Reviewed Microsoft Win32/Terminal API documentation and Terminal's option parser.
- Cross-checked project linked sources/resources and solution paths, XML tag nesting (limited structural check), XAML click handlers, selected-command property bindings and local StaticResource keys; no mismatches found in these checks.
- Matched manifest fields between the plugin and store draft, checked icon path; reviewed release version/tag and workflow inputs.
- Counted 23 production C# modules in the plugin, 2 XAML files, the standalone helper entry point, and **131 source-defined test cases in 16 test files**. Test discovery threshold matches the static count. These are counts of source declarations, not executed tests.
- Verified workflows on both master and reborn-v3 remain manual-only, self-hosted Windows x64, explicitly authorized, and have no push/pull_request trigger or hosted fallback. Actions history was zero during the audit.

## Decisions and residual risks

- Win32 relocation cannot guarantee correctness for every third-party application, cross-integrity boundary, already-running broker, or simultaneous elevated helper. In-process same-app requests cancel older placement attempts, not the launches themselves. Real monitor geometry, Task Manager self-elevation, Terminal/Happ, mixed DPI and maximized/minimized behavior still require Windows verification.
- Dynamic batch values are handled conservatively; embedded double quotes and line breaks are rejected. Static shell templates and script-internal reparsing (CALL, delayed expansion enabled by a script, etc.) are not a security sandbox. Verify the actual cmd fixture on the authorized runner.
- Network-backed icons are not decoded during search. Browse/import can normalize them to local portable PNG; local automatic icon lookups may be cached for up to 15 seconds. Imported assets are scaled to at most 512×512. Windows 11 Explorer tab selection is limited by the Shell COM API.
- Host plugin remains on .NET 9 for Flow 2.1.4 compatibility; helper is .NET 10 LTS. Windows 10/11 compatibility, SDK binding, actual WPF layout and image decoding are unverified until build/manual checks.
- The independent elevated helper is not a security sandbox; the user must trust the installed plugin and its configured commands before granting UAC consent. No persistent privileged service or UAC bypass is used.
- Main DLL package hash is required to match the tested Release build; helper entry point is not exercised by coverage of the shared code. Actual ZIP and Store acceptance remain pending.

## Follow-up audit

The subsequent [final pre-CI regression audit](final-pre-ci-audit.md) records eight additional finding groups and the current 148 prepared test cases. The counts in this document describe the preceding audit.

## Handoff

No build, test, coverage, CI dispatch, package, release or merge was performed. No known unaddressed code defect from this static audit remains, but compilation and real Windows runtime may reveal further defects. Next gate: confirm the dedicated self-hosted Windows runner labels, authorize execution, restore/build/test/coverage/package, fix any observed failures and complete manual issue #3. Keep PR #2 draft and issue #1 open.
