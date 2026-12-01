# Run only after owner authorizes validation. No build, external application,
# release, network request, or repository write is performed by these fixtures.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'validate-summary.ps1')
$scriptPath = Join-Path $PSScriptRoot 'summarize-coverage.ps1'
$policy = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'validation-policy.psd1')
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('reborn-report-fixtures-' + [Guid]::NewGuid().ToString('N'))
$oldSummary = $env:GITHUB_STEP_SUMMARY
$oldRunId = $env:GITHUB_RUN_ID
$oldRunAttempt = $env:GITHUB_RUN_ATTEMPT
$script:cases = 0

function Expect-Failure([scriptblock]$Operation,[string]$Expected) {
    $message = $null
    try { & $Operation } catch { $message = $_.Exception.Message }
    if ($null -eq $message -or $message -notlike "*$Expected*") {
        throw "Expected failure containing '$Expected'; got '$message'."
    }
    $script:cases++
}

function New-Reports([string]$Directory,[string]$Scope,[string]$Mode) {
    New-Item -ItemType Directory -Path $Directory -Force | Out-Null
    $count = if ($Scope -eq 'Helper') { [int]$policy.MinimumExpectedHelperTests } else { [int]$policy.MinimumExpectedTests }
    $assembly = if ($Scope -eq 'Helper') { 'RunnerReborn.PlacementHelper' } else { 'Flow.Launcher.Plugin.Runner.Reborn' }
    if ($Mode -eq 'too-few') { $count-- }
    $rowCount = if ($Mode -eq 'missing-row') { $count-1 } else { $count }
    $rows = [System.Text.StringBuilder]::new()
    for ($i=0; $i -lt $rowCount; $i++) {
        $id = if ($Mode -eq 'duplicate-row' -and $i -eq 1) { 'execution-0' } elseif ($Mode -eq 'empty-id' -and $i -eq 0) { '' } else { "execution-$i" }
        $outcome = if ($Mode -eq 'failed-row' -and $i -eq 0) { 'Failed' } else { 'Passed' }
        [void]$rows.Append("<UnitTestResult executionId=""$id"" outcome=""$outcome"" />")
    }
    $passed = if ($Mode -eq 'failed-counter') { $count-1 } else { $count }
    $failed = if ($Mode -eq 'failed-counter') { 1 } else { 0 }
    $trx = "<TestRun><Results>$rows</Results><ResultSummary><Counters total=""$count"" executed=""$count"" passed=""$passed"" failed=""$failed"" /></ResultSummary></TestRun>"
    if ($Mode -eq 'no-counters') { $trx = '<TestRun/>' }
    if ($Mode -ne 'no-trx') { Set-Content -LiteralPath (Join-Path $Directory 'fixture.trx') -Value $trx -Encoding utf8 }
    if ($Mode -eq 'multiple-trx') { Set-Content -LiteralPath (Join-Path $Directory 'duplicate.trx') -Value $trx -Encoding utf8 }
    if ($Mode -eq 'wrong-assembly') { $assembly = 'Unexpected.Test.Assembly' }
    $linesCovered = if ($Mode -eq 'zero-lines') { 0 } elseif ($Mode -eq 'impossible-lines') { 3 } elseif ($Mode -eq 'method-only') { 2 } else { 1 }
    $branchesCovered = if ($Mode -eq 'zero-branches') { 0 } elseif ($Mode -eq 'method-only') { 2 } else { 1 }
    $hits = if ($Mode -eq 'zero-methods') { 0 } else { 1 }
    $secondLineHits = if ($Mode -eq 'method-only') { 1 } else { 0 }
    $condition = if ($Mode -eq 'method-only') { '100% (2/2)' } else { '50% (1/2)' }
    $missedMethod = if ($Mode -eq 'method-only') { '<method name="Execute" signature="(int)"><lines/></method>' } else { '<method name="Execute" signature="(int)"><lines><line number="2" hits="0" /></lines></method>' }
    $emptyMethod = if ($Mode -eq 'empty-method') { '<method name="NoSource" signature="()"><lines/></method>' } else { '' }
    $coverage = @"
<coverage lines-covered="$linesCovered" lines-valid="2" branches-covered="$branchesCovered" branches-valid="2">
  <packages><package name="$assembly"><classes><class name="Fixture" filename="Fixture.cs">
    <methods><method name="Execute" signature="()"><lines><line number="1" hits="$hits" /></lines></method>$missedMethod$emptyMethod</methods>
    <lines><line number="1" hits="1" branch="true" condition-coverage="$condition" /><line number="2" hits="$secondLineHits" branch="false" /></lines>
  </class></classes></package></packages>
</coverage>
"@
    if ($Mode -eq 'no-assembly') { $coverage = $coverage -replace '<package name="[^"]+">','<package name="">' }
    if ($Mode -ne 'no-coverage') { Set-Content -LiteralPath (Join-Path $Directory 'coverage.cobertura.xml') -Value $coverage -Encoding utf8 }
    if ($Mode -in @('identical-copy','different-copy')) {
        $child = Join-Path $Directory 'copy'
        New-Item -ItemType Directory -Path $child | Out-Null
        $copy = if ($Mode -eq 'different-copy') { $coverage + '<!-- different -->' } else { $coverage }
        Set-Content -LiteralPath (Join-Path $child 'coverage.cobertura.xml') -Value $copy -Encoding utf8
    }
}

