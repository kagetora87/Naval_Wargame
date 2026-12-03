# Impact Hole, Scorch, Smoke and Fire Spread: Design Spec

Scope: the lasting damage mark a hit leaves on a ship: the opening, its torn lip, what is seen inside, scorch,
the smoke and flame that come out of it, and fire spreading from it. Generic, sized by weapon and hull material. No code.
Units: 1 Godot unit = 1 m. Times are seconds from impact (I+). `R` = nominal hole radius (half the table diameter).
Numbers marked *estimate* are not backed by `docs/reference/holes/README.md` or the owner's brief; they are tuning starts.
Colours are sRGB 0-255. Related: `nsm_design_spec.md` section 5 (explosion, column, fire), `lcs2_design_spec.md` (hull paint 150/153/155).

## 0. What is wrong today (pc4_24_I3.jpg, pc4_27_I10_side.jpg)

- The hit leaves a flat soot decal with a dark blot. There is no opening, no lip, no depth, no material response.
- In I10_side the red-brown fire stack and the black column start above the deck, at a point. Nothing connects them to
  the hull side where the missile went in. The hull under the column looks undamaged at 400 m.
- Scale check from I3: the LCS 2 (about 127 m) spans about 480 px, so 1 px is about 0.27 m at this camera. A 3 m hole
  is about 11 px, its scorch halo about 50 px. That is enough to read as a hole if contrast and depth are right.

## 1. Owner's intent (acceptance sentence)

"Ordnance leaves an impact hole with scorch marks around it and melting steel edges (if steel). Smoke pours from the
hole and fires spread from it. Holes are ragged, but not jagged." Every section below serves this sentence.

## 2. Size table by weapon class

| | Heavy anti-ship missile (NSM, 120 kg) | Light missile (Hellfire, 9 kg) | Gunfire (57 mm) |
|---|---|---|---|
| Hole diameter (2R) | 2.5-3.5 m, nominal 3.0 | 0.5-0.8 m, nominal 0.65 | 0.1-0.3 m, nominal 0.2 |
| Outline aspect (long : short) | 1.0-1.5, long axis along the flight path (Stark: 3 x 4.5 m) | 1.0-1.3 *estimate* | 1.0-1.2 *estimate* |
| Penetrates | Yes. Detonates 3-8 m inside (*estimate*); adds a blast vent breach (section 4.4) | Skin and one compartment (*estimate*) | Skin only or dent; no deep structure. 30% holes, 70% dents on steel; 60/40 on aluminium (*estimate*) |
| Petal count / length | 6-9 / 0.4-0.7 R (0.6-1.05 m) *estimate* | 4-6 / 0.3-0.6 R (0.10-0.20 m) *estimate* | Raised or sunk lip only, 0.02-0.06 m *estimate* |
| Soot ring outer radius | 2.2 R = 3.3 m *estimate* | 2.5 R = 0.8 m *estimate* | 0.2-0.5 m spot |
| Full scorch halo radius | 4.5 R = 6.8 m *estimate* | 5 R = 1.6 m *estimate* | none beyond the spot |
| Upward streak length | 6-10 R = 9-15 m *estimate* | 6-9 R = 2-3 m *estimate* | 0.3-0.8 m smudge *estimate* |
| Smoke strength (1.0 = NSM column) | 1.0, heavy 90 s then as long as fire burns | 0.15-0.25, 30-60 s *estimate* | wisp 3-5 s per hit *estimate* |
| Fire strength | 1.0, flames 3-6 m out of the hole | 0.2, flames 0.5-1.2 m; sustained fire in 50% of hits *estimate* | 5% of hits start a 0.3 m flame for 20 s *estimate* |
| Secondary fire patches | 3-5 | 0-1 | 0 (see cluster rule) |

- Other weapons: diameter (m) = 0.18 x (warhead kg)^0.59. *Estimate*: fitted to the two brief values; it gives 3.6 m for
  the Exocet (165 kg) against the Stark's 3 x 4.5 m. Scorch, petals, smoke and fire scale with R and with (diameter / 3.0).
