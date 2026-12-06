# EABO Shoot-and-Scoot, Road Logistics & Inter-Island Shuttle

Use when tuning wheeled EABO vehicle road/off-road speeds, NMESIS counter-battery exposure and shoot-and-scoot relocation, depot canister reload, LCU/LCAC inter-island shuttles, or mountain-shoulder fixed coastal surveillance radars. Implements Theater Campaign Phase 2 (`docs/specs/theater_campaign_plan.md`).

## Files

| File | Purpose |
|---|---|
| `vehicles/eabo/EaboRules.cs` | Shared Phase 2 rules (`AutoScootAfterSalvo = false` opt-in default), road/off-road speeds, pack/reload timers, safe scoot distance, LCU/LCAC shuttle limits, fixed radar threshold/elevation/power, F1 Tuning `IReadout` |
| `vehicles/eabo/eabo_rules.tres` | Tuning resource for `EaboRules` |
| `vehicles/eabo/RoadNavigator.cs` | Cached A* polyline pathfinder over `world/Roads.cs` connecting same-island `TheaterSite` pads (`missile`, `depot`, `pier`, `base`), with off-road flat-terrain fallback |
| `vehicles/eabo/EaboShootAndScoot.cs` | Tracks `CounterBatteryExposure01` after NMESIS salvos, stows & packs (`PackTimeSec`), routes to an alternate missile pad or island `Depot`/`Pier` to reload NSM canisters from `TheaterSite.VlsStocks`, and clears exposure once `> ScootSafeDistanceM` |
| `ships/LandingCraft.cs` | Lightweight LCU (12 kn) / LCAC (35 kn) inter-island shuttle extending `Ship`, embarking 1–2 `GroundVehicleBase` units, routing around islands over open water (gated by `MaxLandingSeaState`), and disembarking onto destination island roads/pads |
| `world/theater/FixedRadarSite.cs` | Operational coastal surveillance radar bound to procedural `SiteKind.Radar` mountain shoulders, feeding `TrackFiles` via `Link16` while `Operational01 >= 0.35` and going blind immediately when damaged below threshold |
| `dev/eabo/EaboSelfTest.cs` | CLI `--eabo-fill` and headless `--eabo-selftest` (Part A pure rules + Part B live seed-11 procedural theatre at x15 time) |

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --eabo-fill
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --eabo-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --logistics-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tuning-selftest
```
