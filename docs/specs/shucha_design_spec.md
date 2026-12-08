# China Coast Guard cutter 1301 ("Shucha II" class) design spec

Authority: `docs/reference/shucha/ref1..ref12.jpg` (renders of one commercial model). Public figures are used only for length and draught. Tags:
**[P]** published, **[E]** estimated from the refs. Everything without a tag is [E].

## 0. Conventions, method, uncertainty

- Metres. +Y bow, +X starboard, +Z up. Z = 0 design waterline, Y = 0 midships. Headings are degrees clockwise from the bow, seen from above.
- **Size used.** LOA 98.0 [P]: stem head Y = +49.0, transom Y = -49.0. Draught 5.0 [P] (keel Z = -5.0). Beam 13.4 at the hull side, 13.9 over the
  bridge deck wings [E, from the refs, not published].
- **Where the figures come from.** Wikipedia's China Coast Guard ship list puts 1301 (Shengsi) in Shucha II but gives no dimensions. 98.0 x 15.2 m,
  3,000/3,980 t is published for the class lead type (Haijian 83, navypedia) and repeated for "Haijing 1301" by one aggregator page. I could not
  confirm that the 2005 figures apply to this later hull, so treat LOA as medium confidence.
- **Why the beam is not 15.2.** The plan view (ref2) has length:beam 7.3:1; the published pair is 6.45:1. At LOA 98 the refs give deck heights of 2.6
  to 2.75 m (believable) and a 13.4 m beam. I kept the refs' proportions because the hullform is the priority. See 9.1 for the one-number change if
  15.2 is wanted.
- **Standard-size items disagree with the published length.** At LOA 98 the model's rails are 0.9 m and its lifeboats 5.6 m, not 1.1 m and 7.5 m.
  Build rails at 1.0 m and lifeboats as drawn here; do not rescale the ship to fit them.
- **Which side each ref shows.** Port: ref4, ref7 (port bow), ref8. Starboard: ref3, ref5, ref6, ref9. ref2 top plan (bow left, image top =
  starboard). ref10 from astern (image right = starboard). ref11 and ref12 from ahead (image left = starboard). ref1 is a montage of both sides and
  both ends.
- **How measured.** Y positions and widths from ref2 (1,744 px for 98 m, 0.0562 m/px). Heights from ref10 (transom width taken as 13.2 m) and chained
  by deck in ref4 and ref8. ref4 is shot from the quarter, so its lengthwise scale is not uniform; I used it for heights and ordering only.
- **Uncertainty.** Y +/-1.0 m. Half-breadths +/-0.3 m. Deck heights +/-0.3 m relative, +/-0.5 m absolute. Underwater form +/-0.5 m. Small fittings
  +/-1 m. Fix proportions against same-angle renders first.

## 1. Hull

**Form.** High-freeboard patrol hull, white, with the superstructure sides flush with the hull side amidships. Straight raked stem, about 33 degrees
from vertical above water, sharp at the waterline and rounding into the keel at Y = +40 (forefoot radius about 4 m). **No bulbous bow in the refs**
(ref4, ref11; see 9.3). Bow sections are a plain V with moderate flare and no knuckle; the deck plan at the bow is full and spoon-shaped (3.0 m
half-breadth only 3.3 m aft of the stem head). Sheer: the 01 deck is level at Z = 6.3 from the flight deck to Y = +28, then rises smoothly to 7.4 at
the stem head. Sides are vertical from Y = +8 to -25. Aft of Y = -30 there is one knuckle at Z = 2.5: vertical above it, leaning in about 20 degrees
below it down to the waterline. Flat vertical transom, immersed 0.5 m at the sides and 1.0 m on the centreline. Bottom: flat keel from Y = +38 to -22,
bilge radius about 1.5 m amidships, then the bottom rises aft in a shallow V (deadrise about 12 degrees) to the transom. A centreline skeg carries the
keel line aft to Y = -34 and ends in a raked edge. No bilge keels or stabiliser fins are shown.

