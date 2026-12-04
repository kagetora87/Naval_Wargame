# Crew figures and crew-served guns

Use for little people on ships (deck crew, gunners) and any weapon a figure mans. First built for the LCS 2:
nine crew and two bow machine guns (spec `docs/specs/crew_mg_design_spec.md`).

## Files

| Path | What |
|---|---|
| `tools/blender/crew/texgen.py` | 512 atlas: coverall twill, lifejacket panels/straps/tape, helmet, boots, 8 face/skin tiles (row v 384..448, hands in each tile's bottom 16 rows) |
| `tools/blender/crew/build_crew.py` | one skinned mesh (rigid weights per part), bones Root/Pelvis/Spine/Head/UpperArm/Forearm/Leg, exports `assets/crew/crew.gltf` |
| `tools/blender/mg/build_mg.py` | generic pintle machine gun with its own textures: `MG` -> `MG_Train` -> `MG_Elev` -> `MG_Muzzle`, `MG_Gunner` spot |
| `tools/blender/*/render_check.py` | Cycles CPU check renders (face lineup, gun from two sides) |
| `tools/fx/splatgen.py` | 2 wall (with drips) and 2 deck splat decals |
| `crew/CrewFigure.cs` | one figure: procedural poses (idle, walk, gun, duck, flail, float, down) and states (deck, thrown, floating, down) |
| `crew/ShipCrew.cs` | a ship's crew: stations, gunners, blast reactions, ducking for the main gun, re-manning |
| `crew/CrewFx.cs` | splash, red mist, splat decal (nearest bulkhead within 4 m, else the deck; dries darker) |
| `weapons/Blasts.cs` | every detonation announces itself (`Explosion.At`, 57 mm bursts and impacts); anything can react |
| `weapons/mg/` | `MachineGun`, `MachineGunSettings` (+ `.tres`), `MgFx` (flash card, sparks, splash, tracer streaks in one mesh) |
| `scenes/OceanTest.Crew.cs` | keys F12 / Shift+F12, `CREW_RUN=look|fire|blast|splat|path|fps` with `-- --capture-crew <tag>` |

## Steps

1. Spec by a Fable 5.2 designer (forms, atlas, face variants, bones and poses, gun forms and pivots, placement, reactions).
2. `python3 tools/blender/crew/texgen.py`, `python3 tools/blender/crew/build_crew.py`, `python3 tools/blender/mg/build_mg.py`,
   `python3 tools/fx/splatgen.py` (needs `pip install bpy`). Check renders, then import and set the PNGs to BC7
   (`compress/mode=2`, `high_quality=true`, mipmaps; `normal_map=1` on normal maps).
3. Headless numbers: `CREW_RUN=path godot --headless -- --capture-crew p` prints figure positions, a burst at a boat
   700 m abeam (hits, disabled), a test blast (who is thrown, who is lost) and re-manning.
4. Cloud pictures fit the 2-minute limit at 960x540 for about 1 s of game time (look, splat, fire a-b). Blast shots
   after T+1.5 s and the dried splat need the PC.
5. PC pictures and FPS, critics, as in missile-effects.md.

## How the pieces fit

- Poses: each bone gets a rotation R in the figure's own axes relative to its parent; the bone's local pose is
  `parent_rest_global^-1 * R * rest_global`, so chains compose and no bone-roll bookkeeping is needed.
- Face variety: one shader with `instance uniform face_index` shifts the face-and-hands tile; one material for all figures.
- Figures are children of the ship model so they heave and roll with it; a thrown figure becomes top level.
- `HullProbe` ignores nodes named `Crew*` and `MG_Mount*`, so crew and guns never count as plating. `ShipCrew.Deck`
  rays against plating and fixed fittings (bridge-wing decks are fittings) to stand figures on.
- Blast distances scale with the blast size (1 = heavy missile): `SplatRadius` and `KnockRadius` x size, cut by
  `ShelteredFactor` when structure stands between. The 57 mm `BlastSize` is 0.15 (about a 0.4 kg fill).

## Lessons

- A closed lofted head needs its UV seam at the back on duplicated vertices; a wrap that jumps from u 64 to 0 inside
  one quad paints the whole face, mirrored, on the back of the head.
- Give the face tile only the front half of the head; the back half takes the tile's edge columns (hair, neck skin).
- Track a moving ship for close stills: it moves 3 m in the 8 frames a `Shot` waits.
- Tracers are one in five: time a tracer still from a round count, or it shows empty sky.
