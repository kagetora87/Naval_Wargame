# Adaptive OpFor Operational AI (Slice 4) — Master Design Spec & Prompt Plan

**Target Persona:** TAO / CWC / Theater Warfare Planner fighting an authentic, non-cheating Reconnaissance-Strike Complex  
**Core Principle:** **Zero Ground-Truth Cheating.** Red AI reads *only* Red's own `TrackFiles`, `BearingTrackFiles`, Red `OrbitalScheduler` satellite snapshots, and Red ESM/counter-battery datums. If Blue maintains EMCON discipline, dodges Red SATVUL windows, blinds Red's mountain radar, or shoots-and-scoots its NMESIS batteries, Red genuinely loses the bubble.  
**Built-In Asset Synergy:** Directly leverages the OpFor models already on `main` (`Type 022 Houbei`, `YJ-83` + `YJ-83 8×8 TEL`, `H-6K` + `YJ-12`, `JH-7A`, `Shahed-136` + 5-cell truck launcher, `MALD`, `cargo_ship` militia shadowers) and scales seamlessly as `Type 052D` / `054A` / `055` / PLAN carriers are added.

---

## 0. Current Baseline (Dependencies Already Built)

- **Dark Ocean (`docs/specs/dark_ocean_plan.md`):** `EmconController`, `EmitterRegistry`, `BearingTrackFiles`, `SonarSensor`, `AisTransponder`, `PidLedger`, `RoeRules`.
- **Kill-Web (`docs/specs/kill_web_plan.md`):** `CecNetwork`, `FireControlChannels`, `DecoyDrone` (MALD / OWA), `CountermeasureRules` (Nulka / HOJ), `HullState` Fight-Hurt, `TotStrikePackage` / `TotScheduler`.
- **Theater Campaign (`docs/specs/theater_campaign_plan.md`):** `TheaterSiteRegistry`, `FuelState`, `EaboShootAndScoot`, `OptaskExecutor`, `OrbitalScheduler` (SATVUL), `AarRecorder`, `CoaBatchRunner`.

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

1. **Strict Fog-of-War Isolation (`OpforPicture`):**
   - No class under `ai/opfor/` may ever read `Ship.GlobalPosition`, `Ship.Speed`, `HullState`, or `Ready` ammo of an opposing-side unit directly.
   - All Red tactical decisions read exclusively from `OpforPicture` (built from `TrackFiles.Of(redSide)`, `BearingTrackFiles.Of(redSide)`, Red satellite snapshots, and Red observed launch plumes/ESM intercepts).
   - **Test Enforcement:** Every phase's Part A/B selftest explicitly verifies that a dark, unobserved Blue ship is *never* targeted or shadowed by Red.
2. **Reuse Existing Execution Engines:**
   - Red executes strikes via `TotStrikePackage` / `TotScheduler`, maneuvers via `Ship.OrderHeading` / `OrderSpeedKnots` / `RoadNavigator`, and manages emissions via `EmconController`—the exact same APIs Blue uses.
3. **Configurable Operational Doctrines (`OpforDoctrine` enum):**
   - `CautiousBastion`: strict EMCON Bravo/Charlie, defends coastal bastion & chokepoints, commits salvos only on high-TQ firm tracks.
   - `AggressiveSaturation`: pro-active UAV/H-6K sweeps, large multi-axis TOT raids pairing Shahed/MALD precursors with YJ-12/YJ-83 volleys.
   - `AsymmetricGrayZone`: heavy maritime-militia AIS shadowers, Houbei island-hugging ambushes, OWA drone swarms, and coastal TEL shoot-and-scoot.
4. **Backward-Compatibility Gate:**
   - `OpforRules.Enabled` defaults to **`false`** in `res://ai/opfor/opfor_rules.tres` so existing unit tests and static test scenes behave identically until enabled.
