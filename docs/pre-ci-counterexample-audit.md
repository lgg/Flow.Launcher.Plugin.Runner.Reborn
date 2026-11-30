# Twelfth pre-CI audit — counterexamples and failure paths

Baseline: `13a00871da605a03c434696899cc461725a15a60`. The two preceding source-only reviews found no new actionable issues, but this pass deliberately searched for counterexamples to earlier fixes. No compilation, test execution or CI was authorized.

## Confirmed source findings

| ID | Severity | Counterexample and consequence | Remediation |
| --- | --- | --- | --- |
| A01 | Medium | A template such as `"C:\{0}" --next`, with no input terms, previously lost its placeholder before Windows token decoding and became `"C:\" --next`. The backslash escaped the closing quote, changing argv. Similarly, `"left"{0}"right"` became adjacent quoted spans and could produce a literal quote rather than concatenation. The same issue applied to an absent wildcard. | Keep absent values as opaque markers until the final token is decoded and encoded once. Drop only tokens consisting solely of absent unquoted values; retain explicit empty values and quoted empty arguments. Bound internal marker expansion separately from actual Windows command-line length so valid short outputs are not rejected because of implementation overhead. Added eight source-defined regression cases, including native CommandLineToArgvW comparison. |
| A02 | Medium | Runner prepared a native Terminal position hint before collecting the window snapshot. If snapshot creation failed, it disposed and cleared the placement lease but retained the injected arguments; the subsequent cancellation check could no longer see that lease. A superseded invocation could therefore still supply its old monitor coordinates. | On snapshot failure, rebuild launch options from the original user arguments before releasing the lease. Ordinary launch remains available without the injected hint. The existing canceled-lease path also restores original arguments. Real failure-path timing and Terminal behavior require Windows verification. |

Fix commits: `aac7bdf61603945629eb77b90e1a9cac7f3b7b4d`, `a52352325a64c27a5e18eaf0a0eacef6e0176506`, `b063d54a354219ae396934d5705c945be9268c62`.

## Review scope and limits

- Reopened argument expansion and its native and managed fixtures, command search, batch environment, path resolution, launch/helper contracts, window evidence, native interop, polling/coordination, Explorer, icon storage, settings model/import/save and settings UI code, project definitions, coverage, provenance, build/publish and ZIP scripts.
- Checked Flow Launcher v2.1.4 source for MainWindow's fully qualified name, async result action signature, FuzzySearch, ReQuery and logging contracts.
- Traced absent and explicitly empty values, wildcard and positional forms, adjacent literal quotes, backslash/quote boundaries, and snapshot failure/cancellation paths by source inspection. Reopened the edited source after each change.
- Static inventory: 204 declared cases in 17 files (196 baseline, eight added). Both count gates require 204. No test cases were executed, including the native fixture.
- No critical or compile-blocking defect was identified in the inspected source in this pass. The two ordinary defect groups above were missed by the preceding reviews. Their discovery demonstrates that a previous no-findings result was not proof of completeness.
- No additional source changes made for speculative improvements. Remaining risks include the already documented Win32/broker/UAC timing and permissions, actual compiler/toolchain and WPF behavior, real monitor placement, and packaging/runtime results. Source inspection cannot certify absence of defects.

The next independent validation gate remains the explicitly authorized dedicated Windows runner and separate manual issue #3. No CI, build, tests, coverage, package, merge or release performed.
