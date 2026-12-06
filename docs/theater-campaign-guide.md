# Naval Wargame — Theater Campaign & Logistics Field Guide

This guide explains all of the new **Theater Campaign & Logistics** mechanics added across Phases 1–6 in plain English, along with how a commander or planner is expected to use them during a campaign.

---

## 1. The Big Picture: Two Ways to Play

Everything in the theater campaign runs on the same simulation engine, with a single pacing switch (`Campaign Mode`) that adapts the timeline to how you want to play:

- **Compressed Operational Mode** *(default — best for 1–6 hour sessions)*: Reloads, repairs, underway replenishment, and satellite orbits run faster so you can fight a full operational cycle in a single sitting.
- **Realistic Training Mode** *(best for multi-day war-college / planner exercises)*: Timelines run 1:1 with real-world hours and days. Ships take realistic hours to reload VLS cells or repair battle damage between sorties, and every fuel ton, missile cell, and hull scar carries forward into the next day's sortie.

> **Opt-In Safety Switches:** By default, the strictest constraints (`EnforceFuelAndAmmo`, `AutoScootAfterSalvo`, `EnforceSubComms`, and `SatvulRules.Enabled`) start turned **OFF** in their F1 Tuning files so quick tactical sandbox battles work just like before. Turning them **ON** in F1 Tuning (or in a theater scenario) activates the full campaign ruleset.

---

## 2. Operational Sites (Centers of Gravity)

Every island in the procedural theater has real, living infrastructure wrapped around its sites:

- **Bases, Harbours, Depots, Piers, Shipyards, Coastal Radars, and Missile Pads** each have hit points, an operational percentage (`0–100%`), and live inventories of fuel and missiles (SM-6, NSM, Tomahawk, and torpedoes).
- **Real Consequences of Strikes:** When a missile or bomb hits near a site, it damages the facility's operational health and destroys a proportional share of the fuel and missiles stored inside it.
- **Depot Supply Chains:** Island **Depots** feed connected **Piers**, **Shipyards**, and **Missile Pads** along the island's road network. If the enemy destroys your Depot, your island's piers don't vanish, but their reload and repair throughput drops by **75%**—turning Depots and Coastal Radars into high-value operational Centers of Gravity (COGs) worth defending and targeting.

**How to use it:**
- Keep the **Theater Layer** enabled in the `NTDS` filter panel so you can monitor every site's health bar and remaining VLS/fuel stock right on the tactical map.
- Prioritize protecting your own **Depot**, **Shipyard**, and **High-Elevation Radar** sites—and plan strikes against the enemy's equivalent sites to cripple their reload tempo and blind their over-the-horizon radar picture.

---

## 3. Fuel Endurance & Underway Replenishment (UNREP)

Ships no longer have infinite high-speed sprint endurance. Fuel burn follows real naval physics (power scales with the **cube of speed**, plus a steady hotel electrical load):

- **Cruise vs. Sprint:** A DDG-51 cruising at **15 knots** burns about **3.3 tons/hour** (~6,360 nm range). Sprinting at **30 knots** burns **22.9 tons/hour** (~1,830 nm range)—nearly **7× faster burn** for twice the speed.
- **Running Dry:** When fuel enforcement is active and a ship hits `0` tons, its speed caps to `0` knots (adrift on auxiliary power) until refueled.
- **At-Sea Refueling (CLF Oilers & UNREP):** Combat Logistics Force ships (T-AO oilers and T-AKE dry-cargo ships) can refuel warships and transfer non-VLS stores (gun rounds, chaff, Mk 53 Nulka decoys) while underway.
  - **UNREP Envelope:** To connect the rig, the receiving ship must station alongside within **120 m**, match heading within **±10°**, hold **8–14 knots**, and have **Sea State 5 or calmer**.
  - **The Risk:** While connected in UNREP, the two ships together have a much larger radar cross-section (**1.6×**) and louder acoustic signature (**+6 dB**). If either ship maneuvers hard or the sea state climbs to **Sea State 6**, the rig breaks away immediately.

**How to use it:**
- Check the **Fuel Endurance** line in the **Own-Ship Console** (`FUEL 68% · 1,420 nm @ 15 kn / 340 nm @ 28 kn`) before ordering long high-speed sprints.
- Transit at 14–16 knots and save 28–30 knot sprints for combat maneuvers or intercepting threats.
- Stage your CLF oiler in a safe rear area (or behind an island), assign an escort to screen it, and pull low-fuel warships back for UNREP when seas are calm and no enemy satellites or submarines are nearby.

