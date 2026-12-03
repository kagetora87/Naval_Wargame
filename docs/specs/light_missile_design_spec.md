# Light Missile (AGM-114L Longbow Hellfire class): Design Spec

Scope: look of the missile model, vertical launch from the SSMM, flight, impact, review checks. No code.
Units: 1 Godot unit = 1 m. Times are seconds from ignition (T+) or from impact (I+).
Figures marked *estimate* are not published; they are visually plausible game values and tuning starting points.
Companion specs: `nsm_design_spec.md` (heavy missile, the scale yardstick), `impact_hole_design_spec.md` (hole, scorch,
smoke and fire left on the target), `lcs2_design_spec.md` section 3.2 (the SSMM module on the ship).

## 0. Public references and data

| Ref | What to take from it |
|---|---|
| US Navy photo 170228-N-DM751-002, USS Detroit (LCS 7), first SSMM vertical firing, 28 Feb 2017 (navsea.navy.mil/Media/Images/igphoto/2001708311) | Missile just clear of the module, flame and smoke at the deck |
| US Navy photo 220512-N-NK931-4002, USS Montgomery (LCS 8), 12 May 2022 (navy.mil/Resources/Photo-Gallery/igphoto/2002998610, plus the same series on cpf.navy.mil and surfpac.navy.mil) | Launch from the Independence class: plume size against the ship, trail colour |
| NAVSEA videos "USS Detroit (LCS 7) Structural Test Firing of SSMM" and "Successful Missile Test Firing" (navsea.navy.mil article 1104562; also news.usni.org 2017/03/07) | Timing of exit, how long the deck smoke hangs, start of tip-over |
| AGM-114L photos and data: en.wikipedia.org/wiki/AGM-114_Hellfire, designation-systems.net/dusrm/m-114.html, navy.mil Hellfire fact file | Shape, colours, bands, dimensions |

| Item | Published value |
|---|---|
| Length (AGM-114L) | 1.78 m (the 1.63 m figure is the laser variants; use 1.78) |
| Body diameter | 0.178 m |
| Wingspan | 0.33 m |
| Mass | 49 kg |
| Warhead | 9 kg tandem shaped charge |
| Speed / range | Mach 1.3 peak (about 440 m/s) / 8 km |
| Motor | Single solid rocket, boost only, reduced-smoke. Burn time not published |
| SSMM | 24 missiles, vertical launch, against small boats |

## 1. Missile model

Overall read: a short black tube with a white dome nose and eight small surfaces bunched at the back.
Model frame: origin at the centre of the tail face, nose along -Z, Y up. Station z below is metres forward of the tail.

| Form | Description | Size / position |
|---|---|---|
| Radome | Smooth rounded dome, slightly longer than a hemisphere (blunt ogive), no window, no facets. Thin joint ring where it meets the body | 0.20 m long, z 1.58 to 1.78, full body diameter at the base |
| Guidance section | Plain cylinder, two thin panel seams, 4 flush screw rows | z 1.20 to 1.58 |
| Warhead section | Plain cylinder, carries the yellow band | z 0.85 to 1.20 |
| Motor section | Plain cylinder, carries the brown band, 2 launch-rail shoes on top (0.03 m high lugs) | z 0.28 to 0.85 |
| Control section | Short cylinder at the tail holding the control fins, slightly proud ring (2 mm) | z 0.00 to 0.28 |
| Wings (4) | Fixed, long-chord, very low aspect ratio: clipped-delta planform, leading edge swept about 60 degrees, straight tip parallel to the body, square trailing edge. Flat plate with chamfered edges. *Estimate* from photos | Root chord 0.40 m, tip chord 0.26 m, sticks out 0.076 m from the skin (total span 0.33 m), 0.006 m thick, z 0.30 to 0.70 |
| Control fins (4) | Directly behind the wings and in line with them, so each wing + fin reads as one broken blade. Near-rectangular with a clipped rear corner. Pivot at mid-chord. *Estimate* | Chord 0.11 m, sticks out 0.076 m (same 0.33 m span), 0.006 m thick, z 0.04 to 0.15; 0.15 m gap to the wing trailing edge |
| Arrangement | X (surfaces at 45 degrees to model Y), wings and fins on the same four planes | |
| Nozzle | Single round nozzle recessed in the flat tail face, dark ring around it | Exit 0.09 m diameter, recessed 0.03 m (*estimate*) |

