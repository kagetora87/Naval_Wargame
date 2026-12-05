# Sonobuoy Design Spec — AN/SSQ-53G (DIFAR) & AN/SSQ-62F (DICASS)

## 1. Variants & Real-World Reference Basis
Both sonobuoys conform to the standard **NATO A-size** expendable cylindrical form factor so they fit both the **MH-60R** (port 25-tube LAU-126/A horizontal launcher) and **P-8A Poseidon** (rotary/pressurized internal launchers).

| Feature | AN/SSQ-53G (DIFAR — Passive) | AN/SSQ-62F (DICASS — Active) |
|---|---|---|
| **Role** | Passive directional listening (5 Hz–2.4 kHz + magnetic compass + GPS) | Command-active sonar pinging (CW/LFM) + directional range/bearing/Doppler |
| **Launch Canister** | NATO A-size: `D = 0.124 m` (4.875 in), `L = 0.914 m` (36.0 in) | NATO A-size: `D = 0.124 m` (4.875 in), `L = 0.914 m` (36.0 in) |
| **Canister Paint & Band** | White satin military casing matching `ref1_descent.png`; black top collar & bottom cap; **navy-blue passive ID band**; crisp `AN/SSQ-53G DIFAR`, `ULTRA`, EFS dial recesses, water-inlet ports, yellow LiSO₂ hazard triangle | White satin military casing; black top collar & heavy reinforced bottom cap; **crimson-red active ID band**; crisp `AN/SSQ-62F DICASS`, `ULTRA`, CFS/EFS recesses, water-inlet ports, yellow LiSO₂ hazard triangle |
| **Stabilizing Parachute** | 4-panel cruciform (cross) white ripstop canopy with circular apex vent & 16 taut shroud lines (matching `ref1_descent.png`) | Same 4-panel cruciform ripstop canopy & 16 shroud lines (slightly larger canopy span for heavier 17 kg unit) |
| **Surface Float Bladder** | **High-visibility golden-yellow** inflated biconical / lobed urethane-coated float bag (matching `ref2_deployed_diagram.png`) with dark rubber seam ribs & waterline damper skirt | **High-visibility international safety-orange** inflated biconical / lobed float bag (instantly distinct from DIFAR at RTS height) with dark rubber seam ribs & damper skirt |
| **Surface Antenna** | Vertical VHF monopole whip (`0.48 m` above float crown) + compact GPS patch dome on top cap | Dual-band VHF/UHF whip (`0.54 m` above float crown) with black base loading coil + GPS patch dome |
| **Surface Electronics** | Submerged anodized dark-grey cylinder (`D = 0.114 m`, `H = 0.17 m`) with seawater intake slots | Slightly deeper anodized dark-grey cylinder (`D = 0.116 m`, `H = 0.21 m`) with UHF receiver/battery housing ribs |
| **Subsurface Sensor Unit** | Compact passive directional hydrophone + acoustic cage (`D = 0.106 m`, `L = 0.44 m`), 4 folding damping vanes (`Vane_1..4`), 4-wire suspension bridle & top decoupler plate | Heavier active piezoelectric ceramic transducer drum (`D = 0.114 m`, `L = 0.56 m`) with ribbed bronze/ceramic stave emitter rings, 4 larger folding vanes (`Vane_1..4`), heavy lower ballast cap, 4-wire bridle & decoupler plate |

