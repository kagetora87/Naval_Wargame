# Air Wing & ATO Phase 4: Standing Orbits, Relief-on-Station & Coordinated Alpha Strikes

## Overview
Phase 4 adds the Air Tasking Order (ATO) scheduling engine (`aircraft/ato/`), automating sustained air operations so commanders can keep continuous AEW/CEC, BARCAP, Tanker, and ASW umbrellas alive without micromanaging every sortie, while coordinating multi-role Alpha Strike packages directly into the existing `TotStrikePackage` / `TotScheduler` kill-web pipeline.

## Key Components
- **`aircraft/ato/AtoMission.cs`**: Standing orbit definition (`AewCecOrbit`, `BarcapStation`, `TankerTrack`, `AswBarrier`) bound to one or more `AirbaseController`s with `FlightsOnStation`, `AircraftPerFlight`, `KeepContinuous`, `OrbitAnchorA`/`OrbitAnchorB`, and live tracking of `ActiveEntries`, `ReliefEntries`, `OutgoingEntries`, `CoverageActive`, `ReliefLaunchesTriggered`, and `CoverageGapsObserved`.
- **`aircraft/ato/AtoPackage.cs`**: Coordinated multi-role Alpha Strike package (`AtoPackageState`, `AtoPackageRole`: `SweepEscort`, `EwEscort`, `Strikers`, `SupportTanker`) targeting a `RadarTrack`, `TheaterSite`, or fallback point. `ComputeStaggeredSchedule(now)` calculates per-element transit durations and staggered launch/arrival timestamps so `SweepEscort` (`T-120 s`), `EwEscort` (`T-60 s`), and `SupportTanker` (`T-150 s`) arrive on axis ahead of `Strikers`.
- **`aircraft/ato/AtoScheduler.cs`**: Central ATO execution node driving:
  - **Automatic Relief-on-Station:** Monitors active orbit flights for `JokerReachedFlag`, `BingoReachedFlag`, or attrition (`EvaluateMissionRelief`). Prefers `SpottedReady` matching airframes, falling back to spotting `InHangar` aircraft via `SpotAircraft`. When a carrier deck is `FoulDeck` or `Damaged`, relief is blocked and a real coverage gap occurs if the outgoing flight leaves station. Once the relief flight is airborne, outgoing Joker aircraft are ordered to recover and turn around (`OrderRecover`).
  - **Coordinated Alpha Strike + TOT Integration:** Launches package elements at their staggered `ScheduledLaunchTime`, wires role controllers (`BvrFlightAi` for `SweepEscort`, `StandoffEwPod` for `EwEscort`, `TankerController` for `SupportTanker`, `P8Launcher` for `Strikers`), and once airborne strikers reach `StrikeReleaseRangeM`, builds and executes a synchronized `TotStrikePackage` through `TotScheduler`.
  - **Alert-5 Scramble (`ScrambleAlert`):** Immediately launches pre-spotted `Alert5` (or fallback spotted CAP) fighters toward an incoming threat vector on afterburner with `BvrFlightAi` (`WeaponsFree`).

## Headless Verification
Run the Phase 4 self-test:
```powershell
Start-Process -FilePath "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" `
  -WorkingDirectory "d:\Naval Wargame" `
  -ArgumentList "--headless","--path",".","res://dev/tuning/tuning_preview.tscn","--","--ato-selftest" `
  -Wait -PassThru -NoNewWindow
```

- **Part A (Pure Scheduling):** Verifies `JokerReached` triggers relief launch selection, foul/damaged carrier decks block relief (causing coverage gaps), and `AtoPackage.ComputeStaggeredSchedule` orders Sweep/EW arrival ahead of Strikers (`T-120 s` / `T-60 s`).
- **Part B (Live ATO Ops, x20 time):** Verifies a continuous `AewCecOrbit` completes a full Joker → Relief → Recover → Turnaround cycle on an EMALS carrier; a coordinated `J-11B` sweep + `JH-7A`/`H-6K` strike package launches staggered and fires a synchronized `TotStrikePackage` salvo; and `ScrambleAlert` launches spotted Alert-5 CAP immediately on afterburner.

## Regression Gate
All of the following must exit `0`:
- `--ato-selftest`
- `--bvr-selftest`
- `--airfuel-selftest`
- `--airbase-selftest`
- `--tot-selftest`
- `--cec-selftest`
- `--tuning-selftest`
