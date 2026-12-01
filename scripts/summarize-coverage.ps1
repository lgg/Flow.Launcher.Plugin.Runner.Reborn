param([string]$ResultsDirectory = 'TestResults', [ValidateSet('Plugin','Helper')][string]$Scope = 'Plugin')
$ErrorActionPreference = 'Stop'
# A previous successful summary is never evidence for this invocation.
# Publish the validated summary only after all derived reports are complete.
$summaryPath = Join-Path $ResultsDirectory 'coverage-summary.json'
foreach ($name in @('coverage-summary.json','coverage-gaps.json','coverage-summary.md')) {
    $old = Join-Path $ResultsDirectory $name
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force -ErrorAction Stop }
}

function Read-ReportCounter([System.Xml.XmlElement]$Element,[string]$Name) {
    $raw = $Element.GetAttribute($Name)
    $value = 0
    if ($raw -cnotmatch '^[0-9]+ = Split-Path -Parent $PSScriptRoot
$policy = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'validation-policy.psd1')
$MinimumExpectedTests = if ($Scope -eq 'Helper') { [int]$policy.MinimumExpectedHelperTests } else { [int]$policy.MinimumExpectedTests }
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
    $c = $trx.SelectSingleNode("/*[local-name()='TestRun']/*[local-name()='ResultSummary']/*[local-name()='Counters']")
    if (!$c) { throw "No counters in $($file.Name)." }
    $rows = @($trx.SelectNodes("/*[local-name()='TestRun']/*[local-name()='Results']/*[local-name()='UnitTestResult']"))
    $ids = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $reportedTotal = Read-ReportCounter $c 'total'
    $reportedExecuted = Read-ReportCounter $c 'executed'
    $reportedPassed = Read-ReportCounter $c 'passed'
    $reportedFailed = Read-ReportCounter $c 'failed'
    if ($rows.Count -ne $reportedTotal) { throw 'TRX result rows do not match test counters.' }
    foreach ($row in $rows) {
        $id = $row.GetAttribute('executionId')
        if ([string]::IsNullOrWhiteSpace($id) -or !$ids.Add($id) -or $row.GetAttribute('outcome') -cne 'Passed') {
            throw 'TRX contains a missing or duplicate execution ID or a non-passing result.'
        }
    }
    $total += $reportedTotal
    $executed += $reportedExecuted
    $passed += $reportedPassed
    $failed += $reportedFailed
}
if ($executed -lt $MinimumExpectedTests -or $passed -ne $executed -or $executed -ne $total -or $failed -ne 0) { throw "Tests did not complete successfully or discovery was incomplete: $executed executed, minimum $MinimumExpectedTests." }

[xml]$report = Get-Content -LiteralPath $coverageFiles[0].FullName -Raw
$root = $report.DocumentElement
$expectedModule = if ($Scope -eq 'Helper') { 'RunnerReborn.PlacementHelper' } else { 'Flow.Launcher.Plugin.Runner.Reborn' }
$modules = @($report.SelectNodes("/*[local-name()='coverage']/*[local-name()='packages']/*[local-name()='package']"))
if ($modules.Count -ne 1 -or $modules[0].GetAttribute('name') -cne $expectedModule) {
    throw "Cobertura report does not contain exactly the expected production assembly: $expectedModule."
}
$methods = @($report.SelectNodes("//*[local-name()='method']"))
$coveredMethods = @($methods | Where-Object { @($_.SelectNodes(".//*[local-name()='line']") | Where-Object { [int]$_.hits -gt 0 }).Count -gt 0 }).Count
$summary = [ordered]@{
    scope = $Scope
    assembly = $expectedModule
    commit = $head
    runId = $env:GITHUB_RUN_ID
    runAttempt = $env:GITHUB_RUN_ATTEMPT
    minimumExpectedTests = $MinimumExpectedTests
    totalTests = $total
    executedTests = $executed
    passedTests = $passed
    failedTests = $failed
    linesCovered = (Read-ReportCounter $root 'lines-covered')
    linesValid = (Read-ReportCounter $root 'lines-valid')
    branchesCovered = (Read-ReportCounter $root 'branches-covered')
    branchesValid = (Read-ReportCounter $root 'branches-valid')
    methodsWithHits = $coveredMethods
    methodsReported = $methods.Count
}
if ($summary.linesValid -le 0 -or $summary.branchesValid -le 0 -or $summary.methodsReported -le 0 -or
    $summary.linesCovered -le 0 -or $summary.linesCovered -gt $summary.linesValid -or
    $summary.branchesCovered -le 0 -or $summary.branchesCovered -gt $summary.branchesValid -or
    $summary.methodsWithHits -le 0 -or $summary.methodsWithHits -gt $summary.methodsReported) {
    throw 'Coverage report has missing, zero-hit or inconsistent production counters.'
}

