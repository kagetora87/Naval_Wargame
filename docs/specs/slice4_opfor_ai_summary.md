# Slice 4 Summary: Adaptive OpFor Operational AI

This document summarizes all five phases of **Slice 4 (Adaptive OpFor Operational AI)** implemented and verified in `d:\Naval Wargame`, with visual diagrams showing how Red's Fog-of-War intelligence, layered ISR, multi-axis strikes, honest BDA/logistics, and selectable doctrines work together.

> [!NOTE]
> **Backward-Compatible Opt-In Design:** `OpforRules.Enabled` defaults to `false` in [opfor_rules.tres](../../ai/opfor/opfor_rules.tres) and all doctrine presets so existing scenarios and selftests remain completely unaffected unless OpFor AI is explicitly enabled.

---

## 1. End-to-End Architecture & Fog-of-War Isolation

The core rule of Slice 4 is **strict Fog-of-War honesty**: Red never peeks at Blue's `GlobalPosition`, `Speed`, `HullState`, or missile stocks. Every AI controller reads only Red's own sensor tracks (`OpforPicture`) and Red's own units.

```mermaid
flowchart LR
    subgraph BlueTruth["Blue Ground Truth (Blocked by Fog of War)"]
        B1["Blue Ships & HullState"]
        B2["Blue NMESIS Vehicles"]
        B3["Blue VLS / Ammo Stocks"]
    end

    subgraph RedSensors["Red Organic Sensors (Side 1)"]
        R1["Red Radar TrackFiles"]
        R2["Red ESM BearingTrackFiles"]
        R3["Observed Launch Datums"]
        R4["MilitiaShadower (Visual & ESM)"]
    end

    subgraph OpforBrain["Adaptive OpFor AI Core (ai/opfor/)"]
        PIC["Phase 1: OpforPicture (Honest Contacts & Defense Weights)"]
        DIR["Phase 1: OpforDirector (Posture State Machine)"]
        ISR["Phase 2: OpforIsrCommander (Scout Dispatch & Red EMCON)"]
        STR["Phase 3: OpforStrikeCommander (Multi-Axis TOT & Counter-Battery)"]
        BDA["Phase 4: OpforBdaAndLogistics (Honest BDA, Pier Reload & TEL Scoot)"]
        PRE["Phase 5: OpforPresets (3 Selectable Doctrines)"]
    end

    subgraph Outputs["Execution & Analysis"]
        TOT["TotScheduler / TotStrikePackage"]
        AAR["AarRecorder (God-View-Only Markers)"]
        COA["CoaBatchRunner (--opfor-doctrine)"]
    end

    BlueTruth -. "Physical detection only (radar, ESM, sight)" .-> RedSensors
    R1 --> PIC
    R2 --> PIC
    R3 --> PIC
    R4 --> R1

    PRE --> DIR
    PRE --> ISR
    PRE --> STR
    PRE --> BDA

    PIC --> DIR
    PIC --> ISR
    PIC --> STR
    PIC --> BDA

    DIR --> ISR
    DIR --> STR
    BDA --> DIR
    BDA --> STR

    STR --> TOT
    DIR --> AAR
    STR --> AAR
    BDA --> AAR
    PRE --> COA
```

---

## 2. Phase 1 & Phase 2: Posture State Machine & Red EMCON Discipline

[OpforDirector.cs](../../ai/opfor/OpforDirector.cs) drives Red's operational posture from [OpforPicture.cs](../../ai/opfor/OpforPicture.cs), while [OpforIsrCommander.cs](../../ai/opfor/OpforIsrCommander.cs) automatically enforces matching standing EMCON states (`Bravo` / `Charlie` / `Delta`) on Red surface combatants and dispatches scouts outside Blue's estimated SAM envelope.

