---
name: ship-rigging-workflow
description: Standard end-to-end workflow for researching, rigging, and verifying any new combatant ship class in Naval Wargame (hull damage, mobility, sensors/ESM, illuminators/fire control, weapons, aviation/flight-deck ops, and self-tests). Use whenever wiring a new ship glTF into the game.
---

# Ship Rigging Workflow (`d:\Naval Wargame`)

Follow this checklist in order whenever rigging a new ship asset so nothing is missed across combat, damage, sensors, sound, aviation, or UI.

## 1. Asset & Real-World Research (Read-Only First)
1. **Inspect the `.gltf` node hierarchy** with Python before writing any code:
   - List all `Socket_*` empties and their `extras.mount` values (`MountModules` auto-fits these on `Ship._Ready()`).
   - List all VLS cell mouths (`VLS_*_Cell_*`) and hinged lids (`VLS_*_Lid_*` or `VLS_*_Cover_*`).
   - List radar spinners (`*_Rot`), hangar doors (`HangarDoor_*`), hangar spots (`Hangar_Spot_*`), deck spots (`Spot_*`, `Park_*`, `Lane_*`), elevators (`Elevator_*`), and built-in gun/decoy muzzles (`MG_*`, `Nulka_*`, `Decoy_*`).
   - Measure exact local `(X, Y, Z)` coordinates of hangar spots and flight-deck spots so aircraft tires sit flush and rollout paths never clip doorways or bulkheads.
2. **Research real-world specs:** displacement, top speed, tactical diameter, propulsion plants, radar suite (search + horizon + fire-control), illuminator/ICWI channel count, VLS cell count & missile mix, guns, CIWS, decoys, and embarked aircraft.
3. **Confirm plan with the user** per `d:\Naval Wargame\GEMINI.md` before editing files.

## 2. Core Ship Data Resources
- **Mobility** (`res://ships/mobility/<class>_mobility.tres`): realistic top speed (kn), accel/decel, turning circle (m), rudder time, sea-state penalty.
- **Dedicated Multi-Section Hull** (`res://ships/hulls/<class>/<class>_hull.tres` + 5–6 longitudinal section `.tres` files):
  - Map every real weapon mount, radar, illuminator, elevator, and propulsion plant (`PropulsionSystems`) to its physical section (`From`..`To` 0..1) so battle damage, fires, flooding, listing, BDA, and sinking behave authentically.
  - Set `ReserveBuoyancy`, `HullHeight`, `DamageControlTeams`, `FireFightRate`, `BreachRepairRate`, and `PumpRate` proportional to displacement.
- **Sensors & RCS** (`res://sensors/radar/sets/*.tres`, `echoes/<class>_echo.tres`, `classes/<class>_radar.tres`):
  - Configure primary air-search, horizon/sea-skimmer, and backup/nav radars with accurate mast heights.
  - Wire ESM in `ships/Ship.cs` (`ShipEsm`) so the ship participates in ELINT/ESM/EMCON.

## 3. Fire Control, Illuminators & Doppler Gates
- Register the hull class in `weapons/FireControlChannels.cs` (terminal illuminator / ICWI count, midcourse uplink count, and ESM `IlluminatorEmitterId`) and `weapons/BlindArcs.cs` (physical dish blind wedges or 360° mast radar-health gating).
- Register Area Air Defense (AAD) capability in `weapons/sm6/Sm6VlsLauncher.cs` (`PassesFireControlGeometry`) if the class performs fleet AAD (e.g., DDG-51, Type 055 Renhai); local/point-defense ships only engage threats inbound to own hull.
- Ensure every SAM resource sets `ShortName` accurately (so `NtdsOverlay` labels `HHQ-9B`, `HHQ-16B`, `SM-6 Blk IA`, `SM-2MR`, `ESSM Blk 1` correctly) and sets `SeekerProfile` (`ActiveRf` vs. `SemiActiveRf`).

