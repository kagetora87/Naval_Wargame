# Slice 5 Summary: Air Wing & Air Tasking Order (ATO)

This document summarizes all five phases of **Slice 5 (Air Wing & ATO)** implemented and verified in `d:\Naval Wargame`, covering unified land-airfield and carrier flight-deck operations, realistic aircraft fuel/loadouts and aerial refueling, kinematic BVR air combat and standoff electronic warfare, automated Air Tasking Order (ATO) relief-on-station and Alpha Strike scheduling, and the live tactical UI and map overlays.

> [!NOTE]
> **Backward-Compatible Opt-In Design:** `AirWingRules.EnforceFuelAndDeckOps` defaults to `false` in [airwing_rules.tres](../../aircraft/airwing_rules.tres) so legacy scenarios and selftests remain completely unaffected unless full air-wing fuel and flight-deck rules are enabled.

---

## 1. Plain-English Overview

Slice 5 transforms fixed-wing aviation in Naval Wargame from standalone spawned aircraft into a living, logistics-constrained operational air wing:

- **Carriers & Land Airfields Work Like Real Flight Decks (Phase 1):** Land airbases depend on intact runways, fuel, and ordnance depots, while carriers must steam into the wind to generate enough Wind-Over-Deck (WOD) for fixed-wing launches. Ski-jump carriers (STOBAR) can only launch lighter CAP fighters, whereas electromagnetic-catapult carriers (EMALS/CATOBAR) can launch heavy maritime strikers and fixed-wing radar picket aircraft. Carrier decks cannot launch and recover simultaneously (foul-deck lockout), and returning aircraft must go through elevator, refueling, and rearming turnaround cycles.
- **Fuel, Afterburner, Drop Tanks & Aerial Refueling (Phase 2):** Aircraft burn fuel realistically, with afterburner burning roughly 4.2× cruise rate, external drop tanks draining first (and able to be jettisoned in combat to shed weight and drag), and dynamic Joker/Bingo fuel alerts based on distance back to base. Orbiting buddy/theater tankers can top off thirsty aircraft mid-flight—and if a tanker is shot down, dependent flights immediately fall back to Bingo RTB.
- **Kinematic BVR Air Combat & Standoff Jamming (Phase 3):** Air-to-air missiles (PL-15, PL-12, PL-10, AIM-120D) fly true boost-sustain-coast energy profiles where high/fast launches dramatically outrange low/slow shots, transition from midcourse datalink to active Pitbull radar seekers, and bleed energy when chasing maneuvering targets. Fighter flights autonomously execute BVR Commit, Crank, Notch, and Pump tactics, while standoff EW escorts project directional jamming corridors that shrink enemy search-radar detection range for incoming strike packages.
- **Automated Standing Orbits & Coordinated Alpha Strikes (Phase 4):** Commanders can maintain continuous AEW/CEC, BARCAP, Tanker, and ASW umbrellas with automatic Relief-on-Station when active flights reach Joker fuel or suffer losses—while foul or damaged carrier decks create genuine coverage gaps. Multi-role Alpha Strike packages automatically stagger takeoff times so tankers, sweep fighters, and EW escorts arrive ahead of strikers, which then fire a synchronized Time-on-Target (TOT) missile salvo together. Pre-spotted Alert-5 CAP fighters can scramble immediately on afterburner.
- **Flight Deck Strip, ATO Board & Tactical Overlays (Phase 5):** Selecting a carrier or airfield reveals a live Flight Deck Strip (deck state, WOD badge, spotted slots, turnaround countdowns, and a 1-click **Scramble Alert-5** button), a collapsible bottom-left **ATO Board** tracks standing orbits and builds Alpha Strikes, and the tactical map draws orbit racetracks, directional EW jamming wedges, and active Pitbull AAM vectors.

---

## 2. End-to-End Architecture

