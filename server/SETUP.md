# Exemplar: Origins — Server setup

**Pack version 1.1.2 · Minecraft 1.20.1 · Fabric Loader 0.19.5**

The server mod list contains 130 pinned JARs. The client installer selects the 177 client-compatible JARs automatically. The full manifest contains 186 unique files across both environments.

This version adds Dungeons & Dragons Origins, including 17 new playable origins.

## 1. Install the server mods

For a host with custom file uploads, use Minecraft 1.20.1, Fabric Loader 0.19.5 and Java 17. Upload the 130 pinned server JARs to the server mods folder and apply the pack configuration. For Aternos, use the steps below; its library rejected Carpet, Carpet Extra, Chunky, Distant Horizons, Enhanced Turtle Items, KubeJS, Mixin Conflict Helper, TooManyOrigins and Ultimate Origins Utility Mod during your upload attempt. The full pack requires a host that accepts these custom mod files.


- In Aternos, select **Software → Fabric → 1.20.1** and select Fabric Loader 0.19.5 if offered.
- In **Content → Mods**, install the exact versions listed in `Exemplar Origins - Aternos Server Mods.csv`. Use the Filename and Version columns to compare the installed files.
- The public pack contains official Modrinth and CurseForge download links. Aternos accepts only mods in its content library. If an exact version is missing, resolve that dependency before opening the server or changing the published pack.
- Start once to generate mod configuration files, then stop the server before editing them. Check that the console completes startup without errors.

[Aternos mod installation](https://support.aternos.org/en/1047-install-mods-minecraft-java-edition) · [Mismatched mods](https://support.aternos.org/en/1024-mismatched-mods-minecraft-java-edition)

## 2. Import gameplay settings

The `.mrpack` contains the original pack's reviewed configuration overrides. Copy the gameplay and world-generation settings for installed server mods from `overrides/config/` into the server's `config/` directory where Aternos permits it. Important files include `origins_server.json`, Create's common and server configs, BetterEnd, BetterNether, BCLib, Mythic Metals, Mythic Upgrades, Croptopia, ServerCore, and the Origins add-on settings. Apply world-generation settings before creating the permanent world.

## 3. Multiplayer settings

- Enable **Fly** in Aternos Options so flying Origins can operate without vanilla movement kicks.
- Enable **Whitelist** and add all invited friends.
- For your planned mixed-account server, enable the Aternos access mode you selected and install **EasyAuth 3.5.2** before players join. Each player should register a unique server password following EasyAuth's login prompts. Protect administrator identities before inviting players.
- In `config/voicechat/voicechat-server.properties`, set `port=-1`. The released `.mrpack` includes this setting in its server override. Keep `bind_address` and `voice_host` empty for the default Aternos setup. For other hosts, set `port` to the UDP port assigned for Simple Voice Chat.

[Aternos server options](https://support.aternos.org/en/1095-the-options-of-your-server-explained) · [EasyAuth](https://modrinth.com/mod/easyauth/version/O4Rff5FA) · [Aternos voice chat setup](https://support.aternos.org/en/1029-install-voice-chat-mods-minecraft-java-edition)

## 4. Test before opening the world

- Connect two players using the Exemplar installer and verify origin selection and each player's login. Origins Cap has been removed following compatibility issues. Agree on unique choices manually if you still want one player per main origin.
- Check Simple Voice Chat, Bountiful, shops, Create machines and trains, graves and the End and Nether.
- Create a backup once the verified server is ready. If exploration causes lag, use Chunky to pre-generate a modest initial area while the server is running and monitor the server using Spark.
- Keep the Aternos installed versions and GitHub-published pack synchronized. Publish the new update manifest after the server is ready for the corresponding release.

The Aternos server itself has not been accessed or configured through this chat. Its exact catalog availability and the final two-player integration test still need verification.

Version 1.1.2 includes Voice Chat Interaction 1.0.5 on both client and server. Keep Simple Voice Chat 2.6.27 installed once.