# Keep the raw class-level lines separate from method-level copies. A source
# line can belong to more than one emitted class (e.g. generated state
# machines); do not merge counters or infer aggregate percentages here.
$classes = @($report.SelectNodes("//*[local-name()='class']"))
$gapClasses = @(foreach ($class in $classes) {
    $lines = @($class.SelectNodes("./*[local-name()='lines']/*[local-name()='line']"))
    $uncovered = @($lines | Where-Object { [int]$_.GetAttribute('hits') -eq 0 } |
        ForEach-Object { [int]$_.GetAttribute('number') } | Sort-Object -Unique)
    $branchGaps = @(foreach ($line in $lines) {
        if ($line.GetAttribute('branch') -ne 'true') { continue }
        $condition = $line.GetAttribute('condition-coverage')
        # Preserve the original collector evidence even if it does not
        # supply a recognized numerator/denominator.
        if ($condition -match '\((\d+)/(\d+)\)') {
            $covered = [int]$Matches[1]
            $valid = [int]$Matches[2]
            if ($valid -gt 0 -and $covered -eq $valid) { continue }
        } else {
            $covered = $null
            $valid = $null
        }
        [ordered]@{
            line = [int]$line.GetAttribute('number')
            conditionCoverage = $condition
            branchesCovered = $covered
            branchesValid = $valid
        }
    })
    $methodGaps = @(foreach ($method in $class.SelectNodes("./*[local-name()='methods']/*[local-name()='method']")) {
        $methodLines = @($method.SelectNodes("./*[local-name()='lines']/*[local-name()='line']"))
        if (@($methodLines | Where-Object { [int]$_.GetAttribute('hits') -gt 0 }).Count -gt 0) { continue }
        [ordered]@{
            name = $method.GetAttribute('name')
            signature = $method.GetAttribute('signature')
            reportedLineCount = $methodLines.Count
            lines = @($methodLines | ForEach-Object { [int]$_.GetAttribute('number') } | Sort-Object -Unique)
        }
    })
    if ($uncovered.Count -gt 0 -or $branchGaps.Count -gt 0 -or $methodGaps.Count -gt 0 -or $lines.Count -eq 0) {
        [ordered]@{
            file = $class.GetAttribute('filename')
            class = $class.GetAttribute('name')
            reportedLineCount = $lines.Count
            uncoveredLines = $uncovered
            incompleteBranchLines = $branchGaps
            methodsWithoutHits = $methodGaps
        }
    }
})
$gaps = [ordered]@{
    scope = $Scope
    assembly = $expectedModule
    commit = $head
    runId = $env:GITHUB_RUN_ID
    runAttempt = $env:GITHUB_RUN_ATTEMPT
    note = 'Class-level collector evidence; source lines can occur in multiple classes. Methods without reported hits may have no reported source lines. Use coverage-summary.json for aggregate counters.'
    classesWithGaps = @($gapClasses | Sort-Object { $_.file }, { $_.class })
}
$gaps | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 -LiteralPath (Join-Path $ResultsDirectory 'coverage-gaps.json')

$markdown = @"
## Reborn validation — $Scope

