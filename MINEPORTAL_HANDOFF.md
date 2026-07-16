# MinePortal handoff and remaining work

This file exists so a new Codex/chat session can resume the MinePortal project without needing the original prompt.

## Current project goal

Build MinePortal: a modern cross-platform desktop Minecraft launcher using:

- C#
- .NET 9
- Avalonia UI
- CommunityToolkit.Mvvm
- MVVM architecture
- Dependency injection

The launcher should eventually support Vanilla Minecraft and CurseForge modpacks from one interface, with an architecture that can later support:

- Fabric
- Forge
- NeoForge
- Quilt
- Modrinth
- Resource packs
- Shader packs
- Screenshots
- Multiplayer servers
- Auto-updates
- Plugins

---

# Minecraft launcher engine decision

MinePortal will use:

## CmlLib.Core

CmlLib.Core will be used as the Minecraft launcher engine instead of implementing Minecraft launching logic from scratch.

Responsibilities handled by CmlLib.Core:

- Minecraft version management
- Version installation
- Minecraft launching
- Launch argument generation
- Java process launching
- Authentication/session integration
- Mod loader support where available

MinePortal should not directly depend on CmlLib.Core from Views or ViewModels.

CmlLib.Core should be wrapped behind MinePortal service interfaces.

Architecture:

Avalonia UI
|
ViewModels
|
MinePortal Services
|
IMinecraftLauncherService
|
CmlLib.Core
|
Minecraft

This keeps MinePortal flexible and allows replacing the launcher engine in the future if required.

---

# Current implementation status

The initial production-oriented shell has been created.

Implemented:

- Avalonia MVVM structure
- Dependency injection
- Navigation system
- JSON-backed local persistence
- Settings storage
- Instance metadata storage
- CmlLib.Core package integration
- CmlLib-backed Minecraft version listing
- CmlLib-backed version metadata JSON download
- CmlLib-backed Vanilla install/build/launch path through `ILauncherService`
- Vanilla instance create/edit workflow backed by the real CmlLib version list
- Per-instance persisted launch settings:
  - Game directory
  - Min/max RAM
  - Java executable
  - JVM arguments
  - Window size
- Live in-memory download/progress queue for CmlLib metadata, install, and launch preparation operations
- Cross-platform Java detection from `JAVA_HOME`, `PATH`, and common install directories
- Java runtime installation flow for the latest Minecraft release through CmlLib Java runtime extraction
- Microsoft authentication is wired through `CmlLib.Core.Auth.Microsoft` and `XboxAuthNet.Game.Msal`
- CurseForge browse/search and initial modpack install pipeline are wired through the official CurseForge API
- Mock authentication service remains only as a development fallback class; DI uses the CmlLib Microsoft auth service

Validation command:

dotnet build MinePortal.sln

Last known result:

Build succeeded.
0 Warning(s)
0 Error(s)

---

# New service implementation plan

## CmlLib Minecraft launcher service

Implemented:

Services/CmlibMinecraftLauncherService.cs

Implementation:

IMinecraftService
|
ILauncherService
|
CmlibMinecraftLauncherService
|
|
CmlLib.Core

Responsibilities:

- List Minecraft versions
- Download/save version metadata JSON
- Install Minecraft versions
- Launch Minecraft instances
- Apply Java settings
- Apply memory settings
- Use the current MinePortal account username as an offline CmlLib session until real Microsoft auth is implemented

---

# Current architecture notes

Navigation swaps ViewModels through INavigationService.

Views contain no business logic.

Page data loading uses:

- IInitializableViewModel
- InitializableUserControl

Services are registered through DI.

Account changes are surfaced through:

IAuthenticationService.CurrentAccountChanged

so the main shell can update the account display.

---

# Remaining work by priority

## 1. Integrate CmlLib.Core

Status: Implemented.

Completed:

- Add CmlLib.Core NuGet package.
- Create CmlibMinecraftLauncherService.
- Register service in dependency injection.
- Replace mock launcher implementation.
- Connect Play page to CmlLib-backed launch service.
- Add version metadata JSON download support.

Still needed:

- Test an actual Vanilla launch from the UI on a machine with Java/runtime access.
- Replace offline launch session with real Microsoft session once authentication is implemented.

Relevant files:

- `MinePortal/Services/CmlibMinecraftLauncherService.cs`
- `MinePortal/Services/ServiceInterfaces.cs`
- `MinePortal/App.axaml.cs`
- `MinePortal/MinePortal.csproj`

---

## 2. Implement Minecraft instance management

Status: Partially implemented; Vanilla create/edit is implemented.

MinePortal owns instance management.

CmlLib.Core handles launching.

Example structure:

MinePortal/
└── Instances/
├── Vanilla-1.21.8/
│   ├── saves/
│   ├── mods/
│   ├── config/
│   └── instance.json
│
└── BetterMC/
├── saves/
├── mods/
├── config/
└── instance.json

Instance model:

MinecraftInstance:

- Name
- Version
- Loader
- GameDirectory
- Memory
- JavaPath

Implemented now:

- Instances page loads CmlLib-backed Minecraft versions.
- Create opens an inline Vanilla instance editor.
- Edit loads selected instance into the same editor.
- Saving downloads/saves selected Minecraft version metadata through CmlLib.
- Instance metadata is persisted via JSON-backed `InstanceService`.
- Per-instance launch settings are persisted on `MinecraftInstance`.

Still needed:

- Full folder creation/import/export workflows.
- Confirmation dialogs for destructive operations.
- Better version filtering/search in the create/edit form.
- Per-instance mod/resource-pack folders and UI.

---

## 3. Implement Minecraft metadata

Status: Mostly implemented through CmlLib.Core.

Implemented:

- Version listing through `MinecraftLauncher.GetAllVersionsAsync`.
- Installed-version detection by checking local version JSON.
- Metadata JSON download through `VersionMetadataCollection.GetAndSaveVersionAsync`.
- Metadata/install/launch-preparation progress is surfaced through `IDownloadService`.
- Version selection is connected to the Vanilla create/edit workflow.

Still needed:

- Continue improving progress grouping/details for large CmlLib installs.

Service:

IMinecraftService

---

## 4. Implement real download manager

Status: Partially implemented.

Implemented:

- `DownloadService` maintains an observable in-memory queue.
- `IDownloadService.QueueChanged` notifies active UI.
- Downloads page refreshes live on queue changes.
- CmlLib metadata, install, and launch-preparation operations report task and byte progress.

Still needed:

- Cancellation
- Error reporting
- Logging
- Checksum verification
- Persisted history if desired
- Better grouping for multi-file Minecraft installs

Used by:

- Minecraft installation
- CurseForge installation
- Updates

Service:

IDownloadService

---

## 5. Implement Java detection

Status: Implemented for detection and first runtime installation flow.

Implemented:

- Detect Java on Windows, macOS, and Linux.
- Detect MinePortal/CmlLib-managed bundled runtime folders.
- Run java -version safely.
- Parse Java major version.
- Recommend the highest detected Java, preferring Java 21 and then Java 17.
- Allow custom Java executable.
- Settings page reports when no Java runtime is detected and preserves manual Java path entry.
- Settings page can install the recommended runtime and rescan Java installations.

Still needed:

- Minecraft-version-specific Java requirement validation.
- Runtime installation UX polish and cancellation.

Service:

IJavaService

---

## 6. Implement Microsoft authentication

Status: CmlLib/MSAL-backed Microsoft authentication is implemented.

Implemented:

- `CmlLib.Core.Auth.Microsoft` package added.
- `XboxAuthNet.Game.Msal` package added for cross-platform Microsoft OAuth support.
- `Avalonia.Controls.WebView` package added for MinePortal-owned login UI.
- `CmlibMicrosoftAuthenticationService` wraps `JELoginHandler` and CmlLib authenticator chains.
- Interactive login uses MSAL `ICustomWebUi` with `MicrosoftLoginWindow` and Avalonia `NativeWebView`.
- `MinePortalMsalWebUi` bridges MSAL's authorization URI/redirect URI contract into the Avalonia login window.
- Silent restore uses CmlLib/MSAL `Silent()`.
- Logout uses CmlLib/MSAL `ClearSession()`, Xbox signout, and Java Edition signout.
- Account data is stored through CmlLib's account manager in MinePortal config as `accounts.json`.
- Launcher uses authenticated Minecraft access token when signed in, with offline fallback when no account is available.

Developer/application configuration:

- The Microsoft OAuth client id is app configuration, not a user setting.
- End users should not see or edit the client id.
- Set `BundledMicrosoftClientId` in `CmlibMicrosoftAuthenticationService` for production builds, or use `MINEPORTAL_MICROSOFT_CLIENT_ID` only as a developer/runtime override.
- The Microsoft app registration must follow CmlLib/XboxAuthNet.Game.Msal requirements: public/native client, `http://localhost` redirect, public client flows enabled, and Minecraft Services allowlist/registration completed to avoid `403 Invalid app registration`.

Still needed:

- Real interactive-login test with the CmlLib-backed implementation.
- Move refresh-token storage to OS keychain/credential storage.
- Multi-account selection UI beyond default account/switch flow.
- Better login cancellation UX.

Service:

IAuthenticationService

---

## 7. Implement launch pipeline

CmlLib.Core handles the core Minecraft launch process.

MinePortal responsibilities:

- Select instance
- Apply settings
- Configure memory
- Configure Java
- Track process lifecycle
- Display logs/errors

Service:

ILauncherService

---

## 7a. Implement CurseForge modpacks

Status: Initial CurseForge API-backed browse/install pipeline is implemented.

Implemented:

