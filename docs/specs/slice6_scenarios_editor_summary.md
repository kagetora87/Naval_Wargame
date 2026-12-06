# Slice 6 Summary: Portable Scenarios, OPORD Briefing, War-College Grading & Visual OOB Editor

This document summarizes all four phases of **Slice 6 (Scenarios & Editor)** implemented and verified in `d:\Naval Wargame`, unifying all systems from Slices 1–5 into portable JSON scenarios, five progressive training and capstone missions, a Pre-H-Hour Commander's OPORD Briefing Room and Post-Mission War-College Debrief UI, and an in-game Visual Scenario & Order-of-Battle (OOB) Editor with 1-click Monte Carlo Course-of-Action (COA) testing.

> [!NOTE]
> **Non-Mutating Rule Overrides & Strict Fog of War:** `ScenarioLoader` applies every scenario's `RulesetConfig` via duplicated runtime overrides without modifying cached F1 Tuning `.tres` files on disk, and `OpordBriefingScreen` displays only the scenario's uncertain J2 `OpordBriefing` estimate—never leaking true Red unit spawns.

---

## 1. Plain-English Overview

Slice 6 turns Naval Wargame from standalone developer test scenes into a complete, self-contained mission, curriculum, and scenario-authoring platform:

- **Portable Scenarios, Live Objectives & War-College Grading (Phase 1):** Every mission is now defined in a single portable scenario file containing the map seed, weather, time of day, underwater acoustic layer depth, realism rules, enemy AI doctrine, every ship, submarine, aircraft, coastal unit, minefield, and airbase, plus victory conditions. As a battle runs, the game continuously tracks victory and defeat objectives and grades the player from A to F (out of 100 points) across mission outcome, rules-of-engagement discipline, missile efficiency, and radar-silence/logistics preservation.
- **Five Progressive Training & Capstone Missions (Phase 2):** The game now ships with five ready-to-play scenarios that guide commanders from single-ship tactics (TAO) up to full theater command (JFMCC)—progressing from nighttime positive identification amidst civilian shipping, to defending against multi-axis saturation raids while fighting hurt, to island coastal missile batteries and deep submarine communications lockouts, to carrier deck cycles and air-wing tasking, and culminating in a full-spectrum storm capstone with every system enabled.
- **Scenario Browser, Pre-H-Hour Briefing Room & Post-Mission Debrief (Phase 3):** Players can browse built-in and custom missions, toggle between fast operational pace and realistic 1:1 training pace, and review a four-tab military Operations Order briefing (Situation & Uncertain Intel, Environment & Spy-Satellite Forecast, ROE & Ruleset, and Blue Order of Battle). Commanders can launch immediately or enter **Pre-H-Hour Planning** paused at zero-hour to set radar silence, damage-control policies, submarine zones, and standing orders before clicking **Commence Ops**. After the mission, the Tactical Debrief presents the letter grade, four-pillar score bars, casualty/expenditure ledger, and a one-click jump into the CIC / God-View AAR replay bar.
- **In-Game Visual Scenario & OOB Editor with Monte Carlo Testing (Phase 4):** Mission designers can build custom engagements directly inside the 3D ocean view—regenerating procedural island seeds live, tuning weather and oceanography, clicking on the sea or islands to place Blue, Red, or Neutral units and minefields, dragging to reposition, scrolling or pressing keys to rotate headings, customizing unit loadouts/orders, toggling realism rules and OpFor doctrines, writing OPORD briefings and victory objectives, saving directly to the Scenario Browser, launching straight into briefing, or running a 10-battle Monte Carlo simulation to evaluate win rates, losses, missile burn, and average tactical grade.

---

## 2. End-to-End Architecture