---

## 4. Pier Reloading & Shipyard Repairs

Vertical Launch System (VLS) cells (SM-6, NSM, Tomahawk) cannot be reloaded at sea during UNREP—you must return to a friendly **Pier** or **Shipyard**:

- **Pier VLS Reload:** Mooring a friendly ship within docking range of an intact Pier or Shipyard reloads its expended VLS cells one by one directly from that site's missile stock. If the site runs out of missiles or gets knocked out by an enemy strike, reloading stops immediately.
- **Shipyard Hull Repair:** Permanent battle damage (destroyed hull sections and permanently knocked-out weapons or sensors) cannot be fixed by at-sea damage control. Mooring at an intact **Shipyard** repairs both temporary and permanent section damage and brings knocked-out systems back online.

**How to use it:**
- Rotate low-magazine air-defense destroyers back to a friendly Pier *before* your entire screen runs out of SM-6 interceptors.
- If a valuable warship takes heavy battle damage and survives, withdraw it to a friendly Shipyard so it can be restored either during the sortie or between sorties in a multi-day campaign.

---

## 5. EABO Coastal Missile Warfare & Island Logistics

Marine Expeditionary Advanced Base Operations (EABO) turn islands into mobile, hard-to-kill sea-denial bastions:

- **NMESIS Shoot-and-Scoot:** When an NMESIS anti-ship missile truck fires a salvo, its **counter-battery exposure** spikes to `100%` at the launch pad (representing launch plume and radar/acoustic cueing).
  - With auto-scoot enabled, the launcher automatically stows, packs up, and drives away along the island's procedural road network. Moving more than **800 m** from the firing pad clears its counter-battery exposure back to `0%`.
  - If its NSM canisters are empty, it drives along the island roads to the nearest intact **Depot** (or **Pier**), reloads fresh canisters from that site's stock, and relocates to an alternate missile pad.
- **Inter-Island Landing Craft Shuttles (LCU / LCAC):** You can embark 1–2 ground vehicles (NMESIS launchers or JLTV command trucks) onto a landing craft (`LCU` at 12 kn or `LCAC` hovercraft at 35 kn) at a friendly pier, sail across open water around islands, and disembark them onto another island's dry land and road network. Rough seas (**Sea State 5+**) hold shuttles at berth until weather clears.
- **High-Elevation Coastal Radars:** Procedural mountain-shoulder radar sites sit hundreds of meters above sea level, giving them roughly **3× the radar horizon** (~123 km) of a surface warship (~41 km). While intact (`≥ 35%` health), they feed over-the-horizon contacts directly to your fleet over Link 16. If damaged below 35%, they go blind immediately.

**How to use it:**
- Use your coastal mountain radars to spot enemy surface groups over the horizon without turning on your warships' radars.
- Pair NMESIS launchers with a JLTV command vehicle, fire from coastal pads, and let them scoot along island roads to reload at the Depot and re-position before enemy counter-battery fire arrives.
- Use LCU/LCAC shuttles during calm weather (Sea State ≤ 4) to reposition coastal missile batteries onto forward central islands to lock down chokepoints.

---

## 6. Delegated Fleet Orders (CWC OPTASK & Command by Negation)

Instead of micromanaging every ship's waypoints, you can delegate standing Composite Warfare Commander (CWC) missions from the **Screen Commander** window:

- **Barrier Patrol:** Ships pace back and forth along a patrol line between two endpoints and track/engage confirmed hostile contacts within weapons range (respecting ROE when enforced).
- **ASW Prosecution Box:** Escorts patrol a box and automatically slow below their cavitation speed whenever prosecuting a submarine contact so their passive sonar stays quiet.
- **Escort CLF:** Escorts maintain a protective screen around your oiler/supply ship and automatically match its transit or UNREP speed.
- **Transit & Stage:** Ships sail at their fuel-optimal cruise speed to a staging point or pier and stop on arrival.
- **Command by Negation:** If you ever need to intervene, simply issue any manual move, waypoint, or patrol order to a ship. Its autonomous OPTASK pauses immediately (`PAUSED`) so it never fights your control. When you're done, click **RESUME OPTASK** in Screen Commander to hand it back.

