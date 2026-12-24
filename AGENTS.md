# Notes for AI agents and developers

Exemplar: Origins is a Minecraft 1.20.1 Fabric modpack with a Windows installer written in C#.

## How updates reach players

1. The owner uploads a new `.mrpack` to `packs/` on `main`.
2. `.github/workflows/publish-modpack.yml` runs `.github/scripts/publish_pack.py`, which checks the pack.
3. If every check passes, it updates `exemplar-update.json` (the update feed). **Changing that file on `main` is what sends an update to players.**
4. Installers with background updates on read the feed about every 5 minutes and update while Minecraft is closed.

## Publish a modpack

- The pack name must be exactly `Exemplar: Origins`.
- `versionId` inside the pack must be higher than the live one. The file name does not count.
- Upload one pack at a time. Do not edit `exemplar-update.json` by hand.
- If the server's mods change too, back up the world and update the server first.
- If the workflow stops with "Needs your OK", read the list. Fix the pack, or run the workflow by hand from the Actions tab and tick the box.
- An export from a normal game often loses server-only mods and adds unwanted config files. Start from the live pack when you can.

## Code map

- `source/Updates.cs`: reads the feed, runs background updates.
- `source/PackInstaller.cs`: checks, downloads and installs packs, with backup and rollback.
- `source/LiteMode.cs`: the Lite version. It holds the list of files Lite skips, the lighter video settings and the 4 GB memory limit. Only skip client-only files, or Lite players cannot join the server.
- `source/InstallerWindow.cs`, `source/GlassWizard.cs`: the installer window. The installer version is in `InstallerWindow.cs`.
- `source/LegacyFabricSetup.cs`, `source/LegacyLauncherSettings.cs`: add the `Exemplar Origins` version to Legacy Launcher and select it. The pack uses its own `exemplar-origins` folder. Other launchers still need a profile made by the player.
- `Build-Installer.ps1`: builds the EXE into `build/`. Test it, then copy it to `installer/`.
- `New-UpdateManifest.ps1`: makes the feed by hand. Only a fallback now.

The checks in `publish_pack.py` copy rules from `PackInstaller.cs` and `Updates.cs`. Change them together.

The skip list matches the start of file names. If a pack update renames one of those mods, update the list and build a new EXE. The background updater remembers Full or Lite in its `settings.json`.

## Known gaps

- The EXE cannot update itself. Players must download a new installer by hand.
- `server/Build-ServerUpload.ps1`, `server/SETUP.md` and `server/server-mods.csv` must be updated by hand for each version.
