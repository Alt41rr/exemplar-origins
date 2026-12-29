# Notes for AI agents and developers

Exemplar: Origins is a Minecraft 1.21.1 NeoForge modpack with a Windows installer written in C#. Packs before 2.0.0 were for Minecraft 1.20.1 with Fabric.

## How updates reach players

1. The owner uploads a new `.mrpack` to `packs/` on `main`.
2. `.github/workflows/publish-modpack.yml` runs `.github/scripts/publish_pack.py`, which checks the pack.
3. If every check passes, it updates the update feed of that game version. **Changing a feed file on `main` is what sends an update to players.**
4. Installers with background updates on read the feed about every 5 minutes and update while Minecraft is closed.

There are two feeds, because installers before 1.7.0 cannot set up NeoForge:

| Feed | Packs | Read by |
|---|---|---|
| `exemplar-update-1.21.1.json` | Minecraft 1.21.1 with NeoForge | installer 1.7.0 and newer |
| `exemplar-update.json` | Minecraft 1.20.1 with Fabric, stays on 1.2.10 | installers before 1.7.0 |

`publish_pack.py` picks the feed from the versions inside the pack and refuses every other game or loader. **Never put a NeoForge pack in the old feed:** background updates would refuse it, but a player with the old installer could install it into the 1.20.1 folder by hand.

`"paused": true` in a feed stops updates and downloads from that feed. To pause, add it by hand. To go on, undo that change.

## Publish a modpack

- The pack name must be exactly `Exemplar: Origins`.
- `versionId` inside the pack must be higher than the live one. The file name does not count.
- Upload one pack at a time. Do not edit the feed files by hand, except to pause.
- If the server's mods change too, back up the world and update the server first.
- Background updates refuse a pack with another Minecraft or NeoForge version than the one the player installed. After such a change, every player must run the installer again.
- For a new Minecraft version: add a new feed, change `Minecraft`, `DefaultFeed` and `CurrentFeed` in `Updates.cs`, the names in `LegacyNeoForgeSetup.cs`, and `FEEDS` in `publish_pack.py`.
- If the workflow stops with "Needs your OK", read the list. Fix the pack, or run the workflow by hand from the Actions tab and tick the box.
- An export from a normal game often loses server-only mods and adds unwanted config files. Start from the live pack when you can.

## Code map

- `source/Updates.cs`: reads the feed, runs background updates.
- `source/PackInstaller.cs`: checks, downloads and installs packs, with backup and rollback. Mods that are not in the pack are deleted once the install has worked, both in the window and in background updates. If it fails, they are put back.
- `source/ModPatches.cs`: nine mods are not in the pack as changed copies. The pack has only our changes (`exemplar-patches.json` and `patches/`); the installer downloads the official mods and applies them. Launchers that import the `.mrpack` themselves skip this, so those mods are missing there. The same rules are in `publish_pack.py`.
- `source/LiteMode.cs`: the Lite version. It holds the list of files Lite skips, the lighter video settings and the 4 GB memory limit. Only skip client-only files, or Lite players cannot join the server.
- `source/InstallerWindow.cs`, `source/GlassWizard.cs`: the installer window. The installer version is in `InstallerWindow.cs`.
- `source/LegacyNeoForgeSetup.cs`, `source/LegacyLauncherSettings.cs`: run NeoForge's own installer, add the `Exemplar Origins 1.21.1` version to Legacy Launcher and select it. The pack uses its own `exemplar-origins-1.21.1` folder, so the old game stays.
- `source/LegacyFabricSetup.cs`: the same for the old 1.20.1 packs, with the `exemplar-origins` folder.
- Other launchers still need a profile made by the player.
- `Build-Installer.ps1`: builds the EXE into `build/`. Test it, then copy it to `installer/`.
- `New-UpdateManifest.ps1`: makes a feed by hand. Only a fallback now.

The checks in `publish_pack.py` copy rules from `PackInstaller.cs` and `Updates.cs`. Change them together.

The skip list matches the start of file names. If a pack update renames one of those mods, update the list and build a new EXE. The background updater remembers Full or Lite in its `settings.json`.

## Known gaps

- The EXE cannot update itself. Players must download a new installer by hand.
- `server/Build-ServerUpload.ps1`, `server/server-mods.csv` and `server/exemplar_pack_check.json` are for the old 1.20.1 pack. Nothing in this repo builds the 1.21.1 server yet.
