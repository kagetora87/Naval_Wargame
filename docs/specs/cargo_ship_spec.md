# White Shipping Feeder Container Ship & Detachable ISO Containers — Asset Spec

## Overview
Civilian "white shipping" feeder container ship (`assets/ships/cargo_ship/cargo_ship.gltf`) modeled after the MV *Husky Runner* class (`ref1..ref4`), paired with:
- **6 standalone, modular, physics-ready 40-ft ISO shipping container assets** (`assets/props/containers/container_*.gltf`) designed to sit on deck bays and detach/tip/fall as independent falling objects if the ship lists or founders.
- **6 merchant hull color variants** (swappable at runtime on `Cargo_HullBlue` with zero geometry duplication).
- **20 stern nameplate decal textures** (`nameplate_01.png` .. `nameplate_20.png`) paired with a **machine-readable AIS & Visual-ID Registry** (`assets/ships/cargo_ship/cargo_ship_registry.json`) linking each vessel's painted stern name/homeport to its AIS Name, Flag, IMO, MMSI, Callsign, and Hull Color.

## Coordinate Convention (Matching `ddg51.gltf`)
- Blender `+Y` bow forward, `+X` starboard, `Z = 0.000 m` **design waterline** → Godot `-Z` bow forward, `+X` starboard, `Y = 0.000 m` waterline.

## 1. Detachable 40-ft ISO Shipping Containers (`assets/props/containers/`)
- **Files:** `container_red.gltf`, `container_blue.gltf`, `container_navy.gltf`, `container_white.gltf`, `container_green.gltf`, `container_orange.gltf`
- **Exact 1:1 Dimensions:** `12.19 m L × 2.44 m W × 2.59 m H`
- **Origin:** Bottom-center (`Z = 0.000 m` in Blender → `Y = 0.000 m` in Godot) for clean tier stacking (`tier * 2.59 m`) and `BoxShape3D(2.44, 2.59, 12.19)` `RigidBody3D` detachment.
- **Details:** Corrugated steel side/roof normal & albedo PBR maps (1024×1024), 8 cast-steel ISO corner twist-lock castings, rear double cargo doors with vertical steel locking bars, weathered maritime paint & line markings.

## 2. Feeder Container Ship (`assets/ships/cargo_ship/cargo_ship.gltf`)
- **Dimensions:** `138.0 m LOA × 19.6 m Beam × 34.2 m Mast Height` (`7.8 m` draft below waterline, `5.8 m` freeboard).
- **Hull & Running Gear:** Smooth parabolic flared bow with raked stem, oxide-red antifouling below waterline (`Z < 0`), welded steel freeboard with white draft marks & stern nameplate (`CargoShip_Nameplate`), contoured transom, articulated 4-blade bronze `Propeller` & red `Rudder`.
- **Forecastle:** Raised bow deck (`Z = +8.6 m`), perimeter bulwark, yellow forward mast, twin yellow anchor windlasses/mooring winches, anchor chains & pockets.
- **Cargo Deck (`Z = +7.4 m` hatch covers):** 7 longitudinal 40-ft container bays (`Cargo_Bay_1`..`Cargo_Bay_7`, 7 transverse rows `X = -7.62 .. +7.62 m` at `2.54 m` pitch, 2–5 tiers high) with steel hatch coamings and transverse lashing bridges.
- **Aft Superstructure:** Multi-deck white accommodation block, open aft mooring gallery, cantilevered bridge wings, framed dark-tinted bridge windows, black funnel with twin orange exhaust pipes (`Exhaust_Funnel`), lattice radar/SATCOM mast, yellow aft provision cranes, port rescue boat, and bright-orange free-fall stern lifeboat on its launching ramp.
- **LOD:** `CargoShip_Far` (`36 tris`, shares `Cargo_HullBlue` so hull color swaps apply automatically at RTS zoom!).

## 3. Hull Color Variants, 20 Stern Nameplates & AIS/ID Registry
- **Registry File:** `res://assets/ships/cargo_ship/cargo_ship_registry.json`
- **Runtime Material Swap Targets:**
  - **Hull Color (`Cargo_HullBlue`):** Present on `CargoShip_Hull` and `CargoShip_Far` (slot `0`). Duplicate the `StandardMaterial3D` per spawned ship instance and set `AlbedoTexture` to one of the 6 welded-steel albedos below (they share the exact same `cargo_hull_normal.png` and `cargo_hull_orm.png`):
    - `blue`: `res://assets/ships/cargo_ship/textures/cargo_hull_blue_albedo.png` (Maritime Blue)
    - `navy`: `res://assets/ships/cargo_ship/textures/cargo_hull_navy_albedo.png` (Deep Navy)
    - `black`: `res://assets/ships/cargo_ship/textures/cargo_hull_black_albedo.png` (Merchant Black)
    - `green`: `res://assets/ships/cargo_ship/textures/cargo_hull_green_albedo.png` (Evergreen Green)
    - `red`: `res://assets/ships/cargo_ship/textures/cargo_hull_red_albedo.png` (Crimson Oxide)
    - `grey`: `res://assets/ships/cargo_ship/textures/cargo_hull_grey_albedo.png` (Slate Merchant)
  - **Stern Nameplate (`Cargo_SternName`):** Single-material decal mesh `CargoShip_Nameplate`. Duplicate its `StandardMaterial3D` per spawned ship instance and set `AlbedoTexture` to `vessel.nameplate_texture_path` (`res://assets/ships/cargo_ship/textures/nameplates/nameplate_01.png` .. `nameplate_20.png`).
- **20 AIS / Visual-ID Vessels (`vessels[]` in `cargo_ship_registry.json`):** Each record provides `id`, `name`, `homeport`, `flag`, `flag_name`, `imo`, `mmsi`, `callsign`, `ais_ship_type` (`70`), `default_hull_color`, `hull_albedo_path`, and `nameplate_texture_path` so the Gameplay Thread can pick a random vessel at spawn, apply its painted stern name + hull color (or override the hull color independently), and populate AIS/PID telemetry with the exact matching identity.