**Appendages** (ref4, ref5, ref10). Two shafts at X = +/-3.3. Each: a faired bossing leaving the hull at Y = -27, an exposed shaft 0.35 in diameter
with one coupling sleeve (0.6 diameter, 1.2 long), one single-arm strut just ahead of the propeller, hub at Y = -41.5, Z = -2.9. Propellers 2.8 in
diameter, **5 blades**, skewed, bronze. Two spade rudders at X = +/-3.3, stock at Y = -44.5: trapezoid, 2.2 chord at the top, 1.7 at the bottom, 2.7
deep (Z -0.9 to -3.6), aerofoil section. Shafts, struts and rudders are anti-fouling red.

**Station table.** hb = half-breadth. "01 edge" is the hull side at 01 deck level (Z of the "01 deck" column). Round the bilge below the waterline;
straight side between waterline and 01 edge unless noted.

| # | Y | hb at WL | hb at 01 edge | 01 deck Z | Keel / profile Z | Note |
|---|---|---|---|---|---|---|
| 1 | +49.0 | - | 0 | 7.4 | +7.4 | Stem head |
| 2 | +47.0 | - | 2.1 | 7.2 | +4.3 | Stem profile above water |
| 3 | +44.6 | 0 | 3.4 | 7.0 | 0.0 | Stem at waterline |
| 4 | +42.0 | 1.0 | 4.1 | 6.8 | -3.2 | |
| 5 | +39.0 | 1.9 | 4.75 | 6.6 | -4.8 | |
| 6 | +35.6 | 2.9 | 5.15 | 6.5 | -5.0 | |
| 7 | +32.0 | 3.7 | 5.5 | 6.4 | -5.0 | |
| 8 | +28.0 | 4.5 | 5.85 | 6.3 | -5.0 | |
| 9 | +22.0 | 5.4 | 6.2 | 6.3 | -5.0 | |
| 10 | +15.0 | 6.1 | 6.5 | 6.3 | -5.0 | |
| 11 | +8.0 | 6.6 | 6.7 | 6.3 | -5.0 | Parallel body starts |
| 12 | 0.0 | 6.7 | 6.7 | 6.3 | -5.0 | |
| 13 | -17.0 | 6.7 | 6.7 | 6.3 | -5.0 | |
| 14 | -30.0 | 6.4 | 6.7 | 6.3 | -3.6 (skeg -5.0) | Knuckle at Z 2.5 starts, hb 6.7 |
| 15 | -40.0 | 6.0 | 6.6 | 6.3 | -2.0 | Knuckle hb 6.6 |
| 16 | -49.0 | 5.7 | 6.6 | 6.3 | -1.0 (sides -0.5) | Transom |

**Deck levels.** Main deck Z = 3.7 (inside the hull forward; open to the sky in the boat wells and open at the sides under the flight deck aft). 01
deck Z = 6.3: forecastle and flight deck, one level. 02 deck Z = 9.0. 03 deck (bridge deck) Z = 11.7. 04 (wheelhouse roof) Z = 14.3.

**Shell top along the side.** Stem to Y = +13.3: 01 deck edge with open rails (a solid bulwark 0.5 high wraps the stem for the first 3 m only). Y =
+13.3 to +8.65: shell up to 02. At Y = +8.65 the top edge ramps up at 45 degrees (a 2.7 m fashion plate) to
03. Y = +8.65 to -7.1: shell up to 03. Y = -7.1 to -13.9: shell up to 02 (lifeboat recess above). At Y = -13.9 the shell ends in a vertical edge from
    02 down to 01, then sweeps down in a concave quarter-ellipse (3.3 long, 2.6 drop) to the main deck at Y = -17.2. Y = -17.2 to -35.7: shell stops
    at the main deck (boat wells, rails only). Y = -35.7 to -49: shell to the main deck, then the portal frames of 2.6, then the flight deck edge.

## 2. Superstructure

All blocks white, walls vertical unless noted. hw = half-width.

