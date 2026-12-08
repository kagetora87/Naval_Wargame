# USS Zumwalt (DDG-1000) design spec

Authority: `docs/reference/zumwalt/ref1..ref13.jpg` (renders of one commercial model). Public figures are used only for overall size and for the
real arrangement where the refs are unclear. Tags: **[P]** published, **[E]** estimated from the refs. Everything without a tag is [E].

## 0. Conventions, method, uncertainty

- Metres. +Y bow, +X starboard, +Z up. Z = 0 design waterline, Y = 0 midships. Headings are degrees clockwise from the bow, seen from above.
- **Size used.** LOA 185.9 (610 ft) [P]: bulb nose Y = +92.95, transom foot Y = -92.95. Beam 24.6 [P], taken at the chine (Z = +0.6). Draught 8.4
  [P]: keel Z = -8.4. Sources: US Navy fact file and seaforces.org agree on all three.
- **Deckhouse cross-check [P]** (CompositesWorld): whole deckhouse about 48.8 long x 21.3 wide x 19.8 high, seven levels; lower three steel, upper
  four composite (39.6 x 18.3 x 12.2). The refs scaled to LOA give 48 long and 21.3 wide, so I used 19.8 for the height above the foredeck.
- **Heights are the weak point.** No ref is orthographic. Foredeck Z = 10.7 comes from four checks that agree within 1 m (deckhouse height ratio,
  a 2.0 m door on the deckhouse base, hangar face height against deck beam, draught against freeboard at the bow). Flight deck Z = 7.5 from the
  transom and hangar face in ref2 and ref9.
- **Which side each ref shows.** Port: ref1 (bow quarter, high), ref2 (stern quarter, high), ref11 (deckhouse close-up), ref12 (low, bow left),
  ref13 (whole ship, image rotated 38 degrees). Starboard: ref3 (stern quarter, high), ref4 (bow quarter, low), ref10 (deckhouse from aft).
  From ahead and above: ref5 (guns stowed), ref6 (guns raised). ref7 foredeck looking aft. ref8 roof from above. ref9 from astern along the flight deck.
- **How measured.** Lengthwise positions from ref13 rotated level, corrected for its perspective (bow scale is 0.76 of midships). Breadths from the
  published beam plus the lean angles in ref2, ref5, ref9. Heights chained from the foredeck in ref12 and from the flight deck in ref9.
- **Uncertainty.** Y +/-2.0 m (foredeck items +/-3). Half-breadths +/-0.4. Deck heights +/-1.0 absolute, +/-0.5 relative. Underwater form +/-1.0.
  Panel and slot positions on the deckhouse +/-1.5. Fix proportions against same-angle renders before adding detail.

## 1. Hull

**Form.** Wave-piercing tumblehome hull. Above the chine every section is one straight line leaning inboard 9.3 degrees from vertical (0.163 m in
per metre up), constant from bow to hangar; 10 degrees at the transom. No flare, no sheer, no bulwark, no rails. The **chine** is a hard knuckle
at Z = +0.6 (top of the boot-top) and carries the maximum beam; below it the side drops vertically 0.9 and turns into a round bilge (radius about
4 amidships). In plan the hull is a straight-sided wedge from the stem to about Y = +20 (half-angle 9.2 degrees at the chine and at the deck
edge), eases into a parallel body from Y = -10 to -47, then tapers slightly to a wide transom. The hull side is a ruled surface: build it by
lofting chine to deck edge with straight sections, hard edge at the chine, at the deck edge and at the stem.

**Bow** (ref1, ref4, ref13). Knife-edge inverse stem: from the deck apex (Y = +78.0, Z = 10.7) it runs forward and down in a straight line to the
waterline at Y = +89.0, 46 degrees from vertical. It continues below water, slightly concave, into a bulbous sonar dome: nose at Y = +92.95,
Z = -5.4 (the forward-most point of the ship); bulb section at Y = +88 is an ellipse 4.6 wide x 5.6 high (Z -2.8 to -8.4); it fairs into the
keel and forebody by Y = +72. The deck apex is cut square 0.6 wide and carries a white wedge-shaped bullnose 1.2 long x 0.6 wide x 0.8 high (ref5).

