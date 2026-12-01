# Thirty-second source-only audit — batch argument transport parity

Baseline: `07619d52d2cba729e5ca52ed632ac89c147238b3`. No build, test execution, workflow dispatch or release.

**Finding (medium, launch argument integrity):** ordinary BAT/CMD launches pass dynamic values directly in their environment, whereas the elevated helper serializes those values as JSON. The shared validator rejected quotes, line breaks, NUL and noncanonical keys, but accepted unpaired UTF-16 surrogates. The default JSON encoder substitutes a replacement scalar, so elevation could silently change a value. Reject malformed UTF-16 in shared BatchEnvironment.Validate before building either launch and before helper serialization. Valid supplementary characters and literal U+FFFD remain supported. Three new source-defined regression cases (325 expected in 17 files), not executed; no new native argv restrictions for direct executable targets.

Reference: https://github.com/dotnet/runtime/blob/v9.0.0/src/libraries/System.Text.Encodings.Web/src/System/Text/Encodings/Web/OptimizedInboxTextEncoder.cs

Reviewed shared command/argument formatting, environment validation, elevated request serialization, helper entry point, launch options, previous settings save preflight and its caller, and relevant batch and helper fixtures. No additional critical or compile-blocking defect established in these reviewed areas. Actual Windows validation remains pending; no fresh upstream PR comparison in this pass.
