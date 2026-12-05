# White Shipping Feeder Container Ship & Detachable ISO Containers — Asset Spec

## Overview
Civilian "white shipping" feeder container ship (`assets/ships/cargo_ship/cargo_ship.gltf`) modeled after the MV *Husky Runner* class (`ref1..ref4`), paired with 6 standalone, modular, physics-ready 40-ft ISO shipping container assets (`assets/props/containers/container_*.gltf`) designed to sit on deck bays and detach/tip/fall as independent falling objects if the ship lists or founders.

## Coordinate Convention (Matching `ddg51.gltf`)
- Blender `+Y` bow forward, `+X` starboard, `Z = 0.000 m` **design waterline** → Godot `-Z` bow forward, `+X` starboard, `Y = 0.000 m` waterline.

## 1. Detachable 40-ft ISO Shipping Containers (`assets/props/containers/`)
- **Files:** `container_red.gltf`, `container_blue.gltf`, `container_navy.gltf`, `container_white.gltf`, `container_green.gltf`, `container_orange.gltf`
- **Exact 1:1 Dimensions:** `12.19 m L × 2.44 m W × 2.59 m H`
- **Origin:** Bottom-center (`Z = 0.000 m` in Blender → `Y = 0.000 m` in Godot) for clean tier stacking (`tier * 2.59 m`) and `BoxShape3D(2.44, 2.59, 12.19)` `RigidBody3D` detachment.
- **Details:** Corrugated steel side/roof normal & albedo PBR maps (1024×1024), 8 cast-steel ISO corner twist-lock castings, rear double cargo doors with vertical steel locking bars, weathered maritime paint & line markings.

## 2. Feeder Container Ship (`assets/ships/cargo_ship/cargo_ship.gltf`)
- **Dimensions:** `138.0 m LOA × 22.6 m Beam × 32.5 m Mast Height` (`7.8 m` draft below waterline, `5.8 m` freeboard).
- **Hull & Running Gear:** Bulbous bow, oxide-red antifouling below waterline (`Z < 0`), maritime blue freeboard with white bow-thruster/draft marks & stern `HUSKY RUNNER / LONDON`, sculpted transom, articulated 4-blade bronze `Propeller` & red `Rudder`.
- **Forecastle:** Raised bow deck (`Z = +8.6 m`), yellow forward mast, twin yellow anchor windlasses/mooring winches, anchor pockets.
- **Cargo Deck (`Z = +7.4 m` hatch covers):** 7 longitudinal 40-ft container bays (`Cargo_Bay_1`..`Cargo_Bay_7`, `Y = -36.5 .. +41.5 m`, 7 transverse rows `X = -7.62 .. +7.62 m` at `2.54 m` pitch, 2–5 tiers high) with steel hatch coamings and cell-guide stanchions.
- **Aft Superstructure:** Multi-deck white accommodation block, cantilevered bridge wings, framed dark-tinted bridge windows, black funnel with twin orange exhaust pipes (`Exhaust_Funnel`), radar mast + SATCOM radome, yellow aft provision cranes, and bright-orange free-fall stern lifeboat on its launching ramp.
- **LOD:** `CargoShip_Far` (`~320 tris`).