```mermaid
flowchart LR
    subgraph P1["Phase 1: Airbase & Carrier Ops"]
        AB["AirbaseController\n(Land / STOBAR / EMALS)"]
        WOD["FlightDeckWind & Sea State"]
        ROST["SquadronEntry\n(Hangar -> Spotted -> Launch -> Recover -> Turnaround)"]
    end

    subgraph P2["Phase 2: Fuel, Loadouts & AAR"]
        LO["AircraftLoadout (.tres)\n7 Modular Presets"]
        FUEL["AirFuelState\n(Drop Tanks, 4.2x AB, Joker/Bingo)"]
        TNK["TankerController\n(AAR Racetrack & Offload)"]
    end

    subgraph P3["Phase 3: BVR AAM & EW Escort"]
        AAM["AamMissile & AamSettings\n(PL-15 / PL-12 / PL-10 / AIM-120D)"]
        BVR["BvrFlightAi\n(Commit / Crank / Notch / Pump)"]
        EW["StandoffEwPod\n(±22° Directional Jamming Corridor)"]
    end

    subgraph P4["Phase 4: ATO & Relief-on-Station"]
        MIS["AtoMission\n(AEW / BARCAP / TANKER / ASW)"]
        PKG["AtoPackage\n(Sweep + EW + Tanker + Strikers)"]
        SCH["AtoScheduler\n(Auto-Relief & Alert-5 Scramble)"]
        TOT["TotStrikePackage / TotScheduler"]
    end

    subgraph P5["Phase 5: Air Wing & ATO UI"]
        DECK["OwnShipConsole\n(Flight Deck Strip & Alert-5)"]
        BOARD["AtoBoard Drawer\n(Orbits & Alpha Strike Builder)"]
        NTDS["NtdsOverlay\n(Racetracks, EW Wedges, Pitbull)"]
    end

    WOD --> AB
    LO --> ROST --> AB
    AB --> FUEL
    FUEL --> TNK
    FUEL -->|"Joker / Bingo"| SCH
    AB -->|"Deck State / Foul Lockout"| SCH
    MIS --> SCH
    PKG --> SCH
    SCH --> BVR
    SCH --> EW
    SCH --> TNK
    SCH --> TOT
    BVR --> AAM
    AB --> DECK
    SCH --> BOARD
    SCH --> NTDS
    EW --> NTDS
    AAM --> NTDS
```

---

## 3. Phase-by-Phase Summary

### Phase 1 — Unified `AirbaseController` & Carrier Deck Cycles
- **Core Files:** [AirWingRules.cs](../../aircraft/airbase/AirWingRules.cs), [AirbaseSettings.cs](../../aircraft/airbase/AirbaseSettings.cs), [SquadronEntry.cs](../../aircraft/airbase/SquadronEntry.cs), [AirbaseController.cs](../../aircraft/airbase/AirbaseController.cs)
- **Presets:** [airwing_rules.tres](../../aircraft/airwing_rules.tres), [land_airfield.tres](../../aircraft/airbase/land_airfield.tres), [stobar_carrier.tres](../../aircraft/airbase/stobar_carrier.tres), [emals_carrier.tres](../../aircraft/airbase/emals_carrier.tres)
- **Capabilities:**
  - Unified engine serving both procedural land airfields (`TheaterSite.Operational01 >= 0.40` runway cutoff) and naval carriers (`StobarCarrier` vs. `CatobarEmalsCarrier`).
  - MTOW envelope validation (`TotalTakeoffWeightKg` against `28,000 kg` STOBAR vs. `40,000 kg` EMALS vs. `95,000 kg` Land Airfield).
  - Axial Wind-Over-Deck (`FlightDeckWind`) gating (`≥ 25 kn` STOBAR, `≥ 18 kn` EMALS, within `±20°` of bow) and Sea State `≤ 6` carrier fixed-wing cutoff.
  - Carrier foul-deck lockout (no simultaneous launch + recovery) vs. land-airfield parallel taxiways, plus `CampaignRules`-scaled elevator and turnaround timers consuming aviation fuel and ordnance stocks.
- **Workflow Doc:** [airbase-carrier-ops.md](../workflows/airbase-carrier-ops.md) · **Self-Test:** `--airbase-selftest`

---

### Phase 2 — Aircraft Fuel, Afterburner, Drop Tanks, Modular Loadouts & AAR
- **Core Files:** [AircraftLoadout.cs](../../aircraft/loadouts/AircraftLoadout.cs), [AirFuelState.cs](../../aircraft/AirFuelState.cs), [TankerController.cs](../../aircraft/aar/TankerController.cs)
- **Loadout Presets (7 `.tres`):** [j11_barcap.tres](../../aircraft/loadouts/j11_barcap.tres), [jh7_maritime_strike.tres](../../aircraft/loadouts/jh7_maritime_strike.tres), [h6k_yj12_strike.tres](../../aircraft/loadouts/h6k_yj12_strike.tres), [p8_asw_maritime.tres](../../aircraft/loadouts/p8_asw_maritime.tres), [sead_ew_escort.tres](../../aircraft/loadouts/sead_ew_escort.tres), [tanker_buddy.tres](../../aircraft/loadouts/tanker_buddy.tres), [aew_cec_relay.tres](../../aircraft/loadouts/aew_cec_relay.tres)
- **Capabilities:**
  - `AirFuelState` models internal + external drop-tank fuel, external-first burn, drop-tank drag penalty and combat jettison (`JettisonDropTanks`), `4.2×` afterburner burn multiplier, and dynamic distance-based `Joker` (`1.25×` Bingo) and `Bingo` thresholds.
  - `TankerController` flies an AAR racetrack, manages receiver hookup and fuel offload (`kg/min`) from its own offload tank, and triggers immediate Bingo RTB on dependent receivers if the tanker is destroyed.