**Decks.** Foredeck Z = 10.7, level, stem to deckhouse. Flight deck Z = 7.5, level, Y = -47.0 to the transom (3.2 lower). Between them the hull
side carries straight up into the deckhouse base and the hangar block (section 2); there is no separate side deck.

**Stern** (ref2, ref3). Flat transom, a trapezoid leaning forward 8.6 degrees: foot at Y = -92.95 (chine), top at Y = -91.9. Half-breadth 10.8 at
the chine, 9.6 at the flight deck. Its foot is the boot-top (Z = -0.3); the bottom meets it almost flat, so the transom is barely immersed.

**Bottom.** Keel flat at Z = -8.4 from Y = +78 to -20, then rising in a straight buttock line to Z = -0.3 at the transom (see table). Aft of
Y = -47 the sections are a shallow tray: nearly flat bottom, bilge radius 2.5, vertical 0.9 strip under the chine. Bilge keels each side,
Y = +12 to -34, 0.7 deep, 0.1 thick, on the turn of the bilge at about Z = -5.5, normal to the shell (ref12, ref13; low confidence).

**Station table.** hb = half-breadth. Straight line between chine and deck edge. "hb Z-4" is the underwater half-breadth at Z = -4.

| # | Y | hb chine (Z 0.6) | hb deck edge | Deck Z | hb Z-4 | Keel Z | Note |
|---|---|---|---|---|---|---|---|
| 1 | +92.95 | - | - | - | 0 | -5.4 | Bulb nose |
| 2 | +89.0 | 0 (stem at chine is Y +88.4) | - | - | 2.3 | -8.4 | Stem at waterline; bulb at full section |
| 3 | +78.0 | 1.65 | 0.3 | 10.7 | 2.3 | -8.4 | Deck apex |
| 4 | +70.0 | 2.95 | 1.3 | 10.7 | 2.2 | -8.4 | Bulb faired out by +72 |
| 5 | +60.0 | 4.55 | 2.9 | 10.7 | 3.4 | -8.4 | |
| 6 | +50.0 | 6.15 | 4.5 | 10.7 | 4.8 | -8.4 | AGS 1 |
| 7 | +40.0 | 7.7 | 6.05 | 10.7 | 6.2 | -8.4 | |
| 8 | +30.0 | 9.15 | 7.5 | 10.7 | 7.6 | -8.4 | AGS 2 near here |
| 9 | +20.0 | 10.4 | 8.75 | 10.7 | 8.9 | -8.4 | Wedge ends, curve starts |
| 10 | +14.0 | 11.0 | 9.35 | 10.7 | 9.5 | -8.4 | Deckhouse front |
| 11 | 0.0 | 12.0 | 10.35 (at Z 10.7); 9.5 at Z 16.0 | side to 16.0 | 10.8 | -8.4 | |
| 12 | -10.0 | 12.3 | 10.65; 9.8 at Z 16.0 | side to 16.0 | 11.2 | -8.4 | Max beam 24.6 [P] |
| 13 | -30.0 | 12.3 | 10.65; 9.8 at Z 16.0 | side to 16.0 | 11.1 | -7.7 | |
| 14 | -47.0 | 12.2 | 11.05 at Z 7.5 (9.95 at Z 14.5 just forward) | 7.5 | 10.0 | -6.6 | Hangar face, step |
| 15 | -60.0 | 11.9 | 10.75 | 7.5 | 7.5 | -5.2 | Shafts leave the hull at -58 |
| 16 | -75.0 | 11.4 | 10.25 | 7.5 | - | -2.9 | |
| 17 | -92.95 | 10.8 | 9.6 (at Y -91.9) | 7.5 | - | -0.3 | Transom |

**Appendages** (ref2, ref4, ref13). Two shafts at X = +/-5.5, diameter 0.6, leaving the hull through short faired bossings at Y = -58 and
running exposed to hubs at Y = -86.0, Z = -3.6. Each has one intermediate single-arm strut at Y = -72 and a V-strut just ahead of the propeller.
Propellers 3.4 in diameter, **5 blades**, fixed pitch, bronze. Two spade rudders at X = +/-5.5 directly behind the propellers, stock at
Y = -90.0: trapezoid, chord 3.2 at the top and 1.8 at the bottom, 4.5 deep (Z -0.8 to -5.3), leading edge raked aft, aerofoil section, hung
vertical. Shafts, struts and rudders are bottom red. No stabiliser fins, no visible anchor or hawse (the real anchor is in a closed pocket).

