# Bell Boeing MV-22B Osprey — 3D Asset Design Specification

## 1. Platform Role & OSINT 1:1 Dimensions
- **Role:** USMC / USN Medium-Lift Tiltrotor Assault & Naval Logistics Aircraft (VTOL / STOL / High-Speed Turboprop Cruise).
- **Fuselage Length:** `17.48 m` (`Y = -8.74 .. +8.74 m`)
- **Wingspan (Nacelle-to-Nacelle):** `14.00 m` (`X = -7.00 .. +7.00 m`)
- **Proprotor Diameter:** `11.60 m` (`5.80 m` blade radius; `25.80 m` total width with rotors turning)
- **Overall Height (Nacelles Vertical):** `6.73 m`
- **Stowed / Folded Envelope (BFWS):** `19.2 m L × 5.8 m W × 5.5 m H`
- **Coordinate System:** Blender `+Y` forward / `+X` starboard / `+Z` up -> Godot `export_yup=True` (`-Z` forward / `+X` starboard / `+Y` up).
- **Target Budget:** `<= 12,000` tris LOD0 + `< 120` tris `MV22_Far`, 2048×2048 USMC 3-tone Ghost Grey PBR + crisp low-vis decals.

## 2. Rigging Hierarchy (Tiltrotor, BFWS Folding, Cabin Doors & Retractable Gear)
- `MV22` (Root Empty)
  - `MV22_Airframe` (Fuselage, sculpted lower flank sponsons, cockpit interior + dual pilots, hollow troop bay + benches, upswept tail boom, H-tail horizontal & twin canted vertical stabilizers, nose AN/AAQ-27 FLIR ball, starboard refueling probe)
  - `MV22_Decal_L` / `MV22_Decal_R` (Low-vis USMC `"MARINES"`, US star-and-bars, squadron `"YZ"`, bort `"03"`)
  - `Wing_Pivot` (`loc=(0.0, 0.55, 1.48)` — carousel pivot; rotates `-90°` around `+Z` / Godot `+Y` for BFWS Wing Stow!)
    - `MV22_Wing` (High-mounted forward-swept wing with full-span flaperons & carousel ring)
    - `Nacelle_L` / `Nacelle_R` (`loc=(±7.05, 0.25, 0.28)` — tilts around local `+X`: `0°` = Vertical VTOL/Takeoff, `+30°` = Conversion Tilt, `+90°` = Horizontal Airplane Fast-Flying Mode!)
      - `Nacelle_L_Mesh` / `Nacelle_R_Mesh` (Rolls-Royce T406 twin-lobe nacelle, side intake, squared IR-suppressor exhaust box, danger chevron)
      - `Exhaust_Engine_L` / `Exhaust_Engine_R` (Turboshaft exhaust VFX / heat-shimmer sockets)
      - `Rotor_Hub_L` / `Rotor_Hub_R` (Spinning 3-blade proprotor hub; spins around local `+Z` / Godot `+Y`)
        - `Blade_L_0..2` / `Blade_R_0..2` (3 individually pivoted foldable composite proprotor blades, `5.80 m` radius, twin tip stripes)
  - `Door_Cabin_Upper` & `Door_Cabin_Lower` (Starboard forward clamshell airstair door — upper swings up `+85°`, lower with stairs swings down `-105°`)
  - `Ramp_Aft_Lower` & `Door_Aft_Upper` (Aft hydraulic cargo ramp & upper hatch into hollow troop bay)
  - `Gear_Nose` (Retractable dual-wheel nose gear + bay doors)
  - `Gear_Main_L` / `Gear_Main_R` (Retractable dual-wheel main sponson gear + parented bay doors)
  - `MV22_Far` (Low-poly distant LOD)

## 3. Flight Modes, Unstow/Restow & Audio Handoff
- **VTOL / Takeoff & Landing:** `Nacelle_L/R` at `0°` (vertical), `Gear_*` extended, `helicopter_flying.mp3` rotor audio.
- **Conversion / STOL:** `Nacelle_L/R` at `+30°` (`60°` forward tilt).
- **Airplane / Fast-Flying Mode (Selectable):** `Nacelle_L/R` at `+90°` (horizontal forward), `Gear_*` retracted, pitched/faster rotor audio (`helicopter_flying.mp3` pitch-shifted for turboprop cruise).
- **Ship Deck BFWS Fold / Unstow Sequence:**
  1. Fold `Blade_*_0..2` parallel aft along nacelles.
  2. Tilt `Nacelle_L/R` to `+90°` (horizontal).
  3. Rotate `Wing_Pivot` `-90°` clockwise (port wing forward over nose, starboard wing aft over tail).
- **Door Audio:** Reuse `assets/audio/vehicles/door_slam1.mp3` / `door_slam2.mp3` for cabin door/ramp latch.