5. **Repo Standards (Apply to Every Phase):**
   - Quit only via `GameQuit.Request(GetTree())`.
   - Every exported settings field has a `///` XML doc comment with units in brackets: `(s)`, `(km)`, `(kn)`, `(deg)`, `(0-1)`.
   - Every phase ships `--<sys>-fill`, `--<sys>-selftest` (Part A pure logic, Part B live sped-up nodes, Part C AAR/regression), F1 Tuning `IReadout`, and `docs/workflows/<name>.md` linked in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: Honest OpforPicture & OpforDirector (Posture State Machine)
   │
   ├──► Phase 2: Layered Red ISR, Militia Shadowers & Red EMCON Discipline
   │       │
   │       ▼
   └──► Phase 3: Multi-Axis TOT Strike AI & Counter-Battery vs. Blue EABO
           │
           ▼
        Phase 4: Honest BDA, Re-Attack, Force Preservation & Red Logistics
           │
           ▼
        Phase 5: OpFor Doctrines, AAR Event Logging & Monte Carlo COA Integration
```

---

## 3. Ready-to-Run Phase Prompts

Use the 2-line kickoff for each session:
> Read Section 1 (Locked Decisions) and Prompt N in `docs/specs/opfor_ai_plan.md`, plus the workflow docs it references. Implement **only Phase N**—do not pre-implement anything from later phases.

---

### Prompt 1 — Phase 1: Honest `OpforPicture` & `OpforDirector` Posture State Machine

```markdown
Implement Phase 1 of Slice 4 (Adaptive OpFor Operational AI): Honest Red intelligence picture (`OpforPicture`) and high-level `OpforDirector` posture controller (`ai/opfor/`).

Follow the exact architecture and conventions of `docs/workflows/radar-track-files.md`, `docs/workflows/esm-lob-crossfix.md`, and `docs/workflows/tuning-screen.md`.

### Scope & Non-Goals
- Build `ai/opfor/OpforRules.cs` (`res://ai/opfor/opfor_rules.tres`), `ai/opfor/OpforPicture.cs`, `ai/opfor/OpforDirector.cs`, F1 Tuning `IReadout`, CLI `--opfor-fill`, and `dev/opfor/OpforPictureSelfTest.cs` (`--opfor-selftest`).
- Keep `OpforRules.Enabled = false` by default.
- Do NOT implement unit movement/ISR routing, missile launching, or BDA yet (Phases 2–4).

### Locked Design & Rules Contract
1. **Honest `OpforPicture` (Strict Fog-of-War Isolation):**
   - Aggregates only Red-side (`Side = 1`) knowledge into `OpforContact` records:
     - `IntelQuality`: `LobCueOnly` (single ESM/passive sonar cut), `StaleFix` (aged satellite/coasting track), `FirmTrack` (active radar or cross-fixed ESM with `SemiMajorM <= StrikeMaxErrorM`), `LaunchDatum` (observed Blue missile launch origin/bearing).
     - `EstimatedClass` (`Escort`, `HighValueUnit`, `Submarine`, `AirRelay`, `EaboSite`, `Unknown`) inferred solely from track size/speed/ESM emitter class—never from reading Blue's `Ship` class directly.
     - `EstimatedDefenseWeight` (estimated Blue AAW channel capacity based on observed escort count and military search emitters).
   - Pure C# `OpforPicture.Update(...)` must NEVER reference opposing-side `Ship` positions, speeds, or ammo directly.
2. **`OpforDirector` Operational Posture (`OpforPosture` enum):**
   - Transitions cleanly based on `OpforPicture` and Red force strength:
     - `Reconnaissance`: no firm Blue tracks yet.
     - `Stalking`: at least one `LobCueOnly` or `StaleFix` datum requires tightening.
     - `StrikeCommit`: firm fireable track(s) held and available Red strike inventory ≥ `MinStrikeSalvoRatio * EstimatedDefenseWeight`.
     - `Exploitation`: observed Blue target degraded/crippled (`SpeedDrop` or emitter silent after strike).
     - `Preservation`: Red force combat power or VLS/missile inventory below `PreservationThreshold` (default 30%).

