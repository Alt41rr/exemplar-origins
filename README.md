# Exemplar: Origins

A Fabric 1.20.1 Origins SMP with Create, exploration, Bountiful, hardcore revival, social features, and multiplayer server utilities. Version 1.1.1 adds Dungeons & Dragons Origins with 17 new playable origins.

## Download

**[Exemplar: Origins 1.1.1 — Windows installer bundle](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/downloads/Exemplar.Origins.1.1.1.Windows.zip)**

[Standalone Windows EXE](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/installer/Exemplar.Origins.exe) · [Modpack manifest (.mrpack)](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/packs/Exemplar.Origins.1.1.1.mrpack) · [Server setup](server/SETUP.md) · [Pinned server mod list](server/server-mods.csv)

1. Extract the bundle. Create a dedicated Minecraft 1.20.1 / Fabric Loader 0.19.5 profile using Java 17 in your preferred Minecraft launcher.
2. Close Minecraft and the launcher, then open `Exemplar Origins.exe`. Begin the setup wizard using the bundled pack or download the latest release.
3. Choose your launcher and select a compatible instance. Browse to the game folder and confirm its versions if it is missing from the list.
4. Review your choices and select whether to enable background updates.
5. Install the pack. Once the progress screen confirms completion, start the same Fabric profile from your launcher.

The installer also supports a local `.mrpack` file. It retrieves each pinned JAR from its official project download URL, verifies SHA-1 and SHA-512, records its managed mods, and backs up replaced files.

Optional background updates use Windows Task Scheduler to check the update manifest every five minutes and wait until Minecraft is closed. The installer settings can enable or disable the task.

The EXE is unsigned, and the C# installer source is included in `source/`. Third-party mod JARs are retrieved from their own hosting services.

## Server

Use the 129 pinned server mod versions listed in the CSV and follow the server setup instructions. Shared gameplay configuration is included in the pack. Origins 1.10.0 is retained from the tested profile, and EasyAuth runs server-side. Aternos rejected nine server mods during setup. Full-pack hosting requires a server that supports custom mod uploads. Multiplayer operation still requires testing on the actual server.

## Updating

Publish a new version of the `.mrpack` with a new `versionId`, matching the updated server. Verify its SHA-512 and byte size before changing `exemplar-update.json`. This update file is the permanent address used by installed clients.

## Installer appearance

Installer 1.2.0 uses a sepia palette, rounded controls, glass-style highlights, and an original crescent-and-star emblem. Supported Windows 11 systems use a native Acrylic frame. Other systems use the opaque theme. Download the latest EXE to get the new appearance.
