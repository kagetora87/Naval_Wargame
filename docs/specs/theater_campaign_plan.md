# Theater Campaign & Logistics Slice — Master Design Spec & Prompt Plan

**Target Persona:** Theater Warfare Planner (JFMCC / Maritime Operations Center — MOC) & Military Education / Training  
**Dual-Purpose Design:** Supports both **Compressed Operational Game Mode** (1–6 hour sessions with scaled reload/repair windows) and **Realistic Multi-Day Training Mode** (persistent magazines, fuel, battle damage, shipyard repair queues, and site attrition across chained sorties), sharing 100% of the same simulation engine via `CampaignModeSettings`.  
**Priority Order:** Logistics/UNREP/VLS (Phase 1) → EABO Shoot-and-Scoot & COG Sites (Phase 2) → Delegated CWC OPTASK & True WSM Submarine Comms (Phase 3) → Dual-Mode Persistence & SATVUL Satellite ISR (Phase 4) → Chokepoint MIW/MCM + AAR & Monte Carlo COA Runner (Phase 5) → MOC Theater UI (Phase 6).

---

## 0. Current Baseline (Already Implemented — Do Not Re-Implement)

| Area | Already Built | Gaps Addressed by Theater Campaign & Logistics |
|---|---|---|
| **Procedural Theatre** | `world/TerrainLayout.cs`, `TerrainGenerator.cs`, `Roads.cs`, `SitePlaceholders.cs`: seeded landmasses (Massif/Twin start islands, central Table island, Hill islands, islets), A* road networks, and scored sites (`base`, `harbour`, `depot`, `shipyard`, `pier`, `radar`, `missile`). | Sites are purely geometric placeholders with no operational inventory, health, reload throughput, or repair queues. |
| **Platforms & Vehicles** | `Ship` (DDG-51, LCS-2, Virginia SSN), `Helicopter` (MH-60R with fuel burn & deck cycle), `Aircraft` (P-8), `NmesisVehicle`, `JltvVehicle`, `GroundVehicleBase`. | Ships have no fuel endurance curves ($P \propto v^3$), no CLF oilers/ammo ships, no UNREP or Pier VLS reload, and no road-following shoot-and-scoot or inter-island LCU/LCAC shuttle for EABO units. |
| **C2 & Orders** | `Formation.cs`, `RtsOrderRules.cs`, `ScreenCommanderWindow.cs`, `MassOrdersPanel.cs`, `Submarine.cs`. | Units require direct RTS orders (no delegated CWC OPTASK command-by-negation); deep submarines accept instant real-time orders instead of true Water Space Management (WSM) comms windows. |
| **Analysis & Persistence** | Headless selftests (`dev/*SelfTest.cs`) and pure-C# rules (`RadarModel`, `SonarModel`, `HullState`, `ShipHandling`). | No cross-sortie campaign state persistence, no orbital SATVUL ISR scheduler, no mine warfare/MCM, no AAR God-View/CIC-View replay log, and no headless Monte Carlo COA batch runner. |

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

Locking these decisions ensures all 6 phases compose cleanly with `dark_ocean_plan.md` and `kill_web_plan.md`:

1. **Dual-Mode Campaign Scaling (`CampaignRules`):**
   - `CampaignMode` enum: `CompressedOperational` (e.g., UNREP 5 min, Pier VLS reload 10 min, Shipyard repair ×10) vs. `RealisticTraining` (real-world hours/days persisted across sorties via `CampaignState`).
   - All logistics, reload, repair, and orbital timers multiply by `CampaignRules.LogisticsTimeScale` so one codebase serves both gameplay and war-college training cleanly.
2. **Procedural Site Registry (`TheaterSiteRegistry`):**
   - Phase 1 wraps every site produced by `TerrainLayout` (`base`, `harbour`, `depot`, `shipyard`, `pier`, `radar`, `missile`) in a live `TheaterSite` record with `Side`, `Hp`, `Operational01`, `FuelStockTons`, `MissileStock` (SM-6 / NSM / Tomahawk / Torpedo counts), and `RepairSlots`.
   - Striking a site with `Blasts.Occurred` degrades `Operational01` and destroys proportional stock—turning procedural sites into real operational Centers of Gravity (COGs).
