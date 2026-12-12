# Luyang III (Type 052D) Radars & Sensors — AAA Design Specification

All 3 modular PLAN sensors are built in `D:\Naval Wargame` using Blender 5.2 Python (`tools/blender/radars/build_luyang3_sensors.py`), calibrated to PLAN/DDG-51 neutral naval haze-grey PBR paint + periodic seamless composite radome textures, equipped with Cycles GPU 3D `UV2` baked ambient occlusion (`ModelRig.cs` `AOOnUV2 = true`), verified via 4-view orthographic/3/4 renders and zero-context AAA Visual Critic passes, and imported into Godot 4.7.2.

---

## 1. Type 366 (Mineral-ME / "Band Stand") OTH Surface-Search Radome
- **Output:** `D:\Naval Wargame\assets\radars\type366\type366.gltf`
- **Reference:** `docs/reference/luyang3_sensors/type366/ref1_type366.webp`
- **Dimensions & Proportions:**
  - Base skirt collar (`Z = 0.0..0.46 m`): Darker naval-grey painted steel cylindrical skirt (`R = 1.14 m` lower flange → `1.10 m` skirt wall → `1.12 m` upper clamping lip) with bolted deck flange (24 bolts), dark rubber weather seal collar (`Z = 0.44..0.48 m`), bolted side inspection/access cover, and lower cable conduit gland.
  - Tall composite fiberglass radome (`Z = 0.46..2.70 m`): Smooth 64-segment slightly tapered cylinder (`R = 1.09 m` at `Z = 0.46 m` tapering gently to `1.04 m` at `Z = 1.66 m`) transitioning seamlessly into a full smooth hemispherical dome crown (`Z = 1.66..2.70 m`), with subtle periodic seamless light-grey composite finish (`#CBD1D7`) and crisp perimeter clamping bolt ring at the skirt joint.
- **Hierarchy:** `RADAR` → `RADAR_Base` (LOD0) + `RADAR_Far` (Far LOD).

---

## 2. Type 344 (MR-34) Main Gun Fire-Control Radar & EO Director
- **Output:** `D:\Naval Wargame\assets\radars\type344\type344.gltf`
- **Reference:** `docs/reference/luyang3_sensors/type344/ref1_type344.jpg`
- **Dimensions & Rigging:**
  - `RADAR` → `RADAR_Base` (bolted circular deck flange + stepped azimuth slewing ring, `Z = 0.0..0.32 m`, `R = 0.66 m`) → `RADAR_Train` (360° yaw at `Z = 0.32 m`) → `RADAR_Elev` (elevation pitch pivot at `(0.0, 0.08, 1.12)` local to `RADAR_Train`) + `RADAR_Far`.
  - **Twin-Cheek Heavy U-Yoke (`RADAR_Train`):**
    - Thick chamfered twin vertical cheeks (`X = ±0.46 m`, `Z = 0.08..1.28 m`, rounded circular trunnion crowns at `Z = 1.12 m`) joined by a heavy lower base deck (`Z = 0.0..0.22 m`).
    - Exterior mechanical detail matching `ref1_type344.jpg`: bolted circular trunnion bearing covers (`R = 0.16 m`), mid-cheek circular gearbox boss & lower rectangular bolted access hatch, starboard optical/EO sight housing with dark glass lens bezel mounted on the trunnion cheek, tall rear electronics cabinet (`Y = -0.44..-0.64 m`) with upper louvered cooling vent grille, and flexible armored waveguide/cable harness curving over the top-rear of the yoke.
  - **Elevating Parabolic Radome Dish (`RADAR_Elev`):**
    - Large smooth convex circular parabolic fiberglass radome (`R = 0.80 m`, `1.60 m` diameter, 56 segments) projecting forward (`+Y`) with subtle concentric stiffening rib near the outer rim, stepped tapered cylindrical backing drum housing (`Y = -0.18..0.28 m`), and twin heavy trunnion yoke arms connecting solidly into the side trunnions.
- **Materials:** PLAN neutral naval haze-grey painted steel, lighter smooth composite dish paint, dark gunmetal trim/louvers/gaskets, glossy dark EO glass lens, matte black rubber armored cables.

---

## 3. Type 360 (SR60 / Seagull-S) Surface & Low-Altitude Air-Search Radar
- **Output:** `D:\Naval Wargame\assets\radars\type360\type360.gltf`
- **References:** `docs/reference/luyang3_sensors/type360/ref1_type360_closeup.jpg`, `ref2_type360_masthead.jpg`
- **Dimensions & Rigging:**
  - `RADAR` → `RADAR_Base` (bolted circular masthead flange + cylindrical pedestal column `Z = 0.0..0.64 m`, `R = 0.28 m` flange / `0.18 m` neck) → `RADAR_Spin` (360° yaw at `Z = 0.64 m`) + `RADAR_Far`.
  - **Rotating Drive Gearbox & Rear Support Cradle (`RADAR_Spin`):**
    - Cylindrical azimuth drive housing (`Z = 0.0..0.44 m`) with side motor housing, curved black cable loops, and inclined twin-arm rear yoke cradle.
  - **Wide Curved Tapered-Wing Parabolic Open-Grid Reflector (`Z_center = 0.94 m` local):**
    - Width `3.50 m` (`X = -1.75..+1.75 m`), center height `1.06 m` tapering gracefully toward `0.56 m` at the outer truncated tips (`ref1_type360_closeup.jpg`), curved parabolically in both azimuth (`Y` concave forward toward `+Y`) and elevation (`Z`).
    - Crisp **haze-grey tubular outer perimeter frame** + **2 curved horizontal structural ribs** + **7 curved vertical structural ribs** framing a recessed dark satin metallic perforated/slatted wire-mesh parabolic reflector surface (real finely spaced horizontal reflector slats + translucent/dark mesh backing so it reads unmistakably as an open radar grid!).
    - **Rear Tubular Truss Framework:** Twin upper & lower horizontal rear spine tubes + diagonal V-struts tying the back of the parabolic reflector cleanly down into the rotating drive yoke (`ref2_type360_masthead.jpg`).
    - **Forward Waveguide Feedhorn Assembly:** Swept lower tubular waveguide feed arm extending forward (`Y = 0.0..+0.92 m`) from the central drive head up to the focal point (`Z = 0.94 m`), terminating in a detailed rectangular hooded feedhorn + dark waveguide throat aiming cleanly back into the parabolic dish!
