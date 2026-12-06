# Expendable RF decoys (MALD), OWA drone swarms & threat-cost WTA

Use when launching MALD-style expendable RF decoys or staggered One-Way Attack (OWA) saturation drone waves, when tuning decoy discrimination ranges and warheads, or when working with Threat-Cost Weapon-Target Allocation (`ThreatCategory.DroneOrDecoy` and `ThreatPriorityScore`).

## The pieces

| File | What it holds |
|---|---|
| `weapons/decoys/DecoyDroneSettings.cs` | `[GlobalClass]` tuning resource (`IReadout`) with flight kinematics, actual vs. emulated RCS, `DiscriminateRangeKm`, RF emulator power/gain, and warhead parameters |
| `weapons/decoys/mald.tres` | subsonic (~289 m/s / M0.85) unarmed RF decoy (`ExplosionUnits = 0`) with 10 m² RF signature emulator and 18 km discrimination range |
| `weapons/decoys/owa_drone.tres` | slow (~59 m/s / 115 kn), low-altitude (60 m), low-RCS (0.05 m²) OWA drone with 0.12-unit soft superstructure/radar warhead |
| `weapons/decoys/DecoyDrone.cs` | airborne `Node3D` implementing `IThreat`: waypoint + terminal flight, lightweight procedural mesh/trail FX, `RadarEcho` attachment, `EmitterRegistry` registration (`mald_rf`), and close-in/visual discrimination (`IsDiscriminatedBy`) |
| `weapons/decoys/SwarmLauncher.cs` | staggered wave launcher (4–20 drones, configurable `LaunchIntervalSec`, `AzimuthSpreadDeg`, `AltitudeMinM..AltitudeMaxM`, `LateralSpacingM`) via `OrderWave` or immediate `SpawnWaveInFlight` |
| `weapons/doctrine/ThreatLibrary.cs` | `ThreatCategory.DroneOrDecoy` (`speed < 95 m/s && alt < 500 m` or discriminated MALD), `ClassifyThreat`, `ThreatSeverityWeight`, and `ThreatPriorityScore(IThreat, Ship)` |
| `weapons/doctrine/UnitDoctrine.cs` | `WeaponSystemKind.NavalGun`, default `DroneOrDecoy` rules across presets routing to Naval Gun / SeaRAM / CIWS while holding SM-6 |
| `dev/decoys/DecoySelfTest.cs` | headless verification (`--decoy-selftest`) and `.tres` field filler (`--decoy-fill`) |

Both `.tres` files appear on the Tuning screen (F1) under **Weapons** with live `IReadout` summaries.

## Decoy discrimination & threat-cost WTA

- **MALD signature emulation:** Beyond `DiscriminateRangeKm` (and without visual/IR sight), a MALD presents `EmulatedCrossSectionM2` (10 m²) on its `RadarEcho`, radiates `"mald_rf"` in `EmitterRegistry`, and classifies as `ThreatCategory.Subsonic`. Once inside `DiscriminateRangeKm` (or optically sighted), `IsDiscriminatedBy` flips true, revealing `ActualCrossSectionM2` (0.15 m²) and reclassifying it as `DroneOrDecoy`.
- **Threat-Cost WTA:** Default presets in `ShipDoctrineController.BuildDefaultPresets()` omit `Sm6` from `DroneOrDecoy` and route slow OWA drones / discriminated decoys to `NavalGun`, `SeaRam`, and `Ciws` (`SalvoPolicy.ShootLookShoot`).
- **Priority scoring:** `ThreatLibrary.ThreatPriorityScore(threat, ship) = (1 / TTI) * ThreatSeverityWeight` (`HighDiver = 5.0`, `Supersonic = 3.0`, `Subsonic = 1.5`, `DroneOrDecoy = 0.25`). `Sm6VlsLauncher` sorts enforced engagements by descending score so channel-limited escorts engage supersonic AShMs ahead of slow drones.

## Adding things & tests

- **New decoy/drone variant:** copy `mald.tres` or `owa_drone.tres`, set `DisplayName` / `ShortName` and flight/RCS/warhead fields, then run `-- --decoy-fill`.
- **Headless verification:**

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --decoy-selftest   # exit 1 on failure
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --decoy-fill       # write all fields to weapons/decoys/*.tres
```

- **Part A (Rules):** `ThreatLibrary.ClassifyCategory` separation, MALD emulated vs. discriminated RCS (range & visual/IR), and `ThreatPriorityScore` ranking supersonic sea-skimmers ahead of closer slow drones.
- **Part B (Live Engagement, x8 time):** Blue DDG-51 under `Standard AAW` vs. 8-drone OWA wave + 2 supersonic AShMs: SM-6 engages both supersonics and holds fire on all 8 drones while CIWS engages the drone wave.
- **Part C (Integration):** MALD `EmitterRegistry` (`mald_rf`) + emulated `RadarEcho` + range discrimination transition, and staggered `SwarmLauncher.OrderWave`.