**Colour bands.** Bottom red from the keel to Z = -0.3. Black boot-top Z = -0.3 to +0.6, constant height, full length and across the transom.
Haze grey above.

**Shell details, texture only** (ref10 to ref13). Flush rounded-rectangle hatch outlines, each with a small dark drain hole 0.8 below it, about
six per side: Y +69 (1.2 x 1.0, Z 9.3), +58 (1.6 x 1.0, Z 9.4), +12 (1.6 x 1.4, Z 6.5), -33 (double leaf 2.4 x 1.4, Z 8.0), -62 (1.0 x 1.6,
Z 5.3), -72 (1.8 x 1.2, Z 5.0). One round port 0.3 at Y +76, Z 9.0. Two square ports 0.7 at Y -31, Z 13.6.

## 2. Deckhouse

Every face is a flat plane; no vertical walls anywhere. Three parts stacked: a steel-coloured base tier flush with the hull side, the tiled upper
tier, and the hangar block aft. hw = half-width.

| ID | Part | Y range | Base Z | Top Z | Shape |
|---|---|---|---|---|---|
| A | Base tier | +14.2 to -34.0 | 10.7 | 16.0 | Sides are the hull side carried straight up (hb 9.1 to 9.8 at Z 16.0). Front in three facets, all leaning back 10 degrees: centre facet hw 4.4 at Y = +14.2; diagonals run aft to meet the hull side at Y = +7.5. Smooth hull paint, no tiles |
| B | Bridge shelf | +14.9 to +1.0 | 15.55 | 16.0 | Slab 0.45 thick, sloped top, projecting 0.7 beyond A on the three front facets and running 6.5 aft along each side, tapering to nothing |
| C | Upper tier | +13.0 to -34.0 | 16.0 | 30.5 | Truncated pyramid. At Z 16.0: centre front facet hw 4.2 at Y = +13.0, diagonals to the side corner at Y = +6.0 (hb 9.1), sides on the hull plane, aft foot at Y = -34.0 on the hangar roof (Z 14.5). Roof at Z 30.5: centre facet hw 1.9 at Y = +4.6, corners at Y = +1.6, hw 3.9, straight sides to the aft edge at Y = -28.5. Leans: front 30 degrees, sides 22, aft face 19 (top forward) |
| D | Hangar block | -34.0 to -47.0 | 7.5 | 14.5 | Sides are the hull side carried up (hb 9.95 at the roof). Aft face leans forward 12 degrees: foot Y = -47.0, top Y = -45.5. Roof slab 0.4 thick, overhanging the aft face by 0.5 |
| E | Mk 46 housings | -39.0 to -44.0 | 14.5 | 16.7 | Two fixed four-sided frusta on D's roof, centres X = +/-5.0, Y = -41.5: base 5.0 x 5.0, top 2.6 x 2.6, 2.2 high, outboard face in line with the hull plane. Socket on top (section 4) |

**2.1 Bridge windows** (ref5, ref7, ref11). One band under the shelf, Z 15.0 to 15.5, green-tinted glass in dark frames: 6 panes 1.2 wide on the
centre facet, 5 panes 0.9 wide on each diagonal. On each side, 1.5 aft of the corner, a bridge-wing window of 2 panes 1.0 x 0.9 (Z 14.7 to
15.6) under the shelf end. One door 0.9 x 2.0 with a small window on each diagonal facet of A, sill 0.2 above the deck, at the outboard third.

**2.2 Front facets of C** (ref7, ref11, ref12). Each diagonal: one large flush array panel 3.4 wide x 5.5 high (Z 17.5 to 23.5) with a 0.15
raised frame; above it a dark framed panel 1.3 x 2.2 (Z 25.0 to 27.2); below it a dark slot 3.0 x 0.6 at Z 16.8; a 0.6 dark square at Z 29.3.
Centre facet: one blue window 0.5 x 1.3 at Z 25.5; a dark aperture 1.2 x 0.6 at Z 29.4; two rows of faint raised trapezoid bosses at Z 19 and
22 (normal map only).