try {
    # Never append synthetic data to the real Actions summary or impersonate
    # actual validation evidence. All generated files are in the fixture root.
    $env:GITHUB_STEP_SUMMARY = $null
    $env:GITHUB_RUN_ID = 'fixture-run'
    $env:GITHUB_RUN_ATTEMPT = 'fixture-attempt'
    $failures = [ordered]@{
        'no-trx'='Expected one TRX'
        'multiple-trx'='Expected one TRX'
        'no-coverage'='No Cobertura'
        'different-copy'='Expected one distinct Cobertura'
        'no-counters'='No counters'
        'missing-row'='TRX result rows'
        'duplicate-row'='duplicate execution ID'
        'empty-id'='duplicate execution ID'
        'failed-row'='non-passing result'
        'too-few'='discovery was incomplete'
        'failed-counter'='discovery was incomplete'
        'wrong-assembly'='expected production assembly'
        'no-assembly'='expected production assembly'
        'zero-lines'='inconsistent production counters'
        'impossible-lines'='inconsistent production counters'
        'zero-branches'='inconsistent production counters'
        'zero-methods'='inconsistent production counters'
    }
    foreach ($scope in @('Plugin','Helper')) {
        foreach ($mode in @('normal','identical-copy','method-only','empty-method')) {
            $directory = Join-Path $fixtureRoot "$scope-$mode"
            New-Reports $directory $scope $mode
            & $scriptPath -ResultsDirectory $directory -Scope $scope
            $report = Get-Content -LiteralPath (Join-Path $directory 'coverage-summary.json') -Raw | ConvertFrom-Json
            $gaps = Get-Content -LiteralPath (Join-Path $directory 'coverage-gaps.json') -Raw | ConvertFrom-Json
            $minimum = if ($scope -eq 'Helper') { [int]$policy.MinimumExpectedHelperTests } else { [int]$policy.MinimumExpectedTests }
            $provenance = [pscustomobject]@{commit=$report.commit;runId='fixture-run';runAttempt='fixture-attempt'}
            Assert-ValidatedSummary $report $provenance $scope $minimum
            if ($gaps.scope -cne $scope -or $gaps.assembly -cne $report.assembly -or $gaps.classesWithGaps.Count -ne 1) {
                throw 'Expected class-level evidence was not retained.'
            }
            $gap = $gaps.classesWithGaps[0]
            $expectedMethods = if ($mode -eq 'empty-method') { 3 } else { 2 }
            if ($report.methodsReported -ne $expectedMethods -or $report.methodsWithHits -ne 1 -or
                $gap.methodsWithoutHits.Count -ne ($expectedMethods-1) -or
                $gap.methodsWithoutHits[0].name -cne 'Execute' -or
                $gap.methodsWithoutHits[0].signature -cne '(int)') { throw 'Expected uncovered overload was not retained.' }
            if ($mode -eq 'method-only') {
                if ($gap.uncoveredLines.Count -ne 0 -or $gap.incompleteBranchLines.Count -ne 0 -or
                    $gap.methodsWithoutHits[0].reportedLineCount -ne 0 -or $gap.methodsWithoutHits[0].lines.Count -ne 0) {
                    throw 'Method-only gap must not manufacture source lines or branches.'
                }
            } else {
                if ($gap.uncoveredLines[0] -ne 2 -or $gap.incompleteBranchLines[0].branchesCovered -ne 1 -or
                    $gap.incompleteBranchLines[0].branchesValid -ne 2 -or $gap.methodsWithoutHits[0].lines[0] -ne 2 -or
                    $gap.methodsWithoutHits[0].reportedLineCount -ne 1) { throw 'Expected line, branch and method evidence was not retained.' }
            }
            if ($mode -eq 'empty-method' -and ($gap.methodsWithoutHits[1].name -cne 'NoSource' -or
                $gap.methodsWithoutHits[1].reportedLineCount -ne 0 -or $gap.methodsWithoutHits[1].lines.Count -ne 0)) {
                throw 'Method with no reported lines must remain distinguishable.'
            }
            $script:cases++
            if ($mode -eq 'normal') {
                $mutations = [ordered]@{
                    scope='wrong';assembly='wrong';minimumExpectedTests=0;executedTests=0;passedTests=0;totalTests=0;failedTests=1
                    commit='wrong';runId='wrong';runAttempt='wrong';linesValid=0;linesCovered=3;branchesValid=0;branchesCovered=3;methodsReported=0;methodsWithHits=3
                }
                foreach ($field in $mutations.Keys) {
                    $copy = $report | ConvertTo-Json | ConvertFrom-Json
                    $copy.$field = $mutations[$field]
                    Expect-Failure { Assert-ValidatedSummary $copy $provenance $scope $minimum } 'validation is missing'
                }
                foreach ($field in @('minimumExpectedTests','totalTests','executedTests','passedTests','failedTests',
                    'linesCovered','linesValid','branchesCovered','branchesValid','methodsWithHits','methodsReported')) {
                    $original = $report.$field
                    foreach ($malformed in @($null, [string]$original, ([double]$original + 0.25), $true)) {
                        $copy = $report | ConvertTo-Json | ConvertFrom-Json
                        $copy.$field = $malformed
                        Expect-Failure { Assert-ValidatedSummary $copy $provenance $scope $minimum } 'validation is missing'
                    }
                }
                foreach ($field in @('commit','runId','runAttempt')) {
                    $copy = $provenance | ConvertTo-Json | ConvertFrom-Json
                    $copy.$field = ''
                    Expect-Failure { Assert-ValidatedSummary $report $copy $scope $minimum } 'validation is missing'
                }
            }
        }
        foreach ($mode in $failures.Keys) {
            $directory = Join-Path $fixtureRoot "$scope-$mode"
            New-Reports $directory $scope $mode
            # Seed all derived output files to prove failure never leaves an
            # old validated result available to packaging.
            foreach ($name in @('coverage-summary.json','coverage-gaps.json','coverage-summary.md')) {
                Set-Content -LiteralPath (Join-Path $directory $name) -Value 'stale fixture' -Encoding utf8
            }
            Expect-Failure { & $scriptPath -ResultsDirectory $directory -Scope $scope } $failures[$mode]
            foreach ($name in @('coverage-summary.json','coverage-gaps.json','coverage-summary.md')) {
                if (Test-Path -LiteralPath (Join-Path $directory $name)) { throw "Rejected evidence retained stale output: $name." }
            }
        }
        foreach ($reportKind in @('trx','coverage')) {
            $fields = if ($reportKind -eq 'trx') { @('total','executed','passed','failed') } else {
                @('lines-covered','lines-valid','branches-covered','branches-valid')
            }
            foreach ($field in $fields) {
                foreach ($badValue in @('missing','negative','fraction','overflow','text')) {
                    $directory = Join-Path $fixtureRoot "$scope-$reportKind-$field-$badValue"
                    New-Reports $directory $scope 'normal'
                    $file = Join-Path $directory $(if ($reportKind -eq 'trx') { 'fixture.trx' } else { 'coverage.cobertura.xml' })
                    [xml]$xml = Get-Content -LiteralPath $file -Raw
                    $node = if ($reportKind -eq 'trx') { $xml.SelectSingleNode('/TestRun/ResultSummary/Counters') } else { $xml.DocumentElement }
                    if ($badValue -eq 'missing') { $node.RemoveAttribute($field) }
                    else {
                        $value = switch ($badValue) {
                            'negative' { '-1' }
                            'fraction' { '1.5' }
                            'overflow' { '2147483648' }
                            'text' { 'invalid' }
                        }
                        $node.SetAttribute($field,$value)
                    }
                    $xml.Save($file)
                    Expect-Failure { & $scriptPath -ResultsDirectory $directory -Scope $scope } "Missing or invalid report counter: $field."
                    if (Test-Path -LiteralPath (Join-Path $directory 'coverage-summary.json')) { throw 'Malformed counter produced a successful summary.' }
                }
            }
        }
        # A late report-output failure must not publish the success marker.
        $directory = Join-Path $fixtureRoot "$scope-output-failure"
        New-Reports $directory $scope 'normal'
        Set-Content -LiteralPath (Join-Path $directory 'coverage-summary.json') -Value 'stale fixture' -Encoding utf8
        $env:GITHUB_STEP_SUMMARY = Join-Path $directory 'missing-parent/step-summary.md'
        try {
            $message = $null
            try { & $scriptPath -ResultsDirectory $directory -Scope $scope } catch { $message = $_.Exception.Message }
            if ($null -eq $message) { throw 'Expected late report output failure.' }
            if (Test-Path -LiteralPath (Join-Path $directory 'coverage-summary.json')) { throw 'Late failure published a validated summary.' }
            if (@(Get-ChildItem -LiteralPath $directory -Filter '.coverage-summary-*.tmp' -Force).Count -ne 0) { throw 'Temporary summary was not cleaned.' }
            $script:cases++
        } finally { $env:GITHUB_STEP_SUMMARY = $null }
    }
    Write-Host "Coverage-report and release-gate fixtures passed: $script:cases"
}
finally {
    $env:GITHUB_STEP_SUMMARY = $oldSummary
    $env:GITHUB_RUN_ID = $oldRunId
    $env:GITHUB_RUN_ATTEMPT = $oldRunAttempt
    if (Test-Path -LiteralPath $fixtureRoot) { Remove-Item -LiteralPath $fixtureRoot -Recurse -Force }
}
