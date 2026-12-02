# Time log

One line per action: date | thread | action | actual minutes (from commit, file and tool timestamps, Pacific time).

| Date | Thread | Action | Minutes |
|---|---|---|---|
| 2026-12-01 | Build AAA ocean water prototype | Engine recommendation and decision (Godot 4) | 2 |
| 2026-12-01 | Build AAA ocean water prototype | Attach repo, install Godot 4.7.2 + software Vulkan in cloud | 5 |
| 2026-12-01 | Build AAA ocean water prototype | Write FFT ocean (5 compute shaders, LOD grid, surface shader), islands, ships, wakes, camera, scene | 10 |
| 2026-12-01 | Build AAA ocean water prototype | Look tuning vs Anno reference, 5 capture rounds (glitter, foam, wakes, islands, framing) | 11 |
| 2026-12-01 | Build AAA ocean water prototype | Water tech plan doc, README, PR #1 | 3 |
| 2026-12-01 | Build AAA ocean water prototype | Flythrough camera mode for movie rendering | 3 |
| 2026-12-01 | Build AAA ocean water prototype | Port all game scripts GDScript -> C# (.NET), clean build, capture check | 8 |
| 2026-12-01 | Build AAA ocean water prototype | Render 20 s 1080p flythrough on software GPU (background, ~3 s/frame) | 32 |
| 2026-12-01 | Build AAA ocean water prototype | Push C# port, launch on Takeru PC via Remote Control (clone, build, import, run) | 3 |
| 2026-12-02 | Build AAA ocean water prototype | Measure wake gaps (debug views, raw wake texture) and fix: bow wedge joined to Kelvin arm, fine-pattern foam breakup | 3 |
| 2026-12-02 | Build AAA ocean water prototype | Spray spec (Fable 5.2 subagent, parallel) | 1 |
| 2026-12-02 | Build AAA ocean water prototype | Build bow plunge splash + rooster tail (particles, generated atlas, stern hump via wake texture, speed keys, capture mode) | 5 |
| 2026-12-02 | Build AAA ocean water prototype | Measure trigger and wake encoding (readback-step spikes, sRGB calibration), first look tuning, 4 capture rounds | 6 |
| 2026-12-02 | Build AAA ocean water prototype | Critic pass 1 (8 findings) and fixes: hand-lit spray shader, outward bow fans, low rooster wedge | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Critic pass 2 (5 findings) and fixes, time-based capture timing | 3 |
| 2026-12-02 | Build AAA ocean water prototype | FPS check spray on/off A/B/A (+0.0-0.7 ms) | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Spec doc, workflow write-up, time log, report | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Rougher wakes from Takeru's photo: hull-hugging bow wave, faint Kelvin foam with diverging ripple crests, wider meandering lumpy wake, warped lookup, ripple normals, reference-matched capture view | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Wake critic pass 1 (6 findings) and fixes: flat-topped wake, slick, foam islands (measured noise distribution; cellular ridges -> simplex blobs) | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Wake critic pass 2 (4 findings) and fixes: hull-length foam band, coverage cap, stronger ripples | 2 |
| 2026-12-02 | Build AAA ocean water prototype | FPS check found +3 ms CPU (per-vertex ImmediateMesh); moved wake mesh to ArrayMesh batch commit, back to 4.8-6.7 ms | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Docs, time log, report | 3 |
| 2026-12-02 | Make the terrain look better | Read workflows/time log/ocean code, Fable design spec, fetch Poly Haven sets and river trees on PC | 8 |
| 2026-12-02 | Make the terrain look better | Build generator (layout, erosion, sites, harbours), roads, CDLOD terrain, texture arrays, terrain shader, forest port, cloud relief preview | 23 |
| 2026-12-02 | Make the terrain look better | PC capture pipeline via Remote Control + rounds p1-p3 (palette calibration, rock relief) | 11 |
| 2026-12-02 | Make the terrain look better | Critic pass 1 (10 findings) and fixes, round p4 | 3 |
| 2026-12-02 | Make the terrain look better | Debug cached-load hang (site list/offset), fix, rounds p5-p6 | 9 |
| 2026-12-02 | Make the terrain look better | Critic pass 2 (8 findings) and fixes: per-pixel rock strata, scree halo, verges, pad embankments, grass contrast; rounds p7, p8 | 12 |
| 2026-12-02 | Make the terrain look better | FPS check on/no-trees/no-land per view; tree model range fix (coast trees 14 ms -> ~3.5 ms) | 3 |
| 2026-12-02 | Make the terrain look better | Workflow write-up, time log, report | 6 |
| 2026-12-02 | Make the terrain look better | Open items: debug views (lighting/colour split), pad embankments from height difference, spruce brightness measured and lifted, lone trees at wood edges | 12 |
| 2026-12-02 | Make the terrain look better | PC folder handover from LCS 2 thread (branch switch needed Takeru's typed OK) | 8 |
| 2026-12-02 | Make the terrain look better | Grass ripple: 3 measured rounds (bump scale was 6 m, not 40 m), rounds q1-q8 | 6 |
| 2026-12-02 | Make the terrain look better | Report update, time log | 3 |
| 2026-12-02 | Make the terrain look better | Ragged bedding-ledge edges and rougher meadows (rotated multi-scale tufts), terrain worktree on PC, rounds r1-r2, report update | 22 |
| 2026-12-02 | Generate landmasses and roads procedurally | Read terrain code/workflows/time log, install Godot mono + .NET 8 in cloud | 6 |
| 2026-12-02 | Generate landmasses and roads procedurally | Seeded layout, scored site placement (depot, missile, radar, shipyard, pier), tree road network, 6-seed previews | 22 |
| 2026-12-02 | Generate landmasses and roads procedurally | Critic pass 1 (9 findings) and fixes: multi-source road joins, missile arcs + sea view, pier fallback, stale-cache fix | 9 |
| 2026-12-02 | Generate landmasses and roads procedurally | Critic pass 2 (9 + 6 findings) and fixes: grade-checked string pulling (clean climbs), coast-normal missile spread, radar on hub side | 8 |
| 2026-12-02 | Generate landmasses and roads procedurally | Workflow write-up, memory, time log | 4 |
| 2026-12-02 | Generate landmasses and roads procedurally | PC captures seeds 11/2/4 via Remote Control (stash Godot noise, switch worktree, build, 3 runs, push) | 9 |
| 2026-12-02 | Generate landmasses and roads procedurally | Report page | 6 |
| 2026-12-02 | Generate landmasses and roads procedurally | Tree clips r1-r3 for terrain thread on PC (merges, briefs) | 6 |
| 2026-12-02 | Generate landmasses and roads procedurally | Hairpin routing (48 moves), meadow wander, placeholder site buildings, capture views | 14 |
| 2026-12-02 | Generate landmasses and roads procedurally | PC rounds q/r (site close-ups), cut-wall fix (profile grade = route grade), SHOTS fix, report v2 | 16 |
| 2026-12-02 | Make the terrain look better | Tree sway: shared wind (Wind.cs), river tree_wind port to model and impostor shaders, --tree-clip mode, 3 clip rounds (framing) via procedural thread's PC slot | 20 |
