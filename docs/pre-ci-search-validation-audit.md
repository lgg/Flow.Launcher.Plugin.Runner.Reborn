# Twenty-fifth source-only audit — query and launch validation parity

Baseline: `b47e78566f947c59584af466329f3d64eb10027e`. No build, test execution, workflow dispatch or release.

**Finding (medium): invalid legacy entries could mask usable results.** Init retains legacy command entries for editing and normalizes fields. Search previously validated only the alias, while RunCommandAsync applied full structural validation. An entry with a valid alias but a blank/quoted-empty path or invalid launch fields could produce an unusable exact match and suppress fuzzy fallback. Apply the same non-I/O structural predicate in search; preserve the entries in settings, retain unresolved/offline paths, and keep the action-time recheck. Six additional source-defined regression cases (281 expected in 17 files), not executed; existing search fixtures now include a configured path.

Reviewed settings view model, collection/filter behavior, WPF bindings/converters, SDK target configuration and shared helper source, query and launch entry points, relevant settings and search fixtures. No additional critical or compile-blocking defect established in these reviewed areas. Full Windows validation remains pending; no fresh upstream PR comparison in this pass.
