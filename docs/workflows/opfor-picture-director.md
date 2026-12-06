# OpFor honest intelligence picture & director posture

Use when building or tuning Red-side (OpFor) situational awareness (`OpforPicture`), target class and AAW defense-weight estimation (`OpforContact`), or the high-level `OpforDirector` operational posture state machine (`Reconnaissance`, `Stalking`, `StrikeCommit`, `Exploitation`, `Preservation`).

**Strict Fog-of-War contract:** No class under `ai/opfor/` ever reads `Ship.GlobalPosition`, `Ship.Speed`, `HullState`, or `Ready` ammo of an opposing-side unit. Everything Red believes comes solely from `TrackFiles.Of(redSide)`, `BearingTrackFiles.Of(redSide)` (ESM, passive sonar, sonobuoys, TMA), Red `OrbitalScheduler` snapshot tracks, and Red-observed `OpforLaunchDatum` cues.

## The pieces

| File | What it holds |
|---|---|
| `ai/opfor/opfor_rules.tres` (`OpforRules`) | Master opt-in switch (`Enabled = false` by default), `RedSide`, `OpforDoctrine`, update tick interval, `FirmTrack` thresholds (`StrikeMaxErrorM`, `FirmMinTrackQuality`, `FirmMinTq`), launch-datum TTL, defense-weight parameters, and posture thresholds (`MinStrikeSalvoRatio`, `PreservationThreshold`, `ExploitationSpeedDropFraction`) |
| `ai/opfor/OpforPicture.cs` (`OpforPicture`, `OpforContact`) | Aggregates Red-only `TrackFiles`, `BearingTrackFiles`, and `OpforLaunchDatum` cues into `OpforContact` records with `IntelQuality`, inferred `EstimatedClass`, `EstimatedDefenseWeight`, `IsFireable`, and post-strike degradation cues (`ObservedSpeedDrop`, `ObservedEmitterSilentAfterStrike`) |
| `ai/opfor/OpforDirector.cs` (`OpforDirector`, `OpforPosture`, `RedForceStatus`) | Pure-C# `Evaluate(...)` state machine and live `Node` stepping `OpforPicture` + Red force inventory (`GatherRedForceStatus`) with `PostureChanged` events and F1 Tuning `IReadout` |
| `dev/opfor/OpforPictureSelfTest.cs` | Headless verification (`--opfor-selftest`) and `.tres` field filler (`--opfor-fill`) |

All rules and live `OpforDirector.Current` posture/contact summaries appear on the Tuning screen (F1) under **Ai → OpFor · Picture & Director** via `IReadout`.

## Honest OpforPicture (`IntelQuality` & `EstimatedClass`)

- **Intelligence quality tiers (`IntelQuality`):**
  - `LobCueOnly`: single passive ESM, sonar, or sonobuoy bearing cut (`BearingTrackState.BearingOnly` without a 2D fix).
  - `StaleFix`: aged satellite snapshot (`(SAR)` / `(EO)` / `ELINT`), coasting or tentative radar track, low-quality/high-error radar track (`Quality < FirmMinTrackQuality` or `Error > StrikeMaxErrorM` or `TrackQuality < FirmMinTq`), or rough/coasting cross-fix.
  - `LaunchDatum`: Red-observed opposing missile launch origin and bearing (`OpforLaunchDatum`, expires after `LaunchDatumMaxAgeSec`).
  - `FirmTrack`: non-satellite `TrackState.Firm` radar track meeting `FirmMinTrackQuality`, `StrikeMaxErrorM`, and `FirmMinTq`, OR a `CrossFixed` ESM / `FireControlSolution` TMA track with `SemiMajorM <= StrikeMaxErrorM`.
- **Inferred class (`EstimatedClass`):** Inferred strictly from radar `TrackCategory`/`TrackSize`, estimated velocity, sonar-only track tags, and `EmitterLibrary` class/platform strings into `Escort`, `HighValueUnit`, `Submarine`, `AirRelay`, `EaboSite`, or `Unknown`. Fast air tracks (`>= MissileMinSpeedMps`), active missile/decoy emitters, and confirmed `Neutral`/`Friendly` tracks are filtered out of strikeable targets.
- **Defense weight (`EstimatedDefenseWeight`):** Combines the contact's inferred class weight, military emitter bonus, and nearby supporting `Escort` coverage within `EscortSupportRadiusKm`.

## OpforDirector posture state machine (`OpforPosture`)

Evaluated cleanly in priority order:

1. **`Preservation`**: Red force combat power (`CombatPowerFraction`) or Red strike missile inventory (`StrikeInventoryFraction`) falls below `PreservationThreshold` (default `0.30`).
2. **`Exploitation`**: An observed contact marked struck (`MarkStrikeCommitted`) exhibits a post-strike `ObservedSpeedDrop` (`>= ExploitationSpeedDropFraction`, default `35%`) or `ObservedEmitterSilentAfterStrike`, while Red retains ready strike missiles.
3. **`StrikeCommit`**: At least one fireable `FirmTrack` (`IsFireable`, non-air/non-sub/non-neutral) is held and Red ready strike inventory is `>= Ceil(MinStrikeSalvoRatio * EstimatedDefenseWeight)`.
4. **`Stalking`**: At least one `LobCueOnly`, `StaleFix`, or `LaunchDatum` contact requires tightening (or a firm contact is held below required salvo ratio).
5. **`Reconnaissance`**: Default posture when no actionable Blue contacts exist in `OpforPicture`.

## Tuning & tests

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-fill       # write all fields to ai/opfor/opfor_rules.tres
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-selftest   # Part A pure rules + Part B live ships (x8) + Part C compat gate
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tuning-selftest  # verify Tuning discovery, units & save round-trip
```
