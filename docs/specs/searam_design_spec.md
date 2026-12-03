# SeaRAM interceptor: Design Spec

Scope: interceptor model, launcher cell states, launch, flight trail, intercept burst, sound notes, reviewer checks. Art and effects only, no code.
Units: 1 Godot unit = 1 m. Times are seconds from each round's ignition (T+) or from the intercept (I+).
Baseline: `docs/specs/nsm_design_spec.md`. Every effect is given as a ratio to the NSM one, and uses the blocks in `docs/workflows/missile-effects.md` (puff atlas, fireball flipbook, sparks, glows, flame cones, flash lights, decals, splashes). No new textures.
Fixed by game design (do not change): boost burn about 1.5 s, top speed about 680 m/s, intercept 500-4000 m from the ship, salvoes of 2 or 3 at 0.4 s spacing.
Every other effect number here is an *estimate* (a tuning start), except mount sizes, which come from `build_fittings.py` x 1.2.
Derived: burnout is about 510 m out, so a 500 m intercept happens under boost and a 4000 m one at about T+6.6 s.

## 1. Interceptor model

Built 1.2x real size to match the mount (which is scaled 1.2x in game). Sizes below are game metres. Overall read: a thin white pencil with a glassy nose and two "whiskers". It rolls about its axis in flight at 4-6 rev/s (*estimate*).

| Form | Description | Size (game m) |
|---|---|---|
| Body | Plain round tube, constant section, three visible sections split by joint rings: guidance (front 0.85), warhead (0.55), motor (rear 1.9) | 3.36 long, 0.152 diameter |
| Seeker dome | Rounded, slightly ogival translucent dome, milky amber-grey, with a dark seeker shape faintly visible inside | 0.14 base diameter, 0.13 long |
| Antenna probes | Two thin rods beside the dome, pointing straight forward, 180 degrees apart, on small root fairings | 0.014 diameter, 0.15 long, tips 0.03 ahead of the dome |
| Canards | Two small trapezoid control fins just behind the guidance joint, in the same plane as the probes | 0.10 span each, 0.09 root chord, 0.005 thick |
| Tail fins | Four thin fins. Folded: wrapped around the body, inside a 0.10 radius. Deployed: spring out 0.08 s after the tail is 0.3 m clear of the tube | 0.19 span each (0.53 tip to tip), 0.22 root chord, 0.006 thick |
| Nozzle | Single recessed nozzle, dark steel | 0.10 exit diameter, 0.05 deep |

