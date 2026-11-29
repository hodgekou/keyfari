# SPDX-License-Identifier: GPL-3.0-only
# Runs the unit tests and checks the formatting, as CI does.
#
# Usage: windows/scripts/test.ps1 [-Fix]
#   -Fix  applies the formatting instead of only checking it.
param(
    [switch]$Fix
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Run from windows/ so that windows/global.json picks the SDK and the test runner
# (Microsoft.Testing.Platform, which takes the project with --project).
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet test --project tests/Keyfari.Core.Tests
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE" }

    if ($Fix) {
        dotnet format Keyfari.slnx
    }
    else {
        dotnet format Keyfari.slnx --verify-no-changes
    }
    if ($LASTEXITCODE -ne 0) { throw "dotnet format found changes to make; run with -Fix to apply them" }
}
finally {
    Pop-Location
}
