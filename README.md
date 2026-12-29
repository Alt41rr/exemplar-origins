# Exemplar: Origins

A lightweight, Origins-focused Minecraft Java 1.21.1 survival pack for NeoForge 21.1.269. Explore 17 Dungeons & Dragons-inspired origins, choose an Aspect, and play with voice chat.

**[Full list of changes](CHANGES.md)**

**Version 2.0.0 moves the pack to Minecraft 1.21.1 and NeoForge.** It adds Create, Create Aeronautics and Farmer's Delight, and removes Croptopia and Arcane Archive. It needs installer 1.7.0: older installers cannot do this update. The client pack contains 178 mods.

Older versions, for Minecraft 1.20.1: Version 1.2.10 added Arcane Archive. Version 1.2.9 removed Inventory Profiles Next and its library libIPN. Version 1.2.8 removed Punchy and Punchy Moves. Version 1.2.7 added race levels (press U in the game), Settle Land and the Frontier, Aquamirae, and a check that every player has the right mods. Version 1.2.6 removed LyricsPlus. Version 1.2.5 buffed the Elytrian launch (12 second cooldown, about 40 blocks high). Version 1.2.4 added Umbrellas and its library PneumonoCore. Version 1.2.3 added Distant Horizons, Punchy, Punchy Moves and LyricsPlus, plus an optional shader and resource pack, and removed Enhanced Block Entities. Version 1.2.2 removed Visual Workbench. Version 1.2.1 added Sit! and its required dependency OtterLib as server-side mods. Version 1.2.0 removed Create and its expansions, Better End, Better Nether, Distant Horizons, several decoration mods, and other optional content.

## Download

**[Download the Windows installer v1.9.0](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/installer/Exemplar.Origins.exe)**

[Modpack (.mrpack)](https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/packs/Exemplar.Origins.2.0.3.mrpack) · [Server setup](server/SETUP.md) · [Server mod list](server/server-mods.csv)

Close Minecraft and your launcher, open the installer, and press **Install**. It finds your launcher by itself. With Legacy Launcher it also sets up NeoForge and selects Exemplar Origins 1.21.1 for you. With other launchers, first make a new profile named Exemplar with Minecraft 1.21.1 and NeoForge 21.1.265 or newer (21.1.269 is best). Do not only import the modpack file: nine mods are finished by the installer and would be missing.

**Old mods:** the installer puts in the mods the server needs and takes out every other mod. In a folder it has installed to before, old mods are deleted. The first time in a folder, or in a shared .minecraft folder, they are moved to a backup folder. Worlds, screenshots and settings stay.

**Coming from 1.20.1:** the old installer and its background updates cannot do this update, so download the new installer once. With Legacy Launcher, your old game stays in its own folder, and your settings and server list are copied. With other launchers, do not choose your old 1.20.1 profile.

**Using a profile that already has mods:** mods that are not in the pack are moved to a `pack-backup` folder inside the profile, so you can take one back. Worlds, screenshots and the server list stay. Every pack update does this too, including with mods you added yourself.

**Lite version:** for PCs with 8 GB of memory. Choose Full or Lite before you install. Lite leaves out Distant Horizons, Iris, the shader pack, Visuality, Animatica and Nuit with its add-on. It also lowers the video settings. With the automatic Legacy Launcher setup, Minecraft uses up to 4 GB of memory. Lite players join the same server and get the same updates. To switch, run the installer again.

The EXE is unsigned. Its C# source is in source/. Third-party mods are downloaded from their pinned project URLs.

## Server

The server needs Minecraft 1.21.1 and NeoForge 21.1.269. See [Server setup](server/SETUP.md).

**Back up your world before upgrading.** Removing content and dimension mods can remove existing blocks, items, entities and dimensions. A fresh world is safest.

## Updates

The installer checks the [update manifest](exemplar-update-1.21.1.json) when background updates are enabled and Minecraft is closed. Version 1.4.2 skips older releases during background checks. Version 1.4.4 shows a Windows notification with the mods that changed. Version 1.5.0 adds the Lite version. Version 1.6.0 can install into a profile that already has mods. Version 1.7.0 sets up NeoForge and reads its own update manifest. Version 1.8.0 has one screen with one Install button and deletes old mods. Version 1.9.0 deletes old mods in every game folder you choose, not only in its own. Installers before 1.7.0 keep reading the [old one](exemplar-update.json), which stays on 1.2.10 for Minecraft 1.20.1. The installer does not update itself, so download it again to get a new one.

To publish a modpack, upload one `.mrpack` with a higher version to `packs/`, then check the Actions tab. See [AGENTS.md](AGENTS.md).
