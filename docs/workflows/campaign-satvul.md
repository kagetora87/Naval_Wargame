# Dual-Mode Campaign Persistence & SATVUL Satellite ISR

Theater Campaign & Logistics Phase 4 adds **Dual-Mode Campaign Persistence** (`CompressedOperational` vs. `RealisticTraining`) with JSON cross-sortie save/load and **Space-Based ISR / Satellite Vulnerability (SATVUL)** pass scheduling.

## Files
- `world/campaign/CampaignRules.cs` + `res://world/campaign/campaign_rules.tres`: dual-mode pacing (`CompressedOperational` vs. `RealisticTraining`), `EffectiveTimeScale`, and between-sortie shipyard/VLS/depot rates (`IReadout`).
- `world/campaign/CampaignState.cs`: JSON serializer/deserializer (`Capture`, `AdvanceBetweenSorties`, `Apply`, `ToJson`/`FromJson`, `SaveToFile`/`LoadFromFile`).
- `sensors/satvul/SatvulRules.cs` + `res://sensors/satvul/satvul_rules.tres`: orbital ISR constellation rules (`Enabled = false` default for backward compatibility) with `IReadout`.
- `sensors/satvul/OrbitalScheduler.cs`: Blue/Red SAR, EO, and ELINT constellations, `UpcomingPasses(side, lookaheadSec)` SATVUL window predictor, and live overhead sweep reporting low-TQ snapshot tracks into `TrackFiles`.
- `dev/campaign/CampaignSelfTest.cs`: `--campaign-fill` and `--campaign-selftest`.

## Dual-Mode Campaign Persistence
- **`CampaignMode.CompressedOperational`** (default `CompressedTimeScale = 0.15`): accelerates shipyard repairs, VLS reloads, depot replenishment, and orbital revisit periods for 1–6 hour operational sessions.
- **`CampaignMode.RealisticTraining`** (`RealisticTimeScale = 1.0`): 1:1 real-world timelines persisted across chained multi-day sorties.
- **`CampaignState.Capture(tree)`** records `Seed`, `CampaignClockHours`, every `TheaterSite` (`Hp`, `Operational01`, `FuelTons`, `VlsStocks`), and every unit's `FuelTons`, expended `Sm6`/`Nsm`/torpedo counts, `HullState` section HP/destroyed flags, down systems, and shipyard repair hours remaining.
- **`CampaignState.AdvanceBetweenSorties(hours)`** advances the clock and simulates off-screen intact depot fuel replenishment, docked ship fuel top-off, docked Pier/Shipyard VLS cell reload, and Shipyard permanent/temporary hull repairs.
- **`CampaignState.Apply(tree)`** restores captured site and unit states cleanly into the next sortie scene.

## Space-Based ISR & SATVUL Windows
- **SAR (`SatelliteSensorKind.Sar`)**: all-weather radar imaging that sees through night and cloud/storm, degraded gently by rough sea clutter above Sea State 4.
- **EO (`SatelliteSensorKind.Eo`)**: high-resolution optical imaging blocked by night (`Conditions.Light < EoMinLight01`) or low-visibility weather (`Visibility < EoMinVisibilityKm`, e.g. fog/rain/storm).
- **ELINT (`SatelliteSensorKind.Elint`)**: detects only active RF emitters in `EmitterRegistry` (radiating ships and operational `FixedRadarSite` installations)—completely defeated by `EMCON Alpha`.
- **`OrbitalScheduler.UpcomingPasses(side, lookaheadSec)`**: returns the sorted SATVUL Window List so planners can go dark, disperse, or shelter under weather before an enemy pass arrives.

## Verification
```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --campaign-fill
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --campaign-selftest
```
Regression gate: `--wsm-selftest`, `--eabo-selftest`, `--logistics-selftest`, `--radar-selftest`, `--tuning-selftest` must all exit `0`.