**2.3 Sides of C** (ref10 starboard, ref11 and ref12 port; the two sides mirror each other). Slots are black recesses 0.4 deep with level top and
bottom edges. Array panels are flush squares with a 0.15 raised frame and an inner frame 0.3 inside it.

| Item | Y | Z centre | Size (along x up) |
|---|---|---|---|
| Slot 1 | -1.0 | 22.0 | 2.4 x 0.7 |
| Array panel 1 | -7.0 | 21.5 | 3.2 x 3.8 |
| Slot 2 (high) | -11.5 | 27.5 | 3.0 x 0.6 |
| Blue window | -13.0 | 24.0 | 0.5 x 1.3 |
| Slot 3 | -18.5 | 21.0 | 2.0 x 0.7 |
| Slot 4 | -19.5 | 18.2 | 1.8 x 0.7 |
| Array panel 2 | -25.5 | 21.0 | 3.2 x 3.8 |
| Slot 5 (in base tier A) | -2.5 | 15.3 | 2.0 x 0.7 |

**2.4 Aft face of C** (ref9). Dark aperture 1.0 x 0.5 at X 0, Z 29.5. Row at Z 27: grey square 0.6 at X -2.6; blue windows 0.4 x 1.1 at X -1.5
and +0.5; dark framed panel 1.5 x 1.6 at X +2.6. Slot 4.0 x 0.35 at X -1.5, Z 24.6. Array panel 3.2 x 3.4 at X +3.2, Z 20.0 to 23.4.

**2.5 Roof** (ref8, ref7). Flat, light grey, from forward:
- Two white domes 1.4 in diameter on 0.6 drums at Y = +2.0, X = +/-1.7 (top Z 32.3). Between them on the centreline at Y = +2.6 a grey post 1.8
  high carrying a bar navigation antenna 2.4 wide x 0.3 (top Z 32.6); it turns (section 5).
- Forward uptake well, Y = -1.5 to -7.0, hw 2.5, 1.5 deep, matt black, with fore-and-aft louvre bars; brown-black soot 0.3 wide round its rim.
- Flush dark grey disc 4.6 in diameter, 0.1 proud, centre Y = -13.0.
- Aft uptake well, Y = -19.0 to -25.5, hw 2.5, 1.5 deep, split by white bars 0.25 wide into four cells (two large to port, two small to
  starboard), louvres inside, soot round the rim.

**2.6 Hangar face** (ref2, ref3, ref9). Door recess on the centreline, a trapezoid 0.5 deep: 8.6 wide at the deck, 7.0 wide at the head, Z 7.5
to 13.5, with a plain sloped buttress each side. Door leaf (section 5) lighter grey, with one horizontal seam at 55 % height and the flight deck
centreline painted up it in white. On the deck in front: a yellow and black hazard strip 8.6 x 0.7. Above the door the roof edge carries a
fascia box 4.0 wide x 0.9 high with a dark recessed light panel 2.6 x 0.4. Starboard of the door: helicopter control window, green glass 1.9 x
1.0 under a sloped visor, centre X +6.4, Z 12.2, and a black slit 1.0 x 0.3 at X +5.0. Port: one dark framed panel 1.0 x 1.0 at X -6.3, Z 11.8.
Small dark boxes 0.3 at X = +/-6.0, Z 8.3.

**2.7 Tile boundary.** Tiles cover C, the aft face and sides of D, and step down the hull side in a staircase pattern from (Y -34, Z 14.5) to
(Y -47, Z 7.5) (ref3, ref13). Everything else is smooth hull paint. Texture only, no step in the mesh.

## 3. Decks and fittings

- **Foredeck** (ref1, ref5, ref7). Bare dark non-skid, no rails, bitts or capstans. Two red dashed training arcs, radius 7.2, centred on the AGS
  sockets (texture). Jack staff 2.5 high with a white light at Y = +72, X 0. Whip pole 2.5 high at Y = +62, X -1.0. Low locker 2.5 x 1.5 x 0.6 at
  Y = +68, X -1.2.