- `CurseForgeService` calls the official CurseForge API with `x-api-key`.
- Modpack search uses Minecraft game id `432` and modpacks class id `4471`.
- Modpack install downloads the selected modpack archive, reads `manifest.json`, extracts `overrides/`, downloads required manifest files into `mods/`, and creates a CurseForge instance.
- Required manifest files are downloaded concurrently with a bounded limit of 8 parallel mod downloads.
- If the API download-url endpoint returns `403 Forbidden` or no URL, MinePortal falls back to CurseForge file metadata and constructs an `edge.forgecdn.net` URL from the file id and filename instead of scraping the Cloudflare-protected website.
- Modpack launch resolves the CurseForge manifest loader id through CurseForge's Minecraft modloader API.
- Fabric/Quilt use the returned `versionJson` profile.
- Forge/NeoForge respect CurseForge `installMethod` and run the official installer only when generated loader artifacts are missing or incomplete.
- MinePortal creates the minimal `launcher_profiles.json` required by Forge/NeoForge installers for per-instance Minecraft directories.
- Minecraft stdout/stderr is captured to per-instance `logs/mineportal-launch-*.log` files.
- CurseForge project id, file id, slug, manifest name, and required file count are persisted on installed instances.
- MinePortal does not depend on loader-specific CmlLib installer packages.
- Download/install progress is reported to the Downloads page.
- CurseForge API key is app/developer configuration, not a user setting.

Setup requirement:

- Set `MINEPORTAL_CURSEFORGE_API_KEY` for local development, or set `BundledCurseForgeApiKey` in `CurseForgeService` for a production build.

Still needed:

- Test metadata/CDN fallback against more modpack files that disable third-party API downloads.
- Add update checks using persisted CurseForge project/file metadata.

Service:

ICurseForgeService

---

## 8. Implement Vanilla instance creation/editing

Status: First functional workflow implemented.

Implemented:

- Inline create/edit panel on the Instances page
- Minecraft version selection from CmlLib-backed metadata
- Configure:
    - RAM
    - Java
    - Game directory
    - Resolution
    - JVM arguments
- Save selected version metadata through CmlLib before persisting
- Duplicate instance
- Delete instance

Still needed:

- Modal/route polish if desired
- Import/export instance
- File picker for game directory and Java executable
- Validation/error display improvements

Relevant files:

- InstancesViewModel
- InstancesView.axaml
- MinecraftInstance
- MinecraftInstanceConfiguration
- PersistentLauncherServices.cs

---

## 9. Implement CurseForge integration

Current Modpacks page uses mock data.

Tasks:

- Add CurseForge API client.
- Search modpacks.
- Browse categories.
- Download manifests.
- Resolve files.
- Install modpacks.
- Update modpacks.

Important:

CurseForge logic should remain separate from Minecraft launching logic.

Flow:

CurseForge
|
Modpack Manifest
|
MinePortal Instance
|
CmlLib.Core Launch

Service:

ICurseForgeService

---

## 10. Improve UI polish and responsiveness

Current UI is functional and styled.

Future improvements:

- Responsive layouts
- Page animations
- Better cards
- Better empty states
- Real icons/assets
- Loading indicators
- Error banners

Relevant:

- App.axaml
- Views/*.axaml
- Assets/

---

## 11. Add logging and diagnostics

Tasks:

- Structured logging
- Persist launcher logs
- UI log viewer
- Crash/error reporting
- Failed launch diagnostics

---

## 12. Add tests

Tasks:

- Service unit tests
- ViewModel tests
- Serialization tests
- Instance management tests
- Launch argument tests

---

# Future feature backlog

- Fabric support
- Forge support
- NeoForge support
- Quilt support
- Modrinth support
- Resource packs
- Shader packs
- Screenshots browser
- Multiplayer server management
- Automatic launcher updates
- Plugin system
- Import Prism Launcher/MultiMC instances
- Per-instance mod/resource-pack management
- Offline mode where legally/technically appropriate

---

# Development rules to preserve

- Keep business logic out of Views.
- Prefer service interfaces for external systems.
- Keep UI state in ViewModels.
- Keep models simple and serializable.
- Do not tie CurseForge logic into generic Minecraft instance logic.
- Keep future mod loader support extensible through models/services.
- Keep CmlLib.Core isolated behind services.
- Run:

dotnet build MinePortal.sln

after meaningful changes.

---

# Good next step

Recommended next task:

Test actual Vanilla launching end-to-end from the Play page using a newly created Vanilla instance.

Current local note:

- `java -version` fails with “Unable to locate a Java Runtime.”
- Java runtime installation is now implemented from Settings.
- Before launching Minecraft locally, use Settings → Install runtime, then confirm Java is detected or manually configure Java.

Goal:

MinePortal
|
Select Minecraft version
|
Create instance
|
Download/save version metadata through CmlLib.Core
|
Persist instance metadata
|
Launch Minecraft

After that:

1. Test metadata/CDN fallback against more modpack files that disable third-party API downloads.
2. Add update checks using persisted CurseForge project/file metadata.
3. Surface latest launch log/error lines in the UI.