Materials (one 1024 px PBR set: albedo, normal, ORM, emissive mask):
- Body: black to very dark charcoal (sRGB 28/29/31), satin, roughness 0.55. Not olive, not glossy.
- Radome: off-white / ivory (sRGB 222/218/205), roughness 0.40, non-metal. This white dot is what shows in the cell caps.
- Bands: yellow ring 0.02 m wide on the warhead section (z 1.05), brown ring 0.02 m wide on the motor section (z 0.60).
- Stencils: 2 small blocks of white/pale yellow text on the motor and guidance sections (placeholder lot text, not real numbers), 8 mm letter height. Illegible beyond 5 m; present only for the 15 m close-up.
- Wings and fins: same black as the body, bare-metal bright line on the leading edges (wear), metal 0.8 there.
- Nozzle: dark steel (sRGB 60/58/56), roughness 0.35, metal 1.0, heat-blued inner lip.
- Wear (light: these are sealed rounds): faint handling scuffs, slightly greyer paint on the rail shoes, no rust, no chips.
- Normal map: radome joint ring, section seams, screw rows, rail-shoe bases, fin pivot bosses, band edges (paint step).
- Roughness map: scuffs slightly glossier, matt soot gradient over the rear 0.3 m (blended in after launch).
- Emissive mask: nozzle inner wall, orange during burn, fades to dull red over 1 s after burnout.

Triangle budget: LOD0 1,200 tris (within 60 m; 16-sided body, 3-ring dome, surfaces as bevelled plates).
LOD1 300 tris (60-250 m; 8-sided body, flat plates). Far LOD 40 tris (beyond 250 m; 6-sided black tube with white cap,
4 crossed quads for all surfaces), with a minimum on-screen size of 2 px so it never vanishes. Shadow casting off beyond 60 m.

Attach points (empties): `Exhaust` at the origin facing +Z (flame, trail, light), `nose_tip` at z 1.78 (impact origin).

## 2. Launch from the vertical cell

Scale rule: everything here is about 0.3x the heavy missile launch. Heavy launch cloud is about 13 m across; this one
is 3.5-4 m. The plume is one missile length, not two. All times and sizes below are *estimates* matched to the photos.

Precondition: both `SSMM_Door_P/S` fully open (`deploy01` = 1) before the first shot; they stay open for the engagement.

| Time | Event | Size |
|---|---|---|
| T+0.00 | Ignition inside the cell. Cap bulges and shatters: 6-8 light-grey shards, 0.05-0.15 m, thrown up and outward at 5-12 m/s, tumbling, falling back onto the module or over the side within 1.5 s. A few pale flecks (cap dust) | Shards rise 2-5 m |
| T+0.00 to 0.12 | Flash at the cell: yellow-white light fills the 0.42 m square, a tight jet of flame and grey smoke shoots straight up around the white nose as it comes out | Jet 0.4 m wide, 1.5 m tall |
| T+0.12 | Tail clears the cap (exit speed about 25 m/s). Nozzle flame now visible, pointing down into the open cell | |
| T+0.12 to 0.5 | Flame washes the module top: a flat, fast, ring-shaped sheet of smoke and orange glow spreads across the neighbouring caps and curls up at the coaming and door edges. No big fireball | Sheet 3 m across, 0.4 m thick, glow 1.2 m radius |
| T+0.2 to 1.0 | A rising column of smoke stands on the fired cell and joins the trail; the deck sheet rolls up into a low cloud | Column 1.2 m wide at base; cloud 3.5-4 m across, 2 m tall |
| T+1 to 8 | Cloud thins and drifts with apparent wind (true wind minus ship velocity; not parented to the ship). Thin wisp keeps rising from the empty cell until T+3 | Opacity 0.5 to 0 by T+6 to T+8 |

- Smoke colour: pale warm grey (sRGB 195/192/185), with a dirtier core at the cell (140/132/122) and orange underlighting while the flame is within 5 m. Lit by the sun with a bright and a shadow side. Not pure white, not black.
- Launch light: omni at the nozzle, colour 1.0/0.75/0.42, range 12 m at ignition falling to 8 m in flight, slight flicker. It must light the doors, the plinth and the bridge front for the first 0.4 s.
- Salvo: cells fire at 0.5 s or longer spacing (*estimate*); clouds merge but total deck cloud is capped at about 6 m across.