| ID | Block | Y range | hw | Base Z | Top Z | Shape notes |
|---|---|---|---|---|---|---|
| A | Forward deckhouse | +21.3 to +13.3 | 4.2 | 6.3 | 9.0 | Walkways 2.0 wide outboard on the 01 deck. One door 0.8 x 1.9 each side (ref6, ref7). Two rectangular windows each side |
| B | Full-beam link | +13.3 to +8.65 | 6.7 | 6.3 | 9.0 | Flush with the hull side. Its roof and A's roof are one 02 deck |
| C | Main block | +8.65 to -7.1 | 6.7 | 6.3 | 11.7 | Two decks. Flat front face with 7 square black windows 0.6 x 0.6 at Z 10.3 (ref12). 03 deck on top overhangs 0.25 each side (hw 6.95) and at the front |
| D | Wheelhouse | +3.6 to -3.7 | 5.0 | 11.7 | 14.3 | See 2.1 |
| E | Funnel casing | -7.1 to -17.2 | 2.5 | 9.0 | 11.7 | Stands in the lifeboat recess; 03 deck continues on top of it only |
| F | Funnel | -7.4 to -13.0 | 2.3 | 11.7 | 16.9 | See 2.2 |
| G | Aft tower (hangar front) | -17.2 to -23.7 | 2.6 | 6.3 | 11.7 | Roll-up door in the aft face (5). Roof deck is wider: hw 3.6, Y -16.6 to -24.0, slab 0.25 thick, rails |
| H | Flight control cabin | -18.3 to -22.9 | 2.3 | 11.7 | 14.2 | On G's roof. Corners chamfered 0.6. Aft face: 2 windows 1.8 x 1.1. Each side: 2 windows 1.1 x 1.1 plus one pane on each chamfer. Roof slab overhangs 0.15, rails on top |

**2.1 Wheelhouse (D).** Front face in three facets: centre flat 6.6 wide, corners chamfered at 45 degrees (1.7 x 1.7 in plan). The front leans forward
12 degrees (top ahead of the sill). **9 front windows** in three groups of three, each 1.1 wide x 0.8 high, sill Z = 12.8, 0.12 mullions, 0.35 between
groups; the outermost pane each side sits on the chamfer. Each side: 4 windows 1.0 x 0.75 (ref8), unevenly spaced (one, gap 1.4, then three). A 0.5
high fascia above the front windows, slightly bowed in plan, carries black characters "中国 [crest] 海警", 0.45 high (ref12). Roof slab overhangs 0.2. The
03 deck ahead of the wheelhouse is 5.0 long and open, with rails.

**2.2 Funnel (F).** One angled stack, 4.6 wide. Side profile as (Y, Z) points: front foot (-7.4, 11.7), front top (-8.2, 16.2), aft tip (-13.0, 16.9),
notch (-11.8, 15.1), aft foot (-12.4, 11.7). So the front leans aft 10 degrees, the top slopes up toward the stern, and the upper aft part overhangs
as a wedge with a sloping grey underside (ref8, ref9). The top is a recessed black well 0.4 deep with two rectangular uptakes 0.9 x 1.2 side by side
at its forward end. Front face: one black vertical louvre strip 0.35 x 2.6. Each side: the coast guard crest, 1.5 high, centre Y = -9.7, Z = 14.3.

**2.3 Mast.** Lattice, raked aft. Four tube legs (0.18 diameter) from a 2.2 x 2.2 base on the wheelhouse roof (Y -1.2 to -3.4, Z 14.3) converging to a
0.9 x 0.9 head at Y = -6.5, Z = 22.5; the forward pair rake 29 degrees from vertical, the aft pair 23. Horizontal rungs every 0.9 and diagonal braces
on the side faces (tubes 0.08). Platforms, all with 1.0 m rails: Z = 16.4 (1.6 x 1.6), Z = 19.0 (main yard platform, 6.0 wide x 1.6 long, the widest
thing on the mast), Z = 20.9 (1.4 x 1.4), Z = 22.5 (top cage 1.2 x 1.2, 1.5 high). Pole and whip aerials above to Z = 25.5. No radar scanner is
modelled in the refs (see 4, 9.5).

