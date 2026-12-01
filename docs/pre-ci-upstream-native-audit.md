# Sixteenth source-only audit — upstream and native contracts

Baseline: `07df4e8f8a33b61a4f4d89047a012b4316b30cfe`. No build, test execution, workflow dispatch or release.

## Independent upstream reconciliation

Re-read the six currently open upstream issues (#29, #30, #31, #36, #44, #63) and all actual file patches of open PRs #58, #60, #61, #62. Case-insensitive exact matching, missing positional arguments and Windows-quoted argv, batch-only console suppression, custom icon settings and normalized working directories have corresponding source implementation in this fork. The PR #60 single-quote tokenizer is intentionally replaced by Windows double-quote/backslash semantics (apostrophes preserved); #61 regex/padding is replaced by bounded template expansion; #62 blanket Hidden style is replaced by the batch wrapper. Runtime verification is still pending. No changes were made to upstream.

## Findings and remediation

1. **Compound Terminal global options (medium).** Microsoft's AppCommandlineArgs::BuildCommands splits decoded argv at unescaped semicolons, including embedded separators; global window and position options persist across commands. Previously the fork inspected only leading options in the first command and could overlook new-window or explicit position flags. Inspect each segment, preserve escaped semicolons, reject conflicting/ambiguous window targets and respect native space/tab argv boundaries. See https://github.com/microsoft/terminal/blob/main/src/cascadia/TerminalApp/AppCommandlineArgs.cpp.
2. **Cursor API double failure (low).** Failed physical and logical cursor reads previously fabricated a coordinate at the origin and selected its nearest monitor. Fall back to the primary monitor instead; a successful origin coordinate remains valid.
3. **Literal path re-expansion (medium).** Actual process PATH entries containing literal percent-delimited names could be redirected to another directory; App Paths registry REG_SZ values and already-expanded REG_EXPAND_SZ values were also expanded again. Prefer literal PATH entries before the existing expansion fallback and do not re-expand the registry result.

Added 12 source-defined regression cases (7 Terminal, 3 cursor, 2 path); expected total 234 in 17 files, not executed. The Windows API and SDK behavior remains subject to real runner/manual validation. No new compile-blocking defect established in these reviewed areas; not a claim that every possible runtime defect is eliminated.