---

## 7. Realistic Submarine Command (WSM & VLF Bell-Ringer)

When **WSM Submarine Comms** (`EnforceSubComms`) is enabled, submarines behave like real submarines rather than telepathic underwater drones:

- **WSM Zones:** Assign your submarine a **Water Space Management (WSM) Zone** (patrol box, deep patrol depth below the thermocline, standing OPTASK, and scheduled broadcast interval).
- **Hard Comms Lockout When Deep:** Whenever a submarine is deeper than **20 m**, you cannot send it instant direct orders—any direct order is rejected with `SUB DEEP — WSM LOCKED` and the countdown to its next broadcast window.
- **Local Contact Buffering:** While deep, enemy ships the submarine hears on passive sonar stay buffered onboard rather than instantly appearing on your fleet's Link 16 picture.
- **Scheduled Windows & One-Way VLF Bell-Ringer:**
  - At its scheduled broadcast window—or when you click **SEND VLF BELL-RINGER** in the Own-Ship Console—the submarine checks that no enemy surface ships are overhead (within 4.5 km).
  - If clear, it ascends to **Periscope Depth (15 m)**, briefly exposing its mast to enemy radar and visual detection, uploads all buffered sonar tracks into friendly `TrackFiles`, pulls any queued commander order, and dives back below the thermocline.

**How to use it:**
- Give your submarines clear WSM zones and standing orders *before* they dive deep.
- Use **VLF Bell-Ringer** sparingly—forcing a submarine up to periscope depth when enemy maritime patrol aircraft or warships are nearby risks getting it detected.

---

## 8. Space-Based Surveillance & SATVUL Windows

When **SATVUL** (`SatvulRules.Enabled`) is active, Blue and Red orbital constellations periodically sweep across the theater:

- **SAR (Synthetic Aperture Radar):** Sees through clouds, storms, and darkness (with mild degradation in heavy seas above Sea State 4) and injects low-Track-Quality snapshot cues into `TrackFiles`.
- **EO (Electro-Optical):** High-resolution daylight cameras that are **blocked by night** and **blocked by fog, rain, or storms**.
- **ELINT (Electronic Intelligence):** Listens strictly for active radio/radar emissions (radiating ships and shore radar sites). Going to **EMCON Alpha** (radio/radar silence) completely defeats overhead ELINT passes.

**How to use it:**
- Watch the **SATVUL Countdown Strip** at the top of the **MOC Dashboard** (`RED SAR IN 01:21`, `BLUE ELINT IN 05:40`).
- Before a **Red ELINT** pass arrives, switch your surface task group to **EMCON Alpha** so they pass undetected.
- Before a **Red EO** or **SAR** pass arrives, disperse formations, avoid conducting UNREP in the open, or use bad weather / night to mask movement from EO satellites.
- Time your own strikes or reconnaissance to capitalize on fresh **Blue SAR/ELINT** snapshot cues.

---

## 9. Chokepoint Mine Warfare & LCS-2 Q-Route Sweeping

Narrow straits and harbour approaches can be mined with two smart mine types:

- **Influence Mines (Mk 62/65 Quickstrike):** Detonate directly under a passing warship's keel, causing severe underwater hull damage and flooding.
- **CAPTOR Mines (Mk 60):** Listen acoustically out to 1.2 km and release a live homing torpedo when a qualifying hostile warship transits their sensor cone.
- **Smart Discrimination:** Mines ignore small civilian fishing boats below `MinShipDisplacementTons` (500 t) and can use a **ship-count delay** (letting the first ship pass before arming on the second).
- **LCS-2 Q-Route Sweeping:** An LCS-2 running an active MCM sweep at **6–10 knots** neutralizes mines across a **280 m** corridor ahead of its hull and marks an emerald **Q-ROUTE CLEARED** lane on the tactical map.

**How to use it:**
- Never send high-value CLF oilers, amphibious shuttles, or destroyers straight through a suspected enemy chokepoint.
- Send an **LCS-2** ahead at 8 knots to sweep a clean Q-route corridor first, then route your follow-on ships strictly inside the cleared emerald lane.

---

## 10. Persistent Campaigns, AAR Replay, & Monte Carlo COA Analysis

