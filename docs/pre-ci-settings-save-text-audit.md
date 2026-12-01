# Thirty-first source-only audit — pre-write text integrity

Baseline: `8b1b4d6a5832f87437d32b23f96c6708c2d67881`. No build, test execution, workflow dispatch or release.

**Finding (medium, settings integrity):** the default System.Text.Json encoder substitutes a replacement scalar for invalid UTF-16. The save preflight checked serialized size only. Even though the post-write comparison would detect a changed field, the host could already have overwritten the on-disk configuration. Strictly validate each persisted text field before serialization and before assigning the replacement settings or calling host storage. Preserve valid supplementary characters and literal U+FFFD. Existing size and post-write verification remain in place. Eight additional source-defined cases (322 expected in 17 files), not executed; each of seven field cases checks both high and low unpaired surrogates.

Reference: https://github.com/dotnet/runtime/blob/v9.0.0/src/libraries/System.Text.Encodings.Web/src/System/Text/Encodings/Web/OptimizedInboxTextEncoder.cs

Reviewed query-to-launch pipeline, launch options, resolver, Terminal arguments, placement coordinator, elevated helper and shared-source configuration, settings model, strict decoding, pre/post-write checks and settings fixtures. No additional critical or compile-blocking defect established in these reviewed areas. The check is confined to persisted command text; no change to native argv semantics. Actual Windows validation remains pending; no fresh upstream PR comparison in this pass.