- Each hit randomises diameter within its range, aspect, rotation, petal layout and lip variant, so no two holes match.
- 57 mm cluster rule (*estimate*): 8 or more hits inside a 4 m circle merge their soot spots into one blotchy patch and
  may start one smouldering fire (strength 0.1). This is the only way gunfire produces lasting smoke.

## 3. "Ragged but not jagged" (the outline rule)

Ragged = an irregular, torn outline. Not jagged = no sawtooth, no star, no glass-shard spikes. Torn plate curls and sags.

| Component | Lobes around the outline | Amplitude | Note |
|---|---|---|---|
| Base | ellipse per table aspect | - | never a circle, never symmetric |
| Low frequency | 2-3 | +-15 to 20% of R | makes the hole lopsided: one bulge, one flat side |
| Mid frequency | 5-9 (one per petal) | +-6 to 10% of R | scallops between petal roots |
| High frequency | above 12 | not allowed in the outline | fine detail goes into normal/roughness only |

All values *estimate*. Hard limits:
- Minimum outline curvature radius 0.06 R (9 cm on a 3 m hole). No convex point sharper than about 100 degrees.
- Tear cracks between petals are allowed: 2-4 per large hole, 0.2-0.5 R long, running outward from the lip, narrow,
  with a rounded root and a slightly lifted edge. They are the only sharp features, and they point away from the hole.
- Petal tips are rounded and curled (roll radius 0.03-0.08 R), like peeled tin, not triangles.
- Edge thickness is visible: plate 8-12 mm steel, 6-10 mm aluminium (*estimate*) drawn as a bright torn rim
  1-2 cm wide in the normal map, exaggerated to 3-4 cm so it survives mip-mapping at 40 m.
- 57 mm holes: near-round, +-10% irregularity, sunk dished rim 1.5 x the hole diameter. Dents are the same dish with
  no opening: paint cracked in a star of 4-6 fine lines, bare metal at the centre, small soot spot.

## 4. The opening must be a real opening

### 4.1 Depth
The hull surface is actually removed inside the outline and a modelled, recessed damage cavity sits behind it,
1.0-1.5 R deep (*estimate*). When the camera orbits, the far wall must shift against the lip (parallax). A dark texture
on the hull surface fails this spec regardless of how good the texture is.

### 4.2 What is seen inside (heavy missile, scaled down for Hellfire)
- Back wall: charred bulkhead, buckled, not flat. Albedo 20/18/16 to 45/38/32, never pure black, roughness 0.9.
- One broken deck edge crossing the opening as a thick horizontal slab (a 3 m hole almost always spans a deck),
  sagging 5-10 degrees, with its torn end pointing at the viewer. This is the strongest "it is a ship inside" cue.
- 2-4 bent frames or stiffeners (vertical ribs 0.1-0.15 m deep), one snapped; hanging cable loops and a bent pipe;
  light ash-grey debris (110/105/100) on the lower edge so the interior is not uniformly dark.
- Fire inside while burning: a flickering warm glow on the back wall and frame edges, 255/140/40, strongest at the
  bottom rear, flicker 4-9 Hz, 30% depth (*estimate*). After the fire dies: glow fades over 60 s to dull embers
  (180/40/15) in 3-6 spots, then dark; sunlight still catches the deck edge and frames at the right sun angle.
- Hellfire: cavity 0.4-0.6 m deep with one frame and torn insulation. 57 mm: a dark recessed pit 0.1 m deep, no interior.

### 4.3 Torn lip
- Entry: 65-80% of petals bend inward, 30-70 degrees from the hull plane, leaning along the flight path (the far-side
  lip is pushed in deepest; the near-side lip is cleaner). Reference: Stark plating "torn and petalled inward".
