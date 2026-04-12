# OpenClaw Windows publish helper (Phase 11)
#
# Thin wrapper around `dotnet publish` that produces the self-contained
# single-file build the Install-OpenClaw.ps1 script consumes. Run from
# anywhere — the script resolves the apps/windows path from its own
# location.
#
#   ./Build-OpenClaw.ps1

[CmdletBinding()]
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Definition
$appsWindows = Split-Path -Parent $scriptRoot
$proj = Join-Path $appsWindows 'src\OpenClaw.Tray\OpenClaw.Tray.csproj'

if (-not (Test-Path $proj)) {
    throw "Could not find $proj"
}

Write-Host "Publishing OpenClaw (self-contained, single-file, win-x64)..."
& dotnet publish $proj -c $Configuration -p:PublishProfile=WinX64SelfContained
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$publishDir = Join-Path $appsWindows "src\OpenClaw.Tray\bin\$Configuration\net8.0-windows10.0.19041.0\publish"
$exe = Join-Path $publishDir 'OpenClaw.exe'
if (-not (Test-Path $exe)) {
    throw "Publish succeeded but $exe was not produced."
}

Write-Host ""
Write-Host "Publish output: $publishDir"
Write-Host "Launch:         & '$exe'"
Write-Host "Install:        $scriptRoot\Install-OpenClaw.ps1"
