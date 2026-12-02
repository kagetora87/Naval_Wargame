# Trees from Up the River (Godot)

Copied 2026-12-02 from Takeru's river game, `D:\UpTheRiver\godot` (main checkout, commit 94838556).
All models are authored procedurally by that game's own generator (`tools/treegen.py`, Blender, no
third-party models). Textures are built by `tools/leafatlas.py` from CC0 sources:
ambientCG LeafSet023 (poplar), LeafSet024 (alder); Poly Haven `tree_bark_03` (poplar, spruce bark),
`bark_brown_02` (alder bark); spruce needles are drawn procedurally.

No Mediterranean species exist in the river game (it has alder, birch, poplar, spruce, willow, shrub).
Closest stand-ins copied:

| Folder | Stand-in for | Variants | Source |
|---|---|---|---|
| `spruce/` | pine (conifer) | `spruce_a` (22 m), `spruce_b` (17 m) | `art/trees/spruce_*.glb`, `art/tree_tex/spruce_*` |
| `poplar/` | cypress / columnar | `poplar_a` (20 m), `poplar_c` (17 m) | `art/trees/poplar_*.glb`, `art/tree_tex/poplar_*` |
| `alder/` | broadleaf (oak/olive-like) | `alder_a` (13.5 m), `alder_d` (15 m, wide 8.8 m crown) | `art/trees/alder_*.glb`, `art/tree_tex/alder_*` |

Each GLB has nodes `LOD0`, `LOD1`, `LOD2`, each with a `bark` and a `leaf` primitive. No images are
embedded: materials are set in code from the PNGs beside them. Generator space is z-up, GLBs are y-up.
Vertex `COLOR_0`: R = ambient occlusion, G = bend weight, B = branch phase, A = leaf flutter weight.

Triangles per LOD:

| Model | LOD0 | LOD1 | LOD2 |
|---|---|---|---|
| spruce_a | 37,600 | 14,394 | 2,408 |
| spruce_b | 31,136 | 10,914 | 1,938 |
| poplar_a | 19,212 | 5,660 | 1,042 |
| poplar_c | 18,226 | 5,372 | 1,006 |
| alder_a | 17,042 | 4,408 | 1,032 |
| alder_d | 19,612 | 5,486 | 1,296 |

Past LOD2 the river game draws a hemi-octahedral impostor (one quad, 2 tris).

Textures per species (2048 px PNG):
- `<species>_leaf_a.png` sRGB albedo, A = opacity (3 x 3 atlas: cells 0-4 sprays, 5-8 dense clumps for low LODs)
- `<species>_leaf_n.png` R,G = OpenGL normal, B = roughness, A = translucency
- `<species>_bark_a.png` sRGB albedo; `<species>_bark_n.png` R,G = normal, B = roughness, A = AO
Per variant impostor (1536 px, 8 x 8 frames of 192 px):
- `<model>_imp_a.png` albedo + opacity, `<model>_imp_n.png` object-space normal (generator axes),
  `<model>_imp.json` centre and radius of the rendered sphere (y-up), needed by the impostor shader.

`index_river.json` is the river game's index of all models (species, height, lowest limb, spread, root reach).

## Shaders (`shaders/`, Godot-ignored reference copies)
From `D:\UpTheRiver\godot\shaders`. They `#include "res://shaders/river_common.gdshaderinc"` (for
`river_time`, `river_water_level`, `river_bank_distance`) and use globals `forest_camera`, `wind_blow`,
`forest_force_distance`, `forest_thin`, `sky_water_light`; these must be replaced or provided before use here.
- `forest_common.gdshaderinc` per-tree LOD crossfade by dithered discard (each tree swaps at its own
  distance +-9 %), and `tree_wind()`: whole-tree sway that grows with wind speed squared and gusts,
  per-branch bend (COLOR.g, phase COLOR.b) and leaf flutter (COLOR.a).
- `tree_leaf.gdshader` alpha-cut leaf cards with crown-shell normals, mip-aware alpha threshold so far
  crowns do not thin out, self-pruned lower crown, per-instance tint (INSTANCE_CUSTOM.r), backlight/translucency.
- `tree_bark.gdshader` bark with branch-join blending via UV2, root plate sheared onto the slope
  (INSTANCE_CUSTOM.ba), soil darkening at the trunk foot.
- `tree_impostor.gdshader` camera-facing quad that blends 4 neighbouring frames of the 8 x 8 atlas,
  honours instance yaw, hangs from the trunk foot, self-shades low and ragged crown areas.

Instance placement and LOD ranges live in `D:\UpTheRiver\godot\scripts\River\Forest.cs` (MultiMesh per
LOD, ~510k trees); not copied (game code).

## Generator (`tools/`, Godot-ignored)
`treegen.py` (Blender, `-b -P`), `leafatlas.py`, `impostorpack.py`, `treecheck.py` from `D:\UpTheRiver\godot\tools`.
Species are tables (`HABITS`, `VARIANTS` in treegen.py; leaf/bark in leafatlas.py), so true Mediterranean
species (umbrella stone pine, Italian cypress, holm oak/olive) can be added as new habits.
They expect the river game's folder layout (`art/source_cc0`, `art/tree_tex`, `art/trees`).

## Other tree assets found (not copied)
- `D:\Unreal Projects\Up_the_River\ArtSource\Environment\RiparianTrees\` older Unreal-era riparian trees
  (`riparian-trees.blend`, `SM_BlackPoplar.fbx`, `SM_WhiteWillow.fbx`).
- `D:\Unreal Projects\Up_the_River\ArtSource\Environment\tree_small_02\` Poly Haven `tree_small_02` (blend/fbx).
- `D:\Unreal Projects\Up_the_River\Content\BlackAlder\` an Unreal marketplace pack (uasset, impostors); not reusable here.
- `D:\Riverboat Game` (Unreal C++: `RiverFoliage.cpp`, riparian tree scripts) and `D:\Riverboat Assets Library` have no further tree models.