Persistent state of a fired cell (permanent for the rest of the game):
- The cap and the white seeker dot are gone. In their place: a dark square opening 0.36 m across inside the 0.42 m frame, with a ragged 0.02-0.03 m lip of broken cap left around the edge (pale grey, irregular).
- Interior: near-black (albedo 0.04), roughness 0.9, depth-faked 0.5 m down so it reads as a hole, with two faint lighter rail lines. No emissive.
- Scorch: soot ring on the frame 0.08-0.10 m wide at about 45% opacity, plus a faint brown-grey fan 0.5-0.6 m across over the adjacent caps at 15-20% opacity, biased downwind/aft. Accumulates with neighbouring shots, capped at 70%.
- Unfired cells keep their clean cap and white dot. At 300 m the module must show a countable pattern of dark fired squares against pale unfired ones; at 15 m the broken lip and soot are visible.

## 3. Flight look

Profile (all *estimates*; height is above the launch cell, which sits about 9 m above the sea):

| Phase | Time | What is seen |
|---|---|---|
| Vertical climb | T+0 to 0.5 | Straight up, no roll, to about 12 m. Accelerating hard (about 10 g) |
| Tip-over | T+0.5 to 1.6 | Smooth arc from vertical to level, towards the target bearing. No corner in the trail. Passes 45 degrees at about T+1.0 |
| Apex and lateral run | T+1.6 to 2.2 | Apex 70-80 m up, about 120 m downrange; near-level for 100-150 m |
| Burnout | T+2.5 | Flame shrinks to nothing in 0.15 s. Speed about 400 m/s. The thick trail ends in a clean stop about 350 m from the ship |
| Dive | T+2.2 to 4.5 | Shallow descent (8-12 degrees) to hit height, flaring over the last 0.7 s |
| Run-in | T+4.5 to impact | Level, straight at hit height: 1.0-1.5 m above the water for a small boat, the aimpoint height (4-12 m) for a superstructure. Slowing gently to about 300 m/s at 8 km |

| Target range | Flight time | Note |
|---|---|---|
| 1 km | about 4.5 s | Dive runs straight into the target, no level run-in; apex lowered to 50 m |
| 4 km | about 13 s | |
| 8 km | about 27 s | |
| Under 0.8 km | not fired | Minimum range for the vertical arc |

| | Boost (T+0 to 2.5) | Post-boost |
|---|---|---|
| Flame | Core 0.08 m wide, 0.6 m long, near-white. Outer plume 1.6-1.8 m long (one missile length), 0.25 m wide, yellow to orange, flicker 25-30 Hz. A few sparks at ignition only | None. Dull red nozzle glow for 1 s, seen only from astern within 100 m |
| Trail colour | White to pale grey (sRGB 215/215/210), thinner and cleaner than the NSM booster trail | Faint grey-brown haze line, alpha 0.08-0.12 |
| Trail width | 0.2 m at the nozzle, 1.2 m after 2 s, 2.5 m after 6 s; slightly lumpy, bends with the wind | 0.12 m widening to 0.5 m |
| How long it hangs | 8-10 s, fading from the launch end first; the vertical stem and the bend stay visible longest | 2-3 s, so only the last 0.6-0.9 km behind the missile shows |

Read from the RTS camera:
- 300 m: missile mesh visible as a black dart with a white nose; flame, sparks and deck smoke all distinct.
- 800 m: a bright point on a thin white hook rising off the ship (the "candy cane"): vertical stem, bend, short flat top, clean end. Hook is about 80 m tall, so 25+ px.
- 1500 m: bright 2-3 px point during boost, white hook still readable for 8 s. After burnout: 2 px dark dot and a 1 px faint line (alpha floor 0.12 beyond 800 m). Deliberately much quieter than a heavy missile launch.
- Night: nozzle light and glow sprite carry the boost; nothing but the 1 s red dot after burnout.

## 4. Impact look

