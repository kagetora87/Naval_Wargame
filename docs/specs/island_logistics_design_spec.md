# Island Logistics & Port Infrastructure Pack — Design & Technical Specification

**Target Engine:** Godot 4.7.2 (.NET / C#, Forward+, GLTF 2.0)  
**Visual Benchmark:** Anno 117 / Broken Arrow RTS architectural & industrial fidelity  
**References:**
- `docs/reference/island_logistics/ref1_fuel_silos.jpg` (large cylindrical fuel/liquid storage tanks with spiral stairs, ribbed domed roofs, wind girders, pipe manifolds, tank farms)
- `docs/reference/island_logistics/ref2_ammo_igloo.jpg` (earth-covered cast-concrete ammunition igloo bunker `A-915` with trapezoidal headwall, heavy blast door, concrete loading apron, and surrounding terrain mound)
- `docs/reference/island_logistics/ref3_pier_warehouses.jpg` (concrete-decked deep-water piers & quay walls with timber/rubber fenders, bollards, pilings, and long industrial ribbed-metal/concrete port warehouses with wide vehicle loading doors)

---

## 1. Shared Destructibility & Grounding Contract
Every building/silo/warehouse/igloo `.gltf` follows the established Island Infrastructure contract:
- `Foundation_Base` (permanent concrete foundation plinth extending down to `Z = -0.8 m`, or `Z = -10.0 m` underwater pilings on piers/quay walls)
- `Frag_*` (center-of-mass-pivoted breakable structural mesh chunks for RigidBody detachment)
- `Rubble_Base` (hidden until `0%` HP, scorched concrete/twisted steel rubble mound inside footprint)
- Empties: `Hit_Center`, `Fire_Socket_0..N`, `Smoke_Socket_0..N`, plus category-specific interactive sockets (`Park_Slot_*`, `Moor_Bollard_*`, `Road_Connect_*`, `Pipe_Connect_*`).

---

## 2. Asset Family Specifications

### Category 1: Storage Silos (`assets/buildings/silos/`)
Grounded in `ref1_fuel_silos.jpg` — 3 distinct types/sizes covering bulk fuel depots, medium tank clusters, and tall industrial bulk/water silos:

| Asset | File | Dimensions (`W × D × H`) | Key Features |
|---|---|---|---|
| **Large Fuel Storage Tank** | `silo_fuel_large.gltf` | `32.0 m Ø × 16.5 m H` (`38 × 38 m` bund) | Massive 48-segment welded painted-steel cylindrical fuel tank (`ref1` foreground): ribbed low-pitch conical/domed roof, circumferential upper wind-girder walkway with safety railing, spiral exterior steel staircase with handrail hugging the shell, low concrete containment bund wall, side pump manifold skid + overhead pipe rack stub (`Pipe_Connect_0`), stenciled tank ID band. |
| **Medium Twin Fuel Tanks** | `silo_fuel_twin.gltf` | `28.0 × 16.0 × 12.0 m` | Pair of `11.0 m Ø` weathered silver-white vertical fuel tanks seated inside a shared concrete containment bund with steel crossover catwalk bridge between roofs, caged ladders, pressure relief vents, and manifold piping. |
| **Tall Industrial Bulk Silos** | `silo_bulk_tall.gltf` | `22.0 × 14.0 × 26.0 m` | Cluster of 3 tall slip-formed concrete/galvanized industrial bulk/aggregate/grain silos (`8.5 m Ø` each, matching `ref3` background port silos!) linked by an enclosed rooftop conveyor headhouse gallery, side elevator leg tower, and truck load-out bay underneath. |

---

### Category 2: Modular Pier & Quay Wall Kit (`assets/buildings/pier/`)
Grounded in `ref3_pier_warehouses.jpg` — designed for seamless coastal placement where deck surface sits at `Z = +2.6 m` above sea level (`Z = 0.0`) and pilings/caissons extend down to `Z = -10.0 m` so ships can moor right alongside without ever seeing floating geometry:

| Asset | File | Dimensions (`W × L × Depth`) | Key Features |
|---|---|---|---|
| **Quay Wall Straight** | `quay_wall_straight.gltf` | `16.0 m × 40.0 m` (`Z = -10.0 .. +2.6 m`) | Heavy weathered reinforced-concrete seawall/quay face with recessed vertical sheet-pile ribs, black cylindrical rubber dock fenders + steel chains, cast-iron mooring bollards (`Moor_Bollard_0..2`), yellow safety curb stripe, recessed steel sea-ladder, utility/shore-power cabinets, and concrete dock deck flush for roads/warehouses. |
| **Quay Wall 90° Corner** | `quay_wall_corner.gltf` | `16.0 m × 16.0 m` (`Z = -10.0 .. +2.6 m`) | Chamfered outer quay corner (`ref3` foreground nose!) with wrap-around heavy rubber fenders, corner bollard, yellow safety stripe, and continuous pilings. |
| **Pier Deck Straight** | `pier_straight.gltf` | `28.0 m × 40.0 m` (`Z = -10.0 .. +2.6 m`) | Double-sided deep-water ship-berthing pier supported on rows of heavy concrete pilings & cross-beams (`Z = -10.0 .. +2.0 m`), twin fendered berthing faces, bollards on both sides (`Moor_Bollard_L/R_*`), central painted vehicle lane + shore-power stanchions + floodlight poles. |
| **Pier End-Cap** | `pier_endcap.gltf` | `28.0 m × 20.0 m` (`Z = -10.0 .. +2.6 m`) | Chamfered concrete pier nose (`ref3`) with perimeter fenders, mooring bollards, navigation beacon light pole, and pilings. |

- Includes **`assets/buildings/pier/pier_pattern.json`** defining snap sockets (`Connect_N/S/E/W`, `Road_Connect`, `Warehouse_Slot_*`) and waterline elevation (`deck_y = 2.6 m`) for procedural port assembly.

---

### Category 3: Earth-Covered Ammo Igloo Silo (`assets/buildings/ammo_igloo/`)
Grounded directly in `ref2_ammo_igloo.jpg` (`A-915`):

| Asset | File | Dimensions (`W × D × H`) | Key Features |
|---|---|---|---|
| **Earth-Covered Ammo Igloo** | `ammo_igloo.gltf` | `18.0 m × 26.0 m × 7.2 m` (vault `10.0 × 20.0 × 5.2 m`) | Weathered cast-in-place concrete trapezoidal headwall with vertical formwork seams, rain staining, wing retaining walls, stenciled `A-915` plaque, rear rooftop concrete exhaust vent chimney (`ref2` rear peak!), concrete vehicle loading apron, and **heavy sliding steel blast door (`Door_Blast`)** on overhead steel rail that slides open to reveal a **true hollow arched corrugated-steel magazine interior** (`4.8 m W × 4.2 m H` vehicle clearance!) lined with overhead cage lights, yellow vehicle guide lane (`Park_Slot_0`, `Personnel_Enter_0`), and stocked wooden ammo pallets & missile canisters along both interior walls! |

- **Surrounding Terrain Integration (`Terrain_Berm_Shell`):**
  - The arched reinforced concrete vault roof (`Frag_Vault_Roof`) is exported cleanly underneath a separate optional **`Terrain_Berm_Shell`** earth-mound mesh (textured with weathered coastal turf/soil so it looks great standalone, OR the Gameplay Thread can hide `Terrain_Berm_Shell` and deform the island heightmap up over `Frag_Vault_Roof` using the exact `berm_heightmap_footprint` metadata in `ammo_igloo_terrain.json` so the surrounding island terrain literally builds right on top of the bunker!).

---

### Category 4: Storage Warehouses (`assets/buildings/warehouses/`)
Grounded in `ref3_pier_warehouses.jpg` — port & depot logistics warehouses with wide sliding vehicle loading doors (`Door_Slide_L/R`) matching our hangar door contract so trucks/vehicles can drive straight in and out:

| Asset | File | Dimensions (`W × D × H`) | Key Features |
|---|---|---|---|
| **Medium Depot Warehouse** | `warehouse_medium.gltf` | `24.0 m × 36.0 m × 10.2 m` | Weathered grey corrugated-steel & concrete lower-wall warehouse (`ref3`), **2 wide vehicle drive-in bays** (`Door_Slide_0_L/R`, `Door_Slide_1_L/R` — `6.5 m W × 5.2 m H` each!) with anchored tracks, concrete aprons & protective yellow bollards, **hollow lit interior** with steel columns, roof trusses, pallet storage racks along side walls, and clear central drive-through lane (`Park_Slot_0..1`). |
| **Large Port Transit Shed** | `warehouse_large.gltf` | `34.0 m × 56.0 m × 11.8 m` | Long double-span port pier warehouse (`ref3` main pier shed!) with dark weathered standing-seam roof, rooftop vent cowls, **4 vehicle drive-in loading bays** (2 front, 2 side) with sliding steel doors (`Door_Slide_*`), overhanging loading canopy, recessed clerestory office windows, and spacious hollow lit interior with steel trusses, cargo racks, and vehicle lanes (`Park_Slot_0..3`). |
