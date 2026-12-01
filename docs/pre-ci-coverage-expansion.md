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
