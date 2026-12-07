# Design Spec: AGM-158C LRASM & Raytheon Coyote C-UAS System

**Target Workspace:** `D:\Naval Wargame`
**Target Quality:** AAA (Anno 117 / Naval Wargame bar), clean silhouette at 100–600 m RTS height and crisp hard-surface detail up close.
**Coordinate Convention:** Blender `+Y` = nose / forward, `+X` = starboard / right, `+Z` = up (`export_yup=True` → Godot `-Z` forward, `+Y` up).

---

## 1. AGM-158C LRASM (`assets/weapons/lrasm/lrasm.gltf`)
- **References:** `docs/reference/lrasm/ref1_lrasm_hero.png`, `ref2_lrasm_folded.jpg`, `ref3_lrasm_underside.jpg`, `ref4_lrasm_f35.jpg`
- **Real-World Dimensions:**
  - Length: **4.27 m** (`Y = 0.00 m` exhaust nozzle exit to `Y = 4.27 m` pointed chined nose tip)
  - Cross-section: **0.55 m** wide × **0.45 m** tall trapezoidal/chined stealth fuselage (flat-crowned upper deck, sharp side chines, slightly boat-tailed lower belly)
  - Wingspan (deployed): **2.70 m** (`X = ±1.35 m`), slender swept-back high-aspect wings (`~20°` sweep, chord `0.26 m` root → `0.15 m` tip)
  - Tail: Single foldable dorsal vertical stabilizer (`H = 0.44 m`, swept back `~35°`) + canted chined horizontal stabilizers (`span = 0.88 m`) flanking the recessed stealth exhaust slot
- **Key Named Forms (No Primitives):**
  - Chined stealth nose with pointed chisel tip and recessed faceted hexagonal dark IR seeker window on the ventral nose chin (`ref1`, `ref3`)
  - Flush curved ventral S-duct turbofan air intake on the lower mid-aft belly (`ref3`)
  - Dorsal suspension lugs (two low-profile lugs along upper spine at `Y ≈ 2.25 m` and `Y ≈ 2.85 m`, `ref2`)
  - Recessed trapezoidal stealth exhaust duct + dark metallic turbine inner shroud at `Y = 0.00 m`
  - Wing root pocket fairings + deployable `Wing_L`, `Wing_R` (pivoted at wing roots so 0–1 sweeps from stowed flush under belly to deployed cruise; exported in **deployed flight pose** by default so airborne missiles look immediately right, with clean pivot origins for stowed pylon carriage)
  - Foldable `Tail_Fin` vertical stabilizer pivoted at its dorsal root hinge
- **Materials & 2048×1024 PBR Atlas (`assets/weapons/lrasm/textures/`):**
  - Low-observable dark gunmetal-grey RAM composite (`#3F464D`, roughness `0.38–0.48`, subtle metallic `0.15`)
  - Pale-yellow live warhead band just aft of nose (`Y ≈ 3.15–3.21 m`, `ref1`, `ref2`)
  - Crisp black section-joint seams (`Y ≈ 2.68 m`, `Y ≈ 1.98 m`), `WARNING HOT` nose stencil, white alignment hash marks, and subtle panel-to-panel tonal variation + circular countersunk fasteners
  - Glossy dark IR sapphire seeker window (`roughness 0.06`, metallic `0.10`)
- **Runtime Hooks & LODs:**
  - `LRASM` (root Empty) → `LRASM_Body`, `Wing_L`, `Wing_R`, `Tail_Fin`, `LRASM_Far` (~80 tris)
  - `Nozzle` (`(0, 0.0, 0.0)`), `Exhaust_Sustainer` (`(0, -0.02, 0.0)`), `Nose_Tip` (`(0, 4.27, 0.0)`), `Body_Mid` (`(0, 2.13, 0.0)`)
- **Budget:** ~2,000–2,800 tris LOD0, <100 tris Far LOD.

---

