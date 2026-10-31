# MinePortal handoff

This file describes the current project state and the next useful work. Keep it current, concise, and free of commit history or completed implementation plans.

## Project

MinePortal is a cross-platform Minecraft launcher built with:

- C# and .NET 9
- Avalonia UI
- CommunityToolkit.Mvvm
- MVVM and dependency injection
- JSON-backed local persistence

The application uses a monochrome, Home-centric Avalonia launcher (dark-first; green only for Ready/online). Shared UI tokens and controls (`PageHeader`, `EmptyState`, `ListRow`, `CrashPanel`, `SegmentedNav`) keep density consistent. The shell owns page titles; Home stays selected when viewing instance detail/editor. Home tiles are the primary surface for launch, manage, and crash recovery. Routine logs stay out of the normal flow; crash diagnostics appear only after a launch failure or non-zero game exit.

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

- Sidebar with MinePortal mark: Home, Discover, Downloads, Accounts, Settings (Home remains highlighted on detail/editor).
- Design tokens in `Styles/Tokens.axaml` (type, spacing, radii); control styles use them.
- Home toolbar: Create + Browse packs primary; Import/Export menus (archive, Prism, plain game zip); shared `EmptyState` / `CrashPanel`.
- Instance detail: `SegmentedNav` tabs (Overview / Content / Screenshots / Servers); list-row chrome; overview WebView.
- Instance editor: section rail; empty Vanilla + Forge/NeoForge/Fabric/Quilt; CF/MR content browser; Add files / drag-drop.
- Discover: CF/MR providers, category facets, load-more; filter card without duplicate shell title.
- Native `.mineportal.zip`, plain game zip, Prism/MultiMC folder import/export.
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

### Screenshots, servers, self-update, plugins

Instance screenshots and `servers.dat`; launcher self-update MVP; plugin host under `plugins/`.

### Cancellation / navigation

Page load / overview fetch CTS cancel on navigate-away. Pack repair and update keep running after leaving Home/detail/editor so progress stays on Downloads (cancel from Downloads or the page Cancel button while still on that page). External overview links open in the system browser.

## Validation

```bash
dotnet build MinePortal.sln -warnaserror
dotnet test MinePortal.sln -warnaserror
```

Close running MinePortal.exe if outputs are locked.

## Next priorities

1. Prism shared `meta/` import (libraries/versions into MinePortal’s managed Minecraft layout).
2. Bulk import of an entire Prism `instances/` root.
3. Discover infinite-scroll UX (beyond explicit Load more).
4. Deeper Discover filters (MC version / loader chips on Discover itself).

## Deferred work

Focused tests when touching the area:

- Launch-log path generation edge cases.
- Cancellation state transitions and partial-file cleanup.
- Loader metadata mapping completeness checks.
