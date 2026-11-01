# Prism / MultiMC import and export

MinePortal can move instances to and from Prism Launcher and MultiMC-style folder layouts from **Home** → **Import** / **Export** menus.

## Import one instance folder

Choose **Import** → **Prism/MultiMC instance folder** and select a single instance directory (the folder that contains `instance.cfg` or equivalent instance metadata).

MinePortal copies instance data into its managed library and, when present, shared Prism assets under the launcher root (`meta/`, `libraries/`, `versions/`) into MinePortal’s Minecraft and instance storage.

## Bulk import

Choose **Import** → **Prism/MultiMC instances folder** and select either:

- The `instances/` directory, or
- The Prism/MultiMC launcher root (parent of `instances/`).

Each recognized instance is imported; the status line reports how many succeeded.

## Export to Prism / MultiMC

1. Select an instance on Home.
2. Choose **Export** → **Prism/MultiMC instance folder**.
3. Pick an empty or target folder.

MinePortal writes a Prism/MultiMC-compatible instance folder you can point Prism or MultiMC at.

## Other import/export formats

Home also supports **`.mineportal.zip`**, plain game zips, and archive export. Use those when sharing with other MinePortal installs rather than Prism/MultiMC.
