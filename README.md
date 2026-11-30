# FS22 Mod Sorter

A small Avalonia desktop app for managing a large Farming Simulator 22 mods folder.
The in-game mod list becomes unusable with hundreds of mods; this tool indexes them by
**real store category**, lets you search/filter, and enables or disables mods by moving
their zips in and out of the game's `mods` folder.

## Features

- Scans `mods\` and a disabled-mods folder (default `mods_disabled\`)
- Reads `modDesc.xml` for title/author/version and the mod's store XMLs for `<category>`
  (tractors, trailers, sheds, productionPoints, …), plus map/script detection
- Fast: ~1000 mods indexed in about a second; cached next to the executable
- Search, category filter, sorting (title, category, size, enabled state, save membership)
- **Preview pane**: the mod's shop image (or mod icon) plus its `modDesc.xml` description
  for the selected row; DDS images (BC1–BC7) are decoded in-process, no external tools
- Checkbox enable/disable: moves zips between the two folders (no deletion)
- **Import a save** (`careerSavegame.xml`) and show which mods it uses, with a
  `Match save` action that enables exactly those
- **GIANTS mods** filter plus bulk enable/disable
- **Profiles**: save the current enabled set under a name, load or delete later
- **Settings**: game/profile folder and disabled-mods folder are configurable and persisted

## Requirements

- Windows
- [.NET 8 SDK](https://dotnet.microsoft.com/) (build) or the .NET 8 desktop runtime (run)

## Build and run

```powershell
dotnet build -c Release
.\bin\Release\net8.0\FS22ModSorter.exe
```

Console helpers:

```powershell
.\bin\Release\net8.0\FS22ModSorter.exe --scan        # rescan and print category stats to scan.log
.\bin\Release\net8.0\FS22ModSorter.exe --saves       # list saves and mod coverage to saves.log
.\bin\Release\net8.0\FS22ModSorter.exe --image X.zip # decode a mod's image to previews\X.bmp
```

## How enabling/disabling works

FS22 loads only `.zip` files directly inside its `mods` folder. "Disabled" simply means the
zip was moved to the configured disabled folder:

```
<game folder>\mods\            enabled  (read by FS22)
<game folder>\mods_disabled\   disabled (ignored by FS22)
```

Nothing is copied or deleted; moves are same-volume renames. The tool refuses to move files
while `FarmingSimulator2022Game` is running.

The save's own mod list (`careerSavegame.xml`) is only read, never written: enabling a mod
there requires GIANTS' internal mod hash, so that part stays in the game's UI.

## Data locations

- Settings: `%LOCALAPPDATA%\FS22ModSorter\settings.json`
- Profiles: `%LOCALAPPDATA%\FS22ModSorter\profiles.json`
- Index cache: `mods_index_v3.json` next to the executable

## License

MIT — see [LICENSE](LICENSE).
