# Island Roads, Power Grid & Diesel Generators — Asset Design Specification

**Target Engine:** Godot 4.7.2 .NET (C#, Forward+ Renderer)  
**Visual Benchmark:** Anno 1800 / Warno / Real-world island military & industrial logistics infrastructure  
**Coordinate Convention:** Right-handed glTF 2.0 (`+Y` up in Godot; Blender `+Z` up exported with standard glTF Y-up transform), 1 unit = 1 meter.  
**Reference Alignment:**
- `docs/reference/island_utilities/ref1_power_tower_lines.jpg` — Steel lattice high-voltage transmission pylons, crossarms, ceramic disc insulator strings, jumper loops, and catenary cables
- `docs/reference/island_utilities/ref2_generator_large_container.jpg` — 40ft containerized industrial diesel generator on heavy tandem-axle flatbed semi-trailer with large intake louvers, service door, and landing legs
- `docs/reference/island_utilities/ref3_generator_mobile_trailer.jpg` — Compact towable white soundproof tactical diesel generator with recessed 6-socket distribution panel, control screen, E-stop, outrigger jacks, and tow hitch
- `world/Roads.cs` & `world/road.gdshader` — Existing spline road widths: **9.0 m** asphalt (`7.0 m` carriageway + `1.0 m` shoulders) and **4.0–5.0 m** dirt track (twin wheel ruts + grassy center crown)

---

## 1. Modular AAA Road Kits (`assets/buildings/roads/`)

All road tiles include a `-0.60 m` angled terrain-skirt edge so they seat flush on gentle island slopes without floating gaps, plus high-resolution procedural PBR textures (`albedo`, `normal`, `orm`) usable both by the `.gltf` meshes and by `world/road.gdshader`.

### Asphalt Road Kit (`assets/buildings/roads/asphalt/`, 9.0 m total width)
| Asset | Footprint | Key Details |
| :--- | :--- | :--- |
| `road_asphalt_straight_20m.gltf` | 20 m × 9.0 m | Crowned 7.0 m weathered asphalt, dual tire-wear tracks, faded dashed centerline + solid edge lines, beveled concrete curbs, 1.0 m gravel verge, recessed storm drain grates |
| `road_asphalt_curve_90.gltf` | 90° sweep (`R = 14 m`) | Continuous curved asphalt & curbs, curved lane markings, outer galvanized W-beam guardrail with reflector posts |
| `road_asphalt_junction_t.gltf` | 20 m × 14.5 m | Filleted curb corners, white stop bar, pedestrian crosswalk stripes, cast-iron utility manhole |
| `road_asphalt_junction_x.gltf` | 20 m × 20 m | 4-way filleted curbs, 4 stop bars & crosswalks, central storm/utility manhole |

### Dirt Road Kit (`assets/buildings/roads/dirt/`, 5.0 m total width)
| Asset | Footprint | Key Details |
| :--- | :--- | :--- |
| `road_dirt_straight_20m.gltf` | 20 m × 5.0 m | Physically sculpted twin wheel ruts (`-0.08 m`), raised grassy/scrub center crown, organic compacted gravel shoulders, scattered roadside stones & drainage culvert headwall |
| `road_dirt_curve_90.gltf` | 90° sweep (`R = 12 m`) | Banked twin wheel ruts, center grass crown, timber/white-painted roadside reflector posts |
| `road_dirt_junction_t.gltf` | 16 m × 12 m | Flared gravel/mud apron with intersecting rut blends and corrugated concrete culvert pipe |
| `road_asphalt_to_dirt_transition.gltf` | 12 m × 9.0 m → 5.0 m | Tapered concrete apron transition from 9.0 m paved asphalt to 5.0 m rutted dirt track with steel edge bollards |

---

## 2. Power Grid & Diesel Generators (`assets/buildings/power/`)

All power assets include named **wire/cable sockets** for procedural or modular power network routing (`Generator -> Substation -> Distribution Poles / HV Towers -> Buildings`) and full **destructibility** (`Foundation_Base`, `Frag_*`, `Rubble_Base`, `Fire_Socket_*`, `Smoke_Socket_*`).

| Asset | Dimensions | Interactive / Connection Sockets | Destructible Fragments |
| :--- | :--- | :--- | :--- |
| `power_tower_hv.gltf` | 7.6 m × 7.6 m × 28.0 m H | `Wire_Socket_Top`, `Wire_Socket_L0..1`, `Wire_Socket_R0..1`, `Wire_Socket_L2`, `Wire_Socket_R2` | `Foundation_Base`, `Frag_Tower_Lower`, `Frag_Tower_Upper`, `Rubble_Base`, `Fire_Socket_0`, `Smoke_Socket_0` |
| `power_pole_dist.gltf` | 1.2 m × 2.8 m × 11.5 m H | `Wire_Socket_L`, `Wire_Socket_C`, `Wire_Socket_R`, `Building_Drop_Socket` | `Foundation_Base`, `Frag_Pole_Shaft`, `Frag_Transformer`, `Rubble_Base`, `Fire_Socket_0` |
| `power_line_span_40m.gltf` | 40.0 m L × 8.4 m W | `Span_Start`, `Span_End` (catenary sagged 3-phase + ground wire + aviation marker spheres) | `Power_Lines_Mesh` |
| `power_substation_small.gltf` | 14.0 m × 10.0 m × 6.2 m H | `Wire_In_Socket_0..2`, `Wire_Out_Socket_0..2`, `Gen_Feed_Socket` | `Foundation_Base`, `Frag_Transformer`, `Frag_Gantry`, `Frag_Switchgear`, `Rubble_Base`, `Fire_Socket_0..2`, `Smoke_Socket_0` |
| `diesel_generator_large.gltf` | 12.2 m L × 2.5 m W × 4.0 m H | `Power_Out_Socket`, `Exhaust_Socket_0..1` | `Foundation_Base`, `Frag_Chassis`, `Frag_Generator_Body`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `diesel_generator_mobile.gltf` | 4.8 m L × 1.8 m W × 2.2 m H | `Power_Out_Socket`, `Exhaust_Socket_0`, `Tow_Hitch_Socket` | `Foundation_Base`, `Frag_Trailer`, `Frag_Generator_Body`, `Rubble_Base`, `Fire_Socket_0`, `Smoke_Socket_0` |
