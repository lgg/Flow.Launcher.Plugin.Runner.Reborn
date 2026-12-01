# Twenty-third source-only audit — icon import and path serialization

Baseline: `6d90f191b7f33e9b598c7b6883b14609f868d499`. No build, test execution, workflow dispatch or release.

## Finding

**A relative icon can abort a whole configuration import (medium, regression).** The previous audit made lossy selected-path serialization fail explicitly, but the importer still serialized its relative icon source before entering its exception handler, and before attempting to copy a valid local image. Reordered the operation so a local image is copied first, then a lossless absolute source reference is retained on failure if possible. Rejected/unrepresentable relative references are cleared, retaining the command and custom icon mode; the import summary reports an unavailable icon and the source JSON remains untouched. Remote assets are not probed or copied by automatic import. Three new source-defined regression cases exercise a nonrepresentable remote path without accessing a share, an invalid relative reference and ordinary remote fallback. Existing tests cover local copy and missing local references.

Reviewed the selected-path serializer, importer, icon storage and relevant fixtures, settings import collection/summary, validation coverage summary and package/publish workflows. No new critical or compile-blocking defect established in these reviewed areas. 272 expected source-defined cases in 17 files, not executed. The rare unrepresentable relative reference is intentionally cleared rather than rebound to the wrong profile; the user can reselect it. Runtime verification and fresh upstream review are outside this pass.
