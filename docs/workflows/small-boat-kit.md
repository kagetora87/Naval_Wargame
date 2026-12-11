# Small boat on the ship kit (orange test boat "800" first)

Use for any small open boat (RIBs, workboats, patrol and fast attack craft under ~15 m) built from a few photos:
the shared ship kit does the finish, AO, far LOD, install and review class, and the boat-only parts (deep-V hull,
collar, outboards, conforming markings) are in the boat's own folder. First used for the test boat, 2026-12-11
(thread "Build the orange test boat", branch claude/project-thread-b03cj4). Read with [ship-kit.md](ship-kit.md),
[planing-craft.md](planing-craft.md), [ship-review.md](ship-review.md), [blender-mcp.md](blender-mcp.md) and
[pc-critic.md](pc-critic.md).

## Files

| Path | What |
|---|---|
| `tools/blender/test_boat/test_boatlib.py` | Dimensions and station functions (`sheer`, `hbo` plan, `keel`, `deadrise`, `chine`), deep-V half section with keel flat, two spray strakes and a turned-down chine flat, the collar path (plan U round the nose, width shrinking with the curvature radius so it never folds), the D-section with its ribbed band, `sweep_section`, `fillet` + `sweep_tube` (one smooth tube through every bend), `rblock` (moulded box with rounded plan and top edge), `hull_bottom_z` |
| `build_hull.py` | Hull loft (stations dense at the bow, a stem bar), collar sweep, transom moulding with engine cut-down and splash well |
| `build_super.py` | Lockers and lids, ladder-sided aft frame with top plate, tow post, helm seat, faceted console (an (s, z) polygon extruded across with bevelled sides), dash plate, windscreen, forward seat, bow locker that follows the inside of the bottom, samson post, double stern rail |
| `build_fittings.py` | Outboards (lofted cowling with shoulder and rear taper, aerofoil leg, plates, gearcase, skeg, kit propeller) on `Tilt_Cover_N` (open_deg -70: lower unit swings aft and up) > `Steer_Outboard_P/S`; wheel, throttles, compass, grabs, cleats, eyes, lights, antenna, hoses; `collar_patch` decals; `Rider_Stand` |
| `shipcfg.py` | Materials, tints, uv modes `band` (ribs follow the sheer), `num` / `badge` (u along the strip, reversed on the port side so text reads left to right) |
| `texgen.py` | Gelcoat, non-skid diamonds, ribbed rubber band, cowling, leg, vinyl, dash, "800", generic badge, generic cowl graphic |
| `render_check.py` | Cloud check: flat-colour Cycles renders at the reference angles, stacked beside the photos (5 s) |
| `ships/planing/test_boat_planing.tres` | Trim, bank, seaway, wake and spray numbers for an 8 m RIB (estimates) |
| `ships/review/classes/test_boat.json` | Review class with the three reference poses, helm, outboards down/tilted, port bow number |

## Steps

1. Fable spec from the photos (rule 8a). Expect its heights to be guesses: check them against the most level side
   photo (here the spec's hull was ~0.3 m too deep and its sheer too flat).
2. `new_ship.py <boat> ... --navy civil`, then replace `build_hull.py` with the boat lib's own loft (the kit's
   StationHull is a round-bilge ship section). Delete `weather.py` for a gelcoat boat: the kit preset paints rust.
3. Orthographic side render against the level photo first (proportions: depth, sheer, band height, engine
   height), then the deck items, then fittings. `render_check.py` for every change.
4. `BLENDER="python3 ../bpy_cli.py" AO_SIZE=1024 AO_SAMPLES=8 ./build.sh` in the cloud (1.5 min), kit
   `sweep_check.py` and `geom_check.py`, then a textured glTF render to check decals.
5. Game: a `PlaningCraft` with its own planing file; every `Steer_*` node swings with the turn (`SteerMaxDeg`,
   `SteerFullTurnRate`), a crew figure stands 0.35 m forward of `Rider_Stand`.
6. PC round: `blender_build` (GPU AO 2048), `game_import`, `game_ship_review`, live look at the boat moving, critic.

## Lessons

- Decals on a curved collar need several rows: a two-row strip is a chord that sits inside the curve and vanishes.
- `texlib.text_mask` renders into a square: long numbers need `font_scale` ~0.4 or they are cropped to the middle
  digit.
- Parts that sit in the bow (bow locker) must follow the inside of the bottom (`hull_bottom_z`), or their flat
  bottom pokes out below the collar nose as a box.
- Forward of amidships the keel rises faster than the chine: hold the deadrise (`deadrise(s)`) or the forefoot
  goes flat.
- Outboard tilt as a cover with a negative `open_deg` keeps every parent unrotated, so the kit's parenting helpers
  and the sweep check work unchanged; steering inside the tilt is the real hierarchy (swivel tilts with the engine).
- Review class: add `"planing": "res://ships/planing/<boat>_planing.tres"` so `game_ship_review` spawns a
  `PlaningCraft`; a plain `Ship`'s damped big-hull heave leaves a small boat hanging over troughs and flooded on
  crests. Close shots follow the hull's heave (origin Y = model Y), so they frame a small boat in a big swell.
- An open cockpit sits only 0.1-0.2 m above the waterline: give it `WaterMask_*` boxes from just under the deck
  to the tube top (inside the liner). Lower boxes let the swell show in the cockpit.
- Check every text decal face-on in a textured glTF render (all faces, both engines): "800" is mirror-symmetric
  and hides a wrong u direction; "250" does not.
- Measured, not guessed: a stopped boat launched ~2.6 m after `ShipReview.Isolate` teleported it (stale water
  history read as a fast-rising surface); `PlaningCraft` now resets on a jump. Cyan under the water and white
  flecks at the waterline come from the ocean shader on every hull, not from the boat.
- If Takeru is away from the PC, folder-access prompts can't be approved from the phone; with his OK the RC
  session can commit the GPU build and report shots to the boat branch (`docs/reports/<boat>/` with `.gdignore`).