```mermaid
stateDiagram-v2
    [*] --> Reconnaissance
    Reconnaissance --> Stalking: LOB cue or stale fix acquired
    Stalking --> StrikeCommit: FirmTrack held and salvo stock ready
    Stalking --> Reconnaissance: Sensors blinded and tracks dropped
    StrikeCommit --> Exploitation: Honest BDA detects Crippled target
    StrikeCommit --> Reconnaissance: Sensors destroyed and picture lost
    Exploitation --> StrikeCommit: Pivot to remaining intact HVU
    Exploitation --> Reconnaissance: Target SunkAssumed and area clear
    Reconnaissance --> Preservation: Force or ammo below threshold
    Stalking --> Preservation: Force or ammo below threshold
    StrikeCommit --> Preservation: Force or ammo below threshold
    Exploitation --> Preservation: Force or ammo below threshold

    note right of Reconnaissance
        Red EMCON: Bravo (silent radar)
        Militia shadowers and passive ESM search
    end note

    note right of Stalking
        Red EMCON: Charlie (intermittent blink)
        Scouts investigate LOB outside SAM ring
    end note

    note right of StrikeCommit
        Red EMCON: Delta (closing to launch)
        Multi-axis TOT raid + precursor wave
    end note
```

### Key Phase 1–2 Capabilities
- **Honest Contact Fidelity (`IntelQuality`):** `Unknown` → `LobCueOnly` → `StaleFix` → `LaunchDatum` → `FirmTrack` (gated by `StrikeMaxErrorM`, `FirmMinTrackQuality`, and `FirmMinTq`).
- **Defense-Weight Estimation:** Infers `EstimatedDefenseWeight` purely from observed ship class, military radar emissions, and nearby supporting escorts within `EscortSupportRadiusKm`.
- **Maritime Militia Shadowers ([MilitiaShadower.cs](../../ai/opfor/MilitiaShadower.cs)):** Civilian `cargo_ship.gltf` silhouette, `AisMode.Normal`, silent radar (`EmconState.Bravo`), speed `≤ 16 kn`, shadows Blue task groups at `14 km` standoff and relays covert optical/ESM tracks into Red `TrackFiles`—creating a realistic Blue ROE dilemma.
- **Genuine Blindness Degradation:** Destroying Red's mountain `FixedRadarSite` and recalling scouts causes Red to lose firm tracks and fall back to `Reconnaissance` (`WaitingForSatellitePass = true`).

---

## 3. Phase 3: Layered ISR to Multi-Axis TOT Strike Kill Chain

When Red holds a firm track on a Blue task group, [OpforStrikeCommander.cs](../../ai/opfor/OpforStrikeCommander.cs) prioritizes `HighValueUnit` (CLF oiler / carrier) over escorts, sizes the salvo from `Ceil(EstimatedDefenseWeight * SaturationFactor)`, and plugs directly into Kill-Web Phase 5's [TotStrikePackage.cs](../../weapons/strike/TotStrikePackage.cs) and [TotScheduler.cs](../../weapons/strike/TotScheduler.cs).

```mermaid
sequenceDiagram
    participant Blue as Blue Task Group (DDG + CLF Oiler)
    participant Militia as Red MilitiaShadower / Scout
    participant Picture as OpforPicture & Director
    participant Strike as OpforStrikeCommander & TotScheduler
    participant BDA as OpforBdaAndLogistics

    Blue->>Militia: Radar emission or visual sighting
    Militia->>Picture: Covert datalink / radar FirmTrack (CLF Oiler = HVU)
    Picture->>Strike: Posture = StrikeCommit (Priority: HighValueUnit)
    Note over Strike: Sizes salvo from defense weight x SaturationFactor
    Note over Strike: Computes >= 45 deg multi-axis dogleg waypoints around lead aimpoint
    Strike->>Blue: T-15 s Precursor Wave (Shahed-136 / MALD to soak Blue VLS)
    Strike->>Blue: T-0 s Main AShM Wave (2+ axes, <= 4 s TOT spread)
    Strike->>BDA: RegisterStrikeArrival(contact, TotTime)
    Note over BDA: Observes track over 90 s BDA window (never reads Blue HullState)
    Blue-->>BDA: Speed drops >= 35% or radar goes dark
    BDA->>Picture: BdaAssessment = Crippled -> Posture = Exploitation
```