- **Forward PVLS** (ref1, ref5, ref7). One strip each side along the deck edge, Y = +42.0 to +16.0, 2.3 wide, set 0.3 in from the edge, parallel
  to it, raised 0.25, darker grey than the deck. **6 modules each side, 4 cells each = 48 cells** (real arrangement [P]: 12 modules forward, 8
  aft, 80 cells; the refs show only the strips with red markers). Each module 4.2 long: four square hatches 0.95 in a fore-and-aft row at 1.05
  pitch with a narrow uptake hatch 0.4 wide along their inboard side. One red rectangle marker 0.9 x 0.4 per module.
- **Flight deck** (ref2, ref3, ref9). Y = -47.0 to -91.9, 44.9 long, 22.1 wide forward, 19.2 at the transom. Markings, white, lines 0.3 wide:
  perimeter box Y = -53.0 to -89.0, hw 7.2; centreline from the hangar door to the aft box line; landing circle 8.5 in outer diameter, centre
  Y = -62.0, with a 0.6 white dot; two athwartships lines with T-shaped ticks every 1.1 at Y = -62.0 and -78.0 (two spots [P]); short stub lines
  3.0 long from each deck edge at Y = -58, -66 and -74. Tie-down cups in a 2.2 grid. No number is painted on the deck.
- **Aft PVLS** (ref2, ref3). One strip each side along the flight deck edge, Y = -48.0 to -88.0, 2.3 wide, raised 0.45, **4 modules each side =
  32 cells**, in two pairs: Y = -50 to -58.5 and -68 to -76.5. Raised blocks 2.5 long x 2.3 x 0.9 high at Y = -62 (port), -70 (starboard) and
  3.5 long at the aft end of each strip (Y = -88 to -91.5). Red markers as forward.
- **Transom** (ref2). Stern door on the centreline (section 5): a trapezoid 5.7 wide at the foot, 4.3 at the head, Z 0.9 to 5.9. Two white ring
  ports 0.5 in diameter at X -6.4 and -5.4, Z 3.0. Flush hatch outlines 1.8 x 1.1 at X -4.5, Z 4.8 and X +5.5, Z 6.0. Dark slots 0.4 x 0.2 at
  X -3.6, Z 3.2 and X +6.2, Z 5.2.

## 4. Sockets

Origin = centre of the mount's base on the deck or roof. Names `Socket_<name>`. The game has no module for either weapon: build the empties
only and do **not** model the guns or the AGS gun houses.

| Socket | Module | Position (X, Y, Z) | Heading | Envelope the module needs |
|---|---|---|---|---|
| `Socket_AGS_1` | MISSING: 155 mm AGS | (0, +50.0, 10.7) | 000 | Stowed gun house: faceted wedge 13.0 long (Y +56.5 to +43.5) x 6.0 wide aft, 3.5 wide forward x 3.5 high, low at the front. Swept radius 7.2. Barrel hidden when stowed (ref5); raised, it is about 9.5 long with a blast shield (ref6, ref7) |
| `Socket_AGS_2` | MISSING: 155 mm AGS | (0, +27.0, 10.7) | 000 | Same. Sweep reaches Y = +19.8, clear of the bridge shelf at +14.9 |
| `Socket_Mk46_P` | MISSING: 30 mm Mk 46 | (-5.0, -41.5, 16.7) | 180 | Turret 2.4 in diameter x 1.6 high, barrel 2.2 beyond it. Stands on housing E. Red dashed arc, radius 4.5, on the hangar roof |
| `Socket_Mk46_S` | MISSING: 30 mm Mk 46 | (+5.0, -41.5, 16.7) | 180 | Mirrored |

Radars are flush panels (texture), not sockets. The navigation antenna and the two domes belong to the ship.

## 5. Moving parts (0-1 controls, names per `ships/ModelRig.cs`)

