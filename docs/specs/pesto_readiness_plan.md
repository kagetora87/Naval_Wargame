# PESTO Fleet Readiness & CASREP System — Design & Implementation Plan

## 1. Overarching Design Principle

**PESTO is the long-term operational health of the force; Fight-Hurt is its immediate physical condition.**

A warship can be undamaged yet unready (under-manned, short on repair parts, rusty in `AW` or `MOB-D`, or carrying a pre-existing Cat 3 illuminator CASREP). Conversely, a ship can take battle damage yet recover rapidly because it has qualified personnel, strong `MOB-D` training, and deep COSAL spares.

---

## 2. Core Model & Rules

### Opt-In Gate & Honesty
- Controlled by `PestoRules` (`res://ships/readiness/pesto_rules.tres`), registered in the F1 Tuning screen and scenario rulesets.
- `Enabled = false` by default for full backward compatibility with legacy scenes and tests.
- When disabled, readiness UI displays `PESTO DISABLED` rather than fabricating `C1` ratings.
- Mission areas inapplicable to a hull class (e.g., `AVIATION` on a submarine, `USW` on an oiler) display `N/A` and do not affect overall readiness.
- **OPFOR Symmetry:** Enemy ships run the identical PESTO & CASREP model under the hood (hidden behind fog-of-war).

### C-Rating Scale & Muted Visual Tokens
| Rating | Label | Score Band | Color |
|---|---|---|---|
| `C1` | Full | 85–100% | `#79C6A3` (Muted Green) |
| `C2` | Substantial | 70–84% | `#D6C47B` (Muted Amber) |
| `C3` | Limited | 50–69% | `#D99A66` (Muted Orange) |
| `C4` | Severe | 0–49% | `#DD7777` (Muted Red) |
| `N/A` / Off | Disabled | — | Slate Gray (`#5D7485`) |

Overall ship rating rolls up from the lowest pillar (`P`, `E`, `S`, `T`, `O`) and any active Cat 4 CASREP (`C4` cap) or Cat 3 CASREP (`C3` cap).

### Three-Layer Mission Area Readiness
For each applicable mission area (`AW`, `SUW`, `USW`, `EW`, `MOB-D`, `MOB-E`, `MOB-N`, `AVIATION`), the model tracks three distinct measurements:
1. **Training Proficiency (`T`)** — Crew tactical/procedural proficiency, independent of hardware state.
2. **Current Capability** — Hardware/equipment availability (after CASREPs and battle damage), combined with Personnel fit/fill and Ordnance availability.
3. **Effective Mission Readiness** — Live combat-effective score (weighted/capped by the limiting factor) with an explicit **Primary Limiting Factor** (e.g., *Equipment capability*, *Training proficiency*, *Personnel fit/fill*, *Ordnance*).

### PESTO Pillars & Gameplay Hooks
- **P — Personnel (Fit / Fill):** Overall manning (`Fill%`) and key-billet qualification (`Fit%`). Scales Repair Locker staffing/DC throughput and watchstander reaction cadence. Restorable only at friendly Port/Pier (Phase 2).
- **E — Equipment (Material Condition & CASREPs):** Baseline material health plus active **CASREPs** (`CAT 2` minor degradation, `CAT 3` major mission-area impairment, `CAT 4` primary mission area down / severe casualty). Directly degrades mapped subsystems (radar power, illuminator channels, chilled water, propulsion cap, sonar, CIWS, ESM, flight deck, VLS cadence).
  - **Required CASREP Readout — Mission Impact:** Every CASREP computes and displays its explicit **Mission Impact**: overall ship rating delta (e.g., `Overall: C2 → C3`), affected mission area drop (`AW Effective: 92% → 66%`), and concrete tactical effect (`Illumination channels 2 → 1`).
- **S — Supply (COSAL / Spares & DC Stores):** Onboard repair parts and DC consumables. Low `S` gates underway CASREP repairability (`Awaiting Parts`) and caps sustained DC consumables.
- **T — Training (8 Mission Areas):** Drives concrete combat & shiphandling modifiers:
  - `MOB-D`: Fire/flood suppression rate & DC repair speed (`HullState`).
  - `MOB-E`: Engineering recovery & power/CW margin (`ShipServices`).
  - `MOB-N`: Helm/turn responsiveness & UNREP handling.
  - `AW`: SAM/VLS & CIWS engagement cadence / reaction delay.
  - `SUW`: Naval gun dispersion / settle time.
  - `USW`: Sonar detection/classification efficiency.
  - `EW`: ESM/jammer effectiveness.
  - `AVIATION`: Flight deck turnaround & weather margin.
