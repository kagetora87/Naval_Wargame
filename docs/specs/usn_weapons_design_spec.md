# Design Spec: Modular USN Naval Weapon Suite — Mk 45 Mod 2, Mk 36 SRBOC & Mk 32 SVTT

**Target Workspace:** `D:\Naval Wargame`
**Output Directories:**
- `assets/mounts/mk45/mk45.gltf`
- `assets/mounts/srboc/srboc.gltf`
- `assets/mounts/svtt/svtt.gltf`

**Material, Texture & AO Standards:**
- Uses the upgraded **Nano Banana 3 DDG-51 PBR paint maps** calibrated to crisp cool USN Haze Grey (`sRGB ~0.58, 0.61, 0.65`) + periodic-seamless satin gunmetal, brushed steel, brass/bronze collar, and brown/tan ordnance accents.
- **Cycles GPU 3D `UV2` Baked Ambient Occlusion (`1024×1024`, 32 spp)** wired via `UV2 → AO_BAKE → SeparateColor.R → glTF Material Output.Occlusion` matching `ModelRig.cs` (`AOOnUV2 = true; AOLightAffect = 0.45f;`).
- Rigging follows `ships/mounts/MountModules.cs`, `ships/ModelRig.cs`, and `weapons/ChaffLauncher.cs` (`MOUNT` token auto-renamed on fit, origin `(0, 0, 0)` at center of deck base, `+Y` stowed forward, `+Z` up).

---

## 1. Mk 45 Mod 2 5-inch/54-caliber Naval Gun (`assets/mounts/mk45/mk45.gltf`)
- **References:** `docs/reference/usn_weapons/mk45/ref1..ref4`
- **Dimensions:** Octagonal deck barbette `R = 1.38 m` (`Z = 0.00..0.44 m`), rounded-shoulder gunhouse `W = 2.66 m × L = 3.55 m × H = 2.68 m` (`Z = 0.44..3.12 m`), 5-inch barrel extends forward to `Y = +6.90 m`.
- **Rig Hierarchy:**
  - `MOUNT_Base`: Dark-gunmetal octagonal barbette skirt (`Z = 0.00..0.34 m`), rear hinged rectangular electronics junction box (`ref3`), circular slewing bearing ring (`Z = 0.34..0.46 m`).
  - `MOUNT_Train` (traverses about `+Z`, at `Z = 0.46 m`): Sculpted cast-aluminum rounded-shoulder turret house with curved inward-sweeping rear overhang (`ref3`), slightly tapered sloped front cheeks, deep central vertical elevation slot (`W = 0.56 m`), flush starboard/port side watertight access doors with recessed black triangular/D-shaped dogging latch (`ref1`/`ref2`/`ref4`), bolted lower-front rectangular inspection plate with horizontal slot (`ref1`/`ref2`), and rear circular vent/hatch port (`ref3`).
  - `MOUNT_Elev` (tilts about `+X`, pivot `(0, 0.52, 1.38)` local): Dark-gunmetal armored cylindrical mantlet drum inside the slot, upper hinged circular exhaust/breech vent flap (`ref1`/`ref2`), starboard rectangular recoil/sensor block, heavy painted breech collar, **signature brass/bronze retention ring** (`ref1`/`ref2`/`ref4`), dark gunmetal recuperator sleeve, long smooth light-grey tapered 5-inch/54-caliber barrel (`L = 5.85 m`), dark-gunmetal stepped muzzle collar with deep hollow 127 mm bore, and `MOUNT_Muzzle_01`.
  - `MOUNT_Far` low-poly LOD (~110 tris).

---

