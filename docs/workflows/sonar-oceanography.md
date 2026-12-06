# Deep acoustic oceanography & passive sonar LOB output

Use when tuning ocean acoustic propagation (sea-state ambient noise, shipping noise floor, thermocline layer loss, surface sound ducts, deep-water convergence zones), towed-array turn stabilization, or the opt-in passive bearing-only LOB bridge into `BearingTrackFiles`.

## The pieces

| File | What it holds |
|---|---|
| `sensors/sonar/sonar_rules.tres` (`SonarRules`) | thermocline depth & layer loss, spherical→cylindrical transition, Thorp absorption, Wenz sea-state & shipping ambient noise, surface duct parameters, deep-water convergence zone rings, towed-array stabilization thresholds & settle time, hydrostatic cavitation onset, stern baffles, and opt-in `PassiveSonarBearingOnly` (`false` by default) + live Tuning `IReadout` |
| `sensors/sonar/SonarModel.cs` | pure sonar equations (`EffectiveAmbientNoiseDb`, `ShippingNoisePenaltyDb`, `SurfaceDuctGainDb`, `ConvergenceZoneGainDb`, `StepTowedArrayStability`, `TransmissionLossDb`, `CavitationSpeedKnots`, `Evaluate`) |
| `sensors/sonar/SonarSensor.cs` | per-vessel sonar node tracking live yaw rate and `TowedArrayStability01`, computing local shipping noise and water depth, enforcing EMCON on active pings, and routing passive detections to `TrackFiles` or `BearingTrackFiles` |
| `dev/sonar/SonarSelfTest.cs` | headless test (`--sonar-selftest`) and `.tres` field filler (`--sonar-fill`) |

## Acoustic environment rules

- **Dynamic ambient noise (Wenz curve):**
  `EffectiveAmbientNoiseDb = AmbientNoiseDb + Conditions.SeaState * SeaStateNoiseDbPerStep + ShippingNoiseDb`.
  `ShippingNoiseDb` sums nearby non-sunk surface vessels (`Ship.All` within `ShippingNoiseRadiusKm`, excluding self) incoherently in the power domain against the sea-noise floor, capped at `ShippingNoiseMaxPenaltyDb`.
- **Surface ducting:** When both listener and target are shallower than `ThermoclineDepthMeters` and `Conditions.SeaState <= MaxDuctSeaState` (default `4`), transmission loss receives a `SurfaceDuctGainDb` bonus ramping in beyond `SpreadingTransitionMeters`. Rough seas (`> MaxDuctSeaState`) break the duct.
- **Convergence Zones (CZs):** In deep water (`waterDepth >= CzMinWaterDepthMeters`, default `3500 m`; open ocean away from islands defaults to `4000 m`), periodic annular focus rings centered at `k * CzRangeKm` (`k = 1, 2, 3`, default `55 km`) with Gaussian width `CzHalfWidthKm` (`3.5 km`) subtract up to `CzGainDb` (`14 dB`) from transmission loss.
- **Towed-array turn stabilization:** `SonarSensor.TowedArrayStability01` (0..1) decays toward `0` while `|yawRate| > TowedArrayTurnThresholdDegPerSec` (`0.6 deg/s`) or `speedKn > TowedArrayMaxSpeedKn` (`18 kn`), and recovers linearly over `TowedArraySettleSeconds` (`90 s`) once steady. Effective towed-array DI bonus scales by `TowedArrayStability01` and stern-baffles attenuation scales by `1 - TowedArrayStability01`.
- **Opt-in passive bearing-only output (`PassiveSonarBearingOnly`):** Default `false` for backward compatibility. When `true`, passive-only detections (`!res.ActiveHit`) report a `LobCut` (`LobSource.PassiveSonar`) into `BearingTrackFiles` without leaking range into `TrackFiles`; active hits (`res.ActiveHit`) continue reporting range+bearing into `TrackFiles` and trigger `CounterDetected` on the target.

## Tests

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --sonar-selftest   # exit 1 on failure
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --sonar-fill       # write all fields to sensors/sonar/*.tres
```
