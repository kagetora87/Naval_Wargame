# Dark Ocean Slice — Master Design Spec & Prompt Plan

**Target Persona:** Tactical Action Officer (TAO) / Composite Warfare Commander (CWC)  
**Scope:** Passive ESM + LOB cross-fixing, proactive EMCON, deep acoustic oceanography (sea-state noise, ducts, CZs, towed-array stabilization), bearing-only TMA + sonobuoy fields, neutral shipping/AIS clutter + ROE/PID ladder, and NTDS/CIC visualization.  
**Architecture Standard:** Every simulation phase follows the established repo pattern (`docs/workflows/radar-track-files.md`, `docs/workflows/mobility-environment-ew.md`, `docs/workflows/tuning-screen.md`): pure C# rules + `.tres` settings with `[unit]` doc comments + F1 Tuning `IReadout` + `--<sys>-fill` + headless `Part A / Part B / Part C` selftests + backward-compatible defaults.

---

## 0. Current Baseline (Already Implemented — Do Not Re-Implement)

Inspected directly in the workspace so each phase extends existing systems cleanly:

| Area | Already Built | Gaps Addressed by Dark Ocean |
|---|---|---|
| **Sonar** | `SonarModel.cs`, `SonarRules.cs`, `SonarSensor.cs`: spherical→cylindrical spreading, Thorp absorption, `ThermoclineDepthMeters` + `LayerLossDb`, hydrostatic `CavitationSpeedKnots`, `BafflesHalfAngleDeg`/`BafflesLossDb`, `HasTowedArray`, active ping `CounterDetected`. | Static `AmbientNoiseDb` (not coupled to `Conditions.SeaState` or shipping); no surface duct or convergence zones (CZs); towed array works instantaneously during turns; `SonarSensor.ScanOnce` leaks true range into `TrackFiles` instead of bearing-only passive tracks; no sonobuoys. |
| **EMCON** | `UnitDoctrine.cs` (`ArhEmconPolicy`: `None`, `SilenceSearchRadars`, `FullRadarSilence`) reactive to incoming ARH missiles; checked in `ShipRadar.Working(m)`. | No proactive/standing EMCON states (`Alpha/Bravo/Charlie/Delta`); no radar blinking or sector blanking; EMCON doesn't govern active sonar, jammers, Link-16, or helicopter radar; no unified emitter registry for ESM to query. |
| **Link-16 & Tracks** | `Link16.cs` (`CanExchange` with `RelayRangeKm` + `RespectRadioHorizon`), `TrackFiles.cs` (`TrackDisposition`, 4-bit `TrackQuality`, `ActiveSensorCount`, `VisuallySighted`, `R2Holder`, `TqOffset`, `Contributors`). | No bearing-only (LOB) track structure or 2D error ellipse; no multi-platform LOB triangulation; no multi-hop airborne relay for cross-fixing. |
| **Aircraft** | `Helicopter.cs` (MH-60R with `RadarEnabled`, `FlirEnabled`, `DippingSonarDeployed`, `Link16Enabled`), `P8Launcher.cs` / `Aircraft.cs`. | No deployable `DIFAR` / `DICASS` sonobuoy patterns or VHF buoy-to-aircraft relay. |
| **Doctrine & UI** | `ShipDoctrineController`, `NtdsOverlay.cs`, `OwnShipConsole.cs`, `ContactCard.cs`, `DoctrineWindow.cs`, `AircraftControlWindow.cs`, `ScreenCommanderWindow.cs`, `MassOrdersPanel.cs`. | No neutral merchant/AIS clutter; no ROE (`Hold/Tight/Free`) or multi-source Positive ID (PID) fire-clearance matrix; no LOB rays, error ellipses, EMCON selector, or SVP/cavitation readout on HUD. |

---

## 1. Cross-Phase Architectural Contracts (Locked Decisions)

Locking these decisions up front prevents drift across the 6 implementation prompts:

