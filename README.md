# MinePortal

Cross-platform Minecraft launcher built with .NET 9 and Avalonia. Home-centric library, CurseForge/Modrinth Discover, downloads queue, Microsoft multi-account auth, pack update/repair, and Prism import/export.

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
| `MINEPORTAL_MSAL_CLIENT_ID` | Optional override of the production Microsoft OAuth client id (local dev / CI) |
| `MINEPORTAL_MICROSOFT_CLIENT_ID` | Legacy alias for `MINEPORTAL_MSAL_CLIENT_ID` |
| `MINEPORTAL_FORCE_PORTABLE_TOKEN_STORE` | Set to `1` to store MSAL/account secrets with portable AES-GCM instead of Windows DPAPI (CI, portable installs, non-Windows) |
| `MINEPORTAL_LIVE_MSAL` | Set to `1` to run live-gated MSAL WebView tests (Windows manual OAuth); default CI leaves this unset |
| `MINEPORTAL_DATA_DIR` | Override app data root (default `%AppData%\MinePortal`) |
| `MINEPORTAL_DEVTOOLS` | Enable Avalonia DevTools when set |
| `MINEPORTAL_STARTUP_TRACE` | Write cold-start timing trace |
| `MINEPORTAL_SIGNING_CERT_PATH` | Path to a `.pfx` for Authenticode signing (win-x64 publish scripts) |
| `MINEPORTAL_SIGNING_CERT_PASSWORD` | Optional password for the signing certificate |

## Cutting a release

1. Set `MinePortal/MinePortal.csproj` `Version` to the release number and commit on `main`.
2. Tag and push: `git tag v0.1.2 && git push origin v0.1.2`
3. The [Release workflow](.github/workflows/release.yml) (tags matching `v*`) publishes a framework-dependent **win-x64** zip (for in-app updates and portable use), builds **`MinePortal-<version>-win-x64-Setup.exe`** (Inno Setup installer) from the same files — both require the [.NET 9+ Runtime](https://aka.ms/dotnet/9.0/dotnet-runtime-win-x64.exe), updates [`updates/latest.json`](updates/latest.json) with `version` and `sha256`, opens a GitHub Release with both artifacts, and pushes the manifest bump to `main`. Locally: `powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1` (always publishes a fresh Release build first) — see [installer/README.md](installer/README.md).

Optional Authenticode signing: add repository secrets `MINEPORTAL_SIGNING_CERT_PATH` (base64-encoded `.pfx` on GitHub-hosted runners) and `MINEPORTAL_SIGNING_CERT_PASSWORD` if needed. Without those secrets the release is published unsigned.

Local package (same output as CI):

```powershell
$env:MINEPORTAL_SIGNING_CERT_PATH = 'C:\path\to\cert.pfx'  # optional
$env:MINEPORTAL_SIGNING_CERT_PASSWORD = '...'                # optional
pwsh scripts/publish-update-package.ps1 -Version 0.1.2 -Sign # omit -Sign if unsigned
gh release create v0.1.2 artifacts/MinePortal-0.1.2-win-x64.zip --title "MinePortal 0.1.2"
git add updates/latest.json && git commit -m "chore: bump updates/latest.json for v0.1.2"
```

Multi-RID artifacts (win/linux/mac, optional signing on Windows):

```powershell
pwsh scripts/publish-multi-rid.ps1 -Version 0.1.2 -Sign
```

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

## Docs

### User guides

- [Install](docs/user/install.md)
- [Microsoft sign-in](docs/user/microsoft-login.md)
- [Prism / MultiMC import & export](docs/user/prism-import-export.md)
- [Launcher self-update](docs/user/self-update.md)

### Engineering

- Engineering handoff: [MINEPORTAL_HANDOFF.md](MINEPORTAL_HANDOFF.md)
- Full deferred backlog: [MINEPORTAL_BACKLOG.md](MINEPORTAL_BACKLOG.md)

CI runs full build, coverage-gated tests, and an unsigned publish dry-run on **windows-latest**; **ubuntu-latest** and **macos-latest** compile and run headless tests (WinExe/WebView UI is not exercised there).
