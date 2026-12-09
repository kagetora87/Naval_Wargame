# Explosions and water effects: visual design spec

Scope: graphics only. Three effect families, each picked by a warhead through `kind` + `size`.
Tech: Godot 4 GPU particle billboards (flipbook fire, lit smoke, additive sparks, velocity-stretched
streaks), decals, omni lights. No volumetrics. Camera 100-600 m, sometimes close.
Bar: clean, rich, believable; never toy-like, never "cotton ball".

References (look targets, not things to copy), in `docs/reference/explosions/`:
- `ref1_ship_blast.png`: lumpy fireball with white-yellow cores and dark red edges already mixing into
  black smoke; dark debris thrown 2-3x fireball height over a wide cone; small fires left along the
  deck; a white splash at the waterline.
- `ref2_underwater_eruption.png`: 5-7 tall tapering jets fanning slightly outward, over a mist body
  about 2x wider than the jet cluster, over a low surge on the water; ship visible through the mist;
  sunlit side white, shadow side blue-grey. Take form and scale from it; its jet tips are too curly
  and smoke-like, ours must be sharper.
- `ref3_shell_splashes.png`: columns 1.5-2.5x taller than wide, 3-6 uneven spikes in the crown,
  vertical streak texture, bright core with translucent blue edges, flat foam ellipse wider than the
  column, old foam patches left behind.

## 0. Parameters

| Input | Meaning |
|---|---|
| `kind` | `ship_blast`, `underwater`, `splash` |
| `tier` | named tier within the kind (tables below) |
| `size` 0-1 | position inside the tier's range (all ranges below are size 0 -> 1) |
| `dir` | incoming velocity direction (skews splashes, places blow-outs) |
| `normal`, `beam` | hit surface normal and local ship width (far-side blow-out position) |
| `depth` | burst depth below surface, underwater kinds only |

Tiers change FORM, not only scale. Never make a bigger tier by scaling a smaller one's emitter.

## 1. Shipboard blasts

All sizes in metres, times in seconds from detonation. "Fire" = time any flame colour is visible in
the main fireball; "smoke" = time until the plume has faded to under 10% opacity.

| Tier | Typical warhead | Fireball dia | Fireball top | Smoke plume top | Debris throw | Fire | Smoke |
|---|---|---|---|---|---|---|---|
| S1 light | 76-130 mm shell, small missile (<50 kg) | 6-10 | 8-12 | 20-30 | 15-25 | 0.4-0.6 | 4-6 |
| S2 medium | light anti-ship missile (100-170 kg) | 14-18 | 22-30 | 40-55 | 35-50 | 0.7-0.9 | 8-10 |
| S3 heavy | heavy anti-ship missile (200-500 kg) | 25-32 | 40-50 | 80-100 | 70-90 | 1.2-1.5 | 14-18 |
| S4 very heavy | large supersonic missile (500-1000 kg) | 40-50 | 70-85 | 140-170 | 110-140 | 1.6-2.0 | 20-25 |
| S5 massive, deep | deep-penetrating heavy warhead, magazine hit | 55-70 cap on a 15-20 wide column | 120-180 | 250-320 | 180-240 | 2.5-3.5 | 35-45 |

Form per tier:

- **S1 light.** One sharp flash, one compact fireball that turns to a grey-black puff within 0.5 s,
  a hemispherical spark burst (radius 10-15 m), 6-10 small fragments. No lingering fire. Surface hit:
  everything goes outward along `normal`.
- **S2 medium.** Fireball is 3-5 overlapping lobes, not one ball; rises about 1 diameter while it
  darkens. Short jet of fire and sparks along `normal` (10-15 m). Smoke column leans with the wind.
  One small deck fire for 8-15 s.
- **S3 heavy.** Entry flash, then a fireball that erupts up and out from inside the hull: a short stem
  (8-10 m wide) under a lobed head. Dark smoke rolls through the fire from 0.3 s (as in ref1, never a
  clean orange ball). Wide debris cone (60 deg half-angle) with 3-5 large trailed pieces. 1-2
  secondary bursts (S1 at 0.5 scale) at 0.6-2.0 s within 15 m. 2-3 deck fires for 20-40 s. Waterline
  splash (W2) if the hit is within 5 m of the water.
