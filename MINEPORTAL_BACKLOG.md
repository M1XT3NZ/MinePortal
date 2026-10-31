# MinePortal backlog

Items still open after the launcher-update / auth / Java / plugins slice. See also [MINEPORTAL_HANDOFF.md](MINEPORTAL_HANDOFF.md).

## Product features

- Host a real public launcher update `latest.json` feed (and point Settings at it)
- Install available pack updates for the user’s library (user action / optional bulk install with confirms)
- Per-mod / content updates inside an instance (not only pack-level)
- Bulk install for packs that already have update badges
- CurseForge beta/alpha update channel choice (release-only today)
- Live CurseForge/Modrinth category taxonomies instead of hardcoded lists
- Discover debounce-as-you-type (Enter search already shipped)
- Home pin / custom pack sort
- Full i18n (Deutsch/Español/Français) — Settings currently English-only on purpose
- Real Support URL wired into UI (still `mineportal.local` placeholder)
- Accessibility: AutomationProperties, AccessKeys, WebView alternatives
- Screenshot thumbnail gallery pipeline
- Drag-drop outside the instance editor content card
- Full instance size scan on large packs (editor currently defers)

## Prism / import-export

- Prism export of shared launcher-level `meta/` / `libraries/` / `versions/`
- Preserve CF/MR project metadata on Prism import
- Prism icon import / backfill after import
- Import format version migration beyond v1
- More Prism edge cases: Java path from `instance.cfg`, duplicate names, partial shared-copy failure UX

## Residual gaps from this slice

- True OS-level plugin security sandbox (current “sandbox” is ALC enable/disable/unload only)
- Live MSAL / WebView end-to-end login tests (unit coverage uses fakes + redirect matcher)
- Hosted production update feed beyond the Settings URL placeholder

## Tests still thin

- ViewModels: Modpacks, Settings, Downloads, Accounts, MainWindow, most of InstanceDetail
- Services: Navigation, dialogs, file picker, remote images, screenshots, plugins, Cmlib launcher, CF/MR search/install paths beyond existing update/repair tests
- Managed-file pruner tests
- Launch-log path edge cases
- Cancellation state transitions and partial-file cleanup (CF/MR/Downloads)
- Loader metadata mapping completeness checks

## Packaging / CI / docs polish

- LICENSE and user-facing docs beyond README
- Publish/installer/signing/multi-RID pipeline
- Coverlet coverage gates
- Cross-platform validation (Linux/macOS WebView, pickers, MSAL, packaging beyond WinExe)

## Security / hygiene

- Security review of DPAPI token store + WebView external links
- Production Microsoft client ID handling
- Drop unused placeholder constants / dead preview code

## Performance

- Further cold-start work beyond current deferred Home DI
- Discover artwork load throttling
- Explicit per-request timeout policies beyond shared HttpClient timeout
