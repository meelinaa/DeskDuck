<#
.SYNOPSIS
    Fails when a package, including indirect dependencies, has a known vulnerability.
.DESCRIPTION
    "dotnet list package --vulnerable" reports vulnerabilities but still exits with 0.
    Restore the solution before running this script.
#>
$ErrorActionPreference = 'Stop'
$solution = Join-Path (Split-Path $PSScriptRoot -Parent) 'DeskDuck.slnx'

$output = (dotnet list $solution package --vulnerable --include-transitive --format json) -join "`n"
if ($LASTEXITCODE -ne 0) { throw "The check itself failed:`n$output" }

$projects = @(($output | ConvertFrom-Json).projects)
if ($projects.Count -eq 0) { throw 'The check returned no projects.' }

$findings = foreach ($project in $projects) {
    foreach ($framework in $project.frameworks) {
        foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
            foreach ($vulnerability in $package.vulnerabilities) {
                '{0}: {1} {2} [{3}] {4}' -f (Split-Path $project.path -Leaf), $package.id,
                    $package.resolvedVersion, $vulnerability.severity, $vulnerability.advisoryurl
            }
        }
    }
}

if ($findings) {
    $findings | Sort-Object -Unique | ForEach-Object { Write-Host $_ }
    throw 'Vulnerable packages found.'
}

Write-Host "No known vulnerabilities in $($projects.Count) projects."
