# Military Fortifications & Perimeter Security Pack — Asset Design Specification

**Target Engine:** Godot 4.7.2 .NET (C#, Forward+ Renderer)  
**Visual Benchmark:** Anno 1800 / Warno / Real-world EABO & island military airbase perimeter fortifications  
**Coordinate Convention:** Right-handed glTF 2.0 (`+Y` up in Godot; Blender `+Z` up exported with standard glTF Y-up transform), 1 unit = 1 meter.

---

## 1. Asset Roster (`assets/buildings/perimeter/`)

| Asset | Dimensions | Gameplay / Rig Hooks | Destructibility Fragments & Sockets |
| :--- | :--- | :--- | :--- |
| `revetment_u_vehicle.gltf` | 14 m inner W × 18 m D × 3.5 m H (outer ~22 m × 22 m with earth berm) | `Vehicle_Bay` (centered inside, facing open `-Y` drive-out exit) | `Foundation_Base`, `Frag_Wall_L`, `Frag_Wall_R`, `Frag_Wall_Rear`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `checkpoint_gate.gltf` | 20.0 m along road × 15.5 m across (fits 9.0 m asphalt road slot cleanly) | `Gate_Arm_Elev` (0–1 boom pivot: `0°` closed -> `+82°` open, sweep-checked), `Light_Socket_0..3` | `Foundation_Base`, `Frag_Guardhouse`, `Frag_Canopy`, `Frag_Barriers`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `guard_tower.gltf` | 4.8 m × 4.8 m base × 9.4 m H (deck @ 6.2 m) | `Searchlight_Rot` (0–1 yaw rotation on roof searchlight), `Searchlight_Beam_Socket` | `Foundation_Base`, `Frag_Tower_Legs`, `Frag_Watch_Cab`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `fence_straight_20m.gltf` | 20.0 m L × 0.5 m W × 3.1 m H (exact `-10..+10 m` snap, open curb ends) | `Snap_Start` (`-10, 0, 0`), `Snap_End` (`+10, 0, 0`) | `Foundation_Base`, `Frag_Fence_Panel`, `Rubble_Base` |
| `fence_corner_90.gltf` | 5.0 m × 5.0 m 90° L-corner × 3.1 m H | `Snap_Start` (`-5, 0, 0`), `Snap_End` (`0, +5, 0`) | `Foundation_Base`, `Frag_Fence_Panel`, `Rubble_Base` |

---

## 2. Structural & Visual Standards
- **Blast Revetment (`revetment_u_vehicle.gltf`):** Precast weathered concrete blast walls with exterior buttresses, wrapped in an organic grass-covered earth berm with `-0.50 m` terrain skirt, concrete floor pad with oil/drainage grates & yellow guide lines, and galvanized camouflage-netting support posts.
- **Security Checkpoint (`checkpoint_gate.gltf`):** Concrete guardhouse with armored tinted observation windows & roof comms/HVAC, cantilevered ribbed steel roof canopy on H-columns with hazard-striped base guards, overhead floodlights, counterweighted red/white striped barrier arm (`Gate_Arm_Elev`), and staggered concrete New Jersey barriers.
- **Perimeter Watchtower (`guard_tower.gltf`):** Concrete footings, X-braced galvanized steel leg frame, caged vertical steel ladder with safety hoops, cantilevered perimeter handrail deck, outward-canted tinted-glass observation cab with ballistic lower apron, and rotating rooftop searchlight (`Searchlight_Rot`).
- **Modular Security Fence (`fence_straight_20m.gltf` & `fence_corner_90.gltf`):** Continuous beveled concrete footing curb with open end-caps (zero seam when tiled), galvanized posts & rails, see-through diagonal chain-link diamond lattice, and angled Y-top barbed-wire arms carrying coiled steel concertina razor-wire helices.