3. **True WSM Realism for Submarines (Hard Comms Lockout):**
   - When `WsmRules.EnforceSubComms == true` and a friendly `Submarine` is deeper than `PeriscopeDepthMaxM` (default 20 m):
     - Direct player waypoint/heading/fire orders are **rejected** (`"SUB DEEP — WSM LOCKED (NEXT WINDOW: 14:30Z)"`).
     - The submarine autonomously executes its assigned `WsmZone` + standing `OptaskOrder`.
     - The player may send a one-way **VLF Bell-Ringer** (low-rate acoustic/VLF signal) requesting the sub to ascend to Periscope Depth at its next safe opportunity—exposing its mast to radar/ESM/visual detection while syncing new orders and uploading its passive sonar tracks!
4. **Backward-Compatibility Gate:**
   - Every new constraint (`LogisticsRules.EnforceFuelAndAmmo`, `WsmRules.EnforceSubComms`, `SatvulRules.Enabled`) defaults to **`false`** in `.tres` until enabled by a theater scenario or selftest.
   - All existing selftests (`--radar-selftest`, `--vision-selftest`, `--mobility-selftest`, `--damage-selftest`, `--tuning-selftest`, plus any merged Dark Ocean / Kill-Web selftests) must exit `0` after every phase.
5. **Repo Standards (Apply to Every Phase):**
   - Quit only via `GameQuit.Request(GetTree())`.
   - Every exported settings field has a `///` XML doc comment with units in brackets: `(t)`, `(nm)`, `(kn)`, `(s)`, `(h)`, `(m)`, `(0-1)`.
   - Every phase ships `--<sys>-fill`, `--<sys>-selftest` (Part A pure math, Part B live sped-up nodes, Part C opt-in integration), F1 Tuning `IReadout`, and `docs/workflows/<name>.md` linked in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: Operational Sites, Fuel Endurance, CLF UNREP & Pier VLS Reload
   │
   ├──► Phase 2: EABO Road Shoot-and-Scoot, Depot Reload & Inter-Island Shuttle
   │
   ├──► Phase 3: Delegated CWC OPTASK & True WSM Submarine Comms Windows
   │
   └──► Phase 4: Dual-Mode Campaign Persistence & SATVUL Satellite ISR
           │
           ▼
Phase 5: Chokepoint Mine Warfare (MIW/MCM) + AAR Recorder & Monte Carlo COA Runner
           │
           ▼
Phase 6: Maritime Operations Center (MOC) & Theater Planner UI
```

*(Note: Phases 2, 3, and 4 are largely independent once Phase 1's `TheaterSiteRegistry` and `LogisticsRules` are in place.)*

---

## 3. Ready-to-Run Phase Prompts

Use the 2-line kickoff for each session:
> Read Section 1 (Locked Decisions) and Prompt N in `docs/specs/theater_campaign_plan.md`, plus the workflow docs it references. Implement **only Phase N**—do not pre-implement anything from later phases.

---

### Prompt 1 — Phase 1: Operational Sites, Fuel Endurance, CLF UNREP & Pier VLS Reload

```markdown
Implement Phase 1 of the Theater Campaign & Logistics slice: Operational `TheaterSiteRegistry` (wrapping procedural `TerrainLayout` sites), speed-cubed ship fuel endurance, CLF UNREP replenishment, and Pier/Shipyard VLS reload & hull repair (`world/theater/` and `ships/logistics/`).

Follow the exact architecture and conventions of `docs/workflows/procedural-theatre.md`, `docs/workflows/mobility-environment-ew.md`, and `docs/workflows/tuning-screen.md`.

### Scope & Non-Goals
- Build `world/theater/TheaterSite.cs`, `world/theater/TheaterSiteRegistry.cs`, `ships/logistics/LogisticsRules.cs` (`res://ships/logistics/logistics_rules.tres`), `ships/logistics/FuelState.cs`, `ships/logistics/ClfShip.cs` (T-AO / T-AKE replenishment controller), `ships/logistics/UnrepController.cs`, F1 Tuning `IReadout`, CLI `--logistics-fill`, and `dev/logistics/LogisticsSelfTest.cs` (`--logistics-selftest`).
- Keep `LogisticsRules.EnforceFuelAndAmmo = false` by default so existing test scenes never run dry unexpectedly.
- Do NOT implement EABO road relocation, OPTASK AI, satellite passes, or UI panels in this phase.

