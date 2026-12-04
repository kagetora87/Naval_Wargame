# Radar detection and track files

Use when a ship class needs radars or a radar echo, when a new kind of object should show on radar, when something
should depend on what a side's radars hold, or when changing the detection rules. Game-level rules, kept apart from
every weapon on Takeru's ask (2026-12-04): nothing here aims, cues or fires anything, and no weapon reads a track.

## The pieces

| File | What it holds |
|---|---|
| `sensors/radar/radar_rules.tres` (`RadarRules`) | on/off; the reference radar (power, gain, target cross-section, range at the threshold); chance per scan (fluctuation); track rules (confirm, coast, drop); quality; classification; optional fog-of-war link |
| `sensors/radar/sets/<name>.tres` (`RadarSettings`) | one per radar model: power, antenna gain, losses, scan period, display range, blind zone, beam height limit, weather sensitivity, clutter rejection and Doppler speed, jam resistance, bearing and range error |
| `sensors/radar/classes/<class>_radar.tres` (`RadarFit`) | one per ship class: up to three radar sets with antenna height and the ship system each needs, and the class's echo file |
| `sensors/radar/echoes/<name>.tres` (`RadarEchoSettings`) | one per kind of contact: cross-section from the beam and bow-on, height, echo growth time, and `AttachTo` (node class name) for things that are not ships |
| `sensors/radar/RadarModel.cs` | the return-strength rule, detection range, measuring error |
| `sensors/radar/RadarEcho.cs` | node that makes its parent a contact; `Hook` gives echoes to new nodes whose class matches an echo file |
| `sensors/radar/ShipRadar.cs` | node added by `Ship` when its radar fit has radars: scans and reports detections |
| `sensors/radar/TrackFiles.cs` | track files per side (`RadarTrack`): open, firm, coast, drop, quality, filtered position and velocity, classification; events `Opened`, `Firmed`, `Dropped` |
| `Ship.RadarPath` | the class's radar fit file |
| `dev/radar/RadarSelfTest.cs` | the headless test below |

All of it shows on the Tuning screen (F1) with live readouts: chance table, every set's 50% range against every echo
right now, each class's radars and who sees it, and the live track files of every side.

## How a return is worked out

Return above the detection threshold, in dB, for one radar and one contact on one scan:

```
  10·log(power / reference power) + 2·(antenna gain − reference gain) − radar losses
+ 10·log(cross-section at this aspect / reference cross-section)
+ 40·log(reference range / range)
− weather − sea clutter − jamming
```

- Reference: the reference radar sees the reference target at exactly 0 dB at the reference range.
- Aspect: the cross-section blends from the bow-on share to the full beam figure with the sine of the angle off the bow.
- Weather: the weather file's radar range share `s` is a loss of −40·log s dB, times the set's weather sensitivity, so
  this agrees with the fog of war's own radar range.
- Sea clutter: only on contacts lower than the environment's sea-clutter height, from its loss per rough sea state
  (same conversion); a set's clutter rejection removes that share of it for contacts faster than its Doppler speed.
- Jamming: `Ew.RangeShare` for the search-radar band and the set's resistance, converted the same way (burn-through holds).
- Cut off entirely (no roll): inside the blind zone, beyond the display range, above the beam, below the radar horizon
  (`VisionRules.Horizon`, radar factor), land in between (`Sight.LandBetween`), the radar's ship system knocked out,
  the ship sunk.
- Chance per scan: a logistic curve, 50% at 0 dB, 90% at +fluctuation, 10% at −fluctuation.
- Measuring error of a detection: bearing error x range and range error at the threshold, divided by the square root of
  the signal-to-noise ratio (a tenth at +20 dB).

## Track files

- One list per side; one track per contact (association by the contact itself: game level, no wrong pairings). Every
  radar of the side feeds it. Own-side ships are left out (perfect IFF); contacts of no side (missiles, chaff) are
  reported by every side, including the side that fired them.
- New track: tentative. Firm after `ConfirmHits` detections inside `ConfirmWindow`. Tentative tracks drop after
  `TentativeDropAfter` without a detection; firm ones coast after `CoastAfter` (dead reckoning, error grows by
  `CoastErrorGrowth`, quality falls by `QualityDecay`) and drop after `DropAfter`.
- Quality: each detection is worth 0.1 at 0 dB to 1 at `QualityFullAt`; the track's quality follows with
  `QualitySmoothing`. Position and velocity come from an alpha-beta filter (`PositionSmoothing`), never the true values.
- Classification at `ClassifyQuality`: air if above `AirAboveHeight` or faster than `AirAboveSpeed`, else surface;
  small / medium / large by cross-section.
- Fog of war link (`FogUsesTracks`, off by default): firm tracks of at least `FogMinQuality` show enemy ships, in place
  of the fog's own radar range; lookouts and infrared stay as they were.

## Adding things

- **A ship class:** copy a file in `sensors/radar/classes/`, set `DisplayName` "<class> · Radar", `ClassName`, the
  echo file and up to three radar sets with height and system (a system name from the class's hull sections, so damage
  can blind it); set `Ship.RadarPath` where the ship is made. A class with no radars still needs an echo to be seen.
- **A radar model:** copy a file in `sensors/radar/sets/`.
- **Any other contact:** add an echo file with `AttachTo` = the node's C# class name (as `Missile`, `LightMissile`,
  `Interceptor`, `ChaffCloud` today). No code in that object; the first `ShipRadar` hooks the scene tree. Code that
  makes its own contacts can call `RadarEcho.Attach(node, settings)`.
- **Something that depends on tracks:** `TrackFiles.Of(side)`, `Find(side, ship)`, `Holds(side, ship, minQuality)`,
  `EstimateNow(track)`, and the events.
- **New fields:** `///` comments with a unit in brackets, then `-- --radar-fill` once and commit the `.tres` changes.

## Tests

```bash
godot --headless --path . -- --radar-selftest     # exit code 1 on any failure
godot --headless --path . -- --tuning-selftest    # the Tuning screen still finds and saves every file
godot --headless --path . -- --vision-selftest    # fog of war unchanged with the link off
```

Part A: the rule alone (reference point, fourth-power law, power, gain, losses, cross-section, aspect, horizon, beam
limit, fog and weather sensitivity, sea clutter and Doppler, chance curve, measuring error). Part B: real ships of two
sides with game time sped up x8 (never frozen): firm track at 10 km, events, quality and error near and far,
classification, both sides' files, own side left out, coasting and dropping, land, knocked-out radars and a sunk
ship, shared files, jamming, estimated speed of a moving ship, a flying contact, a removed contact, a chaff cloud that
gets its echo by itself. Part C: the fog-of-war link on and off. The test seeds the random numbers, sets its own
environment and puts every rule value back.

Readout look check (cloud, about 10 s): the Tuning preview capture in [tuning-screen.md](tuning-screen.md).
