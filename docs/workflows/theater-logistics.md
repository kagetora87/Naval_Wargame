# Theater Logistics, Operational Sites, Fuel Endurance & UNREP

Use when tuning procedural site health/stocks, road-linked depot throughput penalties, speed-cubed fuel endurance, CLF underway replenishment (UNREP), or Pier/Shipyard VLS reload & hull repair. Implements Theater Campaign Phase 1 (`docs/specs/theater_campaign_plan.md`).

## Files

| File | Purpose |
|---|---|
| `ships/logistics/LogisticsRules.cs` | Shared Phase 1 rules (`EnforceFuelAndAmmo = false` default for backward compatibility), `LogisticsTimeScale`, site HP/stock defaults, class fuel curves, UNREP limits, Pier/Shipyard reload & repair rates, F1 Tuning `IReadout` |
| `ships/logistics/logistics_rules.tres` | Tuning resource for `LogisticsRules` |
| `ships/logistics/FuelState.cs` | Pure-C# speed-cubed fuel endurance model (`burn(v) = HotelLoad + CruiseBurn * (v / CruiseKnots)^3`), `HoursRemaining`, `RangeRemainingNm`, empty-tank 0 kn immobilization when `EnforceFuelAndAmmo` is enabled |
| `ships/logistics/ClfShip.cs` | CLF replenishment ship controller (`TaoOiler` / `TakeDryCargo`), cargo fuel/stores stocks, simultaneous station tracking, and `ClfShip.Spawn` |
| `ships/logistics/UnrepController.cs` | Station-keeping alongside CLF, pure-math `EvaluateConditions`, fuel & non-VLS store transfers, combined radar/acoustic signature boosts while rigged, immediate breakaway on hard maneuvers or Sea State > `UnrepMaxSeaState`, plus moored Pier VLS reload & Shipyard hull repair |
| `world/theater/TheaterSite.cs` | Operational COG wrapper around `TerrainGenerator.Site` (`Hp`, `MaxHp`, `Operational01`, `FuelTons`, `VlsStocks`, `RepairCapacity`, navigable `DockPos`, blast attrition) |
| `world/theater/TheaterSiteRegistry.cs` | Subscribes to `Blasts.Occurred` within `SiteRadiusM`, builds road-graph connectivity from `Roads` between `Depot` and same-island `Pier`/`Missile` sites (`DepotLossPenalty`), and manages `Shipyard` repair slots |
| `dev/logistics/LogisticsSelfTest.cs` | CLI `--logistics-fill` and headless `--logistics-selftest` (Part A pure math + Part B live DDG-51 / T-AO / seed-11 procedural `Pier` & `Shipyard` at x20 time) |

## Backward Compatibility & Key Mechanics

- **Opt-in gate:** `LogisticsRules.EnforceFuelAndAmmo` defaults to `false` so existing scenes and selftests never run out of fuel unexpectedly.
- **Operational COGs:** `TerrainWorld.Generate()` populates `TheaterSiteRegistry.EnsureFor(this)` for every procedural site (`base`, `harbour`, `depot`, `shipyard`, `pier`, `radar`, `missile`). Detonations via `Blasts.Occurred` within `SiteRadiusM` reduce `Operational01` and destroy proportional fuel and VLS stocks; destroying a road-connected `Depot` cuts island reload throughput by `DepotLossPenalty` (default −75%).
- **CLF UNREP vs Pier VLS Reload:** Underway replenishment transfers fuel (`FuelTransferTonsPerMin`) and non-VLS stores (chaff, Nulka, gun/CIWS rounds) while boosting combined `RadarEcho.SignatureMultiplier` and `SonarEcho.ExtraNoiseDb`. Expended Mk 41 VLS cells (`Sm6VlsLauncher`, `NsmLauncher`) and heavyweight torpedoes reload only when moored within `PierDockRadiusM` of an operational friendly `Pier` or `Shipyard`; `HullState` section/system damage repairs at `Shipyard` slots.

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --logistics-fill
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --logistics-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tuning-selftest
```