```mermaid
flowchart LR
    subgraph P1["Phase 1: Schema, Loader & Grading"]
        DEF["ScenarioDefinition\n(SchemaVersion = 1 JSON)"]
        LDR["ScenarioLoader\n(Reset, Ruleset Overrides, 17 Classes)"]
        OBJ["ObjectiveEvaluator\n(6 ObjectiveKinds)"]
        GRD["DoctrineGrader\n(A-F / 0-100, 4 Pillars)"]
        COA["CoaBatchRunner\n(--coa-scenario Monte Carlo)"]
    end

    subgraph P2["Phase 2: Curriculum Scenarios"]
        S1["01_dark_ocean_pid.json (TAO)"]
        S2["02_saturation_fight_hurt.json (CWC)"]
        S3["03_eabo_strait_denial.json (OPERATIONAL)"]
        S4["04_air_wing_bastion.json (AWC)"]
        S5["05_joint_maritime_campaign.json (JFMCC)"]
    end

    subgraph P3["Phase 3: Briefing & Debrief UI"]
        BRW["ScenarioBrowser\n(res:// & user:// + Pace Toggle)"]
        OPO["OpordBriefingScreen\n(4 Tabs + Pre-H-Hour Pause)"]
        DEB["AarDebriefScreen\n(4-Bar Grade + AAR Replay Hook)"]
        AAR["AarReplayBar\n(CIC / God View)"]
    end

    subgraph P4["Phase 4: Visual OOB Editor"]
        ED["ScenarioEditor\n(Seed Regen, 3D Place/Drag/Rotate)"]
    end

    S1 & S2 & S3 & S4 & S5 --> DEF
    ED -->|"Save user://scenarios/*.json"| DEF
    ED -->|"PLAY SCENARIO"| OPO
    ED -->|"RUN 10x MONTE CARLO COA"| COA
    DEF --> BRW --> OPO
    OPO -->|"Pre-H-Hour Pause / Launch"| LDR
    LDR --> OBJ --> GRD --> DEB
    DEB -->|"OPEN AAR REPLAY"| AAR
    DEF --> COA
    COA --> LDR
```

---

## 3. Phase-by-Phase Summary

### Phase 1 — `ScenarioDefinition` Schema, `ScenarioLoader`, `ObjectiveEvaluator` & `DoctrineGrader`
- **Core Files:**
  - [ScenarioDefinition.cs](../../world/scenarios/ScenarioDefinition.cs) — Versioned `SchemaVersion = 1` `System.Text.Json` schema covering `Meta` (`OpordBriefing`), `Environment`, `RulesetConfig`, `Units` (all 17 canonical `ClassId`s: `ddg51`, `lcs2`, `ssn774`, `cargo_ship`, `houbei`, `clfoiler`, `jltv`, `nmesis`, `gator`, `yj83_tel`, `shahed_launcher`, `p8`, `mh60r`, `mv22`, `j11`, `jh7`, `h6`), `Minefields`, `Airbases`, `AtoMissions`, `SiteOverrides`, and `Objectives`.
  - [ScenarioLoader.cs](../../world/scenarios/ScenarioLoader.cs) — Sole deterministic entry point (`LoadAndSpawn`, `LoadFromJson`, `LoadFromDefinition`) resetting global singletons, applying non-mutating `RulesetConfig` overrides, generating seeded `TerrainWorld`, spawning all units/minefields/airbases/SATVUL/OpFor controllers, and attaching `AarRecorder`, `ObjectiveEvaluator`, and `DoctrineGrader`.
  - [ObjectiveEvaluator.cs](../../world/scenarios/ObjectiveEvaluator.cs) — Live evaluation (`Pending`, `Completed`, `Failed`) for `SurviveUnit`, `DestroyUnitOrClass`, `NeutralizeSite`, `ProtectHvu`, `HoldZone`, and `TimeLimitSec`, resolving `MissionResult` (`Pending`, `Victory`, `Partial`, `Defeat`).
  - [DoctrineGrader.cs](../../world/scenarios/DoctrineGrader.cs) — War-College Tactical Grade (`A–F`, `0–100`) scored from `MissionOutcome` (40 pts), `RoeCompliance` (20 pts), `MagazineEfficiency` (20 pts), and `EmconAndLogisticsDiscipline` (20 pts).
  - [CoaBatchRunner.cs](../../dev/analysis/CoaBatchRunner.cs) — Wired `--coa-scenario=<path> --coa-batch=N` through `ScenarioLoader` with full inter-run state isolation and JSON/CSV summary output.
