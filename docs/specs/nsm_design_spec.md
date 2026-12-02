# Naval Strike Missile (NSM): Design Spec

Scope: missile model, launch, flight, impact, rendering budget, reviewer checks. No code.
Units: 1 Godot unit = 1 m. Times are seconds from ignition (T+) or from impact (I+).
Numbers marked *estimate* are not confirmed by public data and are tuning starting points.
References: `docs/reference/nsm/ref1_nsm_launch_frigate.jpg` (launch), `ref2_defilade_explosions_topdown.jpg`
and `ref3_defilade_smoke_columns.jpg` (impact quality bar).

## 0. Public data used

| Item | Value |
|---|---|
| Length with booster | 3.96 m |
| Wingspan deployed / folded | 1.36 m / about 0.70 m |
| Launch mass / mass after booster drop | 407 kg / about 345 kg (*estimate*) |
| Warhead | 120-125 kg class, titanium-cased blast-fragmentation, delay fuze (detonates inside the hull) |
| Propulsion | Solid rocket booster (jettisoned), then small turbojet sustainer (TRI-40 class) |
| Speed | High subsonic, Mach 0.7-0.9. Use 290 m/s cruise |
| Range | More than 185 km |
| Guidance | INS/GPS + terrain reference midcourse, waypoint capable, imaging IR seeker (passive), sea-skimming with random terminal manoeuvres |
| Booster burn time, climb height, separation range | Not published. All values in section 3 are *estimates* |

## 1. Missile model

Overall: a faceted, chined, composite body. It must not read as a round tube with fins.

| Form | Description | Size |
|---|---|---|
| Body | Hexagonal / flattened trapezoid cross-section: flat belly, flat top, sloped side facets meeting at a hard chine line that runs nose to tail. Constant section over the middle 60% | 3.05 m long (*estimate*), 0.42 m wide at chine, 0.36 m tall (*estimate*) |
| Nose | Faceted wedge that tapers to a blunt tip, ending in a flat multi-pane IR seeker window (dark, glossy, slight amber-purple coating tint) angled slightly down | 0.55 m long, window 0.16 m across |
| Wings | Two mid-body wings mounted on the upper side facets, short-span trapezoid with swept leading edge. Folded: rotated flat against/over the body top, tips towards the tail. Deployed: sweep out to 1.36 m span with about 5 degrees anhedral (*estimate*) | Root chord 0.50 m, tip chord 0.25 m, thickness 0.025 m |
| Tail fins | Four fins in an X arrangement at the rear of the body, folding sideways to fit the canister, spring out at exit | Each 0.30 m span, 0.28 m root chord |
| Air intake | Ventral intake, flush chin-scoop shape set into the flat belly about 60% back, faceted lips, dark inside. Covered by a flush plate during boost (plate ejects at turbojet start) | 0.22 m wide, 0.10 m tall, 0.35 m long ramp |
| Sustainer exhaust | Small round turbojet nozzle recessed in the tail, hidden by the booster until separation | 0.14 m diameter |
| Booster | Round cylinder, clearly a different part from the faceted body. Four small fixed cruciform fins at its rear, single nozzle | 0.90 m long, 0.34 m diameter (*estimate*), fins 0.14 m span, nozzle exit 0.20 m |
| Booster interface | Short faceted-to-round adapter ring with a visible clamp band and 2 mm gap line. This is the separation plane | 0.06 m long ring |

Materials (real-texture PBR, 2048 px set for missile, 1024 px for booster):
- Body paint: matt light grey (about sRGB 150/155/158), roughness 0.65. Slightly darker radar-absorbent grey patch bands on nose and leading edges.
- Markings: small black stencil text blocks (lot/serial placeholders, not real numbers), thin yellow and brown ordnance bands near the warhead and motor sections, red "remove before flight" outline boxes, hoist-point triangles.
- Booster casing: bare/painted metal, off-white to pale grey, roughness 0.45, with a darker steel nozzle (roughness 0.35, heat-blued inner lip).
- Seeker window: roughness 0.08, dark with coating tint.
- Normal map detail: panel lines, access hatches, fastener rows along the chine, clamp band, wing hinge fairings, intake cover seam. Do not model these as geometry.
- Roughness map detail: handling scuffs, glossier hatch edges, matt soot gradient behind the booster ring (used after launch).
- Emissive mask: booster nozzle inner wall (orange during burn), sustainer nozzle (dull orange 0.3 intensity in cruise).

