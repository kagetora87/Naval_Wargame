# Design Spec: Modular Naval Sensor Suite — AN/SLQ-32(V)3, Type 364 & AN/SPY-1D

**Target Workspace:** `D:\Naval Wargame`
**Output Directories:**
- `assets/radars/slq32/slq32.gltf`
- `assets/radars/type364/type364.gltf`
- `assets/radars/spy1d/spy1d.gltf`

**Material, Texture & AO Standards:**
- Uses the upgraded **Nano Banana 3 DDG-51 PBR paint maps** (`assets/ships/ddg51/textures/paint_{albedo,normal,orm}.png`) for USN haze-grey painted steel on SLQ-32 and SPY-1D.
- Dedicated rust-free matte dielectric composite textures for fiberglass radomes and phased-array faces (zero iron rust on composite surfaces).
- **Cycles 3D `UV2` Baked Ambient Occlusion (`1024×1024`, 32 spp)** wired via `UV2 → AO_BAKE → SeparateColor.R → glTF Material Output.Occlusion` matching `ModelRig.cs` (`AOOnUV2 = true; AOLightAffect = 0.45f;`).
- Unified `srgb_to_lin()` calibration for all solid PBR materials, `EDGE_SPLIT` auto-smooth (`32°–40°`), and low-poly `*_Far` LODs.

---

## 1. AN/SLQ-32(V)3 EW Suite (`assets/radars/slq32/slq32.gltf`)
- **References:** `docs/reference/sensors/slq32/ref1..ref6`
- **Coordinates:** Origin `(0, 0, 0)` at center of deck pedestal base; `+Y` outward/forward (central front nose faces `+Y`); `+Z` up.
- **Dimensions:** Overall height `~2.12 m` (`Z = 0.00..2.12 m`), pedestal base `0.86 × 0.86 m` (`Z = 0.00..0.92 m`), flared gusseted collar `Z = 0.92..1.30 m`, truncated V-wedge armored housing `W = 2.28 m × D = 1.48 m × H = 0.80 m` (`Z = 1.30..2.10 m`).
- **Named Components (`SLQ32_Base`, `SLQ32_Far`):**
  - Square welded deck pedestal (`0.86 × 0.86 × 0.92 m`) with bottom trim lip and **twin bolted oval/stadium watertight inspection hatches** (`16` perimeter bolts each) on left/right flanks (`ref1`–`ref5`).
  - Flared gusseted transition collar (`Z = 0.92..1.30 m`) with **4 vertical triangular stiffening ribs** on each angled flank + bolted rectangular inspection plates on front & rear faces (`ref1`/`ref4`/`ref5`).
  - Truncated V-wedge armored upper housing: wide flat rear electronics enclosure (`ref2`/`ref5`), two symmetric angled outer wings (`±28°` swept back from central front face, matching `ref6_slq32_top_front.webp`), chamfered vertical corner seams, and **4 forged steel lifting eyebolts** on the roof (`ref1`–`ref6`).
  - **Central front recessed nose bay (`+Y`):** Bolted rectangular perimeter frame housing an **upper vertical half-cylinder D-radome** and a **lower horizontal flanged cylindrical ESM antenna drum** with bolted mounting collar (`ref1`/`ref4`/`ref6`).
  - **Twin angled side wing arrays (port & starboard):** Each wing carries an **upper horizontal semi-cylindrical ECM lens radome** (smooth off-white composite) and a **lower large flat beveled rectangular ECM/ESM array panel** (`ref1`/`ref3`/`ref4`/`ref6`).

---

## 2. Type 364 ("Seagull-C" / SR64) Masthead Radome Radar (`assets/radars/type364/type364.gltf`)
- **References:** `docs/reference/sensors/type364/ref1_type364_masthead.jpg`
- **Coordinates:** Origin `(0, 0, 0)` at center of base mounting flange; `+Z` up.
- **Dimensions:** Overall height `~2.28 m`, truncated-sphere radome diameter `2.32 m` (`R = 1.16 m`, center at `Z = 1.12 m`), base mounting collar `R = 0.96 m` (`Z = 0.00..0.24 m`).
- **Named Components (`Type364_Base`, `Type364_Far`):**
  - Bolted PLAN haze-grey cylindrical steel base flange (`R = 0.98 m`, `24` perimeter hex bolts) + stepped mounting collar with radial clamping lugs (`Z = 0.00..0.24 m`).
  - Smooth, high-resolution **truncated-sphere fiberglass radome** (`48 × 28` segments, subtle satin gelcoat composite panel-seam normal/albedo texture, ZERO rust) with a crisp equatorial flange seam and crown cap.
  - Masthead-side **stacked cylindrical waveguide/insulator feed fitting & junction box** bolted cleanly at the lower starboard-front skirt edge matching `ref1_type364_masthead.jpg`, plus subtle maintenance access hatch & drain port on the base collar.

---

## 3. AN/SPY-1D Aegis Phased-Array Radar Panel (`assets/radars/spy1d/spy1d.gltf`)
- **References:** `docs/reference/sensors/spy1d/ref1..ref3`
- **Coordinates:** Origin `(0, 0, 0)` at center of rear mounting plane; phased-array face points along `+Y` (Godot `-Z`); `+Z` up.
- **Dimensions:** Real-world `3.66 m × 3.66 m` (`12 ft × 12 ft`) regular octagon (flat-to-flat `3.66 m`, vertex radius `R = 1.981 m`), total thickness `0.26 m` (`Y = 0.00..+0.26 m`).
- **Named Components (`SPY1D_Base`, `SPY1D_Far`):**
  - **Double-stepped chamfered octagonal outer armor frame/bezel** (`Y = 0.00..0.24 m`, matching `ref1`/`ref2`/`ref3` exact stepped side profile!) in warm light-grey/khaki-grey composite-over-steel finish (matching the Nano Banana 3 DDG-51 superstructure palette).
  - **Flat octagonal phased-array dielectric face** (`Y = 0.24 m`, subtle warm off-white/khaki-grey micro-composite phased-array face texture with faint dipole tile normal/roughness variation).
  - **40 perimeter hex mounting bolts** (`5` per edge × `8` edges) seated cleanly around the recessed inner octagonal flange (`ref1`/`ref3`).
  - **4 heavy forged corner lifting padeyes / hoisting lugs** (`2` upper, `2` lower, positioned cleanly at the top & bottom octagonal flats with real circular through-holes and chamfered mounting bosses, matching `ref1`/`ref2`/`ref3`).
