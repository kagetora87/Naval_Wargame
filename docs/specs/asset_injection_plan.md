# 3D Asset Injection Plan — Wiring All Unwired `main` Models Into Live Gameplay

**Goal:** Eliminate every temporary primitive box in `world/SitePlaceholders.cs` by wiring your complete 70+ building, maritime, GSE, container, and vehicle `.gltf` library into procedural theatres, live simulation hooks, and `ScenarioLoader`.

---

## 0. Complete Asset Inventory (Verified on `main`)

- **Pass A (Procedural Islands, Living Coastline, Maritime Props, GSE & Cargo Containers):**
  - **Command & Base:** `buildings/hq/military_hq.gltf`, `buildings/residential/barracks_{large,lshape,small}.gltf`, `buildings/comms/{comms_mast_lattice,satcom_terminal_iso}.gltf`
  - **Airfield, Helipad & GSE:** `buildings/airfield/{apron_pad,runway_mid,runway_threshold,taxiway_straight,taxiway_turn}.gltf`, `buildings/atc/{atc_tower_main,atc_tower_compact}.gltf`, `buildings/hangars/hangar_{large,medium,small}.gltf`, `buildings/helipad/helipad_concrete.gltf`, `props/gse/{tow_tractor,gpu_cart,ordnance_dolly}.gltf`
  - **Radar & Power Utilities:** `buildings/radomes/{radome_bunker_cluster,radome_pedestal_med,radome_tower_tall}.gltf`, `buildings/power/{diesel_generator_large,diesel_generator_mobile,power_substation_small,power_pole_dist,power_tower_hv,power_line_span_40m}.gltf`
  - **Logistics, Depot & Port:** `buildings/silos/{silo_fuel_large,silo_fuel_twin,silo_bulk_tall}.gltf`, `buildings/ammo_igloo/ammo_igloo.gltf`, `buildings/warehouses/warehouse_{large,medium}.gltf`, `buildings/pier/{pier_straight,pier_endcap,quay_wall_straight,quay_wall_corner}.gltf`, `buildings/cranes/crane_sts_{blue,orange}.gltf`, `props/containers/container_{blue,green,navy,orange,red,white}.gltf`
  - **Shipyard:** `buildings/shipyard/{drydock_graving,shipyard_gantry_shed,slipway_cradle}.gltf`
  - **Fortifications & Perimeter:** `buildings/perimeter/{revetment_u_vehicle,checkpoint_gate,guard_tower,fence_straight_20m,fence_corner_90}.gltf`
  - **Civilian Living Coastline:** `buildings/civilian/{coastal_house_small,coastal_house_med,fishing_jetty_wood,harbor_tug_small}.gltf`
  - **Maritime Sea-Surface & Coastal Edge:** `props/maritime/{buoy_channel_red,buoy_channel_green,buoy_mcm_yellow,coastal_lighthouse,breakwater_straight_20m,breakwater_endcap,fuel_barge_dumb,offshore_platform,mine_moored_horned,mine_influence_bottom,life_raft_orange}.gltf`
- **Pass B (EABO, Threat & Logistics Vehicles + MV-22B Tiltrotor):**
  - `assets/vehicles/gator/gator_system.gltf` (USMC AN/TPS-80 G/ATOR + Oshkosh MTVR MK23 6×6)
  - `assets/vehicles/shahed_launcher/shahed_launcher.gltf` (5-cell commercial truck launcher)
  - `assets/vehicles/support/{fuel_tanker_6x6,munitions_truck_6x6}.gltf` (Base & EABO road resupply trucks)
  - `assets/aircraft/mv22/mv22.gltf` (Bell Boeing MV-22B Osprey tiltrotor)

---

## 1. Locked Architectural Decisions

1. **Zero Primitives on Real Sites (`asset-design-principles`):**
   - `world/SitePlaceholders.cs` replaces every primitive box on `base`, `harbour`, `depot`, `shipyard`, `pier`, `radar`, `missile`, `airfield`, and `Table` island landings with the real `.gltf` models above (preserving `-- --no-sites`, conforming to terrain height, and skipping road-mask cells).
2. **Deterministic Seeded Placement:**
   - Container stacks on `cargo_ship` decks and `pier`/`depot` quays, maritime channel buoys/breakwaters/lighthouses, GSE props, and civilian coastal house clusters use a seeded RNG keyed by map seed / ship ID so captures and headless runs are 100% reproducible.
