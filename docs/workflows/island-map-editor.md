# Island Map & Infrastructure Editor (Slice 7 — Phases 1–3)

Phase 1 implements the non-destructive island map override schema, 78-asset modular catalog, pure-C# pad flattening and placement validation engines, undo/redo command stack, and live `TheaterSiteRegistry` / `FixedRadarSite` / `AirbaseController` COG binding. Phase 2 adds Cities: Skylines-style drag-to-build snapping networks (roads with automatic junctions, power lines, perimeter fences with checkpoint gates, piers/quays/breakwaters, and auto-flattened runways), roadside curb-snapping, and live `RoadNavigator` graph bridging. Phase 3 adds reusable `CompoundStamps` (5 built-in 1-click compounds + custom stamp save/load) and the docked 4-tab `IslandMapEditorPanel` with 80x80 `SubViewport` thumbnail cards, live green/red 3D ghost & spline previews, and 1-click `ScenarioEditor` export.

## Architecture & Files (`world/editor/`)

- **`world/editor/IslandAssetCatalog.cs`**:
  - Registers all 78 `.gltf` assets under `assets/buildings/` and `assets/props/` with `FootprintSize` (m), `SkirtDepthM`, `PlacementDomain` (`Land`, `Waterline`, `OpenWater`, `Any`), `MaxSlopeDeg` (`14°` default for buildings, `5°` for runways/taxiways/aprons/helipads, `45°` for waterline/maritime), `AutoFlattenPad`, and `DefaultSiteRole` (`Base`, `Airfield`, `Radar`, `Depot`, `Pier`, `Shipyard`, `Missile`, `Civilian`, `Prop`).
  - Lookup resolves full `res://` paths, relative paths, and short asset IDs (e.g., `helipad_concrete`).

- **`world/editor/IslandLayoutDefinition.cs`**:
  - Versioned `SchemaVersion = 1` JSON schema (`BaseMapSeed`, `ReplaceAllProceduralSites`, `OverriddenLandmasses`, `PadGrades`, `Networks`, `Buildings`, `Stamps`).
  - Keeps `user://terrain_cache_v<CacheVersion>_s<seed>.bin` completely untouched ("Base Seed + Override" non-destructive workflow).

- **`world/editor/TerrainGrader.cs`**:
  - Pure-C# local pad flattening over oriented rectangles `PadGrade { Center, HalfExtents, TargetHeight, BlendRadius, YawDeg }` using a smooth C1 cosine embankment blend `0.5 * (1 + cos(pi * d / BlendRadius))`.
  - `RecomputeGrid` and `ApplyToTerrainWorld` recompute `TerrainWorld.Gen.Heights` and `Gen.Flat` cleanly from `TerrainWorld.BaseHeights` / `BaseFlat`, supporting lossless undo/redo and live `TerrainLod.RebuildMinMax()` + GPU texture refresh.
  - `CreatePadForBuilding` expands pad half-extents by an 8 m terrain texel margin so bilinear `TerrainWorld.HeightAt` queries across every building corner sample 100% flush `TargetHeight`.

- **`world/editor/SnapEngine.cs`**:
  - Pure-C# `ValidatePlacement(...)` returning `(bool valid, Vector3 snappedPos, float snappedYawDeg, string reason)`.
  - Enforces `PlacementDomain` (`Land` requires `y >= 1.0 m` and no underwater corners; `Waterline` snaps `y = 0` inside the coastal depth band; `OpenWater` requires water depth), local 3x3 patch slope vs. `MaxSlopeDeg`, optional grid/angle snapping, and 2D SAT oriented-bounding-box overlap against existing placements.

- **`world/editor/LayoutUndoStack.cs`**:
  - Invertible `ILayoutCommand` history (`AddBuildingCommand`, `RemoveBuildingCommand`, `MoveOrRotateBuildingCommand`, `AddPadGradeCommand`, `RemovePadGradeCommand`, `CompositeLayoutCommand`) over `IslandLayoutDefinition`.

- **`world/editor/IslandLayoutLoader.cs` & Live Integration**:
  - Loads JSON overrides, applies `PadGrades` via `TerrainGrader`, clears overridden procedural sites in `TheaterSiteRegistry`, registers hand-placed `TheaterSite` COGs (including fuel/VLS stocks and deepwater `DockPos`), binds `FixedRadarSite` and `AirbaseController` (`LandAirfield`), and instantiates `.gltf` visuals with `SiteAssetHooks` (`BindAssetHooks`, `BindSiteDestruction`, `RegisterNeutralCivilian`).
  - `SitePlaceholders.cs` skips procedural auto-scatter when `Terrain.ActiveLayout` overrides all sites or specific landmasses.
  - `ScenarioDefinition` supports optional `IslandLayoutPath` and embedded `IslandLayout`; `ScenarioLoader` applies the layout before `BuildMesh` / `ApplySiteOverrides`.

