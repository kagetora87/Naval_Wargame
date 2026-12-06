# Adaptive OpFor Phase 3 — Multi-Axis TOT Strike AI & Counter-Battery vs. Blue EABO

This workflow documents Slice 4 Phase 3 (`ai/opfor/OpforStrikeCommander.cs`, Phase 3 fields in `ai/opfor/OpforRules.cs`, and fixed-coordinate OWA pad impact support in `weapons/decoys/DecoyDrone.cs` & `weapons/strike/TotScheduler.cs`).

## Core Architecture & Fog-of-War Isolation

`OpforStrikeCommander` is strictly Fog-of-War isolated:
- Reads **only** `OpforDirector.Current.Picture` (`OpforContact`, `OpforLaunchDatum`), `OpforDirector.Current.Posture`, and Red-side (`OpforRules.RedSide`) platforms (`Ship`, `Aircraft`, `NmesisVehicle`, `SwarmLauncher`).
- **Never** reads opposing-side `Ship.GlobalPosition`, `NmesisVehicle.GlobalPosition`, `Speed`, `HullState`, or ammo.
- Reuses Kill-Web Phase 5 `TotStrikePackage` and `TotScheduler` directly (`OpforStrikeCommander.Scheduler`) without duplicating launch-timing or moving-target lead math.

## 1. Salvo Sizing & Multi-Axis TOT Packaging

When `OpforDirector.Posture == OpforPosture.StrikeCommit`:
1. **Target Priority (`SelectStrikeTarget`)**: Selects the highest-priority fireable `FirmTrack` contact:
   `HighValueUnit` (CLF/Carrier) > `AirRelay` > radiating `Escort` > silent `Escort` > `EaboSite` > `Unknown`.
2. **Salvo Sizing (`ComputeRequiredSalvo`)**:
   `Ceil(EstimatedDefenseWeight * SaturationFactor)` capped by available Red launchers in range.
3. **Multi-Axis Waypoint Generation (`GenerateMultiAxisWaypoints`)**:
   - Distributes salvo round-robin across `>= 2` Red shooters whenever available.
   - Computes direct arrival azimuths at the target; if any shooter pair is separated by `< MultiAxisMinSeparationDeg` (default `45°`), generates symmetric dogleg waypoints at `MultiAxisDoglegKm` (default `8 km`) around the target so arrival legs are separated by `>= 45°`.
4. **Coordinated `TotStrikePackage`**:
   - **Precursor Wave (`ArrivalOffsetSec = -15 s`)**: Dispatched from any Red `SwarmLauncher` (`Shahed-136` OWA drones or `MALD` decoys) to soak up Blue VLS/channels ahead of the main wave.
   - **Main AShM Wave (`ArrivalOffsetSec = 0 s`)**: Synchronized `TimeOnTarget` orders from the selected Red shooters with multi-axis dogleg waypoints so missiles converge within a `<= 4 s` saturation window.

## 2. Counter-Battery vs. Blue EABO

- `SelectCounterBatteryTargets` watches `OpforPicture` for contacts with a recorded `OpforLaunchDatum` or classified as `EstimatedClass.EaboSite`.
- `PlanCounterBatteryAimpoint` returns **strictly** the recorded `LaunchDatum.ObservedOrigin` (or last observed ESM/radar fix), never the live vehicle position.
- `OpforStrikeCommander` schedules a fast `SimultaneousLaunch` `TotStrikePackage` of `Shahed-136` OWA drones (`TargetTrack = null`, `FallbackTargetPoint = padCoords`).
- `TotScheduler` sets `DecoyDrone.GroundTargetPoint = aim` for fixed-coordinate OWA drones (`!DecoySettings.IsDecoy && track == null`), causing the drone to dive onto and detonate at the recorded pad coordinates (`pad_impact`) without tracking a scooted Blue `NmesisVehicle`.

## Tuning Resource (`res://ai/opfor/opfor_rules.tres`)

Phase 3 adds the `Strike Commander & Counter-Battery` group to `OpforRules` (editable live on F1 Tuning; `Enabled = false` by default):
- `SaturationFactor` (`1.25 x`), `PrecursorArrivalOffsetSec` (`-15 s`), `PrecursorWaveCount` (`4`),
- `MultiAxisMinSeparationDeg` (`45 deg`), `MultiAxisDoglegKm` (`8 km`), `StrikeReplanCooldownSec` (`60 s`),
- `CounterBatterySalvoCount` (`2`), `CounterBatteryCooldownSec` (`45 s`).

## Verification Commands

```powershell
# Refresh opfor_rules.tres with Phase 3 fields (keeps Enabled=false)
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-fill

# Phase 3 self-test (Part A pure rules + Part B live multi-axis TOT raid & EABO counter-battery)
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-strike-selftest

# Regression suite
# --opfor-isr-selftest, --opfor-selftest, --tot-selftest, --decoy-selftest, --eabo-selftest, --tuning-selftest
```
