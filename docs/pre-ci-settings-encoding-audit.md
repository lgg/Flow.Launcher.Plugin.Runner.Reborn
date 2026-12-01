# Thirtieth source-only audit — strict settings file decoding

Baseline: `9f08c79a53a74c7c4640283445d36244dc11da09`. No build, test execution, workflow dispatch or release.

**Finding (medium, settings integrity):** StreamReader's default UTF encodings may replace malformed input bytes with U+FFFD. This silently changes configured command paths/arguments and can even make a damaged saved file compare equal to an expected replacement character. Decode the size-bounded file strictly, preserving the previous UTF-8 (with/without BOM), UTF-16 LE/BE and UTF-32 LE/BE BOM support. Reject malformed encoded files as a whole with InvalidDataException; the per-record policy for malformed but decodable JSON remains unchanged. This distinction is intentional because the original text cannot reliably be reconstructed after a byte decoding failure. ReadExactly and an EOF check also avoid reading past the captured bounded size. Thirteen source-defined regression cases (314 expected in 17 files), not executed.

Reference: https://github.com/dotnet/runtime/blob/v9.0.0/src/libraries/System.Private.CoreLib/src/System/IO/StreamReader.cs

Reviewed settings UI/save/import, prior Unicode-property correction and .NET serializer exception handling, argument formatting, path resolution, query validation, elevated request serialization, and validation/package gates. No additional critical or compile-blocking defect established in these reviewed areas. Actual Windows validation remains pending; no fresh upstream PR comparison in this pass.
