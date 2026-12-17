# VA-11 Hall-A mount for s&box (Test Mount)
<img width="306" height="220" alt="image" src="https://github.com/user-attachments/assets/59e36ed4-f1b1-427b-a95b-1776d7d0e95d" />

<img width="1366" height="768" alt="image" src="https://github.com/user-attachments/assets/e450365a-08e7-418a-adbd-5b419e1e421b" />

Reads assets at runtime from your own Steam install (app 447530). No game files are included.

## Status
- Data file reader: tested on a small synthetic file only, not on the real game.
- s&box side: written against the current engine source, never compiled or run.
- `build.bat` has not been run on Windows.

## Install
You need s&box and VA-11 Hall-A OWNED, both from Steam.

1. Open `va11halla/.sbproj` in the s&box editor once. This compiles the cutout shader.
2. Run `build.bat`. It finds s&box and copies the mount into `sbox\mounts\va11halla`.
3. Restart s&box.

If s&box isn't found: `build.bat "D:\SteamLibrary\steamapps\common\sbox"`

| Command | What it does |
|---|---|
| `build.bat` | install into Steam s&box |
| `build.bat test` | run the reader tests (.NET 10 SDK or newer) |
| `build.bat compile` | compiled build into the engine checkout's `game/mounts` |

`compile` needs a built [sbox-public](https://github.com/Facepunch/sbox-public) checkout, with
`FACEPUNCH_ENGINE` set to its `game` folder.

## Layout
- `va11halla/` the mount project
- `tests/` reader tests on synthetic data

## Spawning props in Sandbox
Open the spawn menu, go to Props, expand the VA-11 Hall-A mount and pick the `props` folder.
Props are flat two-sided cutouts with box collision, drawn unlit. Size is 0.25 units per pixel
(capped at 256); change `UnitsPerPixel` in va11halla/Code/Loaders.cs.

## What it registers
| Path under mount://va11halla/ | Source |
|---|---|
| props/NAME.vmdl | first frame of each sprite, as a physics prop |
| prop_frames/NAME/001.vmdl | the other frames, as props |
| prop_backgrounds/NAME.vmdl | backgrounds, as props |
| sprites/NAME/000.vtex, sprites/NAME.sprite | every sprite and its frames |
| backgrounds/NAME.vtex | backgrounds |
| sounds/NAME.vsnd | embedded, audio group and streamed sounds |
| music/NAME.vsnd | loose .ogg files no sound entry points to |
| characters/NAME.prefab | billboard props for tall sprites |

## Not done
Dialogue and script, fonts, the drink-mixing minigame, rooms, QOI/BZ2 texture pages (newer GameMaker only). I might not even finish this lmfao.
