# Launcher self-update

MinePortal checks a JSON update manifest for newer versions and can download and apply a Windows x64 package.

## Check for updates

Open **Settings** → **Updates** (or the update section in Settings):

1. **Check for updates** — compares your build to the manifest `version`.
2. If an update is available, you can open the download page, download the zip, or **Apply update** to download (when needed), extract, and restart.

Release notes from the manifest appear when provided.

## Default update feed

Official builds use the in-repo manifest:

`https://raw.githubusercontent.com/M1XT3NZ/MinePortal/main/updates/latest.json`

Override **Update manifest URL** in Settings if you host your own feed. The manifest shape:

```json
{
  "version": "0.2.0",
  "downloadUrl": "https://github.com/.../MinePortal-0.2.0-win-x64.zip",
  "releaseNotes": "Optional text shown in Settings.",
  "sha256": "optional_hex_sha256_of_the_zip"
}
```

When `sha256` is set, MinePortal verifies the downloaded zip before applying.

## Apply update behavior

**Apply update** downloads the package (unless already cached), writes a small helper script, exits MinePortal, replaces files under your install directory, and relaunches. Keep the install folder writable and avoid running from a locked system directory.

Packaged self-update targets **Windows x64** zips published on GitHub Releases. Linux/macOS builds from source are updated by rebuilding or replacing binaries manually.

## Manual update

You can always download the latest `MinePortal-*-win-x64.zip` from [Releases](https://github.com/M1XT3NZ/MinePortal/releases), extract over your install folder, and start `MinePortal.exe`.
