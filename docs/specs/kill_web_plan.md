# Kill-Web & Saturation Slice — Master Design Spec & Prompt Plan

**Target Persona:** Composite Warfare Commander (CWC) / AAW Commander (AAWC) / Theater Warfare Planner  
**Scope:** CEC/NIFC-CA horizon-bound vs. engage-on-remote gating, fire-control channel saturation & blind arcs, expendable RF decoys (MALD) & OWA drone swarms, Mk 53 Nulka hovering active decoys + seeker ECCM + hard/soft deconfliction, Fight-Hurt ship services (power/chilled water + priority-policy Damage Control & magazine boundary cooling), multi-platform TOT strike packages + AAWC sector doctrine, and CIC UI.  
**Architecture Standard:** Follows the established repo pattern (`docs/workflows/damage-rules.md`, `docs/workflows/radar-track-files.md`, `docs/workflows/chaff-decoy.md`, `docs/workflows/tuning-screen.md`): pure C# rules + `.tres` settings with `[unit]` doc comments + F1 Tuning `IReadout` + `--<sys>-fill` + headless `Part A / Part B / Part C` selftests + backward-compatible defaults.

---

## 0. Current Baseline (Already Implemented — Do Not Re-Implement)

| Area | Already Built | Gaps Addressed by Kill-Web & Saturation |
|---|---|---|
| **AAW / VLS** | `Sm6VlsLauncher.cs` (24 Mk 41 cells, Dual I SBT ASCM/ASBM modes, `_fleetCommitted` / `_fleetResolved`), `PointDefence.cs` (SeaRAM), `CiwsMount.cs`. | `Sm6VlsLauncher` reads `ThreatPicture.InFlight` omnisciently out to 240 km; no radar-horizon vs. CEC/NIFC-CA elevated-sensor gating; no illuminator/uplink channel cap or superstructure blind arcs; `_fleetCommitted` never breaks under Link-16 jamming. |
| **Threat Library & Soft-Kill** | `ThreatLibrary.cs`, `UnitDoctrine.cs` (`SalvoPolicy`, timeline triggers, `WeaponSystemKind.Nulka` stub), `ChaffCloud.cs` / `ChaffLauncher.cs`, `Jammer.cs`. | No MALD RF decoys or OWA saturation drones (`ThreatCategory.DroneOrDecoy`); `Mk 53 Nulka` is a stub only; no formal seeker-vs-CM matrix (IIR vs RF vs HOJ) or hard/soft fratricide window. |
| **Damage & Hulls** | `HullState.cs`, `ShipDamage.cs`, `DamageSystem.cs`, `FireSpread.cs`: section HP, armour, water/breach/flooding, fire, system knockouts, `SpeedFactor`, `Settle`, `TrimDeg`. | No shared electrical power or chilled-water capacity/load-shedding; no finite Repair Lockers or commander-level DC priority policies; no magazine cook-off / boundary cooling; no list/trim penalties on flight deck, guns, or radar. |
| **Strike Planning & Screen C2** | `FireMissionPlanner.cs` (single-shooter RBL/BOL/waypoints/HOJ), `RouteAnalyzer.cs`, `ScreenCommanderWindow.cs`. | Single shooter per mission (no multi-platform coordinated TOT clock or precursor wave); no AAWC azimuth sector / threat-class ownership per escort. |

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

Locking these contracts ensures Phases 1–6 compose cleanly with each other and with `docs/specs/dark_ocean_plan.md`:

1. **CEC / NIFC-CA Uses Existing `Link16` + `VisionRules.Horizon`:**
   - Phase 1 introduces `sensors/link/CecNetwork.cs` + `CecRules.cs` (`res://sensors/link/cec_rules.tres`).
   - A shooter has **Own-Ship Fire-Control** on a threat if it is within its own radar horizon (`VisionRules.Horizon(radarHeight, threatAlt, SightBy.Radar)`), not land-blocked (`Sight.LandBetween`), and radar is up (respecting `EmconController` if Dark Ocean Phase 1 is present).
   - A shooter has **Engage-on-Remote (CEC)** if a friendly unit with an active sensor holds the threat within its own horizon AND is connected to the shooter via `Link16.CanExchange` (direct or 1-hop airborne relay) with `Ew.RangeShare >= CecMinLinkShare`.
   - Fleet deconfliction (`_fleetCommitted`) is partitioned by connected `Link16`/CEC component: disconnected/jammed ships cannot see each other's committed salvos and will realistically double-engage.
