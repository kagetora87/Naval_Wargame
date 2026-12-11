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

## Phase 2: bending (same files, Bending group in the settings)

- Rails/ladders that stay on lean about their foot by stanchion: angle from the distance at each stanchion
  (spec 60-90 deg next to the torn span, 20-40 at 5-10 m, 0 by 15 m), straight between stanchions, so
  runs kink. Whips kink once part way up. `RailLeanMax/RailLeanAt` give the review shot its target.
- Barrels of a jammed mount: `*Barrel*` nodes rotate at their root; barrels inside the `_Elev` mesh are
  found as long thin islands reaching the muzzle and bent together with `MeshSplit.Kink` (sliced across the
  bend so it curves, not hinges). Spec 5-15 deg reads subtle; needs a view across the barrel.
- Plating dents (`MeshSplit.Dent`, worker job `DentJob`): faces turned TO the blast (outward normal from
  the vertex normals; Godot winds front faces clockwise, so the raw cross product points IN) dish in along
  the smooth vertex normal. Hull shells (`DentPlateNames`) only dent, never cut. Split is per edge
  (`Refine`, red-green, no depth cap) so neighbours never form T-junction cracks; hard edges and plate
  borders are pinned from one global list so a shared edge gets one answer.
- Self-test checks: rails/whips bent, barrels bent at a gun, dents done and no new hull cracks
  (open edges that no other open edge lies along).
- Review run adds `B_close`, `B_rails` (most bent rail) and `E_gun` / `E_barrel` (across the bent barrel).

## Phase 3: heat (ShipPartDamage.Heat.cs, heat_overlay.gdshader, Heat group in the settings)

- Material per ship: `SuperstructureByModel` (`lcs2=Aluminium,houbei=Aluminium,zumwalt=Composite,jetski=Composite`), else the
  ship's hull metal. Hull plates always get the hull metal's marks (a composite deckhouse sits on a steel hull).
- Heat sources (max 8, ship space): every blast adds a scorch (ScorchReach x cube root EU, 7 m); every `ShipFire` on the
  ship (read from `ShipFire.Active`) becomes a fire source that grows with fire time (FireGrowTime), reaches further up than
  sideways (FireUpStretch), burns the paint off after BurnOffTime and glows while it burns.
- Marks are one `MaterialOverlay` per material per ship on the meshes in reach; uniforms pushed every frame. The overlay
  reads stencil 0, so it never draws over a hull opening (HoleShaders writes refs 1..8).
- Steel: soot, bare dull mill scale, rust only late, one buckle (DentJob, BuckleDepth 0.15) after BuckleTime. Aluminium:
  grey scorch, dull chalky oxide, sag then slump toward the deck (SlumpJob). Composite: brown-black char, fibre patches.
- Heat only follows the game's fires: a section the hit destroys never burns under the hull rules (HullState.Explosion),
  so its hole fire goes out after 1.5 s and leaves no heat. The review run raises section HP so the hit section burns.
- Review run: `NSM_RUN=blast BLAST_PART=heat PARTS_SHIP=<model> PARTS_HEATX=8 [PARTDMG_DEBUG=1] -- --capture-nsm <tag>`
  (`--zumwalt` for the Zumwalt). Aims at the first 1.5 m run of non-hull parts from starboard; shots T2/T20/T45/T75, rts,
  close; logs `HEAT T..` (sources, meshes, fire s, buckles, sag, collapse) and `HEAT debris:` per piece.
- Self-test step 6: HeatTestFire with HeatTimeScale 20 on each ship: marks, jobs finish, steel buckles, aluminium sags.

## Lessons (phase 3)

- Measure what the fire really does before judging marks: in hx1 the fire died 1.5 s after the hit (destroyed section),
  so every look problem was really "no fire".
- Big scorch radii plus vertical streak noise read as rain over the whole ship; start small and let the fire grow them.
- Material overlays draw over stencil hole cuts unless they test the stencil.
- Bare metal must be duller than you expect: bright, shiny scale read as white paint chips; bright oxide read as water.
- A face with normal.y < 0.55 is not somewhere debris can rest (it stood on end); slide it off.
- Spike hunting: the heat run logs every frame over 40 ms after a quiet window (`HEAT spike` lines, FrameProbe notes).
  Never call MCP screenshot/tree tools inside the windows: a PNG save is a 400-800 ms frame. A heavy hit's worst frame
  was emitter creation (not shaders), fixed by staggering; the rest (40-90 ms, unattributed, run-to-run) need a profiler.
- Streak noise must run across the wall in the wall's own plane (z on side walls, x on end walls): x+z slants on a
  tumblehome face. Strip the noise's fine octaves (textureLod) before stretching it, or it becomes rain dashes.

## Lessons (phase 2)

- Measure before tuning: the "invisible dents" were not too shallow, they were pushed outward on the
  faces turned away (winding sign). A crack counter in the self-test found the cause in two runs.
- Keep one Remote Control session per job and use only allow-listed git: `git fetch origin
  +claude/<branch>:claude/<round>` then `git checkout claude/<round>` (no merge/stash/checkout -B).
- Run critics on the PC session (Fable subagent with images + spec only) so pictures don't need staging
  between rounds; stop the session only at the end to pull report images.

## Lessons (phase 1)

- Box-based "thinnest side" is wrong for cube radars and node trees: use the vertex covariance.
- Region tests on triangle centroids miss big faces: cut regions in plan only and let the surface decide.
- Back-facing soot shells with inward normals render as black holes; light them like the plating.
- Mast cutting on the hit frame cost 150-300 ms on the PC; a worker plus a one-frame swap cut it to ~20 ms.