## 4. Weapon Suite (`ships/<Class>WeaponSuite.cs`)
- Create a reusable static `<Class>WeaponSuite.Attach(Ship ship, Node world, ...)` class:
  - **VLS SAMs** (`Sm6VlsLauncher` with exact `CellPrefix`, `LidPrefix`, `CellStartIndex`, `CellCount`) — vertical exit, lid opening, backblast/smoke, sound.
  - **VLS / Box ASCMs** (`NsmLauncher` with `VlsCellPrefix`/`VlsCellCount` for VLS or canister muzzles) — realistic midcourse `CruiseAltitude` & `TerminalAltitude`.
  - **Naval Guns** (`NavalGun` with calibre-accurate projectile/mount/magazine `.tres`).
  - **CIWS** (`CiwsMount` with exact `MountNodeName`, `RestBearingDeg`, `MaxTrainHalfArcDeg`).
  - **Point-Defense SAMs** (`PointDefenceLauncher` for RAM / SeaRAM / HHQ-10; individual cell muzzles).
  - **Decoys / Chaff / Nulka** (`ChaffLauncher` / `NulkaLauncher`) and **Torpedoes** (`TorpedoLauncher`).
  - **Crewed Deck MGs** (`MachineGun` with `BuiltInMountName` + `ShipCrew.ManGun`).

## 5. Aviation, Clipping-Free Rollout & Wind Envelopes
- **Single/Dual-Hangar Escorts:** Add the class to `aircraft/Helicopter.cs` (`ResolveHostDeckGeometry`) using the exact measured `Hangar_Spot_*` and `Spot_*` coordinates. Always use the **2-segment L-shaped rollout/stow path** (straight aft clear of the hangar doorway, then laterally to center spot) so blades/fuselage never clip the bulkhead.
- **Large-Deck Aviation Ships (LHA/CVN/LHD):** Implement `IFlightDeckController` so `AircraftControlWindow` and `OwnShipConsole` automatically discover all embarked aircraft with separate `Roll Out / Prep` (hold on spot) vs `Launch`, furthest-out spot priority, measured flush wheel offsets, and damaged-aircraft elevator-to-hangar repair hooks.
- **Wind Envelopes:** Verify `aircraft/FlightDeckWind.cs` (`EvaluateForPlatform`) returns an accurate SHOL / STOVL wind envelope for the ship class.

## 6. Verification & Lifecycle
- Add headless checks to `dev/airwing/AirbaseSelfTest.cs` verifying: dedicated hull sections/buoyancy, illuminator/uplink counts, full weapon suite attachment & cell counts, embarked aircraft wheel contact / clipping-free rollout, and live scene lifecycle (`ClearSandboxForScenario` → relaunch).
- Run `dotnet build "d:\Naval Wargame\NavalWargame.csproj" --nologo -v q` (0 errors) and `--airbase-selftest` (100% PASS).


## Stage 7: Mandatory Weapon Accuracy, Dispersion & BMD Audit (All Future Missiles & Guns)
Every new missile or gun system rigged onto any ship MUST pass this accuracy & realism check:
- **All Missiles (`WeaponAccuracyModel`):**
  - Configure realistic `BasePhit`, `InFlightReliability` (~`0.95–0.97`), and `WarheadDudChance` (~`0.02`) in every `NsmSettings` / `BallisticMissileSettings` `.tres` resource. Never leave a missile at guaranteed 100% hit probability.
  - Ballistic / quasi-ballistic anti-ship missiles MUST use `BallisticMissile` / `BallisticVlsLauncher` with realistic `MinRangeM`, multi-stage separation, and `IsBallisticThreat = true` (BMD-only interception — CIWS, RAM, HHQ-10, ESSM, SM-2MR, and HHQ-16B have 0% intercept chance against plunging ASBMs).
