# MinePortal

Cross-platform Minecraft launcher built with .NET 9 and Avalonia. Home-centric library, CurseForge/Modrinth Discover, downloads queue, Microsoft multi-account auth, pack update/repair, Prism import/export, and a plugin host.

Licensed under the [MIT License](LICENSE).

## Build and run

```bash
dotnet build MinePortal.sln -warnaserror
dotnet run --project MinePortal/MinePortal.csproj
```

```bash
dotnet test MinePortal.sln -warnaserror
```

Close a running `MinePortal.exe` if build outputs are locked.

## CurseForge

End users do **not** need a CurseForge API key. MinePortal ships with an application key from the Overwolf/CurseForge developer console; Discover, install, update, and repair use that automatically. There is no Settings field for a key.

Developers and CI can override the bundled key with `MINEPORTAL_CURSEFORGE_API_KEY` (for example when rotating keys). Create or rotate the app key at the [CurseForge Core API console](https://console.curseforge.com/) — that console is for the MinePortal project owner, not for launcher users.

## Environment variables

| Variable | Purpose |
|----------|---------|
| `MINEPORTAL_CURSEFORGE_API_KEY` | Optional override of the bundled CurseForge app key (developers/CI) |
| `MINEPORTAL_MICROSOFT_CLIENT_ID` | Optional override for Microsoft OAuth client id |
| `MINEPORTAL_DATA_DIR` | Override app data root (default `%AppData%\MinePortal`) |
| `MINEPORTAL_DEVTOOLS` | Enable Avalonia DevTools when set |
| `MINEPORTAL_STARTUP_TRACE` | Write cold-start timing trace |

## Update feed

Launcher self-update reads a JSON manifest (`UpdateManifestUrl` in Settings). The default points at the in-repo sample on GitHub:

`https://raw.githubusercontent.com/M1XT3NZ/MinePortal/main/updates/latest.json`

Edit [`updates/latest.json`](updates/latest.json) when publishing (bump `version`, set a zip `downloadUrl`, optional `sha256`). Shape:

```json
{
  "version": "0.2.0",
  "downloadUrl": "https://github.com/M1XT3NZ/MinePortal/releases/download/v0.2.0/MinePortal-0.2.0.zip",
  "releaseNotes": "Optional notes shown in Settings.",
  "sha256": "OPTIONAL_HEX_SHA256_OF_THE_PACKAGE"
}
```

Override the feed URL in Settings if you host elsewhere (GitHub Pages raw URL works the same way).

## Support

Bug reports and questions: [GitHub Discussions](https://github.com/M1XT3NZ/MinePortal/discussions).

## Plugins

Drop assemblies implementing `IMinePortalPlugin` into the `plugins/` folder under the app data root. Plugins load at startup and can be reloaded, enabled, or disabled from Settings (logs appear there too).

**Sandbox model:** plugins run in-process with host privileges inside a collectible `AssemblyLoadContext`. Enable/disable and unload isolate lifecycle only — this is not an OS security sandbox.

### Authoring a plugin

1. Create a `net9.0` class library that references MinePortal (for `IMinePortalPlugin` / `IPluginHost`).
2. Implement `IMinePortalPlugin` (`Id`, `Name`, `Version`, `InitializeAsync`).
3. Build and copy the plugin DLL (and any of its own dependencies that are not already in the launcher) into the app data `plugins/` folder.
4. Restart MinePortal or use Settings → Plugins → Reload.

A working example lives at [`plugins/SamplePlugin`](plugins/SamplePlugin).

## Docs

- Engineering handoff: [MINEPORTAL_HANDOFF.md](MINEPORTAL_HANDOFF.md)
- Full deferred backlog: [MINEPORTAL_BACKLOG.md](MINEPORTAL_BACKLOG.md)