- **`world/editor/NetworkBuilder.cs` (Phase 2):**
  - Drag-to-build solver (`SolveDrag`) and full-layout compiler (`CompileNetworks`) supporting `AsphaltRoad`, `DirtRoad`, `PowerLine`, `PerimeterFence`, `PierQuay`, `Breakwater`, and `Runway` with optional `15°` angle snapping and `SocketSnapRadiusM = 6 m` socket snapping.
  - **Roads (`20 m`):** Quantizes straight segments (`road_asphalt_straight_20m.gltf` / `road_dirt_straight_20m.gltf`), splits crossings and T-touches, and automatically swaps nodes to `curve_90` (2-way ~90° bend), `junction_t` (3-way), `junction_x` (4-way), or `road_asphalt_to_dirt_transition` (asphalt meeting dirt).
  - **Power Lines (`40 m`):** Places `power_pole_dist` (or `power_tower_hv`) every `40 m` connected by terrain-conforming `power_line_span_40m.gltf` spans.
  - **Perimeter Fences (`20 m`):** Places `fence_straight_20m.gltf` runs, `fence_corner_90.gltf` at corners, and automatically substitutes `checkpoint_gate.gltf` aligned to the road wherever a fence crosses a road segment.
  - **Piers / Quays / Breakwaters (`20 m`, `Y = 0`):** Snaps waterline segments with seaward `pier_endcap` / `breakwater_endcap` and `quay_wall_corner` at 90° bends.
  - **Runways (`60 m`):** Places `runway_threshold` at both ends + `runway_mid` tiles along the centerline and emits an automatic full-strip `PadGrade` for `TerrainGrader`.

- **`world/editor/SnapEngine.cs` (Phase 2 Extensions):**
  - `SnapToNearestSocket`: snaps network endpoints to existing road sockets within `6 m`.
  - `SnapToNearestRoad`: when placing a building within `CurbSnapRangeM = 18 m` of any road segment, rotates the building's front (`-Z`) toward the road and offsets its center by `RoadHalfWidth + FootprintDepth * 0.5 + CurbMargin` (`1.5 m`).

- **`world/editor/RoadGraphBridge.cs` (Phase 2):**
  - Compiles player-built road network segments into `Roads.List` at `4 m` ribbon spacing (preserving every corner and junction as an exact graph node), invalidates `RoadNavigator` and `GroundVehicleBase` road bounds caches, and refreshes `TheaterSiteRegistry.RebuildRoadConnectivity(...)` so `SupportResupplyVehicle`, `NmesisVehicle`, `GatorVehicle`, and `YJ-83 TEL` drive cleanly along custom roads.

- **`world/editor/CompoundStamps.cs` (Phase 3):**
  - 5 built-in 1-click compounds (`Mountain Radar Station`, `Munitions & Fuel Depot`, `Naval Pier Complex`, `EABO Missile Battery`, `Coastal Fishing Hamlet`) stamping buildings, networks, and auto-flatten pads atomically onto `LayoutUndoStack`.
  - `CreateFromSelection` and `SaveUserStamp` / `LoadAllUserStamps` persist custom player-built compounds to `user://stamps/<name>.json`.

- **`ui/scenarios/IslandMapEditorPanel.cs`, `ScenarioEditor.cs`, & `ui/menu/MainMenuOverlay.cs` (Phase 3 + Standalone Polish):**
  - Launched directly as a standalone **Map Editor** instance from the **Main Menu** (`MainMenuOverlay`, which opens over the live orbiting procedural archipelago with `New Game [Campaign, Scenario, Custom, Development]`, `Load Game`, `Settings [Graphics, Sound, Controls]`, `Map Editor`, `Scenario Editor`, and `Exit Game` with confirmation prompt) — or docked inside `ScenarioEditor` (`ISLAND MAP` mode).
  - Standalone Map Editor top bar lets the user load any physical island map by seed (`LOAD MAP`) or load/save `user://layouts/<name>.json` overrides, and return cleanly to the `MAIN MENU`.
  - Clean 4-tab left drawer (`INFRA` / `BUILDINGS` / `NATURE` / `MILITARY`), single faction filter row (`ALL / BLUE (US) / RED (PLAN) / NEUTRAL`), `80x80 px` offscreen `SubViewport`-rendered `.gltf` thumbnail cards, compact bottom toggle strip (`SNAP`, `CURB`, `15°/90°/FREE`, `FLATTEN`, `BULLDOZE`, `UNDO`, `REDO`, `SAVE SELECTION AS STAMP`, `SAVE LAYOUT`), live green/red 3D placement & network-drag ghosts with cursor tooltips.
  - **Building Rotation:** `R` (15° CW) / `Shift+R` (15° CCW) for discrete angle snapping, and `Shift + Mouse Wheel Up/Down` for smooth CCW/CW rotation without zooming the camera.
  - **Incremental Placement Performance:** `TerrainWorld.UpdateHeightRegion`, `TerrainLod.RebuildMinMaxRegion`, `TerrainGrader.ApplyPadToTerrainWorldIncremental`, and `IslandLayoutLoader.InstantiateSingleBuilding` update only the local dirty texel bounding box and append only the new building mesh on click (eliminating full-island rebuild FPS spikes).

## Verification

```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --mapeditor-p1-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --mapeditor-p2-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --mapeditor-p3-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --path 'd:\Naval Wargame' --resolution 1920x1080 -- --capture island_map_editor_ui
```

Regression gate: `--mapeditor-p1-selftest`, `--mapeditor-p2-selftest`, `--mapeditor-p3-selftest`, `--editor-selftest`, `--scenario-selftest`, `--eabo-selftest`, `--asset-wiring-selftest`, and `--tuning-selftest` all exit `0`.