### Locked Design & Physics Contract
1. **Operational Sites (`TheaterSiteRegistry`):**
   - Instantiates a `TheaterSite` for each site in `TerrainLayout` (`base`, `harbour`, `depot`, `shipyard`, `pier`, `radar`, `missile`) with `Hp`, `MaxHp`, `Operational01`, `FuelTons`, `VlsStocks` (SM-6, NSM, Tomahawk, Torpedo), and `RepairCapacity`.
   - Subscribes to `Blasts.Occurred`: detonations within `SiteRadiusM` damage the site, reducing `Operational01` and destroying proportional stored munitions/fuel.
   - `Depot` sites feed connected same-island `Pier` and `Missile` sites along the island's road graph; destroying a `Depot` cuts island reload throughput by `DepotLossPenalty` (e.g., −75%).
2. **Speed-Cubed Fuel Endurance (`FuelState.cs`):**
   - Per-ship fuel tank (`FuelTons`, `MaxFuelTons`, `CruiseKnots`, `CruiseBurnTonsPerHour`, `HotelLoadTonsPerHour`).
   - Burn rate: $\text{burn}(v) = \text{HotelLoad} + \text{CruiseBurn} \cdot (v / v_{\text{cruise}})^3$.
   - Exposes `RangeRemainingNm(speedKn)` and `HoursRemaining(speedKn)`. When `EnforceFuelAndAmmo == true` and `FuelTons <= 0`, ship caps to `0 kn` (adrift, auxiliary power only).
3. **CLF UNREP (`UnrepController.cs`):**
   - Receiver ship stations alongside a `ClfShip` within `UnrepMaxDistanceM` (120 m), heading matched within `±10°`, speed between `8–14 kn`, and `Conditions.SeaState <= UnrepMaxSeaState` (default 5).
   - Transfers fuel (`FuelTransferTonsPerMin`) and non-VLS stores/chaff/gun rounds scaled by `LogisticsTimeScale`; increases combined acoustic/radar signature while connected; breaks rig immediately if either ship maneuvers hard or sea state exceeds limit.
4. **Pier / Shipyard VLS Reload & Repair:**
   - Friendly ship moored within `PierDockRadiusM` of an intact `Pier` or `Shipyard` reloads expended VLS cells (`Sm6VlsLauncher`, `NsmLauncher`) from the site's `VlsStocks` at `VlsReloadSecondsPerCell * LogisticsTimeScale`, and repairs permanent/temporary `HullState` section damage at `Shipyard` sites.

### Verification Gate
1. Run `--logistics-fill` and commit `.tres`.
2. `dev/logistics/LogisticsSelfTest.cs` (`--logistics-selftest`, exit 1 on failure):
   - **Part A (Pure Math):** Verify 30 kn burn is ~8× 15 kn propulsion burn (plus hotel load); verify `RangeRemainingNm` drops sharply at sprint speed; verify UNREP aborts in Sea State 6 or >15° heading mismatch; verify `Blasts.Occurred` degrades `TheaterSite.Operational01` and destroys stock.
   - **Part B (Live Ships, x20 time):** DDG-51 drains fuel at 28 kn, conducts UNREP alongside a T-AO at 12 kn to refuel, then moors at a procedural `Pier` to reload expended SM-6 cells from `TheaterSite` stock (halting when site stock hits 0 or site is destroyed).
3. Regression: `--mobility-selftest`, `--damage-selftest`, `--radar-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/theater-logistics.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: EABO Shoot-and-Scoot, Road Logistics & Inter-Island Shuttle

```markdown
Implement Phase 2 of the Theater Campaign & Logistics slice: Expeditionary Advanced Base Operations (EABO) — road-following NMESIS/JLTV shoot-and-scoot, depot canister reload, fixed radar-site OTH cueing, and LCU/LCAC inter-island shuttle (`vehicles/eabo/` and `world/theater/`).

