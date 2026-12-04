# Gun parts and hit rules (phase 1 of the Game Rules Systems plan)

Use when adding a gun, changing how guns hit, or adding a new round, mount or magazine. Guns are put together
from shared part files, and their hits come from spread, range and target size. Missiles are not part of this:
they keep a rolled hit chance in their own settings.

## The rule

- Every gun round really flies. It leaves the barrel with the mount's spread and aiming error, follows the
  projectile's flight (gravity plus one drag factor), and hits if its path meets the target's hull, or passes
  close enough with a proximity fuze. No dice.
- The spread used is `HitRules.SpreadNow(mount)`: the mount's spread and aiming error, times
  `Conditions.GunSpreadFactor` from the environment rules (1 in a calm sea, more per sea state above calm).
- `HitRules.GunChance` gives the same answer as a number, for the Tuning readouts and later for AI. It is
  checked against flown rounds by the self-test, so keep the two in step when either changes.
- Under the damage rules (a ship with a hull class) a hit's effect belongs to the rules. The guns' older boat
  counters (`BurstsToDisableBoat`, `BoatDamagePerHit`) only decide boats with no hull class. `BoatDisabled` is
  raised for a ruled boat when it is foundering or sunk (`DamageSystem.Finished`), and the gun stops firing at it.

## Parts

| Part | Class | Folder | Holds |
|---|---|---|---|
| Round | `ProjectileSettings` | `weapons/parts/projectiles/` | muzzle velocity, mass, calibre, shape factor (drag is worked out), self-destruct time, spent speed, warhead file |
| Mount | `MountSettings` | `weapons/parts/mounts/` | rate of fire, spread, aiming error, aim tolerance, train and elevation rates, rest bearing, arcs (or arcs from the model's rig) |
| Magazine | `MagazineSettings` (+ `Magazine` state) | `weapons/parts/magazines/` | ready rounds, refill time, reserve (0 = unlimited) |
| Target size | `TargetSizeSettings` | `weapons/parts/targets/` | length, beam, height of the reference targets in the readout tables only |
| Hit rules | `HitRules` | `weapons/parts/hit_rules.tres` | readout ranges; the chance formula |

A gun's own settings file (`NavalGunSettings`, `MachineGunSettings`) picks its three parts by path under the
"Parts" group and keeps only what is the gun's own: burst size, range limits, fuze, older boat counters, effects.

## Adding a gun, or a new part

1. New part: copy a `.tres` in the part's folder, give it a `DisplayName` that starts with the kind
   ("Round · ", "Mount · ", "Magazine · ", "Target size · ") so parts sit together in the Tuning list, and fill
   the numbers. To move an old drag factor over, `ProjectileSettings.FormFactorFor(k)` gives the shape factor.
2. New gun: give its settings class three `[Export(PropertyHint.File, "*.tres")]` path fields with defaults in
   the part folders, and read them through `PartFiles.Load<T>(path)` every time a number is used (one live copy
   per file, shared with the Tuning screen). Never copy part numbers into the gun's settings.
3. In the gun's code use `projectile.Step` for flight, `HitRules.SpreadNow(mount)` for the spread, a `Magazine`
   for the rounds, and check `DamageSystem.Governs(target)` before touching any counter of its own.
4. Make the settings class an `IReadout` and return `HitRules.GunTable(...)` so the Tuning page shows the chance
   per round and per burst against the reference targets.

## Tuning screen

Any text field with a `*.tres` file hint shows as a picker of the settings files in the same folder as its code
default, with an Open button that jumps to the picked file's page. Units `(kg)` and `(mm)` are recognised.

## Checks

```bash
dotnet build
$GODOT --headless --path . -- --parts-selftest   # 42 checks, about 40 s in the cloud
$GODOT --headless --path . -- --parts-fill       # after adding fields: writes every field into the .tres files
```

The self-test covers: parts give the two guns' earlier numbers; range table and firing solution; magazine;
1,500 flown rounds per case against the chance table (six cases); sea state widening the spread, in the rule
and as measured from the real gun's rounds; older counters off under the rules and still on without them; the
machine gun with a gunner at the grips. Also run `--tuning-selftest`, `--damage-selftest` and
`--mobility-selftest`, which share the files. Tuning look captures: `SHOTS=lmnop` in the capture run of
[tuning-screen.md](tuning-screen.md).

## Lessons

- The outline a falling round can strike is not width x (height + depth x sin fall): for a hull seen at an
  angle that counts the deck far too large (78% in the table against 56% flown for a warship at 8 km). The deck
  adds its area, length x beam x sin fall, spread over the width shown. Check any chance formula against flown
  rounds before trusting it.
- Measure spread from the real gun by the angle between each round's launch direction and the firing solution;
  the root mean square of that angle is the spread times the square root of 2.
