# Design Spec — F-35B Lightning II (STOVL)

- **Target Export:** `assets/aircraft/f35b/f35b.gltf`
- **References:** `docs/reference/f35b/ref1_f35b_front34_top.jpg` .. `ref8_f35b_side.webp`
- **Coordinate System:** Blender `+Y` forward (Godot `-Z`), `+Z` up (Godot `+Y`), origin `(0, 0, 0)` at fuselage centerline/CG (`Z = 0` is ground-clearance centerline; landing gear wheels touch down at `Z = -1.72 m`).

## 1. Dimensions (1:1 Metric)
- **Overall Length:** `15.61 m` (`Y = +8.10 m` nose tip to `-7.51 m` tailcone/stabilator tip)
- **Wingspan:** `10.67 m` (`X = ±5.335 m`)
- **Overall Height (on gear):** `4.36 m` (`Z = -1.72 m` tire bottom to `+2.64 m` vertical tail tips)
- **Wing Leading-Edge Sweep:** `33.5°`, clipped trapezoidal tips, subtle negative trailing-edge sweep (`-14°`)
- **Vertical Stabilizers:** Twin canted outward at `28°`

## 2. Named Forms & Moving Parts (0-1 Rig Hierarchy)
- **`F35B_Airframe`:** Continuous lofted chined diamond stealth fuselage, Diverterless Supersonic Inlets (DSI) with forward-swept cowl lips, faceted sapphire-amber EOTS chin prism turret, trapezoidal stealth wings, twin canted vertical tails, all-moving horizontal stabilators, real recessed cockpit tub, real recessed circular LiftFan intake duct, real recessed ventral weapons bay & wheel wells.
- **`Canopy` (forward-hinged at `(0, +4.92, +0.54)`):** Smooth flush-seating clamshell arch frame + internal canopy bow + translucent enameled gold-bronze/smoked optical glass dome (`Mat_F35B_EnameledGlass` with clearcoat specular reflection). Swings cleanly forward-upward `+52°` with zero clipping.
- **`Pilot_Seat` + cockpit interior:** Martin-Baker Mk 16 ejection seat sized for a 1.80 m pilot, side consoles, panoramic cockpit display (PCD), glare shield, and `Pilot_Head` empty.
- **STOVL Hover System:**
  - `LiftFan_Door` (rear-hinged at `(0, +0.72, +0.86)`): swings upward `+62°` revealing circular LiftFan duct.
  - `LiftFan_Blades` (at `(0, +1.58, +0.64)`): 18-blade fan rotor inside the recessed circular duct.
  - `AuxInlet_Door_L`, `AuxInlet_Door_R`: gull-wing auxiliary intake doors behind LiftFan door.
  - `Nozzle_3BSD` (at `(0, -6.10, +0.04)`): 3-Bearing Swivel sawtooth stealth exhaust nozzle swiveling cleanly downward up to `95°`.
  - `Exhaust_Engine` (child of `Nozzle_3BSD`), `Exhaust_LiftFan` (ventral lift-fan nozzle empty).
- **Retractable Tricycle Landing Gear:**
  - `Gear_Nose`, `Gear_Main_L`, `Gear_Main_R` (oleo struts, chrome pistons, torque links, treaded tires, hub rims, nose landing light) + `Gear_Door_Nose`, `Gear_Door_Main_L`, `Gear_Door_Main_R`.
- **Internal Weapons Bay & External Wing Pylons:**
  - `Bay_Door_L`, `Bay_Door_R` (serrated stealth ventral bay doors opening outward `88°`), `Bay_Pylon_L`, `Bay_Pylon_R` (internal missile attach empties).
  - `Pylon_In_L`, `Pylon_In_R`, `Pylon_Mid_L`, `Pylon_Mid_R`, `Pylon_Out_L`, `Pylon_Out_R` (6 sculpted stealth under-wing pylons + attach empties).
- **`F35B_Far`:** Low-poly far LOD (≤ 300 tris).

## 3. Materials (2048×2048 PBR)
- **Have Glass V RAM Skin (`f35b_skin_albedo/normal/orm.png`):** Dark metallic gunmetal grey `(0.26, 0.275, 0.295)` with lighter-grey serrated zig-zag RAM tape panel lines across dorsal deck, wings, intakes, and tail, plus low-vis USMC `VMFA-121` / `MARINES` / US star-and-bar insignia.
- **Enameled Canopy Glass (`Mat_F35B_EnameledGlass`):** Smoked gold-amber translucent glass (`alpha ~0.58`, `roughness ~0.04`, `Coat Weight = 1.0`, `Coat IOR = 1.65`) so the pilot seat and consoles are clearly visible inside while the canopy reads as rich reflective enameled glass.
