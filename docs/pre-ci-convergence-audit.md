# Ninth pre-CI audit — convergence and severity review

Baseline: `9f6e1613460a37244917f98d9cede73bd248793b`. Source-only audit of draft PR #2. The owner prohibits builds, test execution and CI until a dedicated Windows runner is authorized.

## Findings

- **Critical / blocking:** none identified in this review.
- **High severity:** none identified in this review.
- **Ordinary defects:** one related group, fixed in `f95000f49116f099f42fbea5972c35b8500a5c8f`. The executable and working-directory file dialogs stored literal filesystem names as environment-variable templates. A selected path containing percent-delimited text could subsequently resolve to a different directory or executable. The same issue affected uncopied icon references. The fix uses the already-supported explicit file URI representation for literal selected paths containing percent signs, while retaining readable ordinary DOS paths and preserving manually entered environment-variable templates. Custom-icon lookup now accepts that representation too. The defect is specific to these path inputs, not evidence that the general launch or elevation path is broken.
- No speculative feature additions or severity inflation to create a longer findings list.

## Review and post-fix checks

- Reopened the launch pipeline, executable resolver, command argument rendering, batch environment, helper request, working-directory fallback, command search, settings model/import/save, settings view models and XAML handlers, icon storage and path handling, window evidence, native interop, monitor selection, polling and coordination, project definitions, regression fixtures and build/coverage/package/publish configuration.
- Rechecked the selected-path formatter and both file-dialog call sites, icon lookup and source-reference fallback. Added four source-defined cases for selected paths, UNC conversion, ordinary DOS paths and uncopied icons.
- Structural checks on project references, solution paths, XML tag nesting (limited structural check), XAML Click handlers, selected-command property references and local StaticResource keys, plugin/store manifest fields and the icon path reported no mismatches.
- Direct test-source inventory: **196 cases in 17 files**. Build and packaging gates both require at least 196. These are declarations, not executed tests.
- Workflows on master and reborn-v3 retain manual-only triggers, self-hosted Windows runner requirements and explicit authorization. GitHub Actions history remains zero.

## Conclusion

No critical or high-severity issue was identified in this pass; the one identified ordinary defect group was addressed in source. No known unresolved finding from this pass remains. This is not a guarantee of zero defects or a successful build: no compilation, test execution, coverage, ZIP production, UAC, actual file URI behavior, WPF, or monitor relocation was verified by execution. Extended-path and network behavior still depends on Windows; selected paths use the conventional DOS/UNC file URI representation where percent characters require literal preservation.

The next independent validation gate remains the explicitly authorized Windows runner, followed by the manual verification issue. Repeating source review cannot substitute for that gate.
