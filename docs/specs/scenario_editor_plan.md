# Scenario / OOB Editor, OPORD Briefing & Training Curriculum (Slice 6) — Master Design Spec & Prompt Plan

**Target Persona:** Both Wargame Players and Military Educators / Theater Warfare Instructors  
**Scope:** Unified JSON scenario schema & loader, objective & war-college tactical grading rubric, 5 progressive built-in training/campaign scenarios, authentic pre-H-Hour OPORD Briefing Room (with uncertain intel & pre-mission planning), post-mission AAR Debrief, and an in-game Visual Scenario & OOB Editor hooked directly into `CoaBatchRunner`.  
**Capstone Role:** Binds Slices 1–5 (`Dark Ocean`, `Kill-Web`, `Theater Campaign`, `OpFor AI`, `Air Wing & ATO`) into a complete, repeatable, shareable simulator.

---

## 0. Current Baseline (Slices 1–5 Built)

- **All Simulation Systems:** `EmconController`, `BearingTrackFiles`, `SonarModel` + TMA + Sonobuoys, `AisTransponder` + `RoeRules` + `PidLedger`, `CecNetwork`, `DecoyDrone`, `NulkaDecoy`, `HullState` Fight-Hurt + `DcPolicy`, `TotStrikePackage`, `TheaterSiteRegistry` + `FuelState` + UNREP + `EaboShootAndScoot`, `OptaskExecutor` + `WsmZone`, `CampaignState` + `OrbitalScheduler`, `MineField` + `McmSweepController`, `AarRecorder` + `CoaBatchRunner`, `OpforDirector` + 3 Doctrines, `AirbaseController` + `AtoScheduler` + BVR/EW.
- **Procedural Map Pipeline:** `TerrainLayout` / `TerrainWorld` seeded generation (`--seed=N`).

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

1. **Single-File Portable JSON Scenarios (`scenarios/*.json`):**
   - Every scenario—built-in training vignette, multi-day campaign, or user-created exercise—is a single human-readable JSON file (`ScenarioDefinition`).
   - Zero hardcoded C# scenario logic: `ScenarioLoader` is the sole entry point that resets singletons (`TrackFiles.Clear()`, `BearingTrackFiles.Clear()`, etc.), applies the ruleset toggles, loads the procedural seed, spawns all units/sites/minefields, and starts `AarRecorder`.
2. **Explicit Ruleset Profiles (Opt-In Clarity):**
   - Each `ScenarioDefinition` carries a `RulesetConfig` block explicitly setting `CampaignMode` (`CompressedOperational` vs. `RealisticTraining`), `PassiveSonarBearingOnly`, `EsmFeedsTrackFiles`, `RoeEnforced`, `CecEnforceHorizonAndChannels`, `FightHurtEnabled`, `EnforceFuelAndAmmo`, `EnforceSubComms`, `SatvulEnabled`, `AirWingEnforceFuelAndDeckOps`, and `OpforEnabled` + `OpforDoctrine`.
   - Keeps every existing headless selftest 100% isolated from scenario defaults.
3. **Intel Fog-of-War in OPORD Briefing:**
   - The `OpordBriefing` section of a scenario stores **commander-visible intelligence text & approximate OOB estimates** separate from the true Red spawn list—so instructors can author realistic intelligence uncertainty (*"1–2 SSNs suspected in North Channel"*) without leaking ground truth.
4. **Direct Monte Carlo Hook:**
   - `CoaBatchRunner --coa-scenario=res://scenarios/<name>.json --coa-batch=N` loads any scenario through the exact same `ScenarioLoader` and evaluates `ObjectiveEvaluator` + `DoctrineGrader` across $N$ runs.
5. **Repo Standards (Apply to Every Phase):**
   - Quit only via `GameQuit.Request(GetTree())`.
   - Every phase ships headless selftests (`dev/scenarios/*SelfTest.cs`), zero compiler warnings, and `docs/workflows/<name>.md` indexed in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: ScenarioDefinition JSON Schema, ScenarioLoader, ObjectiveEvaluator & DoctrineGrader
   │
   ├──► Phase 2: 5 Progressive Training & Capstone JSON Scenarios (Headless Verified)
   │
   ├──► Phase 3: Pre-Mission OPORD Briefing Room & Post-Mission AAR Debrief UI
   │
   └──► Phase 4: Visual Scenario & Order-of-Battle (OOB) Editor (with Monte Carlo Hook)