- **S4 very heavy.** As S3 plus a **far-side blow-out**: at +0.10-0.15 s a horizontal jet of fire,
  sparks and smoke 25-35 m long from the opposite side of the hull (`-normal`, offset by `beam`), with
  its own W2 splash sheet where it rakes the water. Head of the fireball rolls into a rising dark
  mushroom at 1.0-1.5 s with fire still showing in its folds. 2-4 secondaries over 0.5-4 s. Fires 40-60 s.
  Water around the hull whitens in a pressure ring (radius 60-80 m, 0.3 s).
- **S5 massive, deep.** A sequence, not a pop:
  1. 0.00: small entry flash and spark spray only (S1 size). The ship swallows the weapon.
  2. +0.15-0.30: **vent column**. Fire punches straight up through the decks as a column 15-20 m wide,
     reaching 60% of full height in 0.4 s; bright white-yellow at the base, orange above, ragged
     streaked edges (velocity-aligned), not round puffs.
  3. +0.25: blow-outs from **both** sides, 35-50 m long, low and flat, each with a water sheet.
  4. +0.6-1.5: column top rolls into a 55-70 m cap; the stem darkens from the top down; fire keeps
     burning at the base for the full fire time.
  5. Debris includes 4-8 large plates and fittings on high arcs (apex 180-240 m, in the air 10-13 s),
     each with a thin smoke trail; they land as W1/W2 splashes around the ship out to 150-250 m.
  6. Secondaries: 4-7 bursts (S1-S2) at random points along 40 m of hull over 1-8 s.
  7. Pressure ring on the water to radius 120-150 m in 0.4 s; lingering fires 90 s+, with a thick
     black smoke streamer that persists after the effect ends.

Common rules:
- Fire colour ramp: white-yellow core `#FFF2C0` -> `#FFB030` -> `#E0501A` -> dark red `#7A1E0A`
  -> smoke. HDR core 6-10x so it blooms; edges never exceed 1.5x.
- Smoke is dark and lit: albedo 0.05-0.10 near the fire, greying to 0.20-0.25 after 5 s; opacity
  0.75-0.9 young, fading from the edges. Under-lit orange by the fire while flame is alive.
- Fire shape comes from many small lobes with turbulence, never one large soft sprite. No lobe sprite
  larger than 45% of the fireball diameter.
- Debris is dark, small and fast (40-70 m/s launch), falls under real gravity. Only 10-20% glow.
- Omni light: range 4x fireball diameter, peak at 0.03 s, down to 20% by half of fire time. Its
  reflection on the sea and the hull is a main realism cue.
- Scorch decal on the hull/deck: 0.8x fireball diameter, stays.

## 2. Underwater explosions

| Kind | Typical | Burst depth | Jet count | Jet height | Jet cluster width (base / top) | Total (to mist gone) |
|---|---|---|---|---|---|---|
| U1 near-miss | shell or small charge bursting just under the surface | 1-4 | 1 main + 2-4 minor | 15-30 | 5-8 / 10-14 | 4-5 |
| U2 shallow / under-keel | heavyweight torpedo, contact mine (250-350 kg) | 3-10 | 5-9 | 80-120 | 30-40 / 50-65 | 20-25 |
| U3 deep | moored/bottom mine, depth charge (100-300 kg) | 20-60 | 1-3, broad | 30-55 | 20-30 / 30-40 | 18-22 |

U2 time sequence (U1 is the same at the smaller sizes with steps 1-2 merged; U3 differences below):

