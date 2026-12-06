# Island Map & Infrastructure Editor (Slice 7) — Master Design Spec & Prompt Plan

**Target Persona:** Scenario Authors, Theater Designers & Military Instructors hand-crafting realistic naval bases, airfields, radar hilltops, ports, and coastal villages  
**Core Feel:** **Cities: Skylines / Anno-117 intuitive snapping** built directly on top of your procedural island heightmaps (`--seed=N`) and your existing modular 20 m / 40 m `.gltf` building, road, power, fence, pier, runway, and maritime asset kits—saving lightweight `IslandLayout.json` overrides that plug straight into `TheaterSiteRegistry`, `RoadNavigator`, `AirbaseController`, and `ScenarioDefinition`.

---

## 0. Current Baseline (Already Built — Do Not Re-Implement)

- **Modular Snap-Ready 3D Kits on `main`:**
  - `assets/buildings/roads/{asphalt,dirt}/` (seamless 20 m straight, 90° curve, T-junction, X-junction, asphalt-to-dirt transition)
  - `assets/buildings/power/` (`power_pole_dist`, `power_tower_hv`, `power_line_span_40m`, `power_substation_small`, `diesel_generator_*`)
  - `assets/buildings/perimeter/` (`fence_straight_20m`, `fence_corner_90`, `checkpoint_gate`, `guard_tower`, `revetment_u_vehicle`)
  - `assets/buildings/pier/` (`pier_straight`, `pier_endcap`, `quay_wall_straight`, `quay_wall_corner`) & `assets/props/maritime/breakwater_{straight_20m,endcap}.gltf`
  - `assets/buildings/airfield/` (`runway_threshold`, `runway_mid`, `taxiway_straight`, `taxiway_turn`, `apron_pad`) + `atc/*`, `hangars/*`, `helipad/helipad_concrete.gltf`
  - Complete `hq`, `barracks`, `comms`, `radomes`, `silos`, `ammo_igloo`, `warehouses`, `cranes`, `shipyard`, `civilian`, `gse`, `containers`, and `maritime` packs.
- **Editor & Terrain Infrastructure:** `ScenarioEditor.cs` (3D viewport raycast, `Q`/`E` rotate, `Delete`, JSON save/load), `TerrainWorld.cs` / `TerrainGenerator.cs`, `SitePlaceholders.cs`, `TheaterSiteRegistry.cs`, `RoadNavigator.cs`.

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

1. **Base Seed + `IslandLayoutDefinition` Override (No Destructive Heightmap Editing):**
   - An `IslandLayoutDefinition` JSON stores `BaseMapSeed`, `PadGrades` (list of flattened terrain pads `{Center, HalfExtents, TargetHeight, BlendRadius, YawDeg}`), `Networks` (road, power, fence, pier/quay, breakwater, and runway polylines/grids), `Buildings` (exact asset path, transform, optional `SiteRole` [`Base`, `Airfield`, `Radar`, `Depot`, `Pier`, `Shipyard`, `Missile`, `Civilian`], and `Side`), and `Stamps`.
   - When a scenario or map loads with an `IslandLayoutPath` (or embedded `IslandLayout`), `SitePlaceholders.cs` skips auto-scatter for overridden islands and instantiates the hand-authored layout instead.
2. **Pure-C# Snapping & Grading Core (`world/editor/`):**
   - All snapping geometry (`SnapEngine.cs`: grid snap, socket-to-socket snap, road-curb perpendicular snap, waterline snap, slope validation) and terrain pad grading (`TerrainGrader.cs`) live in pure C# so headless selftests verify every math rule without requiring a mouse!
3. **Full Simulation Binding (Not Just Static Scenery):**
   - Every hand-placed `Radar`, `Depot`, `Pier`, `Shipyard`, `Airfield`, `Missile`, or `Base` building automatically registers with `TheaterSiteRegistry` and `AirbaseController` (so Tomahawks can destroy your hand-placed silos/runways and ships can reload at your hand-placed piers!).
   - Every hand-built road network rebuilds the island's `RoadNavigator` graph so `NMESIS`, `G/ATOR`, `YJ-83 TEL`, and `6×6` resupply trucks actually drive along the roads you laid!
4. **Undo / Redo Stack:**
   - Every placement, network drag, delete, or pad grade pushes an invertible command onto `LayoutUndoStack` (`Ctrl+Z` / `Ctrl+Y`).
5. **Repo Standards:**
   - Quit only via `GameQuit.Request(GetTree())`. Zero compiler warnings; every phase ships headless selftests (`dev/mapeditor/*SelfTest.cs`) and `docs/workflows/<name>.md` indexed in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: IslandLayoutDefinition JSON, Ghost Placement, Slope/Water Validation & Auto-Flatten Pads
   │
   ▼
