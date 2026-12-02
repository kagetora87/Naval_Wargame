# Terrain texture sets

All from Poly Haven, licence **CC0** (public domain). Fetched 2026-12-02 with the Poly Haven API
(`https://api.polyhaven.com/files/<id>`).

Albedo is the 2K JPG; normal, roughness, AO and height are the 1K JPGs (kept under the repo size budget;
the 2K versions are at the same API path if needed). Normals are OpenGL convention (`nor_gl`, Y+),
which is what Godot expects. `<layer>_height.jpg` is Poly Haven's displacement map, included for
height-based layer blending.

Real-world size is the scan's tile size: one texture repeat covers this many metres.

| Layer | Folder | Poly Haven id | Tile size | URL |
|---|---|---|---|---|
| Cliff rock (dark grey layered, fractured) | `cliff/` | `dark_rock_02` | 2.0 m | https://polyhaven.com/a/dark_rock_02 |
| Scree / broken grey stones | `scree/` | `gray_rocks` | 1.8 m | https://polyhaven.com/a/gray_rocks |
| Grass (green, short) | `grass/` | `leafy_grass` | 2.0 m | https://polyhaven.com/a/leafy_grass |
| Dry grass / maquis ground | `drygrass/` | `forrest_ground_01` | 2.0 m | https://polyhaven.com/a/forrest_ground_01 |
| Dirt / path (pale compacted) | `dirt/` | `dirt_floor` | 2.07 m | https://polyhaven.com/a/dirt_floor |
| Beach sand (light, rippled, aerial scan) | `sand/` | `aerial_beach_01` | 30 m | https://polyhaven.com/a/aerial_beach_01 |
| Wet coastal rock with moss/lichen | `wetrock/` | `mossy_rock` | 3.0 m | https://polyhaven.com/a/mossy_rock |
| Asphalt road | `asphalt/` | `asphalt_02` | 3.0 m | https://polyhaven.com/a/asphalt_02 |

Files per layer: `<layer>_albedo.jpg`, `<layer>_normal.jpg`, `<layer>_rough.jpg`, `<layer>_ao.jpg`, `<layer>_height.jpg`.

Notes for the terrain shader:
- `leafy_grass` is the greenest CC0 grass set on Poly Haven; it has leaf litter in it and reads olive-green.
  Expect to tint it for a lush meadow. Poly Haven has no true lawn/meadow scan.
- `aerial_beach_01` is a 30 m drone scan, so it tiles at a much larger scale than the others.
