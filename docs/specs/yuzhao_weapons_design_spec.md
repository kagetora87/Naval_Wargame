# Design Spec: Yuzhao LPD (Type 071) Modular Weapon & Fire-Control Suite

**Target Workspace:** `D:\Naval Wargame`
**Swappable Mount Convention:** `ships/mounts/MountModules.cs` & `ships/ModelRig.cs` (`MOUNT` token auto-renamed on fit, origin `(0, 0, 0)` at center of deck base, `+Y` stowed forward, `+Z` up).
**Material & Weathering Standard:** Weathered PLAN light haze grey marine paint (`sRGB ~0.62–0.68`) with subtle vertical rust/salt grime streaks, edge wear, panel seams, dark oiled gunmetal (`sRGB ~0.16–0.22`) for barrels/pedestal gussets, stainless/bare steel for cooling pipes, and weathered red safety accents on Type 726-4 handwheels and breech valves. Unified `srgb_to_lin()` calibration for all solid & textured PBR materials.

---

## 1. AK-630M 30 mm 6-Barrel CIWS (`assets/mounts/ak630/ak630.gltf`)
- **References:** `docs/reference/yuzhao_weapons/ref1_ak630_suite_rear34.webp` .. `ref6_ak630_side.jpg`
- **Dimensions:** Base flange `R = 0.88 m`, pedestal height `0.72 m`, cupola top `Z = 1.54 m`, barrel muzzle extends to `Y = +1.93 m`.
- **Rig Hierarchy:**
  - `MOUNT_Base` (static): Bolted deck flange (`24` hex bolts), tapered conical barbette (`R = 0.82 -> 0.64 m`) with `16` radial gusset ribs, upper bearing lip, and curved-corner watertight access hatch with hinges & dogging handle on the rear-starboard flank.
  - `MOUNT_Train` (traverses about `+Z`): Cylindrical turret collar with wrap-around tubular steel handrail on `6` stand-off brackets; rounded stepped double-lobe cupola with deep central front elevation slot and molded seam step.
  - `MOUNT_Elev` (elevates about `+X`, pivot `(0, 0.05, 1.12)` local): Armored spherical mantlet drum + tapered dark-gunmetal water-cooled barrel shroud (`Y = 0.10..1.86 m`) with `3` machined circumferential cooling grooves and flared muzzle collar.
  - `MOUNT_Barrels` (child of `MOUNT_Elev`, spins about local `+Y` when firing): `6` individual hollow 30 mm rotary barrels (`R_pitch = 0.046 m`, outer `R = 0.019 m`, hollow bore `R = 0.013 m`) around a central hollow shaft (`R = 0.022 m`), protruding cleanly at the muzzle (`Y = 1.84..1.93 m`).
  - `MOUNT_Muzzle_01` at `(0, 1.94, 0)` local to `MOUNT_Elev`; `MOUNT_Far` LOD (~120 tris).

---

## 2. MR-123 "Bass Tilt" Fire Control Radar Director (`assets/mounts/mr123/mr123.gltf`)
- **References:** `docs/reference/yuzhao_weapons/ref1_ak630_suite_rear34.webp`, `ref2_ak630_suite_front.webp`
- **Dimensions:** Deck plinth `1.44 × 1.44 × 0.24 m`, overall height `~2.30 m`, radome drum `R = 0.75 m`, drum length `1.12 m`.
- **Rig Hierarchy:**
  - `MOUNT_Base` (static): Chamfered rectangular deck plinth with corner bolt plates + flared pleated canvas/rubber weather boot (`R = 0.68 -> 0.36 m`).
  - `MOUNT_Train` (traverses about `+Z`): Azimuth pedestal column & rear transmitter cabinet (`W = 1.56 m, H = 0.92 m, D = 0.42 m`) with dual recessed hinged maintenance doors (hinges, gasket frames, latches) and side-mounted stabilization/electronics cabinet.
  - `MOUNT_Elev` (elevates about `+X`, pivot `(0, 0.0, 1.42)` local): Cylindrical drum radome with torispherical/domed front face, circumferential riveted clamping band with `8` tie-down lugs, and upper lifting eyes.
  - `MOUNT_Muzzle_01` (boresight emitter on front radome face); `MOUNT_Far` LOD (~90 tris).

---