**2.4 Lifeboat recesses.** Each side, Y = -7.1 to -17.2, from the hull side in to block E (4.2 deep), floor is the 02 deck, open to the sky. From Y =
-13.9 to -17.2 the 02 deck is an open-sided platform with a covered 01 deck space under it. Stairs 02 to 03 at Y = -14.2 to -17.2, X = +/-3.2, 0.9
wide.

**2.5 Shell door recess.** Each side, Y = -11.5 to -13.4, Z = 6.4 to 8.8: a plain grey door set 0.3 into the hull side (ref4, ref9).

**2.6 Forward side bay.** Each side, Y = +14.5 to +5.5, Z = 6.5 to 8.8 (9.0 long x 2.3 high), corners rounded 0.5, a 0.15 dark grey frame. Recess 1.2
deep, holding white stacked horizontal panels (it reads as a stowed accommodation ladder or boarding equipment; ref6, ref8). It straddles the B/C
joint.

**2.7 Boat wells (RHIB bays).** Each side, Y = -17.5 to -35.7, from the hull side in to X = +/-3.45, open to the sky, floor is the main deck (Z 3.7).
Inboard wall is plain white, Z 3.7 to 6.3, with the 01 deck strip on top. The wells are open at their aft end into the space under the flight deck.

**2.8 Flight deck.** Z = 6.3, slab 0.5 deep at the edge. Full beam (hw 6.65) from Y = -35.7 to -49.0. A centre strip, hw 3.45, runs forward from it to
the aft tower G. The strip widens to full beam through a concave fillet each side over Y = -32.0 to -35.7 (ref3 starboard is clearly curved; ref2 port
looks more like a straight 45 degree chamfer, see 9.4).

**2.9 Open stern structure.** Under the full-beam flight deck the main deck is open at the sides and stern through portal frames, opening height Z 3.7
to 5.8. Each side, from forward: 4 openings 1.9 long with pillars 0.6 wide, all leaning 25 degrees (top forward), then 2 upright openings 0.9 wide
with 0.5 posts, then the corner post. Transom: 4 openings; from the centreline a 1.1 post, then 2.6 wide, 0.95 post, 2.1 wide, 0.4 corner. Inside is
dark; model the main deck, a back wall at Y = -35.7 and the underside of the flight deck with beams every 1.2. A small mooring winch (drum 0.5 x 1.2
on an A-frame) shows in each outer transom opening (ref10).

## 3. Fittings

- **Foredeck** (ref2, ref7). Anchor windlass, black, on the centreline at Y = +35.9: 2.6 wide, 1.6 long, two gypsies with warping heads, drum diameter
  1.4. Two mooring winches at Y = +31.7, X = +/-2.4: drums 1.5 flange diameter x 1.5 wide, axis athwartships, black flanges, pale grey wire on the
  drum, on black cradles. Chain stoppers at Y = +38.6, X = +/-1.7. Double bollards (black, posts 0.35 diameter x 0.6) at Y = +33.4, X = +/-4.0 and Y =
  +27.8, X = +/-4.4. Roller fairleads at Y = +30.1, X = +/-4.1 and in the bulwark at the stem. Mushroom vents (white, 0.5 diameter) at Y = +33, X =
  +/-2.8 and Y = +22.7, X = +/-5.2.
- **Anchor pockets.** Each side: a black square recess 1.3 x 1.4, centre Y = +32.7, Z = 2.7, with a black stockless anchor (ref6). No hawse pipe on
  the stem itself.
- **Forward pylon.** White tapered post on the 02 deck at Y = +14.3, X = 0: 1.0 x 0.8 at the base, 0.5 x 0.4 at the top, 2.6 high (ref8, ref12).
- **Lockers.** White boxes 1.2 x 0.8 x 0.7 at the four corners of the 02 deck and along the boat wells.
- **Water monitors (orange).** Two, on the 03 deck front corners at Y = +7.4, X = +/-5.7: conical pedestal 0.6 base x 1.0 high, elbow body, barrel 2.2
  long tapering 0.25 to 0.15. Rigged (see 5).
