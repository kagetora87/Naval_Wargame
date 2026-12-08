# Design Spec: Modular Type 726-4A Decoy Launcher & Type 1130 (H/PJ-11) CIWS

**Target Workspace:** `D:\Naval Wargame`
**Swappable Mount Convention:** `ships/mounts/MountModules.cs` & `ships/ModelRig.cs` (`MOUNT` token auto-renamed on fit, origin `(0, 0, 0)` at center of deck base, `+Y` stowed forward, `+Z` up).

---

## 1. Type 726-4A 32-Tube Decoy Launcher (`assets/mounts/type726/type726.gltf`)
- **References:** `docs/reference/type726/ref1_726_front34.png` .. `ref5_726_top.jpg`
- **Real-World Proportions:**
  - Overall height (stowed): ~2.05 m; overall width of hexagonal pod: ~1.82 m; pod length: ~1.62 m
  - **Static Octagonal Base (`MOUNT_Base`, `Z = 0.00..0.38 m`):** Beveled dark-rimmed octagonal base (`R = 0.78 m`), tapered octagonal riser with recessed rectangular inspection plates on the 4 cardinal faces and **4 circular orange-red indicator caps** on the 45° corners.
  - **Rotating Turret (`MOUNT_Train`, `Z = 0.38..1.05 m`):** Faceted stealth pedestal with stepped mid-belt chine, sloped forward deck (`ref1`/`ref2`), recessed interior well, rear trunnion axle (`Y = -0.34, Z = 0.68` local to `MOUNT_Train`), and twin hydraulic elevation cylinders anchored in the turret well.
  - **Elevating 32-Tube Hexagonal Pod (`MOUNT_Elev`, pivoted at rear trunnion `(0, -0.34, 0.68)` local):**
    - 6-sided hexagonal-faceted armored pod housing (`W = 1.82 m`, `H = 1.02 m`, `L = 1.56 m`) with strictly planar facets.
    - **32 genuinely open deep hollow cylindrical steel launch tubes** arranged in a **4 rows × 8 columns** matrix (`bore R = 0.070 m`, pitch `0.195 m` horizontal × `0.195 m` vertical), piercing cleanly from the perforated front faceplate straight through to the 32 recessed dark rear blast ports (`ref4_726_back.jpg`) — **ZERO flat decals!**
    - **32 Individually Emptiable Decoy Rocket Caps (`MOUNT_Round_01..32`):** Amber-orange domed rocket nose-caps seated inside the front mouths of the 32 hollow tubes. Hiding any `MOUNT_Round_NN` at fire-time immediately reveals the real deep dark hollow metallic bore behind it.
    - `MOUNT_Muzzle_01..32` Empties at each tube mouth; under-pod cradle rails & twin chrome hydraulic piston brackets.
    - `MOUNT_Far` LOD (~90 tris).

---

## 2. Type 1130 (H/PJ-11) 11-Barrel 30 mm CIWS (`assets/mounts/type1130/type1130.gltf`)
- **References:** `docs/reference/type1130/ref1_1130_front34.png` .. `ref5_1130_top.jpg`
- **Real-World Proportions:**
  - Overall height (to radar top): ~3.45 m; turret width across dual drum covers: ~2.68 m; barrel muzzle protrusion: ~1.85 m ahead of front face
  - **Ribbed Metallic Deck Pedestal (`MOUNT_Base`, `Z = 0.00..0.46 m`):** Dark gunmetal conical steel pedestal (`R = 1.18 m -> 0.94 m`) ringed with **16 radial stiffening gusset fins** and top machined slew bearing collar (`ref1`/`ref2`/`ref3`).
  - **Dual-Drum Faceted Turret (`MOUNT_Train`, `Z = 0.46 m`):**
    - Twin massive port & starboard armored ammunition drum housings (`X = ±0.52..±1.14 m`) with prominent **circular domed drum cover discs** (`R = 0.56 m` on outer flanks with small bolted service hatches), chamfered upper shoulders, **chamfered front & rear watertight access doors with hinges & handles**, and a **forward protruding dark-steel shell-ejection chute** centered below the gun slot (`ref1`/`ref2`).
    - **Port-Rear Octagonal Tracking Radar (`TR47C` / `Type 347G`, `X = -0.78, Y = -0.82`):** Mounted on a forked U-yoke pedestal with a **sage-green/grey faceted octagonal phased-array dish** (`ref1`/`ref4`/`ref5`).
    - **Starboard-Rear EO/IR Optical Director Ball (`OFC-3`, `X = +0.78, Y = -0.78`):** Mounted on a tapered conical column with rounded gimbal head and **3 amber/copper-coated optical/FLIR lenses + laser aperture** (`ref1`/`ref5`).
  - **Elevating 11-Barrel Gatling Gun & Open-Lattice Shroud (`MOUNT_Elev` at `(0, 0.08, 0.92)` local to `MOUNT_Train`):**
    - Central armored receiver box with bolted front face plate.
    - **Real 3D Tapered Octagonal Open-Lattice Truss Barrel Shroud** (`Y_local = 0.85..1.90 m`) built from real 3D diagonal & longitudinal triangular truss bars around the barrel cluster (never a flat decal!).
    - **Spinning 11-Barrel 30 mm Gatling Cluster (`MOUNT_Barrels`, child of `MOUNT_Elev`, spins around local `+Y` matching `CiwsMount.cs`!):** 11 individual hollow dark-gunmetal 30 mm barrels arranged on a circular pitch (`R_ring = 0.105 m`), bound by two machined mid/muzzle barrel clamp rings (`ref1`/`ref2`).
    - `MOUNT_Muzzle_01` Empty at muzzle tip; `MOUNT_Far` LOD (~150 tris).
