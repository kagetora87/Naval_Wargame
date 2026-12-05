# Game Asset Library (`assets/`)

All runtime assets used by Godot live in this organized tree. `Generated Assets/` is strictly an external raw source inbox (excluded from both Git via `.gitignore` and Godot via `.gdignore`); nothing in game code ever loads from `Generated Assets/`.

## Directory Structure

| Folder | Contents | Naming Convention |
|---|---|---|
| `assets/aircraft/<class>/` | Aircraft glTF models (`<class>.gltf`, `.bin`) + `textures/` PBR sets | `p8/p8.gltf`, `p8/textures/p8_airframe_{albedo,normal,orm}.png` |
| `assets/ships/<class>/` | Ship glTF models + `textures/` PBR sets (matching `ships/mounts/<class>/`) | `lcs2/lcs2.gltf`, `ddg51/ddg51.gltf` |
| `assets/weapons/<weapon>/` | Ordnance & launcher glTF models + `textures/` | `harpoon/harpoon.gltf`, `harpoon/mk141_launcher.gltf`, `nsm/nsm.gltf` |
| `assets/audio/ui/` | 2D tactical UI sounds (buttons, waypoints, move confirmations) | `ui_click.mp3`, `waypoint_place.mp3`, `move_confirm.mp3` |
| `assets/audio/ambient/` | Looping ocean sea-state ambiance & shoreline beach waves | `sea_medium.mp3`, `sea_heavy.mp3`, `beach_waves.mp3` |
| `assets/audio/ships/` | 3D ship propulsion & machinery loops | `gas_turbine.mp3` |
| `assets/audio/aircraft/` | 3D aircraft engine & airborne loops | `jet_airplane_flying.mp3` |
| `assets/audio/weapons/` | 3D weapon launches, flight loops, impacts, alarms, guns | `nsm_launch_1..3.ogg`, `gun57_report_1..3.ogg` |
| `assets/crew/` | Animated/rigged deck crew glTF + textures | `crew.gltf` |
| `assets/effects/` | Particle atlases, decals, holes, debris | `smoke_atlas.png`, `fire_flipbook.png` |
| `assets/textures/` | Environment & terrain PBR textures | `terrain/<biome>/` |
| `assets/trees/` | Procedural/foliage glb models + impostors | `alder/`, `poplar/`, `spruce/` |

## Workflow for Importing New Assets
1. Drop raw reference images, raw `.mp3`/`.wav` recordings, or concept `.glb` files into `Generated Assets/`.
2. Convert/generate the game-ready asset into its proper `assets/<category>/<name>/` folder (lowercase `snake_case`, separate PNGs for glTF).
3. Run Godot `--headless --import --path .` so Godot generates `.import` sidecars under `assets/` only.
4. Reference only `res://assets/...` paths from C# scripts and `.tres` settings files.
