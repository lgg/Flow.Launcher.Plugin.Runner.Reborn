param([string]$ResultsDirectory = 'TestResults')
$ErrorActionPreference = 'Stop'
$rootDirectory = Split-Path -Parent $PSScriptRoot
$policy = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'validation-policy.psd1')
$MinimumExpectedTests = [int]$policy.MinimumExpectedTests
if ($MinimumExpectedTests -le 0) { throw 'Invalid minimum test count in validation policy' }
$head = git -C $rootDirectory rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($head)) { throw 'Cannot determine test source revision' }
$head = $head.Trim()
$trxFiles = @(Get-ChildItem -LiteralPath $ResultsDirectory -Filter '*.trx' -Recurse)
$coverageFiles = @(Get-ChildItem -LiteralPath $ResultsDirectory -Filter 'coverage.cobertura.xml' -Recurse)
# Validation runs one test project once. Summing multiple TRX files could
# let duplicate or unrelated results satisfy the minimum discovery count.
if ($trxFiles.Count -ne 1) { throw "Expected one TRX test report; found $($trxFiles.Count)." }
if ($coverageFiles.Count -eq 0) { throw 'No Cobertura report found.' }
# VSTest can retain a second copy of the collector report in the TRX
# attachments directory. Accept byte-identical copies, never aggregate
# or arbitrarily choose between distinct reports.
$coverageHashes = @($coverageFiles | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
} | Sort-Object -Unique)
if ($coverageHashes.Count -ne 1) { throw "Expected one distinct Cobertura report; found $($coverageHashes.Count)." }
if ($coverageFiles.Count -gt 1) { Write-Host "Using one of $($coverageFiles.Count) byte-identical Cobertura reports." }
$total = 0
$executed = 0
$passed = 0
$failed = 0
foreach ($file in $trxFiles) {
    [xml]$trx = Get-Content -LiteralPath $file.FullName -Raw
    $c = $trx.SelectSingleNode("//*[local-name()='ResultSummary']/*[local-name()='Counters']")
    if (!$c) { throw "No counters in $($file.Name)." }
    $total += [int]$c.total
    $executed += [int]$c.executed
    $passed += [int]$c.passed
    $failed += [int]$c.failed
}
if ($executed -lt $MinimumExpectedTests -or $passed -ne $executed -or $executed -ne $total -or $failed -ne 0) { throw "Tests did not complete successfully or discovery was incomplete: $executed executed, minimum $MinimumExpectedTests." }

[xml]$report = Get-Content -LiteralPath $coverageFiles[0].FullName -Raw
$root = $report.DocumentElement
$methods = @($report.SelectNodes("//*[local-name()='method']"))
$coveredMethods = @($methods | Where-Object { @($_.SelectNodes(".//*[local-name()='line']") | Where-Object { [int]$_.hits -gt 0 }).Count -gt 0 }).Count
$summary = [ordered]@{
    commit = $head
    runId = $env:GITHUB_RUN_ID
    runAttempt = $env:GITHUB_RUN_ATTEMPT
    minimumExpectedTests = $MinimumExpectedTests
    totalTests = $total
    executedTests = $executed
    passedTests = $passed
    failedTests = $failed
    linesCovered = [int]$root.GetAttribute('lines-covered')
    linesValid = [int]$root.GetAttribute('lines-valid')
    branchesCovered = [int]$root.GetAttribute('branches-covered')
    branchesValid = [int]$root.GetAttribute('branches-valid')
    methodsWithHits = $coveredMethods
    methodsReported = $methods.Count
}
if ($summary.linesValid -le 0 -or $summary.branchesValid -le 0 -or $summary.methodsReported -le 0 -or
    $summary.linesCovered -le 0 -or $summary.linesCovered -gt $summary.linesValid -or
    $summary.branchesCovered -le 0 -or $summary.branchesCovered -gt $summary.branchesValid -or
    $summary.methodsWithHits -le 0 -or $summary.methodsWithHits -gt $summary.methodsReported) {
    throw 'Coverage report has missing, zero-hit or inconsistent production counters.'
}
$summary | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $ResultsDirectory 'coverage-summary.json')
$markdown = @"
## Reborn validation

| Metric | Result |
| --- | ---: |
| Executed tests | $executed / $total |
| Passed tests | $passed |
| Failed tests | $failed |
| Lines covered | $($summary.linesCovered) / $($summary.linesValid) |
| Branches covered | $($summary.branchesCovered) / $($summary.branchesValid) |
| Methods with at least one hit | $coveredMethods / $($methods.Count) |

Method totals are based on the methods emitted by Cobertura, not a claim of full application coverage.
"@
$markdown | Set-Content -Encoding utf8 (Join-Path $ResultsDirectory 'coverage-summary.md')
if ($env:GITHUB_STEP_SUMMARY) { $markdown | Add-Content -Encoding utf8 $env:GITHUB_STEP_SUMMARY }
Write-Host $markdown
