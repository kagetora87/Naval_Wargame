# Bearing-Only TMA & Sonobuoy Fields

Phase 4 of the Dark Ocean slice adds single-observer **Bearing-Only Target Motion Analysis (TMA)** and air-deployed **DIFAR / DICASS sonobuoy fields** for MH-60R and P-8A.

## Files
- Rules & solver:
  - `sensors/tma/TmaRules.cs` (`res://sensors/tma/tma_rules.tres`, F1 Tuning `IReadout`)
  - `sensors/tma/TmaSolver.cs` (observability gate + multi-start Levenberg-Marquardt damped Gauss-Newton + covariance ellipse + target-maneuver residual guard)
- Sonobuoys:
  - `sensors/sonar/SonobuoySettings.cs` (`res://sensors/sonar/sets/difar.tres`, `res://sensors/sonar/sets/dicass.tres`, F1 Tuning `IReadout`)
  - `sensors/sonar/Sonobuoy.cs` (live floating buoy, shallow/deep hydrophone depth, battery life, VHF relay to airborne `Helicopter` / `Aircraft`, pattern drop helper)
- Integration:
  - `sensors/esm/BearingTrackFiles.cs` (per-observer `TmaHistory` buffer, `BearingTrack.Tma`, opt-in `TmaFeedsTrackFiles` bridge, VHF relay resolution for `Sonobuoy` cross-fixing)
  - `aircraft/Helicopter.cs` (`SonobuoysRemaining = 25`, `DropSonobuoy`, `DropSonobuoyPattern`, `LaunchImmediateAt`)
  - `aircraft/Aircraft.cs` (`SonobuoysRemaining = 60`, `DropSonobuoy`, `DropSonobuoyPattern`)
- Selftest:
  - `dev/tma/TmaSelfTest.cs` (`--tma-fill`, `--tma-selftest`)

## Physics & Contract
1. **Observability Gate:** Before own-ship changes course by at least `MinLegCourseChangeDeg` (default 25°) and holds the second leg for `MinSecondLegSeconds` (default 30 s), range is mathematically unobservable and `TmaSolver.Solve` returns `TmaState.BearingOnly` with bearing rate $\dot{\beta}$ only.
2. **Damped Gauss-Newton TMA:** Once a 2-leg maneuver completes, `TmaSolver` estimates constant-velocity target motion $(x_r, z_r, v_x, v_z)$ and its 1-sigma covariance ellipse (`SemiMajorM`, `SemiMinorM`, `EllipseAngleDeg`), transitioning `BearingOnly → RoughSolution → FireControlSolution`. If bearing residuals spike (target zig), `TargetManeuverDetected` is set and solution quality degrades.
3. **DIFAR & DICASS Sonobuoys:**
   - `DIFAR` (passive directional, zero self-noise, omnidirectional) reports `LobCut` (`LobSource.Sonobuoy`) into `BearingTrackFiles` whenever a friendly airborne `Helicopter` or `Aircraft` with Link 16 up is within `VhfRelayRangeKm` — so 2+ DIFAR buoys automatically cross-fix via Phase 2's triangulator.
   - `DICASS` (active pinging) reports range+bearing directly into `TrackFiles`.
   - `TmaRules.TmaFeedsTrackFiles` defaults to `false` for backward compatibility.

## CLI Commands
```powershell
dotnet build NavalWargame.csproj -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path . res://dev/tuning/tuning_preview.tscn -- --tma-fill
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path . res://dev/tuning/tuning_preview.tscn -- --tma-selftest
```
