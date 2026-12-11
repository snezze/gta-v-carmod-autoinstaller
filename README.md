# GTA V Add-On Installer

A small console installer for **GTA V Legacy** add-on vehicle packs. Drop a `.zip`, `.rar`, `.7z` or a bare `dlc.rpf` onto the executable and the car shows up in **Add-On Vehicle Spawner** in game — no OpenIV, no manual `dlclist.xml` editing, no GUI.

Built on [CodeWalker.Core](https://github.com/dexyfex/CodeWalker) for RPF read/write.

```
GTA-Addon-Installer.exe "BMW M3 G80.zip"
```

---

## Features

- **Drag & drop install** — drop a package on the exe and you are done
- **Automatic `dlclist.xml` update** inside `mods\update\update.rpf`, without duplicates
- **Replace-mod detection** — packs without `vehicles.meta` are rejected with a clear message
- **Works with multi-DLC archives** — every `dlc.rpf` found inside a package is installed
- **Component check** — tells you exactly what is missing (ScriptHookV, ASI Loader, AddonSpawner, OpenIV.asi) and where to get it; it never downloads anything
- **Creates the `mods` folder** by copying `update\update.rpf` if it does not exist
- **Verification** — reopens the archive after writing, confirms the entry and prints the `modelName` values from `vehicles.meta`
- **List / uninstall** add-ons, including cleanup of `dlclist.xml`
- **Never touches the original game files** — all writes go to `mods\`
- **No backups**, no temp clutter, no telemetry, no network access

---

## Requirements

| Component | Purpose | Where to get it |
|---|---|---|
| `ScriptHookV.dll` | ASI loader host | [ScriptHookV](https://www.dev-c.com/gtav/scripthookv) by Alexander Blade |
| `dinput8.dll` | ASI Loader | ships in the ScriptHookV archive |
| `AddonSpawner.asi` + `AddonSpawner\` folder | in-game vehicle menu (`ikt` / F5) | [AddonSpawner](https://www.gta5-mods.com/scripts/add-on-vehicle-spawner) by ikt |
| `OpenIV.asi` **or** `OpenRPF.asi` | `mods` folder support + reading/writing OPEN-format RPFs | OpenIV → *Tools → ASI Manager* |

The installer checks all of the above on every run and reports what is missing. It does not download or install them for you.

Supported game: **GTA V Legacy** (Steam / Rockstar / Epic). GTA V *Enhanced* is not supported.

---

## Quick start

1. Make sure the game is closed.
2. Drag a car pack (`zip` / `rar` / `7z`) or a `dlc.rpf` onto `GTA-Addon-Installer.exe`.
3. Read the summary — it lists what was copied, which `dlclist.xml` entries were added and which models were found.
4. Start the game and open **Add-On Vehicle Spawner**.

### First run — game folder

No path is hardcoded. On first launch the installer:

1. looks for GTA V in the usual places — Steam libraries (`libraryfolders.vdf`), Epic Games manifests, the Rockstar Games Launcher registry entry, and the default `Program Files` locations;
2. if it finds a candidate, asks you to confirm it;
3. if it finds nothing, asks for the folder (you can drag the folder onto the window).

```
== Game folder setup ==
[ OK ] Found: C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V
Use this folder? [Y/n]:
```

The choice is stored in `%APPDATA%\GTA-Addon-Installer\config.txt`, so the exe itself can live anywhere (Downloads, a USB stick, a read-only folder) and works for every Windows user account on that machine.

To change it later: run with `--game "D:\Games\GTAV"` once, or delete the config file.

### Interactive mode

Run the exe with no arguments:

```
1 - list installed add-ons
2 - uninstall (name or "all")
3 - check components
0 - exit
```

---

## Command line

```
GTA-Addon-Installer.exe <package...>          install one or more packages
GTA-Addon-Installer.exe --list                list installed add-ons
GTA-Addon-Installer.exe --uninstall <name>    remove an add-on (files + dlclist entry)
GTA-Addon-Installer.exe --uninstall --all     remove every add-on installed in mods
GTA-Addon-Installer.exe --check               report missing components
```

| Option | Description |
|---|---|
| `--game "<path>"` | game folder (saved to `%APPDATA%\GTA-Addon-Installer\config.txt`) |
| `--force` | overwrite an existing `dlc.rpf` with the same folder name |
| `--yes` | answer every prompt with the default |
| `--no-pause` | do not wait for a key press before closing |

Exit codes: `0` success, `1` nothing installed / fatal error, `2` installed but verification failed.

---

## What it changes on disk

```
Grand Theft Auto V\
├─ update\update.rpf            read only (source for the mods copy)
├─ GTA5.exe                     read only (CodeWalker derives the AES key from it)
└─ mods\                        everything the installer writes lives here
   └─ update\
      ├─ update.rpf             created from update\update.rpf on first run
      │                         converted to the OPEN format before the first write
      └─ x64\dlcpacks\
         └─ <name>\dlc.rpf      one folder per installed add-on
```

- Original archives are never modified, only read.
- No backups are created.
- `mods\update\update.rpf` is converted to the **OPEN** RPF format, because CodeWalker can only write a table of contents without the NG encryption tables. Reading OPEN archives requires `OpenIV.asi` or `OpenRPF.asi` — which the installer verifies are installed.

---

## How it works

1. **Environment check** — game folder, running processes, required components, `mods` folder.
2. **Extraction** — archives are unpacked to a temporary folder (`zip`, `rar`, `7z` via SharpCompress) and removed afterwards.
3. **Analysis** — every `dlc.rpf` is opened with CodeWalker. Packs containing `vehicles.meta` are add-ons; anything else is reported as a replace mod and skipped.
4. **Naming** — the folder name comes from the `dlc.rpf` parent directory, sanitised to `[a-z0-9_]`; generic names (`add-on`, `dlc`, `mods`) fall back to the archive name.
5. **Copy** — `<name>\dlc.rpf` is written under `mods\update\x64\dlcpacks` with a progress bar.
6. **dlclist** — `<Item>dlcpacks:/<name>/</Item>` is inserted before `</Paths>` in `common\data\dlclist.xml`, reusing the existing indentation and line endings, and skipped if already present.
7. **Verification** — the archive is reopened, the entry is confirmed and every installed `vehicles.meta` is parsed for `modelName`.

---

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| `The game is running (GTA5)` | Close the game — RPF files cannot be written while they are locked. |
| `Missing 1 item(s): OpenIV.asi` | Install `OpenIV.asi` (OpenIV → ASI Manager). Without it the mods folder is ignored by the game. |
| Car does not appear in the spawner | Check the summary: the entry must be confirmed. Also make sure AddonSpawner is installed and the game was restarted. |
| Rejected: *no vehicles.meta* | The pack is a **replace** mod, not an add-on. Add-on installers cannot handle it. |
| Game crashes on startup | Too many add-ons. Install a custom `gameconfig.xml` with higher limits and **Packfile Limit Adjuster**. |
| `modelName` not printed | The `vehicles.meta` inside the pack is binary (RSC). The install still works, only the preview is unavailable. |
| `Could not read the encryption keys from GTA5.exe` | The executable is unknown/patched. OPEN-format archives still work; encrypted ones cannot be read. |
| Permission denied | The game is in `Program Files` — run the installer as administrator. |

---

## Building from source

Requires the .NET 9 SDK.

```powershell
cd src/Installer
dotnet build -c Release

# single self-contained executable
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o ../../dist
```

Output: `dist/GTA-Addon-Installer.exe` (~39 MB, no .NET runtime required on the target machine).

### Project layout

```
src/Installer/
├─ Program.cs        CLI parsing, interactive menu, exit codes
├─ InstallerCore.cs  install / list / uninstall / verification, dlclist editing
├─ Packages.cs       archive extraction, dlc.rpf discovery and classification
├─ Rpf.cs            CodeWalker helpers (open, find, extract, write)
├─ Game.cs           component checks, mods folder creation, process detection
├─ Keys.cs           NG/AES key loading from GTA5.exe
├─ Paths.cs          game paths and file names
└─ Ui.cs             console output helpers
```

---

## Limitations

- GTA V **Legacy** only — the Enhanced edition uses a different RPF layout.
- Add-on vehicles only; replace-mods, `.oiv` packages and FiveM resources are not handled.
- `vehicles.meta` must be readable XML for the model preview (installation works regardless).
- Password-protected archives are not supported — extract them manually first.

---

## Credits

- [CodeWalker](https://github.com/dexyfex/CodeWalker) by dexyfex — RPF and meta handling
- [SharpCompress](https://github.com/adamhathcock/sharpcompress) — zip/rar/7z extraction
- ScriptHookV by Alexander Blade, AddonSpawner by ikt — game-side requirements

Not affiliated with Rockstar Games or Take-Two Interactive. Use at your own risk; modifying game files can affect online access — keep GTA Online out of it.
