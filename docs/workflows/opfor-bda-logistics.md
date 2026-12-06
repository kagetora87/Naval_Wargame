# Adaptive OpFor Phase 4 — Honest BDA, Force Preservation & Red Logistics

This workflow documents Slice 4 Phase 4 (`ai/opfor/OpforBdaAndLogistics.cs`, Phase 4 fields in `ai/opfor/OpforRules.cs`, and BDA integration in `ai/opfor/OpforStrikeCommander.cs`).

## Core Architecture & Fog-of-War Isolation

`OpforBdaAndLogistics` maintains strict Fog-of-War honesty:
- Evaluates post-strike Battle Damage Assessment (BDA) strictly from Red's observed `OpforPicture` (`EstimatedSpeedMps`, `IsEmittingNow`, and track loss under active Red sensor coverage) — **never** reads Blue's `HullState`.
- Reads only Red-side (`OpforRules.RedSide`) ship missile/VLS stocks, Red ship `HullState`, Red `TheaterSite` Piers/Shipyards, and Red `NmesisVehicle` coastal TEL launchers.

## 1. Honest Post-Strike BDA

- `RegisterStrikeArrival(contact, strikeArrivalTimeSec)` records pre-strike observed speed and military emitter state for every targeted `OpforContact` (also auto-registered whenever `OpforStrikeCommander` executes a TOT package).
- `EvaluateBda(record, currentContact, nowSec, hasActiveRedSensorCoverage, rules)` classifies over `BdaWindowSec` (default `90 s`) after TOT:
  - `Crippled`: observed track speed dropped `>= ExploitationSpeedDropFraction` (default `35%`) OR previously active military emitter went silent after impact. Flags the contact as degraded so `OpforDirector` shifts to `Exploitation`, and `OpforStrikeCommander` scales finisher salvos by `FinisherSalvoMultiplier` (`0.5×`).
  - `SunkAssumed`: firm track dropped and remains absent for `>= BdaSunkConfirmSec` (default `30 s`) while Red maintains active sensor coverage. Cleared from `OpforStrikeCommander.SelectStrikeTarget` so Red stops wasting missiles on dead hulls.
  - `Intact`: speed and radar emissions remain unchanged through `BdaWindowSec`.

## 2. Force Preservation, Pier Reload & Red TEL Shoot-and-Scoot

- **Winchester / Damaged Ship Disengagement**: `ShouldDisengageForLogistics` triggers whenever a Red ship drops below `WinchesterAmmoShare` (default `25%`) or `RetreatHullFraction` (default `50%` hull HP).
- **Intact Red Dock Selection**: `SelectNearestIntactRedDock` picks the nearest operational friendly `Pier` or `Shipyard` (preferring a `Shipyard` when hull-damaged, and automatically skipping destroyed sites) and calls `Ship.OrderDockAt(site)` so `UnrepController` moors and reloads VLS/NSM cells or repairs hull damage.
- **Autonomous Red TEL Shoot-and-Scoot**: When `RedTelAutoScoot` is enabled, `OpforBdaAndLogistics` sets `EaboShootAndScoot.AutoScootOverride = true` on all Red `NmesisVehicle` coastal TELs so they automatically pack up and scoot along the Red island road network after firing.

## Tuning Resource (`res://ai/opfor/opfor_rules.tres`)

Phase 4 adds the `BDA, Preservation & Red Logistics` group to `OpforRules` (`Enabled = false` by default):
- `BdaWindowSec` (`90 s`), `BdaSunkConfirmSec` (`30 s`), `FinisherSalvoMultiplier` (`0.50 x`),
- `WinchesterAmmoShare` (`0.25`), `RetreatHullFraction` (`0.50`), `RedTelAutoScoot` (`true`).

## Verification Commands

```powershell
# Refresh opfor_rules.tres with Phase 4 fields (keeps Enabled=false)
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-fill

# Phase 4 self-test (Part A pure rules + Part B live BDA, Winchester Pier reload, and Red TEL shoot-and-scoot)
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path . res://dev/tuning/tuning_preview.tscn -- --opfor-bda-selftest

# Regression suite
# --opfor-strike-selftest, --opfor-isr-selftest, --logistics-selftest, --fighthurt-selftest, --tuning-selftest
```