- **Supporting Hooks:** `TerrainWorld.Generate(int seed)` ([TerrainWorld.cs](../../world/TerrainWorld.cs)), `SetOverride`/`HasOverride` on [SonarRules.cs](../../sensors/sonar/SonarRules.cs), [EsmRules.cs](../../sensors/esm/EsmRules.cs), [RoeRules.cs](../../weapons/doctrine/RoeRules.cs), [CecRules.cs](../../sensors/link/CecRules.cs), and [EmconRules.cs](../../sensors/emcon/EmconRules.cs), `GroundVehicleBase.All` ([GroundVehicleBase.cs](../../vehicles/GroundVehicleBase.cs), [JltvVehicle.cs](../../vehicles/JltvVehicle.cs), [NmesisVehicle.cs](../../vehicles/NmesisVehicle.cs)), `TorpedoLauncher.ExpendTorpedoes` ([TorpedoLauncher.cs](../../weapons/torpedo/TorpedoLauncher.cs)), `Helicopter.SetFuelFraction` ([Helicopter.cs](../../aircraft/Helicopter.cs)), `Missile.AnyLaunched`/`AnyImpacted` ([Missile.cs](../../weapons/Missile.cs)), and null-model guard in [NsmLauncher.cs](../../weapons/NsmLauncher.cs).
- **Self-Test:** [ScenarioSelfTest.cs](../../dev/scenarios/ScenarioSelfTest.cs) (`--scenario-selftest`).

### Phase 2 — 5 Progressive Training & Capstone JSON Scenarios (`res://scenarios/`)
- [01_dark_ocean_pid.json](../../scenarios/01_dark_ocean_pid.json) — **Dark Ocean 101 (`TAO`, seed `11`, night haze):** 2 Blue `ddg51` + `mh60r` + 6 Neutral AIS `cargo_ship`s vs. Red `houbei` SAG + AIS-spoofing militia under `WeaponsTight` & `PassiveSonarBearingOnly`.
- [02_saturation_fight_hurt.json](../../scenarios/02_saturation_fight_hurt.json) — **Kill-Web & Fight-Hurt (`CWC`, seed `17`, afternoon rain):** Blue `ddg51` (`FightThrough`) + `lcs2` + `p8` CEC relay vs. Red `AggressiveSaturation` raid (`shahed_launcher`, `yj83_tel`, `h6` YJ-12, `jh7` EW escort, `houbei` picket).
- [03_eabo_strait_denial.json](../../scenarios/03_eabo_strait_denial.json) — **EABO & True WSM (`OPERATIONAL`, seed `23`, dawn fog):** Blue `nmesis` + `gator` + `ssn774` (True WSM comms lockout & `AswProsecutionBox`) + `clfoiler` + `ddg51` (`EscortClf`) + `Influence` minefield vs. Red `AsymmetricGrayZone` chokepoint transit.
- [04_air_wing_bastion.json](../../scenarios/04_air_wing_bastion.json) — **Air Wing & ATO (`AWC`, seed `31`, morning clear):** Blue/Red island airfields (`A base` / `B base`) + Blue `CatobarEmalsCarrier` deck cycles with continuous `AewCecOrbit` & `BarcapStation` relief, `j11` BARCAP, `jh7`/`h6` strike packages, and standoff EW corridors.
- [05_joint_maritime_campaign.json](../../scenarios/05_joint_maritime_campaign.json) — **Full Theater Campaign Capstone (`JFMCC`, seed `42`, pre-dawn storm):** All systems enabled (`Dark Ocean + Kill-Web + Fight-Hurt + EABO + True WSM + Theater Logistics + SATVUL + Influence/Captor MIW + Adaptive OpFor + Air Wing ATO`), verified in both `CompressedOperational` and `RealisticTraining` modes.
- **Self-Test:** [CurriculumSelfTest.cs](../../dev/scenarios/CurriculumSelfTest.cs) (`--curriculum-selftest`).