## 2. Raytheon Coyote Block 2 Kinetic Interceptor (`assets/weapons/coyote/coyote.gltf`)
- **References:** `docs/reference/coyote/ref1_coyote_launcher.jpg`, `ref2_coyote_b2_launch.jpg`, `ref3_coyote_jltv.jpg`
- **Real-World Dimensions:**
  - Length: **1.45 m** (`Y = 0.00 m` booster nozzle exit to `Y = 1.45 m` blunt rounded nose tip)
  - Body Diameter: **0.130 m** (`R = 0.065 m`), cylindrical matte-black fuselage
  - Cruciform Strakes: 4 long low-aspect body strakes (`Y = 0.34 m` to `Y = 1.06 m`, outer span radius `R = 0.115 m`, beveled leading/trailing edges)
  - Tail Control Fins: 4 cruciform stubby swept deployable tail fins (`Y = 0.06 m` to `Y = 0.24 m`, outer tip radius `R = 0.185 m`, hinged at body surface `Coyote_Fin_1..4`)
- **Materials & 2048×1024 PBR Atlas (`assets/weapons/coyote/textures/`):**
  - Matte tactical black/charcoal composite fuselage (`#1A1C1F`, roughness `0.50`, metallic `0.15`)
  - High-visibility bright yellow live warhead band (`Y = 1.24–1.30 m`, clearly visible in `ref1`, `ref2`, `ref3`) + subtle white stencil band and metallic fastener rings
  - Dark graphite-steel booster nozzle bell at `Y = 0.00 m` with recessed inner throat
- **Runtime Hooks & LODs:**
  - `Coyote` (root) → `Coyote_Body`, `Coyote_Fin_1..4`, `Coyote_Far` (~64 tris)
  - `Nozzle`, `Exhaust_Sustainer`, `Nose_Tip`, `Body_Mid`
- **Budget:** ~1,400–2,000 tris LOD0, <80 tris Far LOD.

---

## 3. Raytheon Coyote Block 3 Winged Variant (`assets/weapons/coyote/coyote_b3.gltf`)
- **References:** `docs/reference/coyote/ref4_coyote_b3_launch.jpg`
- **Real-World Dimensions:**
  - Length: **1.48 m** (`Y = 0.00 m` nozzle exit to `Y = 1.48 m` blunt rounded radome tip)
  - Body Diameter: **0.132 m** (`R = 0.066 m`)
  - Main Wings: High-aspect straight-chord deployable mid-body wings (`span = 1.36 m`, `X = ±0.68 m`, chord `0.145 m`, slightly swept back `~8°`, pivoted at `Wing_L` / `Wing_R`)
  - Tail: Inverted-V / canted twin tail fins (`Y = 0.05–0.21 m`, span `~0.52 m`, canted `~32°` from horizontal) + compact lower ventral stabilizer + rear booster/turbine nozzle
- **Materials:**
  - Distinct **desert-tan / olive-beige radome nosecone** (`Y = 1.15–1.48 m`, `#A9987B`) transitioning cleanly to **dark charcoal-grey composite fuselage and black carbon wings/tail** (`#23262A`) matching `ref4_coyote_b3_launch.jpg`
  - Ventral sensor ports, panel seams, and fastener rivets in shared Coyote PBR texture set
- **Runtime Hooks & LODs:**
  - `Coyote_B3` (root) → `Coyote_B3_Body`, `Wing_L`, `Wing_R`, `Coyote_B3_Far` (~70 tris)
  - `Nozzle`, `Exhaust_Sustainer`, `Nose_Tip`, `Body_Mid`
- **Budget:** ~1,500–2,100 tris LOD0, <80 tris Far LOD.

---