---

## 4. Phase 3 & Phase 4: Counter-Battery vs. Shoot-and-Scoot & Red Logistics

Both sides play by honest spatial and logistical rules:
- **Red Counter-Battery vs. Blue EABO:** Red OWA drones dive onto the recorded `LaunchDatum` pad coordinates (`GroundTargetPoint` in [DecoyDrone.cs](../../weapons/decoys/DecoyDrone.cs)). If Blue's NMESIS scoots away in time, Red slams into the empty pad.
- **Red Force Preservation & Logistics ([OpforBdaAndLogistics.cs](../../ai/opfor/OpforBdaAndLogistics.cs)):** Winchester (`< 25%` ammo) or damaged (`< 50%` hull) Red warships disengage to the nearest *intact* Red `Pier` or `Shipyard` (automatically skipping bombed-out piers), while Red coastal `YJ-83 TEL` trucks automatically execute `EaboShootAndScoot` along Red island roads after firing.

```mermaid
flowchart TD
    subgraph BlueEabo["Honest Counter-Battery vs. Blue EABO"]
        N1["Blue NMESIS fires from island pad"] --> N2["Red observes LaunchDatum at pad coords"]
        N1 --> N3["Blue NMESIS scoots 1.1 km along road"]
        N2 --> N4["OpforStrikeCommander queues Shahed-136 CB"]
        N4 --> N5["OWA drones dive onto recorded pad (0 m from pad, misses moved NMESIS)"]
    end

    subgraph RedLog["Red Force Preservation & Logistics"]
        L1["Red Warship < 25% ammo or < 50% hull"] --> L2["SelectNearestIntactRedDock (skips destroyed piers)"]
        L2 --> L3["Ship.OrderDockAt(Pier/Shipyard) -> UnrepController reloads & repairs"]
        T1["Red YJ-83 TEL fires salvo"] --> T2["OpforBdaAndLogistics enables EaboShootAndScoot"]
        T2 --> T3["TEL packs up & scoots along Red island roads (clears exposure)"]
    end
```

---

## 5. Phase 5: Three OpFor Doctrines, AAR Telemetry & Monte Carlo COA

[OpforPresets.cs](../../ai/opfor/OpforPresets.cs) ships three `.tres` doctrine profiles selectable live from the **F1 Tuning screen** ([TuningScreen.cs](../../dev/tuning/TuningScreen.cs)) or via CLI `--opfor-doctrine=<name>` in [CoaBatchRunner.cs](../../dev/analysis/CoaBatchRunner.cs).

```mermaid
xychart-beta
    title "Verified 3-Run Monte Carlo COA: Mean Blue SM-6 Expended by Red Doctrine"
    x-axis ["Cautious Bastion", "Asymmetric Gray Zone", "Aggressive Saturation"]
    y-axis "Mean Blue SM-6 Expended" 0 --> 25
    bar [12.7, 17.3, 20.0]
```

| Doctrine Preset | `.tres` File | Strike TQ Gate | Saturation Factor | Precursor Wave | Red EMCON | Retreat Threshold | Tactical Signature |
|---|---|---|---|---|---|---|---|
| **Cautious Bastion** | [cautious_bastion.tres](../../ai/opfor/doctrines/cautious_bastion.tres) | `≥ 10` (`≤ 1500 m`) | `1.15×` | `2×` | Strict (`ON`) | `40%` (early) | Disciplined, stealthy chokepoint defense |
| **Aggressive Saturation** | [aggressive_saturation.tres](../../ai/opfor/doctrines/aggressive_saturation.tres) | `≥ 4` (`≤ 3500 m`) | `1.60×` | `6×` | Aggressive (`OFF`) | `20%` (late) | Heavy multi-axis raids & VLS saturation |
| **Asymmetric Gray Zone** | [asymmetric_gray_zone.tres](../../ai/opfor/doctrines/asymmetric_gray_zone.tres) | `≥ 6` (`≤ 2500 m`) | `1.05×` | `8×` | Strict (`ON`) | `30%` | Fast Militia shadowers, drone swarms, rapid TEL scoot |