```

---

## 3. Ready-to-Run Phase Prompts

Use the 2-line kickoff for each session:
> Read Section 1 (Locked Decisions) and Prompt N in `docs/specs/scenario_editor_plan.md`, plus the workflow docs it references. Implement **only Phase N**—do not pre-implement anything from later phases.

---

### Prompt 1 — Phase 1: `ScenarioDefinition` Schema, `ScenarioLoader`, `ObjectiveEvaluator` & `DoctrineGrader`

```markdown
Implement Phase 1 of Slice 6 (Scenarios & Editor): Unified JSON `ScenarioDefinition` schema, `ScenarioLoader`, `ObjectiveEvaluator`, and War-College `DoctrineGrader` (`world/scenarios/`).

Follow the exact architecture and conventions of `docs/workflows/campaign-satvul.md` and `docs/workflows/miw-aar-coa.md`.

### Scope & Non-Goals
- Build `world/scenarios/ScenarioDefinition.cs`, `world/scenarios/ScenarioLoader.cs`, `world/scenarios/ObjectiveEvaluator.cs`, `world/scenarios/DoctrineGrader.cs`, wire `--coa-scenario=<path>` in `CoaBatchRunner`, and build `dev/scenarios/ScenarioSelfTest.cs` (`--scenario-selftest`).
- Do NOT author the 5 final campaign JSONs or build UI screens yet (Phases 2–4).

### Locked Design & Rules Contract
1. **`ScenarioDefinition` (System.Text.Json, versioned `SchemaVersion = 1`):**
   - `Meta`: `Id`, `Title`, `Author`, `BriefingOpord` (Situation, Mission, Execution, IntelEstimate, RoeSummary, SvpWeatherSummary).
   - `Environment`: `MapSeed`, `WeatherFile`, `WindSpeedMs`, `StartHour`, `ThermoclineDepthM`.
   - `Ruleset`: explicit flags for `CampaignMode`, Dark Ocean, Kill-Web, Theater Logistics/WSM/SATVUL, Air Wing, and OpFor AI (`OpforDoctrine`).
   - `Units`: list of `UnitSpawnSpec` (`Side`, `ClassId` [ddg51, lcs2, ssn774, cargo_ship, houbei, clfoiler, jltv, nmesis, gator, yj83_tel, shahed_launcher, p8, mh60r, mv22, j11, jh7, h6], `Callsign`, `Position`, `HeadingDeg`, `SpeedKn`, `FuelShare`, `AmmoShare`, `StartingEmcon`, `AisMode`, `DcPolicy`, `LoadShedPolicy`, optional `OptaskOrder` / `WsmZone`).
   - `Minefields`, `Airbases`, `Objectives` (`SurviveUnit`, `DestroyUnitOrClass`, `NeutralizeSite`, `ProtectHvu`, `HoldZone`, `TimeLimitSec`).
2. **`ScenarioLoader.LoadAndSpawn(string path, Node world)`:**
   - Cleanly clears previous tracks, bearings, TOT schedules, and spawns the full scenario deterministically; supports `LoadFromJson(string json)` for in-memory editor previews and headless tests.
3. **`ObjectiveEvaluator` & `DoctrineGrader`:**
   - Live objective tracking (`Pending`, `Completed`, `Failed`) + end-of-mission **Tactical Grade (`A–F` + 0–100 score)** computed from:
     - `MissionOutcome` (40 pts),
     - `RoeCompliance` (20 pts — heavy penalty for firing on Neutral vessels or unverified Unknowns under `WeaponsTight`),
     - `MagazineEfficiency` (20 pts — SM-6/NSM exchange ratio vs. threats neutralized),
     - `EmconAndLogisticsDiscipline` (20 pts — avoiding unnecessary emissions during SATVUL windows + force/CLF preservation).

