# TrailerLiveries 0.1.0

A MelonLoader add-on for TestTrailer 0.0.38 in Over the Hill.

## Install and try it

1. Place `TrailerLiveries.dll` beside `TestTrailer.dll` in the game's `Mods` folder. Restart the game.
2. Enter driving mode and spawn your trailer with TestTrailer's usual control (default **T**).
3. Press **]** to cycle your own hitched or parked trailer. The HUD shows the size and design name. The order is factory sand, chalk white, brick red, forest green, graphite, sand stripes, then the artist PNGs for that size. After the last design, the cycle returns to factory sand.
4. To change the key, set `CycleKey` under `[TrailerLiveries]` in `UserData/MelonPreferences.cfg`. The default Unity Input System key name is `RightBracket`.

The add-on remembers the last selection for each size during the current game session, including when TestTrailer rebuilds the body. Each game launch starts with the factory finish. In co-op, the paint change is visible locally to the player who makes it.

## Add artist PNGs

Drop an exported PNG from the artist kit into the matching size folder. For example, a design named Rally can have these three files under the game directory.

```text
UserData/TrailerLiveries/S/Rally.png
UserData/TrailerLiveries/M/Rally.png
UserData/TrailerLiveries/L/Rally.png
```

One file is enough to add a design for one size. The mod creates the folders on first launch. It lists PNGs by filename after the six built-ins. Press **]** to discover new files. To see an edit to the current design, cycle away and back. The game window must have focus and driving controls must be active.

Use the matching UV0 and export an sRGB RGBA PNG at 2048 × 2048. Smaller square PNGs also work. Transparent pixels preserve each part's factory color, opaque pixels supply the artwork, and partial alpha blends the two. Export only the artwork layer. Keep guides, AO, and base-color references out of the PNG. Glass and lamp lenses keep their original materials. A PNG that cannot be loaded is skipped, and the filename and reason appear in the MelonLoader log.

## Build

The add-on targets .NET 6 and uses the MelonLoader 0.7.3 package. Supply the path to the game's generated MelonLoader interop assemblies.

```sh
dotnet build TrailerLiveries.csproj -c Release -p:Il2CppAssemblies="/path/to/MelonLoader/Il2CppAssemblies"
```

The three stripe overlays are embedded in the DLL. The adapter in `TrailerBridge.cs` reads the local owner's model, material slots, UVs, and driving input gate from TestTrailer 0.0.38. Recheck those members when upgrading the base mod.