3. **Gameplay Hook Preservation:**
   - Bind key empties: `Landing_Spot` / `Windsock_Rot` on `helipad_concrete.gltf`, `Vehicle_Bay` on `revetment_u_vehicle.gltf`, `Dock_Berth` on `drydock_graving.gltf`, `Antenna_Top` / `Dish_Train` on `comms/*`, `Moor_Point_1/2` on `fishing_jetty_wood.gltf`, and `Beacon_Light` night/fog strobes on `maritime/*`.
   - Bind `mine_moored_horned.gltf` / `mine_influence_bottom.gltf` into `MineField.cs`, `buoy_mcm_yellow.gltf` along `McmSweepController` cleared Q-routes, and `life_raft_orange.gltf` when ships sink.
   - `GatorVehicle` integrates with `RoadNavigator`, `EmconController`, `EmitterRegistry`, `ShipRadar`, and `CecNetwork`; `shahed_launcher.gltf` binds to `SwarmLauncher` + `EaboShootAndScoot`; `support/*` trucks bind to `RoadNavigator` resupply convoys; `Mv22Aircraft` animates nacelle tilt and EABO inter-island lift.
4. **Repo Standards:**
   - Quit only via `GameQuit.Request(GetTree())`. Zero compiler warnings; verify via capture run + full selftest suite.

---

## 2. Ready-to-Run Pass Prompts

---

### Prompt A — Pass A: Complete Procedural Island Infrastructure, Maritime Sea Props, GSE & Cargo Containers