- **Wheelhouse roof** (ref11, ref12). Starboard: satcom radome 2.2 diameter on a 0.9 drum, top Z = 17.3, at Y = -0.6, X = +4.0; ahead of it an EO
  turret (0.5 ball on a 1.3 post) at X = +4.6 and a searchlight (0.6 diameter x 0.7 drum on a 1.5 post) at X = +3.2, both at Y = +2.6. Port: a
  searchlight at X = -3.0 and an EO/camera unit at X = -4.4, same Y. Three small domes 0.6 to 0.8 diameter on 1.2 posts at Y = +2, X = +4.2, 0 and
  -3.5. One dome 1.4 diameter just ahead of the mast foot on the centreline.
- **Aft satcom dome.** 1.9 diameter on a 0.8 pedestal on the flight control cabin roof, Y = -20.7, X = +0.5, top Z = 17.0. One 0.7 dome on a post on
  G's roof, port side.
- **LED name boards.** One each side of the wheelhouse roof edge, Y = +2.6 to -3.7, Z = 14.4 to 15.15: black panel 6.3 x 0.75 x 0.15 with red
  dot-matrix "中国海警 1301" (emissive).
- **Lifeboats.** Two totally enclosed orange boats, 5.6 long x 2.1 wide x 2.3 high, centre Y = -10.7, X = +/-5.0, keel Z = 10.2. Small raised helm
  cupola at the aft end, grey grab-line loops along the sheer, side hatch, propeller in a nozzle. Each hangs from a pair of white hinged davit arms
  3.2 high standing on the 02 deck at Y = -8.4 and -13.0, with a winch box between them.
- **RHIBs and cranes.** One per well on a white cradle on the main deck, centre Y = -20.5, X = +/-5.3: 5.6 long x 2.1 wide, tube 0.5 diameter,
  outboard motor, centre console. Starboard tubes black, port tubes light grey (ref2). A white knuckle-boom crane on a 1.6 pedestal stands at the
  forward end of each well (Y = -18.3, X = +/-4.3), boom 3.5 folded over the boat.
- **Stairs.** Inclined ladders 0.8 wide with handrails: 01 to 02 on the front of A (one athwartships at the centre, one fore-and-aft on the starboard
  side, ref7); 02 to 03 on the front of C at X = +2.2; 02 to 03 by the funnel casing (2.4); 03 to the mast platforms by the mast's own rungs.
- **Rails.** 1.0 high, three bars, 0.04 tube, stanchions every 1.5, on every open deck edge. The forecastle and flight deck use panel-style rails:
  rounded-corner loops 2.0 long with two inner bars.
- **Side lights.** Round portholes 0.4 diameter at Z = 5.0 from Y = +8 to -13, about 20 each side, mostly in pairs 0.9 apart (ref4). Rectangular black
  windows 0.5 x 0.7 at Z = 7.6 and Z = 10.3 along block C.
- **Staffs and flags.** Jack staff at Y = +48.5, X = 0: 2.2 high with a 0.9 x 0.6 PRC flag. Ensign staff at Y = -48.6, X = 0: 7.5 high with a 2.9 x
  1.9 PRC flag. **No dress-ship flag lines** and no stays for them.

## 4. Sockets

**None.** The refs show no gun, CIWS, missile, decoy launcher or large radar. The two satcom radomes, the EO units and the searchlights are small and
belong to the ship. Two things for the owner to decide: `Helo_Spot` (empty at X 0, Y -40.8, Z 6.3, heading 000) if the game parks a helicopter, and a
pair of navigation radar bar scanners on the mast platforms at Z 16.4 and 20.9, which a real cutter would carry but this model omits (9.5).

## 5. Moving parts (0-1 controls, names per `ships/ModelRig.cs`)

