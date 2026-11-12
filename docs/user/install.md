# Install MinePortal

## Windows (recommended)

1. Open the [latest GitHub Release](https://github.com/M1XT3NZ/MinePortal/releases/latest).
2. Download **`MinePortal-<version>-win-x64-Setup.exe`** and run it.
3. Follow the wizard (installs under `Program Files\MinePortal`, Start Menu shortcut, optional Desktop shortcut).
4. Launch MinePortal from the Start Menu.

The launcher stores data under `%AppData%\MinePortal` unless you set `MINEPORTAL_DATA_DIR`. Uninstalling removes the program files but keeps your library/settings in AppData.

### Portable zip (optional)

If you prefer not to use the installer, download `MinePortal-<version>-win-x64.zip`, extract it, and run `MinePortal.exe`. Self-update still uses this zip format.

## Build from source

Requires [.NET 9 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/M1XT3NZ/MinePortal.git
cd MinePortal
dotnet build MinePortal.sln -warnaserror
dotnet run --project MinePortal/MinePortal.csproj
```

Close a running `MinePortal.exe` if build outputs are locked.

Maintainers: building the Setup.exe locally is documented in [installer/README.md](../../installer/README.md) (Inno Setup 6).

## Linux and macOS

MinePortal targets Windows first for packaged releases. You can build and run from source on Linux or macOS with the .NET 9 SDK; see [Build from source](#build-from-source). Multi-RID publish scripts live under `scripts/publish-multi-rid.ps1` for maintainers.

## CurseForge

End users do **not** need a CurseForge API key. Discover, install, update, and repair use MinePortal’s bundled application key automatically.