- **O — Ordnance:** Live rollup of ship magazines (VLS SM-6/NSM/TLAM, torpedoes, chaff/Nulka, gun/CIWS rounds) plus any ordnance-locking CASREPs. Never duplicates weapon inventory.

---

## 3. UI Architecture (Maritime Command System)

Palette matches `TacticalStyle`: Background `#0B141D`, Panel Header `#14222E`, Borders `#304552`, Selection `#65C5D6`, Barlow Semi Condensed headings, IBM Plex Sans body, IBM Plex Mono numerical telemetry.

1. **Tactical Readiness Strip (`OwnShipConsole`):**
   - Compact persistent bar displaying `OVERALL` + `P`, `E`, `S`, `T`, `O` cells.
   - Each cell renders a **procedural PESTO vector icon paired with its letter** (`P`, `E`, `S`, `T`, `O`) and its `C1`–`C4` badge.
   - Clicking any cell opens the Ship Readiness Window directly to that tab; clicking `READINESS DETAILS ›` opens Overview.
2. **Ship Readiness Window (`ShipReadinessWindow`):**
   - Header with procedural ship silhouette, name/class, overall C-rating + delta (`↓ FROM C2`), and status badge.
   - `OVERVIEW` + 5 dedicated tabs (`PERSONNEL`, `EQUIPMENT`, `SUPPLY`, `TRAINING`, `ORDNANCE`), each with its PESTO icon.
   - Overview shows the 5 PESTO summary cards, Mission Area Readiness bars (effective readiness + 3-layer breakdown), and Active CASREPs (including **Mission Impact** and repair status).
3. **Fleet Readiness Matrix (`FleetReadinessWindow`):**
   - Movable, resizable MOC-level window (accessible from `MocDashboard` and `TacticalHud`).
   - Top KPI strip (`ASSIGNED UNITS`, `C1`–`C4`, `ACTIVE CASREPS`), filters (Task Group / Side, Class, Readiness, CASREP), sortable columns, `PRIMARY LIMITATION` column, and toggle between **Administrative View (PESTO)** and **Functional View (Mission Areas)**.
   - Bottom selection bar with `SHIP READINESS`, `VIEW CASREPS`, and `LOCATE UNIT` (focuses camera on ship).
4. **CASREP Management Window (`CasrepManagementWindow`, Phase 2):**
   - Theater-wide material casualty register with KPI strip, filter/sort, CASREP detail pane (including **Mission Impact**), automatic ship's force repair lifecycle, `SOURCE PARTS` logistics integration, and repair prioritization.
5. **OPORD & AAR Integration:**
   - Reused compact Fleet Readiness summary block in `OpordBriefingScreen` (Blue OOB / Ruleset) and `AarDebriefScreen`.

---

## 4. Phased Implementation Plan

| Phase | Scope |
|---|---|
| **Phase 1** | `PestoRules`, `PestoState`, `CasrepRecord` / `CasrepCatalog` (with Mission Impact), procedural Blue+Red generator, live DC/combat/sensor/magazine hooks, PESTO icons + C1–C4 tokens, Own Ship Console tactical strip (icons + letters), `ShipReadinessWindow`, `FleetReadinessWindow`, OPORD/AAR summary integration, F1 Tuning, `--pesto-selftest` & real lifecycle verification. |
| **Phase 2** | `CasrepManagementWindow` (theater casualty register), automatic underway repair lifecycle, `S`-gated `Awaiting Parts` & T-AKE UNREP / Pier parts replenishment, `P` restoration at friendly Pier/Base, repair prioritization/deferral, and non-intrusive CASREP tactical notifications. |
| **Phase 3** | Underway material failures (tempo/wear/battle shock weighted by `E` and `MOB-E`), `CampaignState` persistence across sorties, evolving Mission Area `T` progression, per-ship Readiness History timeline chart, and restoration/readiness forecasting. |