Attach points (empty nodes): `booster_nozzle` (flame, smoke, light), `sustainer_exhaust` (heat shimmer, faint trail),
`sep_plane` (separation puff), `wing_l/wing_r` hinges, `intake_cover`, `nose_tip` (impact origin).

Polycount: LOD0 about 6,000 tris (within 150 m). LOD1 about 1,500 tris (150-600 m). Far LOD (beyond 600 m): 120-tri
faceted wedge with wings, no texture detail, plus a constant-screen-size minimum of about 2 px so the missile never
vanishes entirely. At RTS range the trail and glow carry the read, not the mesh.

## 2. Launch sequence

Launcher: 2x2 rack of 0.8 m square, 4 m long canisters at 22 degrees elevation, firing over the side.
Ref1 shows the two things that sell the shot: a bright yellow-white plume about two missile lengths long behind the
missile, and a separate orange fireball venting from the open rear of the canister at the same moment.

| Time | Event |
|---|---|
| T-1.5 to T-0.7 | Front cover of the firing cell hinges open (0.8 s, eased). Rear blast cover is a frangible membrane, no animation |
| T-0.1 | Thin grey wisp from the muzzle (igniter), 6 particles |
| T+0.00 | Ignition. Rear membrane bursts: 12 small light-grey fragment sprites thrown rearward at 20-40 m/s. Light flash starts |
| T+0.00 to 0.35 | Missile travels down the canister (exits at about 25 m/s, *estimate*). Flame and smoke jet out of the REAR: backblast tongue 5-7 m long, 1.5 m wide, yellow-white core (about 2,800 K look) shading to deep orange and then sooty brown at the tip. Fire also licks out of the front around the missile |
| T+0.35 | Tail clears the muzzle. Tail fins snap open (0.1 s). Nozzle flame now fully visible |
| T+0.35 to 0.9 | Backblast collapses to rolling orange-brown smoke, 0.5 s decay. Front of the canister keeps exhaling smoke |
| T+0.9 to 4 | Muzzle and rear vent both leak thinning grey smoke |
| T+4 to 30 | Lingering grey cloud (below) |

Flame from the booster nozzle (during the whole burn):
- Core: 0.25 m wide at the nozzle, 3 m long, near-white (HDR about 12-16 emissive) with faint shock-diamond banding in the first 1 m.
- Outer plume: 7-8 m long (about 2 missile lengths, matching ref1), 0.9 m at widest, yellow to orange, flickering at 20-30 Hz, length noise +/- 15%.
- Sparks: 20-30 per second, bright orange alumina flecks, 0.3 s life, falling behind.

Smoke:
- Launch smoke (first 1 s): dense, about 60 m3 building to a 12-15 m wide cloud around the launcher. Colour: warm
  light grey (sRGB 175/170/160) with brown-orange underlighting while the flame is on. Core near the canister is darker (110/105/100).
- Booster trail: white-grey (200/200/195), 0.6 m wide at the nozzle expanding to 5 m after 3 s and 9 m after 10 s, slightly lumpy, never a ruler-straight tube.
- Backblast smoke: darker and browner (120/105/90), thrown 15-20 m rearward across the deck/over the far side, then rises.
- Lingering cloud: after T+4 a grey cloud about 10 m across hovers at the muzzle and rear vent. Opacity falls from 0.6
  to 0 over 25-30 s (visibly "hanging" for the first 10 s). It drifts with the apparent wind (true wind minus ship
  velocity), so on a ship doing 15 m/s it streams aft quickly: scale the drift, do not parent the smoke to the ship.
  Rises at 0.3-0.6 m/s, expands 1.5x over life, turbulence swirl 0.5 m/s.

Light: omni light at the nozzle, colour 1.0/0.72/0.38, energy peak for 0.15 s then steady, range 40 m at ignition,
25 m in flight, with flicker. A second light inside the rear vent for 0.5 s. Flame must light the ship side, deck
and the smoke (ref1: the whole superstructure is orange-lit). At night this light is the main event.

After launch (persistent state):
- Fired cell: cover stays open. Interior swapped to an "empty" material: near-black (albedo 0.03-0.05), roughness 0.9,
  visible rails as faint lighter lines, no emissive. A depth-faked dark interior so it reads as a hole, not a black sticker.
