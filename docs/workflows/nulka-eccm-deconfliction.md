# Mk 53 Nulka, Seeker ECCM & Hard/Soft Deconfliction

Use when tuning soft-kill seduction probabilities, adding new missile seekers, configuring Mk 53 Nulka hovering RF decoys, or enabling Hard-Kill / Soft-Kill fratricide timing. Implements Kill-Web Phase 3 (`docs/specs/kill_web_plan.md`).

## Files

| File | Purpose |
|---|---|
| `weapons/ew/CountermeasureRules.cs` | `SeekerType` enum (`PassiveIir`, `ActiveRf`, `SemiActiveRf`, `DualRfIir`, `AntiRadiation`), unified Seeker-vs-Countermeasure matrix, seduction turn bonus math, Hard/Soft fratricide cone penalty, F1 Tuning `IReadout` |
| `weapons/ew/cm_rules.tres` | Tuning resource for `CountermeasureRules` (`EnforceHardSoftFratricide = false` by default for backward compatibility) |
| `weapons/nulka/NulkaSettings.cs`, `nulka_settings.tres` | Mk 53 Nulka settings: hover altitude/offset, drift speed, burn duration (45 s), RF repeater power (40 kW), amplified `EffectiveRcsM2` (4000 m²), F1 Tuning `IReadout` |
| `weapons/nulka/NulkaDecoy.cs` | Hovering rocket decoy: boosts to hover altitude, unfolds 4 arms, translates near ship Doppler velocity, registers amplified `RadarEcho` (`4000 m²`) and `EmitterRegistry` (`"nulka_rf"`) |
| `weapons/nulka/NulkaLauncher.cs` | Modular twin-canister Mk 53 DLS auto-fitted on DDG-51 and LCS-2; evaluates seduction via `CountermeasureRules.EvaluateNulkaSeduction` with ship seduction-turn bonus and `ShipDoctrineController` trigger ranges |
| `weapons/Threats.cs`, `weapons/NsmSettings.cs`, `weapons/Missile.Threat.cs`, `weapons/sm6/Sm6Settings.cs` | Cross-phase `SeekerType` (`SeekerFamily` / `SeekerProfile`), `EccmGrade` (0-1), and `HomeOnJamEnabled` contract |
| `weapons/ChaffCloud.cs`, `weapons/ChaffLauncher.cs` | Tracks live clouds in `ChaffCloud.All` (`OwnerShip`), applies `CountermeasureRules` immunity for `PassiveIir`/`AntiRadiation`, holds chaff when `SoftKillInhibitedByHardKill` is true |
| `weapons/sm6/Sm6Missile.cs`, `weapons/Interceptor.cs` | Applies `CountermeasureRules.EvaluateHardSoftPkPenaltyLive` at terminal hit roll when `EnforceHardSoftFratricide = true` |
| `weapons/doctrine/UnitDoctrine.cs` | Live `HasNulka` discovery (`GetFittedSystems()` reports `Nulka` as `Fitted = true`), default preset Nulka triggers, `SoftKillInhibitedByHardKill` |
| `dev/ew/CmSelfTest.cs` | CLI `--cm-fill` and headless `--cm-selftest` (Parts A, B, C) |

## Seeker-vs-Countermeasure Matrix

- **`PassiveIir` (NSM):** Immune to Chaff, Nulka, and RF AECM (0% seduction, 1.0 range scale).
- **`ActiveRf` / `SemiActiveRf` (Harpoon / RF AShM):** Low seduction against static Chaff (degraded by `EccmGrade` via Doppler gate), high seduction against hovering Doppler-matched **Nulka** (`+SeductionTurnBonus` up to +35% when the defending ship turns away from Nulka's bearing relative to threat LOS). Under active shipboard AECM, locks onto the jammer if `HomeOnJam` is enabled; otherwise seeker range is degraded.
- **`DualRfIir`:** Half seduction from RF-only decoys (Chaff / Nulka) and half RF AECM degradation.
- **`AntiRadiation`:** Homes on active radars/jammers (`EmitterRegistry` / `Jammer`); coasts/misses with `AntiRadiationSilenceMissChance` if target enters EMCON silence.

## Hard-Kill / Soft-Kill Deconfliction

- Gated behind `CountermeasureRules.EnforceHardSoftFratricide` (default `false`).
- When enabled, any friendly `ChaffCloud` within `FratricideConeDeg` / `FratricideRangeM` or active friendly `Jammer` within `FratricideRangeM` subtracts `HardSoftPkPenalty` (default −25% $P_k$) from own `Sm6Missile` and `Interceptor` (SeaRAM) terminal hit rolls.
- `ShipDoctrineController.SoftKillInhibitedByHardKill(track)` holds chaff launches while a hard-kill interceptor is committed and within `HardKillTerminalWindowSec` of intercept.

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --cm-fill
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --cm-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --nulka-selftest
```
