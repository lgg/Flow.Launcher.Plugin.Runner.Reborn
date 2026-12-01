# Seventeenth source-only audit — process and directory boundaries

Baseline: `ca104dc2102394ac72d6a40f0a797e19818b0260`. No build, test execution, workflow dispatch or release.

## Findings and remediation

1. **UNC batch working directory (medium).** Directory.Exists accepts UNC shares but cmd.exe cannot use UNC current directories and can silently switch to the Windows directory. Both ordinary and elevated launches now validate the shell-specific working-directory contract, use an accessible target directory when possible, and report/reject a UNC request when no valid fallback exists. Mapped drive letters and GUI launches retain their existing handling. Direct launch-option construction also rejects an unsupported batch directory, including pre-UAC helper validation. No automatic drive mappings are created.
2. **Extended executable identity (medium).** A configured extended DOS/UNC path and the ordinary path reported by QueryFullProcessImageName used different comparison keys, defeating executable correlation or request supersession. Normalize only ordinary extended paths for placement identity and Terminal alias recognition, never for execution. Preserve literal dot/space-sensitive extended paths, DOS device names, alternate streams and unrelated device namespaces.

Reviewed Runner action lifecycle, helper serialization and independent launch, batch environment and formatter, descendant/PID verification, monitor snapshot/polling, settings/icon paths and regression fixtures. Known limitations include physical Windows behavior, separate elevated helper processes, and application-specific window placement. No additional critical or compile-blocking defect established in the reviewed areas.

Added 14 source-defined cases (3 launch, 5 placement, 6 UNC classification), giving 248 cases in 17 files. Windows tests and CI remain pending owner authorization.
