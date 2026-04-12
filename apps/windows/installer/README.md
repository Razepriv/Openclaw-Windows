# OpenClaw Windows Installer (Phase 11)

Scripts for publishing OpenClaw to a shippable self-contained build and
installing it into a user profile without admin privileges.

## Files

| File | Purpose |
|---|---|
| `Build-OpenClaw.ps1` | Runs `dotnet publish` with the `WinX64SelfContained` profile — produces a single-file exe under `src/OpenClaw.Tray/bin/Release/net8.0-windows10.0.19041.0/publish/` |
| `Install-OpenClaw.ps1` | Copies the published files to `%LOCALAPPDATA%\Programs\OpenClaw\`, creates a Start Menu shortcut, and (optionally) enables launch-at-sign-in |
| *(no `Uninstall-OpenClaw.ps1`)* | Install-OpenClaw.ps1 has a `-Uninstall` switch. Run `./Install-OpenClaw.ps1 -Uninstall` to remove the install |

## Typical end-to-end flow

```powershell
# 1. Build the publish artifact (requires .NET 8 SDK)
./apps/windows/installer/Build-OpenClaw.ps1

# 2. Install for the current user (no admin required)
./apps/windows/installer/Install-OpenClaw.ps1 -AutoStart

# 3. Launch from Start Menu -> "OpenClaw", or it will auto-start on next sign-in
```

## Uninstall

```powershell
./apps/windows/installer/Install-OpenClaw.ps1 -Uninstall
```

Removes `%LOCALAPPDATA%\Programs\OpenClaw\`, the Start Menu shortcut,
and the HKCU Run entry. Preserves `%USERPROFILE%\.openclaw\openclaw.json`
so user config survives a reinstall.

## What the installer does (and doesn't) do

- **Does:** copy files, create a Start Menu shortcut, write the HKCU Run
  entry (only when `-AutoStart` is passed), stop a running instance
  before overwriting files.
- **Does not:** modify HKLM, install any service, run code as admin,
  register custom URL protocols, or touch the user config directory.

Because every action is scoped to the current user, no UAC prompt is
required and the install is fully reversible.

## Runtime dependencies

The self-contained build embeds the .NET 8 runtime, so users do **not**
need to install the .NET 8 Desktop Runtime separately. The tray still
requires:

- Windows 10 1809 (build 17763) or later — same floor the .NET 8 target
  framework requires.
- WebView2 Runtime for the WebChat/Canvas windows. Windows 11 ships
  this; Windows 10 users may need to install it once from
  <https://developer.microsoft.com/microsoft-edge/webview2/>.
- *(Optional)* Python 3.9+ with `openwakeword` for Voice Wake users.
- *(Optional)* OpenSSH client (built in on Windows 10 1809+) for SSH
  tunnel profiles.

## Phase 11 acceptance

- `./Build-OpenClaw.ps1` produces a `publish/OpenClaw.exe` with zero
  warnings in the `dotnet publish` output.
- `./Install-OpenClaw.ps1` copies the publish tree into
  `%LOCALAPPDATA%\Programs\OpenClaw\` and creates a shortcut that
  launches the tray icon.
- `./Install-OpenClaw.ps1 -AutoStart` writes the HKCU Run entry.
- `./Install-OpenClaw.ps1 -Uninstall` removes files, shortcut, and
  Run entry and leaves user config untouched.
