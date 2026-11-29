<#
.SYNOPSIS
    Runs all tests, creates a coverage report and fails when the coverage is too low.
.DESCRIPTION
    Works with Windows PowerShell 5.1 and PowerShell 7, locally and in CI.
    The report is written to artifacts/coverage/index.html.
    The WinUI project is not included, because it cannot run without a desktop.
.EXAMPLE
    ./eng/Test-Coverage.ps1
#>
param(
    [string]$Configuration = 'Release',
    [int]$MinimumLineCoverage = 90,
    [int]$MinimumBranchCoverage = 85
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$results = Join-Path $root 'artifacts/test-results'
$report = Join-Path $root 'artifacts/coverage'

function Assert-Success([string]$Step) {
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit code $LASTEXITCODE)." }
}

Push-Location $root
try {
    # Old results would be mixed into the new report.
    foreach ($folder in $results, $report) {
        if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    }

    $projects = Get-ChildItem (Join-Path $root 'tests') -Recurse -Filter '*Tests.csproj'
    foreach ($project in $projects) {
        dotnet test $project.FullName --configuration $Configuration --nologo `
            --blame-hang-timeout 2m `
            --collect 'XPlat Code Coverage' `
            --settings (Join-Path $PSScriptRoot 'coverage.runsettings') `
            --results-directory (Join-Path $results $project.BaseName)
        Assert-Success $project.BaseName
    }

    dotnet tool restore
    Assert-Success 'Restoring the tools'

    dotnet tool run reportgenerator `
        "-reports:$results/**/coverage.cobertura.xml" `
        "-targetdir:$report" `
        '-reporttypes:Html;JsonSummary;MarkdownSummaryGithub' `
        '-verbosity:Warning'
    Assert-Success 'Creating the report'

    $summary = (Get-Content (Join-Path $report 'Summary.json') -Raw | ConvertFrom-Json).summary
    Write-Host "Line coverage:   $($summary.linecoverage) % (minimum $MinimumLineCoverage %)"
    Write-Host "Branch coverage: $($summary.branchcoverage) % (minimum $MinimumBranchCoverage %)"

    if ($summary.linecoverage -lt $MinimumLineCoverage -or
        $summary.branchcoverage -lt $MinimumBranchCoverage) {
        throw 'The test coverage is too low.'
    }
}
finally {
    Pop-Location
}
