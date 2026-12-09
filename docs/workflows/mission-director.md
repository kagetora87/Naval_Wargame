# Dynamic Mission Director, Trigger Zones & Patrol Routes (Slice 8 Phase 1)

Slice 8 Phase 1 extends `ScenarioDefinition` to `SchemaVersion = 2` (100% backward compatible with Slice 6 v1 JSON files) and adds spatial **`TriggerZone`**s, **`PatrolRoute`**s / merchant shipping lanes, a no-code **`MissionEvent`** (`WHEN Trigger -> IF Conditions -> DO Actions`) schema, and the deterministic pure-simulation-time **`MissionDirector`** runtime.

## Files
- `world/missions/TriggerZone.cs`: `TriggerZone` (`Id`, `Label`, `Shape` = `Circle` or `Polygon`, `Center`, `RadiusM`, `Vertices`, `ColorTag`) with pure-C# XZ `Contains(Vector3 worldPos)` (inclusive boundary & concave polygon ray-casting).
- `world/missions/PatrolRoute.cs`: `PatrolRoute` (`Id`, `Label`, `Waypoints`, `Loop`, `SpeedKn`, `AssignedUnitCallsigns`, `IsShippingLane`, `ColorTag`) that automatically seeds move/patrol/shipping-lane orders on scenario load and mid-mission `SpawnWave`, looping cleanly until a commander manual override occurs.
- `world/missions/MissionEvent.cs`: serializable ECA rule types (`MissionEvent`, `MissionTriggerSpec`, `MissionConditionSpec`, `MissionActionSpec`, `FlashSeverity`, `MissionOutcome`).
- `world/missions/MissionDirector.cs`: deterministic `Node` & pure-C# ECA engine (`Tick(double simTime)`), named boolean/integer Mission Flags (`SetFlag` / `SetIntFlag`), one-shot (`FireOnce`) & cooldown (`CooldownSec`) throttling, bounded flag-cascade evaluation, `SpawnWave`, `SendFlashTraffic`, `SetOpforDoctrine`, `SetUnitEmcon`, `ShiftWeather`, `AddOrUpdateObjective`, and `EndMission`.
- `world/scenarios/ScenarioDefinition.cs`: `CurrentSchemaVersion = 2` with optional `TriggerZones`, `PatrolRoutes`, and `MissionEvents` blocks defaulting to empty lists on v1 JSON files.
- `world/scenarios/ScenarioLoader.cs`: spawns `ScenarioRuntime.MissionDirector`, exposes `SpawnUnitWave(...)` for mid-mission reinforcements/ambushes (registering spawned units into `ScenarioRuntime`, `ObjectiveEvaluator`, and `DoctrineGrader`), and clears all state cleanly between `CoaBatchRunner` iterations.
- `world/scenarios/ObjectiveEvaluator.cs`: adds `AddOrUpdateObjective(ObjectiveSpec)` and `ForceEnd(MissionResult, string)` for mid-mission objective updates and `EndMission` actions.
- `dev/analysis/AarRecorder.cs`: logs `AarEventKind.FlashTraffic` (`VisibleInCic = true`) and `AarEventKind.MissionEventFired` (`VisibleInCic = false`, God-View review only).
- `dev/missions/MissionDirectorSelfTest.cs`: `--mission-director-selftest`.
- `world/campaign/CampaignChainDefinition.cs`: portable JSON branching campaign graph (`Id`, `Title`, `Description`, `DefaultMode`, `StartNodeId`, `Nodes` with `InterSortieHours`, `NextOnVictoryNodeId`, `NextOnPartialNodeId`, `NextOnDefeatNodeId`).
- `world/campaign/CampaignChainRunner.cs`: live multi-sortie runner saving/loading `user://campaigns/<id>_save.json`, recording per-sortie `DoctrineGrader` scores, capturing end-of-sortie `CampaignState`, advancing `InterSortieHours` via `CampaignState.AdvanceBetweenSorties`, resolving outcome branches, and injecting carried-over state into `ScenarioLoader` via `ScenarioLoadOptions.CarryoverCampaignState`.
- `campaigns/first_island_chain.json`: sample 3-sortie branching campaign linking existing Slice 6 scenarios (`01_dark_ocean_pid` → `03_eabo_strait_denial` / `02_saturation_fight_hurt` → `05_joint_maritime_campaign`).
- `dev/missions/CampaignChainSelfTest.cs`: `--campaign-chain-selftest`.

