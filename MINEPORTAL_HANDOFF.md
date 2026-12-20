# MinePortal handoff

This file describes the current project state and the next useful work. Keep it current, concise, and free of commit history or completed implementation plans.

## Project

MinePortal is a cross-platform Minecraft launcher built with:

- C# and .NET 11
- Avalonia UI
- CommunityToolkit.Mvvm
- MVVM and dependency injection
- JSON-backed local persistence

The application uses the "Portal" design language: deep ink surfaces with a violet → indigo → blue accent gradient (Play/primary actions), Inter type, and status colours reserved for state (green ready/online, amber update, red failure). A collapsible icon sidebar hosts navigation, New instance, theme toggle and the account card. Shared pieces: `Styles/Colors.axaml` (theme brushes, incl. Fluent key overrides), `Styles/Tokens.axaml` (type, spacing, radii, shadows), `Styles/Icons.axaml` (`Icon.*` geometries for `PathIcon`), `Styles/Controls.axaml` (button classes `primary`/`play`/`soft`/`ghost`/`glass`/`danger`/`icon`/`nav`/`rail`/`tab`/`segment`, chips, cards, list styles) and controls `Artwork` (image with generated gradient fallback), `SettingRow`, `EmptyState`, `CrashPanel`, `ErrorBanner`. Home shows a blurred-artwork hero for the selected pack above the library grid; Detail reuses the hero treatment. Routine logs stay out of the normal flow; crash diagnostics appear only after a launch failure or non-zero game exit.

## Architecture rules

- Keep business logic out of Views and code-behind.
- Keep UI state and commands in ViewModels.
- Put external functionality behind service interfaces.
- Keep models simple and serializable.
- Keep CmlLib.Core isolated behind MinePortal services; Views and ViewModels must not reference it.
- Keep CurseForge and Modrinth functionality separate from generic instance management.
- Extend existing services instead of introducing parallel systems.
- Preserve compatibility with existing settings and instance JSON.
- Keep asynchronous work cancellable and the UI responsive.
- Do not redesign working loader handling without a concrete bug.

## Source layout

Code is grouped by domain. Folders and namespaces match:

- `MinePortal/Models/{Domain}` → `MinePortal.Models.{Domain}` (`Instances`, `Content`, `Downloads`, `Auth`, `Java`, `Launch`, `Settings`, `Updates`)
- `MinePortal/Services/Abstractions/{Domain}` → `MinePortal.Services.Abstractions.{Domain}` (one interface per file)
- `MinePortal/Services/{Domain}` → `MinePortal.Services.{Domain}` (implementations, including `Mock` and `Ui`)
- `MinePortal/ViewModels/{Shell,Pages,Dialogs,Items}` → `MinePortal.ViewModels.*`
- `MinePortal/Views/{Shell,Pages,Dialogs}` → `MinePortal.Views.*`

`MinePortal.Tests` mirrors ViewModels, Services, and Helpers. `GlobalUsings.cs` imports the model, service, and view-model namespaces so DI and most call sites do not need per-file usings.

After meaningful changes, run:

```bash
dotnet build MinePortal.sln -warnaserror
```

Run the test project only when changing tests, behavior already covered by tests, or when explicitly requested:

```bash
dotnet test MinePortal.sln -warnaserror
```

## Implemented systems

### Application shell and Home

- Shell nav: Home, Browse, Downloads, Settings (Home remains highlighted on detail/editor). Account opens from the header avatar/username.
- Design tokens in `Styles/Tokens.axaml` (type, spacing, radii, shadows); control styles use them. New UI strings go into all four `Assets/Localization/Strings.*.axaml` files.
- Home toolbar: Create + Browse packs primary; Import/Export menus (archive, Prism, plain game zip); shared `EmptyState` / `CrashPanel`.
- Instance detail: underline tabs (Overview / Content / Screenshots / Servers); row chrome; overview WebView.
- Instance editor: section rail; empty Vanilla + Forge/NeoForge/Fabric/Quilt; CF/MR content browser; Add files / drag-drop.
- Discover: CF/MR providers, category facets, Minecraft version / loader filters, infinite-scroll plus Load more.
- Native `.mineportal.zip`, plain game zip, Prism/MultiMC folder import/export.
- Prism import copies shared `meta/`, `libraries/`, and `versions/` into managed Minecraft + instance roots; bulk import accepts an `instances/` folder or launcher root.
- Pack icons: `IconUrl` + on-disk `IconPath` under `cache/icons/`.

### Minecraft engine and loaders

`CmlibMinecraftLauncherService` wraps CmlLib.Core: versions, installs, managed Java, sessions, vanilla/modded launch, Forge/NeoForge/Fabric/Quilt preparation, Java compatibility gating.

### CurseForge / Modrinth

- CF: search/install/repair/update (release-only update badges; repair re-applies overrides), content browser with deps, resource packs and shaders.
- MR: modpack search/install/update/repair, in-editor mods/RP/shaders with required deps, editor version switch/repair.
- Managed-file snapshots prune orphans after repair/version install.

### Downloads, Java, auth, diagnostics

- Download queue + history; cancel; ErrorBanner.
- Java discovery/install and pre-launch compatibility.
- Multi-account Microsoft auth with silent restore for settings `ActiveAccountId`; per-account sign-out/remove.
- Per-instance launch logs and dismissible crash UI.

### Screenshots, servers, self-update

Instance screenshots (thumbnail gallery on Detail) and `servers.dat`; launcher self-update reads the latest GitHub Release (`Constants.DefaultUpdateManifestUrl`, picks the `-win-x64.zip` asset and its sha256 digest); `updates/latest.json` is only kept current for 0.1.1 clients; Support opens GitHub Discussions.
Home supports pin / sort, bulk pack update check/install; instance editor content updates for managed mods; Discover debounce + live CF/MR categories; pack update channel (Release/Beta/Alpha).

### Cancellation / navigation

Page load / overview fetch CTS cancel on navigate-away. Pack repair and update keep running after leaving Home/detail/editor so progress stays on Downloads (cancel from Downloads or the page Cancel button while still on that page). External overview links open in the system browser.

## Validation

```bash
dotnet build MinePortal.sln -warnaserror
dotnet test MinePortal.sln -warnaserror
```

Close running MinePortal.exe if outputs are locked.

## Next priorities

Maintenance only (bugs, dependency bumps, releases). The plugin host was abandoned and removed.
