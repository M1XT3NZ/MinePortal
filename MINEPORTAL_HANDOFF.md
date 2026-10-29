# MinePortal handoff

This file describes the current project state and the next useful work. Keep it current, concise, and free of commit history or completed implementation plans.

## Project

MinePortal is a cross-platform Minecraft launcher built with:

- C# and .NET 9
- Avalonia UI
- CommunityToolkit.Mvvm
- MVVM and dependency injection
- JSON-backed local persistence

The application uses a monochrome, Home-centric launcher interface. Home tiles are the primary surface for launch, manage, and crash recovery. Routine logs stay out of the normal flow; crash diagnostics appear only after a launch failure or non-zero game exit.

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

- Sidebar: Home, Discover, Downloads, Accounts, Settings (Play and Library pages removed).
- Home lists instance tiles with play/edit, import/export/create toolbar actions, and per-tile CurseForge update/repair/delete/open-folder actions.
- Home shows dismissible crash/Java recovery after launch failure or non-zero exit.
- Instance create/edit uses a dedicated editor page opened from Home tiles and the shell add button; editor back navigates to Home.
- The editor is a sectioned instance hub: Overview, Mods & Content, Java & Performance, and Version & Pack.
- Overview shows identity, size, content counts, duplication, repair, and guarded delete.
- Mods & Content lists mods, resource packs, shader packs, and worlds with enable/disable, delete, reveal, and a CurseForge mod browser/installer for the Mods category.
- Java & Performance offers memory presets, Java discovery, manual Java selection, compatibility warnings, matching-runtime install CTA, JVM arguments, and window presets.
- Import / Export for MinePortal-native `.mineportal.zip` archives (instance.json + minecraft/ game dir) lives on Home.
- Instance duplication and deletion.
- Discover supports CurseForge and Modrinth providers with artwork-led results.
- Installed CurseForge/Modrinth packs persist `IconUrl` on the instance; Home PackTiles load remote artwork (initials fallback for vanilla/legacy).

### Minecraft engine and loaders

`CmlibMinecraftLauncherService` wraps CmlLib.Core and provides version listing, installs, managed Java runtimes, authenticated/offline sessions, vanilla and modded launch, and Forge/NeoForge/Fabric/Quilt preparation. Launch is gated by version-specific Java compatibility checks (`IJavaCompatibilityService`).

### CurseForge

Search, install, repair, update, parallel required-file downloads, loader mapping, and in-editor individual mod search/install into an instance `mods/` folder.

### Modrinth

Separate `IModrinthService`: modpack search, version listing, `.mrpack` install (overrides + mod downloads), and `CreateModrinthInstanceAsync` with Modrinth metadata on instances. Discover provider switch selects CurseForge or Modrinth. Update/repair parity with CurseForge remains a follow-up.

### Downloads

- Live active queue plus persisted history (`config/download-history.json`) for useful terminal ops.
- Cancellation from Downloads; ephemeral launch/metadata prep is not persisted.

### Java

- Discovery, major-version probing, managed runtime install, and pre-launch compatibility validation against CmlLib version Java requirements.
- Home and the instance editor surface failures and can install a matching runtime.

### Authentication

- Microsoft OAuth through MSAL and an embedded login view.
- JE/MSAL account cache protected via `ISecureTokenStore` (Windows DPAPI; portable AES fallback elsewhere) with migration from plaintext `accounts.json`.
- Multi-account registry: list, set active, remove, and add via Accounts page.
- Authenticated sessions with offline fallback.
- Active account id stored in launcher settings.

### Diagnostics

Per-instance launch logs, likely-error extraction, and crash UI on Home only after failure or non-zero exit.

## Validation and known working behavior

The current code builds with:

```text
0 warnings
0 errors
```

The last relevant test-suite result was twenty-four passing tests with no warnings or errors. Tests cover launch-log reading/error extraction, CurseForge metadata persistence/compatibility (including `IconUrl`), instance content scanning/toggling/deletion, instance editor initialization, download history persistence, instance import/export round-trip/validation, and Home delete confirmation.

Previously validated locally:

- Vanilla / Forge / NeoForge / Fabric / Quilt launch.
- CurseForge repair and updates.
- Microsoft authentication and offline fallback.
- Managed Java runtime installation.

## Next priorities

1. Modrinth update/repair parity with CurseForge.
2. Local on-disk icon cache for instance tiles (`IconPath`).
3. Richer multi-account silent restore for non-default JE accounts.
4. Better interactive cancellation and dismissible error banners.
5. Dependency-aware mod installs in the content browser.
6. Prism/MultiMC import (still deferred from foreign formats).

## Deferred work

Only add or run focused tests when working on the corresponding behavior:

- Managed-file cleanup.
- Loader metadata mapping and completeness checks.
- CurseForge update filtering and repair snapshots.
- Launch-log path generation.
- Cancellation state transitions and partial-file cleanup.

Longer-term backlog:

- Resource-pack and shader-pack remote browsing.
- Prism/MultiMC import.
- Better progress grouping and empty states.
- Launcher self-update support.
- Screenshots and multiplayer server management.
- Plugin system.
