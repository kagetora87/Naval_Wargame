# Ship Parts & Type 517A/517B VHF Radar — AAA Design Specification

All 4 modular assets are built in `D:\Naval Wargame` using Blender 5.2 Python (`tools/blender/props/build_ship_parts_and_517.py`), calibrated to the DDG-51 Nano Banana 3 neutral naval haze-grey PBR paint system, equipped with Cycles GPU 3D `UV2` baked ambient occlusion (`ModelRig.cs` `AOOnUV2 = true`), verified via 4-view orthographic/3/4 studio renders and zero-context AAA Visual Critic passes, and imported into Godot 4.7.2.

---

## 1. Quick-Acting Watertight Door (WTD)
- **Output:** `D:\Naval Wargame\assets\props\watertight_door\watertight_door.gltf`
- **References:** `docs/reference/ship_parts_and_517/wtd/ref1_wtd_front34.webp`, `ref2_wtd_side34.jpg`
- **Dimensions & Mounting:**
  - Flush bulkhead-mount convention: back coaming plane at `Y = 0.0`, exterior face pointing `+Y`, bottom sill at `Z = 0.0`, centered in `X = 0.0`.
  - Overall frame: width `0.84 m`, height `1.86 m`, corner radius `0.20 m`, coaming depth `0.065 m`.
  - Raised watertight door leaf: width `0.68 m`, height `1.70 m`, corner radius `0.15 m`, projecting to `Y = 0.095 m`, framed by a dark rubber perimeter gasket seal.
- **Hero Mechanical Details:**
  - **10 Perimeter Quick-Acting Locking Dogs:** 3 port (`Z = 0.48, 0.93, 1.38`), 3 starboard (`Z = 0.48, 0.93, 1.38`), 2 top angled (`±0.16, Z = 1.72`), 2 bottom angled (`±0.16, Z = 0.14`). Each dog features a brushed stainless-steel cam bar + beveled striker wedge + dark gunmetal hex/cylindrical pivot spindle.
  - **2 Heavy Strap Hinges (port edge):** Upper (`Z = 1.46`) and lower (`Z = 0.40`) welded leaf straps with cylindrical hinge barrels and pins.
  - **Internal Stiffening Pads:** Subtle raised welded rectangular backing pads (2×2 center grid + 6 perimeter dog backing pads) matching the reference silhouette.
  - **Long Cranked Quick-Acting Handle (starboard side):** Central pivot boss at `(0.34, 0.095, 0.80)`, angled cranked stainless-steel lever bar sweeping down-left to `(0.06, 0.155, 0.44)` with a turned spherical ball knob.
- **Materials:** Neutral naval haze-grey painted steel (`#A2AAB3` calibrated), brushed stainless steel (dogs/handle), dark gunmetal (pivot spindles/hinge pins), matte black rubber (perimeter gasket).
- **Hierarchy:** `PROP` → `PROP_Main` (LOD0) + `PROP_Far` (Far LOD).

---

## 2. Naval Porthole (Scuttle)
- **Output:** `D:\Naval Wargame\assets\props\porthole\porthole.gltf`
- **Reference:** `docs/reference/ship_parts_and_517/porthole/ref1_porthole_front.webp`
- **Dimensions & Mounting:**
  - Flush hull/bulkhead-mount convention: back mounting flange at `Y = 0.0`, exterior face pointing `+Y`, centered at `(0, 0, 0)`.
  - Outer bolted mounting flange: `R_out = 0.23 m` (`0.46 m` diameter), thickness `0.020 m`, with **8 evenly spaced domed rivet/bolt heads** at `R = 0.195 m`.
  - Raised stepped cylindrical bezel ring: `R_out = 0.165 m`, `R_in = 0.132 m`, projecting to `Y = 0.072 m`, with beveled outer rim lip and dark rubber inner glass gasket.
- **Hero Mechanical Details:**
  - **Left-side Heavy Double-Knuckle Hinge (`-X`):** Twin cast hinge ears + vertical cylindrical hinge barrel & pin at `X = -0.175 m`.
  - **Two Right-side Clamping Dog Lugs (`+X`, ±36°):** Cast slotted lug blocks straddling the bezel rim with hinged steel T-bolt / eye-loop clamping dogs.
  - **Deeply Recessed Dark Reflective Marine Glass:** Dark blue-charcoal low-roughness glass pane (`R = 0.133 m`, `roughness = 0.06`, `metallic = 0.15`) recessed at `Y = 0.036 m` over a pitch-black interior backing disc (`Y = 0.015 m`) so it catches crisp sky/water specular reflections without looking flat.
