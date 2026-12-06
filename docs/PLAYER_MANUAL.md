# Naval Wargame — Player & Theater Planner Field Manual

> **Who this manual is for:** Tactical Action Officers (TAOs), Composite Warfare Commanders (CWCs), and Theater Warfare Planners (JFMCC / MOC) learning how to operate every command console, sensor, weapon, logistics web, air wing, and analysis tool in the simulator.
>
> **Note on Screenshots:** Numbered `[SCREENSHOT PLACEHOLDER]` blocks mark where final in-game captures belong once 3D Asset Injection Passes A & B complete. Each placeholder includes a suggested capture tag for `godot --path . --resolution 1920x1080 -- --capture <tag>`.

---

## 1. CIC Layout & Quick-Start Controls

### The Tactical CIC Screen Map

```
┌──────────────────────┬────────────────────────────────┬──────────────────────────┐
│  CONTACT CARD        │  MOC · THEATER PLANNER         │  OWN SHIP CONSOLE        │
│  (Selected Track)    │  (SATVUL, Fleet VLS, CLF/EABO) │  (Hull, EMCON, SVP, DC,  │
│  TQ, PID Chips, ROE  │  [COMPRESSED / TRAINING]       │   Fuel/UNREP, WSM, Deck) │
├──────────────────────┴────────────────────────────────┴──────────────────────────┤
│                                                                                  │
│                        3D OCEAN & NTDS TACTICAL OVERLAY                          │
│         (Own units, NTDS tracks, LOB rays, Error Ellipses, CEC links,            │
│          WSM zones, OPTASK barriers, ATO orbits, Q-routes, TOT routes)           │
│                                                                                  │
├──────────────────────┬────────────────────────────────┬──────────────────────────┤
│  ATO MISSION BOARD   │  FIRE MISSION PLANNER /        │  COMMAND WINDOWS         │
│  (Standing Orbits &  │  AAR REPLAY BAR                │  (Screen Cmdr, Doctrine, │
│   Alpha Strikes)     │  (RBL/BOL/TOT or CIC/GOD View) │   Aircraft, Mass Orders) │
└──────────────────────┴────────────────────────────────┴──────────────────────────┘
```

