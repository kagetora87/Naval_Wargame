# Carrier Air Wing, Land Airfields & ATO (Slice 5) — Master Design Spec & Prompt Plan

**Target Persona:** Air Warfare Commander (AWC) / Carrier Strike Group Commander / Theater Warfare Planner  
**Scope:** Unified `AirbaseController` for both procedural island airfields and aircraft carriers (`STOBAR` ski-jump vs. `CATOBAR/EMALS` deck cycles, WOD, runway denial), aircraft fuel/afterburner/drop-tanks/loadouts & aerial refueling (AAR), kinematic BVR AAM combat (with autonomous flight crank/notch/pump tactics) & standoff EW escort, Air Tasking Order (ATO) standing orbits with relief-on-station + coordinated Alpha Strike packages, and ATO/Deck CIC UI.  
**Built-In Asset Synergy:** Immediately utilizes `j11`, `jh7` (+ `jh7_tank`), `h6` (+ `yj12`), `pl10`/`pl12`/`pl15`, `p8`, `mv22`, and the 14-piece `assets/buildings/airfield/` + `hangars/` kit already on `main`, while laying down the exact carrier deck-cycle engine for *Liaoning/Shandong* (STOBAR), *Fujian* (EMALS), and US CVNs.

---

## 0. Current Baseline (Already Built — Do Not Re-Implement)

- **Fixed-Wing Aircraft (`aircraft/Aircraft.cs`, `AircraftSettings.cs`, `P8Launcher.cs`):** Cruise flight, turn/bank physics, patrol boxes, `EmconController` integration, `RadarModel` / `Link16` track feeding, `PendingAirFireMission` alignment & weapon release.
- **Flight Deck Wind (`aircraft/FlightDeckWind.cs`, `Helicopter.cs`):** Relative wind-over-deck (WOD) envelope calculations and deck launch/recovery states for shipborne helos.
- **Systems Built in Slices 1–4:** `EmconController`, `EmitterRegistry`, `BearingTrackFiles`, `CecNetwork`, `CountermeasureRules`, `TotStrikePackage`, `TheaterSiteRegistry`, `CampaignRules.LogisticsTimeScale`, `OpforDirector`.

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

1. **Unified `AirbaseController` (Land Airfields + Carriers Share One Engine):**
   - `AirbaseKind` enum: `LandAirfield`, `StobarCarrier` (*Liaoning/Shandong*), `CatobarEmalsCarrier` (*Fujian*/CVN).
   - Both land airfields (bound to `TheaterSiteRegistry` runway/hangar sites) and carriers share the exact same squadron roster, spotted-slot capacity, turnaround queue, and launch/recovery state machine (`Idle`, `Launching`, `Recovering`, `FoulDeck`, `RunwayDamaged`).
   - All turnaround, elevator, and cycle timers scale by `CampaignRules.LogisticsTimeScale` so both `CompressedOperational` and `RealisticTraining` campaign modes work seamlessly.
2. **STOBAR vs. CATOBAR/EMALS Launch Weight Envelope:**
   - Every aircraft loadout computes `TotalTakeoffWeightKg = EmptyWeight + InternalFuel + DropTanks + Ordnance`.
   - `StobarCarrier` enforces a lower `MaxTakeoffWeightKg` (requiring heavy fighters to offload fuel/ordnance, and blocking heavy fixed-wing AEW like KJ-600); `CatobarEmalsCarrier` and `LandAirfield` launch full-load strike and AEW flights.
3. **Autonomous Flight-Level BVR Tactics (No Individual-Jet Micro):**
   - Flights (`AirFlight` of 1–4 aircraft) execute **crank** (hold radar gimbal edge while maintaining AAM datalink), **notch/pump** (turn cold to bleed enemy AAM kinetic energy), and **re-commit** autonomously under their ATO ROE (`WeaponsHold / Tight / Free`), while always allowing manual commander override (Command by Negation).