## 4. Coyote Fixed-Site Ground Launcher — FS-LIDS (`assets/weapons/coyote/coyote_launcher_ground.gltf`)
- **References:** `docs/reference/coyote/ref1_coyote_launcher.jpg`, `ref2_coyote_b2_launch.jpg`, `ref3_coyote_jltv.jpg`
- **Real-World Dimensions:**
  - Heavy structural desert-tan steel pallet base: **2.65 m** long × **2.05 m** wide × **0.18 m** deck height, with beveled perimeter C-channel rails, forklift pockets, tie-down D-rings, and corner lifting lugs
  - **Side Control/Storage Shelter Box** (port side of pallet): `1.45 m × 0.88 m × 1.12 m` ribbed steel military cabinet with corner castings, stenciled lifting/warning markings, cooling louver grille, and side E-stop junction box (red mushroom button + green indicator)
  - **2×2 (4-Cell) Elevating Launch Pod** (starboard side of pallet on trunnion pedestal):
    - Pedestal support box (`0.95 m × 0.80 m × 0.85 m`) with diagonal brace ribs and trunnion yokes
    - Elevating quad-tube canister assembly (`1.85 m` long × `0.62 m` wide × `0.62 m` tall) angled at default `42°` launch elevation (`Launcher_Elev` pivot at trunnion), containing 4 recessed dark-steel cylindrical launch tubes (`R = 0.095 m`), side electronics housing box, rear blast deflector/cables, and hinged upper & lower dark-steel muzzle blast doors (`Door_Top`, `Door_Bottom`, open by default)
  - **Tall KuRFS / Datalink Sensor Mast** (rear starboard corner): `3.65 m` tall square-section desert-tan telescoping mast with top mounting bracket, 3 white faceted flat-panel RF/datalink arrays arranged around the head, and looped black coaxial cable bundle + shorter `2.15 m` secondary tubular comms mast beside it
- **Materials:** CARC Desert Tan painted steel (`#B9A380`) matching our JLTV palette, dark gunmetal interior tubes & blast doors, satin-white faceted antenna radomes, weathered scuffing/chipping along edges and forklift pockets
- **Runtime Hooks & LODs:**
  - `Coyote_Launcher_Ground` (root) → `Pallet_Base`, `Launcher_Elev` → `Launch_Pod`, `Door_Top`, `Door_Bottom`, `Muzzle_1..4` (4 Empties centered at each tube mouth oriented along launch bore), `Radar_Head`, `Coyote_Launcher_Ground_Far` (~180 tris)
- **Budget:** ~4,500–6,500 tris LOD0, <200 tris Far LOD.

---

## 5. Coyote Portable / JLTV Drop-On Turret (`assets/weapons/coyote/coyote_launcher_jltv.gltf`)
- **References:** `docs/reference/coyote/ref3_coyote_jltv.jpg` (M-LIDS RIwP Turret on JLTV)
- **JLTV Snap-Fit Compatibility:**
  - Matches `assets/vehicles/jltv/jltv.gltf` `Roof_Mount` Empty at `(0.0, -0.32, 2.38)`:
  - Origin `(0, 0, 0)` sits flush at the bottom of the dark-steel turret bearing ring (**outer radius `0.50 m`**), so dropping this `.gltf` under `Roof_Mount` (replacing the OGPK M2HB turret) fits seamlessly with zero gap or overhang.
- **Key Named Forms (M-LIDS RIwP Architecture):**
  - Dark-steel bolted turret ring (`R = 0.50 m`) + low-profile faceted CARC Desert Tan armored turret pedestal (`Turret_Train`, 360° yaw around `+Z`)
  - **Elevating Weapon Cradle (`Turret_Elev`):**
    - **Starboard Side:** Compact 2-cell (vertical stacked 1×2) desert-tan Coyote launch pod (`1.62 m` long × `0.30 m` wide × `0.52 m` tall) with recessed cylindrical launch tubes, side electronics cover, and hinged blast covers (`Muzzle_1`, `Muzzle_2` Empties at tube mouths)
    - **Center-Left:** M230LF 30 mm chain gun with faceted armored receiver shroud, perforated heat-shield barrel jacket, fluted muzzle brake, and `Gun_Muzzle` Empty
    - **Port Side:** Armored multi-spectral EO/IR targeting sensor ball/gimbal (`EO_Sensor`) with dark sapphire optical apertures + compact whip antennas on rear turret bustle
- **Runtime Hooks & LODs:**
  - `Coyote_Launcher_JLTV` (root) → `Turret_Base`, `Turret_Train` → `Turret_Elev` → `Muzzle_1`, `Muzzle_2`, `Gun_Muzzle`, `Coyote_Launcher_JLTV_Far` (~150 tris)
- **Budget:** ~3,500–5,000 tris LOD0, <180 tris Far LOD.
