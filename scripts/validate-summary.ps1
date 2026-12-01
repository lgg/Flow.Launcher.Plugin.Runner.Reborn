# Shared release gate, also exercised with synthetic evidence by the script tests.
function Assert-ValidatedSummary {
    param(
        [Parameter(Mandatory)]$Summary,
        [Parameter(Mandatory)]$Provenance,
        [Parameter(Mandatory)][ValidateSet('Plugin','Helper')][string]$Scope,
        [Parameter(Mandatory)][int]$MinimumExpectedTests
    )
    $assembly = if ($Scope -eq 'Helper') { 'RunnerReborn.PlacementHelper' } else { 'Flow.Launcher.Plugin.Runner.Reborn' }
    if ($MinimumExpectedTests -le 0 -or $Summary.scope -cne $Scope -or $Summary.assembly -cne $assembly -or
        $Summary.minimumExpectedTests -ne $MinimumExpectedTests -or
        $Summary.executedTests -lt $MinimumExpectedTests -or $Summary.passedTests -ne $Summary.executedTests -or
        $Summary.totalTests -ne $Summary.executedTests -or $Summary.failedTests -ne 0 -or
        [string]::IsNullOrWhiteSpace([string]$Provenance.commit) -or
        [string]::IsNullOrWhiteSpace([string]$Provenance.runId) -or
        [string]::IsNullOrWhiteSpace([string]$Provenance.runAttempt) -or
        $Summary.commit -cne $Provenance.commit -or $Summary.runId -cne $Provenance.runId -or
        $Summary.runAttempt -cne $Provenance.runAttempt -or
        $Summary.linesValid -le 0 -or $Summary.linesCovered -le 0 -or $Summary.linesCovered -gt $Summary.linesValid -or
        $Summary.branchesValid -le 0 -or $Summary.branchesCovered -le 0 -or $Summary.branchesCovered -gt $Summary.branchesValid -or
        $Summary.methodsReported -le 0 -or $Summary.methodsWithHits -le 0 -or $Summary.methodsWithHits -gt $Summary.methodsReported) {
        throw "$Scope validation is missing, incomplete, inconsistent or from a different source/run."
    }
}
