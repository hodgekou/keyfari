# SPDX-License-Identifier: GPL-3.0-only
# Publishes a self-contained build and packs it with Velopack, like the release workflow but
# without signing or publishing. The installer lands in build/windows/releases.
#
# Usage: windows/scripts/package.ps1 [-Runtime win-x64|win-arm64]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$windows = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$build = [IO.Path]::GetFullPath([IO.Path]::Combine($windows, '..', 'build', 'windows'))
$publish = Join-Path $build "publish\$Runtime"
$releases = Join-Path $build 'releases'
$tools = Join-Path $build 'tools'

# The project's version, and the Velopack CLI version that matches the library the app uses.
$versionNode = ([xml](Get-Content (Join-Path $windows 'Directory.Build.props'))).SelectSingleNode('/Project/PropertyGroup/Version')
$velopackNode = ([xml](Get-Content (Join-Path $windows 'Directory.Packages.props'))).SelectSingleNode("//PackageVersion[@Include='Velopack']")
if ($null -eq $versionNode -or $null -eq $velopackNode) { throw 'Could not read the version or the Velopack version' }
$version = $versionNode.InnerText
$vpkVersion = $velopackNode.GetAttribute('Version')

Push-Location $windows
try {
    dotnet publish src/Keyfari.App/Keyfari.App.csproj -c Release -r $Runtime --self-contained -o $publish
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

    $vpk = Join-Path $tools 'vpk.exe'
    if (-not (Test-Path $vpk)) {
        dotnet tool install vpk --version $vpkVersion --tool-path $tools
        if ($LASTEXITCODE -ne 0) { throw "Installing vpk $vpkVersion failed" }
    }

    & $vpk pack --packId Keyfari --packVersion $version --packTitle Keyfari `
        --packAuthors 'Keyfari contributors' --packDir $publish --mainExe Keyfari.exe `
        --icon (Join-Path $windows 'src\Keyfari.App\Assets\Keyfari.ico') `
        --runtime $Runtime --channel $Runtime --outputDir $releases
    if ($LASTEXITCODE -ne 0) { throw "vpk pack failed with exit code $LASTEXITCODE" }
    Write-Host "Packed Keyfari $version for $Runtime into $releases"
}
finally {
    Pop-Location
}
