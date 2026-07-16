# MinePortal handoff

This file is the project handoff for future Codex/chat sessions. It should reflect the current committed state and the next useful tasks without stale implementation plans.

## Goal

MinePortal is a modern cross-platform Minecraft launcher built with:

- C# / .NET 9
- Avalonia UI
- CommunityToolkit.Mvvm
- MVVM + dependency injection
- JSON-backed local persistence

Primary supported flows today:

- Vanilla instance creation/edit/launch
- Microsoft authentication with offline fallback
- CurseForge modpack search/install/launch
- Forge, NeoForge, Fabric, and Quilt loader handling for CurseForge packs

Future architecture should stay open for Modrinth, resource packs, shader packs, screenshots, multiplayer servers, auto-updates, plugins, and import/export.

## Architecture rules

- Keep business logic out of Views.
- Keep UI state in ViewModels.
- Use service interfaces for external systems.
- Keep models simple and serializable.
- Keep CmlLib.Core isolated behind MinePortal services.
- Keep CurseForge logic separate from generic Minecraft instance logic.
- Prefer extensible loader models/services instead of loader-specific UI coupling.
- Run `dotnet build MinePortal.sln -warnaserror` after meaningful changes.

## Launcher engine

MinePortal uses `CmlLib.Core` for Minecraft engine responsibilities:

- version listing
- metadata download
- Minecraft file installation
- Java runtime extraction
- launch argument/process construction
- authenticated/offline session integration

`CmlLib.Core` must not be referenced directly from Views or ViewModels. It is wrapped by services, primarily [CmlibMinecraftLauncherService.cs](MinePortal/Services/CmlibMinecraftLauncherService.cs).

## Current committed state

Last relevant commits:

- `961f22d Add CurseForge modpack install pipeline`
- `56da826 Fix CurseForge modloader installation`
- `24fd15d Harden CurseForge loader launch handling`
- `b636c58 Refresh MinePortal handoff`
- `81b37d4 Add diagnostics and CurseForge maintenance actions`

Current working changes:

- CurseForge update installation is implemented but not yet committed.
- CurseForge repair now prepares modloader artifacts immediately after file repair.
- Tests were expanded for launch-log tail reads and CurseForge metadata persistence.

Last validation:

```bash
dotnet test MinePortal.sln -warnaserror
```

Result: build and tests succeeded with 0 warnings/errors. Current test count: 6.

## Implemented features

### App shell and persistence

- Avalonia MVVM structure.
- Dependency injection.
- Navigation through `INavigationService`.
- Page loading through `IInitializableViewModel`.
- JSON-backed settings and instance metadata.
- Development mock authentication class still exists, but DI uses the CmlLib/MSAL authentication service.

Key files:

- [App.axaml.cs](MinePortal/App.axaml.cs)
- [PersistentLauncherServices.cs](MinePortal/Services/PersistentLauncherServices.cs)
- [ServiceInterfaces.cs](MinePortal/Services/ServiceInterfaces.cs)

### Minecraft / CmlLib service

Implemented in [CmlibMinecraftLauncherService.cs](MinePortal/Services/CmlibMinecraftLauncherService.cs):

- list Minecraft versions
- save metadata JSON
- install Minecraft versions
- install Java runtime for Minecraft versions
- launch Vanilla and modded instances
- apply per-instance memory, Java, JVM args, and window size
- use authenticated Minecraft session when available
- use offline fallback session when no valid account is available
- capture Minecraft stdout/stderr to per-instance launch logs:
  - `logs/mineportal-launch-YYYYMMDD-HHMMSS-<instance>.log`
- launch log discovery/copy/open support through `ILaunchLogService`

### Instance management

Implemented:

- Vanilla instance create/edit.
- Duplicate/delete instance.
- Per-instance persisted settings:
  - game directory
  - min/max RAM
  - Java executable path
  - JVM arguments
  - screen size
- CurseForge metadata persisted on installed CurseForge instances:
  - project ID
  - file ID
  - slug
  - manifest name
  - required file count
- Instances page can check/install CurseForge updates and repair CurseForge instances through collapsed "More instance actions"; routine log controls are intentionally not shown there.
- Play page shows launch diagnostics only when a launch fails or the Minecraft process exits non-zero. The crash panel exposes Open crash log and Copy error actions.

Key files:

- [MinecraftInstance.cs](MinePortal/Models/MinecraftInstance.cs)
- [MinecraftInstanceConfiguration.cs](MinePortal/Models/MinecraftInstanceConfiguration.cs)
- [InstancesViewModel.cs](MinePortal/ViewModels/InstancesViewModel.cs)
- [InstancesView.axaml](MinePortal/Views/InstancesView.axaml)

### Diagnostics and tests

Implemented:

- `ILaunchLogService` discovers latest MinePortal launch logs.
- Crash UI can open logs and copy likely error sections when the game crashes or launch fails.
- Routine log controls should stay out of the default UI; most users do not need them unless something breaks.
- `MinePortal.Tests` xUnit project targets `net9.0`.
- Tests currently cover:
  - latest launch log discovery
  - launch log tail extraction
  - likely-error extraction
  - CurseForge metadata persistence updates
  - old instance JSON compatibility after adding CurseForge metadata fields
  - CurseForge metadata serialization round trip

### Downloads/progress

Implemented:

- In-memory `DownloadService` queue.
- `IDownloadService.QueueChanged`.
- Download page live refresh.
- CmlLib metadata/install/launch-preparation progress.
- CurseForge modpack and manifest-file download progress.

Still basic:

- no cancellation
- no persisted history
- limited error detail in UI

### Java detection/runtime

Implemented:

