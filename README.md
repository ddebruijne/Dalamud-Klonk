# Klonk
Displays Final Fantasy XIV data on Phalanx-based VFD and Nixie devices.

![Klonk](https://i.imgur.com/zcmj0vy.png)

## Displayed Data
On start of the game, the plugin will automatically attempt to establish a connection with the serial device, but can be manually toggled with /klonk.

### In Combat
Displays your own HP in normal circumstances, until the selected target (or focus target if set) is casting a skill - then it will display the remaining time until that cast timer runs out.

### Outside of Combat
Displays your own HP, or the name of the selected target if the serial device supports displaying text. This can be anything from a player character to an NPC or a destination point.

# Config options
- Define COM port
- Amount digits 0-10
- Whether serial device supports text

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

To publish a release, bump `<Version>` in `Klonk/Klonk.csproj`, update `AssemblyVersion` and the `DownloadLink*` URLs in `pluginmaster.json` to the new tag, then push a tag matching the version (for example `v1.0.0.0`). The release workflow builds the plugin, attaches `latest.zip` to a GitHub Release, and Dalamud picks it up from the manifest.
