# LHA-6 America Radar Suite — AAA Design Spec

**Assets:**
1. `assets/radars/sps48/sps48.gltf` — **AN/SPS-48E/G** 3D Long-Range Air-Search Radar
2. `assets/radars/sps49/sps49.gltf` — **AN/SPS-49(V)9** 2D Long-Range Air-Search Radar (with Upspot Elevation Tilt)
3. `assets/radars/spq9b/spq9b.gltf` — **AN/SPQ-9B** X-Band Horizon-Search / Anti-Ship Missile Defense Radar

**Engine:** Godot 4.7.2 .NET (Forward+), glTF 2.0 Separate (`+Y` up, `-Z` forward in Godot / `+Z` up, `+Y` forward in Blender).
**Materials:** US Navy Haze Grey (`FS 26270`, sRGB `(0.52, 0.55, 0.58)`), weathered dark steel/galvanized metal, radome off-white/light-grey composite (`(0.76, 0.78, 0.80)`), dark mechanical grease/rubber cabling. 2K PBR Albedo + Normal + ORM maps per radar.

---

## 1. AN/SPS-48E/G (`SPS48`)
- **Footprint & Scale:** Overall height `~6.8 m` (pedestal `~2.3 m` + tilted `5.0 m × 4.9 m` slotted planar waveguide array leaning back `13°` skyward).
- **Signature Features (from `docs/reference/radars/sps48/`):**
  - Dense horizontal waveguide louver bars (~34 rows) framed by vertical stiffener ribs.
  - Thick port-side vertical serpentine/meander waveguide feed manifold with slotted cooling/feed fins.
  - Top-mounted IFF interrogator bar antenna (offset right) + narrow calibration/waveguide horn mast with curved top horn (offset left).
  - Heavy open-truss rear spaceframe + tilted central cylindrical torque tube.
  - Cylindrical bolted pedestal (`R ≈ 0.52 m`) with flange bolts, climbing ladder rungs, and two circular safety cage hoops.
- **Rig Hierarchy:** `SPS48` -> `SPS48_Base` (fixed pedestal, hoops, ladder) + `SPS48_Rot` (azimuth turntable + tilted array + rear truss + IFF).

## 2. AN/SPS-49(V)9 (`SPS49`)
- **Footprint & Scale:** Reflector width `7.3 m`, height `4.3 m`, overall height `~6.1 m` on heavy pedestal (`~2.0 m`).
- **Signature Features (from `docs/reference/radars/sps49/`):**
  - Curved parabolic open-grid lattice reflector with stepped-edge silhouette (wider in middle, stepped narrower at top/bottom), dense horizontal reflector bars, curved vertical ribs, and open triangular rear trusswork.
  - Forward cantilevered open-truss feed boom supporting the tapered horn feed assembly + wide horizontal IFF dipole bar across the nose.
  - Heavy cylindrical pedestal with conical upper turret, oval lower access hatch, side-mounted electric drive motor with cooling fins, and side stabilizer/counterweight housing.
  - Rear telescoping screw-jack/hydraulic elevation actuator connecting the rotating pedestal to the lower reflector truss for **upspot tilt mode** (`0°` nominal -> `+14°` upspot).
- **Rig Hierarchy:** `SPS49` -> `SPS49_Base` (fixed lower pedestal & side housing) + `SPS49_Rot` (azimuth turntable + drive motor + elevation jack base) -> `SPS49_Tilt` (elevation trunnion pivot tilting reflector, rear truss & forward feed boom upward `0°..+15°`).

## 3. AN/SPQ-9B (`SPQ9B`)
- **Footprint & Scale:** Compact high-speed X-band dual-face radome housing (`~2.05 m` wide × `1.85 m` tall × `1.25 m` deep) on a `0.78 m` rotary pedestal (total height `~2.65 m`).
- **Signature Features (from `docs/reference/radars/spq9b/`):**
  - Gently convex rectangular-beveled front radome shell (`DO NOT PAINT` rim stencils, clean glossy-satin composite).
  - **8-tier overlapping stepped louver/shutter side & rear housing** tapering smoothly toward the top.
  - Compact cylindrical rotary pedestal with bolted mounting flange, dark rotary joint, curved flexible cable harness loops, and a **side-mounted rectangular electronics/receiver box** with latches and RF hazard triangle.
- **Rig Hierarchy:** `SPQ9B` -> `SPQ9B_Base` (fixed flange & cable collar) + `SPQ9B_Rot` (rotating radome, stepped louver housing, rotary joint & side receiver enclosure).
