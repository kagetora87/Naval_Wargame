# Damage rules (hit points, sections, flooding, sinking)

Use when a new weapon, warhead, ship class or anything that can be hit should take part in the game's damage rules,
or when changing the rules themselves. The rules are game-level, as in other naval strategy games: explosion units,
hit points, armour classes, rates and times. They are not engineering models of real hardware. Plan and Takeru's
decisions: the "Game Rules Systems" doc (phase 2).

## The pieces

| File | What it holds |
|---|---|
| `weapons/damage/damage_rules.tres` (`DamageRules`) | the shared rules: radii and damage per explosion unit, armour multipliers per damage type, knock-out odds, fire, flooding, sinking |
| `weapons/warheads/*.tres` (`WarheadSettings`) | one per warhead or round: explosion units, blast/fragment shares, fire factor, kinetic hit points |
| `ships/hulls/<class>/<class>_hull.tres` (`HullClassSettings`) | one per ship class: section file list, propulsion systems, reserve buoyancy, hull height, damage-control crew, pumps |
| `ships/hulls/<class>/<class>_<n>_<name>.tres` (`HullSectionSettings`) | one per section: position along the hull (0 stem to 1 stern), hit points, armour class, flood capacity, systems inside |
| `ships/hulls/HullState.cs` | the rules running for one ship, plain C# (no nodes), so readouts and tests run the game's own code |
| `ships/hulls/ShipDamage.cs` | puts a ship under the rules; world points to sections; settle, trim, slow down, sink, stop radars |
| `ships/hulls/DamageSystem.cs` | listens to `Blasts.Report`, takes `Kinetic(...)` strikes, answers `IsUp(ship, system)` |
| `dev/damage/DamageSelfTest.cs` | the headless test below |

All numbers show on the Tuning screen (F1). Files that implement `IReadout` (rules, warheads, hull classes) show a
"Readout" group at the top of their page with worked-out numbers (radii, damage per armour class, hits to destroy a
section and to sink), refreshed after every edit.

## How a hit works

1. Every detonation already calls `Blasts.Report(world, at, size, ship, warhead)`. `ship` = the ship hit directly
   (null for air or sea bursts). `warhead` = the weapon's warhead file (null = a plain warhead of `size` units).
2. `DamageSystem` hands the burst to every ship with a hull class in reach. A direct hit bursts inside the section at
   that point (times `InternalBurstFactor`, plus the round's kinetic hit points). Other sections, and other ships, take
   blast and fragment damage falling off in a straight line to the radius, times their armour multiplier.
3. Each damaged section rolls a knock-out for each working system inside it: base chance plus a share of the section's
   hit points the hit took. A section at 0 HP is destroyed: every system in it is down for good and it floods.
4. A hit below `BreachHeight` opens a breach: flood rate = damage x `FloodRatePerHp`. Water fills the section and
   spills into neighbours once it is full. The ship founders at its reserve buoyancy (or when every section is full),
   then goes under over `SinkTime`. Before that it settles and trims toward the flooded end and loses speed.
5. Fires start by chance inside the fire radius, grow, burn their section, spread to neighbours above half intensity,
   and burn out after `FireMaxDuration`.
6. Damage-control teams each take one job a second: worst fire, then worst breach, then knocked-out systems in
   surviving sections. Pumps remove water while afloat.

Rounds with no explosive (machine guns) call `DamageSystem.Kinetic(ship, point, warhead)`.

## Adding things

- **A weapon:** give its settings a `WarheadFile` string (`[Export(PropertyHint.File, "*.tres")]`) and a
  `Warhead => WarheadSettings.Load(WarheadFile)` property, pass `Settings.Warhead` to `Blasts.Report` (or
  `Explosion.At(..., warhead: w)`), and check `DamageSystem.IsUp(Ship, <system name>)` before firing. Keep the weapon's
  visual explosion size separate; it does not change the damage.
- **A warhead:** copy a file in `weapons/warheads/`, rename, set the numbers (placeholders until Takeru fills them).
- **A ship class:** make `ships/hulls/<class>/`, one section file per section (`From`/`To` along the hull, systems by
  name; model part names such as `SeaGiraffe` or `Mk110` let the model and the weapons react) and a `<class>_hull.tres`
  listing them. Set `Ship.HullClassPath` where the ship is created. Ships without one take visual damage only.
- **New fields:** add them with `///` comments with a unit in brackets: (m), (s), (HP), (HP/s), (t), (t/s), (x),
  (0-1). Then run `-- --damage-fill` once to write every field into the damage files, and commit the `.tres` changes.

## Tests (headless, about 30 s)

```bash
godot --headless --path . -- --damage-selftest     # 41 checks, prints the readouts; exit code 1 on any failure
godot --headless --path . -- --tuning-selftest     # the Tuning screen still finds and saves every file
```

Part A runs the rules alone (seeded): radii, armour, destruction, knock-out rate against the rule (2,000 trials),
breach only below the waterline, pumps winning against a small hole, two waterline NSM hits sinking a warship,
trim direction, propulsion loss, fire start/burn/put out, unfought fire spreading, system repair, kinetic rounds.
Part B puts real Ship nodes in a scene and sends the events the weapons send; game time runs sped up (x30, never
frozen) until the warship sinks; a knocked-out 57 mm gun refuses orders. Part C fires the real 57 mm gun and light
missile launcher from an LCS 2 at test boats with the small-boat hull class.

Readout look check (cloud, about 10 s): `SHOTS=fgh` with the Tuning preview capture in
[tuning-screen.md](tuning-screen.md) (`f_rules`, `g_hull`, `h_warhead`).

## Switches

- `DamageRules.Enabled` (Tuning screen) turns the rules off: visual damage only.
- `DAMAGE_RULES=0` turns them off for one run (nothing saved); the hole review run (`NSM_RUN=hole`) does this itself,
  because it fires several heavy hits at one target.
- `DAMAGE_BOATS=1` gives TEST boats the small-boat hull class (off by default so the weapon look runs keep their boats).
  The gun's and machine gun's own boat counters (`BurstsToDisableBoat`, `BoatDamagePerHit`) still run alongside;
  phase 1 (parts and guns) moves them over.

## Lessons

- Keep the rules in a node-free class (`HullState`): the Tuning readouts simulate "hits to sink" with the same code
  in a few milliseconds, and the tests need no scene for most checks.
- A hull class finds its section files relative to its own path, so a `Duplicate()` of it has no sections; change a
  loaded one and put the value back instead.
- `GD.Load<T>` on a file of another script class throws an invalid cast: load with `ResourceLoader.Load(path) as T`
  when scanning folders (a section file once ended in `_hull.tres`).
