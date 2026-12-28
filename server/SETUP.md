# Exemplar: Origins — Server setup

## Pack 2.0.0 (Minecraft 1.21.1)

Minecraft 1.21.1 · NeoForge 21.1.269 · Java 21 or newer

- Players need pack 2.0.1. `Build-ServerUpload.ps1`, `server-mods.csv` and `exemplar_pack_check.json` in this folder are for 1.2.10 and do **not** work for 2.0.0. The 2.0.0 server files are made and uploaded by the owner's own tools.
- The pack file is not a server. It has client-only mods, and server-only mods such as EasyAuth and Ledger are not in it.
- Back up the world first. A world that was opened in 1.21.1 cannot be opened in 1.20.1 again.
- Update the server first, then publish the pack.

Everything below is for the old 1.2.10 server.

# Exemplar: Origins 1.2.10 — Server setup

Minecraft 1.20.1 · Fabric Loader 0.19.5 · Java 17

This lightweight revision has 170 manifest files, 160 client-compatible mods and 119 server mods, including Exemplar Auth Bridge.

## Before changing an existing server

Back up the world, player data, configs and mods. A fresh world is strongly recommended. Removing Create, Better End, Better Nether, Deeper and Darker and other content mods can remove blocks, items, entities and dimensions from existing saves. Restore the backup if needed.

## Install

1. Stop the server.
2. Use a clean mods folder for the 119 JARs in this upload. Do not overlay them on the old mod set, which would leave removed mods installed.
3. Apply the config folder from this upload. Keep a copy of any server-specific settings you need to restore, including the voice chat UDP port.
4. Exemplar Auth Bridge is included in mods/. Keep EasyAuth enabled and remove the earlier Origins packet allowlist entries if you added them. Clients do not need the bridge.
5. Start the server and check the console. Test premium and offline login, every Origins/Aspects layer and voice chat with the matching 1.2.10 client pack.

Extra Keybinds is included on the server because Aspects declares it as a dependency.

## Changes

Server update, December 25: replace `race-levels-0.2.0.jar` in the server's `mods` with [race-levels-0.2.1.jar](race-levels-0.2.1.jar) from this folder. It gives 2x race XP (`xp_rate` in `config/race_levels.properties`, or `/racelevel rate 2`) and lets Aarakocra fly in any armor. If the server has no `config/race_levels.properties` yet, the mod starts at 3x, so set the rate to 2. Players keep 0.2.0 from the pack, and `config/exemplar_pack_check.json` stays the same.

Next server update: replace `race-levels-0.2.1.jar` in the server's `mods` with [race-levels-0.2.2.jar](race-levels-0.2.2.jar), then restart. Keep only one race-levels file in `mods`. It shares race XP by damage, makes Captain Cornelia a race XP boss, lets players sleep for energy every 30 minutes, and fixes "Invalid player data" when joining. Players keep 0.2.0 from the pack.

Version 1.2.5 buffs the Elytrian launch. A running server needs this too: put `Elytrian-Buff.zip` in `world/datapacks`, or copy `kubejs/data` from a new server build, then restart.

Version 1.2.4 added Umbrellas and PneumonoCore. Add both JARs to the server.

Version 1.2.7 adds Aquamirae, Fragmentum, Race Levels, Frontier Border and Pack Check to the server. Pack Check reads `config/exemplar_pack_check.json` and stops players who are missing mods. Players need pack 1.2.7 or newer to join. Set `"enabled": false` in that file to turn the check off.

Frontier Border commands (operators): `/frontier map 15000 15000` sets the land sizes, `/frontier reset days 7` makes the Frontier new every 7 days at a restart, `/frontier reset off` stops it. Anything built in the Frontier is deleted by a reset.

Version 1.2.3 changed only client mods, so the server mods stay the same.

Version 1.2.2 removed Visual Workbench. Delete its JAR from the server too.

Removed Create and all its installed expansions, Better End, Better Nether, BCLib, Distant Horizons, Chipped, Handcrafted, Decorative Blocks, Twigs, BitsAndChisels, Kyanite Portals, Botany Pots, Botany Trees, Estrogen, 3D Skin Layers, Figura, and LambDynamicLights. Deeper and Darker was also removed because it requires Kyanite Portals. Athena and Cynosure were removed with their dependent mods. Bookshelf remains for Enchantment Descriptions.

The local Fabric loader check passed with the revised mod set and the separate Auth Bridge. A full world and multiplayer playtest remains necessary.

## Sit!

Sit! 1.2.4.7 and OtterLib 0.2.2.0 are included on the server. Right-click supported stairs, slabs or carpets, or use /sit. These mods are server-side only.