| Control | What moves | 0 | 1 |
|---|---|---|---|
| `Hangar_Roll` | Slatted shutter in the aft face of G: 3.8 wide x 3.9 high, Z 6.3 to 10.2, in a 0.15 frame. Origin on the top edge. Model a dark interior 6 deep behind it | Closed | Raised 3.7 straight up into a 0.5 header box inside G (the bottom slat stays visible) |
| `Monitor_P`, `Monitor_S` | Water monitors: `_Train` about the vertical pedestal axis, `_Elev` about the elbow, `_Muzzle` empty at the nozzle for the jet effect | Stowed heading 000, level | Limits in settings; suggest train +/-150, elevation -10 to +60 |
| `Lifeboat_Davit_P`, `_S` (optional) | Both arms and the hung boat pivot about a fore-and-aft axis at the arm feet (X = +/-5.9, Z = 9.0) | Stowed inboard | Swung 45 degrees outboard; boat centre moves to X = +/-7.6, clear of the side |
| `RHIB_Crane_P`, `_S` (optional) | Crane boom slews about the pedestal's vertical axis | Folded over the boat | Slewed 90 degrees outboard; the boat stays on its cradle |
| `Prop_P_Rot`, `Prop_S_Rot` | Propellers about the shaft axis | - | Continuous |
| `Rudder_P`, `Rudder_S` | About the vertical stock | 0.5 = amidships | +/-35 degrees |

The forward side bay (2.6) and the shell door (2.5) are static. Sweep-check the shutter against the header and the davit boats against the 03 deck
overhang and rails.

## 6. Materials (sRGB)

- **White paint** (238, 240, 240), satin, roughness 0.45. Weathering: faint rust weeps below the anchor pockets, portholes and scuppers, grey soot fan
  on the aft upper funnel, light vertical streaking.
- **Anti-fouling red** (122, 32, 30), matt, roughness 0.75, from the keel to Z = +0.2 (no separate boot stripe). Patchy fading and a pale scum line
  near the waterline. Shafts, struts, rudders the same.
- **Deck green** (38, 92, 70) non-skid on every weather deck, including roofs. Roughness 0.85, fine grit in the normal map, darker scuff lanes.
- **Helideck markings** (ref2). Aiming circle centre Y = -40.8, X = 0. Two yellow rings (224, 200, 50), line 0.3 wide, outer diameters 11.2 and 8.4.
  Centre: black disc 3.65 in diameter with a 0.1 yellow rim and a white "H" 2.0 high. White "1301", digits 1.4 high, centred Y = -43.7 between the
  disc and the inner ring. The "H" and the digits have their tops toward the stern.
- **Bow stripes**, both sides, parallel to the stem (top forward, 33 degrees from vertical), from the deck edge to the waterline. At deck level the
  band runs Y = +25.6 to +20.1; widths along Y from the bow: blue 0.75, white 0.3, **red 1.5**, white 0.5, blue 0.5, white 0.5, blue 0.5, white 0.45,
  blue 0.5. Red (196, 30, 34), blue (28, 44, 120).
- **Bow number** "1301", black (25, 25, 28), bold italic sans, 2.0 cap height, about 4.6 long, Y = +30.0 to +25.4, centre Z = 3.8, both sides, reading
  left to right on each side.
- **Side lettering** "中国海警 CHINA COAST GUARD", blue (36, 62, 140), 1.9 cap height, Z = 2.5 to 4.4. Chinese Y = +13.5 to +5.2 (four characters, about
  2.0 each), English Y = +4.1 to -14.4 (condensed bold sans). The Chinese is toward the bow on both sides, so the port side reads "中国海警 CHINA COAST
  GUARD" and the starboard side reads "CHINA COAST GUARD 中国海警".
- **Crest.** Red shield with gold stars and anchor inside a silver wreath; on both funnel sides and small on the wheelhouse fascia.
- **Glass** dark green-grey (40, 62, 60), roughness 0.08, opaque (no interior). Portholes near black.
- **Orange GRP** (232, 88, 20), roughness 0.4 (lifeboats); the monitors are orange paint on metal, 0.5.
- **RHIB rubber** black (30, 32, 34) or grey (150, 155, 158), roughness 0.7; hull light grey GRP.
- **Bronze propellers** (160, 112, 52), metallic 1.0, roughness 0.35. **Black fittings** (28, 28, 30), roughness 0.6. **Wire rope** (150, 152, 150),
  metallic 0.6. **Shutter** light grey (190, 196, 200).
