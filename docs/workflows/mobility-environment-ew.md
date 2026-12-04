# Mobility, environment and electronic warfare rules

Use when a ship class needs handling numbers, when something should react to sea state, weather, light or jamming,
or when changing those rules. Game-level rules, as in other naval strategy games: speeds, times, distances and range
shares the player sees. Plan and Takeru's decisions: the "Game Rules Systems" doc (phase 4).

## The pieces

| File | What it holds |
|---|---|
| `ships/mobility/<class>_mobility.tres` (`MobilitySettings`) | one per ship class: top speed (kn), acceleration and deceleration (kn/s), turn circle (m), rudder time (s), speed lost in a turn, sea-state penalty |
| `ships/mobility/ShipHandling.cs` | the handling rules for one ship, plain C# (no nodes): speed, rudder, rate of turn, heading orders |
| `world/conditions/conditions.tres` (`ConditionsSettings`) | the battle's environment: sea state (from the wind or fixed), weather file, clock, night shares, sea-state effects |
| `world/conditions/weather/*.tres` (`WeatherSettings`) | clear, haze, rain, fog, storm: visibility (km), cloud darkening, radar and infrared range shares |
| `world/conditions/Conditions.cs` | what other systems read (below); `ConditionsClock` autoload runs the clock with game time |
| `weapons/ew/ew_rules.tres` (`EwRules`) | how jamming shrinks a sensor's range, burn-through share |
| `weapons/ew/jammers/*.tres` (`JammerSettings`) | one per jammer type: strength in jam units (1 = reference), reach, bands it works against, ship system it needs |
| `weapons/ew/Jammer.cs` | `Jammer` node (child of a Ship) and `Ew.RangeShare(...)` for sensors |
| `dev/mobility/MobilitySelfTest.cs` | the headless test below |

All of them show on the Tuning screen (F1) with a live "Readout" group: time to top speed, a full-rudder 180 and 360
run through the game's own handling code, top speed and turn circle by sea state; lookout, radar, infrared and gun
spread now and by weather, sea state and hour; jammed ranges of a reference sensor.

## How a ship moves

A ship with `Ship.MobilityPath` set gets a `ShipHandling`. Each frame: speed eases toward `TargetSpeed` at the class's
acceleration or deceleration, capped by top speed x sea-state share x damage share (`Ship.SpeedFactor`, set by the
damage rules; half the propulsion caps top speed at half). The rudder swings to its order over `RudderTime`; rate of
turn = rudder x speed / turn radius, so the circle is the same at any speed and a stopped ship cannot turn. Turning
costs up to `TurnSpeedLoss` of the speed. Orders: `Ship.OrderHeading(deg)` (turns the short way and eases the rudder
off in time: no overshoot) or `Ship.OrderRudder(-1..1)`. Ships without a mobility file move as before.

The ocean test scene's island avoidance still turns ships directly (a scripted helper, outside the rules).

## What other systems read

- `Conditions.SeaState` (0-9), `Conditions.Hour`, `Conditions.Light` (0 night to 1 clear day), `Conditions.Visibility` (m)
- `Conditions.VisualRange(clearDayRange, targetHeight)`: light, wave hiding of low targets, capped by visibility
- `Conditions.RadarShare(targetHeight)`: weather times sea clutter on targets lower than `SeaClutterHeight`
- `Conditions.InfraredShare`, `Conditions.GunSpreadFactor`
- `Ew.RangeShare(sensorPosition, band, resistance, ownShip)`: jamming from every working jammer in reach
- `Conditions.Use(otherFile)` swaps in a scenario's own conditions file.

Sensors (phase 3) and gun spread (phase 1) are meant to multiply their ranges and spread by these; mobility already does.
The sea state follows the same `Wind.Speed` that drives the waves and trees.

## Adding things

- **A ship class:** copy a file in `ships/mobility/`, rename it `<class>_mobility.tres`, set `DisplayName` to
  "<class> · Handling", fill the numbers, and set `Ship.MobilityPath` where the ship is created.
- **A weather:** copy a file in `world/conditions/weather/` and pick it in the environment's `WeatherFile`.
- **A jammer:** copy `weapons/ew/jammers/reference_jammer.tres`, add a `Jammer { SettingsPath = ... }` as a child of
  the ship. Set `SystemName` to a section system name so damage can knock it out.
- **New fields:** `///` comments with a unit in brackets: (kn), (kn/s), (m), (s), (h), (km), (m/s), (x), (0-1). Then
  `-- --mobility-fill` once writes every field into the phase 4 files; commit the `.tres` changes.

## Tests (headless, about 35 s)

```bash
godot --headless --path . -- --mobility-selftest   # 56 checks, prints the readouts; exit code 1 on any failure
godot --headless --path . -- --damage-selftest     # damage rules still pass (test boats now have handling)
godot --headless --path . -- --tuning-selftest     # the Tuning screen still finds and saves every file
```

Part A runs the handling model alone: time to top speed and to stop, speed cap, measured circle equals the setting,
speed in a turn, rudder time, four heading orders (no overshoot, short way round), stopped ship does not turn,
sea-state and damage caps. Part B: sea state from wind (7.5 m/s gives 3, 15 m/s gives 6), light through the day,
clock rate, night and fog lookout, storm radar, sea clutter, wave hiding, gun spread. Part C: jamming rules, then
Jammer nodes on ships (reach, own ship, bands, two jammers, switched off, sunk). Part D: real Ship nodes turn to
ordered headings with game time sped up (x20, never frozen), and slow down when the wind rises to sea state 9.

Readout look check (cloud, about 10 s): `SHOTS=ijk` with the Tuning preview capture in
[tuning-screen.md](tuning-screen.md) (`i_mobility`, `j_environment`, `k_ew`).

## Lessons

- Pick placeholders that change nothing in today's scenes: acceleration equal to the old fixed 0.25 m/s^2, top speeds
  above every speed the test scenes order, sea-state penalties starting above the seas the game uses (wind 7.5 m/s
  is sea state 3). Then the existing look runs behave the same and Takeru moves the numbers.
- Two files with the same `DisplayName` show as two identical rows on the Tuning screen: name per-class files
  "<class> · <part>".
- The Tuning screen shows 32-bit floats through a double: 20.8 read as 20.799999 until `NumberBox.Format` rounded to
  float precision first.
