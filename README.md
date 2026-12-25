# Exemplar: Origins

A lightweight, Origins-focused Minecraft Java 1.20.1 survival pack for Fabric Loader 0.19.5. Explore 17 Dungeons & Dragons-inspired origins, choose an Aspect, and play with voice chat.

**[Full list of changes](CHANGES.md)**

Version 1.2.10 added Arcane Archive. Version 1.2.9 removed Inventory Profiles Next and its library libIPN. Version 1.2.8 removed Punchy and Punchy Moves. Version 1.2.7 added race levels (press U in the game), Settle Land and the Frontier, Aquamirae, and a check that every player has the right mods. Version 1.2.6 removed LyricsPlus. Version 1.2.5 buffed the Elytrian launch (12 second cooldown, about 40 blocks high). Version 1.2.4 added Umbrellas and its library PneumonoCore. Version 1.2.3 added Distant Horizons, Punchy, Punchy Moves and LyricsPlus, plus an optional shader and resource pack, and removed Enhanced Block Entities. Version 1.2.2 removed Visual Workbench. Version 1.2.1 added Sit! and its required dependency OtterLib as server-side mods. Version 1.2.0 removed Create and its expansions, Better End, Better Nether, Distant Horizons, several decoration mods, and other optional content. The client pack contains 157 mods. The server uses 113 pack mods plus the included Exemplar Auth Bridge.

## Download

**[Download the Windows installer v1.5.0](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/installer/Exemplar.Origins.exe)**

[Modpack (.mrpack)](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/packs/Exemplar.Origins.1.2.10.mrpack) · [Server setup](server/SETUP.md) · [Server mod list](server/server-mods.csv)

Close Minecraft and its launcher, then open the installer. It downloads the latest modpack for you. With Legacy Launcher, it adds a version named Exemplar Origins and selects it. With other launchers, first make a profile with Minecraft 1.20.1 and Fabric 0.19.5. Keep background updates ticked to get new versions automatically.

**Lite version:** for PCs with 8 GB of memory. Choose Full or Lite before you install. Lite leaves out Distant Horizons, Iris, the shader pack, Visuality, Animatica and FabricSkyboxes with its add-on. It also lowers the video settings. With the automatic Legacy Launcher setup, Minecraft uses up to 4 GB of memory. Lite players join the same server and get the same updates. To switch, run the installer again.

The EXE is unsigned. Its C# source is in source/. Third-party mods are downloaded from their pinned project URLs.

## Server

Use Java 17, Minecraft 1.20.1 and Fabric Loader 0.19.5. Follow [Server setup](server/SETUP.md) to assemble the server files and install the included server-only Auth Bridge. The bridge has been loader-tested; multiplayer login still needs testing on your host.

**Back up your world before upgrading.** Removing content and dimension mods can remove existing blocks, items, entities and dimensions. A fresh world is safest.

## Updates

The installer checks the [update manifest](exemplar-update.json) when background updates are enabled and Minecraft is closed. Version 1.4.2 skips older releases during background checks. Version 1.4.4 shows a Windows notification with the mods that changed. Version 1.5.0 adds the Lite version. The installer does not update itself, so download it again to get a new one.

To publish a modpack, upload one `.mrpack` with a higher version to `packs/`, then check the Actions tab. See [AGENTS.md](AGENTS.md).