Scale rule: heavy missile fireball is about 30 m. Cube-root scaling for a 9 kg warhead gives at most 12 m; a shaped
charge puts most of its energy forward, so use 7 m (about 0.25x). Everything is faster and shorter-lived. All *estimates*.
Hole, scorch, lasting smoke and fire on a ship follow `impact_hole_design_spec.md` (hole 0.65 m nominal, scorch halo 1.6 m).

| Element | On a ship (superstructure) | On a small boat (7-12 m) |
|---|---|---|
| Flash, I+0.00 | White-yellow, 3 m across for 2 frames, light range 35 m, 0.15 s | Same |
| Fireball | 6-7 m across at I+0.15, biased back out of the entry side and upward; orange by I+0.1, black-laced by I+0.3, gone to smoke by I+0.7 | 7-8 m, swallows the middle third of the boat; a second, slower, redder fuel flare-up (5 m, sooty) at I+0.3 to 1.5 in 70% of hits |
| Smoke puff | Grey-brown ball 8-10 m across, rising 3 m/s, thinning in 8-10 s. Then 0.15-0.25 strength smoke from the hole for 30-60 s | Black fuel smoke column, 3-4 m wide, reaching 30-40 m in 20 s, leaning with the wind, feeding for 40-90 s or until the boat sinks |
| Sparks | 40-60, white-orange, 30-80 m/s, 0.4-1.0 s | 30-40 |
| Debris | 4-6 plate scraps 0.1-0.4 m, thrown 10-25 m, no smoke trails; 0-2 short trailing streaks (10-15 m) at most | 10-15 pieces of hull, console and canopy, 0.2-1.0 m, pale (fibreglass/aluminium), thrown 15-30 m, each with a 0.5-1.5 m white splash; 2-3 short smoking streaks |
| Water | Waterline hit only: white sheet 4-5 m high up the hull, 1.5 s | White spray ring 10 m across at I+0.1; foam patch around the wreck |
| Afterwards | 0.65 m hole, soot halo, flames 0.5-1.2 m in half of hits, light range 8 m | Boat stops dead, burns from the middle, settles; wreck fire 1.5-3 m tall |
| Miss / water hit | No fireball. Short flash under the surface, white column 9-10 m high and 3 m wide at the base (up in 0.3 s, down by 1.8 s), thin grey smoke puff in its top, foam ring to 8 m radius fading in 5-6 s, 4-6 small fragment splashes within 20 m | Same |

Read at distance: at 300 m lobes, sparks and debris are distinct; at 800 m a sharp flash, a small orange ball and a grey
puff (or black column on a boat); at 1500 m a noticeable flash point and then the smoke. Side by side with a heavy
missile hit it must look like a quarter of the size and a tenth of the aftermath.

## 5. Review checklist (in-game pictures)

1. Close-up (15 m) of the missile: black body, ivory dome nose, yellow and brown bands, four long clipped-delta wings with four small fins in line behind them in an X, recessed nozzle. Length 1.78 m against a scale bar. No plastic gloss.
2. Frame at T+0.1: white nose and flame coming out of one 0.42 m cell, cap shards in the air, light on the open doors. Flame and smoke stay within about 4 m, clearly small next to a heavy missile launch shot at the same camera range.
3. Frames at T+1 and T+6: pale grey deck cloud 3.5-4 m across with a lit and a shadow side, drifting downwind; gone by about T+8.
4. Module after 3 shots, at 15 m and at 300 m: three dark empty squares with broken lips and soot, no white dots in them; the other 21 caps clean with dots. The fired cells never refill.
5. Side view of the whole climb: vertical stem to about 12 m, smooth tip-over, apex 70-80 m, short level run, shallow dive to hit height. No kink anywhere in the trail.
6. Frame at T+4: thick white boost trail ends cleanly about 350 m out; beyond it only a faint thin line behind a flameless missile. Boost flame in earlier frames is about one missile length.
7. Views at 800 m and 1500 m: white hook off the ship readable during boost; missile still findable (2 px dot, 1 px trail) on the run-in.
8. Impact set: boat hit (7-8 m fireball, pale debris, black fuel column, burning wreck), ship hit (6-7 m fireball, 0.65 m hole with scorch), water miss (white 10 m column, no fire), each beside a heavy missile impact at the same range to show the size difference.
