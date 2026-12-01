# Fourteenth source-only audit — configuration and path parity

Baseline: `4c51a1cd2b98c11d67247799b762d951536ef2ce`. No build, test execution, workflow dispatch or release.

## Findings and remediation

1. **Batch validation mismatch (medium).** A bare command resolved by PATH/PATHEXT to a .cmd/.bat was validated using the native argument formatter during settings save. Validation now uses locally resolved executable type, falling back to the configured path when unavailable. Runtime still validates the actual resolved target.
2. **Incorrect imported icon availability (low).** Absolute custom icon references and empty custom fields were counted as available without checking the file. Preserve absolute references and report unavailable assets using the same local-only validation as search.
3. **Extended DOS paths (medium).** The offline-network avoidance filter treated every path beginning with two backslashes as remote, including extended local drive paths. Classify extended DOS paths using their drive root; keep UNC and other device namespaces conservative.
4. **Inconsistent empty path validation (low).** Quoted empty paths passed import/launch model validation but failed settings save. Use the same normalized nonempty check for all three entry points.

Reviewed command search/formatting, batch environment, terminal options, path resolution, launch orchestration, settings migration and UI model, icon import, Explorer discovery, monitor selection and window correlation/relocation, elevated helper, and workflow trigger/authorization. No additional compile-blocking defect established in these reviewed areas. This is not a proof of runtime correctness or a new full independent upstream review.

Added five source-defined regression fixtures; expected total 214, not executed. Actual Windows behavior, compilation and coverage are pending. Manual dispatch only; no hosted fallback.