- **Workflow Doc:** [air-fuel-loadouts-aar.md](../workflows/air-fuel-loadouts-aar.md) · **Self-Test:** `--airfuel-selftest`

---

### Phase 3 — Kinematic BVR AAM Combat & Standoff EW Escort
- **Core Files:** [AamSettings.cs](../../weapons/aam/AamSettings.cs), [AamMissile.cs](../../weapons/aam/AamMissile.cs), [BvrFlightAi.cs](../../aircraft/bvr/BvrFlightAi.cs), [StandoffEwPod.cs](../../aircraft/bvr/StandoffEwPod.cs)
- **AAM Presets (4 `.tres`):** [pl15.tres](../../weapons/aam/pl15.tres), [pl12.tres](../../weapons/aam/pl12.tres), [pl10.tres](../../weapons/aam/pl10.tres), [aim120d.tres](../../weapons/aam/aim120d.tres)
- **Capabilities:**
  - True boost-sustain-coast rocket kinematics with altitude-dependent air density (high/fast launches achieve `~2.1–2.2×` the kinematic reach of low/slow launches), high-G turn energy bleed, and stall defeat below `260 m/s`.
  - Midcourse radar datalink (`60°` launcher gimbal) transitioning to autonomous `Pitbull` active radar seeker (registered as `EmitterBand.ActiveSeeker` in `EmitterRegistry`).
  - Autonomous `BvrFlightAi` executing `Commit` → Fox-3 launch → `Crank` (`±50°` inside gimbal) → defensive `Notch` (`90°` Doppler notch) / `Pump` (`180°` cold dash) on Pitbull RWR warning.
  - `StandoffEwPod` projects a directional `±22°` jamming corridor integrated directly with `Ew.RangeShare` and `EmitterRegistry`, degrading in-corridor search radars while leaving off-axis radars untouched.
- **Workflow Doc:** [bvr-aam-ew-escort.md](../workflows/bvr-aam-ew-escort.md) · **Self-Test:** `--bvr-selftest`

---

### Phase 4 — ATO Scheduler, Relief-on-Station & Coordinated Alpha Strikes
- **Core Files:** [AtoMission.cs](../../aircraft/ato/AtoMission.cs), [AtoPackage.cs](../../aircraft/ato/AtoPackage.cs), [AtoScheduler.cs](../../aircraft/ato/AtoScheduler.cs)
- **Capabilities:**
  - **Standing Orbits (`AtoMission`):** Continuous `AewCecOrbit`, `BarcapStation`, `TankerTrack`, and `AswBarrier` stations. `AtoScheduler` automatically spots and launches relief airframes on `JokerReached` or attrition, orders relieved aircraft home to recover and turn around, and tracks real coverage gaps whenever a carrier deck is `FoulDeck` or `Damaged`.
  - **Coordinated Alpha Strike (`AtoPackage`):** Bundles `SweepEscort` (`T-120 s`), `EwEscort` (`T-60 s`), `SupportTanker` (`T-150 s`), and `Strikers` (`T-0 s`) onto a single staggered `PushTime`, wiring role controllers and releasing a synchronized `TotStrikePackage` salvo through `TotScheduler` at standoff range.
  - **Alert-5 Scramble:** `ScrambleAlert(airbase, threatPos)` immediately launches pre-spotted Alert-5 CAP fighters on afterburner with `BvrFlightAi` (`WeaponsFree`).

```mermaid
sequenceDiagram
    participant Orbit as AEW_1 (On Station)
    participant ATO as AtoScheduler
    participant Deck as EMALS Carrier Deck
    participant Relief as AEW_2 (Relief)

    Orbit->>ATO: JokerReachedFlag tripped
    ATO->>Deck: EvaluateMissionRelief (checks WOD, Foul/Damaged, MTOW)
    alt Deck Ready
        Deck->>Relief: Launch AEW_2
        Relief->>ATO: Airborne -> Promoted to ActiveEntries
        ATO->>Orbit: OrderRecover(AEW_1)
        Orbit->>Deck: Trap -> Turnaround -> SpottedReady
    else Deck Foul or Damaged
        Deck-->>ATO: Relief Blocked (Coverage Gap recorded)
    end
```

