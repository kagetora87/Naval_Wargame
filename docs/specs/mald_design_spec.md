# ADM-160B/C MALD (Miniature Air-Launched Decoy) — Asset Design Spec

## Overview
Air-launched expendable RF decoy / EW jammer (`assets/weapons/mald/mald.gltf`) modeled to exact 1:1 scale after the Raytheon ADM-160B/C MALD (`docs/reference/mald/ref1_mald_flight.jpg`, `ref2_mald_static.jpg`), ready for future Kill Web EW integration.

## Coordinate Convention (Matching `jh7.gltf`, `yj12.gltf`, `tomahawk.gltf`)
- **Blender:** `+Y` nose forward, `+X` starboard, `+Z` up.
- **Godot (`export_yup=True`):** `-Z` nose forward, `+X` starboard, `+Y` up.
- Origin at aerodynamic CG (`(0, 0, 0)`).

## Exact 1:1 Dimensions
- **Length:** `2.85 m` (`Y = -1.425 .. +1.425 m`)
- **Deployed Wingspan:** `1.71 m` (`X = -0.855 .. +0.855 m`)
- **Fuselage Cross-Section:** `0.24 m W × 0.24 m H` chamfered stealthy chined square-oval profile

## Visual & Structural Features
- **Chined Fuselage & Faceted Ogive Nose:** Smoothly lofted chamfered-rectangular stealthy fuselage tapering into a rounded-chisel nose cone with the signature **metallic gold/ochre RF radome collar band** (`ref2_mald_static.jpg`), flush ventral electronics access panels with fastener rivets, and dark side stencil placard.
- **Articulated Folding Wings (`Wing_L`, `Wing_R`):** High-aspect-ratio slender swept wings (`8°` aft sweep) emerging from dark recessed ventral wing-stowage bays. Exported deployed (`0°` local); rotate around Godot `+Y` / Blender `+Z` (`Wing_L`: `+82°`, `Wing_R`: `-82°`) to fold flush aft along the belly for pylon carriage.
- **Ventral Micro-Turbojet Intake & Nozzle:** Characteristic ventral oval air intake scoop (`ref1` & `ref2`) faired smoothly under the aft belly feeding the TJ-150 turbojet, terminating in a recessed gunmetal exhaust nozzle (`Exhaust_Jet`).
- **Tail Empennage:** Swept dorsal vertical stabilizer fin, compact ventral stabilizer fin, and port/starboard horizontal tailplanes framing the aft turbojet nozzle.
- **LOD:** `MALD_Far` (`~44 tris`).

## Audio & VFX Handoff (Gameplay / Kill Web Thread)
- **Launch Audio:** Standard missile launch (`assets/audio/weapons/nsm_launch_1..3.ogg`).
- **Flight Audio:** Standard missile flight (`assets/audio/weapons/nsm_flight_1..3.ogg`) attached to `Exhaust_Jet`.
- **Water Impact:** Splash sound (`assets/audio/weapons/gun57_splash_1..3.ogg`) + small water splash VFX.
- **Land / Ship Impact:** Small explosion VFX + detonation audio (`assets/audio/weapons/nsm_detonation_1..3.ogg` scaled down).
