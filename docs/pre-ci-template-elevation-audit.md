# Twenty-first source-only audit — launch, elevation and template validation

Baseline: `c7dbf4044533fed0f96a55dcac02c66c36671676`. No build, test execution, workflow dispatch or release.

## Finding

**Batch caret template accepted at save time (medium).** The formatter checked an unescaped caret before a placeholder only when substituting a value. Settings validation uses an empty query; missing positional and wildcard substitutions bypassed that check. Reject the unsafe syntax at placeholder recognition, independent of supplied values. Escaped carets and carets inside quotes remain permitted. Native executable templates remain unaffected. Added three parameterized empty/nonempty cases, one valid-caret regression and two configured-template cases (six cases, 263 expected in 17 files).

Reviewed the caller-to-helper launch contract, explicit UAC path, serialized batch environment, CMD wrapper and placeholder formatting, icon import/storage, native window capture, descendant correlation, cancellation, move confirmation and monitor selection. No newly established critical or compile-blocking defect in these reviewed areas. Runtime, native parser, helper and packaging validation remain pending on the authorized Windows runner. No fresh upstream PR comparison in this pass.