2. **Priority-Policy Damage Control (Zero Locker Micromanagement):**
   - Theater/CWC players set two standing policies per ship (or fleet-wide): `DcPolicy` (`Standard`, `FightThrough`, `SaveTheShip`) and `LoadShedPolicy` (`CombatFirst`, `MobilityFirst`, `Balanced`).
   - Pure C# `ShipServices` + `DcAllocator` run inside `HullState.Step(dt)`—no Godot scene nodes required, so F1 Tuning readouts and Part A selftests run the exact combat math.
3. **Seeker Kind Contract (`SeekerType` enum):**
   - Every guided missile exposes a `SeekerType` (`PassiveIir`, `ActiveRf`, `SemiActiveRf`, `DualRfIir`, `AntiRadiation`) and `EccMGrade` (0..1) so Chaff, Nulka, AECM, and HOJ all evaluate against one shared countermeasure matrix (`weapons/ew/CountermeasureRules.cs`).
4. **Backward-Compatibility Gate:**
   - Every rule that alters existing weapon/damage behavior (`CecRules.EnforceHorizonAndChannels`, `CountermeasureRules.EnforceHardSoftFratricide`, `FightHurtRules.Enabled`) defaults to **`false`** in `.tres` until toggled in scenarios or selftests.
   - All existing selftests (`--damage-selftest`, `--radar-selftest`, `--mobility-selftest`, `--vision-selftest`, `--tuning-selftest`, plus any Dark Ocean selftests already merged) must exit `0` after every phase.
5. **Repo Standards (Apply to Every Phase):**
   - Quit only via `GameQuit.Request(GetTree())`.
   - Every exported settings field has a `///` XML doc comment with units in brackets: `(dB)`, `(km)`, `(m)`, `(kn)`, `(s)`, `(deg)`, `(kW)`, `(0-1)`.
   - Per-class `.tres` files use `DisplayName = "<class> · <part>"`.
   - Every phase ships `--<sys>-fill`, `--<sys>-selftest` (Part A pure math, Part B live sped-up nodes, Part C opt-in integration), F1 Tuning `IReadout`, and `docs/workflows/<name>.md` linked in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: CEC / NIFC-CA, Channels & Blind Arcs
   │
   ├──► Phase 2: Expendable Decoys (MALD) & OWA Drone Swarms
   │
   └──► Phase 3: Mk 53 Nulka, Seeker ECCM & Hard/Soft Deconfliction
           │
           ▼
Phase 4: Fight-Hurt Ship Systems (Power, CW, Priority-Policy DC)  [Independent — can run anytime!]
           │
           ▼
Phase 5: Multi-Platform TOT Strike Packages & AAWC Sector Doctrine
           │
           ▼
Phase 6: Kill-Web & Fight-Hurt CIC UI / NTDS Polish
```

*(Note: Phase 4 touches only `ships/hulls/` and `weapons/damage/rules/`, so it is completely independent of Phases 1–3 and can be executed in any order.)*

---

## 3. Ready-to-Run Phase Prompts

Use the 2-line kickoff for each session:
> Read Section 1 (Locked Decisions) and Prompt N in `docs/specs/kill_web_plan.md`, plus the workflow docs it references. Implement **only Phase N**—do not pre-implement anything from later phases.

---

### Prompt 1 — Phase 1: CEC / NIFC-CA, Fire-Control Channels & Superstructure Blind Arcs

```markdown
Implement Phase 1 of the Kill-Web & Saturation slice: CEC / NIFC-CA engage-on-remote gating, fire-control channel saturation, superstructure blind arcs, and jammed fleet deconfliction (`sensors/link/Cec*.cs` and `weapons/sm6/` / `weapons/PointDefence.cs` / `weapons/ciws/`).

Follow the exact architecture and conventions of `docs/workflows/radar-track-files.md` and `docs/workflows/point-defence.md`.

