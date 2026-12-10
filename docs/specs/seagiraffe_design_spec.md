# Sea Giraffe AMB — AAA Modular Radar Design Spec

**Asset:** `assets/radars/seagiraffe/seagiraffe.gltf`  
**Variant:** Saab Sea Giraffe AMB exposed rotating antenna assembly (AN/SPS-77 family where applicable), without the separate LCS 2 protective outer radome.  
**Engine:** Godot 4.7.2 .NET, Forward+, glTF 2.0 Separate.  
**References:** `docs/reference/seagiraffe/ref1_rear_top.jpg` through `ref5_front34.webp`; all five supplied images inspected before modeling.

## Dimensions and orientation

- Target envelope: approximately **2.2 m wide × 1.9 m overall height × 1.1 m deep**. The width and height follow the approved project-scale constraint; depth and secondary dimensions are inferred from the references.
- Delivered measured envelope: **2.319 m wide × 1.883 m high × 1.030 m deep**, including handles and underside fittings.
- Broad antenna face: approximately **2.2 m × 0.92 m**, with clipped/chamfered upper corners and a fixed **15° rearward inclination**.
- Blender: origin at deck-mount center, `Z=0` flush with deck, `+Y` forward, `+X` starboard, `+Z` up.
- Export with `export_yup=True`: Godot forward `-Z`, up `+Y`.
- Rotation: continuous 360° azimuth at **60 RPM**, using the existing `ModelRig.SpinRpm["SeaGiraffe"]` fallback. No elevation mechanism; the 15° antenna rake is fixed.

## Signature geometry

- Wide chamfered antenna housing with an inset matte composite front, narrow perimeter gasket, raised protective bezel, shaped roof, and tapered rear enclosure.
- Rear access panels with recessed seams, hinges, dogged fasteners, and bent tubular lifting handles.
- Open mechanical rear/underside bracing connected to the central rotating support; no floating struts or unsupported panels.
- Fixed bolted deck flange and stationary lower pedestal.
- Rotating flared turntable with radial gussets, machined bearing rings, circular bolted service cover, and mechanical support into the antenna underside.
- Twin finned cooling/electronics modules, curved dark ventilation/cable duct, smaller cable loom, cable glands, underside access cap, and restrained fasteners.
- No raw primitive stand-ins, fragile shell booleans, heavy scratches, blotchy corrosion, or mirrored centerline weathering.

## Rig hierarchy

```text
SeaGiraffe                         root Empty, origin at deck base
├── SeaGiraffe_Base                fixed flange and lower pedestal
├── SeaGiraffe_Rot                 azimuth spinner, local Z / Godot Y
│   ├── SeaGiraffe_Array           housing, composite face, rear panels
│   ├── SeaGiraffe_Mechanical      turntable, support, braces, equipment
│   ├── SeaGiraffe_Fine_*          small fasteners and fittings
│   └── SeaGiraffe_Muzzle_01       forward radar boresight reference
└── SeaGiraffe_Far                 direct-child far LOD silhouette
```

## Materials and UVs

- Naval haze-grey painted metal: subtle mottling, faint vertical grime, sparse vertical corrosion only where appropriate; sRGB color calibration for all solid materials.
- Front antenna face: dedicated clean matte composite, metallic `0.0`, roughness about `0.56`, no rust.
- Satin gunmetal: approximately sRGB `0.30–0.34`, metallic `0.80`, roughness `0.34`; never pitch-black.
- Machined steel fasteners/bearing surfaces and dark grey rubber duct/cabling.
- Asymmetric world-space `UVMap` projection with different offsets on opposite sides.
- Non-overlapping `UV2` atlas over all LOD0 meshes except `SeaGiraffe_Far`; Cycles AO at `1024×1024`, 32 samples, 1.6 m distance, 4 px margin, with a gentle `0.32 + 0.68 × AO` floor lift.
- `UVMap` drives albedo/normal/ORM. `UV2` drives `textures/seagiraffe_ao.png` through the glTF occlusion output.

## Geometry budget

- LOD0 budget: up to **40,000 triangles**, allowing smooth tubular handles, curved ducting, radial ribs, fins, and clean bevels without excessive density. Delivered: **11,344 triangles**.
- Far LOD: **40–150 triangles**, retaining the broad inclined antenna and flared pedestal silhouette. Delivered: **116 triangles**.
- Smooth polygons with a 38° edge split at export for smooth curves and crisp hard edges.

## Verification and delivery

1. Reproducible builder: `tools/blender/radars/build_seagiraffe.py`, with `--only seagiraffe` filtering.
2. Four uncropped studio renders in `captures/radars/seagiraffe/`: front 3/4, rear 3/4, orthographic side showing the fixed inclination and mechanical clearance, and orthographic front showing symmetry.
3. Inspect all views against every supplied reference; correct P0/P1 silhouette, clipping, support, shading, and material defects and rerender.
4. Export separate glTF with textures and confirm hierarchy, dimensions, LOD triangle counts, UV2 occlusion reference, and generated `.import` files.
5. Run Godot 4.7.2 headless import and `dotnet build NavalWargame.csproj` in `D:\Naval Wargame`; both must exit successfully.
6. Deliver the four previews, LOD0/far triangle counts, and a plain-English summary. No commit or push without separate user approval.
