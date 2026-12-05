# YJ-83 Anti-Ship Cruise Missile & Carriers (8×8 Coastal TEL + Type 022 Houbei/Houdong Missile Boat) — Design Spec

## Overview
Three integrated PLAN anti-surface warfare assets built to exact 1:1 OSINT dimensions from verified references (`docs/reference/yj83/ref1..ref5`, `docs/reference/houdong/ref1..ref3`):
1. **YJ-83 / YJ-83J Anti-Ship Cruise Missile** (`assets/weapons/yj83/yj83.gltf`)
2. **YJ-83 8×8 Coastal Defense TEL Truck** (`assets/vehicles/yj83_tel/yj83_tel.gltf`)
3. **Type 022 Houbei Wave-Piercing Catamaran Stealth Missile Boat** (`assets/ships/houbei/houbei.gltf`)

## Coordinate Convention (Matching `ddg51.gltf`, `nmesis.gltf`, `jltv.gltf`, `nsm.gltf`)
- **Blender:** `+Y` forward, `+X` right (starboard), `+Z` up.
- **Godot (`export_yup=True`):** `-Z` forward, `+X` right (starboard), `+Y` up.
- Truck tires rest flush at `Z = 0.0` (`Y = 0.0` in Godot).
- Missile boat waterline at `Z = 0.0` (`Y = 0.0` in Godot).

---

## 1. YJ-83 / YJ-83J Anti-Ship Cruise Missile (`assets/weapons/yj83/yj83.gltf`)
- **OSINT Parameters (for Gameplay / Ballistics Reference):**
  - **Length:** `6.86 m` with tandem solid booster (`5.38 m` sustainer after booster drop)
  - **Diameter:** `0.36 m` (`360 mm`) | **Wingspan:** `1.18 m` (4 cruciform clipped-delta wings)
  - **Launch Mass:** `~850 kg` (`~715 kg` sustainer) | **Warhead:** `165 kg` semi-armor-piercing HE
  - **Propulsion:** Tandem solid rocket booster (`~4 s` boost) + CTJ-2 turbojet sustainer
  - **Cruise Speed:** Mach `0.90` (`~306 m/s`) sea-skimming (`5–7 m` terminal), terminal sprint up to Mach `1.3`
  - **Range:** `180–250 km` | **Guidance:** INS + GPS/BeiDou mid-course, active monopulse radar terminal seeker
- **Visual & Rigged Nodes:**
  - Pale PLAN sky-blue airframe (`#86C2D8`), cream/off-white ogive radome nose, red booster separation band, ventral flush turbojet intake, 4 cruciform clipped-delta wings, 4 aft control fins.
  - `YJ83_Body` (sustainer fuselage + wings + control fins) + `Exhaust_Sustainer` (turbojet nozzle).
  - `Booster_Solid` (detachable tandem solid rocket booster with 4 large cruciform stabilizer fins) + `Exhaust_Booster` (child empty at booster nozzle).
  - `YJ83_Far` (`~44 tris` RTS LOD).
- **Audio & VFX Handoff:**
  - Uses the **same launch, smoke trail, flight, and explosion VFX & audio as NSM** (`assets/audio/weapons/nsm_launch_1..3.ogg`, `nsm_flight_1..3.ogg`, `nsm_detonation_1..3.ogg`).

---

## 2. YJ-83 8×8 Coastal Defense TEL Truck (`assets/vehicles/yj83_tel/yj83_tel.gltf`)
- **Exact 1:1 Dimensions (Wanshan WS2400 8×8 Coastal TEL):**
  - Length: `11.60 m` | Width: `3.05 m` | Stowed Height: `3.62 m` | Tire Radius: `0.64 m`
- **Visual Features:**
  - Iconic **PLAN Coastal Defense Digital Blue Pixel Camouflage** (2048×2048 PBR on cab, shelter, and 3 ribbed cylindrical canisters), blue multi-lug heavy off-road hubs, PLA star insignia, twin split windshield, armored grille & headlights (`Headlight_L/R`), mid-chassis faceted equipment shelter, and 4 hydraulic stabilizer outriggers.
