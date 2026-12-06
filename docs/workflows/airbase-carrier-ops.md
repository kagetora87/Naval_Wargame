# Airbase & Carrier Deck Operations (STOBAR / EMALS & Land Airfields)

Use when tuning land airfield or carrier deck capacities (`SpottedSlots`, `HangarCapacity`), STOBAR vs. CATOBAR/EMALS launch weight envelopes (`MaxTakeoffWeightKg`), relative Wind-Over-Deck (`MinWodKnots`), foul-deck lockouts, runway cratering cutoffs, or post-recovery turnaround pipelines. Implements Air Wing & ATO Phase 1 (`docs/specs/air_wing_ato_plan.md`).

## Files

| File | Purpose |
|---|---|
| `aircraft/airbase/AirWingRules.cs` | Shared Phase 1 rules (`EnforceFuelAndDeckOps = false` backward-compatible default), `LandAirfieldMinOperational` (`0.40`), `MaxFlightOpsSeaState` (`6`), WOD bow envelope, turnaround fuel/ordnance draw, F1 Tuning `IReadout`, and `EffectiveLogisticsTimeScale` |
| `aircraft/airwing_rules.tres` | Tuning resource for `AirWingRules` |
| `aircraft/airbase/AirbaseSettings.cs` | Per-type airbase settings (`AirbaseKind`, `SpottedSlots`, `HangarCapacity`, `ParallelTaxiways`, `MaxTakeoffWeightKg`, `MinWodKnots`, `MaxFlightOpsSeaState`, elevator/launch/recovery/foul-deck/turnaround timers) and F1 Tuning `IReadout` |
| `aircraft/airbase/land_airfield.tres` | Land airfield preset (`12` spots, `36` hangar, parallel taxiways, `95,000 kg` MTOW, `0 kn` WOD) |
| `aircraft/airbase/stobar_carrier.tres` | STOBAR carrier preset (*Liaoning*/*Shandong*: `8` spots, `24` hangar, `28,000 kg` MTOW, `25 kn` min WOD) |
| `aircraft/airbase/emals_carrier.tres` | EMALS/CATOBAR carrier preset (*Fujian*/CVN: `12` spots, `48` hangar, `40,000 kg` MTOW, `18 kn` min WOD) |
| `aircraft/airbase/SquadronEntry.cs` | Per-airframe roster entry, `AirframeState` lifecycle (`InHangar`..`Lost`), `TotalTakeoffWeightKg = Empty + InternalFuel + DropTanks + Ordnance`, and turnaround stock consumption |
| `aircraft/airbase/AirbaseController.cs` | Unified airbase state machine (`DeckState`: `Ready`, `Launching`, `Recovering`, `FoulDeck`, `Damaged`), pure `EvaluateLaunch` / `EvaluateRecovery`, live 2-ship flight launch & RTB recovery, and `TheaterSite` / `Ship` binding |
| `aircraft/FlightDeckWind.cs` | Shared true/relative wind-over-deck math including `EvaluateCarrier` (`CarrierWodReport`) for axial headwind and off-bow envelope checks |
| `dev/airwing/AirbaseSelfTest.cs` | CLI `--airwing-fill` and headless `--airbase-selftest` (Part A pure rules + Part B live seed-11 land airfield & STOBAR carrier 2-ship cycles at x15 time) |

## Key Mechanics & Contracts

- **Backward-compatibility gate:** `AirWingRules.EnforceFuelAndDeckOps` defaults to `false` in `res://aircraft/airwing_rules.tres` so existing `P-8A` and `OceanTest` scenes fly unchanged.
- **Unified engine, distinct envelopes:** `StobarCarrier` enforces `MaxTakeoffWeightKg = 28,000 kg` (clearing light CAP loadouts like `J-11B` while blocking heavy strike or fixed-wing AEW) and `MinWodKnots = 25 kn`; `CatobarEmalsCarrier` (`40,000 kg`, `18 kn`) and `LandAirfield` (`95,000 kg`, `0 kn`) permit heavier launches.
- **Foul-deck lockout vs. parallel taxiways:** Carriers (`ParallelTaxiways = false`) block launches while `Recovering` or `FoulDeck` (entering `FoulDeck` for `FoulDeckClearSec` after each trap). Land airfields (`ParallelTaxiways = true`) stagger launch/recovery at `LaunchIntervalSec` and halt fixed-wing ops when bound `TheaterSite.Operational01 < 0.40`.
- **Logistics-scaled turnaround:** Recovered aircraft enter `TurningAround` for `TurnaroundSec * EffectiveLogisticsTimeScale` (respecting `CampaignRules` `CompressedOperational` vs. `RealisticTraining`), consuming fuel and `TheaterSite.VlsStocks` (or carrier bunker/magazine stocks) before returning to `SpottedReady`.

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airwing-fill
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airbase-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --logistics-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --radar-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tuning-selftest
```
