# USMC AN/TPS-80 G/ATOR Radar & MTVR MK23 7-Ton Prime Mover — Design Specification

## 1. Platform Role & OSINT 1:1 Dimensions
- **Role:** USMC Expeditionary Advanced Base Operations (EABO) 360° AESA Multi-Role Air/Surface Surveillance & Counter-Fire Radar System.
- **Prime Mover:** Oshkosh **MTVR MK23 7-Ton 6×6** Tactical Cargo Truck (`8.02 m L × 2.49 m W × 3.56 m H`) carrying the **Power Equipment Group (PEG)** — twin 60 kW MEP-1070 tactical generator units on the flatbed.
- **Towed Radar Trailer:** **AN/TPS-80 G/ATOR** Radar Equipment Group (REG) on Integrated Mobile Pallet (IMP) trailer (`5.20 m L × 2.45 m W`, `4.40 m × 2.25 m` AESA planar array + top IFF antenna bar, `~6.4 m` deployed height).
- **Combined Towed Length:** `~13.8 m` (`Y = -8.60 .. +5.20 m`, ground plane `Z = 0.0 m`).
- **Paint Scheme:** USMC 3-Color NATO Woodland CARC Camouflage (Olive Drab, Earth Brown, Matte Black) with olive-drab dielectric AESA radome face.
- **Coordinate System:** Blender `+Y` forward / `+X` starboard / `+Z` up -> Godot `export_yup=True` (`-Z` forward / `+X` starboard / `+Y` up).

## 2. Node Hierarchy & Vehicle/EABO Rigging
- `GATOR_System` (Root Empty, ground at `Z = 0`)
  - `MTVR_Chassis` (Oshkosh MK23 6×6 hood, slatted grille, bumper/shackles, hollow 3D cab interior, exhaust stack with heat shield, cargo flatbed, twin 60 kW PEG generators with cooling fans, spare racks, taillights)
  - `Headlight_L` / `Headlight_R` (Working headlight emitter sockets)
  - `Door_L` / `Door_R` (Opening cab doors with window frames & mirrors; swing outward `±78°` with `door_slam1.mp3`/`door_slam2.mp3`)
  - `Crew_Driver` / `Crew_Passenger` (2 disembarkable seated little USMC Marines matching NMESIS/truck crew style)
  - `Wheel_FL`, `Wheel_FR`, `Wheel_ML`, `Wheel_MR`, `Wheel_RL`, `Wheel_RR` (6 individually pivoted `16.00R20` off-road tires)
  - `Hitch_Pintle_Socket` / `Power_Cable_Socket` (EABO hook sockets)
  - `Trailer_Hitch_Pivot` (Articulated A-frame tow hitch right behind MTVR pintle; rotates around `+Z`/Godot `+Y` during turns, detachable for EABO emplacement)
    - `GATOR_Trailer` (Single-axle IMP chassis, fenders, electronics/cooling cabinet, rear light bar & shackles)
    - `Wheel_Trailer_L` / `Wheel_Trailer_R` (Heavy off-road trailer wheels)
    - `Outrigger_FL/FR/RL/RR` (4 deployable hydraulic leveling jacks with footpads — stowed angled up in transit, vertical down when deployed)
    - `Radar_Azimuth_Pivot` (360° continuous rotating turntable platform)
      - `Radar_Elevation_Pivot` (`0°` flat horizontal stowed -> `+74°` raised operational AESA search tilt, with twin hydraulic lifting struts)
        - `GATOR_Array_Mesh` (`4.40 m × 2.25 m` AESA planar array + top IFF bar + rear cooling shrouds)
        - `Sensor_Radar_Origin` (EABO radar detection/emission hook)
  - `GATOR_Far` (Low-poly distant LOD)