- **NMESIS / JLTV-Compatible Rigging & Crew:**
  - **Wheels & Steering (8×8 — front 2 axles steered!):** `Wheel_FL1_Steer` → `Wheel_FL1`, `Wheel_FR1_Steer` → `Wheel_FR1`, `Wheel_FL2_Steer` → `Wheel_FL2`, `Wheel_FR2_Steer` → `Wheel_FR2`, `Wheel_RL1`, `Wheel_RR1`, `Wheel_RL2`, `Wheel_RR2`.
  - **Opening Cab Doors & Disembarkable Crew:** `Door_FL` (`0°` → `-68°` around Godot `+Y`), `Door_FR` (`0°` → `+68°` around Godot `+Y`), with `Crew_Driver` (`Seat_FL`) and `Crew_Commander` (`Seat_FR`) seated inside — rigged as separate child nodes so C# can hide/disembark them through the opening doors with `door_slam1..2.mp3`!
  - **Tilting 3-Tube Launcher (`NLU_Elev`):** Hinged at rear bed `(0.0, -4.45, 1.48)`, rotates `+X` POSITIVE (`0°` stowed → `+35°` launch-ready) with twin telescoping `Hydraulic_Barrel_L/R` & `Hydraulic_Piston_L/R` and 4 `Outrigger_FL/FR/RL/RR` legs.
  - **Hollow Scorched Canisters & Back-Blast:** 3 ribbed cylindrical canisters with **real deep hollow scorched bores** (blackened soot/scorch interior PBR visible once fired!), hinged front caps `Canister_Cap_1..3`, launch spawn empties `Missile_Spawn_1..3`, and rear back-blast empties `Backblast_1..3`!
  - **Audio:** Same vehicle/launcher sounds as NMESIS (`truck_engine_start.mp3`, `military_vehicle_driving1.mp3`, `launcher_raise_lower.mp3`, `lid_slam.mp3`, `door_slam1..2.mp3`).

---

## 3. Type 022 Houbei Missile Boat (`assets/ships/houbei/houbei.gltf`)
- **Exact 1:1 OSINT Dimensions:**
  - LOA: `42.6 m` (`Y = -21.3 .. +21.3 m`) | Beam: `12.2 m` (`X = -6.1 .. +6.1 m`) | Draft: `1.5 m` | Masthead: `14.8 m`
  - Waterline at `Z = 0.0` (`Y = 0.0` in Godot).
- **Visual & Structural Features (matching `ref1..ref3`):**
  - **Wave-Piercing Catamaran Stealth Hull:** Twin sharp wave-piercing demihulls with central bow keel nacelle, faceted inward-sloped stealth superstructure, and authentic **PLAN Blue / White / Grey / Charcoal-Black Organic Dazzle Camouflage** (2048×2048 PBR).
  - **Panoramic Faceted Bridge & Crew Placeholders:** 7-pane tinted clear bridge windows with interior bridge console and **2 little crew placeholder figures (`Bridge_Crew_1`, `Bridge_Crew_2`)** clearly visible inside!
  - **Forward H/PJ-13 30mm Stealth Rotary Gun Turret (`Turret_Train` / `Turret_Elev`):** Faceted stealth cupola on foredeck with 6-barrel 30mm rotary cannon & `Muzzle_30mm` empty.
  - **Twin 4-Cell Inclined Aft YJ-83 Missile Bays (8× YJ-83 total):** Port & starboard sloped stealth aft sponsons housing 8 hollow scorched missile launch cells (`Missile_Spawn_1..8`), twin hinged forward blast-door louvers (`Missile_Door_L`, `Missile_Door_R`), and rear back-blast exhaust vents (`Backblast_L`, `Backblast_R`)!
  - **Propulsion & Sensors:** 4 stern waterjet thruster nozzles (`Waterjet_L_1/2`, `Waterjet_R_1/2`), raked stealth mast with rotating `Radar_Main` & `Radar_Nav` pivots, twin 4-tube decoy launchers, and `Houbei_Far` (`48 tris` RTS LOD).