| Control | What moves | 0 | 1 |
|---|---|---|---|
| `Hangar_Roll` | Hangar door leaf, 7.8 wide x 6.0 high, lying in the leaning aft face of D inside the recess. Origin on its top edge (Y = -45.9, Z 13.5). The refs show a flat sectional leaf with one horizontal seam, so it lifts rather than swings | Closed | Rolled up into the header behind the fascia box (ModelRig shrinks it toward the origin). Model a dark hangar 12 deep x 14 wide x 5.5 high behind it |
| `Stern_Door_P`, `Stern_Door_S` | Two leaves of the transom door, split by a vertical seam at X = 0. Each hinges on its outboard edge (a line leaning with the transom) | Closed, flush | Swung 100 degrees outward. Model a dark boat bay 8 deep with a ramp falling aft to Z = 0.9 |
| `NavRadar_Rot` | Bar antenna on the roof post, about the vertical | - | Continuous |
| `Prop_P_Rot`, `Prop_S_Rot` | Propellers about the shaft axis | - | Continuous |
| `Rudder_P`, `Rudder_S` | About the vertical stock | 0.5 = amidships | +/-35 degrees |

Sweep-check the stern leaves against each other, the boot-top and the rudders (rudder tops are 1.7 below the door sill). The roller leaf must
not show through the hangar roof at 1.

## 6. Materials (sRGB, sampled from the refs)

- **Hull haze grey** (186, 189, 201), cool and slightly blue, roughness 0.5. Covers the hull, base tier A and shelf B. Faint mottling, light
  vertical streaks below the hatch drains, a pale scum line above the boot-top.
- **Deckhouse composite** (190, 190, 200), roughness 0.55. Staggered rectangular tiles about 1.6 x 0.7 with 0.02 joints, joints 8 % darker;
  keep the albedo contrast low and put the joints in the normal map so it reads as panels, not brickwork.
- **Array panels**: same grey, 3 % lighter, roughness 0.4, raised frame. **Slots and apertures** matt black (14, 14, 16). **Dark framed panels**
  (100, 110, 114).
- **Deck non-skid** dark grey (96, 95, 101), roughness 0.9, coarse grit in the normal map, mottled lighter wear patches (strong on the flight
  deck, ref9). **PVLS strips and blocks** (58, 59, 63), roughness 0.8.
- **Roof and hangar roof** light grey (172, 173, 180), roughness 0.7. **Roof disc** (105, 104, 110).
- **Boot-top** black (12, 12, 12), roughness 0.6. **Bottom red** (150, 12, 10), roughness 0.75, patchy fading.
- **Hangar and stern door leaves** (171, 172, 176), roughness 0.45.
- **Bridge and helicopter control glass** green (5, 83, 60), roughness 0.08, opaque. **Blue windows** (104, 126, 157), roughness 0.08, opaque.
- **Markings**: white (235, 235, 235); red arcs and PVLS markers (200, 30, 30); hazard strip orange (232, 130, 20) and black.
- **Bronze propellers** (176, 140, 60), metallic 1.0, roughness 0.35. **Domes** white (240, 240, 240), roughness 0.4.
- **Normal and roughness detail**: hull strakes about 2.0 high with butts every 8 to 10 m (the refs show a regular grid); flush hatch outlines
  with gaskets; tile joints; array frames; PVLS hatch frames, hinges and uptake slots; hangar door seam; tie-down cups; uptake louvres; weld
  line at every level of the base tier.

**Runtime markings (not in any texture).** For the layout file; positions are the centre of each mark. Project along the local hull normal so
the tumblehome shapes the text. The refs show light grey numerals with a darker edge (low-vis).

| Mark | Side | Station Y | Height Z | Lateral | Char h | Max w | Conf. |
|---|---|---|---|---|---|---|---|
| Hull number "1000" | both bows | +69.3 (spans +73.0 to +65.5) | 5.6 (tops 3.4 below the deck edge) | - | 3.4 | 7.5 | M |
| Hull number "1000", small | both quarters | -88.0 (spans -90.5 to -85.5) | 5.4 (tops 1.0 below the deck edge) | - | 2.2 | 5.0 | M |
| Name "ZUMWALT" | transom | - | 6.7 (0.8 below the deck edge, above the stern door) | 0 | 0.4 | 2.8 | M |

## 7. Attach points, far LOD, checks

