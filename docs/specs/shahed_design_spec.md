# Shahed-136 Loitering Munition & 5-Cell Commercial Truck Launcher — Design Spec

## Overview
Two modular, physics- and animation-ready enemy assets built to exact 1:1 scale from verified references (`docs/reference/shahed/ref1..ref6`):
1. **Shahed-136 / Geran-2 One-Way Attack Drone** (`assets/weapons/shahed136/shahed136.gltf`) — cropped-delta blended wing-body loitering munition with exposed 4-cylinder boxer pusher engine, spinning 2-blade propeller, and detachable ventral RATO rocket booster (`Exhaust_Booster` rigged for Nulka-style high-quality blue rocket flame).
2. **Shahed-136 5-Cell Disguised Commercial Truck Launcher** (`assets/vehicles/shahed_launcher/shahed_launcher.gltf`) — civilian-disguised 6×4 cab-over commercial truck carrying a grey corrugated box container that tilts up on a hydraulic ram (`NLU_Elev`, matching NMESIS vehicle mechanics & audio), with an accordion-retracting collapsible container roof cover (`Roof_Panel_1..5`), 5 internal stacked launch rails (`Drone_Slot_1..5`), 4 deploying stabilizer outriggers, 2 opening cab doors (`Door_FL`, `Door_FR`), and 2 seated cab crew figures (`Crew_Driver`, `Crew_Operator`).

## Coordinate Convention (Matching `nmesis.gltf`, `jltv.gltf`, `jh7.gltf`)
- **Blender:** `+Y` forward, `+X` right (starboard), `+Z` up.
- **Godot (`export_yup=True`):** `-Z` forward, `+X` right (starboard), `+Y` up.
- Truck tires rest flush on ground at Blender `Z = 0.0` (Godot `Y = 0.0`).
- Shahed-136 origin is at aerodynamic CG (`Z = 0.0` centerline, nose at `+Y = +1.75 m`, tail at `-Y = -1.75 m`).

---

## 1. Shahed-136 Drone (`assets/weapons/shahed136/shahed136.gltf`)
- **Exact 1:1 Dimensions (per `ref3_shahed_3view.png`):**
  - Length: `3.50 m` (`Y = -1.75 .. +1.75 m`)
  - Wingspan: `2.50 m` (`X = -1.25 .. +1.25 m`)
  - Wingtip Endplate Height: `0.56 m` (extending above and below wingtip chord)
- **Visual & Structural Details:**
  - Smoothly blended cylindrical/ogive nose cone (`40 kg` warhead) with dark composite collar band (`Y = +0.98 m`).
  - Cropped-delta blended wing-body with crisp panel-line PBR (`2048×2048` albedo/normal/ORM), upper/lower inspection hatches, `S-136` / `M726` stencil markings, trailing-edge elevons with actuator horns, starboard pitot tube.
  - Trapezoidal wingtip endplate stabilizers with underside rail guide shoes.
  - Exposed aft 4-cylinder finned boxer engine (Mado MD-550) with twin exhaust manifolds.
- **Rigged Nodes:**
  - `Shahed_Airframe` — Main airframe & boxer engine (`~2,600 tris`).
  - `Propeller` — Pivot at `(0.0, -1.78, 0.02)` holding 2-blade pusher propeller (spin continuously around local `-Z` in Godot / `+Y` in Blender).
  - `Booster_RATO` — Detachable ventral solid-fuel launch booster cylinder (`L = 0.85 m`, `D = 0.13 m`) mounted under aft fuselage with downward-canted rocket nozzle; drops off shortly after rail exit.
  - `Exhaust_Booster` — Child empty of `Booster_RATO` at the nozzle exit, oriented along thrust vector for the **Nulka-style quality blue rocket flame** & light smoke trail on launch.
  - `Exhaust_Engine` — Aft engine exhaust empty for flight audio attachment.
  - `Shahed_Far` — Low-poly RTS LOD (`~120 tris`).
- **Audio & VFX Handoff:**
  - **Flight Audio:** Uses the same jet/sustainer sound as Nulka (`assets/audio/weapons/nsm_flight_1..3.ogg` or Nulka sustainer audio bus).
  - **Launch Flame VFX:** Uses the Nulka-style bright blue-white rocket flame shader + light smoke trail attached to `Exhaust_Booster` during RATO burn (`~1.5–2.0 s`), then `Booster_RATO` detaches and falls away.

