# Dynamic Mission Director, Trigger Zones & Patrol Routes (Slice 8 Phase 1)

Slice 8 Phase 1 extends `ScenarioDefinition` to `SchemaVersion = 2` (100% backward compatible with Slice 6 v1 JSON files) and adds spatial **`TriggerZone`**s, **`PatrolRoute`**s / merchant shipping lanes, a no-code **`MissionEvent`** (`WHEN Trigger -> IF Conditions -> DO Actions`) schema, and the deterministic pure-simulation-time **`MissionDirector`** runtime.

## Files
- `world/missions/TriggerZone.cs`: `TriggerZone` (`Id`, `Label`, `Shape` = `Circle` or `Polygon`, `Center`, `RadiusM`, `Vertices`, `ColorTag`) with pure-C# XZ `Contains(Vector3 worldPos)` (inclusive boundary & concave polygon ray-casting).
- `world/missions/PatrolRoute.cs`: `PatrolRoute` (`Id`, `Label`, `Waypoints`, `Loop`, `SpeedKn`, `AssignedUnitCallsigns`, `IsShippingLane`, `ColorTag`) that automatically seeds move/patrol/shipping-lane orders on scenario load and mid-mission `SpawnWave`, looping cleanly until a commander manual override occurs.
- `world/missions/MissionEvent.cs`: serializable ECA rule types (`MissionEvent`, `MissionTriggerSpec`, `MissionConditionSpec`, `MissionActionSpec`, `FlashSeverity`, `MissionOutcome`).
- `world/missions/MissionDirector.cs`: deterministic `Node` & pure-C# ECA engine (`Tick(double simTime)`), named boolean/integer Mission Flags (`SetFlag` / `SetIntFlag`), one-shot (`FireOnce`) & cooldown (`CooldownSec`) throttling, bounded flag-cascade evaluation, `SpawnWave`, `SendFlashTraffic`, `SetOpforDoctrine`, `SetUnitEmcon`, `ShiftWeather`, `AddOrUpdateObjective`, and `EndMission`.
- `world/scenarios/ScenarioDefinition.cs`: `CurrentSchemaVersion = 2` with optional `TriggerZones`, `PatrolRoutes`, and `MissionEvents` blocks defaulting to empty lists on v1 JSON files.
- `world/scenarios/ScenarioLoader.cs`: spawns `ScenarioRuntime.MissionDirector`, exposes `SpawnUnitWave(...)` for mid-mission reinforcements/ambushes (registering spawned units into `ScenarioRuntime`, `ObjectiveEvaluator`, and `DoctrineGrader`), and clears all state cleanly between `CoaBatchRunner` iterations.
- `world/scenarios/ObjectiveEvaluator.cs`: adds `AddOrUpdateObjective(ObjectiveSpec)` and `ForceEnd(MissionResult, string)` for mid-mission objective updates and `EndMission` actions.
- `dev/analysis/AarRecorder.cs`: logs `AarEventKind.FlashTraffic` (`VisibleInCic = true`) and `AarEventKind.MissionEventFired` (`VisibleInCic = false`, God-View review only).
- `dev/missions/MissionDirectorSelfTest.cs`: `--mission-director-selftest`.

## ECA Reference (`MissionEvent`)

### Triggers (`MissionTriggerKind`)
| Trigger | Parameters | Semantics |
|---|---|---|
| `TimeElapsed` | `ElapsedSec` | Fires once simulation clock reaches `ElapsedSec` (repeatable with `CooldownSec`). |
| `UnitEntersZone` | `ZoneId`, optional `Side`, `TargetCallsign` | Edge-triggered when a matching alive unit transitions outside -> inside `ZoneId`. |
| `UnitLeavesZone` | `ZoneId`, optional `Side`, `TargetCallsign` | Edge-triggered when a matching alive unit transitions inside -> outside `ZoneId`. |
| `UnitDetectedBySide` | `Side`, optional `TargetCallsign` | Fires when `Side` holds an active `TrackFiles` or fixed `BearingTrackFiles` contact on target. |
| `UnitDamagedOrSunk` | `TargetCallsign` / `Side`, `Threshold01` | Fires when matching unit is sunk/destroyed or its HP/operational share falls at or below `Threshold01`. |
| `SiteOperationalBelow` | `SiteId`, `Threshold01` | Fires when `TheaterSite.Operational01` drops below `Threshold01`. |
| `RoeViolated` | optional `Side` | Fires when `Missile.AnyLaunched`/`AnyImpacted` (or `NotifyRoeViolation`) records an ROE breach. |
| `FlagChanged` | `FlagName` | Fires when boolean or integer mission flag `FlagName` changes value. |
| `ManualInstructorInject` | — | Never auto-fires during `Tick`; triggered explicitly via `MissionDirector.FireManualInject(eventId)`. |

### Conditions (`MissionConditionKind`)
All conditions support `Negate = true`:
- `FlagIs(FlagName, ExpectedBool)`
- `FlagEquals(FlagName, ExpectedInt)`
- `ElapsedGreaterThan(ElapsedSec)`
- `UnitAlive(TargetCallsign)`
- `SideUnitCountInZone(Side, ZoneId, MinCount)`

### Actions (`MissionActionKind`)
- `SpawnWave(SpawnUnits, AssignPatrolRouteId)`
- `SendFlashTraffic(Headline, Body, Severity)` (`Info`, `Warning`, `Flash`)
- `SetOpforDoctrine(OpforDoctrine, EnableOpfor)`
- `SetUnitEmcon(TargetCallsign, EmconState)`
- `ShiftWeather(WeatherFile, WindSpeedMs, SeaStateOverride)`
- `SetFlag(FlagName, FlagBoolValue)` / `SetIntFlag(FlagName, FlagIntValue)`
- `AddOrUpdateObjective(Objective)`
- `EndMission(Outcome, EndReason)` (`Victory`, `Partial`, `Defeat`)

## Verification
```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --mission-director-selftest
```
Regression gate: `--scenario-selftest`, `--curriculum-selftest`, `--opfor-selftest`, `--tuning-selftest` must all exit `0`.
