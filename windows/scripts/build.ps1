# SPDX-License-Identifier: GPL-3.0-only
# Builds the Windows version with warnings as errors, as CI does.
#
# Usage: windows/scripts/build.ps1 [-Configuration Debug|Release]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Run from windows/ so that windows/global.json picks the SDK.
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet build Keyfari.slnx -c $Configuration -warnaserror
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }
}
finally {
    Pop-Location
}