### Scope & Non-Goals
- Build `sensors/link/CecRules.cs` (`res://sensors/link/cec_rules.tres`), `sensors/link/CecNetwork.cs`, `weapons/FireControlChannels.cs`, `weapons/BlindArcs.cs`, F1 Tuning `IReadout`, CLI `--cec-fill`, and `dev/cec/CecSelfTest.cs` (`--cec-selftest`).
- Wire opt-in checks (`CecRules.EnforceHorizonAndChannels`, default `false`) into `Sm6VlsLauncher`, `PointDefenceLauncher` (SeaRAM), and `CiwsMount`.
- Do NOT implement MALD/OWA drones, Nulka, Fight-Hurt DC, or UI changes in this phase.

### Locked Design & Physics Contract
1. **Horizon vs. Engage-on-Remote (`CecNetwork.CanFireControl`):**
   - Returns `(bool allowed, bool viaCec, Node3D cueSource, string reason)`.
   - **Local Fire Control:** Shooter's own search/FC radar is up, threat is above `VisionRules.Horizon(radarHeight, threatAlt, SightBy.Radar)`, and `!Sight.LandBetween`.
   - **CEC Engage-on-Remote:** Any friendly platform (`Ship`, `Helicopter`, `Aircraft`) holds the threat locally AND connects to shooter via `Link16.CanExchange` (direct or 1-hop airborne relay) with datalink `Ew.RangeShare >= CecMinLinkShare`.
2. **Fire-Control Channel & VLS Cadence Limits (`FireControlChannels`):**
   - Per-ship configurable caps (e.g., DDG-51: `MaxTerminalIlluminators = 3`, `MaxActiveUplinks = 12`, `VlsRippleIntervalSec = 1.5f`).
   - SM-6 active-seeker terminal phase frees illuminators (only consumes an uplink channel during midcourse); SARH mode consumes an illuminator during terminal window (`TerminalIllumSeconds`).
   - When channels are full, new intercepts queue by earliest Time-to-Impact (TTI).
3. **Superstructure Blind Arcs (`BlindArcs`):**
   - Relative-bearing exclusion wedges per mount (e.g., aft SeaRAM/CIWS masked across forward superstructure arc; forward illuminator masked aft). Evaluated in ship-local azimuth; mounts cannot engage threats inside their blind arc until the ship maneuvers to unmask them.
4. **Jammed Fleet Deconfliction:**
   - Partition `_fleetCommitted` queries in `Sm6VlsLauncher` by `CecNetwork.AreConnected(shipA, shipB)`: if two DDGs lose Link-16/CEC (jammed, damaged, or beyond horizon), they no longer share committed counts and will independently engage the same incoming missile.

