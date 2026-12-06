# Kinematic BVR AAM Combat & Standoff EW Escort

Use when tuning air-to-air missile boost-sustain-coast energy profiles (`PL-15`, `PL-12`, `PL-10`, `AIM-120D`), Pitbull active seeker transition, autonomous fighter flight BVR tactics (`Commit` / `Crank` / `Notch` / `Pump`), or directional airborne standoff jamming corridors (`StandoffEwPod`). Implements Air Wing & ATO Phase 3 (`docs/specs/air_wing_ato_plan.md`).

## Files

| File | Purpose |
|---|---|
| `weapons/aam/AamSettings.cs` | `[GlobalClass]` AAM specification (`BoostDeltaVMps`, `SustainDeltaVMps`, `BaseDragCoeff`, `MaxG`, `TurnEnergyBleedPer10GSq`, `MinInterceptSpeedMps`, `PitbullRangeM`, `SeekerConeHalfDeg`, `EccmGrade`, `ModelPath`), pure `SimulateKinematicRangeM`, and F1 Tuning `IReadout` |
| `weapons/aam/{pl15,pl12,pl10,aim120d}.tres` | Shipped AAM tuning presets wiring `pl15.gltf`, `pl12.gltf`, and `pl10.gltf` |
| `weapons/aam/AamMissile.cs` | Live kinematic AAM implementing `IThreat`: inherits launcher velocity & altitude density, requires launcher radar gimbal datalink until `PitbullRangeM`, registers `EmitterBand.ActiveSeeker` in `EmitterRegistry` at Pitbull, bleeds energy during high-G turns, and defeats kinematically (`STALL_DEFEAT`) below `MinInterceptSpeedMps` |
| `aircraft/bvr/BvrFlightAi.cs` | Autonomous 1–4 jet fighter flight controller under `RoeState` (`WeaponsHold` / `WeaponsTight` / `WeaponsFree`) with manual Command-by-Negation override: executes `Commit`, `Crank` (±55° inside 60° radar gimbal), and defensive `Notch` (90° Doppler notch) / `Pump` (180° cold dash) on Pitbull RWR warning, then re-commits once threat defeats |
| `aircraft/bvr/StandoffEwPod.cs` | Directional high-power airborne jammer (`BeamHalfWidthDeg = 22°` default) for EA-18G / J-16D escorts integrating directly into `Ew.StrengthAt` / `Ew.RangeShare` and `EmitterRegistry` (`EmitterBand.Jammer`) |
| `dev/airwing/BvrSelfTest.cs` | CLI `--bvr-fill` and headless `--bvr-selftest` (Part A pure physics + Part B live 2v2 BVR duel at x8 time & StandoffEwPod search-radar corridor check) |

## Key Mechanics & Contracts

- **Boost-sustain-coast energy & altitude gain:** Launching high and fast (`10,000 m`, Mach `1.3`) yields more than `2×` the aerodynamic range of a sea-level subsonic launch via ISA density scaling $\rho(h) = e^{-h/8500}$ and inherited launcher velocity.
- **Midcourse datalink → Pitbull:** Fox-3 AAMs (`PL-15`, `PL-12`, `AIM-120D`) require the launching fighter's radar to stay within its `±60°` gimbal until `PitbullRangeM` (`18 km` / `14 km`), when the active seeker switches on and warns enemy RWR via `EmitterRegistry`.
- **Autonomous flight BVR tactics:** After firing Fox-3, fighters automatically `Crank` inside the `60°` gimbal to slow closure while keeping datalink alive. Upon detecting an incoming active seeker, flights execute a `90°` `Notch` or `180°` dash `Pump` to kinematically bleed the enemy missile below `MinInterceptSpeedMps`, then re-commit.
- **Directional standoff EW corridors:** `StandoffEwPod` projects jamming strictly within `±BeamHalfWidthDeg` (`22°`) toward enemy search/fire-control radars, shrinking detection range along the strike ingress axis while leaving radars outside the cone untouched.

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --bvr-fill
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --bvr-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airfuel-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airbase-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --cm-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --esm-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tuning-selftest
```