### God-View-Only AAR Telemetry ([AarRecorder.cs](../../dev/analysis/AarRecorder.cs))
Every major Red decision automatically emits a timestamped JSON marker with `VisibleInCic = false` (hidden in Blue `CIC VIEW`, visible in `GOD VIEW`):
- `OpforPostureChanged` — why Red escalated from `Reconnaissance` → `Stalking` → `StrikeCommit` → `Exploitation` / `Preservation`.
- `OpforStrikePlanned` — which target Red picked and how many axes/orders were scheduled.
- `OpforCounterBattery` — which pad coordinates triggered Red counter-battery.
- `OpforBdaAssessed` — Red's honest `Crippled` / `SunkAssumed` / `Intact` assessment.

---

## 6. Complete File & Verification Index

| Phase | Core Implementation | Self-Test & CLI Flag | Workflow Doc | Status |
|---|---|---|---|---|
| **Phase 1** | [OpforRules.cs](../../ai/opfor/OpforRules.cs), [OpforPicture.cs](../../ai/opfor/OpforPicture.cs), [OpforDirector.cs](../../ai/opfor/OpforDirector.cs) | [OpforPictureSelfTest.cs](../../dev/opfor/OpforPictureSelfTest.cs) (`--opfor-selftest`, `--opfor-fill`) | [opfor-picture-director.md](../workflows/opfor-picture-director.md) | PASS |
| **Phase 2** | [OpforIsrCommander.cs](../../ai/opfor/OpforIsrCommander.cs), [MilitiaShadower.cs](../../ai/opfor/MilitiaShadower.cs) | [OpforIsrSelfTest.cs](../../dev/opfor/OpforIsrSelfTest.cs) (`--opfor-isr-selftest`) | [opfor-isr-emcon.md](../workflows/opfor-isr-emcon.md) | PASS |
| **Phase 3** | [OpforStrikeCommander.cs](../../ai/opfor/OpforStrikeCommander.cs), [DecoyDrone.cs](../../weapons/decoys/DecoyDrone.cs), [TotScheduler.cs](../../weapons/strike/TotScheduler.cs) | [OpforStrikeSelfTest.cs](../../dev/opfor/OpforStrikeSelfTest.cs) (`--opfor-strike-selftest`) | [opfor-strike-ai.md](../workflows/opfor-strike-ai.md) | PASS |
| **Phase 4** | [OpforBdaAndLogistics.cs](../../ai/opfor/OpforBdaAndLogistics.cs) | [OpforBdaSelfTest.cs](../../dev/opfor/OpforBdaSelfTest.cs) (`--opfor-bda-selftest`) | [opfor-bda-logistics.md](../workflows/opfor-bda-logistics.md) | PASS |
| **Phase 5** | [OpforPresets.cs](../../ai/opfor/OpforPresets.cs), [AarRecorder.cs](../../dev/analysis/AarRecorder.cs), [CoaBatchRunner.cs](../../dev/analysis/CoaBatchRunner.cs), [TuningScreen.cs](../../dev/tuning/TuningScreen.cs) | [OpforDoctrineSelfTest.cs](../../dev/opfor/OpforDoctrineSelfTest.cs) (`--opfor-presets-fill`, `--opfor-doctrine-selftest`) | [opfor-doctrines-aar.md](../workflows/opfor-doctrines-aar.md) | PASS |
