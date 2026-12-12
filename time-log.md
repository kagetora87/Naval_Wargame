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
| 2026-12-02 | Make the terrain look better | Critic pass 1 (10 findings) and fixes, round p4 | 5 |
| 2026-12-02 | Make the terrain look better | Debug cached-load hang (site list/offset), fix, rounds p5-p6 | 8 |
| 2026-12-02 | Make the terrain look better | Critic pass 2 (8 findings) and fixes: per-pixel rock strata, scree halo, verges, pad embankments, grass contrast; rounds p7, p8 | 30 |
| 2026-12-02 | Make the terrain look better | FPS check on/no-trees/no-land per view; tree model range fix (coast trees 14 ms -> ~3.5 ms) | 8 |
| 2026-12-02 | Make the terrain look better | Workflow write-up, time log, report | 8 |
| 2026-12-02 | Build the LCS 2 class ship model | Read refs/workflows, design spec (Fable 5.2 subagent, parallel), Blender MCP found outdated (blocked) | 5 |
| 2026-12-02 | Build the LCS 2 class ship model | Hull + superstructure base-form scripts (lofts), headless check renders | 5 |
| 2026-12-02 | Build the LCS 2 class ship model | Weapons, sensors, mast, rails, emitters as pivot parts; same-angle renders vs 5 photos, layout fix | 7 |
| 2026-12-02 | Build the LCS 2 class ship model | numpy PBR textures, projection UVs, UV2 AO atlas bake, far LOD, glTF export, one-command build | 9 |
| 2026-12-02 | Build the LCS 2 class ship model | Godot ModelRig (0-1 mounts, radar spin, doors, smoke, LOD ranges), own branch, import, first captures | 14 |
| 2026-12-02 | Build the LCS 2 class ship model | Sweep check script (3 clashes fixed), smoke visibility | 8 |
| 2026-12-02 | Build the LCS 2 class ship model | Critic pass 1 (10 findings, 8 kept) and fixes | 8 |
| 2026-12-02 | Build the LCS 2 class ship model | Critic pass 2 (6 findings, 5 kept), FPS check A/B/A | 10 |
| 2026-12-02 | Build the LCS 2 class ship model | Pass 2 fixes, sweep re-check, final captures | 11 |
| 2026-12-02 | Build the LCS 2 class ship model | Workflow write-up, time log, commit, report page | 8 |
| 2026-12-02 | Build the LCS 2 class ship model | Review fixes: published dimensions + overhead-photo measurement, full-beam flight deck, shoulder/superstructure moved, raked bow, NSM fixed, bearing rings/trunnions, sweep, captures | 25 |
| 2026-12-02 | Build the LCS 2 class ship model | Round 3: re-measure mount layout/NSM/mast from photos, anchor research, stem anchor + chain shot + windlass, hull weathering, geom_check (coplanar + gap) script and fixes (scratch copy while terrain used the repo) | 45 |
| 2026-12-02 | Build the LCS 2 class ship model | Round 3 captures, critic pass (8 findings), fixes (NSM direction, gun position, mast top, anchor, weathering, smoke), checks, captures | 35 |
| 2026-12-02 | Build the LCS 2 class ship model | Round 4: non-skid mapped from photos (separate tile panels), flat foredeck, net flaps removed, weathering, launcher cell covers/interiors/missile tips, gun bore, roller hangar doors + bay (boolean cut, cutter winding fix), rig deploy groups, checks, captures | 50 |
| 2026-12-02 | Build the LCS 2 class ship model | Round 4 critic pass (6 findings) and fixes (plate-grid weathering, lighter smaller tiles, grey NSM canisters, recessed VLS cells, hangar frames/lights, slimmer barrel), build.sh failure guard, checks, captures | 45 |
| 2026-12-02 | Build the LCS 2 class ship model | Round 5: cupola reshaped from photo 1 (flat slotted front, cheek facets, sloped roof, fluted shroud), radome on the cradle above the barrel, continuous lifelines bow to flight deck, Mk 137-style chaff launchers with open tubes and hideable rounds, checks, captures | 40 |
| 2026-12-02 | Build the LCS 2 class ship model | Round 5 critic pass (6 findings) and fixes: tapering cupola with readable slot, grey radome drum and tapered barrel, thin three-wire lifelines, chaff moved to side-deck platforms with grey tubes on dark frames, softer plate weathering; checks, captures | 30 |
| 2026-12-02 | Build the LCS 2 class ship model | Gun mount from Takeru's Mk 110 photo (skirt band + hip roof with ridge, front slot, forward-facing fire-control director); NSM noses split into NSM_*_Round_N for the missile thread; checks, captures | 25 |
| 2026-12-02 | Build the LCS 2 class ship model | Gun critic pass (4 findings) and second Mk 110 rebuild: pedestal with toothed ring, floating skirt, truncated wedge with flat roof and knuckled sides, wide recessed slot with arched shield, director drum in the slot, raised barrel exit, muzzle collar; checks, captures | 25 |
| 2026-12-02 | Build the LCS 2 class ship model | Mk 110 slot/director repair from Fable's photo comparison: tan/bronze recessed weather shield (1.05 m arc), domed drum above the barrel, under-barrel mechanism, root collar, black slot reveal; checks, captures | 20 |
| 2026-12-02 | Build the LCS 2 class ship model | Mk 110 slot round 3 from Fable's exact-shape comparison: real boolean recess (wedge split into Mk110_Cupola), continuous curved bronze plate, rebuilt drum, sleeve into the recess, lower mechanism; coplanar/gap fixes; captures | 45 |
| 2026-12-02 | Build the LCS 2 class ship model | Mk 110 two Fable critic rounds and fixes (rounded pod on the barrel root, dark slot interior, dark under-barrel mechanism, thin seal strips, brighter glossier bronze); captures, commit | 25 |
| 2026-12-02 | Build the LCS 2 class ship model | Mk 110 elevation clearance: self-sweep of the barrel against the mount, bronze shield made concentric with the trunnion, pod moved in front, elevation capture shots | 25 |
| 2026-12-02 | NSM missile launch, flight, impact | Design spec by Fable 5.2 from the launch photo and Defilade references | 20 |
| 2026-12-02 | NSM missile launch, flight, impact | First build: effect textures (fxgen), Blender missile and debris, particle/flame shaders, launcher sequence, explosion, flight model and path tuning | 36 |
| 2026-12-02 | NSM missile launch, flight, impact | Impact smoke not showing: measured with isolated bursts, root cause Godot explosiveness is a lifetime fraction (EmitTime added); lighter smoke, fragment trails | 40 |
| 2026-12-02 | NSM missile launch, flight, impact | PC capture round 1 (land, 1920x1080) and fixes: beaded trail, blade backblast, flat fireball, far column, launch framing, smoke riding with the ship | 40 |
| 2026-12-02 | NSM missile launch, flight, impact | Takeru's catch: missile skewed through the canister (oriented by ground velocity); now slides along the cell axis in the cell's frame | 13 |
| 2026-12-02 | NSM missile launch, flight, impact | Trail beading root cause (per-sub-step Trail), critic round 1 (8 findings) and fixes | 20 |
| 2026-12-02 | NSM missile launch, flight, impact | Workflow write-up, salvo FPS run mode, PC capture round 2 and FPS check (8-missile salvo +1 ms, 8 impacts +5.6 ms) | 25 |
| 2026-12-02 | NSM missile launch, flight, impact | Critic round 2 (8 verdicts, 4 new) and fixes: AgX-safe fire colours, soft backblast, grey launch cloud, fragments burn out, wider column; column check run | 25 |
| 2026-12-02 | NSM missile launch, flight, impact | Takeru's catches: launch haze rode with the ship (Inherit 0.95 / Tau 15), missile vanished after booster drop (sub-pixel body, trail cut at 400 m); track run, fixes | 25 |
| 2026-12-02 | NSM missile launch, flight, impact | Sounds from Takeru's generated MP3s: survey on PC, transfer, conversion (mono ogg, crossfaded loops), Sfx wiring (alarm 5 s before launch, launch, flight, detonation, ship fire), sound run | 30 |
| 2026-12-02 | NSM missile launch, flight, impact | FPS triage on Takeru's PC (editor Game view was the 20 fps; Play.bat), hitch and alloc runs, stutter root cause (gen2 GC from wake and ocean readback allocations) and fix, re-measure: worst frame 116 -> 34 ms, gen2 GCs 4-5 per 10 s -> 1 per run | 40 |
| 2026-12-02 | Add ragged impact holes | Wishlist read, workflow/NSM code survey, references, Fable design spec | 35 |
| 2026-12-02 | Add ragged impact holes | HullProbe, stencil cut shaders (A/B), cavity shader, first in-game stencil test (depth_test_inverted fix) | 60 |
| 2026-12-02 | Add ragged impact holes | Blender cavity variants (4), holegen textures, BC7 imports | 45 |
| 2026-12-02 | Add ragged impact holes | ImpactHole outline/scorch/lip/runs, HoleDamage, FireSpread, ShipFire from the opening, review run mode; cloud review rounds h1-h6 and fixes (winding, louvres, overbright cavity, rim look, soot zones) | 150 |
| 2026-12-02 | Add ragged impact holes | Critic round 1 (8 findings, all kept) and fixes; streak decal root cause (too short, projection box missed set-back superstructure); rounds h7-h8 | 90 |
| 2026-12-02 | Add ragged impact holes | Critic round 2 (6 new, 4 kept: flames below lip, pink lip, lace rim and icicle runs, posterised streak) and fixes; round h9 | 35 |
| 2026-12-02 | Add ragged impact holes | PC: branch switch, GPU captures pc1/pc2 (alu, steel, sizes), FPS check (+0.6-1.2 ms per burning hole, ~90 draws); salmon smoke fix | 25 |
| 2026-12-02 | Add ragged impact holes | Workflow lessons, time log, report page | 15 |
| 2026-12-02 | Add ragged impact holes | Takeru's smoke note: measured rope-like column, shared eddies + widening + puffing, found off-screen particle pause (fires had no column until looked at) and fixed, 4 cloud rounds | 60 |
| 2026-12-02 | Finish the point-defence interceptor | Pick up the earlier branch, cloud setup (Godot, .NET, software Vulkan, bpy), build, import, headless numbers check | 9 |
| 2026-12-02 | Finish the point-defence interceptor | Trail and airburst readable from RTS height (on-screen size floors, light grey puff, debris trail budget), burst-only test run, salvo test fix | 17 |
| 2026-12-02 | Finish the point-defence interceptor | LCS 2 rebuild with the fixed launcher script (27 min background bake), install, launcher/intercept/miss cloud captures | 11 |
| 2026-12-02 | Finish the point-defence interceptor | Critic pass 1 (10 findings, 9 kept) and fixes: debris streak, fireball, flash, self-destruct blink, nozzle glow quad, nose dome, launch puff, launcher rims and ribs (24 min background bake), captures | 30 |
| 2026-12-03 | Finish the point-defence interceptor | PC capture and FPS runs through Remote Control (6 picture runs, 1 FPS run, about 2 min of launches; one refused request, one parked session overnight), FPS run mode, picture transfer by captures branch | 25 |
| 2026-12-03 | Finish the point-defence interceptor | Merge main (impact holes), numbers re-check | 6 |
| 2026-12-03 | Finish the point-defence interceptor | Critic pass 2 on PC pictures (8 findings, 6 kept) and fixes: fog square on flashes, kill puff, fireball core, launch smoke colour and density, trail beads; cloud re-check | 14 |
| 2026-12-03 | Fix game crash on exit | Read ocean readback code and Godot 4.7.2 shutdown order (cause: .NET shut down before RenderingDevice finalize runs pending async readback callbacks), GameQuit drain, quit-test mode, cloud build | 22 |
| 2026-12-03 | Fix game crash on exit | PC A/B quit test through Remote Control (64 launches: 40 wasted on missing exit codes and the _console.exe wrapper hiding the crash code; old quit 3/34 crashes, GameQuit 0/30), remove test switch | 20 |
| 2026-12-03 | Add Hellfire-style light missile | Read wishlist, NSM/hole code and workflows; cloud setup (Godot mono, .NET, bpy) in the background; design spec by a Fable 5.2 subagent (3 min) | 12 |
| 2026-12-03 | Add Hellfire-style light missile | Scalable Explosion (size), missile model in Blender (3 LODs, numpy textures, check renders), LightMissile flight, launcher with runtime round split, inspector settings resource, TEST boat model and spawner, test harness; first headless flights hit at 1.3/2.2/5.5 km | 30 |
| 2026-12-03 | Add Hellfire-style light missile | Takeru's asks: flight parameters (boost, midcourse, terminal) and display name as settings | 6 |
| 2026-12-03 | Add Hellfire-style light missile | Cloud render round 1 (launch, boat; ~35 min of software rendering in the background) and fixes: trail density, door timer on game time, pink small-fire smoke; workflow write-up | 40 |
| 2026-12-03 | Add Hellfire-style light missile | Merge main (point defence, exit-crash fix; 2 conflicts), cloud render round 2 (cells, launch, ship, miss, boat; ~65 min in the background), low aim-point fix, headless salvo check 6/6 | 75 |
| 2026-12-03 | Add Hellfire-style light missile | PC capture run 1 (5 runs, 47 pictures, fps run; branch switch and back) and fetching the pictures | 12 |
| 2026-12-03 | Add Hellfire-style light missile | Critic round 1 (Fable, 47 PC pictures vs spec; 11 findings, 6 kept) | 2 |
| 2026-12-03 | Add Hellfire-style light missile | Critic round 1 fixes: near-nozzle trail core, thin trail, nozzle glow, residue ring on fired cells (decal sat below the divider tops), debris reach, small-fire smoke; 3 cloud check renders (~20 min in the background) | 33 |
| 2026-12-03 | Add Hellfire-style light missile | PC capture run 2 (main fps baseline, 5 runs, 47 pictures, 2 fps runs) | 9 |
| 2026-12-03 | Add Hellfire-style light missile | Critic round 2 (Fable, 47 PC pictures; 1 fixed, 4 partly, 3 new; 3 kept) and fixes: matte residue mark, trail glow only near the flame, denser low smoke; cloud check render (~15 min in the background); pictures fetched via terrain-captures | 25 |
| 2026-12-03 | Finish the LCS 57 mm gun | Pick up the earlier branch (one commit), cloud setup (Godot mono, .NET, lavapipe), build and import; find and measure the 16 generated sound takes on the PC | 10 |
| 2026-12-03 | Finish the LCS 57 mm gun | Shimmer as a post-process (map viewport + full-screen rectangle), 2 cloud check renders (normal and debug overlay); sound takes trimmed, levelled, wired in; workflow write-up | 12 |
| 2026-12-03 | Finish the LCS 57 mm gun | PC round 1 through Remote Control (branch switch, 4 picture runs, 2 fps runs, 7 new sound takes; 9 min) and fetching the pictures | 12 |
| 2026-12-03 | Finish the LCS 57 mm gun | Missing muzzle flash: frame-by-frame cloud captures (flash lived one frame, cone flattened by Basis.Scaled), flash time setting, on-frame captures, shimmer on/off fps phases; 3 cloud renders | 18 |
| 2026-12-03 | Finish the LCS 57 mm gun | PC round 2 (shimmer map measured at 5-6 ms a frame), shimmer rebuilt as 2D strips, cloud check, PC round 3 (shimmer 0.4-1.3 ms, firing +5-6 ms) | 20 |
| 2026-12-03 | Finish the LCS 57 mm gun | Critic round 1 (Fable, 29 PC pictures; 12 findings, 9 kept) and fixes: flash cone bridges the particle lag, grey non-glowing puffs, readable fragments, own splash column, gun holes cool fast, coarser shimmer; cloud checks | 15 |
| 2026-12-03 | Finish the LCS 57 mm gun | PC round 4 through Remote Control (4 picture runs, fps run: firing +5.6 ms, shimmer 0.8 ms) and fetching 40 pictures | 14 |
| 2026-12-03 | Finish the LCS 57 mm gun | Critic round 2 (Fable, 40 PC pictures, 2 min; 2 fixed, 6 partly, 6 new; 6 kept) and fixes: flash card on the event frame, burst above the boat, finer fragment pattern, spray-column splash, streak muzzle smoke; cloud runs only fit the 2-minute limit at 640x360 (3 wasted runs at full size, 8 min) | 25 |
| 2026-12-03 | Finish the LCS 57 mm gun | PC round 5 through Remote Control (4 picture runs, fps run: firing +4.9 ms, shimmer about 1 ms), pictures pushed to terrain-captures and fetched, own check of the 40 pictures | 14 |
| 2026-12-03 | Finish the LCS 57 mm gun | Report page with 9 PC pictures, time log, project notes | 10 |
| 2026-12-03 | Add crew figures and bow machine guns | Read workflows and weapon/decal code, cloud setup (Godot mono, .NET via apt, lavapipe, bpy), design spec by a Fable 5.2 subagent (3 min, in parallel) | 13 |
| 2026-12-03 | Add crew figures and bow machine guns | Crew atlas (numpy) and skinned figure in Blender, check renders and fixes (hand UVs, chips); machine gun model with its own textures, check renders | 15 |
| 2026-12-03 | Add crew figures and bow machine guns | Blasts event hub, MachineGun + settings + effects + tracers, CrewFigure poses and states, ShipCrew (stations, blasts, ducking, re-manning), splat decals, test scene and runs; headless path run (23 hits in 235 rounds at 700 m, gunners thrown, re-manned) | 22 |
| 2026-12-03 | Add crew figures and bow machine guns | Cloud render rounds at 960x540 (look, fire, blast, splat): fixed face seam on the back of the head, face scale, gunner reach, tracer timing, moving-focus stills; workflow write-up | 20 |
| 2026-12-03 | Add crew figures and bow machine guns | Takeru's ask: stride matched to leg movement (distance-driven stance, body vault), foot-slide measuring run | 12 |
| 2026-12-03 | Add crew figures and bow machine guns | PC round 1 via Remote Control: switch folder, build, import, look/fire/blast/splat pictures, FPS run (crew within noise), switch back; pictures via terrain-captures | 7 |
| 2026-12-03 | Add crew figures and bow machine guns | Critic pass 1 (Fable 5.2) + director: fixed shelter ray starting under the deck, darker splat, bulkhead range setting, capture aiming; headless checks | 16 |
| 2026-12-03 | Add crew figures and bow machine guns | PC round 2 pictures, critic pass 2 + director (remaining findings were a door panel, red mist timing, and the boat's own sinking look) | 6 |
| 2026-12-03 | Add crew figures and bow machine guns | Report page with 7 PC pictures, time log, project notes | 8 |
| 2026-12-03 | Add crew figures and bow machine guns | Takeru's M240 sound as a seamless loop with fade-out, guns rest outboard; headless check | 12 |
| 2026-12-03 | Add chaff decoys against missiles | Read workflows, memory, threat/missile/defence code; Godot, .NET and bpy setup in the background; design spec by a Fable 5.2 subagent (2 min) | 8 |
| 2026-12-03 | Add chaff decoys against missiles | Settings resources, seeker-type hook, missile lure / fly-through / fuel-out splash, launcher with tube choice by geometry, cartridge model in Blender, cloud textures, glint shader, test harness; headless logic run (6/6 lured, 0 hits; unaffected seeker 3/3 hits) | 15 |
| 2026-12-03 | Add chaff decoys against missiles | Cloud renders (3 short runs at 640x360 / 720p): spawn-at-origin fix, thinner bluer haze, larger glints; full lure sequence does not fit the cloud's 2-minute limit | 8 |
| 2026-12-03 | Add chaff decoys against missiles | FPS run mode; PC run 1 through Remote Control (4 picture runs, 36 JPGs, fps run; branch switch and back) | 10 |
| 2026-12-03 | Add chaff decoys against missiles | Critic round 1 (Fable, 36 PC pictures; 12 findings, 9 kept) and fixes: glints sampled black (mipmapped needle, now no mipmaps), cooler haze, hang time, fly-through wake, muzzle flash, launch smoke, splash size; Takeru's burst sound; square haze edges fixed (radial window to zero alpha) | 52 |
| 2026-12-03 | Add chaff decoys against missiles | PC run 2 (36 pictures), Takeru's two launch sound takes wired in, critic round 2 (Fable, ~3 min in the background; 9 findings, 4 kept) | 6 |
| 2026-12-03 | Add chaff decoys against missiles | Critic round 2 fixes: wake wisps cut square (haze atlas read as 4x4), silver floor for haze shadow side, forward scatter toward the sun, far glint thinning (blown-out star); 2 cloud renders timed out; PC runs 3 and 4 (31 pictures) | 14 |
| 2026-12-03 | Add chaff decoys against missiles | Takeru's follow-up: chaff luring window (EffectiveTime/FadeOutTime), NSM seeker switch-on distance from the expected target point, seeker cone width and range; 4 headless logic runs | 4 |
| 2026-12-03 | Build a tuning screen for weapon settings | Read workflows and settings code, cloud setup (Godot mono, .NET, lavapipe) in the background; UX spec by a Fable 5.2 subagent (2 min, in parallel) | 4 |
| 2026-12-03 | Build a tuning screen for weapon settings | Catalog (discovery, property list, units/help/tags from source comments, in-place .tres save), panel, rows, undo, quit guard, key capture; split shared doc comments with mixed units | 9 |
| 2026-12-03 | Build a tuning screen for weapon settings | Headless self-test (6 files, 131 fields, byte-identical save round-trip); look captures via a light preview scene (ocean scene misses the 2-minute limit on the cloud); 3 capture rounds | 5 |
| 2026-12-03 | Build a tuning screen for weapon settings | Critic round 1 (Fable, 5 pictures; 12 findings, 8 kept) and fixes; critic round 2 (all fixed but 2; 6 new, 5 kept) and fixes; workflow write-up | 8 |
| 2026-12-03 | Build damage and hull rules | Read the plan doc, workflows, hit/blast code and ship model part names; cloud setup (Godot mono, .NET) in the background | 4 |
| 2026-12-03 | Build damage and hull rules | Rules, warhead, hull class and section settings, node-free HullState (sections, knock-outs, fire, flooding, damage control, sinking), ShipDamage, DamageSystem on Blasts, Ship settle/trim/speed, radar stop; .tres for LCS 2, placeholder warship, small boat and 4 warheads | 8 |
| 2026-12-03 | Build damage and hull rules | Hooked NSM, light missile, 57 mm gun, machine guns, point defence and chaff (warhead files, system-up checks); Tuning readout group and units HP/t/x | 3 |
| 2026-12-03 | Build damage and hull rules | Editor import (3 min), damage self-test (41 checks incl. real 57 mm and light-missile shots at boats; 4 runs, 2 test fixes), tuning self-test, readout captures; workflow write-up | 9 |
| 2026-12-04 | Build mobility and environment rules | Read the plan doc, workflows, Ship movement, wind and Tuning code; cloud setup (Godot mono, .NET 8 from apt) | 4 |
| 2026-12-04 | Build mobility and environment rules | MobilitySettings + node-free ShipHandling (accel/decel, turn circle, rudder time, heading orders, turn speed loss, sea-state and damage caps), Ship hook, 3 class files; ConditionsSettings, 5 weather files, Conditions values, clock autoload; EwRules, JammerSettings, Jammer node and Ew.RangeShare | 6 |
| 2026-12-04 | Build mobility and environment rules | Mobility self-test (56 checks, 2 runs, 1 test fix), fill run, damage and tuning self-tests; 3 readout capture rounds (duplicate names fixed, float display fix in NumberBox) | 4 |
| 2026-12-04 | Build mobility and environment rules | Workflow write-up, report page | 4 |
| 2026-12-04 | Build parts and gun hit rules | Read plan and Phase 2 code, cloud setup; generic part settings (projectile, mount, magazine, target sizes, hit rules) and .tres files; stopped by the safety filter while moving the 57 mm gun over (not wired in, not built or tested) | 20 |
| 2026-12-04 | Build parts and gun hit rules (retry) | Read the earlier branch, plan, gun and Tuning code; put the earlier parts on the Phase 4 tip; cloud setup (Godot mono, .NET 8) | 3 |
| 2026-12-04 | Build parts and gun hit rules (retry) | Wired round, mount and magazine parts into the 57 mm gun and the machine guns; sea-state spread; older boat counters off under the damage rules; Tuning part picker with Open button | 5 |
| 2026-12-04 | Build parts and gun hit rules (retry) | Parts self-test (42 checks, 3 runs; chance table fixed against flown rounds: deck area), fill run, tuning, damage and mobility self-tests; 3 Tuning capture rounds (wider picker, parts named by kind, kg and mm units) | 6 |
| 2026-12-04 | Build parts and gun hit rules (retry) | Workflow write-up, report page | 3 |
| 2026-12-04 | Build fog of war visibility | Read the plan doc, workflows, environment/jamming/ship code; cloud setup (Godot mono, .NET 8 from apt after apt-get update) | 4 |
| 2026-12-04 | Build fog of war visibility | VisionRules, per-class VisionSettings (3 class files), Sight rules (ranges, horizon, land, jamming, knocked-out systems), ShipVision fading, Ship side/vision hooks, wake skip | 7 |
| 2026-12-04 | Build fog of war visibility | Vision self-test (58 checks, passed first run; jammer check made independent of placeholders), fill run, tuning/mobility/damage self-tests, 2 readout capture rounds | 5 |
| 2026-12-04 | Build fog of war visibility | Workflow write-up, rebase onto phase 1, report | 5 |
| 2026-12-04 | Build fog of war visibility | Takeru's ask: PC look and FPS check. Capture run (--capture-fog look/fps), PC round 1 via Remote Control (pictures, FPS: fade within noise) | 12 |
| 2026-12-04 | Build fog of war visibility | Fade look, wrong guesses: alpha-hash dissolve (PC round 2: static), depth mask (PC round 3: whole triangles missing); each round about 6 min on the PC | 22 |
| 2026-12-04 | Build fog of war visibility | Fade preview scene in the cloud reproduced the fault in 10 s; causes found (far-LOD mask without visibility range, depth offset); PC rounds 4 and 5 (far view through material alpha) | 20 |
| 2026-12-04 | Build fog of war visibility | Critic pass 1 (Fable, 10 PC pictures; 7 findings, 3 kept) and fixes (wake/spray curve, smaller mask offset), PC round 6, critic pass 2 (RTS height yes, 60 m no); workflow and report update | 18 |
| 2026-12-04 | Build radar contacts and track files | Read workflows, fog/environment/EW code; cloud setup (Godot mono, .NET 8 after apt-get update); design of return strength and track rules | 6 |
| 2026-12-04 | Build radar contacts and track files | Radar rules, radar sets, class fits, echo files (ships, missiles, interceptor, chaff), return model, echoes by node type, ship radars, track files, optional fog link, scene hooks | 7 |
| 2026-12-04 | Build radar contacts and track files | Radar self-test (2 runs: test placed the aircraft out of reach, chaff size expectation, disposed-name crash fixed), all older self-tests, unit names on the Tuning screen, readout capture | 7 |
| 2026-12-04 | Build radar contacts and track files | Workflow write-up, report | 3 |
| 2026-12-04 | Review and rebuild Arleigh Burke (DDG-51) | Fable critic on Google's Flight II model, Fable spec, full Flight IIA rebuild in headless Blender (hull, superstructure, fittings, textures, AO 4096, far LOD), sweep/gap checks, capture mode | 53 |
| 2026-12-04 | Review and rebuild Arleigh Burke (DDG-51) | Takeru's DDG-81 refs: narrow aft deckhouse, midships boat well with RHIBs/davit/Mk 38 tubs, flush hangar block and fairings, stepped SPG-62 decks, bell uptakes; checks, full rebuild | 23 |
| 2026-12-04 | Review and rebuild Arleigh Burke (DDG-51) | PC capture round r2 via Remote Control (first launch hung on a stale gltf import cache; re-import fixed it), 14 shots in 19 s | 6 |
| 2026-12-04 | Review and rebuild Arleigh Burke (DDG-51) | Critic pass 1 (Fable, 14 PC shots; 10 findings, 5 kept: SPY arrays, stack height, mast, hull streaks, nets) and fixes, --fps-ddg51 mode, rebuild | 21 |
| 2026-12-04 | Review and rebuild Arleigh Burke (DDG-51) | PC round r3 (10 shots) and FPS (model on/off within noise at close/RTS/far, ~8.3 ms capped) | 4 |
| 2026-12-04 | Review and rebuild Arleigh Burke (DDG-51) | Critic pass 2 (passes at RTS; SPY panel plane wrong, bridge roof dark, fwd VLS tall) and fixes, rebuild | 18 |
| 2026-12-06 | Model Type 054B Jiangkai III | Reference review (12 refs), research, Fable 5.2 design spec | 13 |
| 2026-12-06 | Model Type 054B Jiangkai III | Build scripts from the DDG pipeline (hull loft, superstructure, rigged fittings), first block-out | 12 |
| 2026-12-06 | Model Type 054B Jiangkai III | Generated textures, mount files, generic cover angle + sliding doors in ModelRig, capture mode | 12 |
| 2026-12-06 | Model Type 054B Jiangkai III | Sweep/gap fixes (VLS lugs, CIWS posts, hangar door, nav radar, boat bay), AO 4096 build | 16 |
| 2026-12-06 | Model Type 054B Jiangkai III | Takeru: gun has no elevating cradle. Slot + trunnion drum + cradle + mantlet, in-mount elevation sweep (found HHQ-10 clash), close-up renders | 17 |
| 2026-12-06 | Model Type 054B Jiangkai III | Full rebuild, BC7 .import files, gun close-up capture shots | 16 |
| 2026-12-06 | Model Type 054B Jiangkai III | PC capture r1 via Remote Control in the deepseek worktree (17 shots) | 4 |
| 2026-12-06 | Model Type 054B Jiangkai III | Critic pass 1 (Fable; 8 findings, 4 kept: helo spot, hull tone, seams, VLS tone) + camera fix, rebuild | 21 |
| 2026-12-06 | Model Type 054B Jiangkai III | PC capture r2 + FPS (--fps-type054b; on/off within noise at close, RTS, far) | 4 |
| 2026-12-06 | Model Type 054B Jiangkai III | Critic pass 2 (Fable: passes the bar; 3 polish items kept) + fixes, gun camera re-aim, rebuild (one AO bake lost to a tool time-out, rerun) | 38 |
| 2026-12-06 | Model Type 054B Jiangkai III | PC capture r3 (gun at 0/45/85 deg), final report page | 7 |
| 2026-12-06 | Editable hull numbers and names | Fable spec, ship registry, runtime decal painter, class layouts, in-game editor (rename, registry screen, scenario dropdown), baked numbers removed from 3 texgens, self-test | 34 |
| 2026-12-06 | Editable hull numbers and names | Workflow write-up (docs/workflows/hull-markings.md) | 1 |
| 2026-12-06 | Editable hull numbers and names | PC capture pc1 via Remote Control (deepseek worktree) | 5 |
| 2026-12-06 | Editable hull numbers and names | Commit missing ui/missions files to main (Takeru typed merge) | 4 |
| 2026-12-06 | Editable hull numbers and names | Critic pass 1 (Fable) + fixes, PC capture pc2-pc3 | 6 |
| 2026-12-06 | Editable hull numbers and names | Critic pass 2 (Fable) + fixes, PC capture pc4-pc5 | 6 |
| 2026-12-06 | Editable hull numbers and names | Starboard lean: probe render, measured decal frames, marks laid on the plating, self-test lean/mirror checks, PC pc6-pc7 | 13 |
| 2026-12-06 | Model LHA America class | Refs via Remote Control, Fable design spec | 18 |
| 2026-12-06 | Model LHA America class | Blender build: hull, flight deck, island, hangar with working elevators/doors/cranes, weapons, radars, aircraft spot/lane empties; layout re-derived from broadside photos | 48 |
| 2026-12-06 | Model LHA America class | Sweep check (46 clashes -> 0), new geom_check (coplanar, floating, underwater) + fixes | 24 |
| 2026-12-06 | Model LHA America class | AO bake/far LOD/export (bake ~35 min), ModelRig lift/fwd/window slides, mount files, island numeral in markings, --lha capture/FPS modes | 40 |
| 2026-12-06 | Model LHA America class | PC capture r1 via Remote Control (22 shots) | 12 |
| 2026-12-06 | Model LHA America class | Critic pass 1 (Fable; 12 findings, 11 kept: hull ports/louvres, paint tone, island detail, elevator border, deck grime, truss, rafts, hangar colours, reversed capture cameras) + fixes | 30 |
| 2026-12-06 | Model LHA America class | PC capture r2 via Remote Control (22 shots) | 10 |
| 2026-12-06 | Model LHA America class | Critic pass 2 (Fable: passes at RTS with polish; 10 findings, kept 1-4 + stern blocks, transom name, anchor, numeral) + fixes, rebuild | 20 |
| 2026-12-06 | Model LHA America class | PC capture r3 + FPS (--fps-lha, editor build: +1.4/+1.2/+0.6 ms close/RTS/far) | 12 |
| 2026-12-06 | Model LHA America class | Takeru notes: far LOD lost deck top in decimation (measured, deck joined after), island port face per his photo (no windows/gallery/ladders, pipe runs, emblem + stencil keyed from photo, taller numeral), rebuild | 30 |
| 2026-12-06 | Model LHA America class | PC capture r4 | 8 |
| 2026-12-06 | Model LHA America class | Takeru r4: numeral + emblem covered by SLQ-32/door/pipe (measured), moved aft, fixtures cleared, rebuild, PC r5 | 30 |
| 2026-12-06 | Model LHA America class | Takeru r5: stencil unreadable -> 12 m panel with redrawn white stencil (make_emblem.py), rebuild, PC r6; bolder white letters (texture only), PC r7. Numeral height measured, already matched photo | 40 |
| 2026-12-06 | Model LHA America class | Takeru r7: emblem level + symmetric (homography from the stencil line in make_emblem.py) | 20 |
| 2026-12-07 | Model LHA America class | Takeru r8 ghost: AO bake had recorded the old emblem alpha; emblem out of the bake + occlusion | 10 |
| 2026-12-07 | Model LHA America class | Stern redesign: Fable spec (lha_stern_spec.md) + build (gallery, CIWS step, RAM sponson, trimmed deck), sweep/geom clean, review renders | 30 |
| 2026-12-07 | Model LHA America class | Island barrier + doors (v1), then forward house v2 (measured ~33 m in ref7/ref9, half-decks, dome, roll-up doors, windows) and v3 (Takeru trims) | 35 |
| 2026-12-07 | Model LHA America class | RAM_Aft moved for mounts-module swing; full bake (texgen + AO + LOD) | 33 |
| 2026-12-07 | Model LHA America class | PC capture r9 (b,c,f,k,n,o) + report update | 15 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | Socket system (Socket_<Name> + mount kind, ModelRig.SwapMount, kind limits) | 79 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | Reference photos in, Fable design spec | 7 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | Built RAM, ESSM, Mk 38 modules (shared textures, AO, far LOD), self-test | 22 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | In-module sweep fixes, capture mode, DDG Nulka launchers moved, workflow write-up | 9 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | DDG rebuilt with Mk 38 sockets (AO 4096) | 18 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | PC capture pcm1 via Remote Control | 16 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | Critic pass 1 (Fable) + fixes (white Mk 38 = flat paint, RAM black door = inward face) | 37 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | PC capture pcm2: elapsed 193, almost all waiting for the folder-access route (rule 14 set-up); work about 15 | 193 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | Critic pass 2 (Fable) + fixes | 11 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | CIWS: Fable spec, module build, sweep, wired into the Phalanx controller, capture shots (spec/build partly during the pcm2 wait) | 21 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | PC capture pcm3 + pull (folder route via Remote Control copy) | 11 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | CIWS critic pass 1 (Fable, not yet) + fixes | 6 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | PC capture pcm4 + pull | 9 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | CIWS critic pass 2 (Fable, close) + fixes | 3 |
| 2026-12-07 | Rebuild RAM, ESSM, Mk 38 (+CIWS) as swappable mounts | Final PC captures pcm5 + DDG FPS (on/off within noise), FLIR hood fix + pcm6, workflow doc, report page | 20 |
| 2026-12-07 | Model LHA America class | Swap to mount modules: merge apqaq1 (ModelRig conflict), sockets for 9 mounts, clearances for real-size modules (aft ESSM bump, RAM/Mk38 nudges, CIWS elev), sweep/geom clean, bake, capture shots q/r | 75 |
| 2026-12-07 | Model LHA America class | PC capture r10 + report update | 10 |
| 2026-12-07 | Model Type 055 Renhai | Copy Takeru's refs (12 images) | 2 |
| 2026-12-07 | Model Type 055 Renhai | Fable 5.2 design spec (hull stations, flush square Dragon Eye, not-a-Burke guard, sockets, roll-up hangars) | 22 |
| 2026-12-07 | Model Type 055 Renhai | Blender build scripts: hull, flush tower, mast, wells, hangars, roll-up doors, VLS 64+48, 7 sockets, capture mode, markings | 21 |
| 2026-12-07 | Model Type 055 Renhai | First full build (textures, preview AO, far LOD, BC7 install) | 6 |
| 2026-12-07 | Model Type 055 Renhai | PC capture rc1 + pull; merge main (Gemini mounts) | 16 |
| 2026-12-07 | Model Type 055 Renhai | Critic round 1 (Fable, close) + fixes + rebuild | 17 |
| 2026-12-07 | Model Type 055 Renhai | PC capture rc2 (Gemini mounts fitted) + pull | 8 |
| 2026-12-07 | Model Type 055 Renhai | Critic round 2 (Fable, close) + fixes | 5 |
| 2026-12-07 | Model Type 055 Renhai | PC final build (OptiX AO 4096/64, 16 min) + capture rc3 + FPS, pull and commit assets | 30 |
| 2026-12-07 | Model Type 055 Renhai | Incremental builds: bakecache.py (per-part AO re-bake, UV2 cache), texgen skip, docs | 27 |
| 2026-12-07 | Model Type 071 Yuzhao | Refs + Fable design spec + layout card (808 model) | 18 |
| 2026-12-07 | Model Type 071 Yuzhao | Blender build: hull, well deck + gate rig, roll-up hangar doors, fittings, sockets, test modes, helo, markings | 29 |
| 2026-12-07 | Model Type 071 Yuzhao | PC round yz1 (full bake 4096/64 7.3 min + captures) | 19 |
| 2026-12-07 | Model Type 071 Yuzhao | Critic round 1 (Fable, not yet) + fixes incl. ocean dry-volume mask for the well | 18 |
| 2026-12-07 | Model Type 071 Yuzhao | Fit Takeru's modules (ak176, ak630, type726_18, mr123, kolonka1) + PC rounds yz2/yz3 | 28 |
| 2026-12-07 | Model Type 071 Yuzhao | Critic round 2 (Fable, close) + fixes (wrong-UID .import files, rings, domes, crane, mast, 01 deck, hull tone) | 11 |
| 2026-12-07 | Model Type 071 Yuzhao | PC rounds yz4/yz5 (incremental bakes 5.5 / 2.7 min) | 12 |
| 2026-12-07 | Model Type 071 Yuzhao | Hangar-top fixes (lattice jib, outer face material) + PC yz6 (21 s bake) + captures + FPS | 17 |
| 2026-12-07 | Model Type 052D Luyang III | Permissions up front, refs, Fable spec, Blender build (hull, superstructure, roll-up hangar door, boat bays, torpedo doors, sockets), textures, cloud preview, capture mode, markings | 36 |
| 2026-12-07 | Model Type 052D Luyang III | PC round ly1 (full bake 13.7 min, sweep, import, 21 captures) | 18 |
| 2026-12-07 | Model Type 052D Luyang III | Critic round 1 (Fable, close) + fixes (arrays, whip, paint, mast detail, RHIB, bow number, flight deck) | 14 |
| 2026-12-07 | Model Type 052D Luyang III | PC round ly2 (bake 9.5 min, captures) | 13 |
| 2026-12-07 | Model Type 052D Luyang III | Critic round 2 (Fable, close) + fixes (side fairings, ridge roof, darker decks, framed arrays) | 11 |
| 2026-12-07 | Model Type 052D Luyang III | bakecache per-cell change detection (cloud test: 6 of 158 parts re-baked) | 4 |
| 2026-12-08 | Model Type 052D Luyang III | Paused overnight on a PC .import file conflict (Takeru's OK at 5:34 AM PT); not counted | 0 |
| 2026-12-08 | Model Type 052D Luyang III | PC round ly3 (bake 9.5 min, captures, FPS) + report | 14 |
| 2026-12-08 | Model Type 056A Jiangdao II | Permissions, refs (13), Fable spec | 15 |
| 2026-12-08 | Model Type 056A Jiangdao II | Blender build (hull, superstructure, torpedo shutters + bays + hull flaps, sockets), textures, cloud preview, capture mode, markings, registry | 27 |
| 2026-12-08 | Model Type 056A Jiangdao II | PC round jd1 (full bake 6.3 min, import, 18 captures) + staging/review | 25 |
| 2026-12-08 | Model Type 056A Jiangdao II | Critic round 1 (Fable, not yet) + fixes (funnel, bridge panes, aft fins, bulkhead, plate dishing, tube mounts) | 28 |
| 2026-12-08 | Model Type 056A Jiangdao II | PC round jd2 (bake 4.9 min, captures) | 12 |
| 2026-12-08 | Model Type 056A Jiangdao II | Critic round 2 (Fable, close) + fixes (stern material-rule bug on the bow, dishing 40%, windows, mast, halyards, transom) | 10 |
| 2026-12-08 | Model Type 056A Jiangdao II | PC round jd3 (bake 4.3 min + texgen fix, captures, FPS) | 20 |
| 2026-12-08 | Model Type 056A Jiangdao II | Workflow write-up, build.sh texgen-hash fix, report | 12 |
| 2026-12-08 | Model Type 056A Jiangdao II | Mount paint matched to host ship (ModelRig runtime retone), PC on/off captures on 5 ships + mounts | 35 |
| 2026-12-08 | Model CCG Shucha II cutter | Refs (12), web check, Fable spec, beam decision card | 12 |
| 2026-12-08 | Model CCG Shucha II cutter | Blender build (hull, superstructure, fittings, shutter, monitors), CJK livery masks, textures, cloud preview, capture/FPS modes | 23 |
| 2026-12-08 | Model CCG Shucha II cutter | PC round sh1 (full bake 5.9 min, import, 17 captures) + staging | 19 |
| 2026-12-08 | Model CCG Shucha II cutter | Critic round 1 (Fable, close) + fixes (plating, deck green, bridge panes, funnel top, crest, lifeboats, rails, lettering, helipad) | 13 |
| 2026-12-08 | Model CCG Shucha II cutter | PC round sh2 (bake 4.4 min, import 7.6 min, captures) | 25 |
| 2026-12-08 | Model CCG Shucha II cutter | Critic round 2 (Fable, close) + fixes (bridge sign, glass, lifeboat colour, port RHIB, slope material) | 8 |
| 2026-12-08 | Model CCG Shucha II cutter | PC round sh3 (bake, captures, FPS) + sign/roof-lip fix + sh4 check | 30 |
| 2026-12-08 | Model CCG Shucha II cutter | Workflow write-up, time log, report | 10 |
| 2026-12-08 | Model CCG Shucha II cutter | Hull number moved from baked texture to markings registry (NumberSlant, ccg style, shucha layout) + PC sh5 check | 25 |
| 2026-12-08 | Model CCG Shucha II cutter | Side bay rescue boat: Fable research, deeper bay + 7 m boat, PC sh6 (full 5.3 min bake, atlas overflow) + bakecache smaller-tile fix | 55 |
| 2026-12-08 | Model USS Zumwalt DDG-1000 | Refs (13), Fable spec, Blender build (tumblehome loft, sonar dome, deckhouse, hangar + roll-up door, PVLS, boat bay), textures, game modes, helo hangar, markings | 33 |
| 2026-12-08 | Model USS Zumwalt DDG-1000 | PC round zw1 (bake 3.5 min, import, 20 captures; waited ~35 min for Remote Control approval first) | 14 |
| 2026-12-08 | Model USS Zumwalt DDG-1000 | Critic round 1 (Fable, close) + fixes (helo clipping door, buttresses, fascia, tiles, hull grid, windows, decks, PVLS fillers, stern seam) | 6 |
| 2026-12-08 | Model USS Zumwalt DDG-1000 | PC round zw2 (bake 2.7 min, captures) | 15 |
| 2026-12-08 | Model USS Zumwalt DDG-1000 | Critic round 2 (Fable, close) + fixes (paint tone, bridge band conformed to facets, door, hangar light, RHIB, deck blocks, roof arcs) | 11 |
| 2026-12-08 | Model USS Zumwalt DDG-1000 | PC round zw3 (bake 3.2 min, import, captures, FPS) + BC7 import fix | 16 |
| 2026-12-08 | Model USS Zumwalt DDG-1000 | Workflow write-up, time log, report | 10 |
| 2026-12-08 | Stop PC permission prompts for captures | Docs research, cause finding, allow-list + capture/push scripts, workflow write-up | 6 |
| 2026-12-08 | Stop PC permission prompts for captures | PC install (RC copy of scripts, checks) + doc update | 8 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Design spec (Fable), refs, build ship blast tiers, underwater blasts, splashes, water sprite shader, sea foam | 27 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | PC rounds b1-b2 + underwater fall-back fix + critic 1 (Fable) + billowing spray mass | 24 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Critic 2 (Fable) + fixes (fireball core, foam plate, U2 billow, splash skirt) + PC rounds b3-b4 | 19 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Red smoke patches, off-screen A/B, PC round b5 (incl. waiting for upload OK) | 28 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Smoke flicker hunt: PC rounds b6-b11, tint/log tooling, fresh-agent review; cause = interpolated atlas frame varying | 48 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Confirm on cleaned build + final captures (b12) + FPS (b13) | 11 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Workflow write-up, time log, report page | 15 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Preload (FxPrewarm) + PC A/B b14 | 22 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Six-way smoke pipeline: Blender Mantaflow + 6-way Cycles bake script, atlas packer, fx_smoke6 shader, switch, cloud --fake tests (Mantaflow broken in pip bpy) | 48 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Big-blast stall hunt: spawn/spike/stall logging, FX_PROFILE, PC rounds b15-b20; causes = per-hole stencil shader compiles + scorch ray cost | 45 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Six-way smoke look iterations b15-b22 (PC bakes 3-13 min each), 2 Fable critic passes | 95 |
| 2026-12-08 | Bigger explosions (blast tiers, underwater, splashes) | Six-way smoke rounds b25-b31: framing, fire timing, card size, early orange, card-edge rings | 120 |
| 2026-12-09 | Bigger explosions (blast tiers, underwater, splashes) | Repeat-blast hitch: probe, bisect, staggered burst (b32-b37) | 95 |
| 2026-12-09 | Bigger explosions (blast tiers, underwater, splashes) | Smoke hybrid (old detail + six-way light) and debris flicker fix (b37-b41) | 50 |
| 2026-12-09 | Let Claude see inside the running game | Looked for an existing Godot MCP (none fit), built in-game dev listener + stdio bridge (launch, time-out, log, build, 14 game tools), .mcp.json, allow-list entry, cloud test on a small test scene (full import too slow in the cloud), workflow write-up | 27 |
| 2026-12-09 | Let Claude see inside the running game | PC install (checkout + build in the capture folder) and test round mcp1 with the naval-game tools; fixes from it (camera follow, error filter, settings scan at load, window size) + cloud re-test | 12 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | Fable spec, Blender model/textures/AO/LOD, PlaningCraft, spray, fine wake layer, test modes (11:52 AM-12:20 PM PT) | 28 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | PC js1 round (waited ~60 min for Allow), review, heave/spray/slick/framing fixes | 75 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | PC js2, Fable critic 1 ("not yet"), fixes: linear slick read, glassier spray, flag UVs, speed diagnostics | 67 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | Capture prompts: capture-run.ps1 -Branch/-Import + quoted log, doc; js3 | 30 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | js3 review, emitter smear fix; waiting on script install | 78 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | js4-js6: 15 m launch cap, 50 m turn circle, avoidance radius, FPS spawn, -Import lesson | 44 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | Fable critic 2 run on the PC (images stay there), fixes: sideways-displaced surface for hull + fine wake, slick, spray | 37 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | js7-js9 + FPS with per-system timing: staggered wake rebuild (5 -> 2 ms), V wake angle/width fix, main merge | 45 |
| 2026-12-09 | IRGCN jet ski placeholder + high-speed wake | js10 V-line check via game MCP live settings (no branch switch), report page | 25 |
| 2026-12-09 | Show keel-break from underwater blast | Read code, Fable spec, build r1 (per-mesh skinning, motion, water, settings, torpedo/mine hooks, test mode) | 15 |
| 2026-12-09 | Show keel-break from underwater blast | PC round k1 (captures 1.5 min; ~8 min waiting for Allow) | 10 |
| 2026-12-09 | Show keel-break from underwater blast | Critic round 1 (Fable) + fixes r2 (station bones, prewarm, tears, spray, boil, plume) | 15 |
| 2026-12-09 | Show keel-break from underwater blast | PC round k2 (run 2 min; ~65 min waiting for Allow) | 3 |
| 2026-12-09 | Show keel-break from underwater blast | Critic round 2 (Fable) + fixes r3, KEEL_FPS mode | 12 |
| 2026-12-09 | Show keel-break from underwater blast | PC round k3 (captures + FPS, 3 runs 2.2 min) | 5 |
| 2026-12-09 | Show keel-break from underwater blast | Workflow write-up, time log, report page | 12 |
| 2026-12-09 | Build maritime militia water-cannon ship | Fable design spec from 2 refs + published FT-18 data | 6 |
| 2026-12-09 | Build maritime militia water-cannon ship | Blender build (hull, house, fittings, rig, sockets), markings, sweep/geom checks, camera fit to ref1, cloud preview | 33 |
| 2026-12-09 | Build maritime militia water-cannon ship | PC round mm1 (full bake 5.3 min, import 6 min, 14 shots) | 22 |
| 2026-12-09 | Build maritime militia water-cannon ship | Critic round 1 (Fable, "close") + fixes (sea masks, white, crane, glass, flag UV, tyres) | 10 |
| 2026-12-09 | Build maritime militia water-cannon ship | PC round mm2 (incremental bake 3.1 min, captures) | 15 |
| 2026-12-09 | Build maritime militia water-cannon ship | Critic round 2 (Fable, "close") + texture fixes | 5 |
| 2026-12-09 | Build maritime militia water-cannon ship | PC round mm3 (cached AO 33 s, captures, FPS) | 11 |
| 2026-12-09 | Build maritime militia water-cannon ship | Workflow write-up, time log, assets commit, report page | 12 |
| 2026-12-10 | Militia critic pass 3 (Takeru: primitives, flat textures) | Fable critic 3 + remodel (funnels, doors, windows, crane, hatches, bitts, liferafts, vent, locker, mast, bevels) + new grime.py/weather.py weathering atlas + ModelRig detail layer, cloud previews | 21 |
| 2026-12-10 | Militia critic pass 3 | PC round mm4 (full bake 5.9 min, import 6.6 min, captures + GRIME=0 A/B) | 17 |
| 2026-12-10 | Militia critic pass 3 | Fable critic check on mm4 ("close") + fixes (rust hue/density, house/deck grime, soot fall, portholes, cabinets, float racks, name-board frames, vent, casing crown) | 8 |
| 2026-12-10 | Militia critic pass 3 | PC round mm5 (full bake 5.7 min, captures) | 12 |
| 2026-12-10 | Militia critic pass 3 | Assets commit, weathering write-up, time log, report | 10 |
| 2026-12-10 | Militia critic pass 3 | PC FPS check mm5fps (release, on/off/on: +1.0 ms close and RTS, 0 far) | 6 |
| 2026-12-10 | Build a standard ship test scene | Read workflows, game MCP, 11 per-ship capture modes (11:19-11:22 AM PT) | 3 |
| 2026-12-10 | Build a standard ship test scene | ShipReview runner (standard/ref/detail/rig sets, side-by-side, overlay, sheets) + 11 class JSONs converted from the old modes, old modes removed/aliased | 7 |
| 2026-12-10 | Build a standard ship test scene | --capture-review mode, game_ship_review MCP tool, cloud .NET install, build, box-ship test scene (PASS), MCP end-to-end test | 6 |
| 2026-12-10 | Build a standard ship test scene | Workflow write-up (ship-review.md), ship workflow + game-mcp + README updates, time log | 3 |
| 2026-12-10 | Build a standard ship test scene | PC round sr1 via RC (Zumwalt, DDG, militia; 5-8 s per review, ~40 s per launch; reimport needed after branch switch) (11:52 AM-12:03 PM PT) | 11 |
| 2026-12-10 | Build a standard ship test scene | sr1 fixes: DDG ref3/ref9 sides, ref pose tuning, wider rig shots, doc lesson, cloud test rerun | 4 |
| 2026-12-10 | Part damage (parts off) | Fable design spec from written damage accounts | 3 |
| 2026-12-10 | Part damage (parts off) | Build catalogue, MeshSplit, masts, antennas/mounts, debris, settings, self-test (cloud) | 46 |
| 2026-12-10 | Part damage (parts off) | PC round pd1 (054B, FX on/off) | 7 |
| 2026-12-10 | Part damage (parts off) | Critic pass 1 + director + fixes (tear region, over-side, reaches, slide-off, float flat, PARTS_SHIP) | 14 |
| 2026-12-10 | Part damage (parts off) | PC round pd2 (054B, DDG) | 6 |
| 2026-12-10 | Part damage (parts off) | Critic pass 2 + fixes (landing direction, tear colour, radar settle) | 13 |
| 2026-12-10 | Part damage (parts off) | PC round pd3 + radar settle fix (vertex covariance) + self-test check | 18 |
| 2026-12-10 | Part damage (parts off) | Mast break off the hit frame (worker cut, one-frame swap, sweep per frame) | 14 |
| 2026-12-10 | Part damage (parts off) | PC rounds pd4/pd5 via naval-game MCP, tear lighting fix | 15 |
| 2026-12-10 | Part damage (bending) | phase 2 bending code: rail lean, whip kink, barrel bend, plating dent job, self-test | 25 |
| 2026-12-10 | Part damage (bending) | PC rounds pd7-pd13 via naval-game MCP (7 rounds, ~5 min each incl. one prompt each for pd7-pd9) | 35 |
| 2026-12-10 | Part damage (bending) | critic passes 1+2 run on the PC (Fable), director + fixes (stanchion angles, hull dents, sliced barrel bend, review shots) | 20 |
| 2026-12-10 | Part damage (bending) | dent crack hunt: crack counter in self-test; root causes = reversed winding (dents pushed outward) + refine depth cap | 15 |
| 2026-12-10 | Part damage (bending) | phase 2 report page + time log/docs | 8 |
| 2026-12-10 | Part damage (heat) | aluminium/composite superstructure check (web) | 6 |
| 2026-12-10 | Part damage (heat) | phase 3 heat code: overlay shader, fire following, steel buckle, aluminium sag/slump, review run, self-test | 30 |
| 2026-12-10 | Part damage (heat) | PC rounds hx1-hx5 via naval-game MCP (one RC session, no prompts) | 30 |
| 2026-12-10 | Part damage (heat) | critic passes 1+2 on the PC + director; fixes (dead fire, scorch size, stencil, materials, debris on steep faces) | 25 |
| 2026-12-10 | Part damage (heat follow-up) | spike hunt: spike log in heat run, FrameProbe notes, heat setup into prewarm, fragments/effects staggered on every tier | 30 |
| 2026-12-10 | Part damage (heat follow-up) | look fixes: dent edge memo (25 s -> 7.5 s), soot streak plane (Zumwalt rain), oxide, Mk 53 rest-on-structure (LCS floating launchers) | 25 |
| 2026-12-10 | Part damage (heat follow-up) | PC rounds hx6-hx10 (one RC session) + report update | 45 |
| 2026-12-10 | Let Claude drive Blender on the PC | Checked existing Blender MCPs (official Blender Lab, community; neither fit), built Blender listener + C# stdio bridge (13 tools, ship build jobs, idle close with autosave), cloud test incl. a jet ski build job, workflow write-up | 10 |
| 2026-12-10 | Let Claude drive Blender on the PC | PC install (checkout + build) and folder hand-back while Takeru was out | 6 |
| 2026-12-10 | Let Claude drive Blender on the PC | PC round r1: militia GPU build 2.1 min (cache hit), window, view, screenshots, render, exec, sweep check, autosave | 8 |
| 2026-12-10 | Let Claude drive Blender on the PC | Fixes from r1 (fit-to-frame framing, auto lighting, glTF preview, reload after build, shader-compile wait, string args) + cloud re-test | 13 |
| 2026-12-10 | Let Claude drive Blender on the PC | Locked bridge dll move-aside (both bridges), PC round r2 (install + all checks passed), small fixes (viewport sensor, light contrast, glTF selection) | 14 |
| 2026-12-10 | Build the T-AOE logistics ship | Refs copied, Fable 5.2 design spec | 7 |
| 2026-12-10 | Build the T-AOE logistics ship | Cloud Blender build (hull, superstructure, 2-bay roll-up hangar, kingposts, fuel rigs, padeyes, booms, davits, VERTREP deck/hooks), sweep + geom checks, mount files, markings, review class, --taoe slot, helo hangar | 17 |
| 2026-12-10 | Build the T-AOE logistics ship | PC round tr1 (full GPU bake 16 min, review 48 shots) | 25 |
| 2026-12-10 | Build the T-AOE logistics ship | Critic pass 1 (Fable) + director, fixes (telescoping outriggers with plumb hose trolleys, hoses, decks, stern pockets, anchors, rust, wall detail), nested-rig sweep check | 14 |
| 2026-12-10 | Build the T-AOE logistics ship | PC round tr2 (bake 10.8 min, review) | 23 |
| 2026-12-10 | Build the T-AOE logistics ship | Ship review isolation (traffic through the hull), ref poses, PC round tr3 (cache hit) | 20 |
| 2026-12-10 | Build the T-AOE logistics ship | Critic pass 2 (Fable) + director, fixes (hull side crease at sheer steps, values, pipe runs, roof), workflow write-up | 12 |
| 2026-12-10 | Build the T-AOE logistics ship | PC round tr4 (blender_build 8.5 min, final review, FPS check), final report page | 22 |
| 2026-12-11 | Speed up PC capture rounds | Measured the per-round .import churn (stash diffs read on the PC), tools/godot_imports.py (complete .import files, checked 411/411 against Godot's PC output), 315 files completed, .gitattributes, docs | 8 |
| 2026-12-11 | Speed up PC capture rounds | PC: capture2 worktree, cache seed, build, two timed imports (found 329 never-committed generated files + 11 re-assigned uids) | 8 |
| 2026-12-11 | Speed up PC capture rounds | Pulled Godot's generated files from capture2, uid check over .uid files too, migration list, commit | 11 |
| 2026-12-11 | Speed up PC capture rounds | PC re-test after Takeru's OK: exclude list, checkout, two imports + build all left capture2 clean (0 changed, 0 untracked) | 10 |
| 2026-12-11 | Run critic passes on the PC | Read workflows, designed PC critic: visual-critic agent (Fable), pc-critic skill, ship/visual bars, findings format, brief template, doc updates | 4 |
| 2026-12-11 | Run critic passes on the PC | PC round pc1 on capture2: T-AOE review + critic pass 1 (Fable) + director on the PC, 7 findings kept, no prompts | 5 |
| 2026-12-11 | Run critic passes on the PC | Lessons, time log, report | 2 |
| 2026-12-11 | Add automatic pre-merge checks | premerge_check.py (in-memory merge, build of merged tree, refs/.import/.uid, imports) + gltf_checks.py (BC7, AO, far LOD, tris, coplanar, gaps, wet), budgets | 15 |
| 2026-12-11 | Add automatic pre-merge checks | Tests: 46345ae replay, synthetic 7-fault branch, T-AOE replay, baseline of 164 models on main (3 runs, coplanar/GLB fixes) | 13 |
| 2026-12-11 | Add automatic pre-merge checks | Workflow doc, README + ship workflow lines, time log | 5 |
| 2026-12-10 | Build the shared ship kit | Survey of 10 ship build folders + workflow docs (identical helpers, finish.py diff) | 6 |
| 2026-12-10 | Build the shared ship kit | Kit code: geo, hullform, fittings, post, finish from shipcfg, materials resolver, texlib, weathering preset, run_all, build/install, checks | 14 |
| 2026-12-10 | Build the shared ship kit | T-AOE port + cloud A/B builds (old vs kit, 8.5 min each in parallel with coding): byte-identical | 6 |
| 2026-12-10 | Build the shared ship kit | Texture library/decal slots, pinning + records for every ship (69 Nano Banana maps), install line in all build.sh | 5 |
| 2026-12-10 | Build the shared ship kit | new_ship.py scaffold, cloud dry run (1 min build, gltf/sweep/geom checks, library + pin tests), docs | 8 |
| 2026-12-10 | Build the shared ship kit | PC round kit1 on capture2 (build, import 9, taoe GPU bake 16.5, ffgx 2.5, reviews 5) | 35 |
| 2026-12-10 | Build the shared ship kit | Fix from kit1 (baked AO/grime out of the record), test ship removed, pre-merge check, report | 8 |
| 2026-12-11 | Build the orange test boat | Refs + Fable design spec, own hull loft/collar on the ship kit, deck, console, outboards, rig, game hooks (PlaningCraft, scenario, review class), cloud build/checks | 25 |
| 2026-12-11 | Build the orange test boat | PC round tb1 on capture2 (compile, GPU bake 1.9, review 25 shots, live look) + critic pass 1 | 8 |
| 2026-12-11 | Build the orange test boat | Fixes from critic 1 (review planing spawn, sea masks, colour, console + hoop, cowl split/leg, review clamp) | 8 |
| 2026-12-11 | Build the orange test boat | PC round tb2 (GPU bake 1.2, review 26, K1 shader A/B) + critic pass 2 | 12 |
| 2026-12-11 | Build the orange test boat | Fixes from critic 2 (teleport launch in PlaningCraft, windscreen, floor, decal UV check renders) | 10 |
| 2026-12-11 | Build the orange test boat | PC rounds tb3 (ride-height trace, mask A/B) and tb4 (smear A/B, FPS check, final shots) + mask/review-heave fixes | 11 |
| 2026-12-11 | Build the orange test boat | Boat leftovers: launch margin by speed, wave pitch about the middle (measured 10 Hz on PC, rounds tb5-tb7), shot re-aims, report update | 45 |
| 2026-12-11 | Build the Type 815 spy ship model | Refs: cloud blocked, PC round 0 downloaded 29 previews + pushed (after Takeru's card); ship-kit scaffold | 10 |
| 2026-12-11 | Build the Type 815 spy ship model | Fable 5.2 design spec from the previews (815G layout) | 6 |
| 2026-12-11 | Build the Type 815 spy ship model | Cloud Blender build: loft + pierced_wall slots/transom, houses, bridge, mast, funnels, 6 radomes, fittings, texgen, markings, review class, geom/sweep checks | 18 |
| 2026-12-11 | Build the Type 815 spy ship model | PC round t1 (compile, GPU bake 6.1 min, review 28 shots) + critic pass 1 (Fable, 6 kept) | 12 |
| 2026-12-11 | Build the Type 815 spy ship model | Fixes from critic 1 (radome value/seams, decks, mast truss + yards, window frames, doors, glass) | 8 |
| 2026-12-11 | Build the Type 815 spy ship model | PC round t2 (bake 6.5 min, review) + critic pass 2 (Fable, 3 kept) | 10 |
| 2026-12-11 | Build the Type 815 spy ship model | Fixes from critic 2 (radome seam mask bug, plinth), premerge geometry items, workflow write-up | 12 |
| 2026-12-11 | Build the Type 815 spy ship model | PC rounds t3 (bake, final review, report shots, FPS) and t4 (bake) | 18 |
| 2026-12-11 | Build the Type 815 spy ship model | Untrack build output, premerge check, report page | 10 |
| 2026-12-11 | Build the Type 072-III landing ship | PC round 0: download TurboSquid previews + 13 photos (proxy blocks them in the cloud) | 14 |
| 2026-12-11 | Build the Type 072-III landing ship | Fable spec, kit scaffold, hull + bmesh bow opening, doors/ramp, hold, stern door/dock, super, fittings, Ballast/wet-mask/interior rig hooks, review JSON, registry | 40 |
| 2026-12-11 | Build the Type 072-III landing ship | PC round r1 (compile, GPU bake 7.0 min, review, rig checks) + critic pass 1 (Fable, 10 kept) | 16 |
| 2026-12-11 | Build the Type 072-III landing ship | Fixes from critic 1 (paint, door seam, deck gear, cranes, radome, masts, boats, portholes, galleries, ramp, transom corners) | 8 |
| 2026-12-11 | Build the Type 072-III landing ship | PC round r2 (bake 5.7 min, review) + critic pass 2 (Fable, 11 kept) | 23 |
| 2026-12-11 | Build the Type 072-III landing ship | Fixes from critic 2 (plane-trimmed door shells, bow number, decks, ramp, transom recess) + workflow write-up | 3 |
| 2026-12-11 | Build the Type 072-III landing ship | PC round r3 (bake 3.7 min, final review, FPS) | 8 |
| 2026-12-11 | Build the Type 072-III landing ship | r3 fixes (soffit zigzag, helideck text) + premerge coplanar fixes | 4 |
| 2026-12-11 | Build the Type 072-III landing ship | PC round r4 (bake 4.4 min, bow/helideck check, reference .import) | 19 |
| 2026-12-11 | Build the Type 072-III landing ship | Helideck text measured + fixed in cloud, premerge gap fixes | 6 |
| 2026-12-11 | Build the Type 072-III landing ship | PC round r5 after allow-list install (bake 5.0 min, 0 prompts) | 7 |
| 2026-12-11 | Build the Type 072-III landing ship | Premerge check (PASS), time log, report page | 12 |
| 2026-12-11 | Cut PC permission prompts for good | Read permission setup, workflows and Claude Code permission/auto-mode docs; list every PC round step; found cause (script rules dropped in auto mode, ask rules on commit/push) | 4 |
| 2026-12-11 | Cut PC permission prompts for good | Consolidated settings.local.json (allow/ask/deny for Bash + PowerShell), rule-matching check of 35 commands, pc-capture-permissions.md rewrite, brief templates in 4 docs, README line | 5 |
| 2026-12-11 | Build the Ticonderoga cruiser model | Identify ship, PC copies refs + fetches 20 Navy photos (card), sort/convert refs | 30 |
| 2026-12-11 | Build the Ticonderoga cruiser model | Fable spec + photo checks, kit scaffold, hull/super/fittings build, textures, markings, registry, review class | 30 |
| 2026-12-11 | Build the Ticonderoga cruiser model | PC round r1 (bake 12.4 min, review, critic pass 1) | 15 |
| 2026-12-11 | Build the Ticonderoga cruiser model | Fix critic r1 (10 kept) | 10 |
| 2026-12-11 | Build the Ticonderoga cruiser model | Takeru in-game report: measure (new CHAIN check), leaning-block chamfer fix, floating parts, domes/towers/funnels | 22 |
| 2026-12-11 | Build the Ticonderoga cruiser model | PC round r3 (bake 8.3 min, review, critic pass 2) + fix 5 kept findings | 20 |
| 2026-12-11 | Build the Ticonderoga cruiser model | Workflow write-up, PC round r4 (bake 7.3 min, review, FPS), premerge PASS, time log | 15 |
| 2026-12-12 | Build the Ticonderoga cruiser model | Takeru's 6 report comments: new CLIP check in geom_check, fixed foremast/domes/rafts/rails/stairs/cupola, PC r5 bake + close shots | 35 |
| 2026-12-12 | Build the Ticonderoga cruiser model | Sponson brackets (PC r6), premerge coplanar fix (PC r7), report update | 20 |
| 2026-12-12 | Build the Ticonderoga cruiser model | Takeru 'still a huge mess': foremast area rebuilt from photos (lattice-base pole, SPQ-9B, roof kit, matte domes), PC r8-r10 + FPS, report | 30 |
