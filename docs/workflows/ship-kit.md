# Shared ship kit

One kit for every ship build in `tools/blender/shipkit/`, so a new ship starts with the hull, the running gear, the
fittings, the finish step, weathering, checks, install and review class already working, and only the ship itself is
left to model. Read with [ship-model-blender.md](ship-model-blender.md) (the full ship workflow: spec, critics, PC
rounds), [blender-mcp.md](blender-mcp.md), [ship-review.md](ship-review.md), [ship-weathering.md](ship-weathering.md),
[pc-critic.md](pc-critic.md) and [premerge-check.md](premerge-check.md).

## Why

Ten ship folders (054B to T-AOE) each carried a copy of the same helpers: about 20 functions in every `*lib.py`
were byte-identical apart from the root name, `finish.py` was 95% the same in every ship (only the material table,
tints, far-LOD list and two uv modes differed), `geom_check.py` was identical in nine ships, and rails, ladders, rafts,
anchors, RHIBs, doors and nav radars were re-typed per ship. Fixes (rail thickness after "rails vanished", brown rust
after the T-AOE critic) only reached the ship they were found on.

## What is in the kit

| File | What |
|---|---|
| `geo.py` | `use(root)`, `Part` (rings, box, prism, cyl, lathe, tube, dome, build), `empty`, `yloft`, `zrings`, `rect`, `mirror_ring`, `plate`, `rail`, `fine`, `spot`/`lane` (handling empties), rig controls `cover` (X_Cover_N, open_deg), `slide` (X_Slide_N, slide_m/lift_m/fwd_m, win0/win1/rate), `spinner` (X_Rot), `exhaust` (Exhaust_*), `socket` (Socket_*, mount modules), `decal` |
| `hullform.py` | `StationHull`: hull loft from a station table (y, half-breadth at WL, at deck edge, keel z) + deck-edge function, boot top, optional bulwark, flare, bilge shape, transom rake; `propeller`, `rudder`, `bilge_keels`, `skeg`, `shaft` |
| `fittings.py` | `lifeline`, `ladder`, `stair`, `door`, `lifebuoy`, `raft`, `whip`, `anchor`, `rhib`, `navradar`, `bollard` (best critic-tested copy of each) |
| `post.py` | `assign` (material by face rule), `bevel_edges`, `harden`/`harden_all` (smooth with hard edges by angle), `block_rule`, `boolean_cut`, `apply_fine`, `standard(blocks)` |
| `finish.py` | materials, UV1 projections, UV2 + AO with the per-part bake cache (`../bakecache.py`), weathering atlas, far LOD, glTF export, driven by the ship's `shipcfg.py` |
| `materials.py` | standard material table and tints, texture `Resolver` (pinned file > library slot > generated), decal lookup |
| `texlib.py` | texture generator helpers (fbm, blur, normal from height, ORM, plate dents, text masks) and `standard_sets(colours)` |
| `weathering.py` | the T-AOE weathering preset over `../grime.py` with the ship-specific points passed in |
| `run_all.py`, `build.sh`, `install.sh`/`install.py` | build driver; install that never overwrites hand-made textures and writes complete BC7 `.import` files for new textures |
| `geom_check.py`, `sweep_check.py` | coplanar/gap/chain-to-hull/clip-through check; every cover/slide group and mount through 0..1 (nested rigs follow parents) |
| `new_ship.py` | new-ship scaffold (below) |

## New ship

1. Fable spec from the references as before (project rule 8). Note length, beam, draft, freeboard.
2. `python3 tools/blender/shipkit/new_ship.py <ship> --name "<display name>" --length L --beam B --draft T --freeboard D --navy usn|plan|ccg|civil`
   writes `tools/blender/<ship>/` (lib with a station-table hull from the dimensions, hull with skeg, bilge keels,
   twin shafts, rigged props and rudders, a block-out superstructure, rails, anchors, bitts, rafts, nav radar,
   ladders, post, `shipcfg.py`, navy-coloured texgen, weathering, run_all, build.sh) and
   `ships/review/classes/<ship>.json`. It builds and installs on the first run:
   `cd tools/blender/<ship> && BLENDER="python3 ../bpy_cli.py" AO_SIZE=1024 ./build.sh`.