## 3. Kolonka-1 (K-1) Optical Backup Director (`assets/mounts/kolonka1/kolonka1.gltf`)
- **References:** `docs/reference/yuzhao_weapons/ref1_ak630_suite_rear34.webp`, `ref2_ak630_suite_front.webp`
- **Dimensions:** Base flange `R = 0.20 m`, overall height `~1.72 m`.
- **Rig Hierarchy:**
  - `MOUNT_Base` (static): Bolted circular deck flange with `6` triangular radial gusset fins + tall slender tapered column (`Z = 0.04..1.16 m`) with upper bearing collar.
  - `MOUNT_Train` (traverses about `+Z`): Compact azimuth gearbox & flared U-yoke.
  - `MOUNT_Elev` (elevates about `+X`, pivot `(0, 0.0, 0.28)` local): Horizontal cross-shaft with twin cylindrical control drums, dual downward-angled curved handgrips, and elevated concentric spider-web ring sight (`R = 0.13 m`).
  - `MOUNT_Far` LOD (~60 tris).

---

## 4. AK-176M 76 mm Deck Gun (`assets/mounts/ak176/ak176.gltf`)
- **References:** `docs/reference/yuzhao_weapons/ref7_ak176_studio34.webp` .. `ref12_ak176_rear34.webp`
- **Dimensions:** Base ring `R = 1.56 m`, turret `W = 2.74 m × L = 3.28 m × H = 2.02 m` (total `Z = 2.30 m`), barrel extends to `Y = +5.15 m`.
- **Rig Hierarchy:**
  - `MOUNT_Base` (static): Circular bolted deck barbette ring (`R = 1.56 -> 1.32 m`, `Z = 0.00..0.28 m`) with `24` radial stiffening ribs and perimeter bolts.
  - `MOUNT_Train` (traverses about `+Z`): Rounded-shoulder chamfered turret house (semicircular rear, beveled lower front corners, raised central vertical barrel slot rim), offset starboard-top rounded cupola hood in recessed deck pocket (`+X`), twin recessed front sight shutters, lower cheek junction boxes, front ladder rungs/grab handles, skirt step-stirrups, rear louvered vent, and `3` stamped X-ribbed watertight crew doors (rear center + port/starboard flanks) with drip eyebrows, hinges, and handles.
  - `MOUNT_Elev` (elevates about `+X`, pivot `(0, 0.35, 1.02)` local): Dark armored mantlet cradle, heavy stepped breech/recuperator jacket, lower recoil cylinder, long tapered hollow 76 mm barrel (`L = 4.35 m`), external bare-steel water-cooling feed pipe with 90° elbow & twin lower cooling tubes held by `3` machined clamp collars, and stepped muzzle collar.
  - `MOUNT_Muzzle_01` at muzzle tip; `MOUNT_Far` LOD (~140 tris).

---

## 5. Type 726-4 (18-Tube) Open-Rack Decoy Launcher (`assets/mounts/type726_18/type726_18.gltf`)
- **References:** `docs/reference/yuzhao_weapons/ref13_726_18_top.webp` .. `ref18_726_18_side.webp`
- **Dimensions:** Base flange `R = 0.56 m`, yoke width `1.56 m`, overall height `~2.15 m`, `18` tubes (`3` rows × `6` columns, `L = 1.88 m`).
- **Rig Hierarchy:**
  - `MOUNT_Base` (static): Dark-gunmetal `12`-fin gusseted conical pedestal (`R = 0.56 -> 0.42 m`, `Z = 0.00..0.24 m`) with top slewing ring.
  - `MOUNT_Train` (traverses about `+Z`): Riveted deck baseplate, twin trapezoidal riveted A-frame yoke cheek plates with rounded trunnion bearing caps, twin lower riveted electronics cabinets, curved dark braided umbilical cable, dual outer red spoked training handwheels, and upper rear red spoked elevation handwheel.
  - `MOUNT_Elev` (elevates about `+X`, pivot `(0, 0.0, 1.06)` local): Riveted central saddle clamping block with under-saddle junction box + `18` genuinely hollow 122 mm cylindrical launch tubes (`3×6`) with flared muzzle collars, deep dark-metallic bores, and rear breech caps fitted with red circular lock caps + red lever handles.
  - `MOUNT_Muzzle_01..18` at all 18 front tube mouths; `MOUNT_Far` LOD (~110 tris).
