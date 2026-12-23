# Exemplar: Origins 1.2.0 — Server setup

Use Java 17, Minecraft 1.20.1 and Fabric Loader 0.19.5. The server uses 110 pack mods plus Exemplar Auth Bridge 1.0.0.

## Assemble the server files

Download or clone this repository. In PowerShell, run the following from the repository folder.

    .\server\Build-ServerUpload.ps1

The script downloads the pinned server mods from the URLs in the .mrpack, verifies SHA-512, copies the server configuration and adds the Auth Bridge. It creates a new server-upload-1.2.0 folder. An existing output folder is never overwritten.

## Install on your host

1. Stop the server and back up the world, player data and configs. A fresh world is safest when upgrading from 1.1.2 because dimension and content mods were removed.
2. Replace the old mod set with the contents of the generated mods folder. Copy the generated config folder and restore your host-specific settings as needed.
3. Keep EasyAuth enabled. Remove any origins:choose_origin and origins:choose_random_origin entries previously added to config/EasyAuth/extended.conf. Keep the broad packet allowances disabled.
4. Set the Simple Voice Chat UDP port assigned by your host in config/voicechat/voicechat-server.properties.
5. Enable allow-flight in server.properties for flying Origins. Start the server and check the console.
6. Test a premium and an offline player through login, Aspect and Origin selection, and voice chat.

The Auth Bridge is server-only. Players install the 1.2.0 client pack. The bridge loaded successfully in an isolated Fabric check. Full multiplayer testing is still required.
