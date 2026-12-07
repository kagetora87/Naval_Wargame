# Design Spec: Modular H/PJ-38 130 mm/70 Naval Deck Gun

**Target Asset:** `D:\Naval Wargame\assets\mounts\hpj38\hpj38.gltf`
**Kind Defaults:** `D:\Naval Wargame\ships\mounts\kinds\hpj38.tres`
**Parametric Script:** `D:\Naval Wargame\tools\blender\mounts\build_hpj38.py`
**References:** `docs/reference/hpj38/ref1_hpj38_side.jpg` .. `ref5_hpj38_front_slot.png`

---

## 1. Coordinate & Swappable Mount Convention (`MountModules.cs` & `ModelRig.cs`)
- **Origin `(0, 0, 0)`:** Center of the circular deck barbette base resting flush on the ship deck.
- **Forward:** Blender `+Y` → Godot `-Z` (stowed heading). Up: Blender `+Z` → Godot `+Y`.
- **Node Hierarchy (with `MOUNT` auto-rename token):**
  - `MOUNT` (root Empty at `(0, 0, 0)`)
    - `MOUNT_Base` (static tapered circular deck barbette, `Z = 0.00..0.62 m`)
    - `MOUNT_Train` (Empty at `(0, 0, 0.62)`, rotates ±160° around `+Z` / Godot `+Y`)
      - `MOUNT_Cupola` (faceted stealth turret shell with open central elevation slot, recessed hatches, ribbed base skirt, internal trunnion frame & breech dust drum)
      - `Fine_MOUNT_Details` (welded climbing rungs flanking slot & roof, hanging U-stirrup safety rails around base skirt, front chin tow loops — culled at far RTS distance)
      - `MOUNT_Elev` (Empty at trunnion pivot `(0, +0.90, 1.66)` local to `MOUNT_Train`, i.e., world `Z = 2.28 m`; pitches `-10°` to `+80°` around `+X` through the open central slot with zero clipping)
        - `MOUNT_Barrel` (heavy stepped recoil sleeve, top sight bracket + conduit, upper stepped recuperator cylinder, lower twin recoil buffer cylinders + curved hydraulic U-pipe, tapered 130 mm/70 barrel, dark-gunmetal 3-baffle slotted muzzle brake with open bore)
        - `MOUNT_Muzzle` (Empty at exact muzzle tip `(0, 8.58, 0)` local to `MOUNT_Elev`)
    - `MOUNT_Far` (low-poly Far LOD, <200 tris)

---

## 2. Exact Silhouette & Proportions (Matching `ref1`–`ref5`, Zero Mk 45 Drift)
- **Turret Dimensions:** Length `5.08 m` (`Y = -2.86` rear bustle apex to `Y = +2.22` front chin), Width `3.76 m` (`X = ±1.88 m`), Height `3.68 m` above deck (`Z = 0.00..3.68 m`).
- **Signature 7-Point Side Profile (`ref1_hpj38_side.jpg`):**
  - Chamfered lower front chin (`Y = +1.96..+2.22, Z = 0.86..1.18`), tall slightly-raked front cheek (`Y = +2.22..+2.06, Z = 1.18..2.80`), 45° sloped upper front glacis (`Y = +2.06..+1.08, Z = 2.80..3.68`), flat roof (`Y = +1.08..-1.62, Z = 3.68`), **sharp overhanging faceted rear bustle apex** (`Y = -2.86, Z = 2.86`), steep inward-undercut lower rear belly (`Y = -2.86..-1.78, Z = 2.86..0.86`).
- **Open Central Elevation Slot (`ref2`, `ref3`, `ref5`):** `1.00 m` wide (`X = ±0.50 m`), cutting from `Z = 1.42 m` on the front face all the way up through the front glacis and roof deck to `Y = +0.10 m`, housing the curved tan/brass breech-seal drum and dark steel trunnion walls.
- **Barrel & Recoil Group (`ref1`–`ref3`):** Total length from trunnion to muzzle tip `8.58 m` (70-caliber 130 mm), stepped recoil jacket (`2.75 m`), upper stepped recuperator, lower recoil buffer cylinders with curved transfer pipe, top sight bracket, and dark heat-blued 3-slot muzzle brake.

---

## 3. Real PBR Materials (2048×2048 PLAN Marine Haze-Grey Atlas + Barrel/Brake Metal)
- **Cupola Paint:** Authentic PLAN Type 055 light-cool naval haze-grey (`#ADB7C0`), subtle salt-spray/rain-streak weathering, crisp panel seams, recessed rounded-rectangle hatch grooves with AO, subtle edge-wear along facets (`roughness 0.44–0.62`, `metallic 0.08`).
- **Barrel & Recoil Jacket:** Brushed satin naval steel / metallic haze-grey (`roughness 0.28–0.38`, `metallic 0.68`) with heat-tinted transition near muzzle.
- **Muzzle Brake:** Dark heat-blued gunmetal steel (`#16191D`, `roughness 0.34`, `metallic 0.84`) with matte black soot-darkened inner bore & baffle slots.
- **Internal Breech Seal Drum:** Matte khaki-tan canvas/elastomer thermal dust cover (`#8C7B5C`, `roughness 0.78`) matching `ref5_hpj38_front_slot.png`.