- Java detection on Windows, macOS, Linux.
- Detects `JAVA_HOME`, `PATH`, common install locations, and MinePortal/CmlLib-managed runtimes.
- Parses Java major versions.
- Recommends highest valid Java, preferring Java 21 then Java 17.
- Allows custom Java executable.
- Settings page can install recommended runtime and rescan.

Still needed:

- version-specific Java requirement validation
- cancellation/polish for runtime installation UX

Key file:

- [JavaDiscoveryService.cs](MinePortal/Services/JavaDiscoveryService.cs)

### Microsoft authentication

Implemented:

- `CmlLib.Core.Auth.Microsoft`
- `XboxAuthNet.Game.Msal`
- `Avalonia.Controls.WebView`
- `CmlibMicrosoftAuthenticationService`
- MinePortal-owned MSAL web UI via `MicrosoftLoginWindow` / `MinePortalMsalWebUi`
- silent restore
- logout/clear session
- authenticated Minecraft access token when signed in
- offline fallback when no account is available

Configuration:

- Microsoft OAuth client ID is application/developer config, not a user setting.
- Use bundled client ID for production build or `MINEPORTAL_MICROSOFT_CLIENT_ID` for development override.

Still needed:

- real interactive login test in the current environment
- OS keychain/credential storage for refresh tokens
- multi-account selection UI
- better login cancellation UX

### CurseForge modpacks

Implemented in [CurseForgeService.cs](MinePortal/Services/CurseForgeService.cs):

- official CurseForge API usage with `x-api-key`
- modpack search using game ID `432` and modpack class ID `4471`
- modpack archive download
- `manifest.json` parsing
- `overrides/` extraction
- required manifest file download into `mods/`
- bounded parallel mod downloads, currently 8
- fallback CDN URL construction when API download URL is forbidden/missing
- installed CurseForge instance creation
- update detection for installed CurseForge instances using persisted project/file metadata
- update installation for installed CurseForge instances:
  - finds the latest compatible file
  - snapshots current modpack/config content under `backups/mineportal-update-YYYYMMDD-HHMMSS`
  - downloads and extracts the new modpack archive
  - writes `mineportal-curseforge-manifest.json`
  - writes `mineportal-curseforge-files.json`
  - removes only previously tracked CurseForge-managed mod jars that are no longer in the new manifest
  - leaves user-added/untracked mods alone
  - updates persisted CurseForge file ID, manifest name, required-file count, Minecraft version, loader version, and `HasUpdate`
- repair action for installed CurseForge instances:
  - restores or creates `mineportal-curseforge-manifest.json`
  - re-extracts overrides when the snapshot must be restored from the modpack archive
  - re-downloads required manifest files
  - refreshes `mineportal-curseforge-files.json`
  - prepares loader artifacts immediately after repair through `IModLoaderPreparationService`

Loader handling:

- CurseForge manifest loader ID is resolved through CurseForge Minecraft modloader API.
- Fabric/Quilt use the returned `versionJson` profile.
- Forge/NeoForge respect CurseForge `installMethod`.
- Forge/NeoForge run official installer only when generated artifacts are missing/incomplete.
- MinePortal creates minimal `launcher_profiles.json` required by Forge/NeoForge installers in per-instance Minecraft directories.
- No dependency on loader-specific CmlLib installer packages.

Current local validation:

- NeoForge 1.21.1 / `neoforge-21.1.234` was repaired and launched far enough to prove loader profile selection.
- CurseForge metadata branches were checked:
  - NeoForge: installer-backed
  - Forge: installer-backed
  - Fabric: profile JSON
  - Quilt: profile JSON

Configuration:

- CurseForge API key is app/developer config, not user setting.
- Use bundled key for production build or `MINEPORTAL_CURSEFORGE_API_KEY` for development override if bundled key is empty.

## Known local environment notes

- System `java` may fail on macOS with “Unable to locate a Java Runtime.”
- MinePortal-managed Java runtimes exist under instance/runtime folders after runtime install.
- For local testing, use Settings → Install runtime, then rescan or select the managed Java path.

## Highest-priority next steps

### 1. Real end-to-end launch matrix

Test actual launch from UI for:

- Vanilla
- Forge CurseForge pack
- NeoForge CurseForge pack
- Fabric CurseForge pack

Record failures in launch logs and adjust loader detection/repair based on concrete logs.

### 2. CurseForge update smoke test

Run an installed CurseForge pack with `HasUpdate = true` through Instances → Install update, then verify:

- backup folder is created
- manifest and managed-files snapshots are updated
- old tracked managed jars are removed only when absent from the new manifest
- instance `CurseForgeFileId` changes to the latest compatible file
- the updated pack still launches

### 3. Expand tests

Next useful service-level tests:

- CurseForge managed-files snapshot cleanup behavior
- CurseForge modloader DTO mapping
- Forge completeness detection
- NeoForge completeness detection
- launch log path generation/sanitization
- update-check filtering logic
- repair manifest snapshot read/write behavior

### 4. UX polish

Still basic:

- cancellable downloads/repairs/updates
- richer error banners instead of status-line-only errors
- file pickers for import/export and path selection
- persisted download history

## Medium-priority backlog

- Download cancellation.
- Better progress grouping/details for large CmlLib installs.
- Better error banners and empty states.
- File picker for game directory and Java executable.
- Confirmation dialogs for destructive operations.
- Import/export instance.
- Per-instance mods/resource-pack UI.
- Persisted download history if desired.
- Move refresh-token storage to OS keychain.
- Modrinth support.
- Prism/MultiMC import.
- Automatic launcher updates.

## Future feature backlog

- Resource packs
- Shader packs
- Screenshots browser
- Multiplayer server management
- Plugin system
- Offline mode where legally/technically appropriate