> **[SCREENSHOT PLACEHOLDER #1 — Full CIC Overview]**  
> *Capture tag:* `--capture manual_01_cic_overview`  
> *Show:* 1920×1080 full tactical viewport with `OwnShipConsole`, `ContactCard`, `MocDashboard`, `AtoBoard`, and `NtdsOverlay` active over a Blue task group.

### Camera & Dual-Selection Controls
The CIC uses a **Dual-Selection Scheme** so you can inspect enemy contacts without losing control of your own ship:
- **Camera Pan:** `W / A / S / D` or Arrow Keys *(hold `Shift` for 3× pan speed)*
- **Camera Rotate / Zoom:** `Q / E` or Middle-Mouse Drag to rotate; Mouse Wheel to zoom
- **Select Own Unit (Ship / Sub / Aircraft / Helo / EABO Vehicle):** Left-click its NTDS symbol *(switches Own Ship without closing the Contact Card)*
- **Multi-Select Group:** `Shift + Left-Click` units, or Left-Click and drag a selection box
- **Select Enemy/Unknown Track:** Left-click any NTDS track *(opens `ContactCard` without deselecting your Own Ship)*
- **Move Order / Patrol Box:** Right-click on open sea to issue a move order; press `P` and drag on sea to define a **Combat Patrol Box** (aircraft/helo/ship)
- **Clear / Back Out:** Right-click exits waypoint/placement mode first, then clears Selected Track; `Esc` clears Selected Track first, then deselects Own Ship
- **Live Tuning Screen:** `F1` toggles the developer/instructor **Tuning Screen** (live-edit any `.tres` physics/rules parameter with real-time readouts)

---

## 2. Reading the NTDS Tactical Picture

Every contact on the 3D ocean is projected onto **`NtdsOverlay`** using modernized NTDS symbology:
- **Own-Side Ships:** Cyan surface frame + bow heading tick + velocity leader + selection bracket
- **Tracks by Disposition:**
  - **Hostile:** Red diamond (surface) / red half-arch (air)
  - **Unknown:** Amber trefoil/bracket (default for unverified contacts—never assume Unknown = Hostile!)
  - **Neutral:** Green/white square + `AIS` badge (civilian shipping/fishing vessels)
  - **Coasting / Stale:** Dashed ring (dead-reckoned position; error grows over time)
- **Link-16 Track Quality (`TQ 0–15`):** Shown on `ContactCard`. `TQ 15` = fire-control precision (~15 m); low `TQ` tracks carry an over-the-horizon position bias until tightened by closer sensors or visual/FLIR sight.
- **Display Layer Filters (`NtdsDisplayPanel`):** Toggle overlays cleanly (LOB rays, error ellipses, CEC relay links, blind-arc wedges, WSM zones, OPTASK lines, ATO orbits, site COG bars, and cleared MCM Q-routes) so the screen never clutters.

> **[SCREENSHOT PLACEHOLDER #2 — NTDS Symbology, LOB Rays & Error Ellipses]**  
> *Capture tag:* `--capture manual_02_ntds_lobs`  
> *Show:* Close-up of `NtdsOverlay` displaying a hostile diamond, neutral AIS square, amber ESM LOB rays, a triangulated 1-sigma error ellipse, and `ContactCard`.

---

## 3. Dark Ocean Operations (TAO Guide)
*Master sensor discipline, passive hunting, deep acoustics, and Positive ID before firing a single missile.*

### 3.1 EMCON & Radar Discipline
Your active radars can be detected by enemy ESM at **1.5–2× your own radar detection range**. Use the **EMCON Bar** on `OwnShipConsole` (or fleet-wide in `MassOrdersPanel`):
- **`DELTA` (Unrestricted):** All radars, active sonar, jammers, and Link-16 allowed.
- **`CHARLIE` (Intermittent / Blink):** Search radars pulse on a blink duty cycle (and can blank specific threat sectors) to reduce ESM exposure; active sonar off; Link-16 allowed.
- **`BRAVO` (Passive + Comms):** All radars, active sonar, and jammers silent; passive ESM, passive sonar, and Link-16 active. *(Best default stalking posture!)*
- **`ALPHA` (Full Silence):** Even Link-16 goes dark—use before enemy ELINT satellite passes or submarine ambush.

### 3.2 Passive ESM & Multi-Platform Cross-Fixing
- When an enemy ship or shore radar radiates, your **SLQ-32 / ALR-67 ESM** plots a dashed **amber Line-of-Bearing (LOB)** ray—no range yet.
- **How to get a range fix without turning on your radar:** Keep two friendly units (e.g., two DDGs, or a DDG + airborne MH-60R/P-8) connected on **Link-16** with at least **12° of angular separation** to the emitter. Their LOBs automatically triangulate into a **Cross-Fix + 1-sigma Error Ellipse**.

### 3.3 Deep Acoustics, Thermocline, TMA & Sonobuoys
- Check the **Acoustic Strip** on `OwnShipConsole` for submarines and ASW ships:
  - **Layer Depth (`ABOVE LAYER` / `BELOW LAYER`):** Sound crossing the thermocline loses ~14 dB. Hide your SSN below the layer from surface ships, or dip an MH-60R sonar / drop **DEEP** sonobuoys below the layer to hunt Red subs.
  - **Cavitation Margin:** Exceeding cavitation speed spikes radiated noise (+18 dB). Slow down before entering hostile ASW water.
  - **Towed-Array Stability:** Hard turns disrupt towed arrays; hold a steady leg for ~90 s to regain full passive sensitivity and clear your stern baffles.
- **Bearing-Only TMA (Target Motion Analysis):** Under passive bearing-only rules, a single passive sonar contact starts as a dashed **cyan-teal LOB** with infinite range uncertainty. **Execute a ≥25° course change (maneuver leg)** and hold steady for 30+ s—your TMA solver will collapse the bearing history into a `RoughSolution` and then a solid `FireControlSolution` ellipse.
- **Sonobuoy Fields (`AircraftControlWindow`):** Select your **MH-60R** or **P-8A**, choose `DIFAR` (passive directional) or `DICASS` (active pinging—warns the sub!), select `SHALLOW` (above layer) or `DEEP` (below layer), pick `SINGLE / BARRIER (3) / BOX (4)`, and click the sea to drop. Multi-buoy `DIFAR` cuts auto-cross-fix while your aircraft stays inside VHF relay range.

### 3.4 Neutral Shipping Clutter, AIS & ROE / Positive ID (PID)
- Civil shipping (`cargo_ship`) broadcasts **AIS** (`Normal`), marking them `Neutral`. Beware: enemy warships can run **AIS Dark** or **AIS Spoofing** (broadcasting a fake merchant MMSI while steaming >22 kn or radiating military radar—flagged as **`[AIS!]`** on `ContactCard`).
- Set your **ROE** (`HOLD` / `TIGHT` / `FREE`) in `DoctrineWindow`:
  - Under **`WeaponsTight`**, offensive weapons require **2 independent hostile PID sources** (shown as chips on `ContactCard`: `[RADAR] [ESM] [VIS] [ACOUSTIC] [AIS!]`) or an observed `HostileAct` before fire clearance.
  - Need a second source? Send an **MH-60R** with FLIR for visual PID—or use **`FORCE PID OVERRIDE`** on `ContactCard` at your own ROE risk!

> **[SCREENSHOT PLACEHOLDER #3 — OwnShipConsole EMCON, Acoustic Strip & ContactCard PID]**  
> *Capture tag:* `--capture manual_03_dark_ocean_consoles`  
> *Show:* Side-by-side close-up of `OwnShipConsole` (EMCON bar + Acoustic Layer/Cavitation strip) and `ContactCard` (PID evidence chips + ROE clearance badge).

---

## 4. Kill-Web, Saturation Defense & Fight-Hurt Survival (CWC Guide)

### 4.1 CEC / NIFC-CA, Blind Arcs & Channel Saturation
- A DDG's own SPY-1D can only see sea-skimming missiles inside the **~28 km radar horizon**. To launch **SM-6 Engage-on-Remote** at 80–120+ km, keep an elevated sensor (**P-8A**, **MH-60R**, **AEW orbit**, or forward picket) linked via **CEC / Link-16** (shown as green dashed relay lines on `NtdsOverlay`). Protect that relay—if it's jammed or shot down, your AAW bubble collapses to the horizon!
- **Unmasking Batteries:** Superstructure blind arcs mask CIWS, SeaRAM, and illuminators on certain bearings. Toggle **Blind-Arc Wedges** in `NtdsDisplayPanel` and turn your hull to unmask launchers during saturation raids.
- **Jammed Deconfliction:** If enemy EW breaks Link-16 between two escorts, they stop sharing committed-salvo counts and may double-shoot the same vampire—keep escorts inside clean comms geometry.

### 4.2 Self-Defense Doctrine, OWA Drones & Mk 53 Nulka (`DoctrineWindow`)
- Open **`DoctrineWindow`** from `OwnShipConsole` to configure per-threat-category timelines (`Subsonic`, `Supersonic`, `HighDiver`, and **`Drone / Decoy`**):
  - **Save Your SM-6s:** Route cheap slow **`Drone / Decoy`** waves (`Shahed-136`, `MALD`) to 57mm/5" proximity-fuze guns, **SeaRAM**, and **CIWS** while reserving **SM-6** for supersonics (`YJ-12`/`YJ-18`) and ASBMs.
  - **Soft-Kill & Mk 53 Nulka:** Against active-RF missiles (`Harpoon`/`YJ-83`), schedule **Mk 53 Nulka** hovering decoys and execute a **30–45° seduction turn** away from the Nulka's bearing. Against passive-IIR missiles (`NSM`), RF decoys and chaff have zero effect—rely on hard-kill!
  - **Hard/Soft Deconfliction:** Avoid firing chaff inside the same range band as your own SeaRAM/SM-6 terminal window to prevent self-fratricide.

### 4.3 Fight-Hurt Ship Systems & Priority-Policy DC
When a ship takes hits, you do **not** micromanage individual repair lockers—you command via two standing policies on `OwnShipConsole` (or fleet-wide in `MassOrdersPanel`):
1. **Load-Shedding Policy (`LOAD SHED`):** When damaged generators/chilled-water plants cut `PWR` or `CW` below 100%:
   - **`COMBAT`:** Keeps SPY-1D full-power + VLS online; sheds AECM and caps speed.
   - **`MOBILITY`:** Preserves propulsion + VLS; drops SPY-1D to reduced power and sheds AECM.
   - **`BALANCED`:** Derates radar, VLS cadence, and speed proportionally.
2. **Damage Control Policy (`DC POLICY`):** Automatically assigns finite Repair Lockers each tick:
   - **`STANDARD`:** *Magazine Cooling > Dewatering > Fire > Combat Systems > Propulsion*
   - **`FIGHT THROUGH`:** *Magazine Cooling > Combat Systems > Fire > Dewatering > Propulsion*
   - **`SAVE SHIP`:** *Magazine Cooling > Dewatering > Fire > Propulsion > Combat Systems*
- **Watch for `MAG HEAT` & `LIST`:** If fire spreads next to a VLS magazine, `MAG HEAT` flashes amber/red—ensure a locker is boundary-cooling it to prevent catastrophic cook-off. Heavy `LIST` (>8°) locks out helo recovery until dewatering restores stability.

### 4.4 Multi-Platform TOT Strikes & AAWC Sectors
- **Fire Mission Planner (`FireMissionPlanner`):** Select a shooter + target track to plan single-ship **RBL** (Range & Bearing Launch with up to 8 waypoints) or **BOL** (Bearing-Only Launch corridor), or switch to **Coordinated TOT Package** mode to bind **2+ heterogeneous shooters** (e.g., LCS NSM + shore NMESIS + P-8 Harpoon + Virginia Tomahawk) to one shared **Time-on-Target clock**—even adding a **`T-15s` MALD/drone precursor wave** to soak up enemy defenses!
- **AAWC Sectors (`ScreenCommanderWindow`):** Assign each escort an azimuth sector and threat-class ownership (e.g., DDG-1 owns 000°–180° + ASBM; DDG-2 owns 180°–360°; LCS-2 sits inside as SeaRAM goalkeeper). Any threat inside 12 nm automatically overrides sector rules for self-defense.

> **[SCREENSHOT PLACEHOLDER #4 — Coordinated TOT Package & Fight-Hurt Console]**  
> *Capture tag:* `--capture manual_04_killweb_tot_dc`  
> *Show:* Multi-axis TOT waypoint preview on `NtdsOverlay` alongside `FireMissionPlanner`, `DoctrineWindow` (with Nulka & Drone tab), and `OwnShipConsole` showing `PWR`/`CW`/`DC POLICY`.

---

## 5. Theater Campaign, Logistics & EABO (JFMCC / MOC Guide)

### 5.1 MOC Dashboard & Dual Campaign Modes (`MocDashboard`)
The collapsible top-center **MOC · Theater Planner** drawer tracks:
- **Campaign Mode Badge:** `COMPRESSED` (1–6 hour operational sessions with accelerated reload/repair) vs. `TRAINING` (realistic multi-day persistent timelines across chained sorties).
- **SATVUL Strip:** Live countdowns to the next **Red** and **Blue** overhead satellite passes (`SAR`, `EO`, `ELINT`). Before a Red pass, go **EMCON Alpha** (defeats ELINT), duck under cloud/night (defeats EO), or disperse/mask in AIS lanes!
- **Theater Logistics Ledger:** Fleet-wide SM-6 / NSM / TLAM totals, CLF oiler status, EABO readiness, and operational site health.

### 5.2 Fuel Curves, CLF UNREP & Pier VLS Reload
- **Fuel Endurance ($P \propto v^3$):** Check `OwnShipConsole`'s fuel readout (`FUEL 68% · 1,420 nm @ 15 kn / 340 nm @ 28 kn`). Transit at cruise speed; save sprint speed for combat!
- **Underway Replenishment (UNREP):** Station a ship within 120 m alongside a friendly **CLF Oiler (T-AO)** at **8–14 kn** on a matching heading in `Sea State ≤ 5` to transfer fuel and non-VLS stores. UNREP increases your radar/acoustic signature and breaks immediately on hard maneuvers.
- **VLS Reload & Shipyard Repair:** Mk 41 VLS cells cannot be reloaded at sea in rough weather—moor at an intact friendly **`Pier`** or **`Shipyard`** site to pull missiles from island `TheaterSite` stocks and repair permanent hull damage. Conversely, hitting enemy **`Depot`**, **`Pier`**, or **`Radar`** sites with Tomahawks starves their forward reload and blinds their OTH picture!

### 5.3 EABO Shoot-and-Scoot & Road Logistics
- Island-based **NMESIS**, **G/ATOR**, and **JLTV** units navigate along your procedural island road networks.
- After an NMESIS fires, its launch plume spikes **Counter-Battery Exposure**—Red OpFor AI will cue a strike on that pad! Keep **Auto-Scoot** enabled (or manually order it along the road) to relocate >800 m to an alternate `revetment` pad or back to a `Depot` for canister reload, or shuttle teams between islands via **LCU / MV-22B**.

### 5.4 Delegated CWC OPTASK & True WSM Submarine Comms
- **OPTASK (Command by Negation):** Open `ScreenCommanderWindow` to assign standing task-group missions (`BARRIER PATROL`, `ASW PROSECUTION BOX`, `ESCORT CLF`, `TRANSIT & STAGE`). Issuing any manual order temporarily pauses the OPTASK until you click **`RESUME OPTASK`**.
- **True WSM Submarine Comms:** When **True WSM** is enabled and your `Virginia` SSN is deep below the thermocline (>20 m):
  - Direct real-time orders are **locked out** (`DEEP — WSM LOCKED`). The sub executes its assigned **WSM Zone** & OPTASK autonomously and buffers passive sonar contacts locally.
  - It automatically ascends to **Periscope Depth** at its scheduled broadcast window to upload contacts and pull queued orders—or click **`SEND VLF BELL-RINGER`** on `OwnShipConsole` to summon it shallow early (risking mast detection!).

### 5.5 Chokepoint Mine Warfare (MIW) & LCS-2 MCM
- Enemy **Influence** and **CAPTOR** minefields can bottle up 2 km island channels. Send an **LCS-2** at sweep speed (6–10 kn) through the chokepoint to neutralize mines and mark a safe yellow-buoy **Cleared Q-Route Corridor** for your CLF oilers and amphibious shipping.

> **[SCREENSHOT PLACEHOLDER #5 — MOC Dashboard, Operational Sites & WSM/Q-Route Overlay]**  
> *Capture tag:* `--capture manual_05_theater_moc`  
> *Show:* Procedural island with real port/depot/radar `.gltf` buildings, `MocDashboard` open at top-center, dashed blue Submarine WSM Zone, and cleared yellow-buoy Q-route channel.

---

## 6. Air Wing, Carriers & the Air Tasking Order (AWC Guide)

### 6.1 Airfields vs. STOBAR / EMALS Carriers
- Select any friendly **Carrier** or **Land Airfield** to view its **Deck Strip** on `OwnShipConsole`:
  - **`DECK STATE`:** `READY`, `LAUNCHING`, `RECOVERING`, `FOUL` (cannot launch while recovering), or `DAMAGED` (runway cratered `< 40%` operational).
  - **`WOD` (Wind-Over-Deck):** Carriers must steam into the wind to meet minimum WOD knots for fixed-wing launches/recoveries.
  - **STOBAR vs. EMALS:** Ski-jump carriers (*Liaoning/Shandong*) enforce strict takeoff weight limits (trading fuel for heavy AShMs and blocking heavy AEW), while EMALS/CATOBAR (*Fujian*/CVN) and land airfields launch full-weight strike and AEW packages.
  - **`SCRAMBLE ALERT-5`:** 1-click immediate launch of pre-spotted CAP fighters against pop-up raids.

### 6.2 Fuel, Afterburner, Drop Tanks & Aerial Refueling (AAR)
- Afterburner dash burns ~4.2× cruise fuel; external drop tanks burn first. Flights automatically warn at **`JOKER`** (triggering relief launch) and RTB at **`BINGO`** unless a friendly **Tanker Orbit** is closer. Protect your tankers—and hunt the enemy's!

### 6.3 The ATO Mission Board (`AtoBoard`) & Autonomous BVR
- Open the bottom-left **`ATO · AIR TASKING ORDER`** drawer:
  - **Standing Orbits (Auto-Relief):** Click **`AEW`**, **`BARCAP`**, **`TANKER`**, or **`ASW`** and drag on the sea to create a continuous racetrack orbit. When the on-station flight hits `JOKER`, your carrier/airfield automatically launches its relief so your CEC/CAP umbrella never goes dark.
  - **Alpha Strike Packages:** Select a target track, toggle **`SWEEP`** (fighters), **`EW`** (standoff jamming corridor), **`TANKER`**, and **`STRIKERS`**, and click **Commit**—the package synchronizes push times, EW jamming, and `TotStrikePackage` weapon release automatically.
  - **Autonomous BVR Tactics:** Fighter flights automatically **crank** (hold radar gimbal edge after Fox-3 launch) and **notch/pump** defensively on incoming Pitbull warnings—no individual-jet dogfight micromanagement required.

> **[SCREENSHOT PLACEHOLDER #6 — ATO Board, Standing Orbits & Carrier Deck Strip]**  
> *Capture tag:* `--capture manual_06_airwing_ato`  
> *Show:* `AtoBoard` open at bottom-left, `OwnShipConsole` showing Carrier/Airfield Deck Strip + `WOD` + `SCRAMBLE ALERT-5`, and AEW/CAP/Tanker racetracks + EW jamming corridor on `NtdsOverlay`.

---

## 7. Scenarios, OPORD Briefing, AAR Replay & Scenario Editor

### 7.1 Playing Built-In Training & Campaign Scenarios (`ScenarioBrowser`)
Open **`ScenarioBrowser`** to choose from 5 progressive scenarios (toggle **`COMPRESSED`** or **`TRAINING`** mode before launching):
1. **`01_dark_ocean_pid`** *(TAO)* — EMCON Bravo, ESM cross-fixing, AIS-spoofing Red SAG in neutral traffic, MH-60R visual PID.
2. **`02_saturation_fight_hurt`** *(CWC)* — 3-axis MALD + Shahed-136 + YJ-12/YJ-83 TOT raid, CEC relay defense, Nulka seduction, Fight-Hurt DC.
3. **`03_eabo_strait_denial`** *(Operational)* — NMESIS/G-ATOR road shoot-and-scoot, Virginia SSN under True WSM lockout, CLF UNREP.
4. **`04_air_wing_bastion`** *(AWC)* — Airfield/carrier deck cycles, AEW/CEC relief orbits, BVR & standoff EW corridors.
5. **`05_joint_maritime_campaign`** *(JFMCC)* — Full joint theater campaign with all 6 slices active against Adaptive OpFor AI.

### 7.2 Pre-Mission OPORD Briefing & Pre-H-Hour Planning (`OpordBriefingScreen`)
- Review **SITUATION & INTEL** (uncertain intel estimate—never leaks Red ground truth!), **ENVIRONMENT & SATVUL**, **ROE & RULESET**, and **BLUE OOB**.
- Click **`ENTER PRE-H-HOUR PLANNING`** to load the theater paused at `T-00:00`: set your initial EMCON, DC/Load-Shed policies, WSM submarine zones, OPTASK barriers, and ATO orbits before clicking **`COMMENCE OPS`**.

### 7.3 Post-Mission Tactical Grade & AAR Replay (`AarDebriefScreen` & `AarReplayBar`)
- At mission end, **`AarDebriefScreen`** awards a War-College **Tactical Grade (`A–F`)** across 4 pillars: **Mission Outcome (40)**, **ROE Compliance (20)**, **Magazine Efficiency (20)**, and **EMCON & Logistics Discipline (20)**.
- Click **`OPEN AAR REPLAY`** to launch **`AarReplayBar`** at bottom-center:
  - Scrub the timeline or jump straight to **`FIRST DETECT`**, **`LAUNCH`**, **`HIT`**, and **`SUNK`** markers.
  - Toggle **`CIC VIEW`** (what you actually saw on NTDS) vs. **`GOD VIEW`** (ground truth + hidden Red OpFor AI posture transitions and strike decisions!) to see *exactly* when and why Red found you.

### 7.4 Visual Scenario & OOB Editor + Monte Carlo COA Runner (`ScenarioEditor`)
- Roll any procedural map seed (`REGENERATE MAP`), set weather/sea state/thermocline, pick `BLUE / RED / NEUTRAL`, and click-to-place ships, subs, aircraft, EABO vehicles, and minefields (`Q`/`E` rotate, `Delete`/`Backspace` remove).
- Configure per-unit Fuel %, Ammo %, EMCON, AIS mode, DC Policy, ruleset toggles, Red `OpforDoctrine` (`CautiousBastion`, `AggressiveSaturation`, `AsymmetricGrayZone`), and victory objectives.
- Save portable JSON to `user://scenarios/<id>.json`, click **`PLAY SCENARIO`**, or click **`RUN 10x MONTE CARLO COA`** to batch-simulate your battle plan headless and view win-rate, expected losses, and VLS expenditure statistics!

> **[SCREENSHOT PLACEHOLDER #7 — OPORD Briefing, AAR God-View Replay & Scenario Editor]**  
> *Capture tag:* `--capture manual_07_scenarios_editor_aar`  
> *Show:* 3-panel collage or individual shots of `OpordBriefingScreen`, `AarReplayBar` (`GOD VIEW`), and `ScenarioEditor` with Monte Carlo COA summary popup.

---

## 8. Sandbox Hotkeys, F1 Tuning & CLI Reference

### Sandbox / Test Scene Hotkeys (`scenes/OceanTest.tscn`)
| Key | Action |
|---|---|
| `F1` | Toggle live **Tuning Screen** (edit & save `.tres` rules/settings with live readouts) |
| `F3` | Cycle ocean FFT debug views |
| `F4` | Trigger bow splash on nearest ship |
| `[` / `]` | Decrease / increase fleet speed (±2 kn) |
| `F5` | Fire test NSM salvo |
| `F6` / `F7` | Fire test Light Missile (normal / alternate) |
| `F8` / `Shift+F8` | Fire 57mm deck gun |
| `F9` / `F10` | Spawn inbound missile threat (subsonic / alternate) |
| `F11` / `F12` | Toggle target / own-ship point defense |
| `M` / `Shift+M` | Trigger test damage / blast |

### Useful Command-Line Runners
```bash
# Play a specific procedural map seed
godot --path . -- --seed=11

# Run a headless 20-iteration Monte Carlo COA analysis on any JSON scenario
godot --headless --path . -- --coa-scenario=res://scenarios/05_joint_maritime_campaign.json --coa-batch=20

# Capture a 1920x1080 screenshot for manual/review (saves to captures/ and quits cleanly)
godot --path . --resolution 1920x1080 -- --capture <tag>
```