### Verification Gate
1. Run `--cec-fill` and commit `.tres`.
2. `dev/cec/CecSelfTest.cs` (`--cec-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Sea-skimmer at 50 km blocked without CEC, allowed with airborne P-8/MH-60R relay, blocked again when relay is jammed below `CecMinLinkShare`; channel cap saturation queues excess threats by TTI; blind arc blocks aft mount on bow-on threat and clears after 45° ship turn.
   - **Part B (Live Ships, x8 time):** Two Blue DDGs + airborne MH-60R under `EnforceHorizonAndChannels = true`: verify OTH sea-skimmer engaged via CEC when helo is up, drops to horizon-only when helo Link-16 is off; verify jamming between the two DDGs causes double-engagement of a single threat.
3. Regression: `--radar-selftest`, `--vision-selftest`, `--mobility-selftest`, `--damage-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/cec-channels-blindarcs.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: Expendable RF Decoys (MALD) & OWA Saturation Drone Swarms

```markdown
Implement Phase 2 of the Kill-Web & Saturation slice: Expendable RF Decoys (MALD-style) and One-Way Attack (OWA) Saturation Drone Swarms with Threat-Cost Weapon-Target Allocation hooks (`weapons/decoys/` and `weapons/doctrine/`).

Follow the exact architecture and conventions of `docs/workflows/missile-effects.md` and `docs/workflows/radar-track-files.md`.

### Scope & Non-Goals
- Build `weapons/decoys/DecoyDroneSettings.cs` (`mald.tres`, `owa_drone.tres`), `weapons/decoys/DecoyDrone.cs` (implements `IThreat`), `weapons/decoys/SwarmLauncher.cs`, extend `ThreatCategory` in `ThreatLibrary.cs` & `UnitDoctrine.cs` with `DroneOrDecoy`, add F1 Tuning `IReadout`, CLI `--decoy-fill`, and `dev/decoys/DecoySelfTest.cs` (`--decoy-selftest`).
- Do NOT implement Nulka, Fight-Hurt DC, TOT package UI, or new 3D Blender models (use clean lightweight procedural meshes/trail FX).

### Locked Design & Physics Contract
1. **MALD-Style Expendable RF Decoy (`mald.tres`):**
   - Subsonic (~0.85 Mach), waypoint-capable, zero warhead, carries an **RF Signature Emulator** (`EmulatedCrossSectionM2`, e.g., 5 m²–15 m² to mimic a fighter or heavy AShM on radar).
   - Registers an `ActiveEmitter` / `RadarEcho` with its emulated RCS so long-range search radars classify it as a real missile/aircraft until close-in discrimination (`DiscriminateRangeKm`, or visual/IR sight).
2. **One-Way Attack (OWA) Saturation Drone (`owa_drone.tres`):**
   - Slow (~100–130 kn), low-altitude (30–100 m), small RCS (`0.05 m²`), small warhead (`ExplosionUnits` tuned for superstructure/radar soft damage rather than sinking a DDG), launched in staggered waves (`SwarmLauncher`: 4–20 drones with configurable spacing and azimuth spread).
3. **Threat-Cost WTA in `ThreatLibrary` & `UnitDoctrine`:**
   - Add `ThreatCategory.DroneOrDecoy` (classified when speed < `DroneMaxSpeedMps`, e.g., 95 m/s, and altitude < 500 m, OR once a MALD is discriminated as a decoy).
   - Default presets in `ShipDoctrineController.BuildDefaultPresets()` route `DroneOrDecoy` to **57mm/5" Naval Gun, SeaRAM, and CIWS** (holding SM-6 by default unless overridden in `DoctrineWindow`) so escorts don't waste $4M SM-6s on $20k drones.
   - Add `ThreatPriorityScore(IThreat, Ship)` scoring threats by `(1 / TTI) * ThreatSeverityWeight` so channel-limited escorts engage supersonic AShMs ahead of slow OWA drones.

### Verification Gate
1. Run `--decoy-fill` and commit `.tres` files.
2. `dev/decoys/DecoySelfTest.cs` (`--decoy-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** `ThreatLibrary.ClassifyCategory` separates OWA drone (`DroneOrDecoy`) from subsonic/supersonic AShM; MALD emulated RCS matches fighter/AShM beyond `DiscriminateRangeKm` and reveals decoy inside it; `ThreatPriorityScore` ranks supersonic sea-skimmer above closer slow drone.
   - **Part B (Live Engagement, x8 time):** Launch 8-drone OWA wave + 2 supersonic AShMs at a Blue DDG under `Standard AAW`: verify SM-6 engages the 2 supersonics and holds fire on the OWA drones, while SeaRAM/CIWS engage the drones.
3. Regression: `--cec-selftest`, `--radar-selftest`, `--damage-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/decoys-owa-swarms.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 3 — Phase 3: Mk 53 Nulka Active Decoy, Seeker ECCM & Hard/Soft Deconfliction

```markdown
Implement Phase 3 of the Kill-Web & Saturation slice: Mk 53 Nulka hovering active RF decoy, unified Seeker-vs-Countermeasure ECCM matrix, and Hard-Kill/Soft-Kill fratricide timing (`weapons/ew/` and `weapons/doctrine/`).

Follow the exact architecture and conventions of `docs/workflows/chaff-decoy.md` and `docs/workflows/mobility-environment-ew.md`.

### Scope & Non-Goals
- Build `weapons/ew/CountermeasureRules.cs` (`res://weapons/ew/cm_rules.tres`), `weapons/ew/NulkaSettings.cs` (`res://weapons/ew/nulka.tres`), `weapons/ew/NulkaDecoy.cs`, `weapons/ew/NulkaLauncher.cs`, and activate `WeaponSystemKind.Nulka` (`Fitted = HasNulka`) in `UnitDoctrine.cs`.
- Add `SeekerType` (`PassiveIir`, `ActiveRf`, `SemiActiveRf`, `DualRfIir`, `AntiRadiation`) and `EccmGrade` (0..1) to `NsmSettings` / `Missile` / `Sm6Settings`.
- Add F1 Tuning `IReadout`, CLI `--cm-fill`, and `dev/ew/CmSelfTest.cs` (`--cm-selftest`).
- Keep `CountermeasureRules.EnforceHardSoftFratricide = false` by default for backward compatibility.
- Do NOT implement UI changes or Fight-Hurt DC in this phase.

### Locked Design & Physics Contract
1. **Mk 53 Nulka Hovering Active RF Decoy (`NulkaDecoy.cs`):**
   - Launches from ship deck canister to an offset hover point (`HoverOffsetM`, `HoverAltitudeM`) and **translates laterally/slowly to stay near ship Doppler velocity** for `BurnDurationSec` (default 45 s), broadcasting an amplified RF return (`EffectiveRcsM2`, default 4000 m²).
   - **Seduction Turn Bonus:** If the defending ship turns away from the Nulka's bearing (opening angular separation relative to the incoming missile's line-of-sight), seduction probability increases up to `SeductionTurnBonus` (default +35%).