- Blast return (delay fuze, heavy missile only): 20-35% of petals, mostly on the upper edge, are bent outward
  10-40 degrees and the plating around the hole bulges outward 0.05-0.1 R out to 1.6 R (*estimate*). The bulge and the
  "hungry horse" dishing between frames go in the normal map and, within 1.6 R, in real geometry.
- Hellfire: all petals inward, no bulge. 57 mm: lip only.
- Paint is stripped to bare metal for 0.1-0.25 R outside the lip, with a chipped, non-uniform boundary.

### 4.4 Blast vent breach (heavy missile only)
One second opening where the internal blast got out: the deck above the hit or a panel 2-4 R away (*estimate*). Size
0.4-0.7 x the entry hole, all petals outward, plating bulged. It gets its own soot ring (no flight-path lean) and is the
first place fire spreads to. Smoke share: 30% from the vent, 70% from the entry hole (*estimate*).

## 5. Hull material response

### 5.1 Steel (Arleigh Burke, frigates): edges glow, then cool
Temperatures and colours are from the reference; times and brightness are *estimates*. The glow is a band along the
torn rim and petal tips, 0.05-0.12 R wide, brightest at thin tips. It is emissive, strong enough to trigger bloom.

| I+ | Temperature look | Colour | Relative brightness |
|---|---|---|---|
| 0-2 s | above 1000 C, orange-yellow | 255/190/90 | 1.0 |
| 2-8 s | orange | 255/130/40 | 0.6 |
| 8-20 s | about 800 C, cherry red | 220/50/20 | 0.3 |
| 20-45 s | about 600 C, dull red | 120/20/10 | 0.1 |
| 45-70 s | fades to dark | - | 0 |

- While flame is licking out, the upper lip stays between dull and cherry red and pulses slowly with the flames.
- Cooled edge: temper-colour bands parallel to the rim, each 0.02-0.05 R wide, going outward: blue 60/85/130, purple
  95/70/110, brown 120/85/55, straw 190/165/95, then soot. Low saturation; a close-up reward, invisible beyond 150 m.
- Petals sag a little as they cool (5-10 degrees over the first 20 s). After hours-long fire: nearby plating warps
  (reference: Stark superstructure); show as stronger dishing within 3 R after 120 s of burning (*estimate*).
- Bare burnt steel rusts fast: rust-brown 120/72/45, roughness 0.85, appearing in the stripped zone over 120 s (*estimate*).

### 5.2 Aluminium (LCS 2, the current target): edges slump and bead, almost no glow
- No glow curve. At most a faint orange rim for 1 s at 15% of steel brightness (*estimate*). Light at the hole comes
  from the fire inside, not from the metal. This is the key visible difference from a steel ship.
- Slump: the lip softens instead of holding crisp petals. Fewer petals (4-6 on a heavy hit), thicker rounded edges, the
  upper lip drooping down into the opening like a heavy curtain, the lower lip sagging outward.
- Runs and beads: 6-12 frozen dribbles below the lower lip, 0.1-0.4 R long, ending in beads of 2-6 cm (*estimate*);
  smaller beads sit along the rim. Bright silvery metal 200/202/205, metallic 1, roughness 0.25-0.35: they catch the
  sun as small sparkles against the soot, which is how aluminium reads at distance.
- Oxide: white-grey crust 205/203/196, roughness 0.9, in a broken band 0.1-0.3 R wide around the rim and on run edges.
- The hole grows while the fire burns: diameter +15-20% over the first 120 s of sustained fire, mostly upward, and
  secondary fire patches (section 8) each melt through a small slumped opening of their own. *Estimate.*
- Soot, brown and yellowed paint zones are the same as on steel; the rust tone is replaced by the oxide grey.

## 6. Scorch zones

Sizes relative to R. All sizes, opacities and growth times are *estimates*; the zone order, colours and the upward
lean are from the reference (soot black, then brown blistered paint, then a yellowed band; grey-white blisters beyond).