## 2. Mk 36 SRBOC 6-Tube Decoy/Chaff Launcher (`assets/mounts/srboc/srboc.gltf`)
- **References:** `docs/reference/usn_weapons/srboc/ref1..ref3`
- **Dimensions:** Deck base footprint `W = 0.88 m × L = 1.32 m`, overall height (loaded) `~1.88 m`, 6 hollow 130 mm launch tubes arranged in 2 rows × 3 columns angled upward at `45°` (lower/forward row) and `60°` (or uniform `45°` matching `ref1`/`ref2`/`ref3` where all 6 tubes are parallel at ~45°!).
- **Rig Hierarchy (100% `ChaffLauncher.cs` compatible):**
  - `MOUNT_Base`: Gusseted deck foundation with **5 vertical triangular stiffening web plates** (`ref1`/`ref2`/`ref3`), horizontal deck mounting plate, twin longitudinal I-beam carriage rails, rear junction manifold box, and **6 genuinely deep hollow 130 mm cylindrical launch tubes** (`2 × 3` matrix) with bolted square lower baseplates, longitudinal reinforcing rails, and **dark-gunmetal bolted circular muzzle clamping rings** (`ref2`).
  - `MOUNT_Round_1` .. `MOUNT_Round_6` (individually hideable loaded chaff cartridges): Each round is a **silver-white 130 mm canister** protruding `~0.48 m` out of the muzzle, featuring a **brown identification band**, **brown twist-handle nose cap** (`ref1`/`ref3`), and metallic lower base collar (`ref2`). Hiding any `MOUNT_Round_N` at fire-time immediately reveals the deep dark hollow metallic bore inside that tube!
  - `MOUNT_Muzzle_1` .. `MOUNT_Muzzle_6`: Empties positioned cleanly ahead of each `MOUNT_Round_N` along the exact 45° tube bore axis (`round → muzzle` firing vector for `ChaffLauncher.cs`).
  - `MOUNT_Far` low-poly LOD (~80 tris).

---

## 3. Mk 32 Mod 15 SVTT Triple 324 mm Torpedo Launcher (`assets/mounts/svtt/svtt.gltf`)
- **References:** `docs/reference/usn_weapons/svtt/ref1..ref5`
- **Dimensions:** 16-rib conical pedestal `R = 0.58 m -> 0.44 m` (`Z = 0.00..0.56 m`), cylindrical azimuth housing `Z = 0.56..0.82 m`, 3 hollow 324 mm torpedo tubes (`L = 3.25 m`, `Y = -1.62..+1.63 m`, outer `R = 0.205 m`, inner hollow bore `R = 0.168 m`) in classic 2-bottom / 1-top pyramid (`X = ±0.32, Z = 1.04` and `X = 0.0, Z = 1.44`).
- **Correct Orientation:**
  - `+Y` = **FORWARD MUZZLE LAUNCH END** (3 openable hinged muzzle doors `MOUNT_Cover_1..3` + `MOUNT_Muzzle_1..3` + real hollow 324 mm inner torpedo bores!).
  - `-Y` = **REAR BREECH END** (domed breech caps with 4 radial reinforcement lugs, recessed lower latch pocket, white-faced pressure gauges with sun-hoods & U-guard frames, top firing/valve boxes with red safety latches, and centered vertical manual locking lever between the two lower domes!).
- **Rig Hierarchy:**
  - `MOUNT_Base`: Squat 16-rib flared conical deck pedestal with bolted deck flange.
  - `MOUNT_Train` (rotates about `+Z`, at `Z = 0.56 m`): Compact cylindrical azimuth turntable with bolted rectangular side junction box, **thick corrugated flexible armored air hose** curving smoothly up into the rear underside of the tubes (`ref2`/`ref3`), cradle saddle ribs, **3 genuinely hollow 324 mm riveted torpedo tubes**, **starboard angled rectangular firing-control / air-manifold plate** with 6 star-wheel locking knobs, dual grab handles, and bundled black hydraulic/air hoses (`ref1`/`ref2`/`ref3`), upper valve/firing boxes with T-handles & red safety latches (`ref4`/`ref5`), rear breech domes + gauges + central manual locking lever, and `MOUNT_Muzzle_1..3` at the forward `+Y` launch mouths.
  - `MOUNT_Cover_1` .. `MOUNT_Cover_3` (children of `MOUNT_Train`, pivoted on outer side hinges at `Y = +1.63 m`, with glTF extra `open_deg = 105.0` so `ModelRig.cs` swings them open cleanly for torpedo launch!): 3 domed/beveled forward muzzle doors with side latch bars.
  - `MOUNT_Far` low-poly LOD (~110 tris).
