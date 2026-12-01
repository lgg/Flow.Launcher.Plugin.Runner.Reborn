# Twenty-ninth source-only audit — deferred JSON property-name decoding

Baseline: `0df9beff1502dbbdda0da8667393e2af2fa58b80`. No build, test execution, workflow dispatch or release.

**Finding (medium, import resilience):** System.Text.Json's reader accepts syntactically valid four-hex-digit escape sequences while validating JSON, but decoding property names can subsequently throw InvalidOperationException for an unpaired UTF-16 surrogate. The duplicate-property scan previously read Name outside the per-record deserialization handler, so one malformed command could abort the entire import. The same scan could cause VerifySaved to throw rather than return false. Treat undecodable names as invalid records; reject malformed root containers explicitly with InvalidDataException. Valid surrounding commands and correctly paired surrogate names remain supported. Four new source-defined regression cases (301 expected in 17 files), not executed.

Reference source (.NET 9):
- https://github.com/dotnet/runtime/blob/v9.0.0/src/libraries/System.Text.Json/src/System/Text/Json/Reader/Utf8JsonReader.cs
- https://github.com/dotnet/runtime/blob/v9.0.0/src/libraries/System.Text.Json/src/System/Text/Json/Reader/JsonReaderHelper.Unescaping.cs
- https://github.com/dotnet/runtime/blob/v9.0.0/src/libraries/System.Text.Json/src/System/Text/Json/Document/JsonProperty.cs

Reviewed icon storage/import, settings migration/save verification, executable/working-directory resolution, CMD validation/fixtures, coverage and package/publish gates. No additional critical or compile-blocking defect established in these reviewed areas. Actual Windows validation remains pending; no fresh upstream PR comparison in this pass.
