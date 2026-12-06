# Portable JSON Scenarios, Objectives & War-College Tactical Grading

Slice 6 Phase 1 adds the unified JSON **`ScenarioDefinition`** schema, deterministic **`ScenarioLoader`**, live **`ObjectiveEvaluator`**, War-College **`DoctrineGrader`**, and **`CoaBatchRunner --coa-scenario`** Monte Carlo integration.

## Files
- `world/scenarios/ScenarioDefinition.cs`: versioned `SchemaVersion = 1` System.Text.Json schema covering `Meta` (`OpordBriefing` kept separate from Red ground truth), `Environment` (`MapSeed`, weather, wind, start hour, thermocline depth), `RulesetConfig` (explicit opt-in toggles across Slices 1–5), `Units` (all 17 `ClassId`s with fuel/ammo share, EMCON, AIS, DC/load-shed policies, optional `OptaskOrder` / `WsmZone`), `Minefields`, `Airbases`, and `Objectives`.
- `world/scenarios/ScenarioLoader.cs`: sole entry point (`LoadAndSpawn`, `LoadFromJson`) that resets global singletons (`TrackFiles`, `BearingTrackFiles`, `EmitterRegistry`, `PidLedger`, `RoeEvaluator`, `Sm6VlsLauncher`, `FireControlChannels`, `TotScheduler.Shared`, `TheaterSiteRegistry`), applies `RulesetConfig` overrides without mutating disk `.tres` files, loads seeded `TerrainWorld`, spawns all units/minefields/airbases/SATVUL/OpFor controllers, and starts `AarRecorder`, `ObjectiveEvaluator`, and `DoctrineGrader`.
- `world/scenarios/ObjectiveEvaluator.cs`: live objective state tracking (`Pending`, `Completed`, `Failed`) for `SurviveUnit`, `DestroyUnitOrClass`, `NeutralizeSite`, `ProtectHvu`, `HoldZone`, and `TimeLimitSec`, computing `MissionResult` (`Pending`, `Victory`, `Partial`, `Defeat`).
- `world/scenarios/DoctrineGrader.cs`: live & pure-C# War-College tactical grade (`A–F`, `0–100`) scored across `MissionOutcome` (`40 pts`), `RoeCompliance` (`20 pts` — heavy penalty for firing on Neutrals or unverified Unknowns under `WeaponsTight`), `MagazineEfficiency` (`20 pts` — SM-6/NSM exchange ratio vs. threats neutralized), and `EmconAndLogisticsDiscipline` (`20 pts` — avoiding unnecessary emissions during SATVUL windows + force/CLF preservation).
- `dev/analysis/CoaBatchRunner.cs`: `--coa-scenario=<path> --coa-batch=N` loads any JSON scenario through `ScenarioLoader` and evaluates `ObjectiveEvaluator` + `DoctrineGrader` across $N$ seeded Monte Carlo iterations with full inter-run state isolation.
- `dev/scenarios/ScenarioSelfTest.cs`: `--scenario-selftest`.
- `dev/scenarios/CurriculumSelfTest.cs`: `--curriculum-selftest` (discovers and validates all `res://scenarios/*.json`, verifies all referenced `.tres`/models/seeds and `OpordBriefing`, steps each scenario for 60 s simulated time at 15x verifying zero exceptions and zero NaN positions, and verifies dual-mode `RealisticTraining` compatibility on the capstone).
- `ui/scenarios/ScenarioBrowser.cs`: scenario selector listing `res://scenarios/*.json` and `user://scenarios/*.json` with difficulty/focus tags (`TAO`, `CWC`, `OPERATIONAL`, `AWC`, `JFMCC`), `CompressedOperational` / `RealisticTraining` mode toggle, and `BRIEFING` action.
- `ui/scenarios/OpordBriefingScreen.cs`: 4-tab Pre-H-Hour OPORD Briefing Room (`SITUATION & INTEL` using uncertain J2 estimates only without leaking Red ground truth, `ENVIRONMENT & SATVUL`, `ROE & RULESET`, `BLUE OOB`) with `ENTER PRE-H-HOUR PLANNING` (paused at `T-00:00` until `COMMENCE OPS`) and `LAUNCH IMMEDIATELY`.
- `ui/scenarios/AarDebriefScreen.cs`: Post-Mission War-College Tactical Debrief showing `VICTORY / PARTIAL / DEFEAT`, overall grade (`A–F`, `0–100`), 4-bar pillar breakdown, objectives/notes, casualty/expenditure ledger, and 1-click `OPEN AAR REPLAY (CIC / GOD VIEW)` wired to `AarReplayBar`.
- `ui/scenarios/ScenarioEditor.cs`: In-game Visual Scenario & OOB Editor (`EDITOR` button in `TacticalHud`) with live procedural `MapSeed` regeneration, Weather/Sea State/Thermocline/Start Hour controls, `BLUE/RED/NEUTRAL` side selector, categorized unit & minefield palette (`Ships`, `Submarines`, `Aircraft`, `EABO Vehicles`, `Minefields`), click-to-place/drag/rotate/delete in the 3D viewport, 3-tab Right Inspector (`UNIT`, `RULESET & OPFOR`, `OPORD & OBJ`), `user://scenarios/<id>.json` save/load, `PLAY SCENARIO` (launches straight into `OpordBriefingScreen`), and `RUN 10x MONTE CARLO COA` (live `CoaBatchRunner` summary popup).
- `dev/scenarios/EditorSelfTest.cs`: `--editor-selftest`.

