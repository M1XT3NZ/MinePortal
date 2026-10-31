# MinePortal

Cross-platform Minecraft launcher built with .NET 9 and Avalonia. Home-centric library, CurseForge/Modrinth Discover, downloads queue, Microsoft multi-account auth, pack update/repair, Prism import/export, and a plugin host.

## Build and run

```bash
dotnet build MinePortal.sln -warnaserror
dotnet run --project MinePortal/MinePortal.csproj
```

```bash
dotnet test MinePortal.sln -warnaserror
```

Close a running `MinePortal.exe` if build outputs are locked.

## Environment variables

| Variable | Purpose |
|----------|---------|
| `MINEPORTAL_CURSEFORGE_API_KEY` | **Required** for CurseForge search/install/update/repair |
| `MINEPORTAL_MICROSOFT_CLIENT_ID` | Optional override for Microsoft OAuth client id |
| `MINEPORTAL_DATA_DIR` | Override app data root (default `%AppData%\MinePortal`) |
| `MINEPORTAL_DEVTOOLS` | Enable Avalonia DevTools when set |
| `MINEPORTAL_STARTUP_TRACE` | Write cold-start timing trace |

## Update feed

Launcher self-update reads a JSON manifest (`UpdateManifestUrl` in Settings). Shape:

```json
{
  "version": "0.2.0",
  "downloadUrl": "https://example.com/MinePortal-0.2.0.zip",
  "releaseNotes": "Optional notes shown in Settings.",
  "sha256": "OPTIONAL_HEX_SHA256_OF_THE_PACKAGE"
}
```

The default URL is a placeholder (`mineportal.local`). Point Settings at a real feed before shipping.

## Plugins

Drop assemblies implementing `IMinePortalPlugin` into the `plugins/` folder under the app data root. Reload from Settings.

## Docs

- Engineering handoff: [MINEPORTAL_HANDOFF.md](MINEPORTAL_HANDOFF.md)
- Full deferred backlog: [MINEPORTAL_BACKLOG.md](MINEPORTAL_BACKLOG.md)
