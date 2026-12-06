# Military Concrete Helipad — Design Spec

## Overview
- **Asset:** `assets/buildings/helipad/helipad_concrete.gltf`
- **Generator:** `tools/blender/helipad/build_helipad.py`
- **Role:** Standalone EABO / naval base / radar-site / `Hill` & `Table` island concrete helipad sized for clean rotor clearance of `MH-60R` Seahawk (16.4 m rotor) and `MV-22B` Osprey (25.8 m proprotor span).

## Dimensions & Grounding
- **Touchdown Pad:** 28.0 m × 28.0 m chamfered octagonal-corner concrete deck (`Z = +0.28 m` top surface).
- **Beveled Apron Ramp & Skirt:** 31.6 m × 31.6 m beveled perimeter concrete apron sloping cleanly down to `Z = -1.60 m` foundation skirt so placement on sloped/uneven island terrain never floats.

## Visual & Material Bar (Anno-117 / Modern Indo-Pacific Military RTS)
- **2048×2048 Top-Down Helipad Concrete PBR Map** (`helipad_deck_albedo/normal/orm.png`):
  - Poured military concrete slabs with realistic expansion joint grid, subtle aggregate noise, and surface micro-cracking.
  - Crisp weathered NATO-standard yellow outer FATO/TLOF boundary circle (Ø 21.0 m), dashed aiming ring, and bold white-with-yellow-border stenciled `H` (`9.0 m` tall × `6.0 m` wide) + subtle `28M` / `MAX 25T` tactical weight-limit stencil.
  - Exhaust soot & rotor-downwash tire-scuff darkening concentrated around the touchdown zone, plus oil/hydraulic drip accents.
- **3D Flight-Line Hardware (Zero Primitives):**
  - 8 recessed cast-aluminum perimeter edge light housings (`Pad_Light_1..8`) with protective cages and glowing green NATO perimeter lenses.
  - 4 recessed corner steel tie-down wells with forged steel D-rings / crossbars.
  - Striped orange/white curved fabric windsock on a flanged galvanized steel mast with guy-brackets, swivel throat hoop, and red top obstruction beacon (`Windsock_Rot` `0–1` yaw pivot).
  - Wheeled flight-line AFFF/Halon fire-extinguisher cart (twin red pressurized cylinders, tubular yellow frame, rubber tires, coiled black discharge hose & cone nozzle) + yellow/black safety bollard cluster & static grounding reel off the corner apron.

## Gameplay Hooks & Destructibility
- `Landing_Spot`: Empty at `(0, 0, 0.28)` deck centerline facing `-Y` approach.
- `Windsock_Rot`: Empty at windsock swivel apex (`0–1` -> `0..360°` yaw aligned with `Wind.Direction`).
- `Pad_Light_1`..`Pad_Light_8`: Empties centered on each perimeter edge light housing for automatic night/low-visibility illumination (`Conditions.Light < 0.4`).
- `Foundation_Pad`, `Frag_Windsock_Mast`, `Frag_Fire_Cart`, `Fire_Node_1..2`, `Ruin_Base` (hidden scorched crater rubble).