4. **Backward-Compatibility Gate:**
   - `AirWingRules.EnforceFuelAndDeckOps` defaults to **`false`** in `res://aircraft/airwing_rules.tres` so existing P-8 / OceanTest scenes fly unchanged until enabled in scenarios or selftests.
5. **Repo Standards (Apply to Every Phase):**
   - Quit only via `GameQuit.Request(GetTree())`.
   - Every exported settings field has a `///` XML doc comment with units in brackets: `(kg)`, `(kn)`, `(m)`, `(km)`, `(s)`, `(deg)`, `(0-1)`.
   - Every phase ships `--<sys>-fill`, `--<sys>-selftest` (Part A pure math, Part B live sped-up nodes, Part C regression), F1 Tuning `IReadout`, and `docs/workflows/<name>.md` linked in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: Unified AirbaseController (Land Airfields + STOBAR / EMALS Carrier Deck Cycles & WOD)
   │
   ├──► Phase 2: Aircraft Fuel, Afterburner, Drop Tanks, Modular Loadouts & Aerial Refueling (AAR)
   │       │
   │       ▼
   └──► Phase 3: Kinematic BVR AAM Combat (Crank/Notch/Pump) & Standoff EW Escort (Growler / J-16D)
           │
           ▼
        Phase 4: Air Tasking Order (ATO) — Standing Relief Orbits & Coordinated Alpha Strike Packages
           │
           ▼
        Phase 5: Air Wing Deck Strip & ATO Mission Board UI
```

---

## 3. Ready-to-Run Phase Prompts

Use the 2-line kickoff for each session:
> Read Section 1 (Locked Decisions) and Prompt N in `docs/specs/air_wing_ato_plan.md`, plus the workflow docs it references. Implement **only Phase N**—do not pre-implement anything from later phases.

---

### Prompt 1 — Phase 1: Unified `AirbaseController` (Land Airfields + STOBAR/EMALS Carrier Deck Cycles & WOD)

```markdown
Implement Phase 1 of Slice 5 (Air Wing & ATO): Unified `AirbaseController` supporting both procedural island airfields and aircraft carriers (`STOBAR` ski-jump vs. `CATOBAR/EMALS` cyclic deck ops, WOD checks, and runway/deck damage lockout) (`aircraft/airbase/`).

Follow the exact architecture and conventions of `docs/workflows/theater-logistics.md` and `docs/workflows/tuning-screen.md`.

### Scope & Non-Goals
- Build `aircraft/airbase/AirWingRules.cs` (`res://aircraft/airwing_rules.tres`), `aircraft/airbase/AirbaseSettings.cs` (`land_airfield.tres`, `stobar_carrier.tres`, `emals_carrier.tres`), `aircraft/airbase/AirbaseController.cs`, `aircraft/airbase/SquadronEntry.cs`, F1 Tuning `IReadout`, CLI `--airwing-fill`, and `dev/airwing/AirbaseSelfTest.cs` (`--airbase-selftest`).
- Keep `AirWingRules.EnforceFuelAndDeckOps = false` by default.
- Do NOT implement aircraft fuel burn, AAR tanking, BVR missiles, or ATO packages yet (Phases 2–4).

### Locked Design & Physics Contract
1. **Unified Airbase State Machine (`AirbaseController`):**
   - Tracks `DeckState` (`Ready`, `Launching`, `Recovering`, `FoulDeck`, `Damaged`), `SpottedSlots` (e.g., 6–12 on deck/apron), `HangarCapacity`, and per-aircraft `AirframeState` (`InHangar`, `Elevating`, `SpottedReady`, `Launching`, `Airborne`, `Recovering`, `TurningAround`, `Lost`).
   - **Foul-Deck Lockout:** A carrier cannot launch while `Recovering` or `FoulDeck`; land airfields with parallel taxiways can stagger launch/recovery at `LaunchIntervalSec`.
   - **Turnaround Pipeline:** Recovered aircraft enter `TurningAround` for `TurnaroundSec * CampaignRules.LogisticsTimeScale` (consuming fuel & ordnance from host carrier/site `TheaterSite.VlsStocks`) before returning to `SpottedReady`.
