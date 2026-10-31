# MinePortal backlog

Items still open after the product-features slices (update feed, Discover UX, update channels / per-mod updates, Home pin/size, screenshots/drag-drop, a11y). See also [MINEPORTAL_HANDOFF.md](MINEPORTAL_HANDOFF.md).

## Product features

- Full i18n (Deutsch/Español/Français) — Settings currently English-only on purpose
- Home card drag-reorder (v1 is Pin + sort dropdown)
- Screenshot lightbox polish beyond open-file / reveal
- Publish signed release zips and bump `updates/latest.json` for real self-update packages

## Prism / import-export

- Prism export of shared launcher-level `meta/` / `libraries/` / `versions/`
- Preserve CF/MR project metadata on Prism import
- Prism icon import / backfill after import
- Import format version migration beyond v1
- More Prism edge cases: Java path from `instance.cfg`, duplicate names, partial shared-copy failure UX

## Residual gaps

- True OS-level plugin security sandbox (current “sandbox” is ALC enable/disable/unload only)
- Live MSAL / WebView end-to-end login tests (unit coverage uses fakes + redirect matcher)

## Tests still thin

- ViewModels: Modpacks, Settings, Downloads, Accounts, MainWindow, most of InstanceDetail
- Services: Navigation, dialogs, file picker, remote images, screenshots, plugins, Cmlib launcher, CF/MR search/install paths beyond existing update/repair tests
- Managed-file pruner tests
- Launch-log path edge cases
- Cancellation state transitions and partial-file cleanup (CF/MR/Downloads)
- Loader metadata mapping completeness checks

## Packaging / CI / docs polish

- User-facing docs beyond README
- Publish/installer/signing/multi-RID pipeline
- Coverlet coverage gates
- Cross-platform validation (Linux/macOS WebView, pickers, MSAL, packaging beyond WinExe)

## Security / hygiene

- Security review of DPAPI token store + WebView external links
- Production Microsoft client ID handling

## Performance

- Further cold-start work beyond current deferred Home DI
- Discover artwork load throttling
- Explicit per-request timeout policies beyond shared HttpClient timeout
