# Aircraft Fuel, Modular Loadouts & Aerial Refueling (AAR)

Use when tuning aircraft fuel endurance, afterburner burn multipliers, detachable external drop tanks, modular mission `.tres` loadouts, dynamic Joker/Bingo RTB thresholds, or orbiting AAR tanker tracks (`TankerController`). Implements Air Wing & ATO Phase 2 (`docs/specs/air_wing_ato_plan.md`).

## Files

| File | Purpose |
|---|---|
| `aircraft/loadouts/AircraftLoadout.cs` | Modular `[GlobalClass]` loadout resource configuring mission role (`Barcap`, `MaritimeStrike`, `SeadEw`, `Tanker`, `AewCec`, `AswMaritime`), pylon weapons, external drop tanks (`ExternalFuelKg`, `DropTankDryKg`, `DropTankDragFactor`), EW pod flag, AEW radar override, `TotalTakeoffWeightKg`, STOBAR fuel-trim helper (`MaxInternalFuelFor`), and F1 Tuning `IReadout` |
| `aircraft/loadouts/*.tres` | Shipped presets: `j11_barcap.tres`, `jh7_maritime_strike.tres` (`jh7_tank.gltf` + `yj83`), `h6k_yj12_strike.tres`, `p8_asw_maritime.tres`, `sead_ew_escort.tres`, `tanker_buddy.tres`, `aew_cec_relay.tres` |
| `aircraft/AirFuelState.cs` | Pure-C# fuel endurance state tracking `InternalFuelKg`, `ExternalFuelKg` (drains external tanks first; `JettisonDropTanks()` sheds weight & drag), `CruiseBurnKgPerMin`, `AfterburnerMultiplier` (`4.2x`), `TransitSpeed` vs. `DashSpeed`, dynamic `ComputeBingoFuelKg` (`+ ReserveFuelMargin` 15%), `JokerFuelKg` (`1.25x` Bingo), and `JokerReached` / `BingoReached` events |
| `aircraft/aar/TankerController.cs` | Orbiting AAR tanker controller flying a racetrack orbit carrying `OffloadFuelKg`, transferring fuel inside `AarHookupRadiusM` (`400 m`) when altitude and speed match, and forcing dependent aircraft to recompute Bingo RTB immediately if shot down, dry, or at tanker Bingo |
| `aircraft/Aircraft.cs` | Wires `AirFuelState`, `AircraftLoadout`, afterburner speed selection, tanker intercept/formation hookup, and automatic Bingo RTB (gated by `AirWingRules.EnforceFuelAndDeckOps = false` default) |
| `dev/airwing/AirFuelSelfTest.cs` | CLI `--airfuel-fill` and headless `--airfuel-selftest` (Part A pure rules + Part B live strike flight hitting Joker, topping off at orbiting `TankerController`, extending reach, and Bingo-RTBing after tanker is shot down at x15 time) |

## Key Mechanics & Contracts

- **Backward-compatibility gate:** Fuel burn, speed overrides, and automatic Bingo RTB on `Aircraft` activate only when `AirWingRules.EnforceFuelAndDeckOps == true` (`res://aircraft/airwing_rules.tres` ships with `false`).
- **External tanks & afterburner:** External drop tanks drain before internal fuel; jettisoning tanks removes both dry tank weight and `DropTankDragFactor` cruise burn penalty. Engaging afterburner increases speed from `TransitSpeedKn` to `DashSpeedKn` at `AfterburnerMultiplier` (`4.2x`) burn.
- **STOBAR weight & fuel trim:** `SquadronEntry.FromLoadout` feeds `AircraftLoadout.TotalTakeoffWeightKg` into Phase 1's `AirbaseController.EvaluateLaunch`. Heavy strike+tank loadouts like `jh7_maritime_strike.tres` (`28,400 kg`) exceed `StobarCarrier` (`28,000 kg`) until internal fuel is trimmed (`MaxInternalFuelFor`) or drop tanks are omitted.
- **Dynamic Joker/Bingo & AAR:** `BingoFuelKg` scales dynamically with distance back to `HomeAirbase` plus `ReserveFuelMargin` (`15%`), with `JokerFuelKg = 1.25 × BingoFuelKg`. Reaching Bingo automatically diverts to a closer available friendly `TankerController` if one is in range with offload fuel; losing the tanker immediately triggers Bingo recomputation and RTB.

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airfuel-fill
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airfuel-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --airbase-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --logistics-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tuning-selftest
```