2. **STOBAR vs. EMALS Launch Envelope & WOD:**
   - Launch check validates `totalWeightKg <= AirbaseSettings.MaxTakeoffWeightKg` (blocking overweight heavy strike or AEW aircraft on `StobarCarrier` while permitting them on `CatobarEmalsCarrier` and `LandAirfield`).
   - For carriers (`StobarCarrier` / `CatobarEmalsCarrier`), launch & recovery require `WindOverDeckKnots >= MinWodKnots` (computed via `FlightDeckWind` from host ship speed + `Wind.Speed` relative to heading) and `Conditions.SeaState <= MaxFlightOpsSeaState` (default 6).
   - For `LandAirfield`, binding to a `TheaterSite` locks out fixed-wing launches when `TheaterSite.Operational01 < 0.4f` (runway cratered).

### Verification Gate
1. Run `--airwing-fill` and commit `.tres` files.
2. `dev/airwing/AirbaseSelfTest.cs` (`--airbase-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Verify `StobarCarrier` rejects overweight heavy AEW/strike loadout while `CatobarEmalsCarrier` accepts it; verify `FoulDeck` blocks launches during recovery; verify insufficient WOD blocks carrier launch until ship speeds up / turns into wind; verify cratering land airfield `Operational01 < 0.4` halts launches.
   - **Part B (Live Nodes, x15 time):** Spawn a land airfield + carrier deck, launch a 2-ship flight (`J-11B` / `P-8`), recover it, verify turnaround timer and return to `SpottedReady`.
3. Regression: `--logistics-selftest`, `--radar-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/airbase-carrier-ops.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: Aircraft Fuel, Afterburner, Drop Tanks, Modular Loadouts & Aerial Refueling (AAR)

```markdown
Implement Phase 2 of Slice 5 (Air Wing & ATO): Aircraft fuel endurance, afterburner/dash burn, external drop tanks, modular `.tres` mission loadouts, automatic Joker/Bingo RTB, and Aerial Refueling (AAR) tanker tracks (`aircraft/loadouts/` and `aircraft/aar/`).

Follow the exact architecture and conventions of `docs/workflows/airbase-carrier-ops.md` and `docs/workflows/mobility-environment-ew.md`.

### Scope & Non-Goals
- Build `aircraft/loadouts/AircraftLoadout.cs` (`.tres` presets for `BARCAP`, `MaritimeStrike`, `SeadEw`, `Tanker`, `AewCec`), `aircraft/AirFuelState.cs`, `aircraft/aar/TankerController.cs`, and `dev/airwing/AirFuelSelfTest.cs` (`--airfuel-selftest`).
- Wire `AirFuelState` and `AircraftLoadout` into `Aircraft.cs` (gated by `AirWingRules.EnforceFuelAndDeckOps` so legacy scenes stay unaffected when `false`).
- Do NOT implement BVR AAM combat or ATO package scheduling yet (Phases 3–4).

### Locked Design & Physics Contract
1. **Fuel Endurance, Afterburner & Drop Tanks (`AirFuelState`):**
   - Tracks `InternalFuelKg`, `ExternalFuelKg` (burns external drop tanks first; supports jettisoning empty tanks in combat to shed drag/weight), `CruiseBurnKgPerMin`, `AfterburnerMultiplier` (default `4.2x`), and `TransitSpeed` vs `DashSpeed`.
   - Computes live `BingoFuelKg` dynamically from distance back to host `AirbaseController` (carrier or airfield) + `ReserveFuelMargin` (15%) and `JokerFuelKg = BingoFuelKg * 1.25f`.
   - Emits `JokerReached` (alert to ATO for relief-on-station) and `BingoReached` (automatic RTB unless an active friendly `TankerController` is closer and has offload fuel!).
2. **Modular Loadouts (`AircraftLoadout`):**
   - Configures pylon weapons, drop tanks (`ExternalFuelKg`), EW pod flag, AEW radar override, and total `LoadoutWeightKg` (validated against `AirbaseSettings.MaxTakeoffWeightKg` during Phase 1 launch!).
   - Ready `.tres` loadouts for existing models: `j11_barcap.tres`, `jh7_maritime_strike.tres` (with `jh7_tank.gltf` + `yj83`), `h6k_yj12_strike.tres`, `p8_asw_maritime.tres`.
3. **Aerial Refueling (`TankerController.cs`):**
   - Tanker aircraft (`MQ-25` / buddy-tanker / `KC-130`) flies a racetrack orbit carrying `OffloadFuelKg`.
   - Receiving aircraft within `AarHookupRadiusM` (400 m) matching altitude & speed receives fuel at `TransferRateKgPerSec * LogisticsTimeScale` until full or tanker hits its own Bingo; shooting down the tanker immediately forces dependent strike aircraft to recompute Bingo RTB!

### Verification Gate
1. Run `--airfuel-fill` and commit `.tres` loadouts.
2. `dev/airwing/AirFuelSelfTest.cs` (`--airfuel-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Verify afterburner burns ~4.2× cruise rate; external tank drains before internal; `BingoFuelKg` increases with distance from carrier; STOBAR weight check rejects overweight strike+tank loadout unless fuel is trimmed.
   - **Part B (Live Flights, x15 time):** Strike aircraft flies outbound until `JokerReached`, hooks up with orbiting `TankerController` to top off `InternalFuelKg`, extends reach, then RTBs on `BingoReached` after tanker is shot down.
3. Regression: `--airbase-selftest`, `--logistics-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/air-fuel-loadouts-aar.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 3 — Phase 3: Kinematic BVR AAM Combat (Crank/Notch/Pump) & Standoff EW Escort

```markdown
Implement Phase 3 of Slice 5 (Air Wing & ATO): Kinematic Beyond-Visual-Range (BVR) Air-to-Air Missiles (`PL-10`, `PL-12`, `PL-15`, `AIM-120D`), autonomous flight BVR tactics (crank/notch/pump), and airborne Standoff EW Escort jamming corridors (`weapons/aam/` and `aircraft/bvr/`).

Follow the exact architecture and conventions of `docs/workflows/missile-effects.md`, `docs/workflows/emcon-emitters.md`, and `docs/workflows/nulka-eccm-deconfliction.md`.

### Scope & Non-Goals
- Build `weapons/aam/AamSettings.cs` (`pl15.tres`, `pl12.tres`, `pl10.tres`, `aim120d.tres`), `weapons/aam/AamMissile.cs` (implements `IThreat`), `aircraft/bvr/BvrFlightAi.cs`, `aircraft/bvr/StandoffEwPod.cs`, F1 Tuning `IReadout`, CLI `--bvr-fill`, and `dev/airwing/BvrSelfTest.cs` (`--bvr-selftest`).
- Wire `pl10.gltf`, `pl12.gltf`, `pl15.gltf` into `AamSettings.ModelPath`.
- Do NOT implement ATO mission board scheduling or UI yet (Phases 4–5).

### Locked Design & Physics Contract
1. **Kinematic BVR Missile (`AamMissile.cs`):**
   - Boost-sustain-coast energy model: initial missile energy inherits launcher velocity + altitude density factor (launching at 10,000 m & Mach 1.3 yields ~2× aerodynamic range vs. sea-level subsonic launch).
   - **Midcourse Datalink → Pitbull Active Seeker:** Requires launcher radar track + datalink until `PitbullRangeM` (e.g., 18 km for PL-15/AIM-120D), after which the missile's active radar seeker goes autonomous (`EmitterRegistry` registers `ActiveSeeker` so target ESM/RWR warns!).
   - **Energy Bleed:** High-G turns against maneuvering/pumping targets drain missile speed; below `MinInterceptSpeedMps` the missile stalls/defeats kinematically.
2. **Autonomous Flight BVR Tactics (`BvrFlightAi.cs`):**
   - Governs fighter flights (`1–4` jets) under ATO ROE:
     - **Commit:** Climbs & accelerates to launch envelope, fires at `Rmax` / `Nez` per doctrine.
     - **Crank:** After Fox-3 launch, turns `±50°` off target bearing (staying inside radar gimbal limit `GimbalHalfAngleDeg = 60°`) to slow closure while keeping midcourse datalink alive.
     - **Notch & Pump (Defensive):** On RWR/ESM warning of incoming active AAM, turns `90°` (Doppler notch, degrading enemy radar/seeker look-down track) or turns cold (`180°` pump) at dash speed to bleed enemy AAM energy, then re-commits once threat defeats.
3. **Standoff EW Escort (`StandoffEwPod.cs` — EA-18G / J-16D):**
   - Directional high-power airborne jammer projecting a configurable azimuth cone (`BeamHalfWidthDeg = 22°`) toward enemy surface/air search radars, integrating directly with `Ew.RangeShare` and `EmitterRegistry` to carve a low-detection ingress corridor for friendly strike packages.

### Verification Gate
1. Run `--bvr-fill` and commit `.tres` files.
2. `dev/airwing/BvrSelfTest.cs` (`--bvr-selftest`, exit 1 on failure):
   - **Part A (Pure Physics):** High/fast launch beats low/slow range by ≥ 1.6×; crank keeps target inside 60° gimbal while halving closure rate; pumping target at long range kinematically defeats coasting AAM; `StandoffEwPod` degrades radar inside its 22° corridor and leaves radars outside untouched.
   - **Part B (Live BVR Duel, x8 time):** 2-ship Blue CAP vs 2-ship Red `J-11B` (PL-15) → verify Fox-3 launch, crank maneuver, defensive notch/pump on Pitbull warning, and `StandoffEwPod` shrinking Red search-radar detection range against an ingressing strike flight.
3. Regression: `--airfuel-selftest`, `--airbase-selftest`, `--cm-selftest`, `--esm-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/bvr-aam-ew-escort.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 4 — Phase 4: Air Tasking Order (ATO) — Standing Relief Orbits & Coordinated Alpha Strike Packages

```markdown
Implement Phase 4 of Slice 5 (Air Wing & ATO): Air Tasking Order (`AtoScheduler`) with automatic Relief-on-Station standing orbits (`AEW/CEC`, `BARCAP`, `TANKER`, `ASW`) and synchronized multi-role Alpha Strike Packages (`aircraft/ato/`).

Follow the exact architecture and conventions of `docs/workflows/bvr-aam-ew-escort.md`, `docs/workflows/air-fuel-loadouts-aar.md`, and `docs/workflows/tot-strike-aawc.md`.

### Scope & Non-Goals
- Build `aircraft/ato/AtoMission.cs`, `aircraft/ato/AtoPackage.cs`, `aircraft/ato/AtoScheduler.cs`, and `dev/airwing/AtoSelfTest.cs` (`--ato-selftest`).
- Integrate Alpha Strike weapon release directly with `TotStrikePackage` / `TotScheduler`.
- Do NOT build UI windows yet (Phase 5).

### Locked Design & Rules Contract
1. **Standing Orbits with Automatic Relief-on-Station (`AtoMission`):**
   - Mission types: `AewCecOrbit` (elevated CEC relay hub), `BarcapStation` (BVR air defense barrier), `TankerTrack` (AAR orbit), `AswBarrier` (P-8/helo sonobuoy patrol).
   - Assigned to one or more `AirbaseController`s with `FlightsOnStation` (default 1) and `KeepContinuous = true`.
   - **Auto-Relief Logic:** When the active flight fires `JokerReached` (or is shot down), `AtoScheduler` automatically spots and launches the next ready airframe with matching `AircraftLoadout` from the host airbase/carrier—timing launch so the relief arrives before the outgoing flight hits Bingo (keeping the CEC/CAP umbrella unbroken unless the deck is foul/damaged or the squadron is attrited!).
2. **Coordinated Alpha Strike Package (`AtoPackage`):**
   - Bundles heterogeneous roles onto a single `PushTime` and `TargetTrack` / `TargetSite`:
     - `SweepEscort` (fighters launching first to clear enemy BARCAP)
     - `EwEscort` (standoff jammer positioning on the threat axis `T-60s` ahead of strikers)
     - `Strikers` (`H-6K` / `JH-7A` / `F/A-18` flying synchronized ingress waypoints and firing into a shared `TotStrikePackage` window)
     - `SupportTanker` (optional AAR orbit along the ingress/egress leg).
   - **Alert-5 Scramble:** `AtoScheduler.ScrambleAlert(airbase, threatPos)` immediately launches pre-spotted Alert-5 CAP fighters with minimal deck delay.

### Verification Gate
1. `dev/airwing/AtoSelfTest.cs` (`--ato-selftest`, exit 1 on failure):
   - **Part A (Pure Scheduling):** Verify `JokerReached` triggers relief launch; verify foul/damaged carrier deck delays relief (causing a real gap in AEW/CEC coverage!); verify `AtoPackage` computes staggered push times so Sweep/EW arrive ahead of Strikers.
   - **Part B (Live ATO Ops, x20 time):** Continuous `AewCecOrbit` runs through 1 full Joker→Relief→Recover→Turnaround cycle on a carrier; coordinated `AtoPackage` (`J-11B` sweep + `JH-7A`/`H-6K` strikers) pushes on time and releases a synchronized `TotStrikePackage` salvo; `ScrambleAlert` launches spotted CAP immediately.
2. Regression: `--bvr-selftest`, `--airfuel-selftest`, `--airbase-selftest`, `--tot-selftest`, `--cec-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/ato-packages-relief.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 5 — Phase 5: Air Wing Deck Strip & ATO Mission Board UI

```markdown
Implement Phase 5 of Slice 5 (Air Wing & ATO): Airbase/Carrier Deck Strip, ATO Mission Board, and NTDS overlays for standing orbits, tanker tracks, BVR crank/engagement arcs, and EW jamming corridors (`ui/theater/AtoBoard.cs`, `ui/tactical/`).

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and `ui/tactical/NtdsOverlay.cs`.

### Scope & Non-Goals
- Build `ui/theater/AtoBoard.cs` and update `OwnShipConsole.cs` (for carriers/airfields), `AircraftControlWindow.cs`, and `NtdsOverlay.cs`.
- Do NOT modify any simulation/physics math from Phases 1–4.

### Locked UI/UX Contract
1. **Carrier / Airfield Deck Strip (`OwnShipConsole` when carrier/airfield selected):**
   - Displays `DECK STATE` (`READY / LAUNCHING / RECOVERING / FOUL / DAMAGED`), `WOD` knots badge (green ≥ `MinWodKnots`, amber below), spotted flight slots, turnaround countdowns, and a 1-click **`SCRAMBLE ALERT-5`** button.
2. **`ui/theater/AtoBoard.cs` (Collapsible ATO Drawer):**
   - Lists all active `AtoMission` standing orbits (`AEW`, `BARCAP`, `TANKER`, `ASW`) with live on-station flight fuel % (`JOKER` / `BINGO` badges) and relief-launch ETA.
   - Quick-create buttons for new standing orbits (click-drag on sea) and **Alpha Strike Packages** (pick target, toggle Sweep / EW / Tanker / Strikers, commit).
3. **`NtdsOverlay.cs`:**
   - Draw standing orbit racetracks (`AEW`, `CAP`, `AAR`) with subtle labels, active `StandoffEwPod` jamming corridor wedges, and BVR `Pitbull` AAM vectors.

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/`.
2. Capture look check (`godot --path . --resolution 1920x1080 -- --capture air_wing_ato_ui`) verifying Deck Strip, ATO Board, and orbit racetracks render cleanly without overlapping existing HUD panels.
3. Regression: full Slice 5 selftests (`--ato-selftest`, `--bvr-selftest`, `--airfuel-selftest`, `--airbase-selftest`, `--tuning-selftest`) exit 0.
```