## ECA Reference (`MissionEvent`)

### Triggers (`MissionTriggerKind`)
| Trigger | Parameters | Semantics |
|---|---|---|
| `TimeElapsed` | `ElapsedSec` | Fires once simulation clock reaches `ElapsedSec` (repeatable with `CooldownSec`). |
| `UnitEntersZone` | `ZoneId`, optional `Side`, `TargetCallsign` | Edge-triggered when a matching alive unit transitions outside -> inside `ZoneId`. |
| `UnitLeavesZone` | `ZoneId`, optional `Side`, `TargetCallsign` | Edge-triggered when a matching alive unit transitions inside -> outside `ZoneId`. |
| `UnitDetectedBySide` | `Side`, optional `TargetCallsign` | Fires when `Side` holds an active `TrackFiles` or fixed `BearingTrackFiles` contact on target. |
| `UnitDamagedOrSunk` | `TargetCallsign` / `Side`, `Threshold01` | Fires when matching unit is sunk/destroyed or its HP/operational share falls at or below `Threshold01`. |
| `SiteOperationalBelow` | `SiteId`, `Threshold01` | Fires when `TheaterSite.Operational01` drops below `Threshold01`. |
| `RoeViolated` | optional `Side` | Fires when `Missile.AnyLaunched`/`AnyImpacted` (or `NotifyRoeViolation`) records an ROE breach. |
| `FlagChanged` | `FlagName` | Fires when boolean or integer mission flag `FlagName` changes value. |
| `ManualInstructorInject` | — | Never auto-fires during `Tick`; triggered explicitly via `MissionDirector.FireManualInject(eventId)`. |

### Conditions (`MissionConditionKind`)
All conditions support `Negate = true`:
- `FlagIs(FlagName, ExpectedBool)`
- `FlagEquals(FlagName, ExpectedInt)`
- `ElapsedGreaterThan(ElapsedSec)`
- `UnitAlive(TargetCallsign)`
- `SideUnitCountInZone(Side, ZoneId, MinCount)`

### Actions (`MissionActionKind`)
- `SpawnWave(SpawnUnits, AssignPatrolRouteId)`
- `SendFlashTraffic(Headline, Body, Severity)` (`Info`, `Warning`, `Flash`)
- `SetOpforDoctrine(OpforDoctrine, EnableOpfor)`
- `SetUnitEmcon(TargetCallsign, EmconState)`
- `ShiftWeather(WeatherFile, WindSpeedMs, SeaStateOverride)`
- `SetFlag(FlagName, FlagBoolValue)` / `SetIntFlag(FlagName, FlagIntValue)`
- `AddOrUpdateObjective(Objective)`
- `EndMission(Outcome, EndReason)` (`Victory`, `Partial`, `Defeat`)

## Branching Campaign Chains (Slice 8 Phase 2)
- **`CampaignChainDefinition`** (`res://campaigns/*.json`) links multiple `ScenarioDefinition` files into a directed graph where each `CampaignNode` specifies `InterSortieHours` (elapsed off-screen before launching that node) and outcome branches (`NextOnVictoryNodeId`, `NextOnPartialNodeId`, `NextOnDefeatNodeId`; `null` terminates the campaign).
- **`CampaignChainRunner`** persists live progress to `user://campaigns/<id>_save.json` (`CurrentNodeId`, `SortieHistory` with `DoctrineGrader` pillar scores, and serialized `CampaignState`).
- Between sorties, `CompleteCurrentSortie(...)` captures end-of-sortie `CampaignState`, calls `CampaignState.AdvanceBetweenSorties(nextNode.InterSortieHours)` (simulating shipyard repairs, pier VLS reloads, and depot replenishment scaled by `CampaignMode`), and `LaunchCurrentSortie(...)` injects the carried-over state via `ScenarioLoadOptions.CarryoverCampaignState` before `DoctrineGrader` captures its sortie baseline.

## Verification
```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --mission-director-selftest
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --campaign-chain-selftest
```
Regression gate: `--mission-director-selftest`, `--campaign-selftest`, `--scenario-selftest`, `--curriculum-selftest`, `--opfor-selftest`, `--tuning-selftest` must all exit `0`.

