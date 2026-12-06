# Base Logistics & Airfield Ground Support Pack — Design Spec

## Overview
- **Vehicles:** `assets/vehicles/support/` (`fuel_tanker_6x6.gltf`, `munitions_truck_6x6.gltf`)
- **GSE Props:** `assets/props/gse/` (`tow_tractor.gltf`, `gpu_cart.gltf`, `ordnance_dolly.gltf`)
- **Scripts:** `tools/blender/support_vehicles/`
- **Target Engine:** Godot 4.7.2 .NET (Forward+), Anno-117 / DCS / realistic modern Indo-Pacific military RTS standard.

## Assets (5 `.gltf` Models)
1. **Heavy 6×6 Fuel Tanker (`assets/vehicles/support/fuel_tanker_6x6.gltf`):**
   - 9.8 m L × 2.55 m W × 3.2 m H HEMTT M978-style heavy military 6×6 aviation/naval refueler in weathered military olive/tan.
   - Forward armored cab with split flat windshield, brush guard, recessed LED headlights, roof hatch, mirrors, side exhaust stack & spare tire carrier.
   - Elliptical/cylindrical baffled steel fuel tank with 4 reinforcing band ribs, top grated catwalk + safety handrails + 3 fill domes, side pump/metering cabinet with dual hose reels, hazard placards (`FLAMMABLE 1863`), rear bumper & rubber mudflaps.
2. **Heavy 6×6 Munitions & Reload Truck (`assets/vehicles/support/munitions_truck_6x6.gltf`):**
   - 9.8 m L × 2.55 m W × 3.4 m H matching 6×6 armored cab & heavy ladder chassis.
   - Steel flatbed with removable stake sides, tie-down straps, and 2 strapped **NSM / YJ-83 missile reload canister pallets** (boxy armored launch-canister tubes on wooden/steel skids).
   - Rear articulated **knuckle-boom hydraulic crane** (`Crane_Train` `0–1` yaw pivot) with hydraulic rams, jib arm, hook block, and hydraulic outrigger stabilizer legs.
3. **Low-Profile Airfield Tow Tractor (`assets/props/gse/tow_tractor.gltf`):**
   - 3.4 m L × 1.65 m W × 1.25 m H low-slung flight-line aircraft tug (high-vis military yellow/olive) with sloped engine hood, recessed headlights, heavy ballast bumpers, operator seat + steering wheel + rollbar, and articulated **aircraft towbar** (`+3.2 m` forward with lunette ring & clamp head).
4. **Mobile Ground Power Unit Cart (`assets/props/gse/gpu_cart.gltf`):**
   - 2.8 m L × 1.45 m W × 1.55 m H wheeled diesel GPU generator cart with louvered olive/yellow canopy, muffler stack, recessed instrument control panel, 4 pneumatic wheels, steerable tow tongue, and coiled high-vis yellow 400 Hz aircraft power cable + 6-pin plug.
5. **Flight-Line Ordnance Dolly (`assets/props/gse/ordnance_dolly.gltf`):**
   - 3.6 m L × 1.65 m W × 1.35 m H low wheeled munitions trailer with yellow/olive tubular steel frame, towbar, 4 solid rubber tires, heavy steel V-cradle racks, and **2 strapped missiles/PGMs** (tactical dark grey bodies, nose seeker domes, yellow warhead bands, cruciform tail fins).

## Gameplay Functionality & Rig Hooks
- **6×6 Trucks (`fuel_tanker_6x6`, `munitions_truck_6x6`):**
  - `Wheel_FL_Train`, `Wheel_FR_Train` (front steer pivots)
  - `Wheel_L1_Roll`..`Wheel_L3_Roll`, `Wheel_R1_Roll`..`Wheel_R3_Roll` (6 driven wheel roll pivots)
  - `Crane_Train` (`0–1` yaw control on `munitions_truck_6x6.gltf` rear knuckle-boom crane)
  - Destructibility hooks: `Fire_Node_1..2`, `Ruin_Base` (hidden scorched hull)
- **GSE Props (`tow_tractor`, `gpu_cart`, `ordnance_dolly`):**
  - Deterministic flight-line dressing beside `apron_pad` and `hangar_*` sites; lightweight destructible props with `Fire_Node_1`.