1. **Separate `BearingTrackFiles` (Don't Mutate `RadarTrack` Core Math):**
   - Active radar/active sonar continue reporting full 3D positions into `TrackFiles`.
   - Bearing-only detections (Passive ESM, Passive Sonar when `PassiveSonarBearingOnly = true`, DIFAR sonobuoys) report into a new `BearingTrackFiles` (`sensors/esm/BearingTrackFiles.cs`).
   - Once triangulated (Phase 2) or TMA-solved (Phase 4) with `SemiMajorAxisM <= PromotionMaxErrorM`, an opt-in bridge (`FeedTrackFiles`, default `false` until Phase 6 / scenario opt-in) can promote/update a `RadarTrack` in `TrackFiles` so weapons and NTDS consume it cleanly without breaking existing radar selftests.
2. **Unified `EmitterRegistry`:**
   - Phase 1 introduces `sensors/emcon/EmitterRegistry.cs` so any active radiator (`ShipRadar`, `Helicopter` APS-153, `Aircraft` radar, `Jammer`, active `Missile` seeker, `Link16` datalink) registers an `ActiveEmitter` snapshot (world position, antenna height, band, EIRP/power, gain, emitter library ID, side, owner `Node3D`, sector arc).
   - Phase 2 ESM reads *only* `EmitterRegistry`—never crawling scene trees or coupling directly to weapon/aircraft classes.
3. **Neutral Side Convention:**
   - `Side = 0` (Player/Blue), `Side = 1` (OpFor/Red), `Side = 2` (`VisionRules.NeutralSide` = Neutral/White shipping & air).
   - Existing code checks `e.Side == Ship.Side` for friendly filtering; Phase 5 explicitly handles `NeutralSide` so neutral ships appear on radar/sonar/visual as `TrackDisposition.Unknown` until positively identified via AIS/visual/ESM.
4. **Backward-Compatibility Gate:**
   - Every new rule that changes existing sensor/weapon behavior (`PassiveSonarBearingOnly`, `EsmFeedsTrackFiles`, `RoeEnforced`) defaults to **`false`** in `.tres` until explicitly enabled in scenarios or tests.
   - All existing headless selftests (`--radar-selftest`, `--vision-selftest`, `--mobility-selftest`, `--damage-selftest`, `--tuning-selftest`) must exit `0` after every single phase.
5. **Repo Standards (Apply to Every Phase):**
   - Quit only via `GameQuit.Request(GetTree())`.
   - Every exported settings field has a `///` XML doc comment with units in brackets: `(dB)`, `(km)`, `(m)`, `(kn)`, `(s)`, `(deg)`, `(0-1)`.
   - Per-class `.tres` files use `DisplayName = "<class> · <part>"`.
   - Every phase ships a headless `--<sys>-fill`, `--<sys>-selftest` (Part A pure math, Part B live sped-up nodes, Part C opt-in integration), F1 Tuning `IReadout`, and `docs/workflows/<name>.md` linked in `docs/workflows/README.md`.

---

## 2. Phase Dependency Map

```
Phase 1: Standing EMCON & EmitterRegistry
   │
   ├──► Phase 2: Passive ESM & Multi-Platform LOB Cross-Fixing
   │       │
   │       ├─────────────────────────────┐
   ▼       ▼                             ▼
Phase 3: Deep Acoustic Oceanography ──► Phase 4: Bearing-Only TMA & Sonobuoys
                                         │
                                         ▼
                                 Phase 5: Neutral Shipping, AIS & ROE / PID Matrix
                                         │
                                         ▼
                                 Phase 6: TAO CIC / NTDS Overlay & Controls
```

*(Note: Phase 2 and Phase 3 are independent once Phase 1 is merged, so they can be executed in either order or in parallel.)*

---

## 3. Ready-to-Run Phase Prompts

Copy-paste each prompt block directly into a fresh session (or run them sequentially). Each prompt is self-contained and anchored to the repo's exact files and tests.

---

### Prompt 1 — Phase 1: Standing EMCON, Radar Blinking & Unified Emitter Registry

```markdown
Implement Phase 1 of the Dark Ocean slice: Standing EMCON states, radar blinking/sector blanking, and a unified `EmitterRegistry` (`sensors/emcon/`).

Follow the exact architecture and conventions of `docs/workflows/radar-track-files.md`, `docs/workflows/mobility-environment-ew.md`, and `docs/workflows/tuning-screen.md`.

### Scope & Non-Goals
- Build `sensors/emcon/EmconRules.cs` (`res://sensors/emcon/emcon_rules.tres`), `sensors/emcon/EmconController.cs`, `sensors/emcon/EmitterRegistry.cs`, F1 Tuning `IReadout`, CLI `--emcon-fill`, and `dev/emcon/EmconSelfTest.cs` (`--emcon-selftest`).
- Wire `EmconController` into `ShipRadar.Working(...)`, `SonarSensor` (`ActiveEnabled`), `Jammer` (`Active`), `Helicopter` (`RadarEnabled`), and `Link16.StatusOf(...)`.
- Do NOT implement Passive ESM, LOB tracks, UI panels, or AI EMCON logic in this phase.

### Locked Design & Rules Contract
1. **Standing EMCON States (`EmconState` enum):**
   - `Delta` (Unrestricted — default for backward compatibility): all fitted radars, active sonar, jammers, and Link-16 allowed.
   - `Charlie` (Intermittent / Controlled): search radars operate on a configurable blink cycle (`BlinkOnSeconds` / `BlinkOffSeconds`, plus optional `SectorBlankCenterDeg` & `SectorBlankHalfWidthDeg`); active sonar off; jammers off unless reactive doctrine overrides; Link-16 allowed.
   - `Bravo` (Passive + Comms): all radars, active sonar, and jammers silenced; Link-16 and passive sensors (sonar, future ESM) allowed.
   - `Alpha` (Full Electronic Silence): all radars, active sonar, jammers, AND Link-16 silenced; passive sensors only.
2. **Priority with Reactive ARH EMCON (`ShipDoctrineController`):**
   - Effective restriction is the stricter of `EmconController.State` and `ShipDoctrineController.ActiveEmconState`. Never weaken a player-ordered `Alpha`/`Bravo` state when an ARH threat clears.
3. **Sector Blanking:**
   - When `SectorBlankHalfWidthDeg > 0`, `ShipRadar.Scan` skips contacts whose bearing from `Ship` falls inside `[SectorBlankCenterDeg - half, SectorBlankCenterDeg + half]` (wrapped 0..360).
4. **Unified `EmitterRegistry`:**
   - Static registry of `ActiveEmitter` structs (`Node3D Owner`, `int Side`, `Vector3 Position`, `float AntennaHeightM`, `EmitterBand Band` [SearchRadar, FireControlRadar, Jammer, ActiveSeeker, Datalink], `float PowerKw`, `float GainDb`, `string EmitterId`, `float SectorCenterDeg`, `float SectorHalfWidthDeg`).
   - Updated/queried cleanly without per-frame allocations (e.g. snapshot list rebuilt once per frame or on-demand with frame-stamp caching) from `ShipRadar.All`, `Helicopter.All`, `Jammer.All`, and active `Missile` seekers.
   - Silenced or damaged emitters MUST NOT appear in `EmitterRegistry.Active()`.

### Verification Gate
1. Run `--emcon-fill` and commit generated `.tres`.
2. `dev/emcon/EmconSelfTest.cs` (`--emcon-selftest`, exit 1 on failure):
   - **Part A (Rules):** State permissions matrix (`Alpha/Bravo/Charlie/Delta`), blink duty-cycle on/off timing, sector-blanking angle wraparound (e.g., 355° ± 15°), priority merge with `ArhEmconPolicy`.
   - **Part B (Live Ships, x8 time):** DDG-51 switches `Delta → Bravo → Alpha → Charlie`: verify `EmitterRegistry.Active()` drops radars/jammers/Link-16 in the exact expected states, verify `ShipRadar.ScansOf` pauses in `Bravo/Alpha` and blinks in `Charlie`, verify sector-blanked contact is not detected while unblanked contact is detected.
3. Regression: `--radar-selftest`, `--vision-selftest`, `--mobility-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/emcon-emitters.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 2 — Phase 2: Passive ESM & Multi-Platform LOB Cross-Fixing

```markdown
Implement Phase 2 of the Dark Ocean slice: Passive ESM detection, emitter classification, and multi-platform Line-of-Bearing (LOB) cross-fixing (`sensors/esm/`).

Follow the exact architecture and conventions of `docs/workflows/radar-track-files.md` and `docs/workflows/emcon-emitters.md`.

### Scope & Non-Goals
- Build `sensors/esm/EsmRules.cs` (`res://sensors/esm/esm_rules.tres`), `sensors/esm/EsmSettings.cs` (`sensors/esm/sets/*.tres`, e.g., `slq32_v6.tres`, `alr67_helo.tres`), `sensors/esm/EmitterLibrary.cs` (`sensors/esm/emitters/*.tres`), `sensors/esm/EsmModel.cs`, `sensors/esm/ShipEsm.cs`, `sensors/esm/BearingTrackFiles.cs`, F1 Tuning `IReadout`, CLI `--esm-fill`, and `dev/esm/EsmSelfTest.cs` (`--esm-selftest`).
- Do NOT modify `NtdsOverlay`, weapon cueing, or AI behavior in this phase.
- Keep `EsmFeedsTrackFiles = false` by default so existing radar tests remain untouched.

### Locked Design & Physics Contract
1. **One-Way ESM Propagation (`EsmModel.Compute`):**
   - Return above threshold (dB):
     $$10\log_{10}(P_{\text{tx}} / P_{\text{ref}}) + G_{\text{tx}} + (G_{\text{esm}} - G_{\text{esm,ref}}) + 20\log_{10}(R_{\text{ref}} / R) - L_{\text{esm}} - L_{\text{weather}}$$
   - Weather loss scales one-way ($-20\log_{10} s \cdot \text{WeatherSensitivity}$, half of radar's two-way $-40\log_{10} s$).
   - Hard cutoffs: beyond `MaxRangeKm`, below radio horizon `VisionRules.Horizon(esmHeight, emitterHeight, SightBy.Radar)`, land blocked via `Sight.LandBetween`, ESM ship system knocked out (`DamageSystem.IsUp`), ship sunk, or emitter absent from `EmitterRegistry.Active()`.
   - Detection chance per scan: logistic curve matching `RadarRules.Chance(db)` (50% at 0 dB).
   - Bearing error (deg): `BaseBearingErrorDeg / sqrt(SNR_linear)` clamped to `[MinBearingErrorDeg, MaxBearingErrorDeg]`.
2. **Emitter Classification:**
   - At `SignalExcessDb >= ClassifyMinDb` (or after `ClassifyHits` intercepts), match `ActiveEmitter.EmitterId` against `EmitterLibrary` to attach emitter class (`MilitarySearch`, `FireControl`, `Navigation`, `Jammer`, `Unknown`) and probable platform class.
3. **`BearingTrackFiles` & Multi-Platform Cross-Fixing:**
   - Stores per-side `BearingTrack` objects keyed by `(side, targetOwnerNode)`.
   - Each `BearingTrack` holds recent `LobCut` entries (`Node3D Observer`, `Vector3 Origin`, `float BearingDeg`, `float BearingErrorDeg`, `double Timestamp`, `LobSource Source` [Esm, PassiveSonar, Sonobuoy]).
   - **Cross-Fix Solver:** Whenever ≥ 2 observers on the same side hold fresh cuts (`Now - Timestamp <= CrossFixWindowSec`) AND are mutually connected via `Link16.CanExchange` (direct or 1-hop airborne relay via an airborne `Helicopter`/`Aircraft` with `Link16.IsUp`), compute weighted least-squares 2D intersection + 1-sigma covariance error ellipse (`FixPosition`, `SemiMajorM`, `SemiMinorM`, `EllipseAngleDeg`).
   - Reject degenerate/near-parallel geometry where maximum intersection angle `< MinIntersectionAngleDeg` (default 12°): track stays `BearingOnly`.
   - Coasting & dropping mirror `TrackFiles` (`CoastAfter`, `DropAfter`).
   - Optional bridge: when `EsmRules.EsmFeedsTrackFiles` is true and a `BearingTrack` has a valid cross-fix with `SemiMajorM <= PromotionMaxErrorM`, report into `TrackFiles` with `error = SemiMajorM` and tag `"{esmShortName} XFIX"`.

### Verification Gate
1. Run `--esm-fill` and commit `.tres` files.
2. `dev/esm/EsmSelfTest.cs` (`--esm-selftest`, exit 1 on failure):
   - **Part A (Pure Math):** $20\log R$ scaling (ESM detects reference radar at ~1.6–2.0× radar detection range), horizon cutoff, land blocking, bearing error tightening with SNR, 2-cut 90° cross-fix accuracy, acute-angle (<12°) rejection, 3-cut weighted ellipse shrinkage.
   - **Part B (Live Ships, x8 time):** Two Blue DDGs (Link-16 up) intercept a radiating Red DDG beyond Blue's own radar range → verify single-ship LOB first, then cross-fix convergence with both ships; switch Red DDG to `EmconState.Alpha` → verify ESM track coasts and drops; switch Blue DDG #2 Link-16 off → verify cross-fix degrades back to single-ship LOB; place island between → verify occlusion.
   - **Part C (Optional Bridge):** Toggle `EsmFeedsTrackFiles = true` and verify cross-fixed ESM track appears in `TrackFiles`.
3. Regression: `--emcon-selftest`, `--radar-selftest`, `--vision-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/esm-lob-crossfix.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 3 — Phase 3: Deep Acoustic Oceanography & Passive Bearing-Only Hook

```markdown
Implement Phase 3 of the Dark Ocean slice: Deep Acoustic Oceanography upgrades to `sensors/sonar/` (sea-state ambient noise, surface ducting, convergence zones, towed-array turn stabilization, and opt-in passive bearing-only output).

Follow the exact architecture and conventions of `docs/workflows/mobility-environment-ew.md` and `docs/workflows/radar-track-files.md`.

### Scope & Non-Goals
- Extend `sensors/sonar/SonarRules.cs`, `sensors/sonar/SonarModel.cs`, `sensors/sonar/SonarSensor.cs`, add F1 Tuning `IReadout` for sonar propagation, CLI `--sonar-fill`, and `dev/sonar/SonarSelfTest.cs` (`--sonar-selftest`).
- Do NOT implement TMA solvers, sonobuoys, or UI changes in this phase.
- Keep `PassiveSonarBearingOnly = false` by default so existing sonar-to-TrackFiles behavior is preserved until Phase 4/scenarios opt in.

### Locked Design & Physics Contract
1. **Dynamic Ambient Noise (Wenz Curve Approximation):**
   - `EffectiveAmbientNoiseDb = AmbientNoiseDb + Conditions.SeaState * SeaStateNoiseDbPerStep + ShippingNoiseDb`.
   - `ShippingNoiseDb` adds an acoustic floor penalty from nearby loud surface vessels (`Ship.All`, excluding self) within `ShippingNoiseRadiusKm` (summed incoherently in power domain: $10\log_{10}(\sum 10^{L_i/10})$).
2. **Surface Ducting & Convergence Zones (CZs):**
   - **Surface Duct:** When both listener and target are shallower than `ThermoclineDepthMeters` AND `Conditions.SeaState <= MaxDuctSeaState` (default 4), apply a ducting gain bonus (`SurfaceDuctGainDb`, ramping in beyond `SpreadingTransitionMeters`).
   - **Convergence Zones (Deep Water):** When water depth exceeds `CzMinWaterDepthMeters` (default 3500 m; if terrain/bathymetry is unavailable, treat open ocean far from islands as deep water), add periodic annular focus gain rings centered at $k \cdot \text{CzRangeKm}$ ($k = 1, 2, 3$, default 55 km) with Gaussian width `CzHalfWidthKm` (default 3.5 km) and peak gain `CzGainDb` (default 14 dB).
3. **Towed-Array Turn Stabilization:**
   - Track per-`SonarSensor` towed-array alignment quality `TowedArrayStability01` (0..1).
   - While `|yawRateDegPerSec| > TowedArrayTurnThresholdDegPerSec` (default 0.6°/s) or `speedKn > TowedArrayMaxSpeedKn` (default 18 kn), stability decays toward 0; once steady, it recovers linearly over `TowedArraySettleSeconds` (default 90 s).
   - Effective towed-array DI bonus = `sonar.TowedArrayBonusDb * TowedArrayStability01`; stern baffles suppression scales with stability.
4. **Opt-In Passive Bearing-Only Output:**
   - When `SonarRules.PassiveSonarBearingOnly == true` and a detection is passive-only (`!res.ActiveHit`), `SonarSensor.ScanOnce` does NOT call `TrackFiles.Report(...)` with the target's true position; instead it reports a `LobCut` (`LobSource.PassiveSonar`) into `BearingTrackFiles` using `res.BearingErrorDeg`. Active hits (`res.ActiveHit`) still report range+bearing to `TrackFiles`.

### Verification Gate
1. Run `--sonar-fill` and commit `.tres`.
2. `dev/sonar/SonarSelfTest.cs` (`--sonar-selftest`, exit 1 on failure):
   - **Part A (Pure Math):** Thermocline cross-layer loss, sea-state ambient noise increase (SS 0 vs SS 6), surface duct bonus above layer vs no duct below layer or in SS 7, CZ annular gain at 1×CZ vs dead zone at 0.5×CZ, towed-array stability drop during a turn and recovery after `TowedArraySettleSeconds`.
   - **Part B (Live Ships/Submarine, x10 time):** DDG + Virginia SSN above/below thermocline, cavitation speed crossing, towed array degrading during a 90° turn and recovering on steady leg.
   - **Part C (Passive Bearing-Only Toggle):** With `PassiveSonarBearingOnly = true`, verify passive contact creates a `BearingTrack` LOB without leaking range into `TrackFiles`, while switching `ActiveEnabled = true` immediately creates a firm range track in `TrackFiles` AND triggers `CounterDetected` on the target.
3. Regression: `--emcon-selftest`, `--esm-selftest`, `--radar-selftest`, `--mobility-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/sonar-oceanography.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 4 — Phase 4: Bearing-Only TMA Solver & Sonobuoy Fields

```markdown
Implement Phase 4 of the Dark Ocean slice: Bearing-Only Target Motion Analysis (TMA) and deployable DIFAR/DICASS sonobuoys for MH-60R and P-8 (`sensors/tma/` and `sensors/sonar/Sonobuoy.cs`).

Follow the exact architecture and conventions of `docs/workflows/esm-lob-crossfix.md` and `docs/workflows/sonar-oceanography.md`.

### Scope & Non-Goals
- Build `sensors/tma/TmaRules.cs` (`res://sensors/tma/tma_rules.tres`), `sensors/tma/TmaSolver.cs`, `sensors/sonar/SonobuoySettings.cs` (`difar.tres`, `dicass.tres`), `sensors/sonar/Sonobuoy.cs`, and drop APIs on `Helicopter` (MH-60R) and `Aircraft`/`P8Launcher` (P-8).
- Add F1 Tuning `IReadout`, CLI `--tma-fill`, and `dev/tma/TmaSelfTest.cs` (`--tma-selftest`).
- Do NOT implement UI windows/buttons or NTDS drawing yet (Phase 6).

### Locked Design & Physics Contract
1. **Bearing-Only TMA (`TmaSolver.cs`):**
   - Operates on a single-observer time series of `LobCut`s in `BearingTrack` (passive sonar or single-ship ESM) assuming constant-velocity target motion $(x_0, z_0, v_x, v_z)$.
   - **Observability Gate (Real Submarine Warfare Physics):** Before own-ship changes course by at least `MinLegCourseChangeDeg` (default 25°) and holds the second leg for `MinSecondLegSeconds` (default 30 s), range is mathematically unobservable—report `TmaState.BearingOnly` (bearing + bearing-rate $\dot{\beta}$ only, range uncertainty infinite).
   - Once own-ship completes a maneuver leg, run damped Gauss-Newton least-squares over the buffered bearing history (`MaxHistoryPoints = 60`) to estimate `(Position, Velocity, SemiMajorM, SemiMinorM, EllipseAngleDeg, SolutionQuality01)`.
   - Transitions `BearingOnly → RoughSolution → FireControlSolution` as `SemiMajorM` drops below configurable thresholds; resets/degrades cleanly if residuals spike (indicating the target itself maneuvered!).
   - Optional bridge: when `TmaRules.TmaFeedsTrackFiles == true` and `SolutionQuality01 >= PromoteQuality`, publish into `TrackFiles` with `error = SemiMajorM` and tag `"TMA"`.
2. **Sonobuoys (`Sonobuoy.cs`):**
   - Deployable `Node3D` on the sea surface with selectable hydrophone depth (`ShallowDepthM` above thermocline vs `DeepDepthM` below thermocline), battery lifetime (`LifeSeconds`), and VHF radio relay range (`VhfRelayRangeKm`) to any friendly airborne `Helicopter`/`Aircraft` with `Link16.IsUp`.
   - `DIFAR` (passive directional): runs `SonarModel.Evaluate` (passive only, zero self-noise, no baffles) and reports `LobCut` (`LobSource.Sonobuoy`) into `BearingTrackFiles`—so 2+ DIFAR buoys automatically cross-fix via Phase 2's triangulator!
   - `DICASS` (active pinging): runs `SonarModel.Evaluate` (active enabled) and reports range+bearing directly into `TrackFiles` (and sets `ActivePinging = true` so the target sub can counter-detect the buoy).
   - Pattern drop helper (`SonobuoyPattern`: `Single`, `BarrierLine(count, spacingM, bearingDeg)`, `Box4(sizeM)`) callable on `Helicopter` (finite loadout, e.g., 25 buoys) and `Aircraft` P-8 (e.g., 60 buoys).

### Verification Gate
1. Run `--tma-fill` and commit `.tres`.
2. `dev/tma/TmaSelfTest.cs` (`--tma-selftest`, exit 1 on failure):
   - **Part A (Pure Math):** Verify constant-course own-ship stays `BearingOnly` (no range collapse); verify 40° own-ship leg maneuver converges within 10% range error on a steady 8-kn target; verify target 90° zig spikes residual and degrades solution quality.
   - **Part B (Live Sub + Helo, x10 time):** Blue SSN tracks Red SSN passively on leg 1 (`BearingOnly`), executes a 45° course change to leg 2 → converges to `FireControlSolution`; MH-60R drops a 3-buoy DIFAR barrier below thermocline → detects deep Red SSN and cross-fixes its position in `BearingTrackFiles` when helo is within VHF range, and stops updating when helo flies out of VHF range or buoys expire.
3. Regression: `--sonar-selftest`, `--esm-selftest`, `--emcon-selftest`, `--radar-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/tma-sonobuoys.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 5 — Phase 5: Neutral Shipping Clutter, AIS & ROE / Positive ID (PID) Matrix

```markdown
Implement Phase 5 of the Dark Ocean slice: Neutral merchant/fishing vessel clutter, AIS transponders (including dark/spoofing), and a multi-source ROE / Positive ID (PID) fire-clearance matrix (`ships/ais/` and `weapons/doctrine/RoeRules.cs`).

Follow the exact architecture and conventions of `docs/workflows/fog-of-war.md` and `docs/workflows/nsm-sensor-pairing.md`.

### Scope & Non-Goals
- Build `ships/ais/AisTransponder.cs`, `ships/ais/AisSettings.cs`, `weapons/doctrine/RoeRules.cs` (`res://weapons/doctrine/roe_rules.tres`), `weapons/doctrine/PidLedger.cs`, F1 Tuning `IReadout`, CLI `--roe-fill`, and `dev/roe/RoeSelfTest.cs` (`--roe-selftest`).
- Add `NeutralSide = 2` support cleanly in `VisionRules` / `ShipRadar` / `SonarSensor` / `TrackFiles` so neutral ships are detected as `TrackDisposition.Unknown` (never auto-marked Hostile).
- Wire an opt-in ROE check (`RoeRules.Enforced`, default `false`) into offensive launch gates (`NsmLauncher`, `TorpedoLauncher`, `Sm6VlsLauncher` surface mode) so existing weapon tests stay 100% unchanged when `Enforced = false`.
- Do NOT build UI panels yet (Phase 6).

### Locked Design & Rules Contract
1. **AIS Transponders (`AisTransponder.cs`):**
   - Attached to neutral merchant/fishing ships (and optionally enemy ships).
   - Modes: `Normal` (broadcasts true MMSI, vessel type `Merchant`/`Fishing`/`Tanker`, position, heading, speed within VHF horizon), `Dark` (no broadcast), `Spoofing` (enemy warship broadcasts a fake merchant MMSI/profile).
   - Receiving a valid AIS broadcast on a matching `RadarTrack` adds `PidSource.AisCivilian` evidence; if the track's observed radar/acoustic speed exceeds `MaxCivilianSpeedKn` (default 22 kn) or ESM detects a military radar on the same track, flag `PidSource.AisMismatch`!
2. **PID Evidence Ledger (`PidLedger.cs`):**
   - Per `(side, RadarTrack)` tracks independent evidence flags:
     - Hostile indicators: `EsmMilitaryEmitter`, `VisualOrFlirHostile`, `AcousticWarshipSignature`, `AisMismatch`, `HostileAct` (fired weapon or locked fire-control radar on friendly).
     - Neutral indicators: `AisCivilian`, `VisualOrFlirNeutral`, `NavRadarOnly`.
   - Auto-updates recommended disposition (`Unknown`, `Suspect`, `Hostile`, `Neutral`) while respecting explicit TAO manual overrides.
3. **ROE States (`RoeState` enum):**
   - `WeaponsHold`: no offensive fire; self-defense only against `HostileAct` incoming weapons.
   - `WeaponsTight`: offensive fire permitted ONLY on tracks classified `Hostile` with at least `TightMinHostileSources` (default 2 independent sources, OR `HostileAct`, OR explicit TAO `ForceAuthorize` override). Never engage `Neutral` or unverified `Unknown`.
   - `WeaponsFree`: fire permitted on any non-friendly, non-`Neutral` track.
   - Expose `RoeEvaluator.CanEngage(Ship shooter, RadarTrack track, out string reason)` returning human-readable CIC denial reasons (e.g., `"ROE TIGHT: NEED 2 PID SOURCES (1/2)"`, `"ROE BLOCKED: NEUTRAL VESSEL"`).

### Verification Gate
1. Run `--roe-fill` and commit `.tres`.
2. `dev/roe/RoeSelfTest.cs` (`--roe-selftest`, exit 1 on failure):
   - **Part A (Pure Rules):** `WeaponsHold / Tight / Free` truth table, 1-source vs 2-source PID clearance, `HostileAct` immediate clearance, `AisMismatch` detection on a 28-kn spoofing warship, manual TAO override.
   - **Part B (Live Ships, x8 time):** Neutral merchant (Side 2, AIS Normal) + Red DDG running AIS Spoof + Blue DDG under `WeaponsTight` with `RoeRules.Enforced = true`: verify Blue DDG is blocked from firing on merchant and initially blocked on spoofing Red DDG; when Red DDG turns on military search radar (ESM) + exceeds 22 kn (`AisMismatch`), verify PID clears to `Hostile` and `CanEngage` flips to `true`.
3. Regression: `--tma-selftest`, `--sonar-selftest`, `--esm-selftest`, `--emcon-selftest`, `--radar-selftest`, `--vision-selftest`, `--tuning-selftest` all exit 0.
4. Write `docs/workflows/ais-roe-pid.md` and index it in `docs/workflows/README.md`.
```

---

### Prompt 6 — Phase 6: TAO CIC / NTDS Overlay & Tactical Controls

```markdown
Implement Phase 6 of the Dark Ocean slice: TAO CIC visualization and controls across `ui/tactical/` for EMCON, Passive ESM/Sonar LOBs, Cross-Fix & TMA error ellipses, SVP/cavitation status, sonobuoy drops, and ROE/PID badges.

Follow the exact visual language of `ui/tactical/TacticalStyle.cs` and `ui/tactical/NtdsOverlay.cs`.

### Scope & Non-Goals
- Update `NtdsOverlay.cs`, `OwnShipConsole.cs`, `ContactCard.cs`, `AircraftControlWindow.cs`, `DoctrineWindow.cs`, and `MassOrdersPanel.cs` / `ScreenCommanderWindow.cs`.
- Do NOT change any physics/rules math from Phases 1–5; this phase is strictly presentation, selection, and player order wiring.

### Locked UI/UX Contract
1. **`NtdsOverlay.cs`:**
   - Draw active `BearingTrackFiles` LOB rays from observer outward (dashed amber for ESM, dashed cyan-teal for Passive Sonar / DIFAR) with subtle angular error fan ticks.
   - Draw 1-sigma **Uncertainty Ellipses** (`SemiMajorM`, `SemiMinorM`, `EllipseAngleDeg`) around triangulated cross-fixes and TMA solutions; solid border when `FireControlSolution`, dashed when `RoughSolution`.
   - Draw friendly deployed **Sonobuoys** (small circle + `D` for DIFAR / `A` for DICASS + remaining battery ring).
   - Draw AIS-confirmed Neutral ships with distinct NTDS Neutral square symbology and subtle `AIS` tag.
2. **`OwnShipConsole.cs` & `MassOrdersPanel.cs`:**
   - Compact 4-button **EMCON bar** (`ALPHA` / `BRAVO` / `CHARLIE` / `DELTA`) + `BLINK` indicator for selected ship (and fleet-wide EMCON order in `MassOrdersPanel` / `ScreenCommanderWindow`).
   - Compact **Acoustic Strip** (for subs & ASW surface ships): current depth vs `ThermoclineDepthMeters` (`ABOVE LAYER` / `BELOW LAYER`), cavitation speed margin (`14 / 19 kn`), and towed-array stability bar.
3. **`ContactCard.cs` & `DoctrineWindow.cs`:**
   - Display **PID Evidence Chips** (`[RADAR] [ESM] [VIS] [ACOUSTIC] [AIS] [AIS!]`) and ROE clearance status (`CLEARED` / `BLOCKED: NEED 2 PID`).
   - Add side/unit **ROE Selector** (`HOLD` / `TIGHT` / `FREE`) in `DoctrineWindow` and a `FORCE PID OVERRIDE` button on `ContactCard`.
4. **`AircraftControlWindow.cs`:**
   - Add **Sonobuoy Drop** controls for MH-60R and P-8: `DIFAR` / `DICASS` toggle, `SHALLOW` / `DEEP` (above/below layer) toggle, `SINGLE / BARRIER (3) / BOX (4)` pattern button, and remaining buoy counter.

### Verification Gate
1. Build cleanly (`dotnet build`) with zero warnings in `ui/tactical/`.
2. Run a headless/capture look check (`godot --path . --resolution 1920x1080 -- --capture dark_ocean_ui`) verifying LOB rays, error ellipses, EMCON bar, and PID chips render cleanly without overlapping existing HUD panels.
3. Regression: all existing selftests (`--emcon-selftest`, `--esm-selftest`, `--sonar-selftest`, `--tma-selftest`, `--roe-selftest`, `--radar-selftest`, `--tuning-selftest`) exit 0.
4. Update `docs/workflows/README.md` if a UI workflow note is added.
```

---

## 4. Recommended Execution Cadence

- **One prompt = one commit/checkpoint.** Never start Phase $N+1$ until Phase $N$'s selftest and the full regression suite exit `0`.
- **Keep `docs/specs/dark_ocean_plan.md` open as the contract:** if you tweak a decision mid-stream (e.g., changing `MinIntersectionAngleDeg` or deciding to make `RoeRules.Enforced = true` by default in a new scenario), update Section 1 before running the next prompt.
- **After Phase 6**, build a dedicated **"Dark Ocean" Tactical Scenario** (e.g., 2 Blue DDGs + 1 Virginia SSN + 1 MH-60R + 6 neutral AIS merchants vs. a Red SAG + 1 Red SSN running EMCON & AIS spoofing in Sea State 4 with a 80 m thermocline) to playtest the entire loop end-to-end.
