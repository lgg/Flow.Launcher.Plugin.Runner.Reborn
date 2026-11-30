# Thirteenth pre-CI audit — ordinary/elevated placement parity

Baseline: `73ec1a4e27e9d69159b9da69ec1e2d49cd3ef08b`. This follow-up explicitly checked counterexamples and corresponding paths in the independently built helper. Builds, test execution and CI remain prohibited by the owner.

## Concrete findings

| ID | Severity | Source counterexample | Remediation |
| --- | --- | --- | --- |
| H01 | Medium | The previous snapshot-failure fix covered the ordinary Runner path only. Runner still serialized automatically injected Terminal coordinates into the elevated request before UAC; if the helper's own snapshot failed, its original launch arguments already contained the injected position. | Pass original arguments across UAC. Both launch processes apply an optional native hint only after capturing their own valid baseline. A failed baseline preserves original arguments, including a user-specified position. |
| H02 | Medium | An original command line can satisfy the executable-inclusive length limit, but appending an optional Terminal position option can push it past that limit. Previously Build or BuildHelper then rejected an otherwise valid launch. | Build the original launch first; validate the proposed hinted arguments before assigning them. Keep original arguments if hint preparation or validation fails. |
| H03 | Medium | An older elevated invocation can register a placement intent, spend time discovering/serializing the helper, then send its old monitor after a newer matching invocation has registered or even completed. | Recheck ordering immediately before starting the helper; if stale, reconstruct the request without a monitor or existing-window relocation, while preserving the original application launch. This narrows the in-process race but cannot recall an already issued ShellExecute/UAC request or coordinate independent elevated processes. |

Source fixes: `7270abec1db0b11c69e220b52244c645c949d677`, `47e01a85509331bbf4ee19cca621964c1895d28a`.

## Checks and limitations

- Reviewed current Runner and helper flow, snapshot and cancellation boundaries, window identity/ancestry, argument expansion and missing/empty values, CMD environment, path and working directory resolution, settings loading/import/save, UI and icon handling, native fixtures and CI/provenance/package definitions. Rechecked actual Flow v2.1.4 SDK project version 5.3.2 and host storage implementation.
- Reopened modified production sources and checked both launch call paths. Four new optional-hint fixtures cover no baseline, valid hint and explicit caller position, oversized hint, and preparation failure. One additional coordinator case covers a superseded elevated request before starting the helper. These are source-defined tests, not execution results.
- All 17 test files recounted: 94 + 115 = **209 source-defined cases**; no explicit Skip attributes and no reference to the old PrepareArguments entry point. Build and packaging gates agree at 209.
- Text-only structural scan of 11 project/UI/manifest/configuration files (six XML files) found no missing linked sources, solution entries, local XAML resource keys, selected-command properties, Click handlers, or compared manifest fields. Not equivalent to compiling WPF.
- Both master and development branch build/publish workflows are manual-only and authorization-gated, restricted to self-hosted Windows. GitHub Actions run count is zero. No critical or compile-blocking defect was identified in the inspected source; all three findings above were addressed. This does not certify their runtime correctness or the absence of other bugs.

## Decisions

When placement preparation fails, launching the application with original arguments takes precedence over enforcing a monitor preference. This includes the elevated helper and a hint exceeding the command-line limit. User-specified arguments are not deleted. Separate elevated processes and operations already submitted to Windows remain outside the in-process ordering guarantee. Actual Win32, UAC, compiler, Windows Terminal and Task Manager behavior, WPF, test execution and packaging remain unverified. No build, test, workflow, merge or release was performed.

Next independent verification gate: explicitly authorized Windows self-hosted runner and manual issue #3.
