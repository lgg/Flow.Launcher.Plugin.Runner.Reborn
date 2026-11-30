# Pre-CI contract and regression audit — v3.0.0

Baseline: `1035580e3fe8bfa3bd1ea91564e2da729c851831`. Fifth source-only review of the development branch. No restore, compilation, tests, coverage, package, release or workflow dispatch is authorized.

## Findings and remediation

| ID | Priority | Finding | Source remediation |
| --- | --- | --- | --- |
| C01 | Blocking | Runner still invoked PlacementCoordinator.Supersede with one argument although the coordinator now requires a sequence ticket. | Corrected every invocation, checked all three coordinator method signatures against their call sites. |
| C02 | High | Native Terminal positioning was prepared before invocation-order arbitration; canceled requests could still supply stale startup coordinates. | Establish ordering before adding native hints, omit placement for stale requests, and discard injected hints when cancellation is observed before Process.Start. Missing elevated helper falls back to original arguments/direct launch rather than pretending to perform elevated placement. |
| C03 | High | Persistence verification accepted importer-only array or case-insensitive JSON shapes, unlike Flow 2.1.4's Settings loader. | Verify an actual host-compatible object with exact Commands key and default System.Text.Json deserialization. Keep permissive legacy imports separate. |
| C04 | High | Duplicate command fields could silently override earlier values, including RunAsAdministrator. | Reject duplicate keys (case-insensitive) within a record during import and saved verification; continue importing other valid records. Reject embedded NUL in launch fields. |
| C05 | Medium | Marker-based argument rendering retained repeated/aligned values before checking their real expansion size. | Bound cumulative substituted values before retaining them, in addition to the existing rendered command-line limits. |
| C06 | High | Toolhelp could return an incomplete process snapshot and a missing parent could then be mistaken for an exited process. | Capture native last-error codes and discard partial ancestry snapshots rather than infer ancestry from missing entries. |
| C07 | Medium | Stable-window polling did not compare window class across observations. | Require the same class along with HWND, PID and creation time across two consecutive observations. |
| C08 | High | URL/protocol shell launches lack an explicit executable identity, so broad descendant or existing-window correlation can select an unintended window. | Only a newly activated window owned by the exact newly started process returned by Shell is eligible for protocol placement. Existing browser windows and descendant-only matches are excluded. |

## Static verification

- Inspected current Runner, argument parser, settings import/save, process lineage, Win32 interop, helper entry point, polling, project references, and relevant Flow 2.1.4 JsonStorage source. Verified Process32Next termination error contract against Microsoft Learn.
- Matched all PlacementCoordinator invocation signatures and checked the new protocol evidence parameter is passed from the caller.
- Prepared seven additional source-defined regression cases (167 total, 16 files); updated both workflow and packaging test-count thresholds. No tests were executed.
- Development workflow remains manually dispatched, authorization-gated, dedicated self-hosted Windows x64 only, with preinstalled SDK checks. No change to master or upstream.

## Decisions and residual risks

The original import remains tolerant of legacy arrays and case, but the verified saved configuration must follow the host's actual shape. Duplicate fields are rejected, not silently resolved. URL/protocol launches can relocate only a verified new foreground root window; existing browser sessions remain under Windows/browser placement rules. Native placement cancellation is best effort: an already issued launch or asynchronous Win32 move cannot be recalled, and separate elevated helpers cannot share the in-process coordinator. Actual Windows compilation, SDK resolution, test discovery, coverage, UAC, Task Manager and mixed-DPI multi-monitor behavior remain unverified.

Next verification gate: explicitly authorized Windows Runner, followed by build/test/coverage/package and separate manual issue #3. A static audit is not proof of compilation or runtime correctness.

Subsequent review: [portability, UI and release archive audit](pre-ci-portability-audit.md).
