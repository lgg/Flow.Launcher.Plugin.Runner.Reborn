# Twenty-second source-only audit — literal selected paths

Baseline: `00375293130789b2e586d80e105d3c0bc8fd23e6`. No build, test execution, workflow dispatch or release.

## Finding

**Selected paths can change identity (medium, path portability).** The file picker serializer stripped extended namespace prefixes unconditionally when a selected path contained a percent sign; names with trailing periods/spaces or reserved device components can change meaning under ordinary Win32 normalization. Non-percent selections ending in significant whitespace were also trimmed by Normalize. Preserve whitespace via quoting, use the existing conservative executable identity conversion for extended paths, refuse nonrepresentable namespace paths, and verify file URI decoding before accepting it. Both browse handlers now report conversion failures without overwriting the command. Ordinary DOS and UNC paths continue to work. References: https://learn.microsoft.com/en-us/dotnet/standard/io/file-path-formats and https://learn.microsoft.com/en-us/windows/win32/fileio/naming-a-file.

Added six regression cases (269 expected in 17 files), not run. Reviewed README path contracts, resolver and path tests, icon storage/import, previous template validation and roadmap state. The conservative refusal of exotic percent-containing namespace paths is intentional; the file URI representation cannot safely encode every namespace. Runtime and CI remain pending; no fresh upstream PR review in this pass.