Follow the exact architecture and conventions of `docs/workflows/procedural-theatre.md` and `docs/workflows/theater-logistics.md`.

### Scope & Non-Goals
- Build `vehicles/eabo/EaboRules.cs` (`res://vehicles/eabo/eabo_rules.tres`), `vehicles/eabo/RoadNavigator.cs`, `vehicles/eabo/EaboShootAndScoot.cs`, `ships/LandingCraft.cs` (lightweight LCU/LCAC shuttle), and `world/theater/FixedRadarSite.cs` (binds procedural high-shoulder `radar` sites to `ShipRadar` / `Link16` / `TheaterSite.Operational01`).
- Add F1 Tuning `IReadout`, CLI `--eabo-fill`, and `dev/eabo/EaboSelfTest.cs` (`--eabo-selftest`).
- Do NOT implement UI windows or new Blender 3D models in this phase.

### Locked Design & Physics Contract
1. **Road-Network Navigation (`RoadNavigator.cs`):**
   - Paths `GroundVehicleBase` (`NmesisVehicle`, `JltvVehicle`) along the procedural island road polyline graph from `world/Roads.cs` between any two sites (`missile` pads, `depot`, `pier`, `base`) at road speed (`RoadSpeedKph`), falling back to slower off-road speed (`OffRoadSpeedKph`) on flat terrain.
2. **Shoot-and-Scoot Survival Loop (`EaboShootAndScoot.cs`):**
   - Tracks `CounterBatteryExposure01` after an NMESIS fires: firing spikes exposure to `1.0` at the launch pad (representing plume/acoustic/ESM cueing).
   - When `AutoScootAfterSalvo == true`, the NMESIS automatically packs up (`PackTimeSec`, default 90 s), routes via `RoadNavigator` to either: (a) an alternate `missile` pad if canisters remain, or (b) the island's `depot`/`pier` to reload NSM canisters from `TheaterSite.VlsStocks` (taking `CanisterReloadSec * LogisticsTimeScale`), clearing its exposure once > `ScootSafeDistanceM` (800 m) from the launch point.
3. **Inter-Island Shuttle (`LandingCraft.cs`):**
   - Embarks 1–2 `GroundVehicleBase` units at an island `pier` or low landing (central `Table` island / `Hill` islands), transits over water at `TransitSpeedKn` (12 kn LCU / 35 kn LCAC, subject to `Conditions.SeaState <= MaxLandingSeaState`), and disembarks them onto the destination island's road/pad network.
4. **Operational Fixed Radar COG (`FixedRadarSite.cs`):**
   - Spawns a coastal surveillance radar on procedural `radar` sites (elevation > 72% massif height, giving massive radar horizon!). Feeds `TrackFiles` via `Link16` while `TheaterSite.Operational01 >= 0.35f`; goes blind immediately when damaged below threshold.