| t (s) | Stage | Form |
|---|---|---|
| 0.00-0.10 | Flash through water | Cyan-white glow disc under the surface, 25-35 m dia, seen as a decal/light on the water, not a fireball. No orange unless a hull is hit. |
| 0.00-0.25 | Shock ring | Thin whitened ring racing over the surface to radius 80-100 m, then gone. Surface inside goes matte and paler for 0.5 s. |
| 0.05-0.50 | Spray dome | Low white mound 30-40 m dia, 6-10 m high, surface made of short radial spikes and spray, hard bright rim. |
| 0.20-2.0 | Jets | 5-9 fingers burst through the dome. Each 6-10 m wide at the base, tapering to 2-3 m; heights uneven (tallest 1.0, others 0.5-0.85 of jet height); fan 10-15 deg outward. Reach 60% height by 0.6 s, peak at 1.8-2.2 s. Tips are ragged and spiked with streaks and droplets shed sideways, not rounded puffs. |
| 0.30-3.0 | Mist body | Translucent spray mass behind/around the jets, 70-90 m wide, 35-50 m high, opacity 0.2-0.4; ship stays visible through it (ref2). |
| 2.0-2.8 | Hang | Tips stall and thin out; the base is already falling. |
| 2.5-7.0 | Curtain fall-back | Columns collapse downward as vertical streaked sheets and rain; the outline gets lower and wider, edges turn to falling streaks. Water must visibly fall (10-25 m/s), heavy parts first. |
| 3.0-15 | Base surge | Ring of low dense mist rolling outward on the surface: 8-12 m high, radius 30 -> 90-120 m, slowing from 30 to 5 m/s, opacity 0.5 -> 0. |
| 1.0-60 | Foam patch | Pale churned disc 60-80 m dia with a brighter ragged edge and radial streaks; fades over 40-60 s. Fall-back rain pits it with small W1 splashes for 3-6 s. |

Under or alongside a ship (ref2): jets rise on both sides of the hull and the mist body envelops
40-70% of the ship; the hull occludes the dome. If the hull is breached add an S2-S3 fire burst inside
the water mass and tint the central 15% of the jets grey-brown; fires then show through the mist.

U3 deep differences: no flash. Shock ring first, then a wide low dome (40-60 m dia, 3-5 m high) at
0.3-1.0 s, then a 0.8-1.5 s delay before 1-3 broad plumes (10-15 m wide, blunter but still spiked
crowns). More mist, less jet. Foam patch 80-110 m with a pale turquoise upwelling centre
(`#6FA8A8`) that boils for 8-12 s.

U1: dome 8-12 m dia, 2 m high; main jet peaks at 0.8-1.0 s; surge ring to 20-25 m radius; foam 15-20 m,
10-15 s. Slight grey core allowed (explosive gases) at up to 20% tint.

## 3. Projectile splashes

| Tier | Calibre | Column height | Column width | Crown spikes | Rise to peak | Total | Foam ring dia | Foam fades |
|---|---|---|---|---|---|---|---|---|
| W1 small | 30-57 mm | 3-6 | 0.8-1.5 | 2-3 | 0.25-0.35 | 0.9-1.3 | 2-3 | 2-3 |
| W2 medium | 76-130 mm | 12-22 | 3-5 | 3-5 | 0.7-1.0 | 2.8-3.5 | 6-10 | 6-8 |
| W3 heavy | 155 mm+, missile miss | 30-45 | 8-12 | 5-7 | 1.2-1.5 | 5-6 | 15-25 | 12-15 |

Form:
- **Column**: narrow, 2.5-4x taller than wide at peak. A dense bright core of vertical streaks, thinner
  translucent edges. Rises fast with drag (70% of height in the first 35% of rise time), then falls.
- **Crown**: jagged. Separate thin jets of uneven height (tallest 1.0, others 0.6-0.9), each tapering
  to a point and shedding droplets. Outline is spiky like ref3, never a rounded dome.
- **Side jets**: 4-10 thin streaks thrown at 20-50 deg from vertical to 0.3-0.5 of column height.
- **Fall-back**: the column drops as streaks under gravity and thins from the top; a short low mist
  skirt (0.2 of height) lingers for under 1 s (W1: none).
- **Foam ring**: flat decal, bright ragged ring expanding to the listed diameter in 0.5-1.0 s, filling
  to a mottled patch that fades. Patches from earlier shots stay visible (ref3).
- **Skew**: the column leans 5-15 deg along horizontal `dir`. Shallow fast impacts (missile miss,
  under 15 deg) replace the column with a raking sheet 40-60 m long and 8-15 m high along `dir`, plus
  a shorter column at the entry point. A missile that detonates on the water uses U1 + an S1-S2 flash
  and a dark smoke core, not W3.