3. Replace everything marked `# SPEC:` from the spec and references: the station table first (same-angle render
   against the reference), then each block of the superstructure. The block-out is a starting point only: no
   primitives stand in for real parts in the finished ship (rule 7).
4. Ship-only materials go in `shipcfg.py` `MATS`, ship-only uv modes in `uv()`, ship-only textures at the end of
   `texgen.py`. Sockets for weapons made elsewhere: `socket("Gun_Fwd", pos, "mk45", yaw)`.
5. PC rounds as usual: `blender_build ship "<ship>"` (Blender MCP, GPU bake), `game_ship_review` (the review class
   from step 2 spawns the ship in open water; add reference shots to its JSON), PC critic.

Existing ships keep their own scripts; move one onto the kit only when it is being worked on anyway (the T-AOE is the
worked example: `tolib.py` imports the kit helpers, `finish.py`/`geom_check.py`/`sweep_check.py` are gone,
`shipcfg.py`, `weather.py` and `post.py` are short).

## Textures and decals from outside (Takeru's Nano Banana / Gemini files)

The kit never paints over a texture someone made by hand.

- **Shared library**: `assets/textures/ship/<slot>/<slot>_albedo.png`, `_normal.png`, `_orm.png`. Slots, tile sizes
  and the file format are in `assets/textures/ship/library.json` (2048 px, seamless, sRGB albedo without baked
  shadows, OpenGL normal, ORM = white / roughness / metallic). A ship uses a slot when its texture set maps to it:
  colour-neutral sets by default (`library.json` "sets": deck, decktop, boottop, antifoul, louvre, grating...),
  navy-coloured ones through the ship's `shipcfg.py` `SLOTS` (e.g. `"hull": "hull_haze_grey"`). An empty slot falls
  back to the ship's generated texture. The library file is copied in under the ship's own name, so glTF names and
  `.import` files do not change; `out/slots_used.json` lists what came from where.
- **One ship only**: replace the file in `assets/ships/<ship>/textures/` and pin it:
  `python3 tools/blender/shipkit/install.py --pin assets/ships/<ship> <file.png> ...`. Pinned files are listed in
  `assets/ships/<ship>/textures/kit_textures.json`; every ship's `build.sh` installs through `shipkit/install.sh`,
  which skips them, and kit-built ships also use them as the finish input (AO and glTF match them). A file replaced
  without pinning is noticed at the next install (its bytes differ from what the last build installed) and pinned
  then. Every ship with a build folder got a record on 2026-12-11 (hashes of the committed textures), and the Nano
  Banana maps on main then (DDG-51 c66bffa; LCS 2, LHA, T-AOE, Zumwalt e57f56d: 69 files) are pinned.
- **Decals**: `assets/textures/ship_decals/<slot>.png` (RGBA), slots in `decals.json` (draft marks, warning signs,
  stencils). `geo.decal(part, slot, centre, normal, w, h)` places a plate 12 mm off the surface only once the file
  exists. Build decal plates in their own Part with `build(recalc=False)`. Hull numbers and names stay runtime
  markings (`ships/markings`).

## Checks

- `python3 ../bpy_cli.py -b <ship>.blend --python ../shipkit/sweep_check.py` and `.../geom_check.py` (cloud).
- `python3 tools/premerge_check.py` before every merge.

## Lessons

- Proving a refactor: build the old and the new tree with the same small AO (cloud, `AO_SIZE=1024 AO_SAMPLES=4`)
  and compare the glTFs accessor by accessor and the textures byte by byte (`out/` of each). The T-AOE port matched.
- Order matters in the weathering preset: rust runs are seeded by list position, so pass them in the ship's order.
- `install.py` runs inside Blender's Python on the PC (`install.sh`), because `python3` may be missing or a Store stub
  on Windows.
