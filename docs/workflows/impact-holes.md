# Impact holes: real hull openings, scorch, smoke and fire spread

Use for any weapon that should leave lasting damage on a ship: anti-ship missiles, light missiles (Hellfire),
gunfire, and fire patches. First used for NSM hits on the LCS 2. Spec: `docs/specs/impact_hole_design_spec.md`
(written by a Fable 5.2 designer from `docs/reference/holes/`).

## How a hole works

The hull mesh is never edited. The opening is made in the transparent pass with the stencil buffer
(`weapons/damage/HoleShaders.cs`, render priorities in brackets):

1. **Scorch (-40)**: a sheet projected onto the real hull around the hole (grid of ray hits), blended, with the
   soot / blistered / yellowed zones and the upward streak computed in the shader from the ragged outline
   (`outline_tex`, r/R per angle). It grows while the fire burns.
2. **Cut A (-30)**: the outline as a fan, 0.12 m proud of the plating (so it also cuts louvres and fittings),
   depth-tested against the hull: writes the hole's stencil ref where the hole is visible.
3. **Cut B (-29)**: the same fan, only where the ref is set: writes depth = far (reverse Z: `DEPTH = 0.0`).
   It needs `depth_test_inverted`; with `depth_test_disabled` Vulkan writes no depth at all.
4. **Cavity (-28)**: a burnt compartment model behind the opening (`assets/effects/holes/cavity.gltf`), drawn
   only where the ref is set, depth-tested, so its parts occlude each other normally. Every variant is an
   open-front room larger than any opening, so every view ray through the hole lands on burnt structure.
5. **Lip (-27)**: torn petals generated per hole (`ImpactHole.LipMesh`), drawn after the cavity so petals bent
   into the hull show inside the opening.

Stencil refs are literals in shader code, so each ref (1..120, cycling) has its own cached shader.

## Files

| Path | What |
|---|---|
| `weapons/damage/HullProbe.cs` | ray tests against a ship's structural meshes (cached `TriangleMesh`), entry point of a weapon |
| `weapons/damage/ImpactHole.cs` | `HoleSpec` presets (HeavyMissile, LightMissile, Gun, ForWarhead), outline, meshes, steel glow curve, aluminium slump/runs/beads, growth |
| `weapons/damage/HoleShaders.cs` | scorch, cut A/B, cavity, lip shaders |
| `weapons/damage/HoleDamage.cs` | `HoleDamage.Apply(ship, entry, dir, spec)`: hole + vent breach + fire + spread in one call |
| `weapons/damage/FireSpread.cs` | secondary fire patches (15 s blistering lead-in, then flames; aluminium slumps open) |
| `weapons/Explosion.cs` | `Explosion.At(world, at, dir, ship, holeSpec)` finds the entry and calls `HoleDamage.Apply`; `ShipFire` emits from the opening when given a hole |
| `tools/fx/holegen.py` | tileable textures: burnt compartment (albedo, normal, ORM + glow mask), blister normals, soot grain, crumpled plate |
| `tools/blender/holes/build_cavity.py` | the four cavity variants (Heavy 1/2, Light 1/2), built for R = 1 |
| `scenes/OceanTest.Holes.cs` | `NSM_RUN=hole` review run |

`Ship.Metal` (Steel / Aluminium) picks the edge behaviour; the LCS 2 is aluminium.

## Steps

1. `python3 tools/fx/holegen.py` (~20 s) and `python3 tools/blender/holes/build_cavity.py` (needs `pip install bpy`).
   Set the new PNG `.import` files to BC7 (`compress/mode=2`, `high_quality=true`, mipmaps on), then import.
2. Probe where hits land on a new ship model: `NSM_RUN=hole HOLE_PROBE=1 godot --headless ... -- --capture-nsm p`
   prints the surface, height and normal along the hull side.
3. Review run (cloud, ~15-25 min at software rendering; PC ~1 min):
   `NSM_RUN=hole NSM_NOLAND=1 HOLE_FW=-30 HOLE_H=6.5 godot --path . --resolution 1920x1080 --fixed-fps 30 -- --capture-nsm <tag>`.
   Shots a-k: I+0.4 300 m, I+4 close from both quarters (parallax), I+12 300 m and 45 m, I+30 close low/high,
   I+70 at 120 m / 45 m / 800 m / top. `SHOTS=bce` limits the run (it stops after the last wanted shot).
   `HOLE_METAL=steel` makes the target steel; `HOLE_SIZES=1` adds a light-missile hole and a 57 mm cluster.
4. Critics: up to 2 Fable 5.2 passes on the in-game images against the spec.

## Lessons

- Godot's front faces are clockwise seen from outside. A generated sheet wound counter-clockwise in the tangent
  plane is culled: the first round showed no scorch and no cut at all.
- Camera helper: `YawTo(v)` puts the camera on the +v side of the focus, so to look at a face with normal n use `YawTo(n)`.
- Soft particles fade near surfaces: smoke and flames that leave a hole need a small `SoftDistance` (0.3-0.4 m),
  or the smoke sheet climbing the hull is invisible and the column seems to start at the deck edge.
- Bright metal on the rim reflects the sky and reads as ice or foam. Keep bare aluminium around 0.3 albedo and
  dust it with soot; oxide crust must be a subtle, fine pattern or it looks like camouflage.
- The cavity's fire glow must stay low and at the back; a strong emission turns the opening into a flat orange disc.
- The upward soot streak is a `Decal` child of the hole. Make it full length from the start and push its box well
  into the ship (3 m out, ~11 m in) so superstructure faces set back from the hull side catch it; a short, shallow
  box only covered plating already under the scorch sheet, so it looked missing. Blend its soot/brown/yellow bands
  smoothly or they read as camouflage.
- Bare metal under the fire light reads pink. Keep lips mostly sooted; aluminium runs few, fat and dull grey (thin
  bright runs read as icicles); break the stripped rim into patches.
- Smoke from a hole: low, fast-decaying emission (0.6 / 0.3 s), or the whole lower column glows salmon orange.
- Cloud (lavapipe) captures can drop or recolour particles; judge smoke and fire on the PC (pc rounds take ~20 s).
- FPS (RTX 4060 laptop, editor binary): one burning heavy hole +0.6-1.2 ms, ~90 extra draw calls.
- Godot only simulates GPU particles whose box passes camera culling. A ship fire nobody has looked at has
  emitted nothing, so its column grows from scratch when the camera pans over (and review shots without an early
  look show no smoke at all). `Fx.Spec.AlwaysProcess` gives the emitter a 6 km box so it keeps running.
- Smoke columns: per-puff wobble alone gives a rope. Shared world-space eddies (`Turb`, `TurbScale`), sideways
  spread growing with age (`Entrain`) and a breathing emission rate make it bend, widen and billow.
