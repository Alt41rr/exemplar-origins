# Exemplar: Origins

A Fabric 1.20.1 Origins SMP with Create, exploration, Bountiful, hardcore revival, social features, and multiplayer server utilities. Version 1.1.1 adds Dungeons & Dragons Origins with 17 new playable origins.

## Download

**[Exemplar: Origins 1.1.1 — Windows installer bundle](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/downloads/Exemplar.Origins.1.1.1.Windows.zip)**

[Modpack manifest (.mrpack)](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/packs/Exemplar.Origins.1.1.1.mrpack) · [Aternos setup](server/SETUP.md) · [Pinned server mod list](server/server-mods.csv)

1. Extract the installer bundle.
2. Create a dedicated Minecraft 1.20.1 / Fabric Loader 0.19.5 profile using Java 17 in your existing Minecraft launcher.
3. Close Minecraft and the launcher, open `Exemplar Origins.exe`, select that profile's game folder and install the pack.

The installer retrieves each pinned JAR from its official project download URL and verifies both SHA-1 and SHA-512. Optional background updates use Windows Task Scheduler to check the update manifest every five minutes and wait until Minecraft is closed. The installer records its managed mods and backs up replaced files.

The installer source is included in `source/`. The executable is unsigned. The release manifest contains configuration overrides and links to the upstream projects; third-party mod JARs are retrieved from their own hosting services.

## Server

Use the exact server mod versions listed in the CSV and follow the Aternos setup instructions. Shared gameplay configuration is included in the pack. Origins 1.10.0 is retained from the tested profile, and EasyAuth is server-side. Aternos rejected nine server mods during setup. Full-pack hosting requires a server that supports custom mod uploads. Multiplayer operation still requires testing on the actual server.

## Updating

Publish a new version of the `.mrpack` with a new `versionId`, matching the updated server. Verify its SHA-512 and byte size before changing `exemplar-update.json`. This update file is the permanent address used by installed clients.
