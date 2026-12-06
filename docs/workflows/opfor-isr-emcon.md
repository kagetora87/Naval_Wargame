# OpFor layered ISR, militia shadowers & Red EMCON discipline

Use when tuning or extending Red-side (OpFor) ISR datum investigation (`OpforIsrCommander`), passive civilian-hull Maritime Militia shadowers (`MilitiaShadower`), Red surface combatant standing EMCON discipline, or genuine Red blindness degradation when scouts and coastal radars are eliminated.

**Strict Fog-of-War contract:** `OpforIsrCommander` reads exclusively from Red's `OpforPicture`, Red-side scout/radar assets, and Red's `OrbitalScheduler` pass schedule. `MilitiaShadower` spots opposing ships solely via passive `Sight.Sees` (lookout/IR, never radar) or passive ESM `BearingTrackFiles`, relays noisy detections into Red `TrackFiles`, and maneuvers using Red's estimated track positions.

## The pieces

| File | What it holds |
|---|---|
| `ai/opfor/OpforRules.cs` (`res://ai/opfor/opfor_rules.tres`) | Shared Tuning-visible ISR, militia, and EMCON parameters (`LobInvestigateRangeKm`, `EstimatedBlueSamEnvelopeKm`, `ScoutReassignCooldownSec`, `PicketInvestigateSpeedKn`, `ShadowRangeKm`, `MilitiaMaxSpeedKn`, `MilitiaRelayIntervalSec`, `MilitiaRelayErrorM`, `RedLaunchEmconRangeKm`, `ManageRedEmcon`) |
| `ai/opfor/OpforIsrCommander.cs` (`OpforIsrCommander`) | Pure-C# datum prioritization (`PlanAssignments`, `ComputeInvestigationWaypoint`), live scout dispatch (`Helicopter`, `Aircraft`, `Houbei`/registered picket `Ship`), scout recall & blindness tracking (`WaitingForSatellitePass`, `SecondsUntilNextRedSatellitePass`), and Red EMCON controller (`DesiredEmconFor`, `ApplyRedEmcon`) |
| `ai/opfor/MilitiaShadower.cs` (`MilitiaShadower`) | Civilian-hull Red vessel (`cargo_ship.gltf`, `AisMode.Normal`, silent radar in `EmconState.Bravo`, speed ≤ `MilitiaMaxSpeedKn`) patrolling shipping lanes, visually/ESM spotting Blue task groups, shadowing at `ShadowRangeKm` (default 14 km), and relaying covert datalink updates into Red `TrackFiles` |
| `dev/opfor/OpforIsrSelfTest.cs` | Headless verification (`--opfor-isr-selftest`) covering Part A pure rules and Part B live units (x12 time) |

## Datum tightening (Find → Fix) & genuine blindness

- `OpforIsrCommander.PlanAssignments` filters `OpforPicture.Contacts` for `RequiresTightening` (`LobCueOnly`, `StaleFix`, `LaunchDatum`), sorts **freshest first** (tie-breaking by `IntelQuality` and class priority), and assigns the **closest available scout** to each datum's investigation waypoint.
- For positioned `Escort` / `HighValueUnit` datums, `ComputeInvestigationWaypoint` keeps the scout outside `EstimatedBlueSamEnvelopeKm` (default `24 km`, plus 2 km buffer). For bearing-only `LobCueOnly` cues, it projects `LobInvestigateRangeKm` along `LobBearingDeg` from `LobOrigin`.
- When all Red scouts are recalled/unavailable and no operational Red `FixedRadarSite` remains on Link 16, Red cannot tighten fixes (`WaitingForSatellitePass = true`), loses firm tracks as they age out, and falls back to `Reconnaissance` until the next Red `OrbitalScheduler` pass.

## Maritime Militia shadowers & Blue ROE dilemma

- `MilitiaShadower.Spawn` creates a civilian-hull Red vessel (`cargo_ship.gltf`) with `AisTransponder` in `AisMode.Normal` (`AisVesselType.Merchant` / `Fishing`), capped at `MilitiaMaxSpeedKn` (default `16 kn` < `AisSettings.MaxCivilianSpeedKn` `22 kn`), and `EmconState.Bravo` (no military search radar).
- Because it broadcasts normal civilian AIS without speed or military-ESM anomalies, Blue forces under `RoeRules.Enforced` + `WeaponsTight` see it as `Neutral` unless Blue achieves hostile PID or TAO `ForceAuthorize` — while the vessel passively spots Blue via visual/IR lookout (`Sight.Sees`) and relays `"Militia Datalink"` tracks into Red `TrackFiles` from `ShadowRangeKm` (14 km).

## Red EMCON discipline

`OpforIsrCommander.DesiredEmconFor` maps Red surface combatants (excluding passive `MilitiaShadower` hulls) to standing `EmconState`:

| Red Posture / Condition | Standing EMCON |
|---|---|
| `Reconnaissance` / `Preservation` | `EmconState.Bravo` (passive + Link 16) |
| `Stalking` | `EmconState.Charlie` (intermittent radar blink) |
| `StrikeCommit` / `Exploitation` (within `RedLaunchEmconRangeKm`) | `EmconState.Delta` (unrestricted) |
| Incoming missile defense (`ThreatPicture.Tracks.Count > 0`) | `EmconState.Delta` (immediate override) |

## Tests

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-fill          # refresh ai/opfor/opfor_rules.tres
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-isr-selftest  # Part A pure rules + Part B live units (x12)
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-selftest      # Phase 1 regression
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --emcon-selftest      # EMCON regression
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --esm-selftest        # ESM regression
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --roe-selftest        # ROE / AIS regression
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tuning-selftest     # Tuning catalog & units check
```