- W1 bursts (autocannon): 1 splash per round up to 8 per second per stream, then every 2nd round.

**What makes it read as water, not smoke or cotton** (hard rules):
1. Streaks along velocity. At least 60% of visible area is velocity-aligned stretched sprites
   (aspect 1:4 to 1:12). Round soft puffs are at most 25% of area and only in mist layers.
2. Hard, bright crown and jet edges. Alpha erosion with a steep threshold, not a soft radial falloff.
3. Translucency. Edges and mist at 0.15-0.4 opacity; ships, horizon and other splashes show through.
   Only the core of a column reaches 0.8-0.9.
4. Droplet grain. Fine speckle in the textures plus discrete droplet particles at the edges and tips;
   no smooth airbrushed gradients.
5. Gravity. Everything follows ballistic arcs and visibly falls at 9.8 m/s2 (mist: fall 2-4 m/s).
   Nothing rises after its first 40% of life.
6. No slow billowing growth. Sprites do not expand more than 1.6x over life (smoke expands 3-5x);
   no rolling turbulence, no rotation above 20 deg/s.
7. Cool shading. Sunlit `#F4F8FA`, shadow side `#9DB4C6` (blue-grey, never warm grey or brown),
   base of columns picks up sea colour. Mist `#DCE6EC`. Lit by sun and by nearby fire lights.
8. Speed. Fast birth: full width within 0.1 s, no fade-in longer than 0.05 s.
9. It ends in foam on the surface, never in a drifting cloud.

## 4. Particle building blocks

| Block | Used for | Orientation | Texture / blend | Colour, opacity |
|---|---|---|---|---|
| F-flash | initial flash | camera-facing, 1 quad, 0.06-0.10 s | additive star/glow | white-yellow, HDR 8-10x |
| F-fire | fireball lobes | camera-facing, random roll | 8x8 flipbook, alpha blend + emission | ramp in section 1, opacity 0.9 -> 0 |
| F-ventfire | vent column, blow-out jets | velocity-aligned, aspect 1:2-1:4 | fire flipbook | as F-fire, brighter base |
| F-smoke | plume, mushroom, streamers | camera-facing, slow roll | lit smoke puff with normal map | albedo 0.05-0.25, opacity 0.75-0.9 |
| F-spark | spark bursts | velocity-stretched, 1:8-1:20 | additive | `#FFD070` -> `#FF6020`, 0.3-1.2 s life |
| F-debris | fragments and plates | tumbling small mesh or dark sprite | opaque/alpha-cut | near black; 10-20% emissive |
| F-trail | debris smoke trails | camera-facing ribbon or puffs | lit smoke, thin | opacity 0.3-0.5 |
| F-deckfire | lingering fires | upright (Y-locked) billboards | looping flame flipbook | + F-smoke streamer |
| F-light | flash light | omni, no shadows | - | `#FFB060`, range 4x fireball dia |
| F-scorch | hull/deck burn | decal | - | stays |
| W-jet | jets, crown spikes, side jets | velocity-aligned, 1:4-1:12 | streaked water, eroded alpha | white, opacity 0.7-0.9 |
| W-body | column core, plume core | Y-locked upright billboards | vertical-streak water flipbook | opacity 0.6-0.85 |
| W-drop | droplet grain at tips/edges | velocity-stretched, 1:3-1:6, tiny | speckle cluster | opacity 0.6-0.9, life 0.5-2 s |
| W-curtain | fall-back sheets and rain | velocity-aligned, moving down | streaked, sparse | opacity 0.3-0.6 |
| W-mist | mist body, skirt | camera-facing, soft | grainy mist (not smooth puff) | `#DCE6EC`, opacity 0.15-0.4 |
| W-surge | base surge ring | camera-facing, hugging surface, radial velocity | grainy mist, flat-bottomed | opacity 0.5 -> 0 |
| W-dome | spray dome | ring of short W-jet + W-mist; no sphere mesh | - | bright rim |
| W-foam | foam ring, patch, shock ring, pressure ring | decal on the water | ragged ring + mottled patch masks | `#CFE0E4`, 0.8 -> 0 |
| W-glow | underwater flash | decal + omni just above surface | soft disc | cyan-white `#BFF0FF`, 0.1 s |

