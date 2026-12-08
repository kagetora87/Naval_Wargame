# Swappable mount modules (RAM, ESSM, Mk 38, ...)

Use for any weapon or sensor mount that should drop onto more than one ship class: build it once as its own model,
and give ships only a socket. First used for the RAM Mk 49, ESSM Mk 29 and Mk 38 Mod 2 (2026-12-07), fitted to the
DDG-51 (Mk 38s) and the LHA; the Phalanx CIWS (Mk 15 Block 1B) followed the same day.

## How it works

| Piece | What |
|---|---|
| `docs/reference/mounts/<kind>/` | Takeru's photos per mount kind |
| `docs/specs/mount_modules_spec.md` | Fable 5.2 design spec: forms, sizes, trunnion height, cells/muzzles, limits, swing radius, LOD budgets |
| `tools/blender/mounts/build_<kind>.py` | Builds one module in its own frame (below) with the DDG `Part` helpers (`mountlib.py`) |
| `tools/blender/mounts/texgen.py` | Shared mount textures: haze grey paint, door/access panels (bolt border), riveted box skin, placards (CAUTION, WARNING, instruction plates), frangible covers, barrel, rubber, glass, perforated basket |
| `tools/blender/mounts/finish.py` | Materials, UV1 (box projection, or the builder's explicit UVs for panels and placards), UV2 atlas, AO bake (with a ground plane), far LOD per rig node, glTF export |
| `tools/blender/mounts/sweep_check.py` | In-module sweep (elevation vs training group and base, a full train turn vs base), prints swing radius and lowest point |
| `tools/blender/mounts/build.sh` | `./build.sh [notex] [kinds]` -> `assets/mounts/<kind>/<kind>.gltf`, shared textures in `assets/mounts/textures/` |
| `ships/mounts/MountModules.cs` | Game loader: fits modules at sockets, renames nodes |
| `ships/mounts/kinds/<kind>.tres` | Default limits of a kind (used when the ship class has no mount file for that mount name) |
| `ModelRig.SwapMount(name, kind)` | Live refit at runtime (keeps the commanded train/elevation) |

**Module frame.** Origin = centre of the module's base on the deck, +Y = stowed heading, +X starboard, +Z up.
Nodes: `MOUNT` (fixed base) -> `MOUNT_Train` (about Z) -> `MOUNT_Elev` (origin on the trunnion) -> `MOUNT_Muzzle_NN`.
Small parts `Fine_MOUNT_*`; far LODs `MOUNT_BaseLod_Far` / `MOUNT_TrainLod_Far` / `MOUNT_ElevLod_Far` (each under its
rig node, so they still train and elevate). The module carries its own base flange or foundation; the ship supplies
only the deck, plinth or sponson.

**Sockets.** A ship builder calls `mountlib.socket(name, base, kind, yaw, parent=ROOT)` (see
`tools/blender/ddg51/build_fittings.py`, Mk38_P/S). It creates the empty `Socket_<name>` with custom property
`mount=<kind>`, turned `yaw` degrees clockwise to the stowed heading, and appends the built module as a preview
(`<name>_Train`... tagged `module_preview`) so the ship's own `sweep_check.py` and renders see the real mount. The
ship's `finish.py` deletes previews before export. In game, `ModelRig` fits the module at every socket before it
scans the model: `MOUNT` in every node name becomes the mount name, so mount files (`ships/mounts/<class>/*.tres`,
`MountName = <name>`), weapons that look up `<name>_Muzzle_01`, covers and LODs work unchanged. Set `StowYaw = 0` in a
socketed mount's file: the socket's yaw already carries the stowed heading and limits are relative to it.

## Steps

1. Photos into `docs/reference/mounts/<kind>/` (from the PC: a Remote Control session can commit them onto the
   branch with a temporary git index without touching the PC working tree; the push needs Takeru's own "push it").
2. Fable spec (photos + ask only). Check the spec against the photos yourself: the first RAM spec put the trunnion
   near mid-length, but both photos show it about 0.65 of the box from the front; the photos win.
3. `BLENDER="python3 ../bpy_cli.py" ./build.sh ram essm mk38` (cloud; textures + 1024 AO about 1 minute per kind).
   `python3 ../bpy_cli.py -b out/<kind>/<kind>.blend --python preview.py -- /tmp/prev/<kind> [train elev]` gives
   quick workbench views for proportions (not for judging the look).
4. `sweep_check.py` per kind; fix every hit. Tell ship threads the swing radius, the lowest point of the elevating group
   above the base, and the trunnion height.
5. Godot: import twice, then `godot --headless --path . -- --mount-modules-selftest` (load, rename, kind limits,
   train 0.25 = starboard, elevation, live swap).
6. Fit ships: replace the built-in mount with `socket(...)`, set the mount file's `StowYaw` to 0, rebuild the ship.
7. PC capture (rule 14: in D:\Naval Wargame-deepseek, pictures stay on the PC and are pulled with read-only folder
   access; after a checkout run `dotnet build` and import twice, since a command-line run does not rebuild C# and a
   stale DLL loads the plain sandbox; imports there can exit 255 without reimporting, so check the imported `.scn` of the changed glTF is newer than the pull and import again until it is; the game writes to captures/, move them to captures/mounts/<tag>/):
   `-- --capture-mounts <tag>` (DDG in slot 0, ship stopped; a RAM and an ESSM are fitted on two extra
   flight-deck sockets with `SwapMount`; shots a-c RAM like ref1/ref2, d-f ESSM, g-i Mk 38 like ref1/ref2/raised,
   j-l RTS, m live swap, n Nulka launchers, o-q CIWS like ref1/ref2/from above). SHOTS picks shots. The scene is
   `res://scenes/ocean_test.tscn`. Starting Remote Control turns this thread's folder tools off; after stopping it
   the tools come back on the next turn, so schedule a 1-minute wake-up before staging the pictures.
8. Up to 2 Fable critic passes on the PC pictures with the photos and spec; act as director.

## Mounts with their own controller (CIWS)

The CIWS already had a gameplay controller (`weapons/ciws/CiwsMount.cs`) that spawns its own model. It now loads
`res://assets/mounts/ciws/ciws.gltf` (setting `ModelPath`) and finds `MOUNT_Train`/`MOUNT_Elev`/`MOUNT_Barrels`/
`MOUNT_Muzzle_01` with fallbacks to the old `CIWS_*` names; `SetupModuleLods` applies the module LOD ranges and
`Fine_` rules. `MOUNT_Barrels` (pivot on the barrel axis) spins about its local Y. Default limits are in
`ships/mounts/kinds/ciws.tres`.

## Lessons

- A mount module is small: AO 1024 at 48 samples is plenty, and the far LOD can be a few hundred triangles per rig
  node.
- Single-sided panels with explicit UVs (riveted box skins, pyramid covers) must be wound by hand and built with
  `recalc=False`: normal recalculation flips loose faces at random.
- glTF export with `export_texture_dir='../textures'` lets every kind share one texture folder; only the AO map is
  per kind (`<kind>_ao.png`, plus the exporter's combined `<kind>_ao-mpaint_orm.png`).
- Faces built one at a time with `face_uv` do not share vertices: a curved skin then shades as flat facets (vertical
  stripes in game). Build such parts with `weld=0.0005` and smooth faces.
- Adding a texture set in `texgen.py` shifts the random sequence of every later set; append new sets at the end.
- New texture `.import` files default to lossless: set `compress/mode=2`, `high_quality=true`, and `normal_map=1` on
  normal maps, then import again (BC7).
- The game's `RtsCamera` eases `Focus.Y` back to 0; capture modes set `_rig.HoldFocusY = true` for close-ups of raised
  parts, and stop the ship (`Speed`, `TargetSpeed`, `Handling.Speed/OrderedSpeed` = 0) so close-ups don't drift.
- **Strictly coplanar stealth armor facets (H/PJ-38, 2026-12-07):** Never let a quad on a stealth cupola or chined missile
  span slightly twisted vertices—Blender triangulation creates an obvious diagonal shading crease across what should be a flat
  armor plate. Keep vertical cheek/side edges strictly coplanar (or triangulate intentionally along real stealth crease lines)
  and split edges selectively along true hard chines only (`split_edges_list` + higher smooth threshold for curved crowns).
- **Real hardware over primitive stand-ins:** Model flush watertight hatches as true rounded-corner stadium contours with fine
  recessed gasket seams, paired hinges, and dogging handles (never proud rectangular boxes); sweep climbing rungs, U-stirrups,
  and hydraulic transfer pipes as smooth multi-segment rounded polylines with base weld flanges/clamps (never 90° wire staples).
- **Wall-to-wall breech sealing on elevating mounts:** On open-slot deck guns (`H/PJ-38`), span the cylindrical dust-seal drum
  tightly wall-to-wall inside the slot, parent a contoured cylindrical breech mantlet boot to `MOUNT_Elev`, and add internal
  cradle ribs in the lower slot so neither 0° nor +65° elevation opens a pitch-black void or clips the roof cutout.
- **Material separation & specular readability:** Keep painted cupola haze-grey pale and clean (no muddy Perlin blotches or
  arbitrary tile grids), contrast it against clean circumferentially brushed satin ordnance steel on barrels/recuperators, and
  keep dark gunmetal muzzle brakes lifted (`albedo ~0.11–0.14`, `roughness ~0.28`) so slotted baffle edges catch specular
  highlights instead of crushing to pure black.
- **Uncropped same-angle verification renders:** Always frame every reference-comparison render (side, front-3/4, close-up, and
  full-length `+65°` elevation sweep) with generous margin so muzzle tips, rear bustles, and mast heads are never clipped
  before running the two zero-context AAA Visual Critic passes.

## Paint match to the host ship (runtime)

Mount modules ship with one generic paint texture, which is 30–60% brighter than most hull greys. `ModelRig.MatchMountPaint` (called for every socket in `_Ready` and after `SwapMount`) fixes this per instance. It takes the mean albedo of the ship's `M_Super` material and of the module's main `*Paint` material, then scales every module material whose name contains `Paint` by that per-channel ratio (clamped 0.35–1.3). The scaled materials are duplicates applied as surface overrides, so the shared module resources stay untouched. Trims, barrels and rubber keep their own tone. Set `MOUNT_PAINT=0` to switch it off when you need to compare. New modules only have to name their paint materials `...Paint...` and new ships only need an `M_Super` material.