### Phase 3 — Pre-Mission OPORD Briefing Room & Post-Mission AAR Debrief UI
- **Core Files:**
  - [ScenarioBrowser.cs](../../ui/scenarios/ScenarioBrowser.cs) — Lists `res://scenarios/*.json` and `user://scenarios/*.json` with focus badges, feature tags, `CompressedOperational` / `RealisticTraining` pace toggle, and `BRIEFING` CTA.
  - [OpordBriefingScreen.cs](../../ui/scenarios/OpordBriefingScreen.cs) — 4-tab military OPORD briefing (`SITUATION & INTEL`, `ENVIRONMENT & SATVUL`, `ROE & RULESET`, `BLUE OOB`) with `ENTER PRE-H-HOUR PLANNING` (paused at `T-00:00` with `COMMENCE OPS ▶` banner) and `LAUNCH IMMEDIATELY`.
  - [AarDebriefScreen.cs](../../ui/scenarios/AarDebriefScreen.cs) — Mission Result badge, War-College Grade medallion (`A–F` / `0–100`), 4-bar pillar breakdown, objectives/notes, casualty & expenditure ledger, and 1-click `OPEN AAR REPLAY (CIC / GOD VIEW)` wired to [AarReplayBar.cs](../../ui/theater/AarReplayBar.cs).
- **HUD & Capture Integration:** [TacticalHud.cs](../../ui/tactical/TacticalHud.cs) (`SCENARIOS`, `DEBRIEF`, `PreHHourBanner`) and [OceanTest.cs](../../scenes/OceanTest.cs) (`--capture opord_briefing_ui`).

### Phase 4 — Visual Scenario & Order-of-Battle (OOB) Editor (with Monte Carlo Hook)
- **Core Files:**
  - [ScenarioEditor.cs](../../ui/scenarios/ScenarioEditor.cs) — Top Action Bar (`NEW`, `LOAD`, `SAVE JSON`, `PLAY SCENARIO`, `RUN 10x MONTE CARLO COA`), Left Palette (`MapSeed` + `REGENERATE MAP`, Weather/Sea State/Thermocline/Start Hour, `BLUE/RED/NEUTRAL` selector, 5 categorized unit/minefield palettes), live 3D viewport click-to-place/drag/rotate/delete overlay, 3-tab Right Inspector (`UNIT`, `RULESET & OPFOR`, `OPORD & OBJ`), and live Monte Carlo COA summary popup.
  - [EditorSelfTest.cs](../../dev/scenarios/EditorSelfTest.cs) (`--editor-selftest`).
- **HUD, CLI & Capture Integration:** [TacticalHud.cs](../../ui/tactical/TacticalHud.cs) (`EDITOR` button + `PLAY SCENARIO` -> `OpordBriefing`), [TuningScreen.cs](../../dev/tuning/TuningScreen.cs) (`--scenario-selftest`, `--curriculum-selftest`, `--editor-selftest`), and [OceanTest.cs](../../scenes/OceanTest.cs) (`RegenerateMapRequested` + `--capture scenario_editor_ui`).

- **Workflow Documentation:** [scenarios-grading.md](../workflows/scenarios-grading.md) (indexed in [docs/workflows/README.md](../workflows/README.md)).

---

## 4. Verification Summary

All Slice 6 verification gates and regressions passed with exit code `0` and `0` compiler warnings in `world/scenarios/`, `dev/scenarios/`, and `ui/scenarios/`:

| Check | Command | Verified Result |
|---|---|---|
| .NET Build | `dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo` | `0 Error(s)`, `0` new warnings |
| Phase 1 Self-Test | `--scenario-selftest` | `SCENARIO SELFTEST PASS` (exit `0`) |
| Phase 1 CLI COA Batch | `--coa-batch=3 --coa-scenario=user://scenario_selftest_tmp.json` | 3-run JSON/CSV summary exported (exit `0`) |
| Phase 2 Curriculum Gate | `--curriculum-selftest` | `CURRICULUM SELFTEST PASS` — all 5 JSONs stepped 60 s @ 15x, 0 NaN, dual-mode verified (exit `0`) |
| Phase 3 Look Checks | `--resolution 1920x1080 -- --capture opord_briefing_ui` | 6 centered 1920×1080 PNGs visually verified (exit `0`) |
| Phase 4 Editor Self-Test | `--editor-selftest` | `EDITOR SELFTEST PASS` — model API, 1:1 reload, 2-run COA batch (exit `0`) |
| Phase 4 Look Checks | `--resolution 1920x1080 -- --capture scenario_editor_ui` | 3 1920×1080 PNGs visually verified (exit `0`) |
| Regression Suite | `--miw-selftest`, `--campaign-selftest`, `--opfor-selftest`, `--ato-selftest`, `--tuning-selftest` | All `PASS` (exit `0`) |
