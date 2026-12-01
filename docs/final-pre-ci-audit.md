# Follow-up pre-CI regression audit — v3.0.0

This is a third source-only audit, following the original implementation review and [deep code audit](deep-code-audit.md). Baseline: `60a8390885a72021304bba3e87ddcbec51d9dd79`. The user requested no build, test execution or CI until the dedicated Windows runner is authorized.

## Additional findings and source fixes

| ID | Priority | Finding | Source remediation |
| --- | --- | --- | --- |
| R01 | High | Draft PR #2 conflicted with master: both branches changed the inherited workflows. | Verified the only master-only changes were the two CI-safety workflows; merged the master ancestry into reborn-v3 while retaining the more recent manual-only workflow files. PR was not merged into master. |
| R02 | High | Adjacent unquoted substitutions or substitutions adjacent to literal quoted spans could produce consecutive quotes that Windows interprets as literal quotation marks. | Substitute opaque markers, decode the affected Windows argv token, then encode it once. Preserve static tokens and whitespace; add native argv comparison and regression test sources. |
| R03 | High | Earlier invocation could supersede a later one if Explorer/path preparation completed out of order. Completion of a newer launch also removed the only evidence of its ordering. | Allocate sequence tickets before asynchronous preparation; retain per-key watermarks while older tickets are pending; cancel stale relocation, never the application launch. |
| R04 | High | Toolhelp parent PIDs are historical and can be recycled, including intermediate parents. Root identity could depend on reopening the PID. | Read root creation time through the launched process handle, verify creation-time ordering at each live ancestry edge, use only previously correlated exited intermediaries, and reject recycled identities. |
| R05 | High | Queries could observe the temporary settings collection before host persistence was confirmed; the collection could be restored after a query had already captured unsaved commands. | Publish an independent array of confirmed commands only after successful storage verification; refresh search after saving. Pre-check the host-equivalent JSON size against the 8 MB read limit. |
| R06 | Medium | A single malformed typed legacy entry could abort an otherwise usable import. Invalid shortcuts could survive import, then prevent saving. Repeated per-item refresh and duplicate scans were quadratic. | Validate shortcut syntax consistently, decode entries individually, report invalid entries, reject duplicate command containers, deduplicate using a matching hash comparer, and update the draft collection once. |
| R07 | Medium | Dynamic batch values following unescaped carets could interact with cmd quote escaping. Batch targets with empty/static arguments used a different launch path depending on the console flag. | Track caret escape state, reject directly escaped dynamic placeholders, use the explicit cmd wrapper for all non-elevated batch targets, and prefer the helper for elevated batch launches. Static shell syntax remains user-controlled. |
| R08 | High | The packaging hash was calculated only after tests; it did not independently verify the DLL copied into the test output. The release helper was recompiled during packaging. | Build the exact win-x64 helper before tests; record main DLL/test-copy/helper DLL/executable hashes; verify after testing and before packaging; publish both projects without rebuilding; compare packaged hashes and require the complete test summary. |

## Static verification and current counts

- 23 production C# modules in the plugin, 2 XAML files, one standalone helper entry point.
- 148 source-defined test cases in 16 test files (+17 from the preceding audit). This is a static Fact/InlineData count, not a discovery or execution result.
- Checked source links in project/solution files, XML tag nesting (limited structural check), XAML event handlers, selected-command property bindings and local StaticResource keys, manifest fields and icon path. No mismatches in those checks.
- Verified test-count gates in the workflow and package script agree at 148.
- Verified that master and reborn-v3 have manual-only workflows, dedicated self-hosted Windows x64 labels and authorization gates, with no push/pull_request trigger or hosted fallback.
- After synchronizing master ancestry GitHub reported PR #2 mergeable, no conflict, and zero Actions runs. The PR remains a draft; master is unchanged by this audit.

## Subsequent audit

The [boundary and regression audit](pre-ci-boundary-audit.md) records eight further finding groups and the current 160 prepared test cases. The counts above describe this audit's own snapshot.

## Remaining verification and decisions

- No compilation, test execution, coverage measurement, packaging, workflow dispatch, PR merge or release occurred. Code inspection cannot establish build/runtime correctness.
- The Windows argv renderer canonicalizes dynamic tokens, which preserves ordinary argv semantics but not every custom shell parser's exact raw string. Static tokens without dynamic substitutions remain unchanged. The actual native argv/cmd fixtures must be executed on Windows.
- Batch execution remains a trusted user-defined shell operation, not a sandbox. Static shell expansions, script-internal reparsing, and cmd's UNC working-directory limitations still apply.
- Invocation order prevents an older in-process request from authorizing a later move after a newer request has registered the same resolved application. It cannot retract a Win32 relocation already queued, identify every concurrent broker activation, or coordinate separately elevated helper processes. Real Terminal/Task Manager and monitor/DPI/UAC behavior remain manual verification.
- Import now skips and counts individual malformed entries; the original source file is untouched. Confirmed settings are published to search only after storage verification.
- Actual build-output paths, SDK restore, test-copy hashes, coverlet behavior and self-contained helper publication must be confirmed on the authorized runner. The helper is built and its provenance is checked, but its standalone entry point and UAC behavior are not covered by the plugin's coverage report.

No known unaddressed finding from this follow-up static audit remains. The next distinct verification gate is the owner's dedicated Windows runner, followed by automated build/test/coverage/package and separate manual issue #3.
