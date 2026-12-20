# MinePortal

A Minecraft launcher for modpacks. Browse and install packs from CurseForge and Modrinth, keep them up to date, and play with your Microsoft account.

## Features

- **Modpacks from CurseForge and Modrinth.** Search, install, and add single mods, resource packs, and shaders to any instance.
- **Fast updates.** Only mods that actually changed are downloaded, and every file is checked against the publisher's hash.
- **Repair.** Puts a broken pack back to exactly what the publisher shipped.
- **Multiple Microsoft accounts.** Sign in once, switch accounts in a click.
- **Prism Launcher / MultiMC import and export.**
- **Updates itself.** MinePortal tells you when a new version is out and installs it for you.

## Install (Windows)

1. Install the [.NET 11 Runtime (x64)](https://aka.ms/dotnet/11.0/dotnet-runtime-win-x64.exe) if you don't have it. The installer checks and points you to it.
2. Download **`MinePortal-<version>-win-x64-Setup.exe`** from the [latest release](https://github.com/M1XT3NZ/MinePortal/releases/latest) and run it.
3. Start MinePortal from the Start Menu.

Prefer no installer? Download `MinePortal-<version>-win-x64.zip` from the same page, extract it anywhere, and run `MinePortal.exe`.

Your instances and settings live in `%AppData%\MinePortal` and are kept when you uninstall.

## Getting started

1. **Sign in.** Click *Sign in with Microsoft* and log in with the account that owns Minecraft Java Edition.
2. **Find a pack.** Open *Modpacks*, search CurseForge or Modrinth, and click *Install*.
3. **Play.** Pick the pack on *Home* and hit *Play*.

No CurseForge account or API key is needed.

## Updating

- **MinePortal:** you'll see a banner when a new version is released. Click it, or go to *Settings → Updates*. Updates come straight from [GitHub Releases](https://github.com/M1XT3NZ/MinePortal/releases).
- **Modpacks:** packs with a new version show an update badge. Open the pack and choose *Update*. A backup of your mods and configs is saved first in the pack's `backups` folder.

## Troubleshooting

| Problem | Try this |
|---|---|
| Microsoft login window is blank or stuck | Check your connection and try again. Some work or school networks block Microsoft's login pages. |
| "Login failed" after signing in | Make sure the account owns Minecraft **Java** Edition, then sign out and back in. |
| A pack crashes after you added or removed mods | Open the pack and choose *Repair*. |
| MinePortal won't start | Install or reinstall the [.NET 11 Runtime (x64)](https://aka.ms/dotnet/11.0/dotnet-runtime-win-x64.exe). |

Questions or bugs: [GitHub Discussions](https://github.com/M1XT3NZ/MinePortal/discussions).

## For developers

Needs the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet build MinePortal.sln -warnaserror
dotnet run --project MinePortal/MinePortal.csproj
dotnet test MinePortal.sln
```

**Releasing:** set `<Version>` in `MinePortal/MinePortal.csproj`, commit, then tag and push (`git tag v0.1.3 && git push origin v0.1.3`). The [Release workflow](.github/workflows/release.yml) builds the update zip and the Inno Setup installer and publishes both to a GitHub Release, which the in-app updater picks up. To build the installer locally, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and run `scripts\build-installer.ps1`.

Optional environment overrides: `MINEPORTAL_CURSEFORGE_API_KEY` (CurseForge key), `MINEPORTAL_MSAL_CLIENT_ID` (Microsoft OAuth client id), `MINEPORTAL_DATA_DIR` (data folder), `MINEPORTAL_SIGNING_CERT_PATH` / `MINEPORTAL_SIGNING_CERT_PASSWORD` (Authenticode signing; the matching repository secrets enable signing in CI).

## License

[MIT](LICENSE)