- Scorch: soot decal around the muzzle lip, 0.3 m feathered ring, plus streaks fanning 0.5 m up and outward; the
  frame edge paint goes from grey to brown-black. "Slightly scorched", about 50% opacity, not charcoal.
- Rear: stronger soot fan on the deck/bulkhead behind the rack, 3 m long x 2 m wide, 35% opacity, elongated along the blast axis.
- Scorch accumulates per shot (cells fired next to each other darken the shared frame), capped at 80%.
- Unfired cells keep closed, clean covers. The difference must be readable at 300 m.

## 3. Flight profile

| Phase | Time | Detail |
|---|---|---|
| Boost | T+0 to T+3.0 (*estimate*) | About 8 g average (*estimate*). Leaves at 22 degrees, holds that for 0.8 s, then pitches over smoothly. Speed at burnout about 240 m/s |
| Apex | T+2.5 | 45-50 m above sea (*estimate*; owner asked for "several dozen feet", public footage suggests a few tens of metres) at about 280 m downrange |
| Burnout | T+3.0 | Flame shrinks to nothing over 0.2 s, one last grey puff. Booster trail STOPS here; the end of the thick trail is a clear, clean termination point in the sky |
| Separation | T+3.2, about 400 m downrange (*estimate*) | Clamp releases with a small white puff (8 particles, 1.5 m). Booster drops back and below at 5-8 m/s relative, then tumbles end over end at 1.5-3 rev/s with a slight yaw wobble, trailing a thin grey wisp for 1.5 s. Ballistic fall, splashes about 3-4 s later, 250-400 m further downrange: white splash 4 m high, 3 m wide, foam ring fading in 6 s |
| Wing deploy | T+3.3 to 3.6 | Both wings swing out together over 0.3 s with slight overshoot settle. Small roll wobble (+/- 5 degrees, damped in 0.5 s) |
| Turbojet start | T+3.4 to 4.5 | Intake cover ejects (one small tumbling plate). Brief dark-grey start puff, then faint exhaust |
| Descent | T+3.5 to about T+12 | Shallow glide-slope down (3-5 degrees) to cruise height, flaring smoothly over the last 2 s. No stair-steps. Accelerates to cruise speed |
| Cruise | until terminal | 290 m/s (Mach 0.85). Height 8 m over open sea (*estimate*; real sea-skimming height is roughly 5-10 m and rises with sea state); terrain-following at 30-50 m over land if needed |

Game-scale note: if the map is compressed, scale speed and distances together and keep the times above, since the
launch and separation read is driven by time, not range.

Waypoints and manoeuvre (smoothness rules):
- Fly-by waypoints, never fly-over-then-snap. Start each turn early by d = R * tan(turn_angle / 2), fly a constant-radius arc, roll out on the next leg. Reject or auto-space waypoints closer than 2 * d.
- Lateral limit in cruise: 4 g (radius about 2.1 km at 290 m/s). Terminal limit: 8 g (*estimate*; radius about 1.1 km). Vertical limit: +3 / -1 g in cruise.
- Bank-to-turn: bank angle = atan(lateral g), so about 76 degrees in a 4 g turn. Roll rate capped at 150 degrees/s, roll acceleration capped so entry and exit are eased (S-curve over about 0.6 s). Lateral g ramps in and out over 0.5 s; no instantaneous heading change, ever.
- Final leg: proportional navigation (N = 3-4) against the predicted intercept point, g-limited as above. If the geometry needs more than the g limit, the missile overshoots rather than snapping (a miss looks better than a jerk).
- Altitude changes are filtered (critically damped, time constant about 1.5 s).

Terminal phase (from about 5 km / last 15 s):
- NSM stays low. No large pop-up. Drops to 4-5 m (*estimate*) and flies a random weave: lateral +/- 20-30 m, vertical +/- 3 m, period 2-3 s, randomised per missile so a salvo does not move in sync.
- Weave stops at about 400 m (last 1.4 s). Straight run to the aimpoint: hull side 2-4 m above the waterline. Optional small dip in the final 0.3 s.
- Seeker is passive IR: no radar lock cue should be implied in the HUD design.