### Verification Gate
1. Run `--opfor-fill` and commit `.tres`.
2. `dev/opfor/OpforPictureSelfTest.cs` (`--opfor-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Verify dark Blue ship produces 0 `OpforContact`s and keeps `OpforDirector` in `Reconnaissance`; single ESM LOB shifts posture to `Stalking`; firm track with sufficient Red strike stock shifts to `StrikeCommit`; depleted Red stock shifts to `Preservation`.
   - **Part B (Live Ships, x8 time):** Blue DDG in `EmconState.Alpha` beyond Red radar range → Red `OpforPicture` stays empty; Blue DDG switches to `EmconState.Delta` → Red ESM intercepts LOB (`Stalking`); Red picket acquires firm track → posture flips to `StrikeCommit`.
3. Regression: `--radar-selftest`, `--esm-selftest`, `--emcon-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/opfor-picture-director.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: Layered Red ISR, Militia Shadowers & Red EMCON Discipline

```markdown
Implement Phase 2 of Slice 4 (Adaptive OpFor Operational AI): Layered Red ISR Commander — maritime militia shadowers, UAV/picket datum investigation, Red EMCON discipline, and genuine blindness degradation (`ai/opfor/OpforIsrCommander.cs`).

Follow the exact architecture and conventions of `docs/workflows/opfor-picture-director.md`, `docs/workflows/emcon-emitters.md`, and `docs/workflows/ais-roe-pid.md`.

### Scope & Non-Goals
- Build `ai/opfor/OpforIsrCommander.cs`, `ai/opfor/MilitiaShadower.cs`, and `dev/opfor/OpforIsrSelfTest.cs` (`--opfor-isr-selftest`).
- Do NOT implement Red missile firing or TOT strike packages yet (Phase 3).

### Locked Design & Rules Contract
1. **Datum Tightening (Find → Fix):**
   - When `OpforPicture` contains a `LobCueOnly`, `StaleFix`, or `LaunchDatum` contact, `OpforIsrCommander` dispatches the nearest available Red scout (`Helicopter`, `Aircraft`, or fast `Houbei` picket) to an investigation waypoint along the LOB/datum box—keeping scouts outside estimated Blue SAM envelope when possible.
   - If Red has no available scouts and its coastal `FixedRadarSite` is knocked out, Red cannot tighten fixes and must wait for the next Red `OrbitalScheduler` pass.
2. **Maritime Militia Shadowers (`MilitiaShadower.cs`):**
   - Civilian-hull Red vessels (`cargo_ship` / trawler with `AisTransponder` in `Normal` mode) patrol shipping lanes passively; upon visually/ESM spotting a Blue task group, they shadow at safe standoff (`ShadowRangeKm`, default 14 km) and relay position updates over covert datalink into Red `TrackFiles`—creating a classic ROE dilemma for Blue!
3. **Red EMCON Discipline:**
   - Red surface combatants run `EmconState.Bravo` during `Reconnaissance`, `EmconState.Charlie` (intermittent blink) during `Stalking`, and switch to `EmconState.Delta` only when closing to launch or defending against incoming missiles.

### Verification Gate
1. `dev/opfor/OpforIsrSelfTest.cs` (`--opfor-isr-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Verify datum prioritization (closest scout assigned to freshest `LobCueOnly`/`StaleFix`); verify Red EMCON maps `Reconnaissance → Bravo`, `Stalking → Charlie`, `StrikeCommit → Delta`.
   - **Part B (Live Units, x12 time):** Blue DDG emits briefly then goes silent → Red `OpforIsrCommander` dispatches a Red scout to the LOB bearing and re-acquires Blue; destroy Red's mountain `FixedRadarSite` + recall scout → verify Red loses firm track and drops back from `StrikeCommit` to `Reconnaissance`.
2. Regression: `--opfor-selftest`, `--emcon-selftest`, `--esm-selftest`, `--roe-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/opfor-isr-emcon.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 3 — Phase 3: Multi-Axis TOT Strike AI & Counter-Battery vs. Blue EABO

```markdown
Implement Phase 3 of Slice 4 (Adaptive OpFor Operational AI): Red Operational Strike Commander — doctrine-sized multi-axis `TotStrikePackage` raids (precursor drones/decoys + main AShM wave) and counter-battery strikes against Blue EABO pads (`ai/opfor/OpforStrikeCommander.cs`).

Follow the exact architecture and conventions of `docs/workflows/opfor-isr-emcon.md`, `docs/workflows/tot-strike-aawc.md`, and `docs/workflows/eabo-shoot-scoot.md`.

### Scope & Non-Goals
- Build `ai/opfor/OpforStrikeCommander.cs` and `dev/opfor/OpforStrikeSelfTest.cs` (`--opfor-strike-selftest`).
- Reuse `TotStrikePackage` and `TotScheduler` from Kill-Web Phase 5—do NOT duplicate launch timing logic.
- Do NOT implement post-strike BDA or Red reload retreats yet (Phase 4).

### Locked Design & Rules Contract
1. **Salvo Sizing & Multi-Axis TOT Packaging:**
   - When `OpforDirector.Posture == StrikeCommit`, select highest-priority firm `OpforContact` (`HighValueUnit` CLF/Carrier > `AirRelay` > radiating `Escort`).
   - Compute required salvo size from `OpforContact.EstimatedDefenseWeight * OpforRules.SaturationFactor` (capped by available Red launchers in range).
   - Build a `TotStrikePackage` combining:
     - **Precursor Wave (`ArrivalOffsetSec = -15f`):** Available `SwarmLauncher` (`Shahed-136` OWA drones / `MALD` decoys) to soak up Blue VLS/channels.
     - **Main AShM Wave (`ArrivalOffsetSec = 0f`):** Multi-axis waypoints from ≥2 separated Red shooters (`Houbei`, `YJ-83 TEL`, `H-6K / YJ-12`, or Red DDGs) so missiles arrive within a 4-second saturation window from separated azimuths (≥45° apart when geometry allows).
2. **Counter-Battery vs. Blue EABO:**
   - When a Blue `NmesisVehicle` fires or a Blue `G/ATOR` / coastal radar radiates and Red detects the `LaunchDatum` / ESM fix, `OpforStrikeCommander` queues a fast counter-battery strike (`Shahed-136` / `YJ-83` / `JH-7A`) on that pad's coordinates—rewarding Blue for shooting-and-scooting before impact!

### Verification Gate
1. `dev/opfor/OpforStrikeSelfTest.cs` (`--opfor-strike-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Verify HVU prioritized over lone escort; verify salvo size scales with `EstimatedDefenseWeight`; verify multi-axis waypoint generator produces ≥45° arrival separation; verify counter-battery targets the recorded `LaunchDatum` (not the NMESIS's live position if it has already scooted!).
   - **Part B (Live Engagement, x10 time):** Red holds a firm track on a Blue DDG + CLF oiler → `OpforStrikeCommander` schedules a `TotStrikePackage` with precursor drones (`T-15s`) + 2-axis AShM salvo; Blue NMESIS fires and scoots 1 km away → verify Red counter-battery hits the empty launch pad rather than magically tracking the moved vehicle!
2. Regression: `--opfor-isr-selftest`, `--opfor-selftest`, `--tot-selftest`, `--decoy-selftest`, `--eabo-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/opfor-strike-ai.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 4 — Phase 4: Honest BDA, Re-Attack, Force Preservation & Red Logistics

```markdown
Implement Phase 4 of Slice 4 (Adaptive OpFor Operational AI): Honest Battle Damage Assessment (BDA), re-attack/finish-the-cripple logic, Red force preservation, and autonomous Red reload/shoot-and-scoot (`ai/opfor/OpforBdaAndLogistics.cs`).

Follow the exact architecture and conventions of `docs/workflows/opfor-strike-ai.md`, `docs/workflows/theater-logistics.md`, and `docs/workflows/fight-hurt-dc.md`.

### Scope & Non-Goals
- Build `ai/opfor/OpforBdaAndLogistics.cs` and `dev/opfor/OpforBdaSelfTest.cs` (`--opfor-bda-selftest`).
- Do NOT build UI panels yet (Phase 5 handles presets & AAR logging).

### Locked Design & Rules Contract
1. **Honest Post-Strike BDA:**
   - Tracks `StrikeArrivalTime` per targeted `OpforContact`. Over the `BdaWindowSec` (default 90 s) after TOT, compares pre-strike vs. post-strike *observed* track behavior:
     - `Crippled`: observed track speed dropped ≥ 35% OR previously active military radar emitter went silent after impact.
     - `SunkAssumed`: firm track dropped and remains absent despite continuous Red sensor coverage.
     - `Intact`: speed and radar emissions unchanged.
   - `Crippled` contacts shift `OpforDirector` to `Exploitation` (smaller finisher salvo or pivot main salvo to remaining intact HVUs); `SunkAssumed` contacts are cleared from the strike queue so Red stops wasting missiles on dead hulls.
2. **Force Preservation, Reload & Red TEL Shoot-and-Scoot:**
   - Any Red ship below `WinchesterAmmoShare` (default 0.25) or `< 50%` hull HP disengages via island-masked transit back to the nearest intact Red `Pier` / `Shipyard` to reload/repair.
   - Red coastal `YJ-83 TEL` and `Shahed` truck launchers automatically execute `EaboShootAndScoot` along Red island roads after firing to evade Blue counter-strikes!

### Verification Gate
1. `dev/opfor/OpforBdaSelfTest.cs` (`--opfor-bda-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Verify observable speed drop + emitter silence classifies contact as `Crippled` without reading Blue's `HullState`; verify Winchester ship routes to nearest intact Red Pier (skipping a destroyed Pier).
   - **Part B (Live Ships, x15 time):** After a simulated strike slows a Blue ship and silences its radar, verify Red BDA marks it `Crippled`; deplete a Red `Houbei` below 25% missiles → verify it disengages to Red Pier to reload; fire Red `YJ-83 TEL` → verify it scoots along the Red island road network.
2. Regression: `--opfor-strike-selftest`, `--opfor-isr-selftest`, `--logistics-selftest`, `--fighthurt-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/opfor-bda-logistics.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 5 — Phase 5: OpFor Doctrines, AAR Event Logging & Monte Carlo COA Integration

```markdown
Implement Phase 5 of Slice 4 (Adaptive OpFor Operational AI): Three selectable OpFor Operational Doctrines (`CautiousBastion`, `AggressiveSaturation`, `AsymmetricGrayZone`), AAR timeline telemetry for Red AI decisions, and Monte Carlo COA batch integration (`ai/opfor/OpforPresets.cs`, `dev/analysis/`, `ui/tactical/`).

Follow the exact architecture and conventions of `docs/workflows/opfor-bda-logistics.md` and `docs/workflows/miw-aar-coa.md`.

### Scope & Non-Goals
- Build `ai/opfor/OpforPresets.cs` (`res://ai/opfor/doctrines/*.tres`), wire Red AI telemetry events (`OpforPostureChanged`, `OpforStrikePlanned`, `OpforCounterBattery`, `OpforBdaAssessed`) into `AarRecorder`, add `--opfor-doctrine=<name>` support to `CoaBatchRunner`, and add an OpFor Doctrine selector to the F1 Tuning screen / scenario header.
- Do NOT rewrite any core physics or Phase 1–4 AI rules.

### Locked Design & Rules Contract
1. **Three Built-In OpFor Doctrine Presets (`.tres`):**
   - `cautious_bastion.tres`: high TQ threshold for strike commit, strict EMCON, early preservation retreat (40% losses), tight chokepoint defense.
   - `aggressive_saturation.tres`: lower TQ threshold, aggressive `SaturationFactor = 1.6`, heavy precursor drone/MALD + multi-axis TOT raids, late retreat (20%).
   - `asymmetric_gray_zone.tres`: prioritizes `MilitiaShadower` AIS masking, coastal `Houbei` ambushes, `Shahed-136` attrition swarms, and rapid TEL shoot-and-scoot.
2. **AAR & Monte Carlo COA Integration:**
   - Every major Red decision logs a timestamped event in `AarRecorder` (hidden in `CIC VIEW`, visible in `GOD VIEW` so trainees can inspect *why* Red found them and *when* Red committed its strike!).
   - `CoaBatchRunner --coa-batch=N --opfor-doctrine=aggressive_saturation` runs reproducible seeded batches against the selected Red doctrine.

### Verification Gate
1. Run `--opfor-presets-fill` and commit `.tres` files.
2. `dev/opfor/OpforDoctrineSelfTest.cs` (`--opfor-doctrine-selftest`, exit 1 on failure):
   - Verify all 3 presets load cleanly, produce distinct behavioral metrics in a 3-run headless `CoaBatchRunner` check, and emit valid `OpforPostureChanged` / `OpforStrikePlanned` markers into `AarRecorder` JSON.
3. Regression: full suite (`--opfor-bda-selftest`, `--opfor-strike-selftest`, `--opfor-isr-selftest`, `--opfor-selftest`, `--miw-selftest`, `--tuning-selftest`) exits 0.
4. Write `docs/workflows/opfor-doctrines-aar.md` and index it in `docs/workflows/README.md`.
```