- **All Gun Systems & CIWS (Mandatory Caliber Dispersion Check):**
  - **Crew-served unstabilized deck MGs (.50 cal / 7.62 mm):** `DispersionMrad ≈ 4.5`, `AimErrorMrad ≈ 6.5` (~8 mrad total). Never leave `AimErrorMrad = 0`.
  - **Stabilized autocannons (25 mm – 30 mm, e.g. Mk 38 / Mk 46):** `DispersionMrad ≈ 1.2`, `AimErrorMrad ≈ 1.8` (~2.2 mrad total).
  - **Medium & large naval deck guns (57 mm – 155 mm):** `DispersionMrad ≈ 1.0–1.2`, `AimErrorMrad ≈ 1.8–2.0` (~2.0–2.4 mrad total; ~20–24 m 1-sigma at 10 km, widened automatically by sea state).
  - **CIWS (20 mm – 30 mm):** Keep burst `Pk` realistic as last-ditch defense (20 mm: ~`0.68` subsonic / `0.22` supersonic; 30 mm high-ROF: ~`0.78` subsonic / `0.40` supersonic; **0%** vs plunging ASBMs).


## Stage 8: "No Cosmetic Systems" Design Principle (Universal System Destruction)
Every system name listed in any ship's hull section `.tres` (`Systems = PackedStringArray(...)`) MUST have a concrete gameplay impact when destroyed (never add purely cosmetic system entries):
- **Universal System Classes (handled automatically by `ShipSystemEffects`):**
  - `Bridge` / `Helm` -> 50% turn authority (aft steering), lookout disabled, gun aim penalty (`×1.35`).
  - `Steering` -> 15% emergency differential-screw turn authority.
  - `Generators*` -> 50% radar power & VLS cadence, active ECM offline.
  - `Sonar` -> disables hull active/passive sonar (`SonarSensor`).
  - `EO_Ball` -> disables EO/IR visual confirmation & widens gun aim (`×1.25`).
  - `Mk95*` / `SPG62*` / `XBandMast` / `Illuminator*` -> dynamically scales `FireControlChannels.EffectiveMaxTerminalIlluminators`.
  - All weapons (`Gun`, `Mk110`, `Mk38*`, `CIWS*`, `VLS_F`, `VLS_A`, `ESSM*`, `RAM*`, `HHQ10`, `NSM*`, `MG*`, `Chaff*`, `Nulka*`) -> hard-offline when destroyed.
  - `FlightDeck` / `Hangar` / `Hangar_P` / `Hangar_S` -> locks flight deck launches/recoveries or traps aircraft in that specific hangar bay.
- **Unique / Class-Specific Systems:**
  - `Elevator_P` / `Elevator_S` (LHA/CVN) -> routes around destroyed elevator or blocks hangar repair if both are down.
  - Any new unique system (catapults, arresting gear, well decks, submarine masts) MUST be wired to a real gameplay check and verified in self-tests.


## Stage 9: Mandatory Terminal-Maneuver Check (All Future Missiles)
Every new anti-ship or ballistic missile added to the game MUST be researched and explicitly configured for terminal maneuvers:
- **Cruise Missiles (`NsmSettings.TerminalWeave` / `AllowPopUp`):**
  - Missiles with real high-G terminal weaves (e.g., NSM, JSM, LRASM, BrahMos, P-800 Oniks, YJ-18A terminal sprint) MUST enable `TerminalWeave = true` by default (or expose it as a Fire Mission Planner option).
  - Missiles without terminal weaves (e.g., Harpoon Blk IC, Tomahawk Blk IV) keep `TerminalWeave = false` (with `AllowPopUp = true` where authentic).
- **Ballistic / Hypersonic Missiles (`BallisticMissileSettings.TerminalJinkG`):**
  - Maneuvering reentry vehicles (MaRVs, e.g., YJ-20/YJ-21, DF-21D, DF-26) MUST set realistic `TerminalJinkG` (e.g., `10–14 g`) so they execute physical evasive S-turns during reentry descent.
- **Automatic Defense Integration:** All weapons automatically report live `CurrentLateralG` into `TargetManeuverModel`, which dynamically degrades CIWS gunfire lead, RAM/HHQ-10, SAM, and AAM `Pk` against high-G weaves, crossing geometry, and pulse-Doppler beaming (while keeping IR/EO seekers immune to the Doppler notch).