---

## Phase 3 — Visual 4-Tab Mission Editor UI, CIC Flash Traffic & White-Cell Instructor Drawer

### 1. Docked 4-Tab Visual Mission Editor (`ui/missions/MissionEditorPanel.cs`)

Accessible directly inside `ScenarioEditor` via the top-bar `MISSION` toggle (alongside `OOB` and `ISLAND MAP`), matching `TacticalStyle` and Slice 7's `IslandMapEditorPanel` low-clutter left sidebar:

- **Tab 0 — `UNITS`:** Single faction selector (`BLUE (US)`, `RED (PLAN)`, `NEUTRAL`) + 80×80 offscreen `SubViewport` `.gltf` thumbnail card grid (cached statically with crisp fallback silhouettes). 1 click picks a unit → click map to place, `Q`/`E` rotate `±15°`, `Del` remove.
- **Tab 1 — `ZONES & ROUTES`:** 1-click visual tools for **Circle Zone** (click-drag on 3D ocean), **Polygon Zone**, **Patrol Route**, and **Neutral Shipping Lane**, rendered as live translucent cyan/amber projected overlays with inline label editing.
- **Tab 2 — `EVENTS`:** 4 one-click starter templates (*Ambush on Zone Entry*, *Timed Air Raid*, *CIC Flash Intel*, *Mid-Battle Storm Shift*) + clean vertical stack of readable `WHEN → IF → DO` cards with direct `PICK ZONE` / `PICK UNIT` map-pick pills.
- **Tab 3 — `CAMPAIGN`:** Branching sortie node list (`CampaignChainDefinition`) showing `WIN ->` / `LOSS ->` links, `InterSortieHours` spinners, `+ ADD SORTIE NODE`, and `SAVE / PLAY CAMPAIGN`.

### 2. Live CIC Flash Traffic (`ui/missions/FlashTrafficBanner.cs`)

Mounted in `TacticalHud`, auto-subscribing to `MissionDirector.Current.FlashTrafficReceived`:
- Top-center military toast (`FLASH // SATINT: 2x HOUBEI DETECTED EXITING NORTH HARBOUR`) with severity color coding (`Info` cyan, `Warning` amber, `Flash` red).
- Click toast or `ACK` to dismiss; `LOG (N)` / `CIC LOG (N)` toggles the collapsible message history drawer.

### 3. White-Cell Instructor Inject Drawer (`ui/missions/InstructorInjectDrawer.cs`)

Mounted in `TacticalHud` (toggled via the `INSTRUCTOR` button when `CampaignRules.Load().Mode == CampaignMode.RealisticTraining` or `InstructorMode = true`):
- Lists all authored `ManualInstructorInject` events from `MissionDirector.Current` with 1-click `FIRE` buttons.
- Provides live controls to transmit custom CIC Flash Traffic, shift weather/sea state (`CLEAR`/`HAZE`/`FOG`/`RAIN`/`STORM` + wind slider), or spawn surprise Red threats (`2x HOUBEI`, `H-6 RAID`, `SSN-774`) mid-exercise.

### Phase 3 Verification Gate

- **Headless UI + Runtime Self-Test:** `Godot_v4.7.2-stable_mono_win64.exe --headless --path . -- --mission-editor-ui-selftest`
  - Programmatically authors a v2 mission (`TriggerZone` + `PatrolRoute` + `UnitEntersZone → SendFlashTraffic + SpawnWave` + `ManualInstructorInject`), saves & reloads via `ScenarioLoader`, steps at 15x until triggered, and verifies `FlashTrafficBanner` receives the live `FLASH` alert and `InstructorInjectDrawer` fires the manual inject.
- **1920×1080 Visual Capture:** `Godot_v4.7.2-stable_mono_win64.exe --path . --resolution 1920x1080 -- --capture mission_editor_ui`
  - Saves `user://captures/mission_editor_ui.png` and `res://captures/mission_editor_ui.png` showing the 4-tab visual thumbnail sidebar, translucent 3D trigger zone & shipping lane overlay, and live CIC Flash Traffic banner.
- **Regression Gate:** `--campaign-chain-selftest`, `--mission-director-selftest`, `--mapeditor-p3-selftest`, `--scenario-selftest`, `--tuning-selftest` all exit `0`.
