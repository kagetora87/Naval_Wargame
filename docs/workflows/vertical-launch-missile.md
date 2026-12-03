# Vertical-launch light missile (hatch module)

Use for any small missile fired straight up out of a cell module (first used for the "Light Missile", a
Hellfire-class round from the LCS 2's 24-cell module). It builds on [missile-effects.md](missile-effects.md)
(textures, particle system, capture runs) and [impact-holes.md](impact-holes.md) (what a hit leaves behind).
Spec: `docs/specs/light_missile_design_spec.md`.

## Files

| Path | What |
|---|---|
| `tools/blender/light_missile/build_light_missile.py` | bpy script: body with radome, wings and fins, three detail levels, numpy textures, glTF export; `render_check.py` for look renders |
| `weapons/LightMissile.cs` | flight: tube, vertical climb, elliptical tip-over, short level run, dive, midcourse, terminal; hit test against the real hull |
| `weapons/LightMissileLauncher.cs` | cells, hatch doors, launch effects, salvo, hit roll, events `Launched` / `Hit` / `Missed` |
| `weapons/LightMissileSettings.cs`, `weapons/light_missile_settings.tres` | every tuning number, edited in the inspector |
| `weapons/Explosion.cs` | `Explosion.At(..., size)`: one explosion for every warhead, scaled (1 = heavy missile) |
| `scenes/OceanTest.LightMissile.cs` | F6 / F7 test keys and the `--capture-lm` runs |
| `test/TestBoat.cs`, `assets/test/`, `tools/blender/test_boat/` | TEST targets only (orange boats), never part of the final game |

## Steps

1. **Spec** by a Fable 5.2 subagent from the ask and public references. Flight and effect timings are rarely
   published: mark them as estimates and expose them as settings.
2. **Model**: `python3 tools/blender/light_missile/build_light_missile.py`, then `render_check.py <prefix>`.
   Set the new texture `.import` files to BC7 (`compress/mode=2`, `compress/high_quality=true`) and re-import.
3. **Settings resource**: put tuning numbers in a `[GlobalClass]` Resource with `[Export]` fields and a `.tres`
   beside it, so they can be edited in the inspector although the launcher is created in code. Ship neutral
   placeholders (hit chance 1, salvo 1); balance numbers are Takeru's.
4. **Model naming**: cells `X_Cell_NN` (empties at the mouths, +Y = firing axis), rounds `X_Round_NN`, doors
   `X_Door_*`. The launcher works on any model with these names.
5. **Flight check, headless** (no GPU needed, ~1 minute):
   `LM_RUN=path NSM_NOLAND=1 godot --headless --path . --fixed-fps 30 -- --capture-lm <tag>` logs three flights
   (boat at 2.2 km, ship at 5.5 km, boat at 1.3 km) to `captures/<tag>_pathN.csv`. Plot altitude against
   downrange and the flight path angle against time; look for kinks.
6. **Look captures** (`--fixed-fps 30`; cloud adds `NSM_NOLAND=1`): `LM_RUN=launch` (cell close-ups, deck cloud,
   side view of the arc, RTS views), `cells` (module after three shots, doors closing), `boat`, `ship`, `miss`
   (impact sets). `SHOTS=abc` limits a run.
7. **Critics, PC pictures, FPS** (`LM_RUN=fps`: 8-missile salvo and its impacts) as in missile-effects.md.

## Lessons

- A vertical launch has no defined heading: orient the body from the flight direction and a fixed "right"
  vector taken from the target bearing, not `Basis.LookingAt(dir, Up)`, which flips when dir is vertical.
- Steer the tip-over by height, not by time: the path angle is the tangent of an ellipse from the tip-over
  height to the apex, so the apex and the arc shape stay put when speed or burn time are changed in the settings.
- The ship's own speed must bleed off the missile gradually after tube exit (0.8 s time constant); dropping it at
  once makes the round slide aft over the deck in close-ups.
- Test hits against the real hull (`HullProbe.Ray` over each step's segment) once the missile is near: a 9 m boat
  is far smaller than any bounding ellipse. A rolled hit that slips past (a wave lifts the boat) is still scored
  at the closest point; a rolled miss is aimed at the sea beside the target's outline.
- When a model keeps all its rounds in one mesh, the launcher can split them out at start-up by triangle position
  (same vertex arrays, separate index lists, so materials and AO survive). Prefer real `X_Round_NN` nodes at the
  next model rebuild.
- Soot decals on a hatch module must sit below the door plane, or they show on top of the doors once closed.
- One scalable explosion beats a copy per warhead: sizes and speeds scale linearly, counts by size^0.8,
  lifetimes by a gentler mix.