Phase 2: Cities: Skylines Drag-to-Build Networks (Roads + Auto T/X Junctions, Power, Fences, Quays, Runways) & Curb-Snapping
   │
   ▼
Phase 3: Reusable Compound Prefab Stamps, ScenarioEditor Integration & In-Game Visual Polish
```

---

## 3. Ready-to-Run Phase Prompts

Use the 2-line kickoff for each session:
> Read Section 1 (Locked Decisions) and Prompt N in `docs/specs/island_map_editor_plan.md`, plus the workflow docs it references. Implement **only Phase N**—do not pre-implement anything from later phases.

---

### Prompt 1 — Phase 1: `IslandLayoutDefinition` JSON, Ghost Placement, Validation & Auto-Flatten Pads

```markdown
Implement Phase 1 of Slice 7 (Island Map & Infrastructure Editor): `IslandLayoutDefinition` JSON schema & loader, `TerrainGrader` (automatic local pad flattening), `SnapEngine` (basic terrain/waterline/angle snapping + slope validation), `LayoutUndoStack`, and `TheaterSiteRegistry` binding (`world/editor/`).

Follow the exact conventions of `docs/workflows/procedural-theatre.md` and `docs/workflows/scenarios-grading.md`.

### Scope & Non-Goals
- Build `world/editor/IslandLayoutDefinition.cs`, `world/editor/IslandLayoutLoader.cs`, `world/editor/TerrainGrader.cs`, `world/editor/SnapEngine.cs`, `world/editor/LayoutUndoStack.cs`, and `dev/mapeditor/MapEditorPhase1SelfTest.cs` (`--mapeditor-p1-selftest`).
- Hook `IslandLayoutLoader` into `SitePlaceholders.cs` and `ScenarioDefinition` (`Optional IslandLayoutPath`) so custom layouts cleanly replace procedural auto-scatter when provided.
- Do NOT implement drag-to-build road/power splines or the full editor UI panel yet (Phases 2–3).

### Locked Design & Math Contract
1. **Asset Catalog (`IslandAssetCatalog`):**
   - Registers every building/maritime/GSE/container `.gltf` under `assets/buildings/` and `assets/props/` with its `FootprintSize` (m), `PlacementDomain` (`Land`, `Waterline`, `OpenWater`, `Any`), `MaxSlopeDeg` (default 14° for buildings, 5° for runways/helipads), `AutoFlattenPad` bool, and default `SiteRole` (`Base`, `Airfield`, `Radar`, `Depot`, `Pier`, `Shipyard`, `Missile`, `Civilian`, `Prop`).
2. **Terrain Pad Grading (`TerrainGrader.cs`):**
   - Given a `PadGrade { Center, HalfExtents, TargetHeight, BlendRadius, YawDeg }`, computes a smooth C1 cosine-blended height override over the local terrain grid so placed buildings, hangars, helipads, and runways sit 100% flush with zero floating corners or hillside clipping.
   - Supports undo (recomputing from the base seed heightmap + remaining active `PadGrades`).
3. **Placement Validation (`SnapEngine.ValidatePlacement`):**
   - Checks terrain height vs. `PlacementDomain` (`Land` requires `y >= 1.0 m`, `Waterline` snaps `y = 0` at shoreline depth band, `OpenWater` requires water depth), checks local slope vs. `MaxSlopeDeg`, and checks oriented-bounding-box overlap against existing placed buildings.
   - Returns `(bool valid, Vector3 snappedPos, float snappedYawDeg, string reason)` for green/red ghost preview feedback.
4. **Live COG Binding:**
   - Instantiating buildings with a `SiteRole` automatically registers/updates corresponding `TheaterSite` entries in `TheaterSiteRegistry` (and `FixedRadarSite` / `AirbaseController` where applicable).

### Verification Gate
1. `dev/mapeditor/MapEditorPhase1SelfTest.cs` (`--mapeditor-p1-selftest`, exit 1 on failure):
   - **Part A (Pure Math):** Verify `TerrainGrader` flattens a 20° slope to `TargetHeight` inside `HalfExtents` with smooth blend outside; verify `SnapEngine.ValidatePlacement` rejects land building in water and steep cliff (>14°), accepts waterline pier at shore, and rejects overlapping footprints; verify `LayoutUndoStack` undo/redo restores exact state.
   - **Part B (Live Seed 11):** Build an `IslandLayoutDefinition` with a flattened `helipad_concrete`, `ammo_igloo`, `radome_tower_tall`, and `pier_straight`, save to JSON, reload via `IslandLayoutLoader`, verify zero floating/errors and verify `TheaterSiteRegistry` registers the hand-placed sites.
