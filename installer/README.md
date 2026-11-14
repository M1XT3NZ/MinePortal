# MinePortal Windows installer

Produces a classic **Setup.exe** via [Inno Setup 6+](https://jrsoftware.org/isinfo.php) (not WiX).

The published app is **framework-dependent** with loose DLLs (not single-file): it does not bundle the .NET runtime. Target PCs need the [.NET 9 Runtime (x64)](https://aka.ms/dotnet/9.0/dotnet-runtime-win-x64.exe) or any newer major (the app uses `RollForward=LatestMajor`). Setup checks for it and can open the download page.

The in-app update zip (`scripts/publish-update-package.ps1`) uses the same layout; all builds share `MinePortal/Properties/PublishProfiles/FrameworkDependent.pubxml`. Upgrading from the self-contained 0.1.1 via self-update requires installing .NET afterwards if the PC has none.

## Build locally

1. Install [Inno Setup](https://jrsoftware.org/isinfo.php) 6+ (includes `ISCC.exe`).
2. From the repo root, run **one** command — it always publishes a fresh Release build first:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
# or pin a version:
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1 -Version 0.1.1
```

Output: `artifacts\MinePortal-<version>-win-x64-Setup.exe`

Compiling `installer\MinePortal.iss` with `ISCC.exe` directly also clears `artifacts\publish\win-x64` and publishes Release unless you pass `/DSkipPublish=1`. Pass `-Sign` to `build-installer.ps1` to Authenticode-sign the exe before packaging. Prefer `build-installer.ps1` so version resolution and ISCC discovery stay consistent.

## What the installer does

- Installs a compact win-x64 build under `Program Files\MinePortal` (`MinePortal.exe` plus its DLLs)
- Creates a Start Menu shortcut (optional Desktop shortcut)
- Requires the .NET 9+ runtime on the machine (checked at setup start)
- Supports upgrade/uninstall through Apps & features
- Leaves user data in `%AppData%\MinePortal` (unchanged on uninstall)