| Metric | Result |
| --- | ---: |
| Executed tests | $executed / $total |
| Passed tests | $passed |
| Failed tests | $failed |
| Lines covered | $($summary.linesCovered) / $($summary.linesValid) |
| Branches covered | $($summary.branchesCovered) / $($summary.branchesValid) |
| Methods with at least one hit | $coveredMethods / $($methods.Count) |

Method totals are based on the methods emitted by Cobertura, not a claim of full application coverage.
The coverage-gaps.json artifact lists uncovered class-level source lines, incomplete branch evidence, and emitted methods without reported hits (including signature and available source lines).
"@
$markdown | Set-Content -Encoding utf8 -LiteralPath (Join-Path $ResultsDirectory 'coverage-summary.md')
$tempSummary = Join-Path $ResultsDirectory ('.coverage-summary-' + [Guid]::NewGuid().ToString('N') + '.tmp')
try {
    if ($env:GITHUB_STEP_SUMMARY) { $markdown | Add-Content -Encoding utf8 -LiteralPath $env:GITHUB_STEP_SUMMARY }
    Write-Host $markdown
    $summary | ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath $tempSummary
    Move-Item -LiteralPath $tempSummary -Destination $summaryPath
} finally {
    if (Test-Path -LiteralPath $tempSummary) { Remove-Item -LiteralPath $tempSummary -Force }
}
 -or
        ![int]::TryParse($raw,[System.Globalization.NumberStyles]::None,
            [System.Globalization.CultureInfo]::InvariantCulture,[ref]$value)) {
        throw "Missing or invalid report counter: $Name."
    }
    return $value
}

$rootDirectory = Split-Path -Parent $PSScriptRoot
$policy = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'validation-policy.psd1')
$MinimumExpectedTests = if ($Scope -eq 'Helper') { [int]$policy.MinimumExpectedHelperTests } else { [int]$policy.MinimumExpectedTests }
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
    $c = $trx.SelectSingleNode("/*[local-name()='TestRun']/*[local-name()='ResultSummary']/*[local-name()='Counters']")
    if (!$c) { throw "No counters in $($file.Name)." }
    $rows = @($trx.SelectNodes("/*[local-name()='TestRun']/*[local-name()='Results']/*[local-name()='UnitTestResult']"))
    $ids = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    if ($rows.Count -ne [int]$c.total) { throw 'TRX result rows do not match test counters.' }
    foreach ($row in $rows) {
        $id = $row.GetAttribute('executionId')
        if ([string]::IsNullOrWhiteSpace($id) -or !$ids.Add($id) -or $row.GetAttribute('outcome') -cne 'Passed') {
            throw 'TRX contains a missing or duplicate execution ID or a non-passing result.'
        }
    }
    $total += [int]$c.total
    $executed += [int]$c.executed
    $passed += [int]$c.passed
    $failed += [int]$c.failed
}
if ($executed -lt $MinimumExpectedTests -or $passed -ne $executed -or $executed -ne $total -or $failed -ne 0) { throw "Tests did not complete successfully or discovery was incomplete: $executed executed, minimum $MinimumExpectedTests." }

