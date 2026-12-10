# Standard Navigation Radar — AAA Unmarked Rotating Asset Design Spec

**Asset:** `assets/radars/navradar/navradar.gltf`  
**Reference form:** Kelvin Hughes-style open-channel navigation array on a tapered pedestal. No manufacturer identification is retained.  
**References:** `docs/reference/navradar/ref1_front_low.jpg`, `ref2_front34.jpg`, and `ref3_side34.webp`; all three inspected before modeling.  
**Engine:** Godot 4.7.2 .NET Forward+, glTF 2.0 Separate.

## Scale and orientation

- Target envelope: approximately **2.4 m wide × 1.3 m high × 0.65 m deep**, including end caps and the bearing assembly. Delivered: **2.454 m × 1.301 m × 0.540 m** in width × height × depth.
- Antenna: **2.4 m** long open-top shallow channel, approximately **0.24 m** deep and **0.18 m** high before folded lips.
- Blender: origin at deck-base center, `Z=0` flush with deck, `+Y` forward, `+X` starboard, `+Z` up.
- Export `export_yup=True`; Godot forward `-Z`, up `+Y`.

## Geometry

- Beveled rectangular deck flange and a tapered, chamfered rectangular pedestal.
- Rounded-corner starboard access panel following the pedestal slope, with gasket and restrained bolt ring.
- Small front service recess; no text or warning label.
- Stationary upper bearing housing, dark seal, rotating machined ring, bolted rotating cap, and flared antenna saddle.
- Long open-channel antenna with a bottom tray, front/rear walls, internal ribs, folded end caps, and subtle fasteners.
- All forms are finished hard-surface components, not raw primitive stand-ins.
- **No manufacturer logo, letters, words, numbers, warning labels, stencils, or lettered textures anywhere.**

## Rig hierarchy

```text
NavRadar                           root Empty at deck-base center
├── NavRadar_Base                  fixed flange, tapered pedestal, bearing housing
├── Fine_NavRadar_Base             fixed access fasteners
├── NavRadar_BaseLod_Far           stationary far silhouette
└── NavRadar_Rot                   continuous azimuth rotation, 24 RPM
    ├── NavRadar_Rotator           bearing cap, saddle, open-channel array
    ├── Fine_NavRadar_Rotator      rotating fasteners
    ├── NavRadar_Muzzle_01         forward boresight reference
    └── NavRadar_RotLod_Far        rotating far silhouette
```

- `ModelRig.SpinRpm["NavRadar"] = 24` already supplies motion; no new production controller or settings file is needed.
- No elevation mechanism or user markings.
- Far LOD parenting preserves antenna rotation at range.

## Materials and UVs

- Clean off-white/light-grey composite antenna, naval-grey painted pedestal, satin machined bearing metal, and dark rubber gasket.
- No branding or text in any albedo/normal/ORM/AO texture.
- Subtle surface variation only; no heavy rust, blotches, scratches, or mirrored weathering.
- Asymmetric `UVMap` box projection; `UVMap` drives albedo/normal/ORM.
- Non-overlapping `UV2` atlas over detailed meshes only; **1024×1024 Cycles AO**, 32 samples, 1.6 m distance, 4 px margin, `0.32 + 0.68 × AO` floor lift.
- LOD0 target approximately **3,000–6,000 triangles**; delivered **2,284 triangles** with all reference-defining forms retained. Combined far target below approximately **150 triangles**; delivered **124 triangles**.

## Verification

1. Reproducible builder `tools/blender/radars/build_navradar.py`, using `--only navradar`.
2. Four uncropped Cycles renders in `captures/radars/navradar/`: front 3/4, rear 3/4, orthographic side at **45° rotation**, and orthographic front.
3. Inspect against all three references; correct silhouette, support, clipping, material, or marking defects.
4. Check a full revolution for new fixed-base intersections; record dimensions and triangle counts.
5. Parse the exported glTF for hierarchy, texture paths, UV0/UV1 assignments, and far-LOD parenting.
6. Run Godot headless import, C# build, and a runtime check that `NavRadar_Rot` advances at **24 RPM** while the base remains stationary.
7. Deliver four previews and a plain-English summary. No ship integration, commit, or push without separate approval.
