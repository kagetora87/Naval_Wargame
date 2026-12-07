# RIM-162 ESSM & RIM-116 RAM Missiles — Design Spec

## Overview
- **Assets:**
  - `assets/weapons/essm/essm.gltf` (script: `tools/blender/essm/build_essm.py`)
  - `assets/weapons/ram/ram.gltf` (script: `tools/blender/ram/build_ram.py`)
- **References:**
  - `docs/reference/essm/ref1_essm_flight.jpg`, `ref2_essm_launch.jpg`
  - `docs/reference/ram/ref1_ram_studio.png`, `ref2_ram_launch.jpg`
- **Coordinate Convention:** Blender `+Y` = nose forward, `+X` = starboard, `+Z` = up, tail nozzle exit at `Y = 0.00 m` -> glTF `export_yup=True` yields Godot `-Z` forward, `+Y` up.

---

## 1. RIM-162 ESSM (`assets/weapons/essm/essm.gltf`)
- **Dimensions (1:1 real scale):**
  - Length: `3.66 m` (`Y = 0.00` to `3.66 m`)
  - Forward Guidance/Seeker Section (`Y = 2.52..3.66 m`): `Ø 0.203 m` (`R = 0.1015 m`, 8-inch)
  - Conical Diameter Transition (`Y = 2.38..2.52 m`): smooth flare from `R = 0.127 m` to `R = 0.1015 m`
  - Main Rocket Motor & Control Section (`Y = 0.00..2.38 m`): `Ø 0.254 m` (`R = 0.127 m`, 10-inch)
  - Strake Wing Span: `0.50 m` (`R_tip = 0.250 m`); Tail Fin Span: `0.54 m` (`R_tip = 0.270 m`)
- **Geometry & Forms (No Primitives):**
  - Smooth 36-segment tangent-ogive light-grey ceramic radome (`Y = 3.12..3.66 m`) with metallic nose tip cap.
  - Stepped 8"→10" fuselage with circumferential section joint grooves, rivet rings, and dorsal/ventral black launch-shoe lugs (matching `ref2_essm_launch.jpg`).
  - 4 long low-aspect-ratio cruciform strake wings (`Y = 0.36..2.36 m`, 45° X-cruciform) with swept clipped leading/trailing edges and aerodynamic root fillets.
  - 4 swept trapezoidal tail control fins (`Y = 0.04..0.28 m`) with beveled supersonic airfoil profiles and actuator root collars.
  - Machined metallic Thrust Vector Control (TVC) tail ring + recessed carbon-phenolic exhaust nozzle bell at `Y = 0.00 m`.
- **Textures (2048×1024 PBR: albedo, normal, ORM):**
  - Semi-matte US Navy tactical white body, warm off-white radome, crisp yellow warhead band (`Y = 2.40..2.48 m`), deep maroon/brown rocket motor band (`Y = 0.72..0.82 m`), panel/rivet normal grooves, subtle launch soot at tail, plus flush unmirrored left/right `S/N 01594` / `RIM-162` stencil decals.
- **Runtime Hooks (`Sm6Missile.cs` SingleStage / standard missile FX):**
  - `ESSM` (root), `ESSM_Body`, `ESSM_Decal_L`, `ESSM_Decal_R`, `ESSM_Far` (~70 tris)
  - `Exhaust_Sustainer` `(0, 0, 0)`, `Nozzle` `(0, 0, 0)`, `Nose_Tip` `(0, 3.66, 0)`, `Body_Mid` `(0, 1.83, 0)`

---

## 2. RIM-116 RAM (`assets/weapons/ram/ram.gltf`)
- **Dimensions (1.2× scale matching Mk 49 / SeaRAM cells in `weapons/Interceptor.cs`):**
  - Length: `3.36 m` (`Y = 0.00` to `3.36 m`)
  - Body Diameter: `0.152 m` (`R = 0.076 m`)
  - Canard Span: `0.40 m`; Tail Fin Span: `0.44 m` (`RAM_Fin_1..4` hinged at `R = 0.076 m`)
- **Geometry & Forms (No Primitives — matching `ref1_ram_studio.png` & `ref2_ram_launch.jpg`):**
  - Clear hemispherical glass IR seeker dome at nose (`Y = 3.24..3.36 m`) housing a visible dark internal multi-petal IR seeker mirror & gimbal ring, framed by a machined metallic seeker bezel collar.
  - 2 iconic passive RF interferometer antenna prongs extending forward along the nose flanks (`±X` / `±Z` axis) on streamlined tapered root fairings with dark dielectric tips.
  - 4 forward cruciform swept rolling canards (`Y = 2.38..2.64 m`) mounted on a machined bare-stainless actuator collar with actuator port recesses & rivet rings.
  - Multi-section airframe: white guidance/warhead section with yellow warhead band & dark-brown rocket motor band, dorsal cable conduit fairing & umbilical connector, and recessed exhaust nozzle bell.
  - 4 separate cruciform tail fins (`RAM_Fin_1..4`) with local origins at their body-surface hinges (`R = 0.076 m`) so `Interceptor.cs` folds/unfolds them cleanly.
- **Textures (2048×1024 PBR: albedo, normal, ORM):**
  - Crisp US Navy white airframe + machined metallic stainless canard/actuator ring + dark band/conduit/fastener normal details + subtle launch-tube exhaust soot on rear `0.35 m`.
- **Runtime Hooks (`weapons/Interceptor.cs`):**
  - `RAM` (root), `RAM_Body`, `RAM_Fin_1..4`, `RAM_Far` (~50 tris)
  - `Nozzle` `(0, 0, 0)`, `Exhaust_Sustainer` `(0, 0, 0)`, `Nose_Tip` `(0, 3.36, 0)`, `Body_Mid` `(0, 1.68, 0)`