| Zone | Radial extent | Colour | Opacity | Surface |
|---|---|---|---|---|
| A. Soot | lip to 2.2 R | 18/16/15 | 0.95 at lip to 0.8 | matt, roughness 0.95; paint gone in patches showing bare metal or oxide |
| B. Blistered | 2.2-3.5 R | 92/62/40 with grey-white blisters 185/180/170 | 0.7 to 0.4 | blisters 2-8 cm and peeled flakes in normal map, roughness 0.6-0.9 mottled |
| C. Discoloured | 3.5-4.5 R | 168/160/130 (yellowed grey) | 0.35 to 0 | paint intact, slightly glossier (roughness -0.05), soft outer edge |

- Zone borders are uneven: lobes follow the petal layout and plate seams, with 20-30% radial variation. No concentric
  ring may be traceable as a circle.
- Flight-path smear: zones stretch 1.3-1.6 x on the exit side of an oblique hit.
- Upward streak (the signature mark; reference: "broad halo above the hole, streaking upward"): a tapering plume of
  zones A-B-C painted up the hull from the upper lip. Length per table; width 2.5 R at the hole, widening to 4 R, then
  fraying into 5-8 separate fingers. It leans with the apparent wind (true wind minus ship velocity), up to 35 degrees,
  so on a ship under way it trails aft. It continues over the deck edge onto superstructure faces in its path.
  Below the hole the scorch is short: 1.2 R, plus the metal runs (5.2) or thin soot drips.
- Growth: at I+0.1 s the blast flash stamps zone A at 60% of final size and zones B-C at 30%, with no streak. While the
  fire burns the zones grow to 100% over 120 s and the streak lengthens at about 0.1 m/s (heavy) until full length.
  When the fire is out, growth stops and the mark stays for the rest of the battle. Marks never fade or shrink.
- Lean is recorded as it grows: if the ship turns, new growth follows the new apparent wind, giving a bent streak.
- Waterline hits: scorch stops at the wet line; the lowest 0.5 m is washed thin and streaked with grey salt.

## 7. Smoke and flame come out of the hole

- Source is the opening itself: an emitting area the shape of the hole, set 0.2 R inside the hull plane, so smoke is
  first seen behind the lip and is occluded by it. No emitter floats above the ship.
- Flow split (*estimate*, standard compartment-fire behaviour): smoke and flame leave through the upper half of the
  opening; the lower half stays clearer, showing the glowing interior (air is being drawn in there).
- Leaving the hole: smoke rolls outward 0.5-1.0 R at 3-6 m/s (heavy; scale by weapon), turns upward within 1 R, then
  climbs the hull side as an attached layer 0.3-0.8 m thick, speeding up to 4-8 m/s. It is thick, lumpy and near-black
  (25/22/20) here, lit orange from below while flame is out. *Estimate.*
- At the deck edge it rolls over, detaches and feeds the existing column (nsm spec section 5). The column's base is
  therefore a slanted smoke sheet on the hull side, not a round stem on the deck. Lean follows the apparent wind and
  matches the scorch streak direction: smoke path and streak must overlap.
- Flames: tongues lick out of the upper lip and bend upward along the hull, per-table length, orange with dark tips,
  attached to the surface for the first third. They surge every 2-5 s (*estimate*). In the first 10 s on a heavy hit
  a fuel-fed jet roars straight out 1.5-2 R before bending up (reference: leftover missile fuel fed the Stark fire).
- A warm light sits just inside the hole, not outside, so the lip is rim-lit from behind and the glow spills up the hull.
- Vent breach and secondary patches use the same rule at their own scale. Hellfire: one thin attached ribbon that
  thins out 5-8 m above the hole with no tall column. 57 mm: a grey puff per hit.

## 8. Fire spread from the hole

All values *estimate*. Fire spreads inside the ship and breaks out through the skin; it does not crawl across paint.

| | Heavy missile | Light missile | 57 mm |
|---|---|---|---|
| First secondary patch | I+20 s, at the vent breach | I+40 s, 50% chance | none |
| Further patches | I+45, 80, 130, 200 s (3-5 total by damage roll) | - | - |
| Spread speed along the hull | 0.05 m/s (3 m per minute) | 0.02 m/s | - |
| Max extent from the hole | 8 R = 12 m (about 2 compartments each way, 2 decks up) | 3 m | - |
| Patch size | 0.3-0.6 x the entry hole | 0.3 m | - |

