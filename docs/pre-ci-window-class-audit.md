# Thirty-third source-only audit — native window class identity

Baseline: `0e8f08b33b7fce4b3b1cff6f2cbf0eed2eca4c4e`. No build, test execution, workflow dispatch or release.

**Finding (medium, placement eligibility):** GetClassNameW returns zero on failure. The candidate snapshot previously retained a null class, the polling comparison treated two nulls as equal, and final identity validation skipped the class check entirely if the candidate class was null. In particular a batch's intermediate console could evade the class-based exclusion if the lookup failed. Retain baseline handles with unavailable class metadata, but exclude them from live candidate snapshots, require two known equal class names during polling and repeat the same check immediately before moving. This is intentionally conservative: transient metadata failures may delay or prevent placement, not launch. Nine new source-defined regression cases (334 expected in 17 files), not executed.

Reference: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getclassnamew

Reviewed complete WindowPlacementService, native identity and descendant correlation, eligibility, relocation/confirmation, display enumeration and selection, PlacementPolling and relevant tests. No additional critical or compile-blocking defect established in these reviewed areas. Actual Windows validation remains pending; no fresh upstream PR comparison in this pass.
