# Delegated CWC OPTASK & True WSM Submarine Comms

Theater Campaign & Logistics Phase 3 adds **Composite Warfare Commander (CWC) OPTASK** autonomous missions under Command by Negation and **True Water Space Management (WSM)** submarine communications windows.

## Files
- `ships/orders/OptaskOrder.cs`: standing mission definitions (`BarrierPatrol`, `AswProsecutionBox`, `EscortClf`, `TransitAndStage`).
- `ships/orders/OptaskExecutor.cs`: per-ship autonomous executor with Command-by-Negation override (`OverriddenByCommander`) and `ResumeOptask()`.
- `ships/wsm/WsmRules.cs` + `res://ships/wsm/wsm_rules.tres`: live-tunable F1 rules (`EnforceSubComms = false` default for backward compatibility) with `IReadout`.
- `ships/wsm/WsmZone.cs`: submarine patrol box, depth band, standing OPTASK, and scheduled broadcast cadence.
- `ships/wsm/SubmarineComms.cs`: deep-sub hard comms lockout, local passive-sonar contact buffering (`PendingContactReports`), overhead-threat safety check, scheduled broadcast windows, and one-way VLF Bell-Ringer ascent/sync cycle.
- `dev/wsm/WsmSelfTest.cs`: `--wsm-fill` and `--wsm-selftest`.

## Standing OPTASK Missions (Command by Negation)
- **`BarrierPatrol(pointA, pointB, speedKn, engageHostile)`**: paces back and forth along the barrier line, reversing within `WsmRules.WaypointTurnRadiusM` of each endpoint, and tracks confirmed hostile contacts within `EngageRangeM` (honoring `RoeEvaluator` when `RoeRules.Enforced` is active).
- **`AswProsecutionBox(bounds, searchSpeedKn)`**: patrols the box perimeter and automatically slows below cavitation speed (`CavitationSpeedKnots - AswQuietMarginKn`) when prosecuting submerged contacts.
- **`EscortClf(clfShip, screenRadiusM, screenBearingDeg)`**: maintains a protective screen station around a `ClfShip` and matches its transit/UNREP speed.
- **`TransitAndStage(destination, cruiseSpeedKn)`**: transits at fuel-optimal cruise (`FuelState.CruiseKnots` when `cruiseSpeedKn == 0`) and stops on arrival.
- **Command by Negation**: calling `Ship.OrderMoveTo`, `AppendMoveWaypoint`, `OrderPatrolBox`, or `ClearOrders` automatically sets `OptaskExecutor.OverriddenByCommander = true`, pausing autonomous control until `ResumeOptask()` is called.

## True WSM Submarine Comms
- **Hard Lockout**: when `WsmRules.EnforceSubComms == true` and `sub.CurrentDepthMeters > WsmRules.PeriscopeDepthMaxM` (20 m):
  - `SubmarineComms.TryIssueOrder(sub, order, out reason)` returns `false` (`"SUB DEEP — WSM LOCKED (NEXT WINDOW: T+MM:SS)"`).
  - `SonarSensor` routes passive sonar detections into `sub.Comms.PendingContactReports` instead of instantaneously leaking into friendly `TrackFiles` / `BearingTrackFiles`.
- **Scheduled Window & VLF Bell-Ringer**:
  - At each scheduled `BroadcastIntervalSec * LogisticsTimeScale` window, or after `SubmarineComms.SendVlfBellRinger(sub, queuedOrder)` (`VlfAckDelaySec * LogisticsTimeScale`), the sub verifies no hostile surface ship is within `OverheadThreatClearRadiusM` (4500 m).
  - If clear, it ascends to `PeriscopeSyncDepthM` (15 m — exposing its mast to `RadarEcho`!), flushes `PendingContactReports` into `TrackFiles`, pulls any queued `PendingOrder` onto `OptaskExecutor`, holds for `BroadcastWindowSec * LogisticsTimeScale`, and dives back to `PatrolDepthBelowLayerM` (140 m).

## Verification
```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --wsm-fill
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --wsm-selftest
```
Regression gate: `--eabo-selftest`, `--logistics-selftest`, `--radar-selftest`, `--tuning-selftest` must all exit `0`.
