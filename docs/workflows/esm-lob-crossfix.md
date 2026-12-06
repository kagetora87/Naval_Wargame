# Passive ESM & multi-platform LOB cross-fixing

Use when a platform needs passive RF intercept detection (ESM/RWR), when adding new known emitter signatures to the classification library, when working with bearing-only tracks (`BearingTrackFiles`), or when tuning multi-platform Link 16 LOB triangulation and optional `TrackFiles` promotion.

## The pieces

| File | What it holds |
|---|---|
| `sensors/esm/esm_rules.tres` (`EsmRules`) | master on/off, one-way reference emitter/range (`ReferenceTxPowerKw`, `ReferenceTxGainDb`, `ReferenceEsmGainDb`, `ReferenceRangeKm`), fluctuation dB, classification thresholds (`ClassifyMinDb`, `ClassifyHits`), cross-fix window and `MinIntersectionAngleDeg`, coast/drop timers, and opt-in `EsmFeedsTrackFiles` bridge (`false` by default) |
| `sensors/esm/sets/*.tres` (`EsmSettings`) | receiver suites (`slq32_v6.tres`, `alr67_helo.tres`): antenna gain, losses, scan period, max range, mast height, weather sensitivity, damage system name, and 1-sigma bearing accuracy (`BaseBearingErrorDeg`, `MinBearingErrorDeg`, `MaxBearingErrorDeg`) |
| `sensors/esm/emitters/*.tres` (`EmitterLibrary`) | known emitter signatures mapping `ActiveEmitter.EmitterId` to `EmitterClass` (`MilitarySearch`, `FireControl`, `Navigation`, `Jammer`, `Unknown`) and probable platform class |
| `sensors/esm/EsmModel.cs` | one-way $20\log R$ propagation, one-way weather attenuation, radio horizon & land cutoffs, sector-arc check, and SNR-dependent bearing error |
| `sensors/esm/ShipEsm.cs` | passive receiver node auto-fitted on DDG-51/LCS-2 (or via `Ship.EsmPath`); reads strictly from `EmitterRegistry.Active()` and operates in all EMCON states including `Alpha` |
| `sensors/esm/BearingTrackFiles.cs` | per-side `BearingTrack` store (`LobCut` per observer, `LobSource.Esm / PassiveSonar / Sonobuoy`), Link 16 direct + 1-hop airborne relay connectivity, 2D weighted least-squares cross-fix + 1-sigma covariance error ellipse, coast/drop aging, and opt-in `TrackFiles` bridge |
| `dev/esm/EsmSelfTest.cs` | headless test (`--esm-selftest`) and `.tres` field filler (`--esm-fill`) |

All rules, receiver sets, and emitter signatures appear on the Tuning screen (F1) under **Sensors** with live `IReadout` summaries.

## One-way ESM propagation & bearing accuracy

Signal excess above threshold (dB) on one sweep against an `ActiveEmitter`:

```
  10·log10(P_tx / P_ref) + (G_tx − G_tx_ref) + (G_esm − G_esm_ref)
+ 20·log10(R_ref / R) − L_esm − L_weather
```

- **20·log R advantage:** With `ReferenceRangeKm = 72 km` vs. `RadarRules.ReferenceRange = 40 km`, a reference ESM suite intercepts the reference radar at ~1.8× the radar's own detection range before horizon cutoffs.
- **One-way weather:** `L_weather = −20·log10(s) × WeatherSensitivity` (half of radar's two-way `−40·log10(s)`).
- **Hard cutoffs:** Outside the emitter's radiating sector (`!emitter.RadiatesToward(rxPos)`), beyond `MaxRangeKm`, below radio horizon (`VisionRules.Horizon(..., SightBy.Radar)`), land in between (`Sight.LandBetween`), ship sunk, submarine submerged (`> 19 m`), or ESM damage system knocked out (`DamageSystem.IsUp`).
- **Bearing error (1σ):** `BaseBearingErrorDeg / sqrt(SNR_linear)` clamped to `[MinBearingErrorDeg, MaxBearingErrorDeg]`.

## Multi-platform LOB cross-fixing & TrackFiles bridge

- Each `BearingTrack` is keyed by `(side, targetOwner)` and stores the latest `LobCut` per observer.
- Whenever ≥ 2 observers on the same side hold fresh cuts (`Now − Timestamp <= CrossFixWindowSec`) and are mutually connected via `Link16.CanExchange` (direct or 1-hop airborne relay through an airborne friendly `Helicopter`/`Aircraft` with `Link16.IsUp`), `BearingTrackFiles.SolveCrossFix` runs a two-pass weighted least-squares 2D intersection (weighted by $1 / (r_i \sigma_{\beta,i})^2$) and extracts the 1-sigma covariance ellipse (`FixPosition`, `SemiMajorM`, `SemiMinorM`, `EllipseAngleDeg`).
- Near-parallel geometry (`MaxIntersectionAngleDeg < MinIntersectionAngleDeg`, default `12°`) or rays intersecting behind the observers are rejected so the track stays `BearingOnly`.
- If Link 16 drops on one observer, the track degrades back to `BearingOnly` on the next tick.
- **Opt-in bridge (`EsmRules.EsmFeedsTrackFiles`, default `false`):** When enabled and `SemiMajorM <= PromotionMaxErrorM`, cross-fixed ESM tracks report into `TrackFiles` with `error = SemiMajorM` and tag `"{ShortName} XFIX"`.

## Adding things & tests

- **New ESM suite:** copy `sensors/esm/sets/slq32_v6.tres`, set `DisplayName` / `ShortName` / receiver parameters, and point `Ship.EsmPath` at it.
- **New emitter signature:** copy a file in `sensors/esm/emitters/`, set `EmitterId`, `Class`, and `PlatformClass`.
- **New fields:** add `///` XML doc comments with a unit in brackets, then run `-- --esm-fill` and commit the `.tres` files.
- **Headless verification:**

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --esm-selftest   # exit 1 on failure
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --esm-fill       # write all fields to sensors/esm/*.tres
```
