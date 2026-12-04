# Fog of war (sides, who sees whom, fading)

Use when a ship class needs vision numbers, when something should depend on whether the player sees a ship, or when
changing the fog of war itself. Game-level rules, as in other strategy games: the player always sees the terrain and
their own ships; ships of other sides are drawn only while one of the player's ships sees them, and fade in and out.
Plan and Takeru's decisions: the "Game Rules Systems" doc (phase 3, detection). This is the visibility half of that
phase; nothing here chooses targets or fires anything.

## The pieces

| File | What it holds |
|---|---|
| `ships/vision/vision_rules.tres` (`VisionRules`) | on/off, the player's side, reveal all, check interval, fade-in / hold / fade-out times, horizon factors, land blocking |
| `ships/vision/classes/<class>_vision.tres` (`VisionSettings`) | one per ship class: lookout, radar and infrared range (km) and height (m), radar jam resistance, the ship systems the radar and camera need, and how easily the class is seen (height, visual / radar / infrared size) |
| `ships/vision/Sight.cs` | the rules: range of each way of seeing, best way, `Sees(observer, target)`, `SideSees(side, target)`, land in between |
| `ships/vision/ShipVision.cs` | node added by `Ship` when `Ship.VisionPath` is set: checks whether the player's side sees the ship and fades it |
| `Ship.Side`, `Ship.VisionPath`, `Ship.Shown` | side (0 = the player by default), the class's vision file, and how much of the ship is drawn (0-1) |
| `dev/vision/VisionSelfTest.cs` | the headless test below |

All of it shows on the Tuning screen (F1) under Ships, with live readouts: horizon table, who sees whom at what range
right now, and per class "this class sees / is seen by" for the three ways, with "h" where the horizon cuts a range.

## How a range is worked out

For each way of seeing (lookouts, radar, infrared): observer's range x the target's size for that way x the
environment's share, never beyond the horizon, and not through land.

- Lookouts: `Conditions.VisualRange` (light, waves hiding low targets, capped by the weather's visibility).
- Radar: `Conditions.RadarShare` (weather, sea clutter on low targets) x `Ew.RangeShare` (jamming, search-radar band,
  the class's jam resistance; the observer's own jammers do not count).
- Infrared: `Conditions.InfraredShare` (weather, night).
- Horizon: 3.57 km x (sqrt of observer height + sqrt of target height) x the factor for eyes or radar.
- Land: points every `LandCheckSpacing` along the straight line from the sensor's height to the target's top, against
  the terrain height (`TerrainWorld.HeightAt` of the observer's `Ship.Islands`).
- A radar or camera whose ship system is knocked out (damage rules) sees nothing; a sunk ship sees nothing.
- Vision is shared by a side: one ship seeing is enough.

## How a ship fades

Every `CheckInterval` (game time) each ship that is not the player's asks `Sight.SideSees(PlayerSide, ...)`. Seen:
`Shown` rises to 1 over `FadeInTime`. Lost: it stays for `HoldTime`, then falls to 0 over `FadeOutTime`. `ShipVision`
writes `1 - Shown` to the `Transparency` of every drawn part under the ship (models, effects, crew), hides the ship
node at 0, and the wake system skips ships with `Shown` below 0.5. A ship that starts out of sight starts hidden.
`ShipVision.Sighted` / `ShipVision.Lost` events fire when a ship enters or leaves the player's vision.

Ships without a vision file are always drawn and give no vision (behaviour as before). Every ship in today's scenes is
side 0, so nothing changes until a scene sets sides.

## Adding things

- **A ship class:** copy a file in `ships/vision/classes/`, rename it `<class>_vision.tres`, set `DisplayName` to
  "<class> · Vision" and `ClassName`, fill the numbers, set `Ship.VisionPath` and `Ship.Side` where the ship is made.
  `RadarSystem` / `InfraredSystem` take a system name from the class's hull sections so damage can blind it.
- **Something that depends on being seen:** `ShipVision.For(ship)?.SeenNow`, or `Sight.SideSees(side, vision, out from)`
  for any side (an AI side can ask the same question).
- **New fields:** `///` comments with a unit in brackets, then `-- --vision-fill` once and commit the `.tres` changes.

## Tests

```bash
godot --headless --path . -- --vision-selftest     # 58 checks, about 15 s; exit code 1 on any failure
godot --headless --path . -- --tuning-selftest     # the Tuning screen still finds and saves every file
```

Part A: ranges alone (horizon, sizes, fog, night, sea state 7, jamming share). Part B: real Ship nodes of two sides:
range bands, a ridge in between, a knocked-out radar, a jammer, a sunk observer, shared vision. Part C: fading with
game time sped up (x4, never frozen): starts hidden, fades in, holds, fades out, fades back in mid-way, reveal all,
fog off and on, playing the other side. The test sets its own environment and land (`Sight.LandHeight`), and puts
every rule value back.

Readout look check (cloud, about 10 s): `SHOTS=qr` with the Tuning preview capture in
[tuning-screen.md](tuning-screen.md) (`q_fog`, `r_vision`).

Look check in the real game (PC, not done yet): `FOG_SIDES=1` makes the NSM target ship and the TEST boats side 1.
With the placeholder ranges they are always in sight; shorten the LCS 2's ranges on the Tuning screen (or turn
`RevealAll` on and off) to watch them fade.

## Lessons

- Keep the question "is it seen" in one static place (`Sight`) and the drawing in a node on the ship; tests can then
  ask the rules directly without waiting for frames, and only the fade checks need game time.
- `GeometryInstance3D.Transparency` fades any part whatever its material, so effects and crew added later follow
  without their shaders knowing; the ship is walked again every frame only while it is mid-fade.
- A test that needs "between two ranges" must not rely on placeholder numbers leaving a gap (the reference jammer
  halves a 40 km radar to exactly the 20 km lookout range): set the one value the check needs and put it back.
