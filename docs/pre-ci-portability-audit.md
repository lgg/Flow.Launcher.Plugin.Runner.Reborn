# Sixth pre-CI audit — portability, UI and release archive

Baseline: `05cc42837eeed03b2e97027e477fc4b8d9ba7f30`. Source-only follow-up on draft PR #2. The owner prohibits compilation, automated test execution and CI until a dedicated Windows runner is authorized.

| ID | Priority | Finding | Source remediation |
| --- | --- | --- | --- |
| P01 | High | Imported Reborn settings containing portable relative icon references were resolved against the destination profile instead of the source profile. | Resolve local relative icon assets next to the imported settings file; normalize/copy to content-addressed destination storage. Preserve the source location for missing assets and report unsuccessful copies. Do not copy network assets automatically. |
| P02 | Medium | Explorer COM discovery probed every open directory, so an unrelated offline network folder could delay even local command preparation; cloaked Explorer windows could be selected. | Rank eligible visible, uncloaked windows first without probing every directory. Validate the selected directory in the existing launch worker. The selected network path may still be subject to OS I/O delays. |
| P03 | Medium | Search watermark was implemented using an implicit nested style although the textbox had an explicit style, so it was not applied as intended. | Use an independent non-hit-testable watermark and an accessible search field name. |
| P04 | Medium | Pixel scrolling disabled list virtualization; the custom ScrollViewer did not propagate the relevant scrolling settings. Disabled custom checkboxes lacked visual differentiation. | Enable recycling virtualization with pixel scroll, propagate attached scrolling settings, and expose keyboard-focus/disabled appearance. Actual WPF behavior still requires visual validation. |
| P05 | High | The strict new-root evidence rule applied to URLs, but documents, .lnk shortcuts and other shell-associated files also have no explicit executable identity. | Require exact newly started foreground root for all shell associations; retain executable/COM and batch lineage behavior. Avoid unnecessary descendant enumeration for shell associations. |
| P06 | High | Packaging compared built binaries before compression, but did not verify that archived entries contained those bytes; required ZIP inventory omitted helper runtime files and the globe icon. | Require helper DLL/executable/runtime configuration/dependencies and runtime core files, both icons and license; verify SHA-256 directly from the three archived binary streams against pre-test provenance. |

## Source checks

- Reviewed current icon storage/import, Explorer discovery, settings XAML and styles, launch/helper contracts, window correlation, and build/package/release scripts. Checked Flow Launcher 2.1.4 IPublicAPI/Result signatures for ReQuery, FuzzySearch, ShowMsg, logging and AsyncAction.
- Added three icon portability cases and eight shell-association identity cases. Static declaration inventory: **178 cases in 16 test files** (80 + 98 from the two file batches); the workflow and package thresholds are aligned at 178.
- No build, test, coverage, archive creation, runner dispatch, publication or merge performed. Source checks are not execution results.

## Decisions and remaining verification

A local imported icon is copied only from a lexically contained source-profile relative path; this is not a filesystem sandbox or a reparse-point security boundary. Missing/inaccessible references are reported and not silently considered copied. Network-backed icons remain references and are not automatically decoded. Shell-associated files can only relocate an exact newly launched foreground root window; existing handlers and ambiguous descendants are not moved. Explorer discovery no longer probes every candidate directory; the selected directory is validated by the launch worker. Actual WPF virtualization, COM behavior, image codecs, shell handler identity, archive entry names, self-contained runtime layout, Win32/UAC and mixed-DPI behavior require Windows verification. The next verification gate remains the explicitly authorized Windows self-hosted runner.

Subsequent review: [literal paths and launch boundary audit](pre-ci-launch-boundary-audit.md).
