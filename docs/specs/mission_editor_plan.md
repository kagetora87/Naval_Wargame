# Dynamic Mission Director, Event Editor & Campaign Builder (Slice 8) — Master Design Spec & Prompt Plan

**Target Persona:** Wargame Scenario Authors & War-College / Military Training Instructors  
**Role in Architecture:** Builds on top of **Slice 7 (Reusable Maps / `IslandLayout.json`)** and **Slice 6 (`ScenarioDefinition` / `ScenarioEditor`)** to add **dynamic mission scripting** (Trigger Zones, Patrol/Shipping Corridors, No-Code Event/Trigger-Condition-Action Director, Live CIC Flash Traffic / Instructor Injects, and Branching Multi-Sortie Campaign Chains)—preserving the exact clean, low-click visual-thumbnail side-bar UX established in Slice 7.

---

## 0. Current Baseline (Slices 1–7 Built)

- **Reusable Maps (Slice 7):** `IslandLayoutDefinition` + `IslandLayoutLoader` (hand-authored bases, roads, power, ports, airfields, trees on any procedural seed).
- **Static Scenarios (Slice 6):** `ScenarioDefinition` JSON, `ScenarioLoader`, `ObjectiveEvaluator`, `DoctrineGrader`, `ScenarioBrowser`, `OpordBriefingScreen`, `AarDebriefScreen`, `ScenarioEditor`, and `CoaBatchRunner`.
- **Persistence & Telemetry:** `CampaignState` (cross-sortie magazines, fuel, hull damage, shipyard queues, site health), `OpforDirector`, `AarRecorder`, `Conditions` (weather/wind/clock).

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

1. **Additive Extension of `ScenarioDefinition` (`SchemaVersion = 2`, 100% Backward Compatible):**
   - Existing v1 JSON scenarios (Slice 6) continue loading unchanged with empty `Zones`, `Routes`, and `Events` lists.
   - `ScenarioDefinition` gains optional blocks: `TriggerZones`, `PatrolRoutes` (unit waypoints, shipping lanes, initial ATO orbits), and `MissionEvents` (`Trigger → Conditions → Actions`).
2. **Pure-C# Deterministic `MissionDirector` Runtime (`world/missions/`):**
   - Evaluates triggers/conditions/actions on game time (never real wall-clock time), works identically in live play AND headless `CoaBatchRunner` Monte Carlo runs!
   - Supports one-shot (`FireOnce = true`) and repeatable (`CooldownSec`) events, plus named boolean/integer **Mission Flags** (`SetFlag`, `FlagEquals`) for clean branching logic without scripting languages.