2. Regression: `--scenario-selftest`, `--curriculum-selftest`, `--logistics-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/island-map-editor.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: Cities: Skylines Drag-to-Build Snapping Networks & Curb-Snapping

```markdown
Implement Phase 2 of Slice 7 (Island Map & Infrastructure Editor): Cities: Skylines-style drag-to-build snapping networks for seamless 20 m roads (with automatic T/X/90° junction conversion & live `RoadNavigator` graph rebuild), 40 m power lines, 20 m security fences, piers/quays/breakwaters, and runways—plus automatic roadside curb-snapping for buildings (`world/editor/NetworkBuilder.cs`).

Follow the exact conventions of `docs/workflows/island-map-editor.md` and `docs/workflows/eabo-shoot-scoot.md`.

### Scope & Non-Goals
- Build `world/editor/NetworkBuilder.cs`, `world/editor/RoadGraphBridge.cs`, extend `SnapEngine.cs` with socket-to-socket and roadside curb-snapping, and build `dev/mapeditor/MapEditorPhase2SelfTest.cs` (`--mapeditor-p2-selftest`).
- Do NOT build the final compound stamps or full UI toolbar yet (Phase 3).

### Locked Design & Math Contract
1. **Drag-to-Build Network Solver (`NetworkBuilder.cs`):**
   - Given `(NetworkKind, Vector3 start, Vector3 end, bool snapAngles15Deg)`:
     - **`AsphaltRoad` / `DirtRoad`:** Quantizes length into seamless `20 m` segments (`road_asphalt_straight_20m.gltf` / `road_dirt_straight_20m.gltf`), automatically snapping start/end to existing road node sockets within `SocketSnapRadiusM = 6 m`.
     - **Automatic Junction Resolution:** Whenever 2 roads meet at ~90°, replaces the node tile with `curve_90`; 3-way → `junction_t`; 4-way → `junction_x`; asphalt meeting dirt → `road_asphalt_to_dirt_transition`.
     - **`PowerLine`:** Places `power_pole_dist` (or `power_tower_hv`) every `40 m` and connects consecutive poles with aligned `power_line_span_40m.gltf` spans conforming to terrain height.
     - **`PerimeterFence`:** Lays seamless `20 m` `fence_straight_20m.gltf` runs with `fence_corner_90.gltf` at corners, plus snapping `checkpoint_gate.gltf` where a fence crosses a road!
     - **`PierQuay` / `Breakwater`:** Snaps straight `20 m` runs at waterline (`y = 0`) with `pier_endcap` / `breakwater_endcap` at the seaward tip and `quay_wall_corner` at 90° bends.
     - **`Runway`:** Places `runway_threshold` at both ends + `runway_mid` tiles along the centerline with automatic full-strip `TerrainGrader` flattening!
2. **Roadside Building Curb-Snapping (`SnapEngine.SnapToNearestRoad`):**
   - When placing a building within `CurbSnapRangeM` (18 m) of any road segment, automatically rotates the building's front face toward the road and offsets its center by `RoadHalfWidth + FootprintDepth * 0.5f + CurbMargin` so buildings line up cleanly like Cities: Skylines!
3. **Live `RoadNavigator` Graph Bridge (`RoadGraphBridge.cs`):**
   - Compiles all hand-built road network nodes/edges into `RoadNavigator`'s navigable polyline graph so `NMESIS`, `G/ATOR`, `YJ-83 TEL`, and `6×6` support trucks drive smoothly along player-built roads.

### Verification Gate
1. `dev/mapeditor/MapEditorPhase2SelfTest.cs` (`--mapeditor-p2-selftest`, exit 1 on failure):
   - **Part A (Pure Math):** Drag two intersecting `AsphaltRoad` segments → verify seamless 20 m spacing and automatic `junction_x` swap at the intersection; drag a 3-way branch → verify `junction_t`; drag a 120 m `PowerLine` → verify 4 poles + 3 spans; verify `SnapToNearestRoad` aligns a `barracks_large` flush and parallel to the curb.
   - **Part B (Live Navigation):** Build an L-shaped road from a hand-placed `depot` to a coastal `revetment_u_vehicle`, rebuild `RoadGraphBridge`, and verify a `SupportResupplyVehicle` / `NmesisVehicle` routes cleanly along the player-built road without going off-road.
2. Regression: `--mapeditor-p1-selftest`, `--eabo-selftest`, `--asset-wiring-selftest`, `--tuning-selftest` all exit 0.
3. Update `docs/workflows/island-map-editor.md` with Phase 2 network rules.
```

---

### Prompt 3 — Phase 3: Cities: Skylines Map Editor UI, Compound Stamps & Scenario Integration

```markdown
Implement Phase 3 of Slice 7 (Island Map & Infrastructure Editor): Full in-game Cities: Skylines-style Island Map Editor UI integrated into `ScenarioEditor`, reusable Compound Prefab Stamps, live ghost/spline previews, and 1-click export into playable `ScenarioDefinition` JSONs (`ui/scenarios/IslandMapEditorPanel.cs`).

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and `ui/scenarios/ScenarioEditor.cs`.

