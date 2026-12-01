# Fifteenth source-only audit — cross-layer contracts

Baseline: `3b261a63beed27775f3daefea9d5157d998c7423`. No build, test execution, workflow dispatch or release.

## Findings and remediation

1. **Terminal ambiguity (medium).** The decision to permit relocation of an existing Terminal window was based on the inverse of the native-hint predicate. An ambiguous request could therefore enable relocation of an old window despite a leading explicit new-window option. Separate conservative permission from hint injection: ambiguous leading options cannot authorize an old-window move, but launch arguments and new-window correlation remain available.
2. **Monitor picker identity mismatch (medium).** WPF SelectedValue string equality is case-sensitive while Windows display matching is not. Preserve each exact persisted ID as a selectable entry and label case-only matches with the connected display's label. A failed native enumeration no longer replaces the previous picker inventory with a partial list.
3. **Optional hint diagnostic propagation (low).** The failure path of ApplyNativePositionHint called a diagnostic delegate without protection, so a logger exception could abort an otherwise valid launch. Isolate notification failures and retain original arguments.
4. **Inconsistent validation gate (medium, release tooling).** Workflow required 214 cases but package.ps1 accepted 209; the completed summary was not bound to the current source/run. Both gates now read one minimum from validation-policy.psd1; package also requires all discovered tests executed and passed and matching commit/run/attempt.
5. **Misleading import reporting (low).** Unavailable icons on skipped duplicates were included in the imported count, and UI described only relative references even after absolute validation was added. Count only new imported commands and clarify absolute/remote behavior in UI and README.

Reviewed host Flow 2.1.4 JsonStorage/PluginJsonStorage contracts (atomic temporary-file/backup replacement is already supplied by host), launch/elevation paths, argument fixtures, Win32 identity/placement, settings bindings, migration, packaging, coverage and release authorization. No additional compile-blocking defect established during this pass. No claim of independent complete upstream re-review or Windows runtime verification.

Eight new source-defined regression cases (five theory rows and three facts), bringing source inventory to 222 cases in 17 files. The PowerShell and WPF/Win32 runtime paths remain unexecuted. Dedicated Windows runner authorization is still required.
