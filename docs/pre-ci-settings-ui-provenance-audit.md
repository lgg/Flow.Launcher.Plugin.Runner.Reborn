# Nineteenth source-only audit — settings UI and test provenance

Baseline: `c2b2581f3204a9918c178a6ac47ef674d3330966`. No build, test execution, workflow dispatch or release.

## Findings and remediation

1. **Filtered edit lost on import (medium, UI).** The bulk import retained old command instances but unconditionally cleared the edit pin when replacing the collection, dropping a selected command whose edited text no longer matched the current search. Preserve the pin only if that command remains in the replacement, restore selection explicitly, and clear the pin on a new search or reload. Added an STA regression fixture covering import, retained draft, filter change and discard.
2. **Foreign/stale drag data (low, UI).** The drop handler attempted to select the dragged object even when it did not belong to the current collection and MoveCommand rejected its index. Reject invalid indices before changing selection and mark an accepted move handled.
3. **Test assembly provenance (medium, validation).** The build record hashed the production DLL, its test copy, and helper binaries but not the actual test assembly. Require and hash the test DLL named in the test project; compare it in the existing post-test and pre-package verification. This strengthens artifact consistency but does not prove runtime behavior.

Reviewed current settings model, migration/save checks, WPF bindings and control templates, drag/drop, test project and coverage filter, build/package/publish gates, and previous batch/UNC changes. One added source-defined test case (257 expected in 17 files), not executed. No newly established critical or compile-blocking defect in the reviewed areas. Real UI behavior and all build/test evidence still pending authorized Windows validation. No new upstream patch comparison in this pass.