### Scope & Non-Goals
- Build `ui/scenarios/IslandMapEditorPanel.cs` (docked mode/tab inside `ScenarioEditor`) and `world/editor/CompoundStamps.cs` (5 built-in stamps + save custom selection as stamp), plus `dev/mapeditor/MapEditorPhase3SelfTest.cs` (`--mapeditor-p3-selftest`).
- Do NOT alter core simulation rules.

### Locked UI/UX Contract (Clean, Low-Click Visual Palette)
1. **Left Side Menu Bar (4 Clean Tabs — Zero Dropdown Clutter):**
   - Docked clean side drawer with **4 icon/text tabs**: **`INFRASTRUCTURE`** (roads, power, piers/quays/breakwaters, runways, fences) | **`BUILDINGS`** (HQ, barracks, hangars, ATC, silos, ammo igloos, warehouses, radomes, shipyard, civilian) | **`NATURE`** (alder/poplar/spruce tree brushes, coastal/terrain dressing) | **`MILITARY`** (revetments, helipad, guard towers, checkpoints, 1-click compound stamps).
   - **Single Faction Filter per Tab:** At most **one** compact faction selector at the top of the tab (`ALL / BLUE (US) / RED (PLAN) / NEUTRAL`) so faction-specific variants filter cleanly without nested menus.
   - **Visual Thumbnail Card Grid:** Every placeable item renders as an **80×80 px thumbnail picture card** (auto-generated and cached via a lightweight offscreen `SubViewport` 3/4 preview of the actual `.gltf` model, with a crisp 1-line label underneath). **1 click picks the asset** and puts its 3D ghost immediately on the cursor; Left-click (or drag for networks) places; Right-click drops the tool.
   - **Compact Bottom/Top Strip (Icon Toggles Only):** `SNAP`, `CURB`, `15°/90°`, `FLATTEN`, `BULLDOZE`, `UNDO (Ctrl+Z)`, `REDO (Ctrl+Y)`, `SAVE LAYOUT`.
2. **Live 3D Ghost & Spline Feedback:**
   - Translucent green ghost (valid) / red ghost (blocked + short cursor tooltip: `"TOO STEEP 21°"`, `"IN WATER"`, `"OVERLAP"`) following cursor in real time.
   - Dragging a network (`Roads`, `Power`, `Fences`, `Piers`, `Runways`) draws live segment ghosts + length/angle readout (`120 m · 6 TILES · 090°`) before releasing to commit.
3. **Built-In Compound Stamps (`CompoundStamps.cs`, inside the `MILITARY` / `BUILDINGS` thumbnail grid):**
   - 5 ready-to-plop 1-click compounds with preview thumbnails:
     1. **`Mountain Radar Station`** (`radome_bunker_cluster` + `radome_tower_tall` + `comms_mast_lattice` + `diesel_generator_mobile` + perimeter fence)
     2. **`Munitions & Fuel Depot`** (3× `ammo_igloo` + `silo_fuel_twin` + `warehouse_large` + containers + road stub)
     3. **`Naval Pier Complex`** (`quay_wall` + `pier_straight/endcap` + `crane_sts_blue` + `warehouse_medium` + containers)
     4. **`EABO Missile Battery`** (2× `revetment_u_vehicle` + `helipad_concrete` + `diesel_generator_mobile`)
     5. **`Coastal Fishing Hamlet`** (3× `coastal_house_*` + `fishing_jetty_wood` + `harbor_tug_small`)
   - Plus a **`SAVE SELECTION AS STAMP`** button to save any custom player-built base cluster to `user://stamps/<name>.json`.
4. **Seamless Scenario Export:**
   - Clicking **`SAVE LAYOUT`** saves `user://layouts/<name>.json` and binds it to the active `ScenarioEditor` draft so clicking **`PLAY SCENARIO`** immediately launches with your hand-crafted island!

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/` and `world/editor/`.
2. `dev/mapeditor/MapEditorPhase3SelfTest.cs` (`--mapeditor-p3-selftest`, exit 1 on failure):
   - Programmatically stamps all 5 built-in `CompoundStamps`, verifies `SubViewport` thumbnail cache generates valid textures for catalog entries, connects two compounds with a dragged `AsphaltRoad`, saves layout + scenario JSON, reloads via `ScenarioLoader`, and verifies every site, building, and road edge loads cleanly.
3. Capture look check (`godot --path . --resolution 1920x1080 -- --capture island_map_editor_ui`) verifying the clean 4-tab side menu bar, 80×80 visual thumbnail cards, green ghost preview, and stamped naval base render cleanly at 1920×1080.
4. Regression: `--mapeditor-p2-selftest`, `--mapeditor-p1-selftest`, `--editor-selftest`, `--scenario-selftest`, `--tuning-selftest` all exit 0.
```
