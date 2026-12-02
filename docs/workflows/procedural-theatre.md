# Procedural theatre (seeded landmasses, sites, roads)

How a map is generated from a seed (December 2026, "Generate landmasses and roads procedurally"). Use it to add site types, tune placement or check new seeds. The look (shader, rock, grass, trees) is in [terrain-landmass.md](terrain-landmass.md).

## Seed

`-- --seed=N` or env `MAP_SEED`, default 11. Layout and sites are rebuilt from the seed on every load (about 1 s); the heightmap, masks and roads are cached in `user://terrain_cache_v<CacheVersion>_s<seed>.bin`, keyed by `LayoutHash()` (site names, kinds, positions). Bump `CacheVersion` in `TerrainWorld.cs` when erosion, carving or road code changes.

## Pipeline (`world/TerrainLayout.cs`, `TerrainGenerator.cs`, `Roads.cs`)

1. **Layout.** Two start landmasses (Massif or Twin) on opposite sides, long axis across the line between them; a central Table island beside the fleet anchorage (kept clear around (-400, 0)); 0-2 Hill islands; 4-7 islets. `Fits()` keeps 2 km channels using each ellipse's extent x1.28 (coast wobble and warp) and the 15.2 km map edge.
2. **Coastal features.** Harbour (basin cut, quay site, base bench behind) on the lee flank when 3.5 km of open water lies ahead; Twin islands get a ria at the ridge saddle on the other flank; the Table island one low landing.
3. **Site planning** on a 512² shape map (height, 130 m max-slope, chamfer coast distance, owner): depot (low flat, 1.2-4 km behind the base), two missile batteries (flat, 0.35-2.5 km from the coast, open sea 3 km beyond, the second 70°+ round from the first), radar (shoulder above 72 % of the top), shipyard and pier (score low cliff, low flat pad, open water, near the hub; each cuts a basin and suppresses cliffs on its shore via `_lowCoast`). Hill islands get a missile battery and a pier. Site names start with the landmass tag (`A depot`, `B missile 2`, `C plateau`).
4. **Roads.** Per landmass a tree grows from the hub (base, else plateau): sites in rank order (harbour, depot, shipyard, missile, radar/plateau, rest) each route by A* seeded with every network cell at cost 0, so each joins wherever the connection is cheapest. Cells within 5 cells of the network cost x1.8 (no parallel roads). Paths are string-pulled into the longest straight legs that keep the grade (no grid staircase), then simplified and rounded. Branch profiles ease into the parent's height over 200 m, the ribbon stops inside the parent's edge and sits 3 cm under it (`Depth`).

## Site placeholders

`world/SitePlaceholders.cs` puts plain blocks sized like the real buildings on every site (base, harbour quay and jetties, shipyard slipway and gantry, pier, depot, radar, missile launchers), skipping any footprint over the road mask. They are TEMPORARY layout aids (no primitives in the final product); hide with `-- --no-sites`. Capture views 10-16 frame the A-side sites.

## Check

`godot --headless --path . -- --terrain-preview --seed=N` writes `captures/terrain_preview_sN.png` (about 25 s fresh, cloud is fine): red = asphalt, orange = track, crosses coloured by site kind. Look at 6 seeds side by side, then give a Fable critic only the previews, the legend and the bar (no spaghetti, roads make sense, reference: Corsica/Crete/Madeira island roads). In-game checks follow terrain-landmass.md (PC capture rounds); run `-- --seed=N --capture-terrain pN` with SHOTS=1,2,5,8,9 (8 = junction close-up, 9 = depot/missile). The seed must come before the tag, because the last argument is the tag.

## Lessons

- The terrain cache must be keyed by the layout, not the site count: same-count layouts loaded stale heightmaps.
- A* aimed at the nearest network cell picks arbitrary joins; seed the search from the whole network instead.
- Staircase wiggles on climbs came from the 32 m grid: grade-checked string pulling turns them into clean legs and hairpins.
- A road profile smoothed to a gentler grade than its route leaves the ground and the carve cuts walls tens of metres high: give the profile the grade the route was found with (logged as max cut/fill per road).
- 8 neighbours + knight moves cannot climb slopes over ~30 % at an 8.5 % grade, so roads went round mountains; 48 move directions fixed it.
- Cliffs cover most coasts by design, so coastal sites cannot filter on "no cliff"; pick the best spot and lower the shore there.
