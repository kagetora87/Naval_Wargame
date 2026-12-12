# Naval Survival & Liferaft Set — AAA Design Specification

All 4 modular survival assets are built in `D:\Naval Wargame` using Blender 5.2 Python (`tools/blender/props/build_lifeboat_set.py`), featuring **glossy maritime clearcoat / wet-sheen PBR materials** (`Coat Weight = 1.0`, low roughness fiberglass gelcoat and wet rubberized fabric), Cycles GPU 3D `UV2` baked ambient occlusion (`ModelRig.cs` `AOOnUV2 = true`), 4-view orthographic/3/4 verification renders, zero-context AAA Visual Critic passes, and Godot 4.7.2 headless import.

---

## 1. SOLAS Totally Enclosed Survival Lifeboat (`SB75P`)
- **Output:** `D:\Naval Wargame\assets\props\lifeboat\lifeboat.gltf`
- **References:** `docs/reference/lifeboat_set/lifeboat/ref1_side.jpg .. ref5_stern.jpg`
- **Dimensions:** Length `8.90 m` (`Y = -4.45..+4.45 m`, bow `+Y`, stern `-Y`), Beam `3.30 m` (`X = ±1.65 m`), Overall Height `3.10 m` (`Z = 0.0..3.10 m`).
- **Geometry & Details:**
  - Smooth double-ended hydrodynamic fiberglass hull (`Z = 0.0..1.25 m`) + continuous black rubber perimeter rub rail (`Z = 1.24 m`) + full rounded enclosed canopy (`Z = 1.25..2.52 m`) + raised aft helmsman conning cupola (`Y = -3.75..-1.05 m`, `Z = 2.45..3.10 m`) with 5 recessed glossy dark marine-glass windows (2 angled forward, 2 port/stbd, 1 aft).
  - Glossy clearcoat international safety-orange fiberglass gelcoat (`#E44A18`, `Coat Weight = 1.0`, `Roughness = 0.24..0.34`, subtle salt/weathering breakup).
  - Twin port & starboard side boarding hatches + forward roof hatch + aft transom hatch (with raised seal frames, stainless hinges, and lever handles).
  - Continuous stainless-steel perimeter handrail / water-spray deluge piping over the roof and cupola.
  - Draped perimeter grab lifelines along both flanks below the black rub rail with metallic clips.
  - Bow (`Y = +4.25 m`) and stern (`Y = -4.18 m`) heavy stainless davit lifting hook pedestals.
  - Underwater Kort-nozzle ducted shroud + 4-blade bronze propeller (`PROP_Prop` child node) + stern rudder blade.
  - Crisp SOLAS white reflective tape dashes along both sides + 4 roof crosses + hatch crosses.

---

## 2. Encapsulated Liferaft Canister (Separable Hollow Halves)
- **Output:** `D:\Naval Wargame\assets\props\liferaft_canister\liferaft_canister.gltf`
- **References:** `docs/reference/lifeboat_set/canister/ref1_canister_cradle.jpg .. ref3_canister_top_placards.jpg`
- **Dimensions:** Length `1.36 m` (`X = -0.68..+0.68 m`), Diameter `0.72 m` (`R = 0.36 m`, centered at `Z = 0.44 m` above cradle base `Z = 0.0`).
- **Separable Hollow Hierarchy:**
  - `CANISTER` → `CANISTER_TopHalf` (genuinely hollow upper half-shell with 4 raised stiffening ribs, horizontal equatorial lip flange, and procedural orange/white SOLAS instruction & spec placards)
  - `CANISTER` → `CANISTER_BottomHalf` (genuinely hollow lower half-shell with matching 4 raised stiffening ribs and equatorial lip flange)
  - `CANISTER` → `CANISTER_Cradle` (compact deck cradle brackets with bolted rails)
  - `CANISTER` → `CANISTER_Straps` (twin stainless/webbing lashing bands + Hammar-style hydrostatic release unit)
  - `CANISTER` → `CANISTER_Far` (Far LOD)
- **Material:** Glossy clearcoat white/off-white marine fiberglass gelcoat (`#E8EAE6`, `Coat Weight = 1.0`, `Roughness = 0.22`).

---

## 3. Inflatable Warship Liferaft (with Pop-Out Capsule Halves & `inflate` Animation)
- **Output:** `D:\Naval Wargame\assets\props\liferaft_inflated\liferaft_inflated.gltf`
- **References:** `docs/reference/lifeboat_set/liferaft/ref1_raft_top34.jpg .. ref4_raft_top.jpg`
- **Dimensions (Fully Inflated):** `3.20 m × 3.00 m` hexagonal twin-tube buoyancy ring (`Z = 0.0..0.72 m` tubes, submerged orange water-ballast pockets down to `Z = -0.58 m`, folded-up orange canopy dome apex at `Z = 1.88 m`).
- **Rigging & Built-In `inflate` Animation (`0..75` frames @ 30 fps = 2.5 s):**
  - `CANISTER_TopHalf` & `CANISTER_BottomHalf`: Two empty hollow white fiberglass capsule halves that start closed (`t = 0.0 s`) and pop cleanly apart and drift outward (`t = 0.0..0.8 s`).
  - `RAFT_Base`: Twin stacked wet-sheen glossy yellow hexagonal inflatable buoyancy tubes + recessed yellow floor + 4 submerged orange water-ballast stabilizer pockets + black perimeter grab webbing, white painter line, inflation valves, and black/aluminum boarding ladder rungs. Expands rapidly from stowed inside the capsule (`t = 0.15 s`, scale `0.14`) to full inflated size (`t = 1.35 s`, scale `1.0`).
  - `RAFT_Canopy_Port` & `RAFT_Canopy_Stbd`: Two sculpted glossy-satin international-orange domed canopy halves with SOLAS white reflective tape strips, hinged cleanly along the port/starboard upper yellow tube rims (`X = ±1.32 m`, `Z = 0.68 m`). Stay tucked flat against the yellow raft while inflating (`t = 0.0..1.15 s`), then smoothly fold UPWARD (`±115°` → `0°`, `t = 1.15..2.45 s`) to meet at the top dome with iconic fore/aft triangular boarding entrances!
  - Default resting pose at export is **fully inflated** (so static previews and immediate spawn look great), while the embedded glTF `inflate` animation plays the full pop-and-inflate sequence cleanly in Godot `AnimationPlayer`!

---

## 4. Naval Warship Liferaft Capsule Deck Rack (Inclined Dual-Canister Launch Rack)
- **Output:** `D:\Naval Wargame\assets\props\liferaft_rack\liferaft_rack.gltf`
- **Dimensions:** Footprint `1.56 m` wide × `1.68 m` deep × `1.12 m` tall, sloped `22°` toward `+Y` (overboard launch direction), sized to hold **2 encapsulated liferaft canisters** (`liferaft_canister.gltf`) side-by-side in tandem cradles.
- **Details:**
  - Welded neutral naval haze-grey painted steel angle-iron side frames, cross-braces, and bolted deck mounting feet (with 8 hex bolts).
  - Curved steel saddle cradles lined with matte black neoprene chafe pads (so canisters seat cleanly without scratching).
  - Forward drop-gate / hinged retainer stop bar with stainless pelican-hook manual release lever + Hydrostatic Release Unit (HRU) bracket and twin quick-release lashing straps.
  - Cycles 3D `UV2` baked AO (`liferaft_rack_ao.png`) + `PROP_Far` LOD.