- **Workflow Doc:** [ato-packages-relief.md](../workflows/ato-packages-relief.md) · **Self-Test:** `--ato-selftest`

---

### Phase 5 — Air Wing Deck Strip, ATO Mission Board & NTDS Overlays
- **Core Files:** [AtoBoard.cs](../../ui/theater/AtoBoard.cs), [OwnShipConsole.cs](../../ui/tactical/OwnShipConsole.cs), [AircraftControlWindow.cs](../../ui/tactical/AircraftControlWindow.cs), [NtdsOverlay.cs](../../ui/tactical/NtdsOverlay.cs), [TacticalHud.cs](../../ui/tactical/TacticalHud.cs), [OceanTest.cs](../../scenes/OceanTest.cs)
- **Capabilities:**
  - **Carrier / Airfield Deck Strip (`OwnShipConsole`):** Displays live `DECK STATE` (`READY / LAUNCHING / RECOVERING / FOUL / DAMAGED`), `WOD` knots badge (green ≥ `MinWodKnots`, amber below; or runway `OP%`), spotted/airborne slot counts, active launch/turnaround countdowns, and a 1-click **`SCRAMBLE ALERT-5`** button.
  - **Collapsible ATO Drawer (`AtoBoard`):** Anchored bottom-left with zero overlap against `MOC` (top-center), `OwnShipConsole` (top-right), or the top-left `NTDS / MOC / AAR / ATO` toggle bar. Lists active orbits with fuel %, `JOKER` / `BINGO` badges, and relief ETA/block status; includes click-drag orbit creation (`+ AEW`, `+ CAP`, `+ AAR`, `+ ASW`) and the **Alpha Strike Package** builder (`SWEEP`, `EW T-60`, `TANKER`, `STRIKERS`, `COMMIT ALPHA STRIKE (TOT)`).
  - **NTDS Air Wing Overlays (`NtdsOverlay`):** Renders dashed standing orbit racetracks (`AEW`, `CAP`, `AAR`, `ASW`), live click-drag orbit placement previews, active `StandoffEwPod` `±22°` jamming corridor wedges, and BVR `AamMissile` velocity / `PITBULL` intercept vectors.
  - **Visual Look Check:** `--resolution 1920x1080 -- --capture air_wing_ato_ui` saves `user://captures/air_wing_ato_ui.png`.

---

## 4. Verification & Regression Matrix

All Slice 5 headless verification gates, regression suites, build checks, and look checks pass with exit code `0`:

| Check | Command / Flag | Result |
| --- | --- | --- |
| Clean C# Build | `dotnet build "d:\Naval Wargame\NavalWargame.csproj"` | **0 errors, 0 warnings in `ui/`** |
| Phase 1 Self-Test | `--airbase-selftest` | **PASS (exit 0)** |
| Phase 2 Self-Test | `--airfuel-selftest` | **PASS (exit 0)** |
| Phase 3 Self-Test | `--bvr-selftest` | **PASS (exit 0)** |
| Phase 4 Self-Test | `--ato-selftest` | **PASS — 14/14 (exit 0)** |
| Phase 5 UI Capture | `--resolution 1920x1080 -- --capture air_wing_ato_ui` | **PASS — `1920×1080` zero overlap (exit 0)** |
| Tuning Catalog Integrity | `--tuning-selftest` | **PASS — 158 files, 2226 fields (exit 0)** |
| Cross-Slice Regressions | `--tot-selftest`, `--cec-selftest`, `--logistics-selftest`, `--cm-selftest`, `--esm-selftest` | **ALL PASS (exit 0)** |

## 5. Related Documentation
- [air_wing_ato_plan.md](air_wing_ato_plan.md) — Original Slice 5 architectural specification and locked design decisions.
- [airbase-carrier-ops.md](../workflows/airbase-carrier-ops.md) — Phase 1 workflow & self-test reference.
- [air-fuel-loadouts-aar.md](../workflows/air-fuel-loadouts-aar.md) — Phase 2 workflow & self-test reference.
- [bvr-aam-ew-escort.md](../workflows/bvr-aam-ew-escort.md) — Phase 3 workflow & self-test reference.
- [ato-packages-relief.md](../workflows/ato-packages-relief.md) — Phase 4 workflow & self-test reference.
