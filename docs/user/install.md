# Install MinePortal

## Windows (recommended)

1. Install the [.NET 9 Runtime (x64)](https://aka.ms/dotnet/9.0/dotnet-runtime-win-x64.exe) (or newer) if you do not already have it.
2. Open the [latest GitHub Release](https://github.com/M1XT3NZ/MinePortal/releases/latest).
3. Download **`MinePortal-<version>-win-x64-Setup.exe`** and run it.
4. Follow the wizard (installs under `Program Files\MinePortal`, Start Menu shortcut, optional Desktop shortcut).
5. Launch MinePortal from the Start Menu.

The Setup wizard detects a missing .NET runtime and can open the download page. The launcher stores data under `%AppData%\MinePortal` unless you set `MINEPORTAL_DATA_DIR`. Uninstalling removes the program files but keeps your library/settings in AppData.

### Portable zip (optional)

If you prefer not to use the installer, download `MinePortal-<version>-win-x64.zip`, extract it, and run `MinePortal.exe`. The zip is self-contained (no .NET install needed); self-update uses the same zip.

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