- **Funnel well and louvre** matt black (20, 20, 20). **LED text** emissive red (230, 30, 30).

## 7. Detail for normal and roughness maps

- Hull plating: strakes about 2.2 high with butts every 6 to 8 m, staggered; a slight "hungry horse" dishing between frames (0.6 spacing) at low
  strength. The refs show a regular plate grid on the hull.
- Transom: a clear panel grid, about 0.9 x 0.9, over the whole face (ref5, ref10).
- Superstructure: weld lines at each deck level and every 2.4 m, door outlines with dogs and hinges, window frames, porthole rims and rigols
  (eyebrows), drainage scuppers along each deck edge.
- Anchor pocket bolster rim; draught marks at bow and stern; rubbing strake line at the main deck aft.
- Shutter slats 0.12 pitch (about 32 slats); funnel louvre slats; forward bay panel joints.
- Decks: non-skid grit, tie-down points in a 1.5 grid on the flight deck, deck seams, hatch outlines.
- Lifeboat: moulded hull steps, hatch outlines, grab-line loops. RHIB: tube seams and rubbing strake.

## 8. Far LOD and checks

- **Recognition at 300 to 600 m, in order:** white hull with the red and blue bow stripes and blue side lettering; green decks; the two-step
  superstructure with the wheelhouse on top; the wedge funnel; the aft-raked lattice mast with its wide yard platform; two orange lifeboats; the
  cut-down boat wells; the open portals under a full-beam flight deck with yellow circles.
- **`*_Far`:** hull, blocks A to H, funnel, mast as 4 legs plus the yard platform, lifeboats as simple hulls, flight deck with portals as real
  openings (they change the silhouette), markings baked into one atlas. Drop rails, stairs, deck fittings, domes under 1 m, davits, cranes.
- **Fine parts** (hidden at range, no sun shadow, out of reflections): rails, stairs, bollards, vents, lockers, searchlights, EO units, small domes,
  mast rungs and braces, staffs, portal rails.
- **Checks.** Rails and deck slabs must not be coplanar with the shell where the 03 deck overhangs 0.25. The 02 deck over A/B is one surface, no seam.
  The boat well floor, inboard wall and the hull side must close (no view into the hull). The dark space under the flight deck needs a floor, back
  wall and ceiling. Nothing above Z = 0 may show red; the bossings, shafts and rudders must stay below Z = -0.5 so they do not break the surface in a
  swell. Lifeboats must clear the 03 overhang by 0.15 or more. Lettering must read correctly on both sides (mirror the layout, not the glyphs).

## 9. Open questions and where the refs disagree

1. **Beam.** Refs give 13.4; the published class figure is 15.2. If 15.2 is wanted, scale every X by 1.134 and keep the rest. I recommend checking one
   real photo of 1301 from ahead before deciding.
2. **Class figures on this hull.** LOA 98.0 and draught 5.0 are class figures, not confirmed for 1301. One source gives the draught as 7.8, which I
   rejected as implausible for this ship.
3. **Bulbous bow.** The model has none. A real cutter of this size probably has one; I followed the refs.
4. **Flight deck fillet.** Curved on starboard (ref3), nearer a straight chamfer on port (ref2). Built curved both sides here.
5. **No radar.** The mast carries no scanner in any ref. Add two bar scanners if realism matters more than matching the model.
6. **Side portal count.** ref4 shows 4 leaning plus 2 upright openings per side; ref3 and ref5 could be read as 3 plus 3. Built as 4 plus 2.
7. **Bow stripe order.** The refs have a thin blue stripe ahead of the red. Photos of real CCG ships usually show the red stripe first with blue aft
   of it. Followed the refs.
8. **Forward side bay contents** are unclear (ladder or boat equipment). Built static.
9. **Bow lettering positions** (number, anchor pocket) come from oblique views: +/-1.5 m.
10. **Hangar.** The aft tower is only 6.5 long, so the shutter cannot hide a helicopter. Treated as a store or boat shed door; the interior is a dark
    stub.