Sustainer exhaust look (after booster drop): no flame. Heat shimmer (screen distortion) 3 m long behind the nozzle,
a dull orange nozzle glow visible only from astern and within 200 m, and a very faint thin grey-brown trail
(alpha 0.06-0.10, 0.4 m wide, 2 s life). Over water in sea-skim add a faint surface disturbance streak under the
missile (subtle darkened/roughened line, 1.5 m wide, 3 s fade), no spray rooster-tail.

RTS readability (far camera):
- Boost phase is the big read: a bright point plus a fat white trail arcing up off the ship, visible at 3 km. The trail persists 20-25 s, widens and bends with the wind.
- Cruise is deliberately hard to see, as in reality. Keep it fair: a minimum 2 px missile dot, the faint trail given a minimum screen width of 1 px with alpha floor 0.12 beyond 800 m, and the wake streak. A UI track marker is a separate (HUD) decision.
- Night: nozzle glow point visible from astern at any range (1-2 px, dull orange).

## 4. Impact

Warhead is a 120-125 kg penetrator with delay fuze, so the look is: punch in, then the ship erupts from inside.
Fire and debris vent out of the entry hole and upward through the deck, not a symmetric ball sitting on the surface.

| Time | Element | Detail |
|---|---|---|
| I+0.00 | Entry | Missile disappears into the hull. Spark spray at the hole (40 sparks, 30-60 m/s), 1 m dark entry hole decal with bright torn-metal rim |
| I+0.03 | Flash | White-yellow core, HDR very bright, 12 m across for 2 frames, then 0.1 s falloff. Omni light range 120 m, colour 1.0/0.85/0.6, 0.25 s. Brief bloom spike. Lights the sea and neighbouring ships |
| I+0.03 to 0.6 | Fireball | Grows to 20-24 m diameter in 0.25 s (directional: 60% of volume towards the entry side and upward). Colour shift: white-yellow (0-0.1 s), saturated orange (0.1-0.4 s), deep red laced with black soot (0.4-0.9 s), then mostly black smoke with glowing orange cracks until I+1.8. Lumpy cauliflower surface, as in ref2 |
| I+0.03 to 0.35 | Shock ring | Fast expanding ring on the water: a flattened white mist/ripple band reaching 60 m radius in 0.3 s (decelerating), 2 m wide, alpha 0.5 to 0. In humid weather only: 0.1 s translucent condensation dome to 35 m radius. Subtle; this is a 125 kg warhead, not a nuke |
| I+0.03 to 3 | Debris, large | 8-12 hull-plate chunks, 0.5-2.0 m, launched 20-50 m/s in a cone up and outward from the hit side, tumbling, dark with a bright edge. Splash where they land (1.5-3 m white splashes) |
| I+0.03 to 4 | Smoke-trailing streaks | 14-20 burning fragments on ballistic arcs, 35-90 m/s, reaching 40-120 m out. Each leaves a ribbon: orange-hot for the first 0.3 s, then dark grey-brown, 0.4 m widening to 1.5 m, lasting 5-7 s and bending in the wind. This is the signature Defilade "spiky starburst" (ref2 and ref3): it must be clearly visible top-down as radial streaks with curved tips |
| I+0.03 to 2 | Small debris | 40-60 pieces, 0.1-0.4 m, 30-100 m/s, no trails, short white splashes in a ring 30-100 m out |
| I+0.05 to 1.5 | Sparks | 150-200, white-orange, 40-120 m/s, gravity + drag, 0.5-1.5 s life, stretched along velocity |
| I+0.5 to 10 | Embers | 60-80 slow orange embers drifting up in the smoke, 3-8 s life, flicker |
| I+0.4 onward | Smoke column | See below |
| I+1 onward | Fire on target | See below |

Smoke column (the "billowing dark cloud"):
- Initial burst: black-brown mushroom rising at 12-15 m/s, slowing to 3-4 m/s. Reaches 60 m in 8 s, 150-200 m by 60 s, top spreading to 50-70 m wide.
- Colour: near-black at the base (sRGB 25/22/20) with orange under-lighting from the fire for the first 20 s, grading to dark brown-grey (70/62/55) higher and to mid-grey (120/115/110) at the dispersing top. Lit side must be visibly lighter than the shadow side: lighting is what makes ref3's columns read as volumes.
- Shape: stacked, rolling cauliflower lobes of 4-10 m each with crisp-ish edges at the base, softening with height. Leans and shears with the wind (lean angle roughly atan(wind / rise speed)); the column trails behind a moving ship.
- Duration: heavy output 90 s, then tapering feed for as long as the fire burns. After the source stops, existing smoke takes 40-60 s to thin out. Casts a soft shadow on the sea (blob/projected shadow, 40% darkness).

