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

Last validation:

```bash
dotnet build MinePortal.sln -warnaserror
```

Result: build succeeded with 0 warnings/errors.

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

Key files:

- [MinecraftInstance.cs](MinePortal/Models/MinecraftInstance.cs)
- [MinecraftInstanceConfiguration.cs](MinePortal/Models/MinecraftInstanceConfiguration.cs)
- [InstancesViewModel.cs](MinePortal/ViewModels/InstancesViewModel.cs)
- [InstancesView.axaml](MinePortal/Views/InstancesView.axaml)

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

### 1. Surface launch logs in the UI

The launcher now writes logs. The UI should expose them.

Recommended UX:

- selected instance shows latest MinePortal launch log path
- “Open latest log”
- “Copy latest log”
- “Copy last 100 lines”
- “Copy likely error”

Useful implementation points:

- Add service/helper to find latest `logs/mineportal-launch-*.log` for an instance.
- Add commands to Play page or Instances page.
- Parse last non-empty lines and common fatal markers.

### 2. Add CurseForge update checks

Use persisted instance metadata:

- `CurseForgeProjectId`
- `CurseForgeFileId`
- `MinecraftVersion`
- `ModLoaderVersion`

Implementation outline:

- call CurseForge files endpoint for the project
- filter compatible Minecraft/modloader versions
- compare latest compatible file ID to current `CurseForgeFileId`
- set/display `HasUpdate`

Do not update files automatically yet; first add detection and UI.

### 3. Add CurseForge repair action

For an installed CurseForge instance:

- verify `mods/` contains required manifest files
- re-download missing required files
- verify loader generated artifacts
- rerun Forge/NeoForge installer repair if incomplete
- report repair progress through download queue

This likely needs persisting either:

- the original manifest file list, or
- a small MinePortal manifest snapshot beside the instance.

### 4. Real end-to-end launch matrix

Test actual launch from UI for:

- Vanilla
- Forge CurseForge pack
- NeoForge CurseForge pack
- Fabric CurseForge pack

Record failures in launch logs and adjust loader detection/repair based on concrete logs.

### 5. Add tests

Start with service-level tests:

- old instance JSON deserializes with new CurseForge fields
- CurseForge modloader DTO mapping
- Forge completeness detection
- NeoForge completeness detection
- launch log path generation/sanitization
- update-check logic after implemented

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
