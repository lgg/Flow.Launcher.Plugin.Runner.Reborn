# Eighteenth source-only audit — batch argument and validation contracts

Baseline: `0aa86032fc47e2f4e45299ab2a21759537b11695`. No build, test execution, workflow dispatch or release.

## Findings

1. **Batch argument delimiters (medium).** A dynamic value containing comma, semicolon or equals but no whitespace or shell metacharacters was emitted without quotes. cmd.exe treats these as batch positional delimiters, so a value such as key=value could shift subsequent parameters. Quote these characters in unquoted dynamic substitutions; preserve existing template quotes and ordinary Windows argv behavior. References: https://ss64.com/nt/syntax-esc.html and https://www.robvanderwoude.com/parameters.php. Added four source-only formatter theory rows and expanded the existing actual-cmd fixture from one case to five, checking both the value and a following sentinel.
2. **Validation report accounting (medium, tooling).** Validation runs exactly one test project once, but the coverage summary accepted and added any number of TRX reports. Duplicate/foreign reports could inflate discovery counts. Require exactly one TRX alongside the existing single Cobertura report; reject zero-hit or inconsistent production line/branch/method counters rather than treating an unusable report as successful evidence.

Reviewed current settings model, migration/save checks, search and autocomplete, launch argument formatter, batch environment, previous UNC/identity corrections, and build/coverage/package/release gates. Eight additional source-defined cases (256 in 17 files), not run. No new critical or compile-blocking defect established in reviewed areas. PowerShell, native Windows parser and all runtime behavior still need authorized validation. No new independent upstream patch re-review in this pass.