---

## 2. Shahed 5-Cell Truck Launcher (`assets/vehicles/shahed_launcher/shahed_launcher.gltf`)
- **Exact 1:1 Dimensions (per `ref5` & `ref6`):**
  - Overall Length: `8.40 m` (`Y = -4.20 .. +4.20 m`)
  - Width: `2.55 m` (`X = -1.275 .. +1.275 m`)
  - Stowed Height: `3.45 m` (`Z = 0.00 .. +3.45 m`)
  - Tire Radius: `0.52 m` (heavy commercial 6×4 truck tires, dual rear tandem axles)
- **Chassis, Cab, Doors & Crew (Matching NMESIS + JLTV Mechanics):**
  - **Wheels & Steering:** `Wheel_FL_Steer` → `Wheel_FL`, `Wheel_FR_Steer` → `Wheel_FR`, `Wheel_ML`, `Wheel_MR`, `Wheel_RL`, `Wheel_RR`.
  - **Lights:** `Headlight_L`, `Headlight_R`, `Taillight_L`, `Taillight_R`.
  - **Opening Cab Doors (Matching JLTV):**
    - `Door_FL`: rotates around Godot `+Y` / Blender `+Z` **NEGATIVE** (`0°` closed → `-68°` open outward to `-X`).
    - `Door_FR`: rotates around Godot `+Y` / Blender `+Z` **POSITIVE** (`0°` closed → `+68°` open outward to `+X`).
    - Audio: `assets/audio/vehicles/door_slam1.mp3`, `assets/audio/vehicles/door_slam2.mp3`.
  - **Two Seated Crew Figures Inside Cab:**
    - `Crew_Driver` (at `Seat_FL`, hands on steering wheel, dark khaki utility uniform & tactical cap).
    - `Crew_Operator` (at `Seat_FR`, holding launch tablet).
    - `Seat_FL` and `Seat_FR` empties also provided at exact seat positions.
  - **Stabilizer Outriggers:** `Outrigger_FL`, `Outrigger_FR`, `Outrigger_RL`, `Outrigger_RR` (extend downward `-0.95 m` in Godot `-Y` / Blender `-Z` when firing).
- **Tilting 5-Cell Disguised Container (`NLU_Elev`, Matching NMESIS):**
  - **`NLU_Elev` Pivot:** Located at rear bed hinge `(0.0, -3.55, 1.12)`. Rotates around `+X` **POSITIVE** (`0°` stowed horizontal → `+42°` launch-ready!).
  - **Hydraulic Lift Ram:** `Hydraulic_Barrel` (pivoting on chassis bed) & `Hydraulic_Piston` (telescoping chrome rod under container floor).
  - **Retracting Collapsing Roof Cover (`Roof_Panel_1` .. `Roof_Panel_5`):** 5 segmented accordion roof slats spanning the container top. Each panel retracts/folds upward toward the top-front container header (`Roof_Retract_Anchor`) as a collapsing cover so the 5 stacked launch rails are exposed skyward!
  - **5 Stacked Launch Slots (`Drone_Slot_1` .. `Drone_Slot_5`):** Child empties of `NLU_Elev` positioned along the 5 internal black steel truss launch rails (top-to-bottom), pre-oriented so when `NLU_Elev = +42°`, drones sit at `+24°` nose-up launch elevation pointing out the open roof!
  - **Vehicle & Launcher Audio Handoff (Matching NMESIS):**
    - Engine start: `assets/audio/vehicles/truck_engine_start.mp3`
    - Driving loop: `assets/audio/vehicles/military_vehicle_driving1.mp3`
    - Container tilt raise/lower: `assets/audio/vehicles/launcher_raise_lower.mp3`
    - Collapsing roof cover open/close: `assets/audio/vehicles/lid_slam.mp3`, `assets/audio/vehicles/lid_slam2.mp3`
    - Cab doors open/close: `assets/audio/vehicles/door_slam1.mp3`, `assets/audio/vehicles/door_slam2.mp3`
