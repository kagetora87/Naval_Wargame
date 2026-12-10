# Part damage: parts coming off ships (generic, every ship model)

Phase 1 of the destructibility work (Takeru, 2026-12-10): blasts tear parts off ships, generic for every
model, no hand rigging. Phases 2 and 3 (bending/buckling, heat: soot, tint, aluminium slump) build on it.
Spec: `docs/specs/part_damage_design_spec.md` (written from real damage accounts).

## How it works

- `ships/damage/ShipPartDamage.cs` hooks `Blasts.Occurred` (from `Ship._Ready`). Each ship gets a
  `PartDamage` node on its first nearby blast that catalogues its meshes by NAME (lists in
  `ships/part_damage_settings.tres`: Skip, Rail, Whip, Boat, Radome, Mast, Fitting; else Structure)
  and its rig nodes (`*_Rot` antennas, `*_Train` mounts, `Socket_*`).
- Reaches are metres per cube root of blast size in explosion units (Hopkinson scaling): 1 EU heavy
  missile, 0.3 light missile, 0.05 57 mm. All numbers are Placeholder settings for Takeru.
- `MeshSplit` opens a merged mesh (e.g. `Fine_Rails`) into welded islands, takes triangles out as
  pieces, or cuts along a jagged implicit surface (masts), and writes the rest back (per-instance copy,
  surface order kept so override materials still fit).
- Masts: islands of mast-kind meshes merged by plan overlap. A topple picks a break height, cuts on a
  worker thread (`ToppleJob`), swaps stump + falling part in one frame, then sweeps the fall a few ms
  per frame and turns up to 70 deg to come down ON the ship; no landing means it tears free into the sea.
- Antennas tilt 20-45 deg or tear off; mounts jam (`ModelRig.Jam`) or leave their ring.
- `PartDebris`: flight, deck landing via `ShipRay`, slide-off when unsupported, rest on the flattest side
  (vertex covariance), splash, float or sink.

## Make a new ship work with it

Nothing to rig. Name parts by the lists (a mast mesh containing "Mast", rails "Rail", boats "Boat" ...).
Run the self-test for the class.

## Tests and runs

- `godot --headless --path . -- --partdamage-selftest` (`PARTDMG_SHIPS=ddg51,type054b` to filter):
  every model in `res://assets/ships`; mast, edge, 57 mm and radar tear-off; no triangle lost; job ends.
- PC review run (naval-game MCP, rule 15): `game_launch` args `--capture-nsm <tag>`, env
  `NSM_RUN=blast BLAST_PART=parts [PARTS_FX=0] [PARTS_SHIP=<model folder>]`. Shots land in `captures\`.
- Timing lines: `PartDamage: ... [ms: cat masts nodes loose throw commit]` per blast, and
  `mast topple ... job N ms, swap frame N ms`.

## Lessons

- Box-based "thinnest side" is wrong for cube radars and node trees: use the vertex covariance.
- Region tests on triangle centroids miss big faces: cut regions in plan only and let the surface decide.
- Back-facing soot shells with inward normals render as black holes; light them like the plating.
- Mast cutting on the hit frame cost 150-300 ms on the PC; a worker plus a one-frame swap cut it to ~20 ms.