Fire left burning: 2-4 flame emitters at the entry hole and deck breach, flames 3-6 m tall, orange with dark tips,
flickering point light (range 30 m). Burn duration driven by damage state, minimum 60 s. Hull gets a scorch decal
8-10 m across around the hole, buckled-plate normal decal, and heat glow at the hole rim fading over 20 s.

Waterline hit: add a white water sheet thrown up the hull side, 15-20 m high, 12 m wide, collapsing in 2.5 s, with mist hanging 6 s. Fireball is 30% smaller and steamier (white-grey mixed into the smoke for the first 5 s).

Miss / water impact: no orange fireball. A 0.1 s underwater flash, then a white column 30-40 m high and 12-15 m
wide at the base (rises in 0.6 s, hangs, collapses by 3.5 s), grey-brown smoke core in the middle third, a
spreading foam ring to 40 m radius lasting 15-20 s, spray mist drifting 8 s. About 10 small fragment splashes.

Top-down read versus the Defilade bar:

| Camera range | Must read as |
|---|---|
| 300 m | Individual lobes in fireball and smoke, lit/shadow sides, each trailing streak distinct with a hot head, tumbling plates, sparks, splashes, hull scorch. Comparable density to the large explosion in ref2 |
| 800 m | Bright flash and bloom, orange-to-black fireball, 10+ radial smoke streaks forming the starburst silhouette, rising dark column with visible lean, smoke shadow on the sea |
| 2 km | A flash you notice at the screen edge, a dark column that stands above the horizon line of ships (150 m+ tall, so 15+ px), fire glow point at its base, foam ring or scorch as a contrast spot. Streaks may merge into a fuzzy crown; that is acceptable |

From above, the column is foreshortened, so the top-down read depends on (a) the radial streaks, (b) the lit lobed
top of the cloud and (c) its long shadow on the water. Do not rely on height alone.

## 5. Rendering approach and budget (Godot 4 Forward+)

| Element | Technique | Count per instance |
|---|---|---|
| Booster flame | Two nested mesh cones (core + outer), unshaded additive, scrolling noise with vertex wobble, soft-particle depth fade, fresnel-faded edges. Plus one camera-facing glow sprite | 2 meshes + 1 sprite |
| Backblast tongue | Mesh cone as above for 0.5 s + 8x8 flipbook fire sprites (baked sim, 64 frames) | 20 particles |
| Launch / lingering smoke | GPUParticles3D billboards, 8x8 flipbook from a baked smoke sim, 6-way or rounded-normal lighting so sun direction shades them, soft particles, emissive tint curve for flame under-lighting | 80 at peak, 30 lingering |
| Booster trail | Ribbon/trail mesh for continuity + 40 lumpy smoke billboards along it for breakup; lit, fades by age | 1 ribbon (about 120 segments) + 40 |
| Sustainer trail | Thin alpha ribbon + screen-space distortion quad near the nozzle (disabled beyond 300 m) | 1 ribbon + 1 quad |
| Booster body | Rigid mesh on a scripted ballistic tumble (no physics body), 300 tris | 1 |
| Scorch / soot / entry hole | Decal nodes with albedo + normal + roughness (ORM); cell interior is a material swap | 2-3 decals per fired cell, 3 per hit |
| Flash | Additive sprite + OmniLight3D without shadows + short bloom/exposure kick | 1 + 1 |
| Fireball | 10-14 large billboards from a baked explosion flipbook (8x8, 64 frames, with emissive/temperature channel and motion vectors for frame blending), blackbody colour ramp in shader, rounded normals for the smoke phase | 14 |
| Shock ring | Single expanding ring mesh/decal on the water with scrolling noise alpha | 1 |
| Large debris | 4-5 pre-made chunk meshes (60-150 tris), CPU ballistic, instanced | 12 |
| Trailing streaks | CPU ballistic emitter heads, each with a ribbon trail + 6-8 smoke puffs | 20 ribbons, 150 puffs |
| Small debris / sparks / embers | GPUParticles3D, velocity-stretched quads, additive for sparks | 60 / 200 / 80 |
| Smoke column | 6-way-lit flipbook billboards, large (4-14 m), slow, sorted, with wind force field; optional 1-2 low-res volumetric FogVolume puffs at the base on high settings | 120 at peak, 60 sustained |
| Target fire | Fire flipbook sprites + 1 flickering light | 30 per emitter |
| Water splash / foam | Flipbook splash sprites + foam decal on the sea shader | 25 + 1 decal |

