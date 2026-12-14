# Klonk
Displays Final Fantasy XIV data on Phalanx-based VFD and Nixie devices.

![Klonk](https://i.imgur.com/zcmj0vy.png)

## Displayed Data
On start of the game, the plugin will automatically attempt to establish a connection with the serial device, but can be manually toggled with /klonk.

### In Combat
Displays your own HP in normal circumstances, until the selected target (or focus target if set) is casting a skill - then it will display the remaining time until that cast timer runs out.

### Outside of Combat
Displays the name of the selected target (or focus target), if there is one. With no target, the display falls back to the clock, drawn by PhalanxTray from its own time settings.

# Config options
None. Which device you have (and therefore how many tubes and whether it shows text) is set in the PhalanxTray app, which owns the serial port. The plugin reads that from the tray and adapts what it sends.

## How it talks to the device
The plugin does not open the serial port itself. It sends plain-text UDP messages to `127.0.0.1:11001`, and the [PhalanxTray](https://github.com/danskidb/PhalanxTray) app forwards them to the device. Messages look like `SENDDATA|FinalFantasyXIV|<text>`.

Text is sent raw: PhalanxTray folds it to the ASCII the display can render and fits it to the attached model's width. Each `SENDDATA` starts with a sub-mode: `Wildcard|<text>` for content the plugin manages (HP, cast timer, target name), or `Time` to have the tray draw its clock. On connect, and on each keepalive, the tray replies with `CAPS|FinalFantasyXIV|<tubes>|<text>` so the plugin knows whether to send a target name.

# Installing
In-game, open `/xlplugins` → Settings → Experimental → Custom Plugin Repositories, and add:

```
https://raw.githubusercontent.com/ddebruijne/Dalamud-Klonk/master/pluginmaster.json
```

Then search for Klonk in the plugin installer.

# Building & Testing
Requires the .NET 10 SDK. The project uses the official `Dalamud.NET.Sdk` (API level 15), so Dalamud's assemblies are pulled in automatically and no manual reference paths are needed.

- Build with `dotnet build Klonk/Klonk.csproj -c Release` (or compile in Visual Studio)
- Boot up FFXIV through XIVLauncher, open Dalamud settings, and add the output binary folder (`Klonk/bin/Release`) to dev plugin locations
- If the game runs, on recompile it will hot-reload
- Debug by attaching to the FFXIV process

Publishing is automatic. Every push to `master` builds the plugin, generates a version from the workflow run number, and refreshes a rolling `latest` release that `pluginmaster.json` points at. The manifest is committed back to the repo by the action, so Dalamud always offers the newest build. Nothing needs to be tagged or bumped by hand.