Peak live particle counts per effect (near LOD):

| Effect | fire | smoke | sparks | debris+trail | water jets/body | droplets/curtain | mist/surge | Total | Lights |
|---|---|---|---|---|---|---|---|---|---|
| S1 | 6 | 8 | 20 | 8 | - | - | - | ~40 | 1 |
| S2 | 14 | 18 | 40 | 20 | - | - | - | ~90 | 1 |
| S3 | 24 | 35 | 60 | 40 | 15 | - | - | ~175 | 1 |
| S4 | 36 | 55 | 80 | 60 | 40 | 20 | 10 | ~300 | 2 |
| S5 | 60 | 90 | 110 | 100 | 50 | 30 | 20 | ~460 | 2 |
| U1 | - | 4 | - | - | 20 | 25 | 12 | ~60 | 0-1 |
| U2 | - | - | - | - | 140 | 180 | 110 | ~430 | 1 (glow) |
| U3 | - | - | - | - | 70 | 100 | 110 | ~280 | 0 |
| W1 | - | - | - | - | 6 | 6 | 0 | ~12 | 0 |
| W2 | - | - | - | - | 16 | 18 | 4 | ~38 | 0 |
| W3 | - | - | - | - | 36 | 40 | 10 | ~86 | 0 |

Budget rules:
- Biggest tier (S5, with its secondaries, blow-outs and landing splashes): at most 500 live particles
  at peak, 2 shadowless omni lights, 6 decals, and under 3 full screens of overdraw at a 300 m camera.
  Lingering fire after 10 s: at most 40 particles per ship.
- Scene cap: 4000 effect particles and 6 effect lights at once; when over, drop sparks, droplets and
  debris trails first, then halve smoke. Never drop the main form layers (F-fire, W-jet, W-body).
- Far LOD (camera beyond 600 m): halve counts, double sprite size where needed, no droplets, no
  sparks, no light for S1/W1/W2.
- Few large soft sprites cost more than many small hard ones: mist and surge sprites stay under 30
  on screen per effect at any moment.
- All timing and size numbers above are settings so each can be tuned per tier.

## 5. Critic checklist (in-game screenshots, RTS and close)

Judge sequences of frames (start, peak, fall, aftermath), not one frame.

1. Tier ladder: with S1-S5 side by side at 300 m, is each one clearly a different form, not a scaled
   copy? Sizes within 20% of the tables (measure against ship length)?
2. Fireball: lobed, with white-hot cores and dark smoke already mixing in, like ref1? Not a single
   orange ball, not flat, not see-through?
3. Smoke: dark, lit, with volume and under-lighting from fire? No grey cotton, no hard card edges,
   no visible sprite squares or popping?
4. Debris: dark pieces on real arcs, thrown well above the fireball, landing with splashes?
5. S4/S5: visible far-side blow-out, vent column that reads as venting from inside the hull, delayed
   secondaries, fires still burning afterwards?
6. Light: does the flash light the sea, hull and nearby smoke, and die quickly?
7. Underwater: dome, then fingered jets of uneven height, mist body, curtain fall-back, surge ring,
   foam patch, in that order? Does U2 reach 80-120 m and partly envelop the ship as in ref2?
8. Water vs smoke: are jet tips and crowns spiky and streaked with hard bright edges? Can you see
   through the edges and mist? Any rounded, soft, slowly growing puff is a fail.
9. Gravity: in the fall frames, is water clearly falling in streaks, lower and wider than at peak?
   Nothing drifting upward or hanging like a cloud?
10. Splash shape: columns 2.5-4x taller than wide, 3 clearly different sizes for W1-W3, jagged
    crowns as in ref3, foam ring and leftover patches on the surface?
11. Colour: water white in sun and blue-grey in shadow, never warm grey; no fire colour in water
    unless a hull was breached.
12. Contact: effects sit on the hull or water with no floating, no clipping through the ship, no
    hard intersection lines where sprites meet the sea.
13. Aftermath: scorch, fires, smoke streamer, foam patch remain for the stated times and fade, not pop.
14. Cost: frame rate with 8 heavy effects and 40 splashes on screen stays within 10% of the
    baseline; scene caps respected.
