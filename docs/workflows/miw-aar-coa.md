# Chokepoint Mine Warfare (MIW/MCM), AAR Recorder & Monte Carlo COA Runner

Theater Campaign & Logistics Phase 5 adds **Chokepoint Mine Warfare (Influence & CAPTOR mines)**, **LCS-2 Q-Route MCM Sweeping**, a dual-view **After-Action Review (AAR) Recorder**, and a **Headless Monte Carlo COA Batch Runner**.

## Files
- `weapons/mines/MineSettings.cs` + `res://weapons/mines/influence_mine.tres` + `res://weapons/mines/captor_mine.tres`: live-tunable mine discrimination, actuation, and MCM sweep rules (`IReadout`).
- `weapons/mines/MineField.cs`: seeded chokepoint minefield with `MinShipDisplacementTons` filtering (ignores small trawlers), `ShipCountSetting` pass delays, `Influence` keel-breach detonation (`Blasts.Report`), `Captor` encapsulated homing `Torpedo` release, and `ClearedCorridors` tracking.
- `weapons/mines/McmSweepController.cs`: LCS-2 Q-route sweeping within `6–10 kn`, neutralizing mines across `SweepCorridorWidthM` and marking safe cleared lanes.
- `dev/analysis/AarRecorder.cs`: samples **Ground Truth (God View)** and **Blue CIC View** (`TrackFiles` + `BearingTrackFiles`) every `SampleIntervalSec` (2 s) plus discrete operational events (`FirstDetected`, `WeaponHit`, `ShipSunk`, `MineDetonated`, `MineSwept`, etc.), exporting compact JSON (`user://aar_<timestamp>.json`).
- `dev/analysis/CoaBatchRunner.cs`: headless CLI `--coa-batch=N --coa-scenario=<name>` running $N$ seeded Monte Carlo iterations and writing JSON + CSV summaries (`WinRate`, `MeanBlueShipsLost`, `MeanRedShipsLost`, `MeanSm6Expended`, `MeanNsmExpended`, `MeanFuelRemainingPct`).
- `dev/miw/MiwAarSelfTest.cs`: `--miw-fill` and `--miw-selftest`.

## Verification
```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --miw-fill
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --miw-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --coa-batch=5 --coa-scenario=chokepoint_transit
```
Regression gate: `--campaign-selftest`, `--wsm-selftest`, `--eabo-selftest`, `--logistics-selftest`, `--damage-selftest`, `--tuning-selftest` must all exit `0`.