2. **Unified Seeker-vs-Countermeasure Matrix (`CountermeasureRules`):**
   - `PassiveIir` (NSM): immune to Chaff, Nulka, and RF AECM (0% seduction).
   - `ActiveRf` (Harpoon / RF AShM): low seduction against static Chaff (degraded by `EccmGrade` via Doppler gate), high seduction against **Nulka** (matches ship Doppler!), and if `HomeOnJam` is enabled while ship's SLQ-32 AECM is active, locks onto the jammer instead of being degraded.
   - `DualRfIir`: requires both RF and IR disruption (half seduction from RF-only decoys).
   - `AntiRadiation`: homes on active ship radars/jammers (`EmitterRegistry` / `ShipRadar` / `Jammer`); misses or coasts if ship enters EMCON silence.
3. **Hard-Kill / Soft-Kill Deconfliction:**
   - When `EnforceHardSoftFratricide = true`, if a friendly `ChaffCloud` or active `Jammer` is within `FratricideConeDeg` / `FratricideRangeM` during own `Sm6Missile` or `PointDefence` terminal window, apply `HardSoftPkPenalty` (e.g., −25% $P_k$).
   - `ShipDoctrineController` exposes `SoftKillInhibitedByHardKill` check so well-configured doctrine timelines hold chaff during active interceptor terminal guidance.

