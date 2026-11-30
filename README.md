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
- **Preview pane**: the mod's own icon (`modDesc.xml` → `<iconFilename>`, falling back to a shop
  image) plus its `modDesc.xml` description for the selected row; DDS images (BC1–BC7) are
  decoded in-process, no external tools
- Checkbox enable/disable: moves zips between the two folders (no deletion)
- **Import a save** (`careerSavegame.xml`) and show which mods it uses, with a
  `Match save` action that enables exactly those
- **GIANTS mods** filter plus bulk enable/disable, and a **Hide maps** filter
- **Dependencies**: reads `<dependencies>` from `modDesc.xml`, shows requirements in the preview
  pane, warns when they are missing or parked, and prompts when disabling a mod that other
  enabled mods need (they get disabled too) or that needs other mods (offer to disable them)
- **Profiles**: one dropdown with `New…`, `Save`, `Load` and `Delete`; the profile loaded last
  is remembered across restarts and shown with a `Loaded` badge until the enabled set changes
- **Settings**: game/profile folder and disabled-mods folder are configurable and persisted
- **Embedded HTTP API** on `http://127.0.0.1:5123`: inspect state and drive the whole UI
  (filters, selection, enable/disable, saves, profiles, paths) from scripts or local AI
  agents, with an auto-generated OpenAPI document at `/openapi/v1.json`

## Requirements

- Windows
- [.NET 10 SDK](https://dotnet.microsoft.com/) (build) or the .NET 10 desktop runtime (run)

## Build and run

```powershell
dotnet build -c Release
.\bin\Release\net10.0\FS22ModSorter.exe
```

Console helpers:

```powershell
.\bin\Release\net10.0\FS22ModSorter.exe --scan        # rescan and print category stats to scan.log
.\bin\Release\net10.0\FS22ModSorter.exe --saves       # list saves and mod coverage to saves.log
.\bin\Release\net10.0\FS22ModSorter.exe --image X.zip # decode a mod's image to previews\X.bmp
.\bin\Release\net10.0\FS22ModSorter.exe --no-api      # start without the local HTTP server
```

## Local HTTP API

While the app is open it serves a loopback-only API on `http://127.0.0.1:5123`.
No authentication is used; it is intended for local tools and AI agents that need to
inspect and control the app without using the mouse or keyboard. Every request is
handled on the Avalonia UI thread, so the window updates exactly as if you clicked.

| Endpoint | Purpose |
| --- | --- |
| `GET /llms.txt` | Plain-text guide: endpoints, action verbs, examples |
| `GET /openapi/v1.json` | OpenAPI document generated from the code |
| `GET /state` | Status, counts, filters, selection, saves, profiles, paths |
| `GET /mods?search=&category=&enabled=&inSave=&limit=&offset=` | Filter the whole library |
| `GET /mods/{fileName}` | One mod, including its description |
| `GET /mods/{fileName}/image` | Shop image or icon as PNG |
| `POST /action` | Run a command (JSON body) |

`POST /action` covers `enable`, `disable`, `select`, `set-search`, `set-category`,
`set-sort`, `set-hide-giants`, `set-hide-maps`, `set-only-in-save`, `import-save`,
`match-save`, `enable-giants`, `disable-giants`, `save-profile`, `load-profile`,
`delete-profile`, `rescan` and `set-paths`.

```powershell
curl http://127.0.0.1:5123/state
curl "http://127.0.0.1:5123/mods?search=xerion&limit=5"
curl -X POST http://127.0.0.1:5123/action -H "Content-Type: application/json" -d '{"action":"disable","mods":["FS22_Claas_Xerion.zip"]}'
```

Use `--no-api` if the port is needed elsewhere. Starting a second copy of the app is safe:
only the first one owns the port, the other simply runs without the server.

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
