# NSM sensor-to-track pairing

Use when changing how the Naval Strike Missile is cued from radar track files, how midcourse datalink updates (or the
fire-and-forget hook) work, or how its passive imaging IR seeker pairs onto ships in the terminal basket.

## The pieces

| File | What it holds |
|---|---|
| `weapons/nsm_settings.tres` (`NsmSettings`) | launch gate (firm/coasting, min quality, max error, reject air), midcourse datalink (`GuidanceMode` hook, range, interval, jam resistance, min quality, network tracks), terminal passive IR seeker & ATR pairing (weather, horizon/land, ATR size matching, mismatch penalty, own-side IFF toggle, lock confirm time, reacquire on loss), plus Tuning readout |
| `weapons/NsmGuidance.cs` | pure rules: `MissileGuidanceMode` (`FireAndForget` / `MidcourseUpdate`), `CanFireOn`, `PredictIntercept`, `CanReceiveUpdate`, `ShipSizeClass`, `SeekerEffectiveRange`, `SeekerCanSeeShip`, `SelectTarget` |
| `weapons/Missile.cs` | `CueFromTrack(track, launcher, mode)`, midcourse datalink update loop, terminal scanning across `Ship.All` with lock confirmation and loss/reacquisition, fly-past-empty-basket straight run until fuel out |
| `weapons/NsmLauncher.cs` | `CanFire(RadarTrack)` and `Fire(Cell, RadarTrack, ...)` (keeps legacy `Fire(Cell, Ship, ...)` for visual/capture tests) |
| `dev/nsm/NsmSelfTest.cs` | headless self-test (`-- --nsm-selftest`) and `.tres` fill (`-- --nsm-fill`) |

## How it works

1. **Launch cueing (`CanFireOn`):** Launching on a `RadarTrack` checks track state (`RequireFirmTrack` /
   `AllowCoastingTrack`), `MinTrackQuality`, `MaxTrackError`, `RejectAirTracks`, and `MaxRange`. The missile's
   `ExpectedTargetPoint` is predicted strictly from `TrackFiles.EstimateNow(track)` and `track.Velocity`, never the
   target ship's true position. `Missile.Target` stays `null` until the terminal seeker locks a ship.
2. **Midcourse datalink & fire-and-forget hook (`MissileGuidanceMode`):**
   - `MidcourseUpdate` (default for NSM): every `DatalinkInterval` seconds before the seeker activates, if the track is
     still held by its side, above `DatalinkMinQuality`, and within `DatalinkRange * Ew.RangeShare(..., EwBand.Datalink, ...)`,
     the missile refreshes `ExpectedTargetPoint` and `ExpectedSize`. `UseNetworkTracks` allows updates from any ship of
     the launching side that updated the track.
   - `FireAndForget`: reusable hook for fire-and-forget missiles; never accepts midcourse updates and flies strictly on
     the launch-time track intercept.
3. **Terminal passive IR seeker pairing (`SelectTarget`):**
   - Switches on within `SeekerOnDistance` of `ExpectedTargetPoint`.
   - Scans every live ship in `Ship.All` (skipping the launching ship and, if `IgnoreOwnSide` is on, friendly ships; off
     by default because passive IR has no radar IFF).
   - Filters by seeker cone (`SeekerConeWidth`), effective IR range (`SeekerRange * Conditions.InfraredShare *
     VisionSettings.InfraredSize`), IR horizon (`VisionRules.Horizon`), and land (`Sight.LandBetween`).
   - Scores visible candidates by horizontal distance to `ExpectedTargetPoint` plus `SizeMismatchPenalty` when
     `SeekerMatchSize` (ATR) is on and the ship's size class disagrees with the cued track's `TrackSize`.
   - Requires the winning ship to stay visible for `LockConfirmTime` before latching `LockedShip` / `Target`.
   - If the basket is empty, the missile flies past `ExpectedTargetPoint` on cruise heading until it locks another ship
     along its path or runs out of fuel at `MaxRange` and ditches.

## Tests

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --nsm-selftest
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --radar-selftest
```

Add new fields with `///` comments including units in brackets, then run `-- --nsm-fill` once to write them into
`weapons/nsm_settings.tres`.
