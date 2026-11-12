# MinePortal Windows installer

Produces a classic **Setup.exe** via [Inno Setup 6](https://jrsoftware.org/isinfo.php) (not WiX).

## Build locally

1. Install [Inno Setup](https://jrsoftware.org/isinfo.php) 6+ (includes `ISCC.exe`).
2. From the repo root:

```powershell
$version = "0.1.1"
dotnet publish MinePortal\MinePortal.csproj `
  -c Release -r win-x64 --self-contained true `
  -o artifacts\publish\win-x64 `
  -p:Version=$version -p:InformationalVersion=$version -warnaserror

$iscc = @(
  "${env:ProgramFiles}\Inno Setup 7\ISCC.exe",
  "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
  "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

& $iscc "/DAppVersion=$version" installer\MinePortal.iss
```

Output: `artifacts\MinePortal-<version>-win-x64-Setup.exe`

## What the installer does

- Installs the self-contained win-x64 build under `Program Files\MinePortal`
- Creates a Start Menu shortcut (optional Desktop shortcut)
- Supports upgrade/uninstall through Apps & features
- Leaves user data in `%AppData%\MinePortal` (unchanged on uninstall)
