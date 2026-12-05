# Shenyang J-11B / J-11BG "Flanker-B+" Air-Superiority Fighter — Design Spec

## Overview
Heavy twin-engine air-superiority fighter (`assets/aircraft/j11/j11.gltf`) modeled to exact 1:1 OSINT dimensions from verified references (`docs/reference/j11/ref1..ref4`), rigged for modular PLAN AA missiles (`pl10.gltf`, `pl12.gltf`, `pl15.gltf`), detachable drop fuel tanks (`jh7_tank.gltf`), retractable landing gear, jet flight audio, and missile launch audio/VFX.

## Coordinate Convention (Matching `jh7.gltf`, `h6.gltf`, `p8.gltf`)
- **Blender:** `+Y` nose forward, `+X` starboard, `+Z` up.
- **Godot (`export_yup=True`):** `-Z` nose forward, `+X` starboard, `+Y` up.

## Exact 1:1 OSINT Dimensions (Shenyang J-11B)
- **Length:** `21.94 m` (`Y = -10.97 .. +10.97 m`, including pitot & central tail sting)
- **Wingspan:** `14.70 m` (`X = -7.35 .. +7.35 m`, including wingtip launch rails)
- **Height:** `5.92 m` (on deployed tricycle landing gear)

## Visual & Structural Features
- **Swan-Neck Forward Fuselage & Bubble Canopy:** Drooped Flanker nose with matte-black dielectric radome, needle nose pitot, offset starboard IRST sensor ball, and recessed glossy tinted bubble canopy (`J11_CanopyGlass`) over a dark cockpit tub, K-36 ejection seat, and HUD.
- **Blended Wing-Body LERX & Twin Engine Nacelles:** Smoothly blended LERX strakes into 42° swept cropped-delta wings, twin raked under-fuselage rectangular intakes, wide-spaced WS-10A/AL-31F engine nacelles with bare burnt-titanium heat-tinted aft shrouds, twin convergent-divergent nozzles (`Exhaust_Engine_L`, `Exhaust_Engine_R`), and iconic central tail-sting boom.
- **Twin Tall Swept Vertical Tails & Ventral Strakes:** Twin vertical stabilizers with PLAAF/PLANAF red-star-and-bars insignia & golden `61028` bort number, twin ventral fins, and all-moving swept horizontal stabilators.
- **Retractable Tricycle Landing Gear (`Gear_Nose`, `Gear_Main_L`, `Gear_Main_R`):** Exported in clean flight pose (retracted) or toggleable via `Gear_*` pivots (with parented bay doors & iconic PLAN green wheel hubs matching `ref4_j11_gear.jpg`).

## 10-Station Modular Ordnance & Fuel Tank Hardpoints
- `Pylon_Tip_L`, `Pylon_Tip_R` (`X = ±7.35 m`): Wingtip rails for **PL-10** SRAAM.
- `Pylon_Out_L`, `Pylon_Out_R` (`X = ±5.15 m`): Outer underwing pylons for **PL-10** or **PL-12**.
- `Pylon_Mid_L`, `Pylon_Mid_R` (`X = ±3.75 m`): Mid underwing pylons for **PL-12** / **PL-15** BVR AAM or **drop fuel tanks** (`jh7_tank.gltf`).
- `Pylon_In_L`, `Pylon_In_R` (`X = ±2.45 m`): Inner underwing heavy pylons for **PL-15** or **detachable drop fuel tanks** (`jh7_tank.gltf`).
- `Pylon_Center_Fwd`, `Pylon_Center_Aft` (`X = 0.0`, tandem centerline tunnel between engine nacelles): **PL-12 / PL-15** BVR AAM or **centerline detachable drop fuel tank** (`jh7_tank.gltf`).

## Audio & VFX Handoff
- **Jet Flight Audio:** `assets/audio/aircraft/jet_airplane_flying.mp3` attached to `Exhaust_Engine_L` / `Exhaust_Engine_R`.
- **Missile Launch Audio & VFX:** Standard missile launch audio (`assets/audio/weapons/nsm_launch_1..3.ogg` / `hellfire_launch_1..2.mp3`), rocket flame, smoke trail, and explosion effects rigged on `pl10.gltf`, `pl12.gltf`, and `pl15.gltf`.