## 2. Coordinate, Grounding & Lifecycle Architecture
- **Axes (`export_yup=True`):** Blender `+Y` forward, `+X` right, `+Z` up → Godot `-Z` forward, `+X` right, `+Y` up.
- **Multi-stage Gameplay Node Hierarchy** (under root `Sonobuoy_DIFAR` / `Sonobuoy_DICASS`):
  1. `Canister_Assembly` (origin `(0, 0, 0)`, bottom cap flush at `Z = 0.0`, top collar at `Z = 0.914 m`):
     - `Canister_Body` — full A-size outer aluminum tube, top/bottom black polymer end-caps, recessed EFS/channel programming dials, water-inlet holes, bottom seawater vents, stenciled 2048×2048 PBR texture.
     - `Parachute_Assembly` (parented to `Canister_Assembly` at `(0, 0, 0.914)`):
       - `Parachute_Canopy` — 4-panel cruciform white ripstop canopy with central circular vent hole, curved billowed arms, stitched seam normal detail.
       - `Parachute_Shrouds` — 16 thin angled shroud cords (4 per cruciform arm) converging onto a metallic swivel ring at the canister top collar.
  2. `Surface_Float_Unit` (origin `(0, 0, 0)` = exact **waterline** in Godot `Y = 0.0`):
     - `Float_Bladder` — inflated biconical/lobed high-vis rubberized float collar with molded vertical seam ribs, top RF bulkhead collar, and GPS patch dome.
     - `Antenna_Base` (pivot at top of RF collar, tilts `0°` vertical to `±25°` wave sway, or `90°` stowed → `0°` erect):
       - `Antenna_Whip` — tapered flexible dark-steel/fiberglass VHF (or VHF/UHF coil) monopole whip with small orange/red tip bead.
     - `Surface_Electronics` — dark gunmetal submerged electronics/battery housing beneath the float bladder + stabilizing damper ring.
     - `Attach_Cable_Top` — empty at base of `Surface_Electronics` where the suspension tether attaches.
  3. `Subsurface_Transducer_Unit` (origin at top decoupler cable-attach point, placed at `Z = -0.82 m` in default glTF rest pose; C# translates down to operational depth `-Y` in Godot):
     - `Transducer_Body` — decoupler plate, 4-wire suspension bridle, upper collar, acoustic hydrophone cage (DIFAR) or piezoelectric ceramic projector staves (DICASS), and lower seawater battery/scuttle housing.
     - `Vane_1` .. `Vane_4` — 4 articulated folding stabilization vanes mounted at 90° intervals around the upper collar; pivot axis folds from `0°` (stowed vertical flush against cylinder) to `90°` (deployed horizontal).
     - `Attach_Cable_Bottom` — empty at `(0, 0, 0)` local on decoupler plate.
  4. `Suspension_Cable` — 1.0 m unit-height thin dark braided tether cylinder between `Attach_Cable_Top` and `Attach_Cable_Bottom` (C# scales along Y to match any deployed depth).
  5. `Sonobuoy_Far` — low-poly RTS far LOD (`< 120` tris) of the high-visibility floating buoy + bold antenna silhouette so deployed sonobuoy fields read cleanly at 100–600 m.

## 3. Materials & 2048×2048 PBR Textures
Each variant generates its own real 2048×2048 PBR texture atlas (`*_albedo.png`, `*_normal.png`, `*_orm.png`):
- **Canister Satin White Coat:** Crisp stencil typography (`AN/SSQ-53G` / `AN/SSQ-62F`, `DIFAR` / `DICASS`, `ULTRA`, `SERIAL No`, `CH / DEPTH`), color-coded ID band, yellow/black lithium hazard triangle, recessed circular EFS dial ports & water inlets, fine aluminum seam & slight handling wear.
- **Ripstop Parachute Fabric:** Subtle woven ripstop grid normal/roughness breakup, stitched hem reinforcement along panel edges, slightly translucent off-white albedo (`0.86–0.92`).
- **Inflated Urethane Float Bladder:** High-vis golden-yellow (DIFAR) or fluorescent safety-orange (DICASS) with subtle welded-seam ridges, rubberized satin sheen (`roughness ~0.38–0.48`), and slight saltwater waterline weathering near the base.
- **Subsurface Anodized Metal & Piezo Transducer:** Brushed dark gunmetal aluminum, machined collar grooves, copper/bronze ceramic acoustic staves (DICASS) or perforated dark-steel hydrophone cage (DIFAR), and matte black damper vanes.
