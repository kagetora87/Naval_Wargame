# Ship weathering atlas (rust runs, soot, dirt) on UV2

First used on the maritime militia trawler (tools/blender/militia, 2026-12-10) after Takeru found the paint "very flat".
Generic: any ship whose finish.py bakes the AO atlas on UV2 can use it.

## How it works
- `tools/blender/grime.py` (`Grime`) rasterises every part into the UV2 atlas, so each texel knows its world
  position, normal, part and AO. Layers are painted from those: `edge_streaks` (runs hanging from the top edge of a
  wall, per 0.3 m column and facing), `point_streaks` (below portholes, freeing ports, hawse pipes, door sills),
  `crevice_dirt` (dark AO), `patches`, `band` (waterline slime/salt), `chips` (top edges), `radial` (exhaust soot,
  tyre scuffs), `plume` (soot downwind of an exhaust). `save()` writes `<ship>_grime.png` (sRGB colour + coverage alpha,
  islands dilated 8 px).
- Per-ship rules live in `tools/blender/<ship>/weather.py` (`paint(meshes, ao, ao_size, path)`), called from
  finish.py right after the AO bake; build.sh copies the PNG with the other textures. Size = min(2048, AO_SIZE).
- Godot: `ModelRig.ApplyGrime` finds `<ship>_grime.png` next to the material's `_ao.png` and sets it as a UV2 detail
  albedo (blend Mix, alpha = coverage) on every AO material except glass. Opt-in per ship (file present).
  `GRIME=0` in the environment turns it off for A/B captures. Import as BC7 with alpha (copy the AO .import).

## Lessons
- Colours in the rules are linear; write them as sRGB 0-255 through a helper (`c(r, g, b)` in militia/weather.py).
  Linear values typed as if sRGB came out pale and chalky.
- Thin dark rust over a saturated paint reads purple, not rust. Use orange-brown and strengths above 1 so the cores
  go opaque; fewer, stronger runs at real sources (freeing ports, hawse, fenders) beat an even curtain.
- Keep hull layers above the waterline (z > 0): `ztop` bins also exist on the bottom and put chips on antifouling.
- A plume pointed nearly level never reaches the deck below the exhaust: aim it down (militia: (0, -1, -0.55)).
- Preview in the cloud by mixing the PNG into Base Color on UV2 (Cycles, 16 samples) before a PC round; judge the
  final look only in PC captures with a GRIME=0 pair.
- Cost: no geometry; one extra texture per ship (2048, BC7). Rules run in ~15 s at 1024 in the cloud.
