# Island Command & Port Operations Pack — Design & Technical Specification

**Target Engine:** Godot 4.7.2 (.NET / C#, Forward+, GLTF 2.0)  
**Visual Benchmark:** Anno 117 / Broken Arrow RTS architectural & industrial fidelity  
**References:**
- `docs/reference/island_command/ref1_crane_blue_aerial.jpg`, `ref2_crane_blue_waterfront.jpg`, `ref3_crane_orange_stowed.jpg` (Ship-to-Shore STS container gantry cranes in teal-blue & industrial orange, active horizontal boom & stowed raised boom)
- `docs/reference/island_command/ref4_atc_tower.jpg` (tall flared-shaft military airfield ATC tower with canted 360° glass cab, base ops building & rooftop antenna array)
- `docs/reference/island_command/ref5_military_hq.jpg` (monumental sandstone-grey 3-story military command HQ with arched/recessed bays, fluted pilasters, grand portico & ceremonial flagpole plaza)

---

## 1. Asset Specifications & Interactive Rigs

### Category 1: Modular Pier Cargo Cranes (`assets/buildings/cranes/`)
Designed to sit anywhere along our modular `pier_straight.gltf` or `quay_wall_straight.gltf` decks (`18.0 m` rail gauge spanning cleanly across the pier deck, leaving central truck lanes open beneath the portal!).

| Asset | File | Dimensions (`Rail Gauge × Boom × Height`) | Interactive Rig (`0–1` Controls) |
|---|---|---|---|
| **STS Cargo Crane (Teal-Blue)** | `crane_sts_blue.gltf` | `18.0 m` gauge × `54.0 m` boom (`36 m` ship outreach + `18 m` shore backreach) × `42.0 m` apex | `Crane_Boom_Elev` (`0°` working horizontal .. `+72°` stowed up for ship passage), `Crane_Trolley_Slide` (`X = -15 m .. +33 m` along boom), `Crane_Spreader_Hoist` (`Z = -22 m .. 0 m` drop to pier/ship deck) + `Cargo_Attach_Socket` (40ft/20ft container hook!). |
| **STS Cargo Crane (Safety-Orange)** | `crane_sts_orange.gltf` | Same modular `18.0 m` pier gauge | Identical working rig in high-visibility port safety-orange (`ref3`) with white machinery house & warning stripes. |

- **Destructibility:** `Foundation_Base` (crane rail sleeper strips), `Frag_Portal_Legs`, `Frag_Machinery_House`, `Frag_Boom_Arm`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0`, `Hit_Center`.

---

### Category 2: Air Traffic Control (ATC) Towers (`assets/buildings/atc/`)
Grounded in `ref4_atc_tower.jpg`:

| Asset | File | Dimensions (`W × D × H`) | Key Features |
|---|---|---|---|
| **Main Airbase ATC Tower** | `atc_tower_main.gltf` | `26.0 × 22.0 × 38.0 m` (tower shaft `7.6 m` wide, cab at `32.5 m`) | Single-story cream-stucco & terracotta-brick base operations wing with dark standing-seam roof & walled mechanical yard; tall fluted cream-concrete & brick-infill shaft flaring sharply outward at `26 m` into a cantilevered equipment gallery with perimeter railing; **canted outward-sloping 360° dark-glass octagonal ATC control cab** (`15°` glare-reducing outward tilt!) with structural mullions, visible interior console desk, overhanging sunshade roof, perimeter catwalk railing, rooftop **rotating approach radar (`Radar_Rot`)**, whip antenna forest, and aviation obstruction beacon! |
| **Compact Outpost ATC Tower** | `atc_tower_compact.gltf` | `14.0 × 14.0 × 24.0 m` | Streamlined island-strip ATC tower with 2-story concrete base ops house, flared concrete shaft, canted 360° glass observation cab, catwalk railing, and `Radar_Rot`. |

- **Destructibility:** `Foundation_Base`, `Frag_Base_Ops`, `Frag_Tower_Shaft`, `Frag_ATC_Cab`, `Rubble_Base`, `Fire_Socket_0..2`, `Smoke_Socket_0`, `Hit_Center`, `Sensor_ATC_Origin`.

---

### Category 3: Military HQ Building (`assets/buildings/hq/`)
Grounded directly in `ref5_military_hq.jpg`:

| Asset | File | Dimensions (`W × D × H`) | Key Features |
|---|---|---|---|
| **Military Command HQ** | `military_hq.gltf` | `54.0 × 26.0 × 17.5 m` (plus `58 × 20 m` ceremonial plaza apron) | Monumental 3-story warm sandstone-grey modernist/neoclassical command headquarters (`ref5`): symmetrical left/right recessed colonnade wings + elevated central command hall, **full-height fluted pilasters**, tall recessed arched & multi-pane dark-glass windows, ground-floor covered perimeter colonnade, cantilevered grand entrance portico with wide ceremonial granite steps, deep overhanging cornice + pitched standing-seam roof crown with rooftop comms array, and **ceremonial twin-flagpole plinth** (`Flag_Socket_0`, `Flag_Socket_1`) centered on the paved front parade plaza! |

- **Destructibility:** `Foundation_Base`, `Frag_Wing_L`, `Frag_Wing_R`, `Frag_Center_Hall`, `Frag_Entrance_Portico`, `Frag_Roof_Main`, `Rubble_Base`, `Fire_Socket_0..3`, `Smoke_Socket_0..1`, `Hit_Center`, `Road_Connect_Front`.
