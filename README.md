<p align="center">
  <img src="MinePortal/Assets/mineportal-mark.png" alt="MinePortal" width="96" />
</p>

<h1 align="center">MinePortal</h1>

<p align="center">
  A Minecraft launcher for installing and playing modpacks from CurseForge and Modrinth.
</p>

## Download

Get the latest version from the [Releases](https://github.com/M1XT3NZ/MinePortal/releases/latest) page.

- `MinePortal-<version>-win-x64-Setup.exe`: installer (recommended)
- `MinePortal-<version>-win-x64.zip`: portable, extract and run `MinePortal.exe`

MinePortal runs on .NET 11. The installer sets it up for you if it's missing; for the portable zip, install the [.NET 11 Runtime](https://aka.ms/dotnet/11.0/dotnet-runtime-win-x64.exe) yourself. Once installed, MinePortal updates itself.

Only Windows builds are published for now.

## Features

- Browse, install and update modpacks from CurseForge and Modrinth
- Add individual mods, resource packs and shaders to an instance
- Pack updates only download the mods that changed
- Repair a pack back to its original files
- Multiple Microsoft accounts
- Import and export Prism Launcher / MultiMC instances

## Support

Found a bug or have a question? Open a thread in [Discussions](https://github.com/M1XT3NZ/MinePortal/discussions).

## Building

You'll need the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```sh
git clone https://github.com/M1XT3NZ/MinePortal.git
cd MinePortal
dotnet run --project MinePortal
```

Run the tests with `dotnet test`.

## License

MinePortal is licensed under the [MIT License](LICENSE).