```markdown
Implement Pass A of `docs/specs/asset_injection_plan.md`: Replace all temporary primitive blocks in `world/SitePlaceholders.cs` with the complete `assets/buildings/` `.gltf` library, wire `assets/props/maritime/*` sea-surface/coastal props and `assets/props/gse/*` flight-line props, and add seeded modular ISO container stacks (`assets/props/containers/*`) to `cargo_ship` decks and `pier`/`depot` quays.

Follow the conventions in `docs/workflows/procedural-theatre.md` and `.agent/skills/asset-design-principles/SKILL.md`.

### Site-to-Asset Mapping (`world/SitePlaceholders.cs` & Maritime Dressing)
- **`base` sites:** `hq/military_hq.gltf`, `residential/barracks_{large,lshape,small}.gltf`, `comms/comms_mast_lattice.gltf` + `satcom_terminal_iso.gltf`, `power/power_substation_small.gltf` + `diesel_generator_large.gltf`, `perimeter/guard_tower.gltf` + `checkpoint_gate.gltf`, and `helipad/helipad_concrete.gltf`.
- **`airfield` / flat hub benches:** `airfield/{runway_threshold,runway_mid,taxiway_straight,taxiway_turn,apron_pad}.gltf`, `atc/atc_tower_{main,compact}.gltf`, `hangars/hangar_{large,medium,small}.gltf`, `silos/silo_fuel_twin.gltf`, and `props/gse/{tow_tractor,gpu_cart,ordnance_dolly}.gltf` beside aprons/hangars.
- **`radar` sites (mountain shoulders):** `radomes/{radome_bunker_cluster,radome_tower_tall,radome_pedestal_med}.gltf`, `comms/comms_mast_lattice.gltf`, `power/diesel_generator_mobile.gltf`, and `perimeter/fence_*` segments.
- **`depot` sites:** `ammo_igloo/ammo_igloo.gltf` (cluster of 3–4), `silos/{silo_fuel_large,silo_fuel_twin,silo_bulk_tall}.gltf`, `warehouses/warehouse_{large,medium}.gltf`, `power/diesel_generator_large.gltf`, and seeded `props/containers/container_*.gltf` stacks.
- **`missile` sites (coastal batteries):** `perimeter/revetment_u_vehicle.gltf` (2–3 bays facing open sea, registering `Vehicle_Bay` positions for EABO launchers), `power/diesel_generator_mobile.gltf`, and `helipad/helipad_concrete.gltf` on Hill islands.
- **`pier` & `harbour` sites:** `pier/{quay_wall_straight,quay_wall_corner,pier_straight,pier_endcap}.gltf`, `cranes/crane_sts_{blue,orange}.gltf`, `warehouses/warehouse_medium.gltf`, `silos/silo_fuel_twin.gltf`, seeded `props/containers/container_*.gltf` stacks, `props/maritime/breakwater_{straight_20m,endcap}.gltf` protecting harbor mouths, and `props/maritime/fuel_barge_dumb.gltf` moored in the basin.
- **`shipyard` sites:** `shipyard/{drydock_graving,shipyard_gantry_shed,slipway_cradle}.gltf`, `cranes/crane_sts_blue.gltf`, `pier/quay_wall_straight.gltf`.
- **Civilian fringes & `Table` island landing:** `civilian/{coastal_house_small,coastal_house_med}.gltf`, `civilian/fishing_jetty_wood.gltf` with `civilian/harbor_tug_small.gltf` snapped to `Moor_Point_1/2` (tagged as neutral civilian infrastructure for `DoctrineGrader`).
- **Maritime Sea-Surface & Coastal Edge:**
  - Place `props/maritime/coastal_lighthouse.gltf` on a prominent harbor headland/islet and `props/maritime/buoy_channel_{red,green}.gltf` flanking harbor entrances/chokepoints.
  - Place 1 `props/maritime/offshore_platform.gltf` in open water (with `RadarEcho` landmark registration).
  - Bind `props/maritime/mine_{moored_horned,influence_bottom}.gltf` into `MineField.cs`, `props/maritime/buoy_mcm_yellow.gltf` along `McmSweepController` cleared Q-routes, and spawn 1–2 `props/maritime/life_raft_orange.gltf` when a `Ship` sinks.
- **Cargo Ships (`ships/CargoContainerStack.cs`):** Add seeded multi-color 40-ft ISO container stacks (`props/containers/container_*.gltf`) onto spawned `cargo_ship` deck bays (respecting bridge sightlines).
- Preserve `-- --no-sites` and do NOT modify terrain heightmap/road carving or bump `CacheVersion`.

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings.
2. Run a capture check on seed 11 (`godot --path . --resolution 1920x1080 -- --seed=11 --capture-terrain asset_infra_pass`) verifying every site type, harbor breakwater/lighthouse/buoys, GSE props, and container stacks render real `.gltf` assets cleanly with zero floating/road-clipping.
3. Regression: `--logistics-selftest`, `--eabo-selftest`, `--miw-selftest`, `--scenario-selftest`, `--curriculum-selftest`, `--tuning-selftest` all exit 0.
4. Update `docs/workflows/procedural-theatre.md` documenting the live `.gltf` site & maritime kit.
```

---

### Prompt B — Pass B: G/ATOR Radar, Shahed Launcher, Support Resupply Trucks & MV-22B Osprey

```markdown
Implement Pass B of `docs/specs/asset_injection_plan.md`: Wire `gator_system.gltf` (USMC AN/TPS-80 G/ATOR + MTVR 6x6), `shahed_launcher.gltf` (5-cell truck launcher), `support/{fuel_tanker_6x6,munitions_truck_6x6}.gltf` (base/EABO road resupply trucks), and `mv22.gltf` (Bell Boeing MV-22B Osprey) into live gameplay classes, `.tres` settings, `ScenarioLoader`, and Tuning readouts.

Follow the conventions in `docs/workflows/eabo-shoot-scoot.md`, `docs/workflows/decoys-owa-swarms.md`, `docs/workflows/scenarios-grading.md`, and `docs/workflows/tuning-screen.md`.

### Scope & Non-Goals
- Build:
  1. `vehicles/GatorVehicle.cs` (`res://vehicles/gator/gator_settings.tres`, `res://sensors/radar/sets/tps80_gator.tres`): inherits `GroundVehicleBase`, loads `assets/vehicles/gator/gator_system.gltf`, supports road-mobile deploy/pack state, and feeds `TrackFiles`, `EmitterRegistry`, `EmconController`, and `CecNetwork` as a mobile Blue EABO air/surface surveillance radar.
  2. `vehicles/ShahedLauncherVehicle.cs`: inherits `GroundVehicleBase`, loads `assets/vehicles/shahed_launcher/shahed_launcher.gltf`, binds directly to `SwarmLauncher` (firing `shahed136.gltf` waves) and `EaboShootAndScoot`.
  3. `vehicles/SupportResupplyVehicle.cs`: inherits `GroundVehicleBase`, supports `fuel_tanker_6x6.gltf` and `munitions_truck_6x6.gltf` driving along `RoadNavigator` routes between `depot`, `airfield`, `helipad`, and `missile` pads to resupply fuel/canisters.
  4. `aircraft/Mv22Aircraft.cs` (`res://aircraft/mv22_settings.tres`): loads `assets/aircraft/mv22/mv22.gltf`, animates nacelle tilt (vertical hover/landing ↔ horizontal high-speed cruise) and supports EABO inter-island cargo/resupply shuttle between `base`/`pier`/`depot`/`helipad` sites.
- Register all of them in `ScenarioLoader` `ClassId` mapping (`gator`, `shahed_launcher`, `fuel_tanker`, `munitions_truck`, `mv22`).
- Build `dev/assets/AssetWiringSelfTest.cs` (`--asset-wiring-selftest`).

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings.
2. `dev/assets/AssetWiringSelfTest.cs` (`--asset-wiring-selftest`, exit 1 on failure):
   - Instantiates `GatorVehicle`, `ShahedLauncherVehicle`, `SupportResupplyVehicle` (both variants), and `Mv22Aircraft` headless; verifies `.gltf` scenes load cleanly, `GatorVehicle` radiates into `EmitterRegistry` when deployed and silences under `EmconState.Alpha`, `ShahedLauncherVehicle` launches a `shahed136` wave, `SupportResupplyVehicle` navigates a road leg, and `Mv22Aircraft` transitions nacelle tilt between hover and cruise.
3. Regression: `--eabo-selftest`, `--decoy-selftest`, `--emcon-selftest`, `--scenario-selftest`, `--curriculum-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/eabo-vehicles-mv22.md` and index it in `docs/workflows/README.md`.
```