3. **Clean Low-Click Mission Editor UI (Matching Slice 7's 4-Tab Side Bar):**
   - Zero nested dropdown spaghetti! Left side menu bar with **4 clean tabs**:
     - **`UNITS`** (visual 80×80 thumbnail cards + single `BLUE / RED / NEUTRAL` faction selector)
     - **`ZONES & ROUTES`** (1-click circular/polygon Trigger Zones, Neutral AIS Shipping Lanes, Patrol/Ambush Waypoints)
     - **`EVENTS`** (visual `WHEN → IF → DO` card stack with 1-click presets like *"Spawn Reinforcements on Zone Entry"* or *"Send CIC Flash Traffic"*)
     - **`CAMPAIGN`** (visual node-list linking Missions 1→2A/2B with persistent `CampaignState` carryover).
4. **Live Instructor / White-Cell Inject Console (Training Mode):**
   - In `RealisticTraining` (or when `InstructorMode = true`), an instructor can open a collapsible **White-Cell Inject Drawer** mid-mission to manually fire any authored event, push a live **CIC Flash Traffic** banner/message, shift weather/sea state, or spawn a surprise threat on the fly.
5. **Repo Standards:**
   - Quit only via `GameQuit.Request(GetTree())`. Zero compiler warnings; every phase ships headless selftests (`dev/missions/*SelfTest.cs`) and `docs/workflows/<name>.md` indexed in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: Trigger Zones, Patrol/Shipping Routes & Deterministic MissionDirector Runtime (ECA Engine)
   │
   ├──► Phase 2: Branching Campaign Chains (CampaignChainDefinition + Persistent Carryover Runner)
   │
   └──► Phase 3: Clean 4-Tab Visual Mission Editor UI, CIC Flash Traffic & White-Cell Instructor Drawer
```

---

## 3. Ready-to-Run Phase Prompts

Use the 2-line kickoff for each session:
> Read Section 1 (Locked Decisions) and Prompt N in `docs/specs/mission_editor_plan.md`, plus the workflow docs it references. Implement **only Phase N**—do not pre-implement anything from later phases.

---

### Prompt 1 — Phase 1: Trigger Zones, Patrol/Shipping Routes & `MissionDirector` (ECA Runtime)

```markdown
Implement Phase 1 of Slice 8 (Dynamic Mission Editor): `TriggerZone`, `PatrolRoute` (patrol/shipping lanes), `MissionEvent` (`Trigger → Condition → Action` schema), and the deterministic `MissionDirector` runtime engine (`world/missions/`).

Follow the exact architecture and conventions of `docs/workflows/scenarios-grading.md` and `docs/workflows/opfor-doctrines-aar.md`.

### Scope & Non-Goals
- Build `world/missions/TriggerZone.cs`, `world/missions/PatrolRoute.cs`, `world/missions/MissionEvent.cs`, `world/missions/MissionDirector.cs`, extend `ScenarioDefinition.cs` (backward-compatible v2 fields: `TriggerZones`, `PatrolRoutes`, `MissionEvents`), hook `MissionDirector` into `ScenarioLoader` & `AarRecorder`, and build `dev/missions/MissionDirectorSelfTest.cs` (`--mission-director-selftest`).
- Do NOT build Campaign Chains or Editor UI panels yet (Phases 2–3).

### Locked Design & Rules Contract
1. **Trigger Zones & Routes:**
   - `TriggerZone`: `Id`, `Label`, `Shape` (`Circle` or `Polygon`), `Center`, `RadiusM` / `Vertices`, `ColorTag`. Pure-C# `Contains(Vector3 worldPos)`.
   - `PatrolRoute`: `Id`, `Waypoints` (list of `Vector3`), `Loop` bool, `SpeedKn`, `AssignedUnitCallsigns` (automatically seeds unit move/patrol orders or neutral merchant shipping lanes on scenario load!).
2. **No-Code Event / Trigger-Condition-Action (`MissionEvent`):**
   - **Triggers (`MissionTriggerKind`):** `TimeElapsed(sec)`, `UnitEntersZone(side/callsign, zoneId)`, `UnitLeavesZone`, `UnitDetectedBySide(side, targetCallsign)`, `UnitDamagedOrSunk(callsign, hpShare)`, `SiteOperationalBelow(siteId, threshold)`, `RoeViolated`, `FlagChanged(flagName)`, `ManualInstructorInject`.
   - **Conditions (`MissionConditionKind`):** `FlagIs(name, bool)`, `ElapsedGreaterThan(sec)`, `UnitAlive(callsign)`, `SideUnitCountInZone(side, zoneId, minCount)`.
   - **Actions (`MissionActionKind`):**
     - `SpawnWave(List<UnitSpawnSpec>)` (e.g., launch Red H-6K raid or submarine ambush mid-mission!)
     - `SendFlashTraffic(string headline, string body, FlashSeverity)` (pushes event for CIC HUD + logs to `AarRecorder`)
     - `SetOpforDoctrine(OpforDoctrine)` / `SetUnitEmcon(callsign, EmconState)`
     - `ShiftWeather(string weatherFile, float windSpeedMs)`
     - `SetFlag(name, bool)` / `AddOrUpdateObjective(...)` / `EndMission(MissionOutcome)`.
3. **Determinism & Headless Safety:**
   - `MissionDirector.Tick(double simTime)` runs strictly on simulation time; works inside `CoaBatchRunner` Monte Carlo batches with clean reset between runs.

### Verification Gate
1. `dev/missions/MissionDirectorSelfTest.cs` (`--mission-director-selftest`, exit 1 on failure):
   - **Part A (Pure Math & ECA Logic):** Point-in-circle & point-in-polygon checks; verify `TimeElapsed` + `FlagIs` chaining; verify `FireOnce` fires once and `CooldownSec` throttles repeatable triggers.
   - **Part B (Live Scenario, x15 time):** Spawn Blue DDG sailing into a `TriggerZone` → triggers `SpawnWave` (spawns Red `Houbei` + `FlashTraffic` message) + `ShiftWeather` (raises sea state) + `SetFlag("strait_breached", true)`; verify all 5 existing Slice 6 v1 JSON scenarios still load and pass untouched.
2. Regression: `--scenario-selftest`, `--curriculum-selftest`, `--opfor-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/mission-director.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: Branching Campaign Chains & Persistent Multi-Sortie Runner

```markdown
Implement Phase 2 of Slice 8 (Dynamic Mission Editor): `CampaignChainDefinition` (branching multi-sortie campaign graphs) and `CampaignChainRunner` carrying `CampaignState` (VLS magazines, fuel, hull damage, shipyard repair timers, and site destruction) automatically across missions (`world/campaign/CampaignChain*.cs`).

Follow the exact conventions of `docs/workflows/campaign-satvul.md` and `docs/workflows/mission-director.md`.

### Scope & Non-Goals
- Build `world/campaign/CampaignChainDefinition.cs`, `world/campaign/CampaignChainRunner.cs`, 1 sample 3-mission branching campaign JSON (`res://campaigns/first_island_chain.json` linking existing Slice 6 scenarios), and `dev/missions/CampaignChainSelfTest.cs` (`--campaign-chain-selftest`).
- Do NOT build the visual Editor UI yet (Phase 3).

### Locked Design & Rules Contract
1. **`CampaignChainDefinition` (Portable JSON):**
   - `Id`, `Title`, `Description`, `DefaultMode` (`CompressedOperational` / `RealisticTraining`), `StartNodeId`, and `Nodes`:
     - Each `CampaignNode`: `NodeId`, `ScenarioPath`, `InterSortieHours` (time elapsed for off-screen shipyard repair & pier reload before this sortie), `NextOnVictoryNodeId`, `NextOnPartialNodeId`, `NextOnDefeatNodeId` (null = campaign end).
2. **`CampaignChainRunner`:**
   - Saves/loads live player campaign progress (`user://campaigns/<id>_save.json`) including current `NodeId`, accumulated `DoctrineGrader` scores per sortie, and serialized `CampaignState`.
   - Between missions: captures end-of-sortie `CampaignState`, calls `CampaignState.AdvanceBetweenSorties(node.InterSortieHours)`, resolves the branch (`Victory / Partial / Defeat`), and injects the carried-over state into the next mission via `ScenarioLoader`!

### Verification Gate
1. `dev/missions/CampaignChainSelfTest.cs` (`--campaign-chain-selftest`, exit 1 on failure):
   - **Part A (Pure Graph):** Verify branching selects `NextOnVictoryNodeId` vs `NextOnDefeatNodeId` accurately and terminates cleanly on null.
   - **Part B (Live 2-Sortie Carryover):** Run Sortie 1, expend 6 SM-6 cells and damage DDG hull section, complete Sortie 1 with `Victory` → `CampaignChainRunner` advances 12 inter-sortie hours, loads Sortie 2, and verifies the expended VLS cells / partial shipyard repair carry over accurately into Sortie 2, plus save/reload round-trip.
2. Regression: `--mission-director-selftest`, `--campaign-selftest`, `--scenario-selftest`, `--tuning-selftest` all exit 0.
3. Update `docs/workflows/mission-director.md` with Campaign Chain documentation.
```

---

### Prompt 3 — Phase 3: Clean 4-Tab Visual Mission Editor UI, CIC Flash Traffic & White-Cell Instructor Drawer

```markdown
Implement Phase 3 of Slice 8 (Dynamic Mission Editor): Clean 4-tab visual-thumbnail Mission & Campaign Editor UI (matching Slice 7's zero-clutter side-bar design), live CIC Flash Traffic banner, and collapsible White-Cell Instructor Inject Drawer (`ui/missions/` and `ui/scenarios/ScenarioEditor.cs`).

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and Slice 7's `ui/scenarios/IslandMapEditorPanel.cs`.

### Scope & Non-Goals
- Build `ui/missions/MissionEditorPanel.cs`, `ui/missions/FlashTrafficBanner.cs`, `ui/missions/InstructorInjectDrawer.cs`, and `dev/missions/MissionEditorUiSelfTest.cs` (`--mission-editor-ui-selftest`).
- Do NOT alter Phase 1–2 runtime physics or ECA evaluation rules.

### Locked UI/UX Contract (Clean, Low-Click Visual Design)
1. **Left Side Menu Bar (4 Clean Tabs — Zero Nested Dropdown Clutter):**
   - **`UNITS`:** 80×80 visual `.gltf` thumbnail cards (reusing Slice 7's `SubViewport` thumbnail cache!) + **1 single faction selector** (`BLUE (US) / RED (PLAN) / NEUTRAL`). 1 click picks a unit → click map to place, `Q`/`E` rotate, `Del` remove.
   - **`ZONES & ROUTES`:** 1-click visual tools for **Circle Zone**, **Polygon Zone**, **Patrol Route**, and **Neutral Shipping Lane**—click-drag directly on the 3D ocean/map with live translucent cyan/amber overlays and inline name editing.
   - **`EVENTS`:** Clean vertical stack of readable **`WHEN → IF → DO`** cards + 4 one-click starter templates (*"Ambush on Zone Entry"*, *"Timed Air Raid"*, *"CIC Flash Intel"*, *"Mid-Battle Storm Shift"*). Clicking a zone or unit pill lets you pick directly on the map instead of hunting through long text lists.
   - **`CAMPAIGN`:** Clean node list showing Mission 1 → `WIN` / `LOSS` branch links, `InterSortieHours` spinner, and `SAVE / PLAY CAMPAIGN`.
2. **Live CIC Flash Traffic (`FlashTrafficBanner.cs`):**
   - Compact top-center military flash-message toast (`FLASH // SATINT: 2x HOUBEI DETECTED EXITING NORTH HARBOUR`) with severity color (`INFO` cyan, `WARNING` amber, `FLASH` red) and subtle click-to-acknowledge / log history.
3. **White-Cell Instructor Drawer (`InstructorInjectDrawer.cs`):**
   - Optional collapsible panel (available in `RealisticTraining` / Instructor mode) listing all `ManualInstructorInject` events + quick buttons to send a custom Flash Traffic message, shift weather/sea state, or spawn a surprise threat live during a training exercise.

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/missions/` and `ui/scenarios/`.
2. `dev/missions/MissionEditorUiSelfTest.cs` (`--mission-editor-ui-selftest`, exit 1 on failure):
   - Programmatically authors a mission with 1 `TriggerZone`, 1 `PatrolRoute`, and 1 `MissionEvent` (`UnitEntersZone → SendFlashTraffic + SpawnWave`), saves v2 JSON, reloads via `ScenarioLoader`, and verifies `FlashTrafficBanner` receives the live alert when triggered.
3. Capture look check (`godot --path . --resolution 1920x1080 -- --capture mission_editor_ui`) verifying the 4-tab visual side bar, 3D trigger zone overlay, and Flash Traffic banner render cleanly at 1920×1080.
4. Regression: `--campaign-chain-selftest`, `--mission-director-selftest`, `--mapeditor-p3-selftest`, `--scenario-selftest`, `--tuning-selftest` all exit 0.
```