Shared assets: one 4096 px smoke atlas, one 4096 px explosion atlas, one 2048 px fire atlas, one noise set. All
missiles and impacts share materials so draws batch.

Budget, salvo of 8 (worst case all 8 launching within 2 s, later all 8 impacting within 2 s), target 60 fps on a mid-range GPU at 1080p:

| Moment | Particles alive | Draw calls | Lights | GPU time target |
|---|---|---|---|---|
| 8 launches | about 1,500 | about 60 | 8 unshadowed (cull to 4 nearest beyond 500 m) | under 2.5 ms |
| 8 in cruise | about 100 + 8 ribbons | about 20 | 0 | under 0.3 ms |
| 8 impacts, first 3 s | about 5,500 | about 90 | 8 flashes, then 8 fire lights | under 4 ms |
| 8 ships burning | about 1,200 | about 30 | 8 | under 1.5 ms |

Overdraw is the real cost, not particle count: cap smoke at about 4 full-screen layers when zoomed in (fade and cull
particles that cover more than 35% of screen height), render large smoke at half resolution with depth-aware
upsample on low settings, and no shadow-casting lights from effects. Distance LOD: beyond 1 km halve particle counts
and drop sparks, embers, small debris and distortion; beyond 2 km keep flash, fireball (6 sprites), 8 streaks and
the column only. Set visibility AABBs by hand so tall columns do not pop when the base is off screen.

## 6. Reviewer checks (in-game screenshots)

Model
1. Body is faceted with a visible chine line and flat belly, not a tube. Booster is visibly round and separate, with a clamp ring.
2. Wings folded in the canister/boost shots, deployed (1.36 m span) in cruise shots. Ventral intake visible from below.
3. Paint is matt light grey with small stencils and bands; no mirror-like or plastic look. Far LOD does not pop or vanish.

Launch
4. One frame at T+0.2: fire from the rear of the canister AND flame at the front, both at once (compare ref1).
5. Plume is about two missile lengths, white-hot core, orange edge. Ship side and smoke are lit orange by it.
6. Smoke is voluminous and lit (has a bright and a dark side), grey not pure white, no visible square sprite edges, no hard intersection lines with the deck.
7. At T+10 a grey cloud still hangs at the launcher and has drifted downwind/aft. Gone by about T+30.
8. Fired cell is open, dark inside, with soot at the lip and on the deck behind; neighbouring unfired cells are clean and closed. Readable at 300 m.

Flight
9. Side view of boost: smooth arc to about 45-50 m, thick trail ends cleanly at burnout, booster visible tumbling below with its own short wisp and a splash.
10. Cruise at about 8 m: no flame, only a faint trail and shimmer. Missile still findable at 1 km and 2 km.
11. Sequence of frames through a waypoint turn: banked, constant-radius arc, no kink in the trail. Trail shape is the evidence: any corner in the ribbon is a failure.
12. Terminal weave is gentle and varied between missiles; last 400 m is straight.

Impact
13. Frame sequence I+0.03, 0.2, 0.6, 2, 10, 60: white flash, orange lobed fireball, black-laced, starburst of streaks, rising dark column, leaning column with fire at base.
14. Top-down at 300 m and 800 m next to ref2/ref3: at least 10 distinct trailing streaks, lobed smoke with lit/shadow sides, debris splashes, comparable density and contrast to Defilade.
15. At 2 km: flash is noticeable, column is tall and dark enough to spot, fire glow at the base.
16. Fireball is biased to the hit side and vents upward; it is not a symmetric sphere centred on the hull.
17. Column leans with the wind, casts a shadow on the sea, and persists; fire and scorch decal remain on the ship.
18. Miss case shows a white water column and foam ring with no orange fireball.

Performance
19. Frame-time capture during an 8-missile launch and an 8-missile impact, zoomed in close on the smoke: meets the section 5 targets with no hitch on first spawn (shaders/particles pre-warmed).
