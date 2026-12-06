# Fight-Hurt Ship Systems (Power, Chilled Water & Priority-Policy DC)

Use when tuning shared ship services, load-shedding policies, Repair Locker triage priorities, magazine boundary cooling / cook-off, or list/trim combat penalties. Implements Kill-Web Phase 4 (`docs/specs/kill_web_plan.md`).

## Files

| File | Purpose |
|---|---|
| `weapons/damage/rules/FightHurtRules.cs` | Shared Fight-Hurt rules (`Enabled = false` default for backward compatibility), Power/CW demand shares, locker defaults, magazine heat/cook-off rates, list limits, F1 Tuning `IReadout` |
| `weapons/damage/rules/fight_hurt_rules.tres` | Tuning resource for `FightHurtRules` |
| `ships/hulls/DcPolicy.cs` | `DcPolicy` (`Standard`, `FightThrough`, `SaveTheShip`), `LoadShedPolicy` (`CombatFirst`, `MobilityFirst`, `Balanced`), `DcTaskKind`, `DcAssignment`, and pure-C# `DcAllocator` |
| `ships/hulls/ShipServices.cs` | Pure-C# `PowerCapacity01` / `ChilledWaterCapacity01` supply calculation, automatic load-shedding allocator, list/trim combat penalties, `CookOffRisk01` |
| `ships/hulls/HullState.cs`, `ShipDamage.cs`, `ships/Ship.cs` | Runs `DcAllocator` and `ShipServices` inside `HullState.Step(dt)` when `FightHurtRules.Enabled == true`; publishes `RadarPowerFactor`, `VlsCadenceFactor`, `AecmPowerAvailable`, `ListDeg`, `FlightDeckLockedByList`, `GunListSpreadFactor`, `CookOffRisk01` on `Ship` |
| `sensors/radar/ShipRadar.cs`, `weapons/sm6/Sm6VlsLauncher.cs`, `weapons/ew/Jammer.cs`, `weapons/gun/NavalGun.cs`, `aircraft/FlightDeckWind.cs` | Combat consumer hooks respecting degraded ship services and flight-deck list locks |
| `dev/damage/FightHurtSelfTest.cs` | CLI `--fighthurt-fill` and headless `--fighthurt-selftest` (Parts A & B) |

## Standing Policies (Zero Locker Micromanagement)

- **`LoadShedPolicy`:**
  - `CombatFirst`: SPY Radar + VLS first; sheds AECM, then caps propulsion speed.
  - `MobilityFirst`: Propulsion + VLS first; caps SPY Radar to reduced-power factor (`MobilityFirstRadarCap`, default `0.55`) and sheds AECM.
  - `Balanced`: scales all consumers proportionally to available capacity.
- **`DcPolicy`:**
  - `Standard`: `BoundaryCoolMagazine > Dewater > FightFire > RepairCombatSystem > RepairPropulsion`
  - `FightThrough`: `BoundaryCoolMagazine > RepairCombatSystem > FightFire > Dewater > RepairPropulsion`
  - `SaveTheShip`: `BoundaryCoolMagazine > Dewater > FightFire > RepairPropulsion > RepairCombatSystem`

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --fighthurt-fill
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --fighthurt-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --damage-selftest
```
