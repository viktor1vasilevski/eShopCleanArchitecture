# Code coverage report (Phase 31): runs the tests with coverage and opens the report in the browser.
#
#   .\scripts\coverage.ps1              all five test projects (Docker Desktop must run)
#   .\scripts\coverage.ps1 -UnitOnly    only the fast ones (Architecture, Domain, Application) - no Docker
#
# The report shows which lines of the shop no test runs. It does not show whether a test checks anything.
# Settings (what is measured, what is left out): coverage.runsettings. Explained in docs/testing.md, "Coverage".
param([switch]$UnitOnly)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$report = Join-Path $root 'coverage-report'
$raw = Join-Path $report 'raw'

Push-Location $root
try {
    # A fresh report each time: old raw files would be merged into the new one.
    if (Test-Path $report) { Remove-Item $report -Recurse -Force }

    $projects = @('ArchitectureTests', 'Domain.Tests', 'Application.Tests')
    if (-not $UnitOnly) { $projects += @('IntegrationTests', 'E2ETests') }

    foreach ($project in $projects) {
        dotnet test "tests/eShopMonolith.$project" --settings coverage.runsettings --collect 'XPlat Code Coverage' --results-directory $raw
        if ($LASTEXITCODE -ne 0) { throw "The tests of $project failed: no report." }
    }

    dotnet tool restore
    # One report from all the projects' files: a line counts as covered if any test level ran it.
    # -filefilters: the logging source generator's output (obj/) slips past coverlet's file exclusion; drop it here.
    dotnet reportgenerator "-reports:$raw/**/coverage.cobertura.xml" "-targetdir:$report" '-reporttypes:Html;TextSummary' '-filefilters:-*\obj\*;-*/obj/*'
    if ($LASTEXITCODE -ne 0) { throw 'ReportGenerator failed.' }

    Get-Content (Join-Path $report 'Summary.txt') -TotalCount 25
    Start-Process (Join-Path $report 'index.html')
}
finally {
    Pop-Location
}
