# Island Infrastructure Asset Pack — Design & Technical Specification

**Target Engine:** Godot 4.7.2 (.NET / C#, Forward+, GLTF 2.0)  
**Visual Benchmark:** AAA RTS architectural clarity (Anno 117 / Broken Arrow / Warno) grounded in South China Sea island military outpost architecture (`ref1_hangars_barracks.jpg`, `ref2_island_airfield_overview.jpg`, `ref3_radome_antenna_sites.jpg`).  
**Scale:** 1:1 real-world meters (`1 Blender unit = 1 Godot meter`).  
**Foundation & Grounding:** All structures rest with primary floor/apron at Blender `Z = 0.0` (Godot `Y = 0.0`) and include a chamfered concrete foundation plinth/skirt extending down to `Z = -0.8 m` (buildings) or `Z = -1.0 m` (airfield slabs) so minor terrain slope or flattening margins never expose floating corners.

---

## 1. Visual Language & Shared Material Palette

Grounded directly in the three reference photos (Fiery Cross / Subi / Mischief Reef island outposts):
1. **Sun-bleached Tropical Stucco / Precast Concrete (`Mat_Stucco_Cream`):** Warm cream / off-white (`#DDD7C8` base, weathered with tropical rain streaks beneath eaves, subtle formwork seam grid, salt-air dust near base, Roughness `0.78–0.88`, Metallic `0.0`).
2. **Weathered Corrugated Steel Roofing (`Mat_Roof_Metal`):** Warm grey-tan ribbed galvanized sheet metal (`#ACA69B`, vertical standing-seam/corrugated normal map, subtle rust/salt grime along ridge vents and fasteners, Roughness `0.55–0.70`, Metallic `0.35`).
3. **Tropical Clay / Slate Hip-Roof Tile (`Mat_Roof_Tile`):** Weathered grey-terracotta / sun-faded slate tiles (`#7B6E68` with terracotta variant `#8E5246` for HQ accents, scalloped tile normal map, moss/salt weathering in valleys, Roughness `0.72–0.85`).
4. **Heavy Industrial Steel Doors & Trusses (`Mat_Steel_Dark`):** Charcoal-blue/slate painted steel (`#3C444D`, vertical rib corrugation, hazard yellow/black bottom stripe on hangar doors, Roughness `0.48–0.62`, Metallic `0.70`).
5. **Radome Composite Shell (`Mat_Radome_White`):** Clean matte-satin dielectric fiberglass (`#EBECE8` with subtle geodesic triangular/hexagonal panel seam normal + AO, Roughness `0.38–0.48`, Metallic `0.0`).
6. **Recessed Architectural Glass (`Mat_Window_Glass`):** Dark solar-tinted recessed glazing (`#18242E`, low roughness `0.12`, subtle specular reflection, always recessed behind concrete mullions/balcony slabs — never painted flat decals).
7. **Airfield Concrete & Asphalt (`Mat_Concrete_Apron`, `Mat_Runway_Concrete`):** 2048×2048 procedural PBR with poured-slab expansion joints, brushed aggregate normal, dark rubber tire touchdown skid marks, oil/fuel staining near hangars, and crisp high-visibility white/yellow ICAO-style markings.
8. **Scorched Rubble & Charred Rebar (`Mat_Rubble_Scorched`):** Cracked dark-grey broken concrete (`#383633`), soot blackening, exposed rusty rebar rods, Roughness `0.90–0.96`.

---

## 2. Destructibility & Damage Rig Contract (All Buildings)

Every building `.gltf` is structured so the C# Gameplay Thread can drive progressive damage, fragment detachment, fire/smoke VFX, and final rubble state using existing damage and fire mechanics (`docs/workflows/damage-rules.md`):

- **Root Node:** `<AssetName>_Root`
  - `Foundation_Base` — Permanent concrete plinth/floor slab (`Z = -0.8 .. 0.05 m`) that stays anchored to the terrain.
  - `Frag_*` — Named, watertight structural mesh chunks (each with its own local origin near its center of mass so the engine can detach/impulse them as tumbling RigidBodies on hit or collapse):
    - Hangars: `Frag_Roof_L`, `Frag_Roof_R` (or `Frag_Roof_0..2`), `Frag_Wall_N`, `Frag_Wall_S`, `Frag_Wall_Back`, `Frag_Tower_Annex` (Large), `Door_Slide_L`, `Door_Slide_R`
    - Residential: `Frag_Roof_Main`, `Frag_Roof_Wing` (L-shape), `Frag_Floor_Upper`, `Frag_Floor_Lower`, `Frag_Balcony_Facade`, `Frag_Entrance_Portico`
    - Radomes: `Frag_Dome_Main` (and `Frag_Dome_1..N` for cluster), `Frag_Tower_Upper`, `Frag_Tower_Lower`, `Frag_Control_Bunker`
  - `Rubble_Base` — Persistent low-profile collapsed concrete & rebar rubble mound (`Z = 0.0 .. 1.8 m`) sitting inside the building footprint. **Exported as a child mesh named `Rubble_Base`** (gameplay hides it while intact and unhides it when building HP reaches 0% while detaching `Frag_*`).
  - **Sockets (Empty nodes):**
    - `Fire_Socket_0`, `Fire_Socket_1`, `Fire_Socket_2` (and up to `Fire_Socket_4` on large buildings) — placed at roof breaches, doorway mouths, balcony windows, and tower bases for spawning fire/flame particles.
    - `Smoke_Socket_0`, `Smoke_Socket_1` — elevated smoke plume emitters.
    - `Hit_Center` — center-of-mass targeting aimpoint for missiles/bombs/naval gunfire.

---

## 3. Asset Family Specifications

### Category 1: Aircraft Hangars (`assets/buildings/hangars/`)
Sized explicitly to house Naval Wargame's actual 1:1 aircraft with generous wingtip and tail clearance:
- Reference aircraft footprints: **J-11B** (`21.9 m L × 14.7 m W × 5.9 m H`), **JH-7A** (`22.3 m L × 12.7 m W × 6.6 m H`), **MV-22B** (`17.5 m L × 14.0 m W` unfolded / `5.8 m W` folded × `6.7 m H`), **MH-60R** (`19.8 m L × 16.4 m rotor / 3.3 m folded × 5.2 m H`).

| Asset | File | Capacity | Footprint (`W × D × H`) | Door Opening (`W × H`) | Key Features |
|---|---|---|---|---|---|
| **Small Hangar** | `hangar_small.gltf` | 1 Fighter / Tiltrotor | `22.0 m × 28.0 m × 10.5 m` | `18.0 m × 8.0 m` | Single-bay cream concrete/steel hangar, wide bi-parting sliding doors (`Door_Slide_L/R`), exposed interior steel roof trusses, lit concrete bay floor with yellow centerline & stop bar (`Park_Slot_0`), rooftop ridge vents & side maintenance door. |
| **Medium Hangar** | `hangar_medium.gltf` | 2 Fighters / Tiltrotors | `40.0 m × 30.0 m × 11.8 m` | `34.0 m × 8.8 m` | Twin-bay wide-span hangar matching `ref1` left hangar: 2 rows of recessed clerestory windows on side walls, heavy overhead steel door track & canopy hood, dual painted interior parking bays (`Park_Slot_0`, `Park_Slot_1`), rooftop exhaust cowls & HVAC units. |
| **Large Hangar** | `hangar_large.gltf` | 3 Fighters / Large MPA | `58.0 m × 36.0 m × 14.5 m` | `48.0 m × 10.5 m` | Flagship 3-aircraft hangar matching `ref1` right hangar + `ref2` large hangar: attached 4-story cream side control/operations tower annex (`Frag_Tower_Annex`) with recessed observation windows & rooftop comms mast, 3 painted interior parking slots (`Park_Slot_0..2`), heavy interior steel truss frames & overhead bay lights. |

- **Sliding Door Rig (`Door_Slide_L`, `Door_Slide_R`):**
  - Closed at local `X = 0` offset (or default origin); opening slides `Door_Slide_L` toward `-X` and `Door_Slide_R` toward `+X` along the exterior steel rail track by `door_half_width` (leaving the entire mouth clear!).
- **Connector Sockets:** `Apron_Connect_Front` (at `(0, -D/2, 0)`), `Park_Slot_0..2` (facing out toward `-Y` / Godot `+Z` front apron).

---

### Category 2: Residential / Barracks Buildings (`assets/buildings/residential/`)
Grounded directly in `ref1_hangars_barracks.jpg` (foreground/midground cream concrete island barracks with recessed colonnade balconies and sloped hip roofs):

| Asset | File | Footprint (`W × D × H`) | Stories | Key Features |
|---|---|---|---|---|
| **Small Barracks** | `barracks_small.gltf` | `18.0 m × 11.0 m × 8.5 m` | 2 | Compact rectangular tropical quarters: cream stucco walls, recessed front veranda bays with dark framed windows, overhanging hipped slate-grey tiled roof, exterior stairs/entrance canopy, rooftop solar water heater & AC condensers. |
| **Medium L-Shaped Barracks** | `barracks_lshape.gltf` | `28.0 m × 22.0 m × 12.0 m` | 3 | Iconic L-shaped tropical military barracks (`ref1` bottom-left): continuous recessed 3-story colonnade balconies with concrete balustrades, corner entrance portico with dark glass lobby, stepped hipped tiled roof, rooftop HVAC & water tanks. |
| **Large HQ / Barracks** | `barracks_large.gltf` | `36.0 m × 15.0 m × 16.5 m` | 4 | Command / 4-story garrison quarters (`ref1` right): symmetrical wing pavilions with red-terracotta/slate hip roof accents, 4 levels of recessed colonnade balconies, central entry portico, rooftop helipad/comms aerials & AC chiller bank. |

---

### Category 3: Antenna Dome / Radome Buildings (`assets/buildings/radomes/`)
Grounded directly in `ref3_radome_antenna_sites.jpg` and the radar peninsula of `ref2_island_airfield_overview.jpg`:

| Asset | File | Footprint (`W × D × H`) | Key Features |
|---|---|---|---|
| **Tall Radar Tower** | `radome_tower_tall.gltf` | `12.0 m × 12.0 m × 30.0 m` | Iconic tall white cylindrical/octagonal multi-story concrete tower (`ref3` center/left): stepped lower equipment plinth, vertical recessed window slits, circumferential steel catwalk balcony with railing just below the radome collar, large `10.0 m` diameter geodesic white spherical radome (`Frag_Dome_Main`), exterior ladder & cooling chillers. Socket: `Sensor_Radar_Origin`. |
| **Medium Pedestal Radome** | `radome_pedestal_med.gltf` | `10.0 m × 10.0 m × 16.5 m` | Mid-height white octagonal/cylindrical radar pedestal (`ref3` foreground-left): 2-story equipment base with heavy blast door, louvered HVAC vents, flared observation collar deck, `8.0 m` geodesic white spherical radome. Socket: `Sensor_Radar_Origin`. |
| **Coastal Radome Cluster** | `radome_bunker_cluster.gltf` | `26.0 m × 18.0 m × 10.5 m` | Low-profile hardened coastal SIGINT / SATCOM compound (`ref3` center antenna farm): rectangular cream concrete operations bunker with blast doors & perimeter security wall, flanked by 3 staggered ground-level geodesic white radomes (`7.0 m`, `5.0 m`, `4.2 m` diameters) on concrete pads plus a lattice communications mast. Sockets: `Sensor_Radar_Origin`, `Sensor_Satcom_0`, `Sensor_Satcom_1`. |

---

### Category 4: Modular Airfield Kit & Island Placement Pattern (`assets/buildings/airfield/`)
Grounded directly in `ref2_island_airfield_overview.jpg`, designed as a modular snap-grid kit (`45 m` runway width, `18 m` taxiway width, `60 m` module length) plus a machine-readable JSON pattern (`airfield_pattern.json`) that the Gameplay Thread can stamp onto any sufficiently flat island polygon:

| Asset | File | Dimensions (`W × L × Skirt`) | Key Features |
|---|---|---|---|
| **Runway Threshold Tile** | `runway_threshold.gltf` | `52.0 m × 60.0 m` (`45 m` paved + `3.5 m` graded shoulders, `-1.0 m` skirt) | Blast pad chevrons, crisp white ICAO threshold piano keys, painted `09` runway designation numbers, white edge stripes, recessed edge light fixtures, weathered concrete slab joints & subtle rubber tire skid marks. |
| **Runway Mid-Section Tile** | `runway_mid.gltf` | `52.0 m × 60.0 m` (`-1.0 m` skirt) | Repeatable 60 m runway segment with white dashed centerline, touchdown zone bars, solid edge stripes, expansion joints, tire skid weathering, and flush edge light bollards. |
| **Taxiway Straight Tile** | `taxiway_straight.gltf` | `22.0 m × 40.0 m` (`18 m` paved + `2 m` shoulders, `-1.0 m` skirt) | Yellow continuous centerline, double-yellow edge stripes, concrete slab expansion joints, blue taxiway edge lights. Matches `Roads.cs` connector width via tapered road-link socket. |
| **Taxiway 90° Turn / Connector** | `taxiway_turn.gltf` | `40.0 m × 40.0 m` (`-1.0 m` skirt) | Smooth swept-fillet 90° taxiway turn/runway-exit connector with curved yellow centerline, hold-short painted bar, and blue edge lights. |
| **Concrete Apron / Hardstand** | `apron_pad.gltf` | `60.0 m × 40.0 m` (`-1.0 m` skirt) | Heavy reinforced concrete parking apron (`ref2` hangar row apron) with yellow lead-in taxi lines, red safety clearance boundary, tie-down markings, fuel/oil stains, and exact snap sockets for `hangar_small`, `hangar_medium`, `hangar_large`, and `Roads.cs` access roads. |

#### Terrain-Flattening & Road/Hangar Connection Pattern (`assets/buildings/airfield/airfield_pattern.json`)
- Defines 3 ready-to-stamp island airfield templates (`small_outpost_strip`, `medium_fighter_base`, `full_island_airbase`) with:
  - Exact tile positions/rotations,
  - `flatten_footprint_polygon` + `max_allowed_terrain_slope_deg` (`12°`) + `blend_margin_m` (`25 m`) for `TerrainGenerator.cs`,
  - `hangar_slots` (pre-aligned to apron tiles),
  - `road_connect_sockets` (world-offset anchor points where `Roads.cs` A* road ribbons terminate cleanly flush with the apron/taxiway).

---

## 4. Quality & Verification Gates
- Every category is rendered in Blender Cycles with studio daylight HDRI / 3-point sun+sky rig and inspected via **zero-context `aaa_visual_critic` (`Model: "pro"`)** against the saved reference photos (`ref1`, `ref2`, `ref3`).
- All `.gltf` exports use embedded/external 1024–2048px PBR maps (`albedo`, `normal`, `orm`) with clean UV unwraps and smooth/weighted normals (`>= 1` bevel/chamfer on architectural edges where silhouettes catch sun).
- Final verification via Godot 4.7.2 headless import (`--headless --import --quit`) with zero import errors.
