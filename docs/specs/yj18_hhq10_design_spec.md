# Design Spec — YJ-18 Anti-Ship Cruise Missile & HHQ-10 (FL-3000N) 24-Cell Launcher

## 1. YJ-18 Heavy VLS Anti-Ship Cruise Missile (`assets/weapons/yj18/yj18.gltf`)
- **References:** `docs/reference/yj18/ref1_yj18_profiles.png` .. `ref4_yj18_rear34.png`.
- **Dimensions (Real-world 1:1 metric, Blender `+Y` forward -> Godot `-Z` forward):**
  - Overall length with booster: **8.20 m** (cruise body `6.80 m`, separable aft VLS booster `1.40 m`).
  - Main cylindrical fuselage diameter: **0.533 m** (`r = 0.2665 m`), centered around origin `Y = +4.10..-4.10` m.
  - Deployed wing span: **2.85 m** (`±1.425 m`), narrow high-aspect-ratio straight/slightly swept wings emerging from dorsal recessed slot.
- **Named Forms:**
  - Smooth grey ogive radome nosecone (`+4.10..+2.95 m`) with crisp red separation seam band behind the nose fairing.
  - White/off-white cylindrical fuselage with dark metallic structural clamp bands, rivet lines, dorsal wing-bay slot housing, ventral flush intake/conduit spine fairing, and crisp serial/maintenance markings (`Y182026072833195`).
  - Tapered aft boat-tail (`-2.05..-2.70 m`) with internal turbojet sustainer nozzle (`Exhaust_Sustainer`).
  - **Pop-out wings (`Wing_L`, `Wing_R`):** Hinge pivots at the dorsal root so they fold cleanly into the dorsal slot at launch and swing 90° out for cruise.
  - **4 Folding cruciform tail fins (`Fin_1..4`):** Swept trapezoidal fins hinged on the tapered boat-tail (folding flat against the body inside VLS, deploying out in flight).
  - **Separable Aft VLS Booster (`YJ18_Booster`):** White forward booster collar + weathered dark-steel aft TVC shroud + 4 perforated lattice/grid stabilizing pads + multi-port recessed TVC exhaust nozzle ring (`Exhaust_Booster`).
- **LOD Budget:** LOD0 ≤ 12,000 tris; `YJ18_Far` ≤ 220 tris.

## 2. HHQ-10 (FL-3000N) 24-Cell Point-Defense SAM Launcher (`assets/mounts/hhq10/hhq10.gltf`)
- **References:** `docs/reference/hhq10/ref1_hhq10_front34.png` .. `ref7_hhq10_under_front.png`.
- **Dimensions (Real-world 1:1 metric, origin `(0,0,0)` flush on deck, `+Y` forward):**
  - Ribbed dark-steel circular deck pedestal: `R = 0.96 m`, `Z = 0.00..0.28 m` (`MOUNT_Base`).
  - Beveled octagonal turntable + tall tapered twin-pillar U-yoke (`MOUNT_Train` at `Z = 0.28 m`): width `2.18 m`, pillar height `2.36 m`, open central U-bay.
  - Elevating 24-cell stepped faceted missile box (`MOUNT_Elev` at `Z_local = 1.62 m`): length `2.62 m`, width `1.22 m`, height `1.52 m`.
- **24-Cell Honeycomb Layout (`4-5-4-5-4-2 = 24`):**
  - Staggered rows of 4, 5, 4, 5, 4 cells, plus 2 bottom corner cells flanking the central rectangular ventral electronics/sensor box (with dark louvered cooling grille on the front underside and sloped fairing on the rear underside).
  - **Real Hollow Launch Tubes:** All 24 cells are genuine perforated 16-segment hollow brushed-steel cylinders passing front-to-back through the launcher pod.
  - **Emptying Rig (`PointDefence.cs` + `MountModules.cs`):**
    - `MOUNT_01..24`: cell mouth empties on front face
    - `MOUNT_Round_01..24`: individually hideable bright amber-yellow circular frangible front covers (hiding any cell exposes the real hollow brushed-steel tube interior!)
    - `MOUNT_Muzzle`: center muzzle reference empty
    - `MOUNT_Far`: low-poly far LOD (≤ 260 tris)
- **MountKindDef:** `ships/mounts/kinds/hhq10.tres` (`Train ±180°`, `Elev -15°..+80°`).
