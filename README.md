# Exemplar: Origins

A lightweight, Origins-focused Minecraft Java 1.20.1 survival pack for Fabric Loader 0.19.5. Explore 17 Dungeons & Dragons-inspired origins, choose an Aspect, and play with voice chat.

Version 1.2.1 adds Sit! and its required dependency OtterLib as server-side mods. Version 1.2.0 removed Create and its expansions, Better End, Better Nether, Distant Horizons, several decoration mods, and other optional content. The client pack contains 152 mods. The server uses 112 pack mods plus the included Exemplar Auth Bridge.

## Download

**[Exemplar: Origins 1.2.1 — Windows installer bundle](https://github.com/Alt41rr/exemplar-origins/raw/refs/heads/main/downloads/Exemplar.Origins.1.2.2.Windows.rar)**

[Standalone installer v1.4.3](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/installer/Exemplar.Origins.exe) · [Modpack (.mrpack)](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/packs/Exemplar.Origins.1.2.1.mrpack) · [Server setup](server/SETUP.md) · [Server mod list](server/server-mods.csv)

Extract the bundle, close Minecraft and its launcher, and open Exemplar Origins.exe. Choose a dedicated game profile. Legacy Launcher users can select automatic Fabric setup and browse for their launcher executable or Minecraft game folder. The installer verifies downloaded mods and can enable background updates.

The EXE is unsigned. Its C# source is in source/. Third-party mods are downloaded from their pinned project URLs.

## Server

Use Java 17, Minecraft 1.20.1 and Fabric Loader 0.19.5. Follow [Server setup](server/SETUP.md) to assemble the server files and install the included server-only Auth Bridge. The bridge has been loader-tested; multiplayer login still needs testing on your host.

**Back up your world before upgrading.** Removing content and dimension mods can remove existing blocks, items, entities and dimensions. A fresh world is safest.

## Updates

The installer checks the [update manifest](exemplar-update.json) when background updates are enabled and Minecraft is closed. Version 1.4.2 skips older releases during background checks.
