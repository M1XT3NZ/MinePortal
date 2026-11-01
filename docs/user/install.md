# Install MinePortal

## Windows (recommended)

1. Open the [latest GitHub Release](https://github.com/M1XT3NZ/MinePortal/releases/latest).
2. Download `MinePortal-<version>-win-x64.zip` (self-contained; no separate .NET install required).
3. Extract the zip to a folder you control (for example `C:\Games\MinePortal`).
4. Run `MinePortal.exe`.

The launcher stores data under `%AppData%\MinePortal` unless you set `MINEPORTAL_DATA_DIR`.

## Build from source

Requires [.NET 9 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/M1XT3NZ/MinePortal.git
cd MinePortal
dotnet build MinePortal.sln -warnaserror
dotnet run --project MinePortal/MinePortal.csproj
```

Close a running `MinePortal.exe` if build outputs are locked.

## Linux and macOS

MinePortal targets Windows first for packaged releases. You can build and run from source on Linux or macOS with the .NET 9 SDK; see [Build from source](#build-from-source). Multi-RID publish scripts live under `scripts/publish-multi-rid.ps1` for maintainers.

## CurseForge

End users do **not** need a CurseForge API key. Discover, install, update, and repair use MinePortal’s bundled application key automatically.