### Verification Gate
1. Run `--cm-fill` and commit `.tres` files.
2. `dev/ew/CmSelfTest.cs` (`--cm-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Matrix checks—`PassiveIir` ignores Chaff/Nulka/AECM; `ActiveRf` seduced much more strongly by Nulka than Chaff; seduction turn increases Nulka seduction chance; `EnforceHardSoftFratricide` applies penalty inside cone and zero outside.
   - **Part B (Live Ships, x8 time):** DDG fires `NulkaLauncher` against incoming `ActiveRf` Harpoon → verify Nulka hovers, emits radar echo, and seduces missile off-ship (especially when DDG executes a 45° seduction turn); verify `PassiveIir` NSM flies straight past Nulka; verify `UnitDoctrine.GetFittedSystems()` reports `Nulka` as `Fitted = true`.
3. Regression: `--cec-selftest`, `--decoy-selftest`, `--damage-selftest`, `--mobility-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/nulka-eccm-deconfliction.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 4 — Phase 4: Fight-Hurt Ship Systems (Power, Chilled Water & Priority-Policy DC)

```markdown
Implement Phase 4 of the Kill-Web & Saturation slice: Fight-Hurt ship services (Electrical Power & Chilled Water load-shedding), Priority-Policy Damage Control (finite Repair Lockers), Magazine Boundary Cooling / Cook-Off, and List/Trim combat penalties (`ships/hulls/` and `weapons/damage/rules/`).

Follow the exact architecture and conventions of `docs/workflows/damage-rules.md` and `docs/workflows/tuning-screen.md`.

### Scope & Non-Goals
- Build `weapons/damage/rules/FightHurtRules.cs` (`res://weapons/damage/rules/fight_hurt_rules.tres`), `ships/hulls/ShipServices.cs`, `ships/hulls/DcPolicy.cs`, and integrate them cleanly inside pure-C# `HullState.cs` + `ShipDamage.cs`.
- Wire combat-degradation readouts into `Ship` (`RadarPowerFactor`, `VlsCadenceFactor`, `FlightDeckLockedByList`, `CookOffRisk01`) so `ShipRadar`, `Sm6VlsLauncher`, `Jammer`, `NavalGun`, and `FlightDeckWind` respect them when `FightHurtRules.Enabled == true`.
- Add F1 Tuning `IReadout`, CLI `--fighthurt-fill`, and `dev/damage/FightHurtSelfTest.cs` (`--fighthurt-selftest`).
- Keep `FightHurtRules.Enabled = false` by default so existing `--damage-selftest` expectations remain 100% unchanged when disabled.
- Do NOT implement UI panels yet (Phase 6).

### Locked Design & Physics Contract
1. **Shared Ship Services (`Power` & `ChilledWater`):**
   - Hull sections tagged with engineering systems (e.g., `eng_fwd`, `eng_aft`, `gen_1`, `gen_2`, or fallback proportional to intact engineering sections) supply `PowerCapacity01` and `ChilledWaterCapacity01` (0..1).
   - Consumers: `SpyRadar` (high power + CW), `Vls` (power), `AecmJammer` (power + CW), `Propulsion` (aux power).
   - **Load-Shedding Policy (`LoadShedPolicy` enum — automatic, no micro):**
     - `CombatFirst`: allocates Power/CW to `SpyRadar` + `Vls` first; sheds `AecmJammer` then caps `SpeedFactor`.
     - `MobilityFirst`: preserves `Propulsion` + `Vls`; drops `SpyRadar` to reduced-power factor (e.g., 0.55× range) and sheds `AecmJammer`.
     - `Balanced`: scales all consumers proportionally to available capacity.
2. **Priority-Policy Repair Lockers (`DcPolicy` enum — automatic, no micro):**
   - Each hull class has `RepairLockerCount` (e.g., DDG-51 = 3, LCS-2 = 2, SSN = 2).
   - Each tick in `HullState.Step(dt)`, lockers are greedily assigned to active tasks (`BoundaryCoolMagazine`, `Dewater`, `FightFire`, `RepairCombatSystem`, `RepairPropulsion`) ordered by standing policy:
     - `Standard`: `BoundaryCoolMagazine > Dewater > FightFire > RepairCombatSystem > RepairPropulsion`
     - `FightThrough`: `BoundaryCoolMagazine > RepairCombatSystem > FightFire > Dewater > RepairPropulsion`
     - `SaveTheShip`: `BoundaryCoolMagazine > Dewater > FightFire > RepairPropulsion > RepairCombatSystem`
   - Tasks without an assigned locker progress at 0 (fires keep growing, breaches keep flooding, downed systems stay down) so triage genuinely matters.
3. **Magazine Boundary Cooling & Cook-Off:**
   - Any section containing a VLS/magazine system (or adjacent to a section with `Fire >= CookOffFireThreshold`) accumulates `MagazineHeat01` at `HeatRisePerSec`.
   - Assigning a locker to `BoundaryCoolMagazine` halts/reverses heat buildup; if `MagazineHeat01 >= 1.0`, triggers catastrophic secondary magazine detonation (massive damage to that section + adjacent sections, destroying remaining cells in that VLS module).
4. **List & Trim Combat Penalties:**
   - Compute `ListDeg` from asymmetric/section flooding (or `TrimDeg` + damage heel); when `|ListDeg| > FlightDeckMaxListDeg` (default 8°), set `FlightDeckLockedByList = true` (blocking helo launch/recovery); above `GunMaxListDeg` (default 12°), degrade gun accuracy and radar horizon tilt.

### Verification Gate
1. Run `--fighthurt-fill` and commit `.tres`.
2. `dev/damage/FightHurtSelfTest.cs` (`--fighthurt-selftest`, exit 1 on failure):
   - **Part A (Pure `HullState` Math):** Engineering hit reduces power to 50% → verify `CombatFirst` keeps `RadarPowerFactor = 1.0` while capping speed, whereas `MobilityFirst` keeps speed while reducing `RadarPowerFactor`; verify `RepairLockerCount = 2` assigns strictly by `DcPolicy` order; verify unattended fire next to VLS raises `MagazineHeat01` to cook-off, while boundary cooling suppresses it; verify heavy list locks flight deck.
   - **Part B (Live DDG-51, x10 time):** With `FightHurtRules.Enabled = true`, strike DDG-51 engineering + forward VLS adjacent section → verify load-shedding reduces radar/speed per policy, lockers automatically boundary-cool magazine under `Standard` policy, and downed SPY radar recovers faster under `FightThrough` than `SaveTheShip`.
3. Regression: `--damage-selftest` (with `FightHurtRules.Enabled = false`), `--cm-selftest`, `--cec-selftest`, `--mobility-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/fight-hurt-dc.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 5 — Phase 5: Multi-Platform TOT Strike Packages & AAWC Sector Doctrine

```markdown
Implement Phase 5 of the Kill-Web & Saturation slice: Multi-Platform Coordinated Time-on-Target (TOT) Strike Packages and AAWC Screen Sector Doctrine (`weapons/strike/` and `ships/orders/`).

Follow the exact architecture and conventions of `docs/workflows/nsm-sensor-pairing.md` and `docs/workflows/cec-channels-blindarcs.md`.

### Scope & Non-Goals
- Build `weapons/strike/TotStrikePackage.cs`, `weapons/strike/TotScheduler.cs`, `ships/orders/AawcSectorDoctrine.cs`, CLI `--tot-fill`, and `dev/strike/TotSelfTest.cs` (`--tot-selftest`).
- Wire `AawcSectorDoctrine` into `Sm6VlsLauncher` (optional sector filter, unrestricted by default) so escorts honor assigned azimuth sectors and threat-class ownership.
- Do NOT build UI windows yet (Phase 6).

### Locked Design & Physics Contract
1. **Multi-Platform TOT Strike Package (`TotStrikePackage` + `TotScheduler`):**
   - Holds a shared `RadarTrack TargetTrack`, a list of `ShooterOrder` entries (each referencing a `Ship`, `Aircraft`, `NmesisVehicle`, or `Submarine`, its `NsmSettings`, custom `Waypoints`, `SalvoCount`, and optional `ArrivalOffsetSec`, e.g., `-15s` for a MALD/SEAD precursor wave).
   - Computes each shooter's exact flight time from `RouteRules` path length + missile cruise speed + `OrderToIgnition` / VLS ripple delay.
   - Sets `TotTime = Now + max(flightTime + launchPrep) + BufferSec`, then schedules each shooter's individual `LaunchAtTime = TotTime + ArrivalOffsetSec - flightTime - launchPrep`.
   - `TotScheduler.Tick(dt)` fires each platform's launcher automatically on its scheduled second (aborting a shooter cleanly if it is sunk, out of ammo, or its launcher is knocked out, without aborting the rest of the package).
2. **AAWC Sector Doctrine (`AawcSectorDoctrine`):**
   - Per-escort standing AAW assignment: `SectorEnabled`, `SectorCenterDeg`, `SectorHalfWidthDeg` (relative to formation axis or true north), plus `EngageAsbm`, `EngageSupersonic`, `EngageSubsonic`, `EngageDrones` booleans.
   - `Sm6VlsLauncher` checks `AawcSectorDoctrine.Covers(ship, threat)` before committing; threats inside own-ship self-defense range (`SelfDefenseOverrideNm`, default 12 nm) always bypass sector restrictions so a ship always defends itself.

### Verification Gate
1. `dev/strike/TotSelfTest.cs` (`--tot-selftest`, exit 1 on failure):
   - **Part A (Pure Math):** Verify 3 shooters at 25 km, 45 km, and 70 km with different missile speeds compute staggered `LaunchAtTime` values whose predicted arrival times match within ±0.5 s; verify `-15s` precursor offset arrives 15 s early; verify `AawcSectorDoctrine` azimuth wraparound + 12 nm self-defense override.
   - **Part B (Live Package, x8 time):** LCS-2 (25 km south) + DDG/NMESIS (40 km east) execute a `TotStrikePackage` against a Red target → verify staggered launches and simultaneous arrival window (< 3 s spread at target); verify two Blue DDGs split 000°–180° vs 180°–360° sectors cleanly without crossing over unless inside 12 nm.
2. Regression: `--fighthurt-selftest`, `--cm-selftest`, `--decoy-selftest`, `--cec-selftest`, `--radar-selftest`, `--tuning-selftest` all exit 0.
3. Write `docs/workflows/tot-strike-aawc.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 6 — Phase 6: Kill-Web & Fight-Hurt CIC UI / NTDS Polish

```markdown
Implement Phase 6 of the Kill-Web & Saturation slice: CIC visualization and player controls across `ui/tactical/` for CEC/NIFC-CA links, blind arcs, Mk 53 Nulka, OWA drone doctrine, Fight-Hurt Ship Services & DC Policies, Multi-Platform TOT packages, and AAWC sectors.

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and `ui/tactical/NtdsOverlay.cs`.

### Scope & Non-Goals
- Update `OwnShipConsole.cs`, `NtdsOverlay.cs`, `DoctrineWindow.cs`, `FireMissionPlanner.cs`, `ScreenCommanderWindow.cs`, and `MassOrdersPanel.cs`.
- Do NOT modify any simulation/rules math from Phases 1–5; this phase is strictly presentation and order wiring.

### Locked UI/UX Contract
1. **`OwnShipConsole.cs` & `MassOrdersPanel.cs` (Fight-Hurt Strip):**
   - Compact **Ship Services** bar: `PWR` and `CW` percentage gauges, active **Repair Lockers** summary (`2/3 BUSY: MAG COOL, DEWATER`), pulsing amber/red `MAG HEAT` alert when `MagazineHeat01 > 0.25`, and `LIST` flight-deck lock badge.
   - 1-click dropdowns for `DC POLICY` (`STANDARD / FIGHT THROUGH / SAVE SHIP`) and `LOAD SHED` (`COMBAT / MOBILITY / BALANCED`), with fleet-wide equivalents in `MassOrdersPanel`.
2. **`NtdsOverlay.cs`:**
   - Subtle dashed **CEC / NIFC-CA relay lines** between cueing elevated sensor and firing DDG during active Engage-on-Remote intercepts (green = crisp CEC, amber = degraded/horizon-only).
   - Optional toggleable **Blind-Arc Wedges** around selected ship and **TOT Arrival Countdown** tag on active `TotStrikePackage` target tracks.
   - Render deployed **Mk 53 Nulka** decoys (pulsing amber diamond with hover ring).
3. **`DoctrineWindow.cs`:**
   - Enable `Mk 53 Nulka` on the live self-defense timeline (removing `(Future)` label when fitted).
   - Add `Drone / Decoy` threat category tab so the TAO can configure gun/SeaRAM/CIWS vs. SM-6 rules for OWA swarms.
4. **`FireMissionPlanner.cs` & `ScreenCommanderWindow.cs`:**
   - Add a **Coordinated TOT Package** mode in `FireMissionPlanner` allowing the player to add 2+ shooters, set optional precursor offset (`T-15s`), preview staggered launch countdowns, and commit the whole package with one button.
   - Add **AAWC Sector** assignment controls (azimuth arc + ASBM/Supersonic/Drone toggles) per escort in `ScreenCommanderWindow`.

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/tactical/`.
2. Capture look check (`godot --path . --resolution 1920x1080 -- --capture kill_web_ui`) verifying Fight-Hurt gauges, CEC lines, Nulka markers, and TOT controls render cleanly without overlapping existing HUD panels.
3. Regression: all selftests (`--cec-selftest`, `--decoy-selftest`, `--cm-selftest`, `--fighthurt-selftest`, `--tot-selftest`, `--damage-selftest`, `--radar-selftest`, `--tuning-selftest`) exit 0.
```

---

## 4. Integration Note with Dark Ocean Slice

- If **Dark Ocean** is merged first, Phase 1 (`CecNetwork`) automatically respects `EmconController` and Phase 5 (`TotStrikePackage`) respects `RoeEvaluator.CanEngage`.
- If **Kill-Web** is merged first (or Phase 4 Fight-Hurt runs standalone), every hook is cleanly gated behind opt-in `.tres` flags so either slice can be built in any order without breaking the other.
