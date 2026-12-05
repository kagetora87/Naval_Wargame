# Nulka Design Spec — Mk 234 Hovering Rocket Decoy & Mk 53 DLS Twin Launcher Module

## 1. Assets & Real-World Reference Basis
Built from verified US Navy / RAN references (`ref1_nulka_round.jpg` through `ref6_launcher_quad.png`):

### A. Mk 234 Nulka Hovering Rocket Decoy (`assets/weapons/nulka/nulka_round.gltf`)
- **Dimensions:** `D = 0.200 m` (7.9 in), `L = 2.000 m` (78.7 in). Bottom TVC nozzle exit flush at Blender `Z = 0.0` (Godot `Y = 0.0`).
- **4-Zone Exterior Form & 2048×2048 PBR Texture:**
  1. **Top Crown & 4 Articulated Spin-Control/Stabilizer Arms (`Arm_1..4`, `Z = 1.96..2.00 m`):** Dark anodized crown ring with 4 clevis pivots at `45°, 135°, 225°, 315°`. Each slender copper-tan metallic rod (`L = 0.30 m`) deploys outward (`~85°`, span `~0.68 m`) in flight and folds down flush (`0°`) when stowed in the canister.
  2. **Upper EW RF Payload Radome (`Z = 1.24..1.96 m`):** Satin cream/off-white composite cylinder with a crisp dark vertical rectangular emitter/access panel strip along one side (matching `ref2_nulka_launch.png`).
  3. **Mid-Body Copper/Bronze Section (`Z = 0.88..1.24 m`):** Brushed copper/bronze metallic sleeve with circumferential seam lines, recessed umbilical/data connector notch, and dark thermal separation ring.
  4. **Lower Rocket Motor Casing (`Z = 0.34..0.88 m`):** Light tactical grey/silver cylinder with twin longitudinal copper/dark cable raceway strips running down the casing (matching `ref1_nulka_round.jpg`).
  5. **Bottom Matte-Black TVC Skirt & Gimbaled Nozzle (`Z = 0.00..0.34 m`):** Matte-black ablative skirt (`Z = 0.09..0.34 m`) + recessed metallic TVC gimbal frame with 4 cutaway protective lugs (`Z = 0.01..0.09 m`) housing a central bronze/steel movable rocket nozzle (`Exhaust_Rocket` at `(0, 0, 0)`).
- **Flight Profile Reference (for Gameplay Thread):**
  - Exits launcher along tube axis (`73°` elevation / `17°` forward cant), climbs to ~60–100 m altitude, then transitions into a controlled near-vertical **hover & slow drift/descent** pitched **`75°–82°` nose-up** (nearly upright, tilted slightly into the drift direction) while burning its low-smoke blue-white rocket motor, before plunging into the sea with a small splash and sinking.

### B. Mk 53 DLS Twin-Canister Launcher Module (`assets/weapons/nulka/mk53_launcher.gltf`)
- **Modular Ship-Mountable Pedestal:** Flush deck-mounting footprint at Blender `Z = 0.0` (Godot `Y = 0.0`), sized `W = 0.56 m × D = 0.82 m × H = 2.28 m` so ships can mount 1, 2, or 4 modules cleanly on deck sponsons.
- **Key Structural Features (matching `ref2`–`ref6`):**
  1. **Bolted Shock-Isolation Deck Base (`Z = 0.00..0.24 m`):** Lower deck flange, I-beam / elastomer shock mounts, and upper bolted pedestal plate.
  2. **Twin Gusseted Triangular Side Cheek Plates (`Z = 0.24..1.24 m`):** Haze Grey (`#7E868D`) steel side plates with authentic triangular weight-reduction cutouts and rear stiffening web.
  3. **Tilted Twin-Tube Launcher Housing (`17°` forward tilt toward `+Y` / Godot `-Z` = `73°` launch elevation):** Chamfered rectangular Haze Grey steel body (`2.08 m × 0.52 m × 0.32 m`), front hinged loading door with 4 hinge knuckles, 4 toggle latches, 2 grab handles, 4 upper rear bolt bosses, 2 top corner lifting padeyes, and **dual curved black umbilical cables** routing from lower rear junction boxes into the pedestal base.
  4. **Hollow Empty Canister Bores & Blow-Off/Hinged Top Caps:** Two real deep hollow dark launch bores (`D = 0.214 m`, `1.95 m` deep) inside the top face. Two separate white ribbed circular canister caps (`Canister_Cap_1`, `Canister_Cap_2`) sit on top when loaded; hiding or flipping a cap open on launch reveals the empty dark canister tube!
  5. **Spawn Empties:** `Tube_1_Spawn` and `Tube_2_Spawn` positioned inside the lower tube centerline and pre-rotated along the exact `73°` launch vector so C# can spawn `nulka_round.gltf` straight out of either canister.