- Direction bias: 60% upward, 25% downwind/aft, 15% forward. Never below the waterline.
- Patches appear at believable outlets first: doors, vents, windows, hatches, deck seams; then as burn-through.
- Each patch runs a 15 s lead-in before flame shows: paint yellows (zone C), browns and blisters (zone B), a thin grey
  wisp leaks, then flame breaks out and soot (zone A) spreads. The blistering front is thus always ahead of the fire, and
  the player can see where the fire is going. Steel: the patch centre glows dull red before burn-through. Aluminium:
  the patch sags, greys, then slumps open with beads and runs (5.2).
- Between the hole and each patch a faint zone C trail (opacity 0.2) links them once the patch is burning.
- Damage control or burn-out stops spread: flames shrink over 20 s, smoke turns grey-white (150/148/145) and thin
  for 60 s, glow dies per 4.2. Holes, lips, scorch and melted metal remain.

## 9. Readability

| Distance | Must read |
|---|---|
| 40 m | Plate thickness, curled petals, cracks, beads/runs or temper colours, blisters and flakes, deck edge and frames inside with parallax, smoke rolling out from behind the lip |
| 300 m | Lopsided dark opening that is darker and deeper than its soot ring, bright rim (glow on steel, sparkle on aluminium), interior fire glow, upward streak, attached smoke sheet, each secondary patch |
| 800 m | Hole as a 5-6 px dark core with an orange point inside, a 25 px scorch blotch with a clear upward/aft tail, smoke visibly starting at the hull side |

- Contrast order at all distances: interior glow > rim > hull paint > zone C > zone B > zone A > hole interior shadow.
- Small holes do not get bigger at distance. Hellfire reads at 300-800 m by its scorch (12 px at 400 m) and its glow
  point; 57 mm reads as a peppered cluster of soot specks, and close up as dishes and pits.
- Distance fallback keeps the silhouette: lip geometry simplifies, cavity becomes a recessed textured pocket, glow stays.

## 10. Assets (no primitives)

Everything is a modelled mesh or an authored/photo-sourced texture set (albedo, normal, roughness/metal, emissive).
- Lip kits: 4 heavy, 3 light variants each for steel and aluminium, sculpted with curled petals, cracks, bulge ring;
  aluminium kits include runs and beads. 57 mm: 4 hole and 4 dent stamps (normal-map depth, pit geometry at close LOD).
- Damage cavities: 3 heavy, 2 light modelled interiors (bulkhead, deck edge, frames, cables, debris) with emissive masks.
- Vent breach kits: 2 per material. Scorch sets: zone textures, 4 streak variants, 4 blister/peel sets, growth masks.
- Detail lives in normal and roughness maps: blisters, flakes, dishing, soot grain, oxide crust, torn-edge thickness.
- Smoke and flame use the existing baked flipbooks from the NSM spec; only their source shape and path change.

## 11. Reviewer checks

1. Orbit at 40 m: does the back wall move against the lip? If not, it is a sticker. Fail.
2. Trace the outline: any sawtooth, star point or regular scallop? Fail. Any perfect ellipse? Fail.
3. LCS 2 hit: any long-lasting orange glow on the metal itself? Fail. Silver beads and white-grey oxide present? Pass.
4. Steel hit: rim follows the 5.1 curve and is dark by I+70 s unless flame is on it.
5. Pause at I+5 s, 300 m: smoke visibly comes out of the opening and climbs the hull; nothing starts in mid-air.
6. I+120 s: streak leans with the apparent wind and the smoke path lies over it; 2 or more secondary patches burning.
7. NSM hole next to a Hellfire hole next to 57 mm hits: three clearly different scales, about 3 m, 0.65 m, 0.2 m.