### Verification Gate
1. `dev/scenarios/ScenarioSelfTest.cs` (`--scenario-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Round-trip JSON serialize/deserialize of a complete `ScenarioDefinition`; verify `DoctrineGrader` deducts points on a Neutral ROE violation and rewards high magazine exchange ratio.
   - **Part B (Live Load & Batch):** `ScenarioLoader` spawns a 4-unit test scenario with `Ruleset` toggles applied, runs headless, evaluates objectives, and runs a 3-iteration `CoaBatchRunner --coa-scenario=...` cleanly without leaking state between runs.
2. Regression: `--miw-selftest`, `--campaign-selftest`, `--opfor-selftest`, `--ato-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/scenarios-grading.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: 5 Progressive Training & Capstone JSON Scenarios

```markdown
Implement Phase 2 of Slice 6 (Scenarios & Editor): Author and headless-verify 5 progressive JSON scenarios in `scenarios/` covering the full TAO → CWC → JFMCC curriculum.

Follow the exact schema and conventions of `docs/workflows/scenarios-grading.md`.

### Scope & Non-Goals
- Author 5 valid, playtested JSON scenario files in `res://scenarios/` using only existing units, procedural seeds, and systems—zero C# hacks:
  1. `01_dark_ocean_pid.json` — **Dark Ocean 101 (TAO):** 2 Blue DDGs + 1 MH-60R + 6 Neutral AIS `cargo_ship`s vs. Red `Houbei` SAG + AIS-spoofing vessel under `WeaponsTight` & `PassiveSonarBearingOnly`. Objective: positively ID and neutralize hostiles with 0 neutral casualties.
  2. `02_saturation_fight_hurt.json` — **Kill-Web & Fight-Hurt (CWC):** Blue DDG-51 + LCS-2 + P-8 CEC relay vs. Red `AggressiveSaturation` raid (`Shahed-136` + `MALD` + `H-6K / YJ-12` + `YJ-83 TEL`). Objective: preserve DDG/LCS and survive 2 saturation waves.
  3. `03_eabo_strait_denial.json` — **EABO & True WSM (Operational):** Blue NMESIS + G/ATOR + Virginia SSN (True WSM comms lockout!) + CLF oiler vs. Red chokepoint transit (`AsymmetricGrayZone`). Objective: deny strait transit while keeping EABO & CLF intact.
  4. `04_air_wing_bastion.json` — **Air Wing & ATO (AWC):** Blue/Red island airfields & carrier deck cycles managing AEW/CEC relief orbits, `J-11B` BARCAP, `JH-7A`/`H-6K` strike packages, and standoff EW corridors.
  5. `05_joint_maritime_campaign.json` — **Full Theater Campaign Capstone (JFMCC):** All systems enabled (`Dark Ocean + Kill-Web + Theater Logistics + SATVUL + MIW/MCM + OpFor AI + ATO`), playable in either `CompressedOperational` or `RealisticTraining` mode.
- Build `dev/scenarios/CurriculumSelfTest.cs` (`--curriculum-selftest`).

### Verification Gate
1. `dev/scenarios/CurriculumSelfTest.cs` (`--curriculum-selftest`, exit 1 on failure):
   - Loads every `res://scenarios/*.json` via `ScenarioLoader`, validates every referenced `.tres`/model/seed exists, steps each scenario headless for 60 s of simulated time (x15) verifying zero runtime exceptions, zero NaN positions, valid `OpordBriefing` metadata, and valid `ObjectiveEvaluator` state.
2. Regression: `--scenario-selftest` and `--tuning-selftest` exit 0.
3. Document the 5 scenarios in `docs/workflows/scenarios-grading.md`.
```

---

### Prompt 3 — Phase 3: Pre-Mission OPORD Briefing Room & Post-Mission AAR Debrief UI

```markdown
Implement Phase 3 of Slice 6 (Scenarios & Editor): Scenario Selector, Pre-Mission OPORD Briefing Room (with Pre-H-Hour Planning Pause), and Post-Mission AAR Tactical Debrief UI (`ui/scenarios/`).

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and `docs/workflows/scenarios-grading.md`.

### Scope & Non-Goals
- Build `ui/scenarios/ScenarioBrowser.cs`, `ui/scenarios/OpordBriefingScreen.cs`, and `ui/scenarios/AarDebriefScreen.cs`.
- Do NOT build the drag-and-drop Scenario/OOB Editor yet (Phase 4).

### Locked UI/UX Contract
1. **`ScenarioBrowser.cs`:**
   - Lists all `res://scenarios/*.json` and `user://scenarios/*.json` with difficulty/focus tags (`TAO`, `CWC`, `JFMCC`), `CompressedOperational` / `RealisticTraining` mode toggle, and a `BRIEFING` button.
2. **`OpordBriefingScreen.cs` (Pre-H-Hour Commander's Briefing):**
   - Clean tabbed military OPORD layout: **SITUATION & INTEL** (uncertain intel estimate only—never leaks Red ground truth), **ENVIRONMENT & SATVUL** (weather, sea state, thermocline depth, upcoming enemy satellite passes), **ROE & RULESET** (active realism switches + ROE card), and **BLUE OOB** (starting fleet, fuel, VLS loadouts).
   - Two launch buttons: **`ENTER PRE-H-HOUR PLANNING`** (loads scene paused at `T-00:00` so player can assign initial EMCON, DC Policy, WSM zones, OPTASKs, and ATO orbits before clicking `COMMENCE OPS`) and **`LAUNCH IMMEDIATELY`**.
3. **`AarDebriefScreen.cs` (Post-Mission Tactical Debrief):**
   - Displays Mission Result (`VICTORY / PARTIAL / DEFEAT`), overall **War-College Grade (`A–F`)**, 4-bar breakdown (`Mission`, `ROE`, `Magazine Efficiency`, `EMCON & Logistics`), key casualty/expenditure ledger, and a 1-click **`OPEN AAR REPLAY (CIC / GOD VIEW)`** button launching `AarReplayBar`.

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/scenarios/`.
2. Capture look checks (`godot --path . --resolution 1920x1080 -- --capture opord_briefing_ui`) verifying Scenario Browser, OPORD Briefing tabs, and AAR Debrief screen render cleanly at 1920×1080.
3. Regression: `--curriculum-selftest`, `--scenario-selftest`, `--tuning-selftest` exit 0.
```

---

### Prompt 4 — Phase 4: Visual Scenario & Order-of-Battle (OOB) Editor (with Monte Carlo Hook)

```markdown
Implement Phase 4 of Slice 6 (Scenarios & Editor): In-game Visual Scenario & OOB Editor with live procedural seed preview, click-to-place units/minefields/sites, ruleset & objective configuration, JSON save/load, and 1-click Monte Carlo COA runner (`ui/scenarios/ScenarioEditor.cs`).

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and `docs/workflows/scenarios-grading.md`.

### Scope & Non-Goals
- Build `ui/scenarios/ScenarioEditor.cs` and `dev/scenarios/EditorSelfTest.cs` (`--editor-selftest`).
- Must output standard `ScenarioDefinition` JSON files saved to `user://scenarios/<id>.json` (immediately playable in `ScenarioBrowser`).

### Locked UI/UX Contract
1. **Left Palette (OOB & Map Setup):**
   - Procedural `MapSeed` spinner + `REGENERATE MAP` button, Weather / Sea State / Thermocline / Start Hour controls.
   - Side selector (`BLUE / RED / NEUTRAL`) + categorized unit palette (`Ships`, `Submarines`, `Aircraft`, `EABO Vehicles`, `Minefields`).
   - Left-click sea/island in 3D viewport to place unit; drag to reposition; scroll/handle to rotate heading; Delete key to remove.
2. **Right Inspector (Unit, Ruleset & Objectives):**
   - Selected unit properties: Callsign, Fuel %, Ammo %, Starting EMCON, AIS mode (`Normal/Dark/Spoof`), DC Policy, and optional initial OPTASK / WSM Zone.
   - **Ruleset & OpFor Tab:** Checkboxes for every realism toggle (`Dark Ocean`, `Kill-Web`, `True WSM`, `SATVUL`, `Air Wing`), `CampaignMode`, and `OpforDoctrine`.
   - **OPORD & Objectives Tab:** Editable briefing text fields + add/remove Victory Objectives.
3. **Top Action Bar:**
   - `NEW`, `LOAD`, `SAVE JSON`, **`PLAY SCENARIO`** (launches straight into `OpordBriefingScreen`), and **`RUN 10x MONTE CARLO COA`** (runs `CoaBatchRunner` on the current draft and displays a live win-rate / loss / VLS expenditure summary popup!).

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/scenarios/`.
2. `dev/scenarios/EditorSelfTest.cs` (`--editor-selftest`, exit 1 on failure):
   - Programmatically constructs a scenario via `ScenarioEditor`'s model API, saves to temp JSON, reloads it via `ScenarioLoader`, verifies unit count/positions/ruleset match 1:1, and runs a 2-iteration Monte Carlo batch.
3. Capture look check (`godot --path . --resolution 1920x1080 -- --capture scenario_editor_ui`) verifying clean 1920×1080 layout.
4. Regression: full scenario suite (`--editor-selftest`, `--curriculum-selftest`, `--scenario-selftest`, `--tuning-selftest`) exits 0.
```