## Progressive Curriculum Scenarios (`res://scenarios/`)
1. `01_dark_ocean_pid.json` (**Dark Ocean 101 · TAO**, seed `11`, night haze): 2 Blue `ddg51` + embarked `mh60r` + 6 Neutral AIS `cargo_ship`s vs. Red `houbei` SAG + AIS-spoofing militia shadower under `WeaponsTight` & `PassiveSonarBearingOnly`. Objective: positively ID and neutralize Red Houbeis with 0 neutral casualties.
2. `02_saturation_fight_hurt.json` (**Kill-Web & Fight-Hurt · CWC**, seed `17`, afternoon rain): Blue `ddg51` (`FightThrough`) + `lcs2` + `p8` CEC relay vs. Red `AggressiveSaturation` raid (`shahed_launcher`, `yj83_tel`, `h6` YJ-12, `jh7` EW escort, `houbei` picket). Objective: preserve DDG/LCS through 2 saturation waves.
3. `03_eabo_strait_denial.json` (**EABO & True WSM · OPERATIONAL**, seed `23`, dawn fog): Blue `nmesis` + `gator` + `ssn774` (True WSM comms lockout & `AswProsecutionBox`) + `clfoiler` + `ddg51` (`EscortClf`) + chokepoint `Influence` minefield vs. Red `AsymmetricGrayZone` chokepoint transit (`houbei` SAG + AIS-spoofing militia + neutral shipping). Objective: deny strait transit while keeping EABO & CLF intact.
4. `04_air_wing_bastion.json` (**Air Wing & ATO · AWC**, seed `31`, morning clear): Blue/Red island airfields (`A base` / `B base`) + Blue `CatobarEmalsCarrier` deck cycles managing continuous `AewCecOrbit` & `BarcapStation` ATO relief, `j11` BARCAP, `jh7`/`h6` strike packages, and `sead_ew_escort` corridors. Objective: protect carrier host and suppress `B base` below 35% readiness.
5. `05_joint_maritime_campaign.json` (**Full Theater Campaign Capstone · JFMCC**, seed `42`, pre-dawn storm): All systems enabled (`Dark Ocean`, `Kill-Web`, `Fight-Hurt`, `EABO`, `True WSM`, `Theater Logistics`, `SATVUL`, `Influence` + `Captor` MIW/MCM, `OpFor AI`, and `Air Wing ATO`), playable in either `CompressedOperational` or `RealisticTraining` mode.

## Supported Unit `ClassId`s
- **Surface Ships & Submarines:** `ddg51`, `lcs2`, `ssn774`, `cargo_ship`, `houbei`, `clfoiler`
- **EABO & Ground Systems:** `jltv`, `nmesis`, `gator`, `yj83_tel`, `shahed_launcher`
- **Aircraft & Helicopters:** `p8`, `mh60r`, `mv22`, `j11`, `jh7`, `h6`

## Verification
```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --scenario-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --curriculum-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --editor-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --path 'd:\Naval Wargame' --resolution 1920x1080 -- --capture opord_briefing_ui
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --path 'd:\Naval Wargame' --resolution 1920x1080 -- --capture scenario_editor_ui
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --coa-batch=3 --coa-scenario=user://scenario_selftest_tmp.json
```
Regression gate: `--miw-selftest`, `--campaign-selftest`, `--opfor-selftest`, `--ato-selftest`, `--tuning-selftest` must all exit `0`.
