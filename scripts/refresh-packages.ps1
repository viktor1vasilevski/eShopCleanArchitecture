# Refreshes every packages.lock.json after a version changed in Directory.Packages.props, by hand or by Dependabot.
#
#   .\scripts\refresh-packages.ps1
#
# The script grant-sql-access.cs has a lock file of its own, which the restore of the solution does not touch.
# When to run it: docs/ways-of-working.md, "Package updates".
$ErrorActionPreference = 'Stop'

Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    foreach ($target in 'eShopMonolith.slnx', 'scripts/grant-sql-access.cs') {
        dotnet restore $target --force-evaluate
        if ($LASTEXITCODE -ne 0) { throw "The restore of $target failed." }
    }

    $changed = @(git status --short -- '*packages.lock.json')
    if ($LASTEXITCODE -ne 0) { throw 'git status failed.' }
    if ($changed.Count -eq 0) {
        Write-Host 'The lock files were already up to date.'
    }
    else {
        Write-Host 'Lock files to commit, together with Directory.Packages.props:'
        $changed | ForEach-Object { Write-Host $_ }
    }
}
finally {
    Pop-Location
}