### Verification Gate
1. Run `--eabo-fill` and commit `.tres`.
2. `dev/eabo/EaboSelfTest.cs` (`--eabo-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Exposure spike on fire and clearance beyond `ScootSafeDistanceM`; `FixedRadarSite` horizon advantage vs. sea-level ship radar and shutdown when `Operational01 < 0.35`.
   - **Part B (Live Procedural Theatre, x15 time):** On seed 11, NMESIS fires from `A missile 1`, automatically packs up and follows `Roads` to `A depot` to reload NSM canisters, then moves to `A missile 2`; LCU embarks a JLTV at `A pier`, transits to `Hill`/`Table` island landing, and disembarks; blast on `A radar` shuts down its OTH track feed.
3. Regression: `--logistics-selftest`, `--radar-selftest`, `--mobility-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/eabo-shoot-scoot.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 3 — Phase 3: Delegated CWC OPTASK (Command by Negation) & True WSM Submarine Comms

```markdown
Implement Phase 3 of the Theater Campaign & Logistics slice: Delegated CWC OPTASK missions (Command by Negation) and True Water Space Management (WSM) submarine comms windows (`ships/orders/Optask*.cs` and `ships/wsm/`).

Follow the exact architecture and conventions of `docs/workflows/mobility-environment-ew.md` and `docs/workflows/theater-logistics.md`.

### Scope & Non-Goals
- Build `ships/orders/OptaskOrder.cs`, `ships/orders/OptaskExecutor.cs`, `ships/wsm/WsmRules.cs` (`res://ships/wsm/wsm_rules.tres`), `ships/wsm/WsmZone.cs`, `ships/wsm/SubmarineComms.cs`, F1 Tuning `IReadout`, CLI `--wsm-fill`, and `dev/wsm/WsmSelfTest.cs` (`--wsm-selftest`).
- Keep `WsmRules.EnforceSubComms = false` by default so existing submarine test scenes retain direct control until enabled.
- Do NOT implement UI overlays yet (Phase 6).

### Locked Design & Physics Contract
1. **Delegated CWC OPTASK (`OptaskOrder` + `OptaskExecutor`):**
   - Standing task-group or unit mission types:
     - `BarrierPatrol(pointA, pointB, speedKn, engageHostile)` — paces a patrol line, turning back at endpoints, engaging confirmed hostile tracks within weapons range per ROE/doctrine.
     - `AswProsecutionBox(bounds, searchSpeedKn)` — escorts/helos patrol box, prosecute sonar contacts, and automatically slow below cavitation speed when prosecuting passive contacts.
     - `EscortClf(clfShip, screenRadiusM)` — maintains protective screen around a `ClfShip` and matches its transit/UNREP speed.
     - `TransitAndStage(destination, cruiseSpeedKn)` — fuel-optimal cruise transit (`CruiseKnots`) to a staging point or pier.
   - **Command by Negation:** Issuing any manual move/attack order to a unit pauses its `OptaskExecutor` (`OverriddenByCommander = true`) until the player clicks Resume OPTASK.
2. **True WSM Submarine Comms (`WsmZone` + `SubmarineComms`):**
   - Friendly submarines receive a `WsmZone` (patrol box + depth band + standing `OptaskOrder` + `BroadcastIntervalSec`, e.g., every 1800 s scaled by `CampaignRules.LogisticsTimeScale`, window duration `BroadcastWindowSec = 120 s`).
   - **Hard Lockout:** When `WsmRules.EnforceSubComms == true` and `sub.CurrentDepthMeters > WsmRules.PeriscopeDepthMaxM`:
     - `SubmarineComms.TryIssueOrder(sub, order, out string reason)` returns `false` (`"SUB DEEP — WSM LOCKED"`).
     - Outgoing passive sonar detections are buffered locally (`PendingContactReports`) instead of instantaneously appearing in friendly `TrackFiles` / `Link16`!
   - **Scheduled Window & VLF Bell-Ringer:**
     - At each scheduled broadcast window (or when the player sends a one-way `SendVlfBellRinger(sub)`), the sub checks for immediate surface/ASW threats overhead; if clear, it ascends to Periscope Depth (`15 m`), flushes `PendingContactReports` to `TrackFiles`, pulls any queued commander `PendingOrder`, and dives back below the thermocline.
     - While at Periscope Depth, the sub's mast is exposed (`RadarEcho` & visual/ESM detectable per existing `ShipRadar` / `ShipVision` depth rules!).

### Verification Gate
1. Run `--wsm-fill` and commit `.tres`.
2. `dev/wsm/WsmSelfTest.cs` (`--wsm-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** `TryIssueOrder` rejected when deep under `EnforceSubComms = true`, accepted at periscope depth; `OptaskExecutor` transitions cleanly between legs and yields on manual commander override.
   - **Part B (Live Sub + Escorts, x20 time):** Blue Virginia SSN assigned a `WsmZone` deep below layer detects a Red ship → verify track stays buffered (not in Blue `TrackFiles`) and manual order is rejected; send `SendVlfBellRinger` → verify SSN ascends to periscope depth, flushes buffered track into Blue `TrackFiles`, accepts queued order, and dives back deep; verify a 2-ship `BarrierPatrol` paces its line autonomously.
3. Regression: `--eabo-selftest`, `--logistics-selftest`, `--radar-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/optask-wsm-comms.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 4 — Phase 4: Dual-Mode Campaign Persistence & SATVUL Satellite ISR

```markdown
Implement Phase 4 of the Theater Campaign & Logistics slice: Dual-Mode Campaign Persistence (`CompressedOperational` vs `RealisticTraining`, saving/loading magazines, fuel, hull damage, shipyard queues, and site states across sorties) plus Space-Based ISR & Satellite Vulnerability Windows (`world/campaign/` and `sensors/satvul/`).

Follow the exact architecture and conventions of `docs/workflows/theater-logistics.md` and `docs/workflows/radar-track-files.md`.

### Scope & Non-Goals
- Build `world/campaign/CampaignRules.cs` (`res://world/campaign/campaign_rules.tres`), `world/campaign/CampaignState.cs` (JSON serializer/deserializer), `sensors/satvul/SatvulRules.cs` (`res://sensors/satvul/satvul_rules.tres`), `sensors/satvul/OrbitalScheduler.cs`, F1 Tuning `IReadout`, CLI `--campaign-fill`, and `dev/campaign/CampaignSelfTest.cs` (`--campaign-selftest`).
- Keep `SatvulRules.Enabled = false` by default for backward compatibility.
- Do NOT implement UI overlays yet (Phase 6).

### Locked Design & Physics Contract
1. **Dual-Mode Campaign Persistence (`CampaignRules` + `CampaignState`):**
   - `CampaignMode`: `CompressedOperational` (faster reload/repair/broadcast cadence for single-evening games) vs `RealisticTraining` (1:1 real-world timelines for multi-day military planner exercises).
   - `CampaignState.Capture(tree)` serializes to JSON: `Seed`, `CampaignClockHours`, every `TheaterSite` (`Hp`, `Operational01`, `FuelTons`, `VlsStocks`), every persistent unit's `FuelTons`, expended VLS cells (`Sm6`/`Nsm`/`Torpedo`), `HullState` section HP/destroyed flags, and active `Shipyard` repair timers.
   - `CampaignState.AdvanceBetweenSorties(hours)` simulates off-screen inter-sortie shipyard repairs, pier reloads, and depot replenishment; `CampaignState.Apply(tree)` restores the exact persistent state into the next sortie scene.
2. **Orbital ISR & Satellite Vulnerability Windows (`OrbitalScheduler.cs`):**
   - Models Blue and Red constellations of `Sar` (all-weather, sees surface ships & radar wakes, degraded by heavy sea clutter / dispersion), `Eo` (high-res optical, blocked by night `Conditions.Light < 0.25` or heavy cloud/fog/storm weather), and `Elint` (detects radiating ships/sites from `EmitterRegistry` or active radars—defeated by `EMCON Alpha`!).
   - Each satellite has orbital period (`OrbitPeriodSec`), swath width (`SwathWidthKm`), ground-track heading, and predictable pass schedule.
   - `OrbitalScheduler.UpcomingPasses(side, lookaheadSec)` returns the **SATVUL Window List** so planners know *when* an enemy pass is coming and can go dark, disperse, or hide under weather/neutral shipping before overhead sweep.

### Verification Gate
1. Run `--campaign-fill` and commit `.tres`.
2. `dev/campaign/CampaignSelfTest.cs` (`--campaign-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Round-trip `CampaignState` JSON capture → `AdvanceBetweenSorties(12h)` → apply verifies VLS counts, fuel, hull section HP, and site stocks persist and repair timers advance accurately in both `CompressedOperational` and `RealisticTraining` modes; verify EO satellite blocked by night/storm while SAR sees through cloud, and ELINT defeated by EMCON silence.
   - **Part B (Live Pass, x20 time):** Schedule a Red SAR + ELINT pass over a Blue DDG and a radiating shore radar → verify `UpcomingPasses` predicts the window, Blue DDG going silent defeats ELINT, and SAR reports a low-TQ snapshot track into Red `TrackFiles`.
3. Regression: `--wsm-selftest`, `--eabo-selftest`, `--logistics-selftest`, `--radar-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/campaign-satvul.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 5 — Phase 5: Chokepoint Mine Warfare (MIW/MCM), AAR Recorder & Monte Carlo COA Runner

```markdown
Implement Phase 5 of the Theater Campaign & Logistics slice: Chokepoint Mine Warfare (influence/CAPTOR mines + LCS-2 MCM Q-route sweeping), After-Action Review (AAR) God-View/CIC-View Recorder, and Headless Monte Carlo COA Batch Runner (`weapons/mines/` and `dev/analysis/`).

Follow the exact architecture and conventions of `docs/workflows/damage-rules.md` and `docs/workflows/sonar-oceanography.md`.

### Scope & Non-Goals
- Build `weapons/mines/MineSettings.cs` (`influence_mine.tres`, `captor_mine.tres`), `weapons/mines/MineField.cs`, `weapons/mines/McmSweepController.cs` (for LCS-2), `dev/analysis/AarRecorder.cs`, `dev/analysis/CoaBatchRunner.cs` (`--coa-batch=N`), F1 Tuning `IReadout`, CLI `--miw-fill`, and `dev/miw/MiwAarSelfTest.cs` (`--miw-selftest`).
- Do NOT build the AAR playback UI yet (Phase 6).

### Locked Design & Physics Contract
1. **Smart Influence & CAPTOR Mines (`MineField.cs`):**
   - Placed in chokepoints/channels with configurable density, `MinShipDisplacementTons` (so mines ignore small fishing trawlers), `ShipCountSetting` (e.g., lets the first $K$ ships pass before arming to defeat simple sweepers), and `InfluenceRadiusM`.
   - `InfluenceMine`: detonates via `Blasts.Report` (keel/underwater breach hit!) when a qualifying ship crosses inside `InfluenceRadiusM`.
   - `CaptorMine`: moored deep acoustic sensor that releases a homing `Torpedo` when a qualifying hostile submarine/surface target transits within `AcousticTriggerRangeM`.
2. **LCS-2 MCM Sweeping (`McmSweepController.cs`):**
   - When an LCS-2 runs an MCM sweep at `SweepSpeedKn` (6–10 kn) through a `MineField`, detects and neutralizes mines along a `SweepCorridorWidthM` Q-route lane, marking a safe cleared channel (`ClearedCorridors`) for friendly CLF/amphibious ships.
3. **AAR Event Recorder (`AarRecorder.cs`):**
   - Lightweight ring/stream recorder sampling every `SampleIntervalSec` (default 2 s) plus discrete events (`FirstDetected`, `WeaponLaunched`, `WeaponHit`, `ShipSunk`, `SiteDamaged`, `UnrepComplete`, `SubWindowSync`).
   - Records both **Ground Truth** (all live unit positions/states) and **Blue CIC View** (snapshot of `TrackFiles` + `BearingTrackFiles`) and exports a compact JSON replay file (`user://aar_<timestamp>.json`).
4. **Headless Monte Carlo COA Runner (`CoaBatchRunner.cs`):**
   - CLI `--coa-batch=N --coa-scenario=<name>` runs $N$ seeded headless iterations of a scenario at high time-scale and prints + writes a CSV/JSON summary: `WinRate`, `MeanBlueShipsLost`, `MeanRedShipsLost`, `MeanSm6Expended`, `MeanNsmExpended`, `MeanFuelRemainingPct`.

### Verification Gate
1. Run `--miw-fill` and commit `.tres`.
2. `dev/miw/MiwAarSelfTest.cs` (`--miw-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** Mine ship-count trigger ignores first ship when `ShipCountSetting = 1` and detonates on second; ignores small neutral trawler below `MinShipDisplacementTons`; LCS-2 Q-route corridor neutralizes mines inside swath.
   - **Part B (Live Run, x15 time):** LCS-2 sweeps a chokepoint minefield ahead of a CLF ship → CLF transits cleared Q-route safely while an unswept lane triggers a mine breach; `AarRecorder` captures Ground Truth vs. Blue CIC View and writes valid JSON; `CoaBatchRunner` executes a 5-run headless batch and outputs valid statistical aggregates.
3. Regression: `--campaign-selftest`, `--wsm-selftest`, `--eabo-selftest`, `--logistics-selftest`, `--damage-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/miw-aar-coa.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 6 — Phase 6: Maritime Operations Center (MOC) & Theater Planner UI

```markdown
Implement Phase 6 of the Theater Campaign & Logistics slice: Maritime Operations Center (MOC) UI, WSM/OPTASK/EABO overlays, SATVUL countdown bar, and AAR God-View/CIC-View timeline scrubber (`ui/tactical/` and `ui/theater/`).

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and `ui/tactical/NtdsOverlay.cs`.

### Scope & Non-Goals
- Update `NtdsOverlay.cs`, `OwnShipConsole.cs`, `ScreenCommanderWindow.cs`, and add `ui/theater/MocDashboard.cs` and `ui/theater/AarReplayBar.cs`.
- Do NOT modify any simulation/rules math from Phases 1–5; this phase is strictly presentation, order entry, and replay playback.

### Locked UI/UX Contract
1. **`NtdsOverlay.cs` (Theater Layer Toggle):**
   - Draw **Operational Site COGs** (`HARBOUR`, `DEPOT`, `PIER`, `SHIPYARD`, `RADAR`, `MISSILE`) with compact health/stock bars.
   - Draw **WSM Submarine Zones** (dashed blue box + next broadcast countdown), **OPTASK Barrier/Box overlays**, **Cleared Q-Route MCM corridors**, and active **SATVUL Satellite Swath** bands when overhead.
2. **`OwnShipConsole.cs` & `ScreenCommanderWindow.cs`:**
   - Fuel endurance readout (`FUEL 68% · 1,420 nm @ 15 kn / 340 nm @ 28 kn`) + `UNREP` status indicator.
   - Submarine WSM panel when a sub is selected: `DEEP (WSM LOCKED)` badge, next broadcast window countdown, `SEND VLF BELL-RINGER` button, and `QUEUE ORDER` indicator.
   - OPTASK mission selector (`BARRIER / ASW BOX / ESCORT CLF / TRANSIT`) + `RESUME OPTASK` button on `ScreenCommanderWindow`.
3. **`ui/theater/MocDashboard.cs` (Collapsible Top/Side MOC Drawer):**
   - **SATVUL Strip:** Countdown timer to next Red & Blue satellite passes (`RED SAR IN 08:40`, `BLUE ELINT IN 19:15`).
   - **Theater Logistics Summary:** Total fleet VLS remaining (SM-6 / NSM / TLAM), CLF oilers status, EABO NMESIS readiness & shoot-and-scoot status, and Campaign Mode badge (`COMPRESSED` / `TRAINING`).
4. **`ui/theater/AarReplayBar.cs`:**
   - Timeline scrubber loading any `AarRecorder` JSON file, play/pause/speed controls, event jump markers (`FIRST DETECT`, `LAUNCH`, `HIT`, `SUNK`), and a 1-click **`CIC VIEW` / `GOD VIEW`** toggle.

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/`.
2. Capture look check (`godot --path . --resolution 1920x1080 -- --capture theater_moc_ui`) verifying MOC dashboard, site COG badges, WSM zone, and SATVUL countdown render cleanly without overlapping existing HUD panels.
3. Regression: all selftests (`--miw-selftest`, `--campaign-selftest`, `--wsm-selftest`, `--eabo-selftest`, `--logistics-selftest`, `--radar-selftest`, `--tuning-selftest`) exit 0.
```

---

## 4. How All Three Slices Fit Together

You now have three complete, non-overlapping master specs that compose into a single Fleet/War-College-grade naval simulator:
1. **[Dark Ocean](dark_ocean_plan.md)** — *Sensor ambiguity, EMCON, Passive ESM/LOBs, Deep Acoustics, TMA/Sonobuoys, Neutral Shipping & ROE/PID.*
2. **[Kill-Web & Saturation](kill_web_plan.md)** — *CEC/NIFC-CA horizon & channels, MALD/OWA swarms, Mk 53 Nulka & ECCM, Fight-Hurt Power/CW/Priority-Policy DC, Multi-Platform TOT & AAWC Sectors.*
3. **[Theater Campaign & Logistics](theater_campaign_plan.md)** — *Operational COG Sites, Fuel/UNREP/VLS Logistics, EABO Shoot-and-Scoot, Delegated OPTASK & True WSM Sub Comms, Dual-Mode Persistence, SATVUL, MIW/MCM & AAR/Monte Carlo COA Analysis.*