Materials (real-texture PBR, one 1024 px set, half the NSM's 2048 px):
- Albedo: semi-matt white / very light grey (sRGB 222/224/222), guidance section slightly warmer (228/226/218). One yellow band (0.03 wide) on the warhead section, one brown band on the motor section, small black stencil blocks (placeholder text, not real numbers), thin black joint lines. Dome 150/140/120 with alpha 0.6. Nozzle 45/45/48. Fins bare light metal (170/172/175).
- Normal map (not geometry): section joint rings, fastener rows, the external cable conduit along the motor section, fin hinge fairings, probe root fairings, stencil-plate edges.
- Roughness: body 0.50, dome 0.10, fins 0.35, nozzle 0.40 with a heat-blued lip. Baked: handling scuffs, and a matt soot gradient on the rear 0.4 m (the look after leaving the tube).
- Emissive mask: nozzle inner wall, orange during burn, fading to nothing 1 s after burnout.

Attach points (empty nodes): `nozzle` (flame, trail, light), `nose_tip` (intercept origin), `body_mid` (glint sprite), `fin_1..fin_4` (hinges).

Polycount: LOD0 about 1,500 tris (within 100 m; NSM 6,000). Far LOD (beyond 100 m): 40-tri eight-sided stick with a cross of fins, flat white.
Minimum on-screen size: never less than 2 px long and 1 px wide (same rule as the NSM far LOD). The body is under a pixel beyond about 150 m, so trail and glint carry the read.

## 2. Launcher cell

Mount in game (x 1.2): face 1.32 wide x 1.08 high, box 2.4 long. 11 tubes in rows of 4 / 4 / 3 at 0.29 pitch. Tube mouth 0.24 diameter (0.12 radius), cover disc 0.25 diameter x 0.024 thick, hinged at its top edge.

| State | Look |
|---|---|
| Before | Clean white cover closed, flush on the face. Thin dark gap line around it. The round is not visible |
| Opening, T-0.30 to T-0.15 | Cover flips up on its top hinge to 95 degrees (not past 100, or it enters the path of the round in the row above) and stays open. White seeker tip (0.13 diameter) visible in the mouth for 0.15 s |
| Firing, T+0 to T+0.12 | Mouth filled with flame and white smoke around the leaving round; flame also licks the underside of the open cover |
| After (persistent) | Cover stays open, underside sooted. Tube is an "empty" material: near-black (albedo 0.03-0.05), roughness 0.9, no emissive, depth-faked 0.5 m deep, with 4 faint lighter helical rail lines so it reads as a hole and not a black sticker |

Soot per shot (decals, same soot-ring texture as the NSM, scaled down):
- Own lip: feathered ring from the 0.12 lip out to 0.26 radius, 30% opacity (NSM: 0.3 m ring at 50%). This reaches about 0.10 onto each neighbouring cover, which is the surface it needs (NSM lesson: the ring must land on the lip and neighbours).
- Streak: one soft fan 0.25 long up the face above the mouth, 20%. Underside of the open cover: 40%, brown-black.
- Neighbours: each adjacent closed cover and the face between gain about 12% per neighbouring shot. Total cap 70% (NSM 80%). After all 11: the face is mottled grey-brown, darkest at the centre.
- Rear of the box: a 0.5 soot patch at 20% behind each fired tube (tubes vent aft). 1/6 the length of the NSM rear fan.
- Read: individual holes at 20-50 m. At 300 m a tube is about 1 px, so the read there is "white dotted face" turning into "grey face with dark holes", not single cells.

Nodes needed on the ship model (NSM convention, all children of `SeaRAM_Elev` so they slew with the mount):
- `SeaRAM_1` .. `SeaRAM_11`: mouth empties at each tube centre on the face plane, axis pointing out of the tube. Order: top row port to starboard 1-4, middle row 5-8, bottom row 9-11.
- `SeaRAM_Round_1` .. `SeaRAM_Round_11`: the white seeker-tip stand-ins. Today they are merged into the `SeaRAM_Elev` mesh; they must be separate objects so a fired tube can hide its tip.
- `SeaRAM_Cover_1` .. `SeaRAM_Cover_11`: the hinged covers. Today they are named `SeaRAM_Cover_01` .. `_11` (zero-padded): rename, or have the launcher accept both.
- `SeaRAM_Muzzle` stays as the aim point at the centre of the face.
- Fit note: the round is 3.36 long and the box 2.4, so the full round must never be shown inside the box. Show only the tip stand-in, and reveal the real missile from the mouth plane outward as it leaves.

## 3. Launch sequence

The NSM launch is a 7-8 m fire plume, a rear fireball, a 12-15 m cloud and 30 s of hanging smoke. This one is a sharp white "pfft": a spike of flame, a puff the size of the mount, gone in seconds.

| Time | Element | Detail | Ratio to NSM |
|---|---|---|---|
| T-0.30 | Cover | Flips open (section 2). No igniter wisp | NSM cover takes 0.8 s |
| T+0.00 | Flash light | Omni at the mouth, colour 1.0/0.80/0.50 (sRGB 255/204/128), range 12 m, peak 0.08 s, then 8 m while in sight, flicker. No shadows. Lights the radome and hangar roof only | Range 0.3x (40 m), energy 0.4x |
| T+0.00 to 0.12 | Tube exit | Round clears the tube (about 46 g). Flame ring at the mouth 0.5 wide, yellow-white (255/240/200) | NSM 0.35 s in canister |
| T+0.00 to 0.25 | Rear vent | Short grey-white jet aft from the back of the box, 1.5 long, 0.4 wide, pale orange only in the first 0.08 s. No fireball | Length 0.25x of the 5-7 m backblast tongue |
| T+0.00 to 1.5 | Booster flame | Core 0.08 wide x 0.8 long, near-white (255/250/235), HDR 8-10. Outer plume 2.0 long x 0.3 wide (0.6 missile lengths), yellow (255/205/115) to orange tip (255/150/60), flicker 30-40 Hz. Sparks 6-8 per second, 0.2 s life | Length 0.25x, width 0.33x, sparks 0.25x |
| T+0.05 to 0.6 | Launch puff | One burst of 12-16 puffs from the mouth, thrown 3-4 m forward along the tube axis, growing to a cloud 4 m wide x 3 m high. Cool white-grey (sRGB 208/206/200), core 150/146/140, warm under-light only until T+0.15. Peak opacity 0.55 | Width 0.3x (12-15 m), about 1/25 the volume, 0.2x the particle count |
| T+0.6 to 7 | Hanging smoke | The puff thins into a 3-4 m pale haze at the mount. Opacity 0.35 to 0 by T+6 to 7. Rises 0.3 m/s, drifts with apparent wind, inherits ship velocity for the first second (same rule as NSM) | Lifetime 0.25x (25-30 s), opacity 0.6x, width 0.35x |

Salvo of 3: each round repeats this from its own tube 0.4 s later. The puffs merge into one cloud at most 6 m wide (half the NSM single-shot cloud), gone by T+9 of the first round. Three flashes 0.4 s apart must be countable.

## 4. Flight trail

| Phase | Element | Detail | Ratio to NSM |
|---|---|---|---|
| Boost, T+0.12 to 1.5 | Trail | Thin, straight, cool white (220/220/218). Width 0.15 at the nozzle, 0.8 at 1 s of age, 1.5 at end of life. Peak opacity 0.35, fading to 0 at 4-5 s of age, fading from the ship end first. Slightly lumpy (10-12 puffs along a ribbon), bends gently in the wind | Width 0.25x (0.6 to 5 m), opacity about half, lifetime 0.2x (20-25 s) |
| Boost | Head glow | Camera-facing additive glow at the nozzle, 0.6 m, warm white. This is the brightest thing in the shot | 0.3x |
| Burnout, T+1.5 | End of trail | Flame shrinks to nothing in 0.1 s. The white line ends cleanly about 510 m out. No puff, no separation, nothing falls off | NSM has booster drop and splash |
| Coast, T+1.5 to intercept | Glint | No smoke. A 1-2 px cool-white point (additive, alpha 0.25 to 0.4, twinkling with the roll, stronger when the sun is behind the camera). A hairline ribbon 0.1 wide, alpha 0.04-0.06, 0.6 s life, drawn only within 300 m of the camera. Nozzle glow dull orange for 1 s, then off | NSM sustainer trail: 0.4 wide, alpha 0.06-0.10, 2 s |

Readable from RTS height, without looking like the NSM:
- Shape: a ruler-thin straight streak aimed at the threat, low over the sea. The NSM is a fat white arc that climbs to 45-50 m. Never loft this one.
- Size floor: boost trail has a minimum screen width of 1 px with an alpha floor of 0.15 beyond 800 m, but only while under 3 s of age. It must never be wider than 2 px beyond 800 m (the NSM trail is 5-13 px there).
- Life: the whole streak is gone about 6 s after launch. The NSM trail is still there at 20 s.
- Salvo: 2 or 3 parallel hairlines, 0.4 s apart, converging on one point.
- Night: nozzle glow point under boost, then nothing until the burst.

## 5. Intercept burst

A small airburst in the sky (usually 5-30 m above the sea, where the incoming missile flies). Origin: the incoming missile's position. No smoke column, no lingering fire, no shock ring, no hull decals.

| Time | Element | Detail | Ratio to NSM ship impact |
|---|---|---|---|
| I+0.00 | Flash | White-yellow, 3 m across for 2 frames, 0.08 s falloff. Omni light range 30 m, colour 1.0/0.85/0.6, 0.12 s. Small bloom kick | Diameter 0.25x (12 m), range 0.25x (120 m) |
| I+0.00 to 0.45 | Fireball | 3-4 sprites from the explosion flipbook played fast. Grows to 4-5 m in 0.1 s, orange (255/150/50), black-laced by 0.3 s, gone by 0.45 s. Stretched 1.5x along the incoming missile's heading | Diameter 0.2x (20-24 m), under 1/100 the volume, 0.25x the duration |
| I+0.00 to 0.8 | Sparks | 30-40, white-orange, 30-80 m/s, 0.3-0.8 s life, velocity-stretched, biased 60% along the incoming heading | 0.2x count (150-200) |
| I+0.1 to 10 | Puff | Grey-black cauliflower puff: 5 m at I+0.3, 9 m by I+4. Centre sRGB 70/68/66, edges 125/122/118 (albedo never under 0.17, or it vanishes over dark sea). Opacity 0.6 to 0 by I+8 to 10. Drifts with the true wind (it is not tied to any ship), slow 0.5 m/s rise, lit and shadow sides visible | Replaces the 150-200 m column; lifetime about 1/10 of the column's |
| I+0.0 to 3 | Debris of the incoming missile | 4-6 pieces from the NSM debris set at 0.3-1.2 m. They keep 30-60% of the incoming missile's forward speed and fall, so they land strung out 80-300 m further along its track. The largest piece tumbles and trails a thin grey-brown ribbon (0.3 wide, 1.5-2 s life) | 0.5x count of large debris, 0.5x size |
| I+0.5 to 3 | Splashes | One 2-3 m white splash for the largest piece, 4-8 splashes of 0.5-1 m for the rest, in a line along the track. Foam spots fade in 4 s | No 15-20 m water sheet, no foam ring |
| I+0.0 to 0.4 | Sea flick (only if burst is under 10 m altitude) | Faint mist ring on the water below, 6 m radius, alpha 0.3 | Radius 0.1x of the 60 m shock ring |

Second and third rounds of a salvo: if the target is already destroyed they fly through the puff and take the miss case below.

Miss / self-destruct (the round passes the target, or its target is gone): it flies on for 1.0 s, then: flash 1.5 m for 1 frame, light range 12 m, two fire sprites for 0.15 s (no real fireball), 10-12 sparks, one light-grey puff (170/168/165) of 2.5 m fading in 3 s, 2-3 small splashes (0.5 m) ahead along its path. About half the intercept burst in every dimension.

Distance LOD: beyond 1 km drop the sparks, sea flick and small splashes. Keep flash, fireball, puff and the one large splash at any range.

## 6. Sound notes

No new recordings. Reuse existing takes, lower and higher. All values are *estimates* for a first mix.

| Event | Existing type to reuse | Change |
|---|---|---|
| Launch | NSM launch one-shot | Pitch x1.45 (about +6 semitones), -8 dB, cut to 1.2 s with a fast fade, unit size 70 (NSM 140). Random pitch +/-4% per round so a salvo of 3 is three distinct cracks 0.4 s apart |
| Flight | Missile flight loop | Pitch x1.6, -10 dB, unit size 25 (NSM 45), fade in 0.15 s, fade out over 0.4 s at burnout. Silent while coasting |
| Intercept | Detonation one-shot | Pitch x1.6, -10 dB, cut to 0.8 s, low end rolled off so it is a crack and not a boom, unit size 120 (NSM 260). No fire loop |
| Miss | Same as intercept | A further -6 dB, pitch x1.8 |
| Alarm | none | No launch alarm: point defence fires on its own |

## 7. Reviewer checks (in-game screenshots)

1. Model at 20-50 m: thin white tube with a translucent rounded dome, two forward probes, two canards, four tail fins open, coloured bands. Not a small NSM, and no faceted body.
2. Before / after at 20-50 m: unfired tubes have clean closed white covers. A fired tube has its cover up at about 95 degrees, a dark hole with depth, soot on its lip and a visible grey smear on the neighbouring covers. Soot is clearly heavier after 3 shots than after 1.
3. Launch frame at T+0.1 beside the NSM launch at T+0.2, same camera: flame about 2 m (NSM 7-8 m), cloud about 4 m (NSM 12-15 m), no orange rear fireball, light on the radome only. It must read as roughly a quarter of the NSM launch at a glance.
4. Mount at T+3 and T+8 of a single shot: thin pale haze at T+3, nothing at T+8. (The NSM cloud is still there at T+10.)
5. Salvo of 3 from 800 m: three separate hairline white streaks, straight, low, converging. Each 1-2 px wide, never the fat arc of the NSM. All gone about 6 s after the last launch.
6. Coast at 800 m and 1500 m: no smoke after the trail ends, but the round is still findable as a 1-2 px glint.
7. Intercept frames at I+0.03, 0.2, 1, 5, 12 from 300 m and 1000 m: flash, 4-5 m orange ball, grey-black puff that drifts downwind and is gone by I+12. No column, no fire left, no ring on the sea. Beside an NSM ship hit at the same range it is about 1/5 the width.
8. Debris: one trailing piece and a line of small white splashes further along the incoming missile's track, not a ring under the burst. Miss case: a tiny pale puff past the target, clearly smaller than the intercept burst.
