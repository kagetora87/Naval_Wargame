# Terrain landmasses (generate, texture, review on the PC)

How the naval theatre's landmasses were built and reviewed (December 2026, "Make the terrain look better"). The benchmark is Anno 117 terrain at RTS distance. Reuse this for new maps or for look passes on the land.

## Pieces

| File | Role |
|---|---|
| `world/TerrainGenerator.cs` | Layout (landmasses, islets, harbours, bases, terraces, summits), shape noise, 9M-droplet erosion (`Erosion.cs`), upsample to 4096², strata terracing, flattened sites with noisy margins, `Flat` mask. |
| `world/Roads.cs` | A* roads between sites (grade limit, side-slope penalty), smoothing, cut/fill carving, ribbon meshes (`road.gdshader`). |
| `world/TerrainWorld.cs` | Cache (`user://terrain_cache_vN.bin`, bump `CacheVersion` when generated data changes), textures for the shader and ocean (height, normal/flow, masks, shore distance), builds LOD, roads, forest. |
| `world/TerrainLod.cs` | CDLOD quadtree on a MultiMesh of 32×32 grids; `lod_camera` uniform so shadows match. |
| `world/terrain.gdshader` | Height-blended layers (Poly Haven CC0 sets in `assets/textures/terrain`, BC7 arrays), palette grade measured from texture means, triplanar cliffs, vertex rock relief + per-pixel strata near the camera, macro variation, shore wet band. |
| `world/Forest.cs` + `world/trees/*` | Up the River trees: LOD2 meshes near (dithered hand-over at ~480 m), 8×8 impostors to 16 km, canopy colour beyond. |

## Steps

1. **Spec.** A Fable 5.2 subagent, given only the references and the ask, writes `docs/terrain-spec.md` (layout, layers, shoreline, roads, trees, critic checks).
2. **Preview cheaply in the cloud.** `-- --terrain-preview` writes a relief map PNG; iterate the layout and erosion there (no GPU needed).
3. **Capture on the PC.** Cloud rendering is ~2 min/frame, so look rounds run on Takeru's PC through the thread's Remote Control session: push the branch, ask it to build and run `-- --capture-terrain <tag>` (2-minute time-out), and push JPGs to the orphan branch `terrain-captures` under `<tag>/`. Fetch with `git fetch origin terrain-captures && git archive FETCH_HEAD <tag> | tar -x -C <dir>`. `SHOTS=257` limits the views. Always run one fresh and one cached load after touching generation (a cached-load bug hung a run once).
4. **Measure before tuning colour.** Grade layers from measured texture means toward the reference palette (TINT/TARGET in the shader), not by eye.
5. **Critic.** Up to 2 Fable 5.2 passes with only images, references and the bar; pass 2 gets the pass-1 list for fixed/improved/still-bad. Director drops claims that contradict the brief (for example "asphalt is the wrong era": the game is modern) and anything about the approved water/haze.
6. **FPS.** `TERRAIN_FPS=1` makes every capture view print `terrain-fps <view>: on / no-trees / no-land / on` frame times in one run.

## Lessons

- Vertex displacement of rock above ~7 m folds over and shows sky slivers; add finer rock detail per pixel instead.
- Suppress rock (texture and relief) on road cuts and pad embankments via the masks, or they read as walls.
- A pale transition layer (scree) shows as a cel-shaded outline: keep its albedo near the rock's.
- Store anything order-dependent (site list) in the cache, or a cached load reads the wrong offsets.
