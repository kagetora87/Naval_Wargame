# Procedural theatre (seeded landmasses, sites, roads)

How a map is generated from a seed (December 2026, "Generate landmasses and roads procedurally"). Use it to add site types, tune placement or check new seeds. The look (shader, rock, grass, trees) is in [terrain-landmass.md](terrain-landmass.md).

## Seed

`-- --seed=N` or env `MAP_SEED`, default 11. Layout and sites are rebuilt from the seed on every load (about 1 s); the heightmap, masks and roads are cached in `user://terrain_cache_v<CacheVersion>_s<seed>.bin`, keyed by `LayoutHash()` (site names, kinds, positions). Bump `CacheVersion` in `TerrainWorld.cs` when erosion, carving or road code changes.

## Pipeline (`world/TerrainLayout.cs`, `TerrainGenerator.cs`, `Roads.cs`)

1. **Layout.** Two start landmasses (Massif or Twin) on opposite sides, long axis across the line between them; a central Table island beside the fleet anchorage (kept clear around (-400, 0)); 0-2 Hill islands; 4-7 islets. `Fits()` keeps 2 km channels using each ellipse's extent x1.28 (coast wobble and warp) and the 15.2 km map edge.
2. **Coastal features.** Harbour (basin cut, quay site, base bench behind) on the lee flank when 3.5 km of open water lies ahead; Twin islands get a ria at the ridge saddle on the other flank; the Table island one low landing.
3. **Site planning** on a 512² shape map (height, 130 m max-slope, chamfer coast distance, owner): depot (low flat, 1.2-4 km behind the base), two missile batteries (flat, 0.35-2.5 km from the coast, open sea 3 km beyond, the second 70°+ round from the first), radar (shoulder above 72 % of the top), shipyard and pier (score low cliff, low flat pad, open water, near the hub; each cuts a basin and suppresses cliffs on its shore via `_lowCoast`). Hill islands get a missile battery and a pier. Site names start with the landmass tag (`A depot`, `B missile 2`, `C plateau`).
4. **Roads.** Per landmass a tree grows from the hub (base, else plateau): sites in rank order (harbour, depot, shipyard, missile, radar/plateau, rest) each route by A* seeded with every network cell at cost 0, so each joins wherever the connection is cheapest. Cells within 5 cells of the network cost x1.8 (no parallel roads). Paths are string-pulled into the longest straight legs that keep the grade (no grid staircase), then simplified and rounded. Branch profiles ease into the parent's height over 200 m, the ribbon stops inside the parent's edge and sits 3 cm under it (`Depth`).

## Site Infrastructure & Maritime Kit

`world/SitePlaceholders.cs` (backed by `world/theater/SiteAssetHooks.cs` and `ships/CargoContainerStack.cs`) stamps the real `.gltf` models under `assets/buildings/` and `assets/props/` across every procedural site using a process-deterministic FNV-1a RNG keyed by terrain seed and site name, conforming foundations to terrain slopes and skipping any footprint over `Roads.Mask` (`-- --no-sites` hides all site assets). Capture views `10-16` frame the A-side sites:

- **Base & Airfield (`Base`, `Plateau`):** `military_hq`, `barracks_{large,lshape,small}`, `comms_mast_lattice`, `satcom_terminal_iso`, `power_substation_small`, `diesel_generator_large`, `helipad_concrete`, perimeter `guard_tower` / `checkpoint_gate` / `fence_*`, plus a level concrete runway/taxiway/apron strip (`runway_*`, `taxiway_*`, `apron_pad`, `atc_tower_main`, `hangar_{large,medium,small}`, `silo_fuel_twin`, and `gse/{tow_tractor,gpu_cart,ordnance_dolly}`).
- **Radar (`Radar`), Depot (`Depot`), & Missile (`Missile`, Hill `helipad`):** `radome_{bunker_cluster,tower_tall,pedestal_med}` + fences; `ammo_igloo`, `silo_{fuel_large,fuel_twin,bulk_tall}`, `warehouse_{large,medium}`, seeded container stacks; sea-facing `revetment_u_vehicle` EABO bays + `helipad_concrete` on `Hill` landmasses.
- **Harbour, Pier, Shipyard, Civilian & Maritime:** `quay_wall_{straight,corner}`, `pier_{straight,endcap}`, `crane_sts_{blue,orange}`, seeded `container_*` yards, `breakwater_{straight_20m,endcap}`, `fuel_barge_dumb`, `drydock_graving`, `shipyard_gantry_shed`, `slipway_cradle`; `coastal_house_{small,med}`, `fishing_jetty_wood` + `harbor_tug_small` (tagged `NeutralCivilian`); plus `coastal_lighthouse`, lateral `buoy_channel_{red,green}`, and open-water `offshore_platform` (`RadarEcho` landmarks).
- **Live Gameplay Hooks:** Empties bind helipad wind/lights (`Windsock_Rot`, `Pad_Light_1..8`, `Landing_Spot`), revetment `Vehicle_Bay`s, drydock `Dock_Berth` & `Caisson_Gate_Slide`, `Radar_Rot`, SATCOM gimbals, and `Beacon_Light` night/fog strobes; intact `Frag_*` meshes swap to `Rubble_Base`/`Ruin_Base` on site or civilian destruction (`DoctrineGrader` tracks Blue hits on `NeutralCivilian` structures); `MineField` renders `mine_{moored_horned,influence_bottom}` + cleared `buoy_mcm_yellow` Q-routes; `cargo_ship` stacks multi-color `container_*.gltf` bays; and sunken ships deploy seeded `life_raft_orange` rafts.

## Check

`godot --headless --path . -- --terrain-preview --seed=N` writes `captures/terrain_preview_sN.png` (about 25 s fresh, cloud is fine): red = asphalt, orange = track, crosses coloured by site kind. Look at 6 seeds side by side, then give a Fable critic only the previews, the legend and the bar (no spaghetti, roads make sense, reference: Corsica/Crete/Madeira island roads). In-game checks follow terrain-landmass.md (PC capture rounds); run `-- --seed=N --capture-terrain pN` with SHOTS=1,2,5,8,9 (8 = junction close-up, 9 = depot/missile). The seed must come before the tag, because the last argument is the tag.

## Lessons

- The terrain cache must be keyed by the layout, not the site count: same-count layouts loaded stale heightmaps.
- A* aimed at the nearest network cell picks arbitrary joins; seed the search from the whole network instead.
- Staircase wiggles on climbs came from the 32 m grid: grade-checked string pulling turns them into clean legs and hairpins.
- A road profile smoothed to a gentler grade than its route leaves the ground and the carve cuts walls tens of metres high: give the profile the grade the route was found with (logged as max cut/fill per road).
- 8 neighbours + knight moves cannot climb slopes over ~30 % at an 8.5 % grade, so roads went round mountains; 48 move directions fixed it.
- Cliffs cover most coasts by design, so coastal sites cannot filter on "no cliff"; pick the best spot and lower the shore there.
