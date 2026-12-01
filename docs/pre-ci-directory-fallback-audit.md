# Twenty-fourth source-only audit — working-directory normalization and fallback

Baseline: `e928995d0f301ad5d57ad2ab5a14469039e63aa1`. No build, test execution, workflow dispatch or release.

**Finding (medium): preparation errors bypass directory fallback.** The launch pipeline called Path.GetFullPath for a relative configured working directory before SelectWorkingDirectory. The .NET 9 Windows path implementation explicitly throws for unrepresentable or overlong paths (PathHelper.Windows.cs). Thus a bad directory could prevent launching an otherwise valid executable. Preserve the original value when normalization fails so the shared fallback and warning can run. Also leave non-file URIs uncombined rather than inventing a filesystem location. Three source-defined regression cases (275 expected in 17 files), not executed.

Reference: https://github.com/dotnet/runtime/blob/v9.0.0/src/libraries/System.Private.CoreLib/src/System/IO/PathHelper.Windows.cs

Reviewed query matching, autocomplete, stale results, settings model/migration, working-directory preparation, path resolver, launch options and relevant fixtures. No additional critical or compile-blocking defect established in these reviewed areas. This does not substitute for Windows validation. No fresh upstream PR review in this pass.
