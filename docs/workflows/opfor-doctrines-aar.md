# Adaptive OpFor Phase 5 — OpFor Doctrines, AAR Event Logging & Monte Carlo COA Integration

This workflow documents Slice 4 Phase 5 (`ai/opfor/OpforPresets.cs`, `res://ai/opfor/doctrines/*.tres`, Red AI telemetry hooks in `dev/analysis/AarRecorder.cs`, `--opfor-doctrine=<name>` support in `dev/analysis/CoaBatchRunner.cs`, and the F1 Tuning doctrine selector in `dev/tuning/TuningScreen.cs`).

## 1. Built-In OpFor Doctrine Presets (`res://ai/opfor/doctrines/`)

Three `.tres` doctrine profiles saved via `--opfor-presets-fill` and selectable live on the F1 Tuning header (`OpforPresets.Apply`):

| Preset | File | Key Behavioral Characteristics |
|---|---|---|
| **Cautious Bastion** | `cautious_bastion.tres` | High TQ gate (`FirmMinTq = 10`, `StrikeMaxErrorM = 1500 m`), strict EMCON (`ManageRedEmcon = true`), early preservation retreat (`PreservationThreshold = 0.40`, `RetreatHullFraction = 0.60`), moderate salvos (`SaturationFactor = 1.15`). |
| **Aggressive Saturation** | `aggressive_saturation.tres` | Lower TQ gate (`FirmMinTq = 4`, `StrikeMaxErrorM = 3500 m`), aggressive `SaturationFactor = 1.60`, heavy `6×` precursor drone/MALD waves, late preservation retreat (`PreservationThreshold = 0.20`, `RetreatHullFraction = 0.35`). |
| **Asymmetric Gray Zone** | `asymmetric_gray_zone.tres` | Aggressive `MilitiaShadower` covert relay (`MilitiaRelayIntervalSec = 2.5 s`, `ShadowRangeKm = 12 km`), heavy `8×` Shahed attrition swarms, `4×` counter-battery salvos, rapid TEL shoot-and-scoot. |

## 2. AAR Event Logging (`AarRecorder`)

`AarRecorder` automatically subscribes to `OpforDirector`, `OpforStrikeCommander`, and `OpforBdaAndLogistics` and logs four timestamped telemetry event kinds:
- `OpforPostureChanged`
- `OpforStrikePlanned`
- `OpforCounterBattery`
- `OpforBdaAssessed`

All four carry `VisibleInCic = false` in `AarReplayData.AarEvent`, keeping them hidden in Blue **CIC VIEW** and visible in **GOD VIEW** so trainees can review *why* Red detected them and *when* Red committed strikes.

## 3. Monte Carlo COA Batch Integration (`CoaBatchRunner`)

Run seeded Monte Carlo batches against any OpFor doctrine:

```powershell
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path . res://dev/tuning/tuning_preview.tscn -- --coa-batch=10 --coa-scenario=chokepoint_transit --opfor-doctrine=aggressive_saturation
```

## Verification Commands

```powershell
# Generate/refresh the three doctrine .tres files
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-presets-fill

# Phase 5 self-test (3 presets, 3-run CoaBatchRunner comparison, live AAR God-View-only JSON markers)
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-doctrine-selftest

# Full Slice 4 regression gate
# --opfor-bda-selftest, --opfor-strike-selftest, --opfor-isr-selftest, --opfor-selftest, --miw-selftest, --tuning-selftest
```
