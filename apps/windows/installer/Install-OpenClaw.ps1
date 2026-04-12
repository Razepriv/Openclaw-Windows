# OpenClaw Windows installer (Phase 11)
#
# Copies the self-contained single-file publish output into
# %LOCALAPPDATA%\Programs\OpenClaw\, creates a Start Menu shortcut, and
# optionally registers the tray app to launch at sign-in.
#
# Usage (from an unprivileged PowerShell prompt, no admin required):
#
#   ./Install-OpenClaw.ps1                # install from the default publish path
#   ./Install-OpenClaw.ps1 -Source <dir>  # install from a custom source directory
#   ./Install-OpenClaw.ps1 -AutoStart     # also enable launch-at-sign-in
#   ./Install-OpenClaw.ps1 -Uninstall     # remove a previous install
#
# The installer writes only to HKCU and %LOCALAPPDATA% so it does not
# require administrator privileges.

[CmdletBinding()]
param(
    [string]$Source = "",
    [string]$InstallRoot = "",
    [switch]$AutoStart,
    [switch]$Uninstall,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

function Get-DefaultSource {
    $scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Definition
    $appsWindows = Split-Path -Parent $scriptRoot
    $publishDir = Join-Path $appsWindows 'src\OpenClaw.Tray\bin\Release\net8.0-windows10.0.19041.0\publish'
    return $publishDir
}

function Get-DefaultInstallRoot {
    return Join-Path $env:LOCALAPPDATA 'Programs\OpenClaw'
}

function Get-StartMenuShortcutPath {
    $startMenu = [Environment]::GetFolderPath('Programs')
    return Join-Path $startMenu 'OpenClaw.lnk'
}

function New-StartMenuShortcut {
    param([string]$Target, [string]$ShortcutPath)
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($ShortcutPath)
    $shortcut.TargetPath = $Target
    $shortcut.WorkingDirectory = Split-Path -Parent $Target
    $shortcut.IconLocation = $Target
    $shortcut.Description = 'OpenClaw personal AI assistant'
    $shortcut.Save()
}

function Set-AutoStartEntry {
    param([bool]$Enabled, [string]$TargetExe)
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if ($Enabled) {
        if (-not (Test-Path $runKey)) {
            New-Item -Path $runKey -Force | Out-Null
        }
        Set-ItemProperty -Path $runKey -Name 'OpenClaw' -Value "`"$TargetExe`""
    } else {
        if (Test-Path $runKey) {
            Remove-ItemProperty -Path $runKey -Name 'OpenClaw' -ErrorAction SilentlyContinue
        }
    }
}

function Stop-RunningInstance {
    try {
        $procs = Get-Process -Name 'OpenClaw' -ErrorAction SilentlyContinue
        if ($procs) {
            Write-Host 'Stopping running OpenClaw tray...'
            $procs | Stop-Process -Force -ErrorAction SilentlyContinue
            Start-Sleep -Seconds 1
        }
    } catch {
        Write-Warning "Could not stop running OpenClaw: $_"
    }
}

function Invoke-Install {
    $resolvedSource = if ($Source) { $Source } else { Get-DefaultSource }
    $resolvedInstall = if ($InstallRoot) { $InstallRoot } else { Get-DefaultInstallRoot }

    if (-not (Test-Path $resolvedSource)) {
        throw "Source directory not found: $resolvedSource`nRun 'dotnet publish ... -p:PublishProfile=WinX64SelfContained' first, or pass -Source."
    }
    $exeInSource = Get-ChildItem $resolvedSource -Filter 'OpenClaw.exe' -File -ErrorAction SilentlyContinue
    if (-not $exeInSource) {
        throw "OpenClaw.exe not found in $resolvedSource. Did the publish step succeed?"
    }

    Stop-RunningInstance

    if (-not (Test-Path $resolvedInstall)) {
        New-Item -ItemType Directory -Path $resolvedInstall -Force | Out-Null
    } elseif ($Force) {
        Write-Host "Cleaning existing install directory..."
        Get-ChildItem $resolvedInstall -Recurse -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    }

    Write-Host "Copying files to $resolvedInstall..."
    Copy-Item -Path (Join-Path $resolvedSource '*') -Destination $resolvedInstall -Recurse -Force

    $targetExe = Join-Path $resolvedInstall 'OpenClaw.exe'
    if (-not (Test-Path $targetExe)) {
        throw "Install failed: $targetExe was not created."
    }

    Write-Host "Creating Start Menu shortcut..."
    $shortcut = Get-StartMenuShortcutPath
    New-StartMenuShortcut -Target $targetExe -ShortcutPath $shortcut

    if ($AutoStart) {
        Write-Host "Enabling launch-at-sign-in..."
        Set-AutoStartEntry -Enabled $true -TargetExe $targetExe
    }

    Write-Host ""
    Write-Host "OpenClaw installed to $resolvedInstall"
    Write-Host "Shortcut:   $shortcut"
    if ($AutoStart) {
        Write-Host "Auto-start: enabled (HKCU Run)"
    }
    Write-Host ""
    Write-Host "Launch now with: & '$targetExe'"
}

function Invoke-Uninstall {
    $resolvedInstall = if ($InstallRoot) { $InstallRoot } else { Get-DefaultInstallRoot }
    Stop-RunningInstance

    if (Test-Path $resolvedInstall) {
        Write-Host "Removing $resolvedInstall..."
        Remove-Item -Path $resolvedInstall -Recurse -Force -ErrorAction SilentlyContinue
    } else {
        Write-Host "No install found at $resolvedInstall"
    }

    $shortcut = Get-StartMenuShortcutPath
    if (Test-Path $shortcut) {
        Remove-Item $shortcut -Force -ErrorAction SilentlyContinue
    }

    Set-AutoStartEntry -Enabled $false -TargetExe ''

    Write-Host "OpenClaw removed. Config at %USERPROFILE%\.openclaw is preserved."
}

if ($Uninstall) {
    Invoke-Uninstall
} else {
    Invoke-Install
}
