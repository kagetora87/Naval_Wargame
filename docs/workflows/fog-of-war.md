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
`Shown` rises to 1 over `FadeInTime`. Lost: it stays for `HoldTime`, then falls to 0 over `FadeOutTime`. A ship that
starts out of sight starts hidden. `ShipVision.Sighted` / `ShipVision.Lost` events fire when a ship enters or leaves
the player's vision.

While `Shown` is between 0 and 1 the ship is drawn as one solid shape that turns evenly see-through
(`ShipVision.Fade`):

1. Each solid part (a `MeshInstance3D` whose materials are ordinary opaque ones) gets a child named `FogMask`: the
   same mesh with a shader that draws no colour and only writes depth, at render priority 2 (after the sea). The mask
   copies its part's visibility range and LOD settings, so it is drawn exactly when the part is.
2. The part's materials are swapped for this ship's own blended copies at render priority 3, with alpha = `Shown`.
   They pass the depth test only where they are the nearest surface, so the inside of the hull and the far side
   never show.
3. Parts with their own shaders (crew, hole effects) just turn see-through (`GeometryInstance3D.Transparency`).
   Particle effects fade if their shader declares `instance uniform float shown` (the spray shader does, squared);
   others switch off below half.
4. The wake system multiplies the ship's wake by `Shown` squared (foam saturates). At 0 the ship node is hidden and
   leaves no wake. At 1 every part gets its own materials back and the masks are removed.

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
godot --headless --path . -- --vision-selftest     # 60 checks, about 15 s; exit code 1 on any failure
godot --headless --path . -- --tuning-selftest     # the Tuning screen still finds and saves every file
```

Part A: ranges alone (horizon, sizes, fog, night, sea state 7, jamming share). Part B: real Ship nodes of two sides:
range bands, a ridge in between, a knocked-out radar, a jammer, a sunk observer, shared vision. Part C: fading with
game time sped up (x4, never frozen): starts hidden, fades in, holds, fades out, fades back in mid-way, reveal all,
fog off and on, playing the other side. The test sets its own environment and land (`Sight.LandHeight`), and puts
every rule value back.

Readout look check (cloud, about 10 s): `SHOTS=qr` with the Tuning preview capture in
[tuning-screen.md](tuning-screen.md) (`q_fog`, `r_vision`).

Fade look check in the cloud (about 10 s, no ocean): a real ship model on a flat plane, held at `FADE` of its fade,
from the side, close and far (far LOD):

```bash
FADE=0.5 timeout 120 xvfb-run -a -s "-screen 0 1280x720x24" $GODOT --path . --resolution 1280x720 \
  res://dev/vision/fade_preview.tscn -- --fade-capture <tag>      # captures/<tag>_side.png, _close.png, _far.png
```

Look and frame-rate runs in the real game (PC): `-- --capture-fog <tag>` with `FOG_RUN=look` (and `--fixed-fps 30`):
ten pictures of the second LCS 2 as side 1, seen, fading out at 0.75 / 0.5 / 0.25, hidden, fading in, from 150 m,
60 m and RTS 600 m. `FOG_RUN=fps` prints frame times shown, held mid-fade and hidden. The run cuts vision with the
land hook, so the ships stay under the camera. `FOG_SIDES=1` in a normal run makes the NSM target ship and the TEST
boats side 1 for playing with it by hand.

PC results 2026-12-04 (RTX 4060 laptop): about 7.3 ms shown or hidden, about 8.2 ms while one ship is mid-fade.
Critics (2 Fable passes): meets the bar at RTS height and at 150 m; at 60 m some stacked parts (deck fittings behind
railings, lockers on the side) still read a little more solid for the seconds the fade lasts.

## Lessons

- Keep the question "is it seen" in one static place (`Sight`) and the drawing in a node on the ship; tests can then
  ask the rules directly without waiting for frames, and only the fade checks need game time.
- Fading a whole model, three ways that fail and one that works (PC rounds 1 to 4): instance `Transparency` alone
  shows the hull's insides and far side (blended parts write no depth); alpha-hash copies of the materials look like
  TV static with dark holes; `AlphaDepthPrePass` does nothing for instance transparency. What works is a depth-only
  mask drawn first and blended parts drawn after it.
- A mask is a new instance: it does not inherit its part's visibility range. The far-LOD hull's mask was drawn over
  the near model and whole triangles vanished. Copy the range and LOD settings.
- Keep the mask's depth offset tiny (0.99997): with 0.999 every panel within 15 cm of the plating at 150 m was drawn
  twice and read more solid.
- Parts with a visibility-range fade ignore instance transparency; fade swapped parts through their material alpha.
- Reproduce a look fault in a light scene before another PC round: `fade_preview.tscn` showed the missing triangles
  in 10 s on the cloud's software GPU, and both causes were found there. Three PC rounds had been guesses.
- Overlapping see-through layers (spray puffs, foam) need a steeper curve than the ship, or they stay solid longer.
- A test that needs "between two ranges" must not rely on placeholder numbers leaving a gap (the reference jammer
  halves a 40 km radar to exactly the 20 km lookout range): set the one value the check needs and put it back.
