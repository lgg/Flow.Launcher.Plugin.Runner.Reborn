# Pre-CI boundary and regression audit — v3.0.0

Baseline: `e5b051907afaff350e171c15a95dc392837180a3`. Fourth source-only audit of PR #2. The owner has prohibited builds, tests and CI dispatch until a dedicated Windows runner is authorized.

## Findings and remediation

| ID | Priority | Finding | Source remediation |
| --- | --- | --- | --- |
| B01 | High | A bare executable name implicitly searched the configured working directory first. With {explorer}, a file in an open download folder could shadow an expected system executable, including an elevated launch. | Resolve bare names through system/PATH/App Paths only. Require an explicit relative path (./tool.exe or subdir/tool.exe) to resolve against the working directory. Add two regression cases. |
| B02 | High | A retained Flow search action could still start an old command after its confirmed settings changed or it was deleted. | Compare the selected command against the current confirmed snapshot both before and after asynchronous preparation; reject stale results and request a new search. Identical confirmed commands remain valid. |
| B03 | Medium | Static batch templates could reference the same environment names as generated substitutions, and an inherited Runner environment could contain stale values. | Reserve the generated namespace, reject static references to it, remove inherited reserved entries before setting per-launch values, and validate known batch templates in settings. |
| B04 | Medium | Terminal's global option parser treated unknown or incomplete options following an explicit new-window option as a safe native positioning request. | Mark unknown leading options and missing or flag-like values ambiguous. Preserve original arguments rather than injecting a position in those cases. |
| B05 | High | An incomplete Win32 enumeration could be accepted as a baseline snapshot; inaccessible pre-existing handles could be omitted. | Fail closed on incomplete enumeration. Preserve available handle/PID identity for inaccessible baseline entries. Normal launches continue if placement discovery fails. |
| B06 | High | A selected window could become hidden, cloaked, owned, or change identity before the move; monitor confirmation could report success after a single transient observation. | Revalidate visibility, eligible window style, PID, creation time and class before movement; confirm two consecutive observations on the target display in the intended DPI context. |
| B07 | Medium | Invalid source work areas and extreme coordinate differences could cause incorrect clamping or overflow. Polling allocated a large process image-path buffer for every process, and unrelated placement modes still requested the Flow window. | Validate source geometry, use 64-bit intermediate calculations, use a small initial native path buffer with bounded retry, and capture the Flow window only for Flow-monitor mode. |
| B08 | Medium | The development CI workflow installed SDKs despite the intended dedicated preconfigured runner model. | Remove setup-dotnet from the development workflow; check installed .NET 9 and 10 SDKs and .NET 9 Windows Desktop runtime before restore/build. Existing master is unchanged and must not be dispatched before merging validated source. |

## Source verification

- 160 source-defined test cases in 16 test files, up from 148; new cases cover path shadowing, stale commands, batch environment isolation, ambiguous Terminal options and geometry. Existing native snapshot fixture also checks hidden window eligibility.
- Both test-count gates are set to 160. The development workflow remains manual-only, authorization-gated and restricted to the dedicated self-hosted Windows x64 label.
- No build, test, coverage measurement, package, release, or CI execution was performed. No runtime results are asserted.
- PR #2 remains draft. No changes were made to master or to upstream.

## Decisions and residual risks

The configured working directory is no longer an implicit executable lookup location; use an explicit relative path for a local script. Commands cached before settings edits are rejected if the old configuration no longer exists. This cannot revoke a launch already in progress after the final check. The batch reserved environment prefix is not a public template API. Native window revalidation reduces but cannot eliminate Win32 handle reuse and inter-process timing races; separately elevated helpers still cannot share the in-process placement coordinator. Native Terminal, Task Manager, UAC, actual monitor/DPI behavior and .NET/WPF compilation remain unverified.

The dedicated runner must have the stated SDKs/runtime and PowerShell installed before the first authorized validation. NuGet restore is still necessary; no SDK/system-package install is performed by the development workflow. The next verification gate is actual Windows build/test/coverage/package, then separate manual issue #3. Do not treat further static reviews as proof of runtime correctness.

Subsequent review: [contract and regression audit](pre-ci-contract-audit.md), including the corrected coordinator call signature and host-compatible settings verification.