- **Materials:** Neutral naval haze-grey painted steel (flange, bezel, hinge ears, dog blocks), brushed stainless steel (hinge pin, clamping eye-bolts, rivet caps), matte black rubber (gasket), dark marine glass.
- **Hierarchy:** `PROP` → `PROP_Main` (LOD0) + `PROP_Far` (Far LOD).

---

## 3. Type 517A VHF Air-Search Radar (4-Yagi 2×2 Array)
- **Output:** `D:\Naval Wargame\assets\radars\type517a\type517a.gltf`
- **Reference:** `docs/reference/ship_parts_and_517/type517/ref1_type517a_4yagi.jpg`
- **Dimensions & Rigging:**
  - `RADAR` → `RADAR_Base` (fixed masthead mounting flange + cylindrical pedestal neck `Z = 0.0..0.42 m`, `R = 0.24 m` flange / `0.15 m` neck) → `RADAR_Spin` (rotating at `Z = 0.42 m`, yaw about `+Z`).
  - **Rotating Drive Gearbox & Masthead Coupling (`Z = 0.0..0.52 m` local):** Stepped cylindrical housing with side rectangular motor/drive gearbox, cable junction gland, and top saddle yoke.
  - **Central Tubular Cross-Boom:** Horizontal steel tube spanning `X = -2.20..+2.20 m` (`4.40 m` wide, `R = 0.060 m`) with central reinforcing clamp sleeve.
  - **4 Long Parallel Yagi Booms (2×2 Configuration):**
    - Positioned at `X = ±1.45 m`, `Z = +1.05 m` (upper pair) and `Z = -0.65 m` (lower pair) relative to cross-boom center (`Z_boom = 0.56 m`), each boom `3.80 m` long (`Y = -1.60..+2.20 m`, pointing `+Y` forward).
    - **X-Braced Tubular Support Struts:** Diagonal steel struts radiating cleanly from the central cross-boom clamps (`X = ±0.55, ±1.45`) out to each of the 4 Yagi booms, plus horizontal tie-bars.
    - **Yagi Elements per Boom:** 9 tapered horizontal cross-dipoles along the forward boom (`Y = -1.25..+2.10 m`, director lengths tapering smoothly forward from `1.05 m` to `0.78 m`, rod radius `0.011 m` for clean silhouette readability), plus an angled **rear V/corner-reflector dipole assembly** at `Y = -1.55 m` and curved black coaxial feeder cables routed back to the central rotary joint.
- **Materials:** Neutral naval haze-grey painted steel (pedestal, gearbox, cross-boom, struts), dark satin gunmetal/anodized aluminum (Yagi booms & dipoles), matte black rubber (coaxial feeder cables).

---

## 4. Type 517B VHF Anti-Stealth Air-Search Radar (8-Yagi 4×2 Wide Array)
- **Output:** `D:\Naval Wargame\assets\radars\type517b\type517b.gltf`
- **Reference:** `docs/reference/ship_parts_and_517/type517/ref2_type517b_8yagi.jpg`
- **Dimensions & Rigging:**
  - `RADAR` → `RADAR_Base` (fixed masthead flange + open lattice/framed pedestal column `Z = 0.0..0.55 m`) → `RADAR_Spin` (rotating at `Z = 0.55 m`, yaw about `+Z`).
  - **Heavy Perforated Central Horizontal Torque Beam (`Z = 0.50 m` local):** Wide rectangular box-section structural beam (`5.80 m` wide, `0.36 m` tall, `0.30 m` deep) featuring **12 recessed circular lightening holes** along both front and rear faces (matching the iconic Type 517B silhouette in `ref2`), flanked by bolted end caps and a heavy central azimuth drive yoke.
  - **8 Long Parallel Yagi Booms (4×2 Configuration):**
    - 4 columns across `X = -2.65, -0.90, +0.90, +2.65 m` × 2 rows (`Z_upper = +1.30 m`, `Z_lower = -0.78 m` relative to beam center), each boom `3.90 m` long (`Y = -1.65..+2.25 m`, pointing `+Y` forward).
    - **V-Braced & Vertical Tubular Truss Struts:** Clean triangular V-struts + vertical stanchions tying each upper and lower Yagi boom rigidly to the perforated central torque beam, plus rear diagonal stabilizer struts.
    - **Yagi Elements per Boom:** 9 horizontal dipoles per boom (tapering smoothly toward the forward tip) + rear corner-reflector cross-dipoles + black coaxial phase-matched feeder cables running cleanly into the central beam.
- **Materials:** Neutral naval haze-grey painted steel (pedestal, perforated torque beam, truss struts), dark gunmetal (lightening-hole recesses, gearbox trim, Yagi booms & dipoles), matte black rubber (feeder cables).
