# Xian H-6K / H-6J "Badger" Strategic Maritime Strike Bomber — Asset Spec

## Overview
Standalone modular PLANAF strategic maritime strike bomber (`assets/aircraft/h6/h6.gltf`) modeled to 1:1 real-world dimensions, with 6 underwing heavy cruise-missile pylons (compatible with `assets/weapons/yj12/yj12.gltf`) + 1 centerline heavy strike station, retractable 4-wheel-bogie tricycle landing gear with parented doors, and full VFX/audio hook empties.

## Exact 1:1 Dimensions (Blender `+Y` Forward, `+X` Starboard, `+Z` Up → Godot `-Z` Forward, `+X` Right, `+Y` Up)
- **Length:** `34.80 m` (`Y = -17.80 .. +17.00 m`)
- **Wingspan:** `33.00 m` (`X = -16.50 .. +16.50 m`)
- **Height:** `10.36 m` (top of swept vertical fin dielectric cap)
- **Ground Contact:** All 10 tires (2 nose `R = 0.42 m`, 8 main bogie `R = 0.56 m`) flush at Blender `Z = 0.0000 m` (Godot `Y = 0.0000 m`).

## Silhouette & Signature Details
- Matte-black rounded radar radome + matte-black anti-glare nose strip + 6-pane framed bomber flight-deck windscreen with dark cockpit interior & glowing green instruments.
- Under-nose EO/IR FLIR sensor turret ball.
- Massive twin wing-root D-30KP-2 turbofan nacelles with metallic intake lips, deep hollow fan ducts + central fan spinners, and twin recessed titanium exhaust nozzles (`Exhaust_L`, `Exhaust_R`).
- High-aspect-ratio `35°` swept bomber wings with slight anhedral, twin mid-wing main-gear bogie pods (Küchemann fairings with white dielectric noses), 2 upper-wing boundary-layer fences per wing, and 6 swept heavy underwing pylons.
- Dorsal SATCOM teardrop radome hump, ventral aft ESM blister fairing, tall swept vertical tail with white tip cap, swept horizontal tailplanes, and modern H-6K blunt EW tailcone.
- Semi-matte PLANAF light tactical grey 2048×2048 PBR coat with non-repetitive panel-to-panel tonal breakup, red military block bort `11291` on both nose sides, iconic red diamond intake warning chevrons around both engine intakes, and PLANAF star-and-bars roundels on rear fuselage sides, upper wings, and lower wings.

## Rigged Nodes & Empties (Godot Space)
- **Retractable Landing Gear (with parented bay doors):**
  - `Gear_Nose` (`Gear_Nose_Mesh`, `Gear_Nose_Doors`)
  - `Gear_Main_L` (`Gear_Main_L_Mesh`, `Gear_Main_L_Doors`) — 4-wheel tandem bogie
  - `Gear_Main_R` (`Gear_Main_R_Mesh`, `Gear_Main_R_Doors`) — 4-wheel tandem bogie
- **Exhaust / Jet VFX Empties:** `Exhaust_L`, `Exhaust_R`
- **Modular Ordnance Hardpoint Empties (7 total):**
  - `Pylon_Centerline` (heavy centerline strike station)
  - `Pylon_Inner_L / R`, `Pylon_Mid_L / R`, `Pylon_Outer_L / R` (6× YJ-12 / cruise missile stations)
- **LOD:** `H6_Far` (`~240 tris` clean bomber silhouette for RTS 400–800 m viewing)

## Audio Rigging Manifest (Shared Project Audio)
- Jet engine flight loop: `res://assets/audio/aircraft/jet_airplane_flying.mp3`
- Heavy missile launch (YJ-12 / cruise): `res://assets/audio/weapons/nsm_launch_1..3.ogg`
- Missile flight loop: `res://assets/audio/weapons/nsm_flight_1..3.ogg`
- Missile detonation: `res://assets/audio/weapons/nsm_detonation_1..3.ogg`
