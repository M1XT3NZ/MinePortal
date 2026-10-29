# MinePortal handoff

This file describes the current project state and the next useful work. Keep it current, concise, and free of commit history or completed implementation plans.

## Project

MinePortal is a cross-platform Minecraft launcher built with:

- C# and .NET 9
- Avalonia UI
- CommunityToolkit.Mvvm
- MVVM and dependency injection
- JSON-backed local persistence

The application uses a monochrome, library-focused launcher interface. The selected or most recent instance is the primary action, routine logs stay out of the normal flow, and crash diagnostics appear only after a launch failure or non-zero game exit.

## Architecture rules

- Keep business logic out of Views and code-behind.
- Keep UI state and commands in ViewModels.
- Put external functionality behind service interfaces.
- Keep models simple and serializable.
- Keep CmlLib.Core isolated behind MinePortal services; Views and ViewModels must not reference it.
- Keep CurseForge functionality separate from generic instance management.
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

### Application shell and instance library

- Avalonia MVVM application shell and navigation.
- Home, Library, Discover, Downloads, Accounts, and Settings flows.
- Vanilla instance creation and editing.
- Instance create/edit uses a dedicated editor page opened from Library, Home tiles, and the shell add button.
- The editor is a sectioned instance hub: Overview, Mods & Content, Java & Performance, and Version & Pack. It keeps save/back actions in a persistent header with inline validation and an unsaved-changes indicator.
- Overview shows instance identity, size, mod/world counts, last-played state, game directory, duplication, repair, and a guarded delete action.
- Mods & Content lists installed mods, resource packs, shader packs, and worlds from the instance folder. Items can be enabled/disabled (files and folders are renamed with a `.disabled` suffix), deleted after confirmation, and revealed in the file manager.
- Java & Performance offers system-aware memory presets, Java runtime discovery, manual Java selection, JVM arguments, and window-size presets.
- Existing-instance edits include an instance picker so the editor can switch to another installed instance without returning to Library. Switching with unsaved changes asks for confirmation.
- CurseForge modpack edits replace the writable Minecraft version picker with a read-only locked version and let you pick another CurseForge file version to upgrade or downgrade on save.
- The instance editor is its own page; the Library sidebar item is not selected while editing.
- Library keeps list + quick actions; detailed settings live on the editor page.
- Instance duplication and deletion.
- Per-instance game directory, memory, Java path, JVM arguments, and window size.
- Native folder selection for instance and global Minecraft directories.
- Native executable selection for per-instance and global Java paths.
- Discover page with CurseForge artwork, image-led results, selected-pack details, and loading/empty/error states.
- JSON persistence for launcher settings and instances.
- Nonfunctional Import/Export controls are intentionally hidden until the feature is implemented.

### Minecraft engine and loaders

`CmlibMinecraftLauncherService` wraps CmlLib.Core and provides:

- Minecraft version listing and metadata installation.
- Game file installation.
- Managed Java runtime installation.
- Authenticated and offline sessions.
- Vanilla and modded process construction and launch.
- Forge, NeoForge, Fabric, and Quilt preparation.
- Per-instance launch arguments and settings.

Forge and NeoForge use their official installers when required. Fabric and Quilt use loader profile metadata. CurseForge loader mapping and launch preparation are already working and should be changed only to fix observed failures.

### CurseForge

`CurseForgeService` provides:

- Official API-backed modpack search.
- Modpack archive download and manifest parsing.
- Overrides extraction.
- Required-file downloads with bounded parallelism.
- Loader detection for Forge, NeoForge, Fabric, and Quilt.
- Installed-pack repair.
- Compatible update detection and installation.
- Update backups.
- Manifest and managed-file snapshots.
- Removal of obsolete managed mods while preserving user-added files.
- Persisted CurseForge project, file, loader, and update metadata.

Install, repair, and update operations are cancellable. Downloads write to temporary partial files and replace their destination only after successful completion.

### Downloads

- Live in-memory download queue for active operations only.
- Task and byte progress reporting.
- Aggregate current speed.
- Cancellation from the Downloads page.
- Cancellation propagation into Minecraft installs, runtime installs, loader installers, CurseForge archives, and parallel mod downloads.
- Cancelled external loader installer processes are terminated.
- Persisted download history for useful terminal operations (Minecraft install, Java runtime install, CurseForge install/update/repair). Ephemeral launch and metadata prep ops stay live-only.
- History stored in `config/download-history.json`, capped, clearable, and shown separately from the active queue.
- Downloads page keeps routine progress on active items and omits the old always-on logs dump.

### Java

- Windows, macOS, and Linux discovery.
- `JAVA_HOME`, `PATH`, common installation paths, and MinePortal-managed runtimes.
- Java major-version detection and recommendation.
- Managed runtime installation.
- Manual executable selection.
- Runtime installation cancellation.

Version-specific Java requirement validation and richer installation UX remain open.

### Authentication

- Microsoft OAuth through MSAL and an embedded login view.
- Silent account restoration.
- Logout.
- Authenticated Minecraft sessions.
- Offline fallback when no valid account is available.
- Accounts page shows signed-in profile state, session details, and a Minecraft head avatar when the profile UUID can be resolved.

Still open:

- OS credential storage for refresh tokens.
- Multi-account support and account switching.
- Better interactive cancellation and error presentation.

### Diagnostics

- Per-instance launch logs under the instance `logs` directory.
- Latest-log discovery.
- Likely-error extraction.
- Open-log and copy-error actions.
- Crash diagnostics shown only when launch fails or the game exits non-zero.

Routine launch logs should remain hidden during normal use.

## Validation and known working behavior

The current code builds with:

```text
0 warnings
0 errors
```

The last relevant test-suite result was twenty-two passing tests with no warnings or errors. Tests cover launch-log reading/error extraction, CurseForge metadata persistence/compatibility, instance content scanning/toggling/deletion, instance editor initialization, download history persistence/classification/clearing, and existing view-model behavior. No test run is required for unrelated UI or service work.

Previously validated locally:

- Vanilla launch.
- Forge launch.
- NeoForge launch.
- Fabric launch.
- Quilt launch.
- CurseForge repair and updates.
- Microsoft authentication and offline fallback.
- Managed Java runtime installation.

Avoid repeating launch smoke tests unless one of these systems changes or a concrete failure needs diagnosis.

## Next priorities

1. Implement real instance import/export with format validation and native pickers.
2. Add version-specific Java compatibility validation before launch.
3. Move Microsoft refresh-token storage to OS credential storage and then add multi-account support.
4. Add Modrinth support through a separate provider service that reuses generic instance and download infrastructure.
5. Add a mod browser/installer inside the instance content section instead of file-only management.

## Deferred work

Only add or run focused tests when working on the corresponding behavior:

- Managed-file cleanup.
- Loader metadata mapping and completeness checks.
- CurseForge update filtering and repair snapshots.
- Launch-log path generation.
- Cancellation state transitions and partial-file cleanup.

Longer-term backlog:

- Resource-pack and shader-pack management.
- Prism/MultiMC import.
- Better progress grouping and empty states.
- Launcher self-update support.
- Screenshots and multiplayer server management.
- Plugin system.