- **Empties.** `VLS_Cell_01..80` at the hatch centres, +Z up: 01 to 24 forward port (bow to stern), 25 to 48 forward starboard, 49 to 64 aft
  port, 65 to 80 aft starboard. `Exhaust_Fwd`, `Exhaust_Aft` at the centres of the uptake wells, Z 30.5, +Z up. `Helo_Spot_1` (0, -62.0, 7.5)
  and `Helo_Spot_2` (0, -78.0, 7.5), heading 000. `Hangar_Park` (0, -40.0, 7.5). `Boat_Bay` (0, -88.0, 1.2). `Wake_Bow` (0, +89.0, 0),
  `Wake_Stern` (0, -92.95, 0). `Flag_Jack` at the jack staff head.
- **Recognition at 300 to 600 m, in order:** the inverse bow and the inward-leaning slab sides with a black boot-top; the single pyramid
  deckhouse with a flat top; the long bare foredeck; the low flight deck stepped down behind the hangar; the dark deck edge strips.
- **`*_Far`:** hull above and below water with the true stem and chine; A, C and D as plain facets; E as two frusta; uptake wells as dark roof
  patches; decks and markings in one atlas. Keep the step at Y = -47 and the bridge shelf. Drop slots, windows, panels, staffs, PVLS relief,
  appendages. About 2.5k triangles; LOD0 about 45k without modules.
- **Fine parts** (hidden at range, no sun shadow, out of reflections): `NavRadar`, domes, jack staff, pole, locker, bullnose, tie-downs, PVLS
  hatch relief, door hardware.
- **Checks.** Hull side, base tier and hangar block must be one unbroken plane each side (no seam or shading break at Z 10.7). The chine must
  stay a hard edge and the boot-top a constant 0.9 band. Nothing above Z = +0.6 may show red. Deck edges must close onto the leaning shell with
  no gap. Shafts and propeller tips stay below Z = -1.5. Slots need a back face. The bulb must not break the surface: its top is at Z = -2.8.

## 8. Open questions and where the refs disagree with the real ship

1. **Vertical scale.** Foredeck 10.7 and flight deck 7.5 are estimates (+/-1.0). If a real profile drawing is found, change these two numbers;
   the lean angles and everything stacked on them follow.
2. **Guns.** The refs show both AGS (stowed in ref5, raised in ref1, ref6, ref7, ref12). They are sockets here, so the foredeck will look bare
   until a module exists. The real ship lost its AGS in the 2023-25 refit (hypersonic missile tubes replaced the forward mount); the refs show the
   as-built ship, which is what this spec follows.
3. **Mk 46 housings.** Built as fixed ship structure (E) with the socket on top. The real housing is part of the gun mount; move E into the
   module if one is made.
4. **PVLS hatches.** The refs model only raised strips with red markers. Cell count and module split follow the real ship [P]; hatch layout
   inside a module is my reconstruction.
5. **Tiles.** The model's brick-like tile pattern is much stronger than the real deckhouse, which is smooth with a faint panel grid. Kept at
   low contrast (section 6).
6. **Tile boundary height.** The refs put the smooth/tiled boundary at Z 16.0 (1.9 levels up); the published steel/composite split is three
   levels up (about Z 19). Followed the refs.
7. **Propellers.** 3.4 m in the refs; the real ones are probably nearer 5 m. Followed the refs (they are rarely seen).
8. **Stern door.** The refs show two side-by-side leaves. The real boat bay door may be split differently (upper leaf and lower ramp).
9. **Hangar door.** One leaf with a horizontal seam in the refs; treated as a roller door. Real mechanism not confirmed.
10. **Hull numbers.** 3.4 m bow numerals in the refs are larger than usual US Navy practice (2.4). The layout table follows the refs.
11. **Roof fittings.** The refs carry only two domes and one bar antenna. The real ship later gained more external aerials; not added.
12. **Bilge keels** rest on one shaded strip in ref12 and ref13 and may be a lighting artefact. Cheap to delete.
13. **ref1 artefact.** A "1000" shows on the inside of the far flight deck edge; it is the starboard quarter number seen through a culled
    face. Not a deck marking.