[xml]$report = Get-Content -LiteralPath $coverageFiles[0].FullName -Raw
$root = $report.DocumentElement
$expectedModule = if ($Scope -eq 'Helper') { 'RunnerReborn.PlacementHelper' } else { 'Flow.Launcher.Plugin.Runner.Reborn' }
$modules = @($report.SelectNodes("/*[local-name()='coverage']/*[local-name()='packages']/*[local-name()='package']"))
if ($modules.Count -ne 1 -or $modules[0].GetAttribute('name') -cne $expectedModule) {
    throw "Cobertura report does not contain exactly the expected production assembly: $expectedModule."
}
$methods = @($report.SelectNodes("//*[local-name()='method']"))
$coveredMethods = @($methods | Where-Object { @($_.SelectNodes(".//*[local-name()='line']") | Where-Object { [int]$_.hits -gt 0 }).Count -gt 0 }).Count
$summary = [ordered]@{
    scope = $Scope
    assembly = $expectedModule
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

# Keep the raw class-level lines separate from method-level copies. A source
# line can belong to more than one emitted class (e.g. generated state
# machines); do not merge counters or infer aggregate percentages here.
$classes = @($report.SelectNodes("//*[local-name()='class']"))
$gapClasses = @(foreach ($class in $classes) {
    $lines = @($class.SelectNodes("./*[local-name()='lines']/*[local-name()='line']"))
    $uncovered = @($lines | Where-Object { [int]$_.GetAttribute('hits') -eq 0 } |
        ForEach-Object { [int]$_.GetAttribute('number') } | Sort-Object -Unique)
    $branchGaps = @(foreach ($line in $lines) {
        if ($line.GetAttribute('branch') -ne 'true') { continue }
        $condition = $line.GetAttribute('condition-coverage')
        # Preserve the original collector evidence even if it does not
        # supply a recognized numerator/denominator.
        if ($condition -match '\((\d+)/(\d+)\)') {
            $covered = [int]$Matches[1]
            $valid = [int]$Matches[2]
            if ($valid -gt 0 -and $covered -eq $valid) { continue }
        } else {
            $covered = $null
            $valid = $null
        }
        [ordered]@{
            line = [int]$line.GetAttribute('number')
            conditionCoverage = $condition
            branchesCovered = $covered
            branchesValid = $valid
        }
    })
    $methodGaps = @(foreach ($method in $class.SelectNodes("./*[local-name()='methods']/*[local-name()='method']")) {
        $methodLines = @($method.SelectNodes("./*[local-name()='lines']/*[local-name()='line']"))
        if (@($methodLines | Where-Object { [int]$_.GetAttribute('hits') -gt 0 }).Count -gt 0) { continue }
        [ordered]@{
            name = $method.GetAttribute('name')
            signature = $method.GetAttribute('signature')
            reportedLineCount = $methodLines.Count
            lines = @($methodLines | ForEach-Object { [int]$_.GetAttribute('number') } | Sort-Object -Unique)
        }
    })
    if ($uncovered.Count -gt 0 -or $branchGaps.Count -gt 0 -or $methodGaps.Count -gt 0 -or $lines.Count -eq 0) {
        [ordered]@{
            file = $class.GetAttribute('filename')
            class = $class.GetAttribute('name')
            reportedLineCount = $lines.Count
            uncoveredLines = $uncovered
            incompleteBranchLines = $branchGaps
            methodsWithoutHits = $methodGaps
        }
    }
})
$gaps = [ordered]@{
    scope = $Scope
    assembly = $expectedModule
    commit = $head
    runId = $env:GITHUB_RUN_ID
    runAttempt = $env:GITHUB_RUN_ATTEMPT
    note = 'Class-level collector evidence; source lines can occur in multiple classes. Methods without reported hits may have no reported source lines. Use coverage-summary.json for aggregate counters.'
    classesWithGaps = @($gapClasses | Sort-Object { $_.file }, { $_.class })
}
$gaps | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 (Join-Path $ResultsDirectory 'coverage-gaps.json')

$markdown = @"
## Reborn validation — $Scope

| Metric | Result |
| --- | ---: |
| Executed tests | $executed / $total |
| Passed tests | $passed |
| Failed tests | $failed |
| Lines covered | $($summary.linesCovered) / $($summary.linesValid) |
| Branches covered | $($summary.branchesCovered) / $($summary.branchesValid) |
| Methods with at least one hit | $coveredMethods / $($methods.Count) |

Method totals are based on the methods emitted by Cobertura, not a claim of full application coverage.
The coverage-gaps.json artifact lists uncovered class-level source lines, incomplete branch evidence, and emitted methods without reported hits (including signature and available source lines).
"@
$markdown | Set-Content -Encoding utf8 (Join-Path $ResultsDirectory 'coverage-summary.md')
if ($env:GITHUB_STEP_SUMMARY) { $markdown | Add-Content -Encoding utf8 $env:GITHUB_STEP_SUMMARY }
Write-Host $markdown
