# Twenty-eighth source-only audit — Win32 window eligibility contracts

Baseline: `a43cf9b549f0c9493f16444e7b7ed6163697da2d`. No build, test execution, workflow dispatch or release.

**Finding (medium, conservative window eligibility):** GetWindowLongW returns zero on failure and can also return zero for a legitimate extended style. The original filter neither captured the last error nor distinguished the two. An unreadable extended style could therefore be treated as an eligible style and allow a subsequent move. Enable SetLastError and exact entry-point spelling, read the captured error immediately, reject the failed zero result while keeping a valid zero style eligible. Also explicitly require a nonzero thread ID from GetWindowThreadProcessId during enumeration and final handle validation; do not rely solely on its output PID on failure. Seven parameterized regression cases (297 expected in 17 files), not executed.

References:
- https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowlongw
- https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.dllimportattribute.setlasterror
- https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowthreadprocessid

Reviewed complete WindowPlacementService, native layouts and declarations, monitor capture/lookup, process creation and parent correlation, candidate selection, work-area transforms and movement confirmation, MonitorSelection, relevant regression fixtures and manual testing contract. Existing documented best-effort limitations remain; no changes to DWM fallback, monitor identity or minimized window restore semantics. No additional critical or compile-blocking defect established in these reviewed areas. Windows validation remains pending; no fresh upstream PR comparison in this pass.
