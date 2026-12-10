# Mark 32 SVTT — AAA Modular Torpedo Launcher Design Spec

**Asset:** `assets/mounts/svtt/svtt.gltf`  
**Variant:** Mark 32 Surface Vessel Torpedo Tubes, triple 324 mm launcher. The five references do not identify a specific Mod number; model their shared hardware without unsupported variant markings.  
**References:** `docs/reference/mounts/svtt/ref1_front34.webp` through `ref5_side.webp`; all inspected before modeling.  
**Engine:** Godot 4.7.2 .NET Forward+, glTF 2.0 Separate, using the existing modular-mount pipeline.

## Scale and orientation

- Tube length: **3.40 m**; nominal torpedo bore: **324 mm**; modeled tube outside diameter: approximately **0.40 m**.
- Target overall envelope: approximately **3.85 m long × 1.30 m wide × 1.90 m high**, including end fittings and upper handles. Delivered: **3.852 m × 1.280 m × 1.862 m**.
- Training pedestal: approximately **1.15 m diameter** at the deck flange.
- Blender frame: origin at deck-mount center, `Z=0` flush with deck, `+Y` stowed forward, `+X` starboard, `+Z` up.
- Export `export_yup=True`; Godot forward is `-Z`, up is `+Y`.
- Tubes are level. Two lower tubes sit side by side, with the third centered above them in a triangular stack.

## Geometry

- Three long, smooth cylindrical pressure tubes with rounded rear closures, subtle reinforcement bands, and reference-matched rows of small fasteners.
- Forward domed closures with bolted breech collars, gasket seams, hinges, latch/dogging hardware, central fittings, and raised grip details.
- Three pressure gauges with cylindrical cases, light dial faces, needles, protective brackets, and small attached hardware.
- Valve blocks, upper electronics housings, removable lids, red safety handles, connecting pipes, and smooth black cable looms with clamps.
- Open structural cradle and gussets connecting all three tubes to the rotating platter; no unsupported tube group or floating equipment.
- Stationary flared pedestal with radial plate ribs, base ring, bearing seal, deck fasteners, and a terminating foundation cable gland.
- Small fasteners, gauge needles, cable clamps, hinge pins, and tiny handles are `Fine_*` detail where appropriate.
- No raw primitive stand-ins, unsupported variant labels, excessive rust, or heavy scratch overlays.

## Rig and gameplay contract

```text
MOUNT                              root Empty at deck-base center
├── MOUNT_Base                     stationary flanged pedestal
├── Fine_MOUNT_BaseHardware        small fixed fasteners and fittings
├── MOUNT_Train                    vertical azimuth pivot at base center
│   ├── MOUNT_Cradle               rotating platter and structural support
│   ├── MOUNT_Tubes                all three tubes and domed closures
│   ├── MOUNT_Equipment            gauges, valves, boxes, handles
│   ├── Fine_MOUNT_Detail          small moving hardware and cable clamps
│   ├── MOUNT_Muzzle_1             lower-port forward launch reference
│   ├── MOUNT_Muzzle_2             lower-starboard forward launch reference
│   └── MOUNT_Muzzle_3             upper forward launch reference
├── MOUNT_BaseLod_Far              stationary far silhouette
└── MOUNT_TrainLod_Far             rotating far silhouette under MOUNT_Train
```

- Default module limits: **TrainMin=-90°, TrainMax=+90°, TrainSpeed=20°/s, StowYaw=0°**. Elevation is fixed at `0°`.
- `ships/mounts/kinds/svtt.tres` supplies the defaults. Existing DDG-51 class files may impose narrower limits.
- `MOUNT` tokens are renamed by `MountModules.cs` when fitted to a named ship socket.
- Muzzles use unpadded numeric suffixes `_1..3`, matching the existing `TorpedoLauncher` lookup. They face local `+Y` in Blender / `-Z` in Godot.
- No elevation node, custom gameplay controller, animated breech closures, or ship-specific integration in this pass.

## Materials, UVs, and LOD

- Use the shared modular-mount PBR texture library: maintained haze-grey paint, darker painted fittings, satin metal, rubber, glass, and restrained red safety hardware.
- `M_Paint` remains the main host-matching paint material. Dark hardware stays readable rather than pitch-black.
- Asymmetric/non-mirrored surface UVs and explicit detail UVs where needed.
- Non-overlapping `UV2` atlas and **1024×1024 Cycles AO**, 48 samples, with the existing modular-mount floor lift and glTF occlusion wiring.
- LOD0 budget: approximately **24,000–26,000 triangles**. Delivered: **25,884 triangles**. Small repeated fasteners are `Fine_*`.
- Purpose-built base/train far LODs through `finish.py`; total far target approximately **500–650 triangles**, preserving training motion. Delivered: **608 triangles** (154 base, 454 train).
- Verified swing radius: **2.035 m**; moving-group lowest point: **0.500 m** above the deck. Full-revolution sweep produced no new fixed-base contacts.

## Verification

1. Build through `tools/blender/mounts/build.sh notex svtt` (equivalent to the single-asset `--only` filter).
2. Render four uncropped studio views into `captures/mounts/svtt/`: front 3/4, rear 3/4, orthographic side at **45° train**, and orthographic front.
3. Compare against all five references; correct silhouette, support, clipping, shading, and material defects in up to two visual passes.
4. Check the training sweep for new intersections and record swing radius and minimum deck clearance.
5. Verify glTF rig nodes, muzzles, texture paths, UV0/UV1 assignments, far-LOD parenting, and generated `.import` files.
6. Run Godot import, the modular-mount runtime checks, and `dotnet build NavalWargame.csproj` in `D:\Naval Wargame`.
7. Deliver previews, triangle counts, measured dimensions, and a plain-English summary. No ship fitting, commit, or push without separate approval.