- **Between-Sortie Persistence:** `CampaignState` saves the entire theater to JSON (map seed, clock, every site's HP/stocks, every ship's fuel, VLS counts, hull damage, and shipyard repair queues). Advancing between sorties simulates off-screen shipyard repairs, pier reloads, and depot replenishment according to your chosen Campaign Mode, then restores the exact state into the next sortie.
- **After-Action Review (AAR) Replay:** Click the top-left **AAR** button to open the replay bar at the bottom of the screen. You can load any saved AAR JSON file (or snapshot the live battle), scrub through time, jump straight to key moments (**FIRST DETECT**, **LAUNCH**, **HIT**, **SUNK**), and toggle between **CIC VIEW** (what Blue actually believed) and **GOD VIEW** (complete ground truth) to critique your decisions.
- **Monte Carlo COA Runner (Headless CLI):** Planners can run a scenario $N$ times with different random seeds from the command line (`--coa-batch=20 --coa-scenario=chokepoint_transit`) to get statistical win rates, average ship losses, missile expenditures, and remaining fuel percentages exported as JSON and CSV.

---

## 11. Quick-Reference: Where Everything Lives in the UI

| Control / Panel | Location | What It Does |
|---|---|---|
| **NTDS** button | Top-left (`X=14`) | Opens display filters, including the **Theater Layer** toggle (Site COGs, WSM zones, OPTASK overlays, Q-routes, SATVUL swaths). |
| **MOC** button | Top-left (`X=84`) | Toggles the collapsible **MOC Theater Planner** drawer at top-center (SATVUL countdowns, Fleet VLS, CLF oilers, EABO NMESIS, Blue COGs, Campaign Mode badge). |
| **AAR** button | Top-left (`X=144`) | Toggles the bottom-center **AAR Replay Bar** (play/pause/speed, scrubber, event jumps, `CIC VIEW` / `GOD VIEW` toggle). |
| **Own-Ship Console** | Top-right (when unit selected) | Shows **Fuel Endurance** (`nm @ 15 kn / 28 kn`), **UNREP / Moored** status, and—for submarines—the **WSM Comms** panel (`DEEP (WSM LOCKED)`, next sync timer, buffered tracks, `SEND VLF BELL-RINGER`). |
| **Screen Commander** | Pop-up from Mass Orders | Includes the **OPTASK** mission selector (`BARRIER PATROL`, `ASW BOX`, `ESCORT CLF`, `TRANSIT & STAGE`), **ASSIGN OPTASK**, and **RESUME OPTASK**. |
| **F1 Tuning Screen** | Press `F1` | Live-edit every new rules file (`logistics_rules.tres`, `eabo_rules.tres`, `wsm_rules.tres`, `campaign_rules.tres`, `satvul_rules.tres`, `influence_mine.tres`, `captor_mine.tres`) with plain-English readouts. |

---

## 12. Putting It All Together: A Typical Sortie Workflow

1. **Pre-Sortie Setup:** Check the **MOC Dashboard** for your fleet's total VLS count, online Blue COGs, and upcoming **SATVUL** enemy satellite passes.
2. **Delegate Standing Missions:** Assign your surface escorts to **Barrier Patrol** or **Escort CLF** via Screen Commander, and assign your submarines to deep **WSM Zones** before they submerge.
3. **Control the Chokepoints:** If a strait may be mined, lead with an **LCS-2** at 8 knots to sweep a **Q-route** before bringing your CLF oiler or amphibious landing craft through.
4. **Fight Under SATVUL & EMCON:** Watch the Red satellite countdown; drop to **EMCON Alpha** before Red ELINT passes, rely on your high-elevation coastal radars and Link 16 for over-the-horizon targeting, and let your **NMESIS** launchers shoot-and-scoot along island roads to reload at the Depot.
5. **Sustain & Rotate:** Watch fuel endurance in the Own-Ship Console. Conduct **UNREP** in calm seas away from enemy threats, rotate depleted destroyers back to intact **Piers** for VLS reloads, and withdraw heavily damaged ships to **Shipyards**.
6. **Review & Persist:** After the engagement, open the **AAR Replay Bar** to compare **CIC VIEW** against **GOD VIEW**, then save the **CampaignState** and advance between sorties to carry your fleet's fuel, magazines, and shipyard repairs into the next day.
