# Type 815G Dongdiao-class AGI (hull 853 Tianwangxing) - design spec

Source: 29 TurboSquid renders in `docs/reference/type815/turbosquid/` (a third-party model painted 853).
Forms and layout are read from those renders; sizes are scaled to the real ship (130 x 16.4 x 6.5 m).
Units metres. +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships (Y -65 stern, +65 stem tip).
`hb` = half-breadth. Numbers are estimates from perspective renders: lengths along Y are good to about
1.5 m, heights to about 0.5 m. Where a number is a guess it is marked [G].

Refs used most: `white_0050` (plan), `white_0020` / `ocean_0020` (starboard quarter, heights),
`white_0030`, `0100`, `0110` (bow and forward house), `white_0080`, `0090` (aft house roof, helideck).

## 0. Layout in one paragraph

Long, high-sided hull with a bulbous bow and a flat transom. The hull side amidships is one deck higher than
the foredeck and the helideck, and is cut by long dark gallery slots (covered side walkways). From bow to
stern on top: open foredeck; forward house with overhanging bridge, a drum radome on the bridge roof and the
main mast behind it; the largest sphere radome standing alone on the open deck; twin side-by-side funnel
casings with black flared tops; aft house with the second sphere high on a pyramid pedestal and two small
domes on the hangar roof; helideck at the stern, one step lower.

## 1. Hull

### 1.1 Deck levels (Z)

| Deck | Z | Where |
|---|---|---|
| Mooring deck (aft) | 2.4 | Under the helideck, Y -65 to -47, open through the stern slot and transom openings |
| Gallery deck = foredeck | 4.4 | Y -37 to +20 inside the side slots; continues forward as the open foredeck with sheer (table 1.2) |
| Helideck | 5.4 | Y -65 to -47, and the walkways beside the hangar to Y -38 |
| 01 deck (hull top amidships, weather deck) | 7.4 | Y -38 to +37. All houses, funnels and the mid radome stand on it |
| 02 deck (forward house top) | 13.0 | Y +6 to +33 |
| Bridge roof | 15.8 | Y +23 to +34.5 |
| Aft house roof | 11.8 | Y -47 to -21 |

The hull top line therefore has two steps seen from the side: up 2.0 m at Y -38 (helideck to 01 deck) and
down 2.6 m at Y +20 to +23 (01 deck to foredeck, as a 35 degree sloped shell edge, `white_0110`).

### 1.2 Station table

f = fraction of length from stern (Y = -65 + 130 f).

| f | Y | hb at waterline | hb at hull top | Keel Z | Hull top Z | Note |
|---|---|---|---|---|---|---|
| 0.00 | -65 | 6.6 | 7.6 | -0.8 | 5.4 | Transom, bottom edge immersed 0.8 |
| 0.05 | -58.5 | 7.2 | 7.8 | -1.8 | 5.4 | Buttock-flow run, shafts exposed below |
| 0.10 | -52 | 7.6 | 8.0 | -3.2 | 5.4 | |
| 0.20 | -39 | 8.0 | 8.2 | -5.2 | 5.4 | Step up to 7.4 at Y -38 |
| 0.30 | -26 | 8.2 | 8.2 | -6.3 | 7.4 | |
| 0.40 to 0.60 | -13 to +13 | 8.2 | 8.2 | -6.5 | 7.4 | Parallel midbody, wall-sided, bilge radius 1.8 |
| 0.66 | +21 | 8.0 | 8.2 | -6.5 | 7.4 then 4.4 | Step down to foredeck |
| 0.70 | +26 | 7.6 | 8.2 | -6.5 | 4.5 | Lower forward house flush with shell here |
| 0.80 | +39 | 5.9 | 7.9 | -6.5 | 4.9 | Flare starts |
| 0.90 | +52 | 3.3 | 6.4 | -6.5 | 5.8 | |
| 0.95 | +58.5 | 1.7 | 4.6 | -6.3 | 6.4 | Bulwark starts at Y +57 |
| 1.00 | +65 | 0 | 0 (tip radius 2.0) | bulb | 7.0, bulwark top 8.2 | Stem tip |

Freeboard: 7.4 amidships, 5.4 at the stern, 4.4 at the lowest point of the foredeck (Y +20), 7.0 at the stem.

### 1.3 Bow

- Raked stem: deck tip Y +65, stem at the waterline Y +60.5 (rake about 30 degrees from vertical above Z 2).
- Strong flare over the last 25 m (deck hb 6.4 against waterline hb 3.3 at Y +52). Deck plan is a full,
  rounded spoon, not a sharp point (`white_0050`).
- Bulb: prominent, egg-shaped, 3.2 diameter, 6 long, centre Z -4.3, nose at Y +62.5 (ahead of the waterline
  stem, behind the deck tip). Smooth neck into the forefoot. Top of the bulb is 2.7 below the waterline.
- Solid bulwark Y +57 to stem, rising from 0 to 1.2 high, top edge rounded; open rail aft of it.
- One stockless anchor each side in a recessed hawse pocket at Y +55, Z 4.5, with a rust streak below
  (roughness and albedo only). Black hull number just aft of it: numerals 2.6 high, centred Y +49, Z 3.6.

### 1.4 Stern

- Flat transom, raked 5 degrees aft at the top, hb 7.6 at the helideck, corners radiused 0.6.
- No overhang: the helideck ends flush with the transom. The space under it is the open mooring deck.
- Transom openings (Z 2.7 to 4.8, corner radius 0.5): each side one narrow opening 1.3 wide (X 5.6 to 6.9)
  and one wide opening 3.0 wide (X 2.0 to 5.0); solid centre plate 4.0 wide. Rail inside each opening.
- Underwater: twin shafts with A-brackets, two 4-blade brass propellers 3.4 diameter at Y -58, X +/-3.6,
  Z -4.0; one centreline rudder [G: could be twin] at Y -62; skeg from Y -40 to -55.

### 1.5 Hull-side slots and ports (both sides, mirrored)

| Item | Y extent | Z | Notes |
|---|---|---|---|
| Stern slot | -62.0 to -47.5 | 2.7 to 4.8 | Under the helideck; aft end rounded, forward end rounded |
| Slot 1 | -37.0 to -23.8 | 4.7 to 6.9 | Four equal slots, 13.2 long, 1.2 m shell pillars between |
| Slot 2 | -22.6 to -9.4 | 4.7 to 6.9 | Corner radius 0.8 |
| Slot 3 | -8.2 to +5.0 | 4.7 to 6.9 | |
| Slot 4 | +6.2 to +19.4 | 4.7 to 6.9 | Forward end follows the sloped step |
| Paired portholes | 2 pairs under each slot | 3.3 | Each port 0.35 diameter, pair spacing 0.6; texture + normal only |

The slots are real openings: 1.6 m deep walkway behind (inner wall dark grey, lit only by AO), 3-bar rail
at the shell line, one orange lifebuoy per slot. A 0.5 m strip of shell remains above each slot.
Boot top: black band Z -0.1 to +0.4. Red antifouling below.

## 2. Superstructure

All walls vertical unless noted. Paired windows = two 0.45 x 0.9 panes 0.25 apart (texture + normal, dark glass).

| Block | Y extent | hb | Z base / top | Form and detail |
|---|---|---|---|---|
| **A. Lower forward house** | +20 to +37 | 8.2 at the aft end (flush with shell), 6.0 at the front | 4.4-4.9 / 7.4 | Front is 3 facets (centre facet hb 3.5, corner facets 40 degrees in plan). Centre ladder, a pair of mooring reels each side of it. Its top is the forward end of the 01 deck, with rail, overhanging 0.4 |
| **B. Forward house** | +6 to +33 | 6.0 (walkway 2.2 each side on the 01 deck) | 7.4 / 13.0 | Two decks, two rows of paired windows at Z 9.0 and 11.4: 6 pairs per side per row, 4 pairs on the front per row. Front corners chamfered 1.0. Aft face: inclined ladder and a small landing at Z 10.2 (`white_0020`) |
| **C. Bridge** | +24 to +34 | 6.4, wings out to 7.6 | 13.0 / 15.8 | Overhangs block B by 1.0 forward and at the sides; underside chamfered 45 degrees. Window band Z 13.9 to 15.1, tops lean out 10 degrees: 7 panes on the front, 3 per side. Open wings Y +24 to +28 with solid dodgers. Roof plate overhangs 0.8 all round as a thin visor; roof corners cut at 45 degrees |
| **D. 02 deck** | +6 to +24 | 6.0 | 13.0 | Open deck behind the bridge with rail and 2 lifebuoys |
| **E. Mast house** | +9 to +18 | 3.2 | 13.0 / 16.0 | Plain block under the mast, door on the aft face |
| **F. Main mast** | centre Y +13 | see section 3.3 | 16.0 / 36.0 | Tapered plated tower, then lattice |
| **G. Funnel casings (pair)** | -16.5 to -9.5 | each 2.6 wide, centres X +/-3.5 | 7.4 / 15.6 | Section 3.2. These are the "dark boxy blocks" |
| **H. Service block** | -21 to -16.5 | X -1.0 to +5.5 | 7.4 / 10.6 | Low plain block between funnels and aft house, starboard of centre |
| **I. Aft house, forward part** | -37 to -21 | 5.0 | 7.4 / 11.8 | One row of paired windows at Z 9.6, 4 pairs per side. Roof is open deck with rail. Plan notch 2 x 3 at the forward starboard corner (`white_0050`) |
| **J. Hangar block** | -47 to -37 | 5.6 (walkway 2.4 each side at helideck level) | 5.4 / 11.8 | Aft face: roller door 5.0 wide x 4.4 high, centred, horizontal slats (normal map), frame 0.3 proud. Inclined ladders on both sides up to the 01 deck and one to the roof. Roof rail all round |

Walkways and open decks: 01 deck side walkways (2.2 wide) run from Y -37 to +33 on both sides with a
continuous 3-bar rail at the hull edge, so there is a rail line above the slots along the whole midbody.
The 01 deck between block B and the funnels (Y -8 to +6) is open, full width; the mid radome stands there.

## 3. Radomes, funnels, masts and antennas

### 3.1 Domes, largest first

| # | Name | Shape | Base centre X, Y, Z | Size | Top Z | Notes |
|---|---|---|---|---|---|---|
| 1 | `Radome_Mid` | Sphere, bottom 0.3 cut off at the collar | 0, -2.0, 7.4 | Sphere diameter 7.6, centre Z 14.0 | 17.8 | Stepped round pedestal: 3.0 diameter to Z 9.0, 2.2 diameter to Z 10.2, flange 3.2 diameter x 0.25 under the sphere. Stands alone on the open deck; the gap to block B (2 m) and to the funnels (1.5 m) must stay visible |
| 2 | `Radome_Aft` | Sphere, bottom 0.2 cut off | 0, -25.0, 11.8 | Sphere diameter 6.4, centre Z 18.6 | 21.8 | Highest dome on the ship. Truncated-pyramid pedestal 5.5 square at Z 11.8 to 3.4 square at Z 15.0. Octagonal lattice service ring 8.4 across at Z 14.2 to 15.0, on 8 V-braces from the pedestal, with rail |
| 3 | `Radome_Bridge` | Drum: vertical cylinder with a domed cap | 0, +26.5, 15.8 | Diameter 4.6; cylinder 3.3 high, cap 2.3 high | 21.4 | Base ring 4.9 diameter x 0.3, darker grey. Slightly greyer than domes 1 and 2 in the refs; use the same GRP material |
| 4 | `Dome_Hangar_P` | Bulb: short cylinder with a hemispherical cap, on a stem | -3.6, -41.0, 11.8 | Diameter 3.0, body 3.2 high; stem 0.9 diameter x 1.0 | 16.0 | Port aft on the hangar roof |
| 5 | `Dome_Hangar_S` | Same bulb form | +3.2, -34.0, 11.8 | Diameter 2.6, body 2.8 high; stem 0.8 x 0.9 | 15.5 | Starboard, 7 m further forward |
| 6 | `Dome_Fore` | Small sphere on a tapered square plinth | 0, +34.5, 7.4 | Sphere 1.3 diameter; plinth 1.6 to 0.9 square, 2.6 high | 11.2 | Against the front of block B, on the centreline |

Sphere radomes 1 and 2 show a geodesic panel pattern (pentagon and hexagon panels, about 1.6 m across).
Model the spheres smooth (48 segments or more); panels are seams in the normal map, never flat facets.
Real-ship check: the two big spheres are about 45% of the beam; do not go below 7.2 and 6.0.

### 3.2 Funnel casings (block G)

Two identical casings side by side, 1.8 m gap between them. Each: grey trunk 5.2 wide x 7.0 long at the
deck, walls vertical to Z 13.4; then a matt black flared cap, opening out to 6.4 x 7.6 at Z 15.6 with a
0.25 rim (an inverted truncated pyramid, open tray on top). Inside each tray: two round uptakes 1.2
diameter, mouths at Z 15.9, side by side on the X axis, and one curved cowl vent 1.0 diameter aft of them.
Three mushroom vent columns on the 01 deck just forward of the casings: X +5.0, Y -8.0, 1.2 diameter x 4.2
high; X +2.0, Y -7.5, 1.0 x 2.6; X -4.5, Y -8.0, 1.0 x 3.0 [G].

### 3.3 Main mast (block F), centre X 0, Y +13

- Plated tower: rectangular section 4.2 (X) x 3.6 (Y) at Z 16.0 tapering to 1.8 x 1.6 at Z 26.0. Forward
  face vertical, aft face raked.
- Lower platform ring at Z 19.6 to 20.4: lattice outriggers on V-braces reaching X +/-5.0 and Y +/-3.5,
  with rail. Navigation radars on the port and starboard outrigger ends.
- Yards: wedge-shaped plated yardarms at Z 23.5 (span 7.0) and Z 26.0 (span 5.0), swept aft 15 degrees.
- Platform at Z 26.0 with a boxed radar or optical head on its forward edge (`white_0020`, top right).
- Lattice topmast: square, 1.5 tapering to 0.7, Z 26.0 to 35.0, X-braced bays 1.5 high. Pole to Z 37.0
  with the ensign gaff. Lattice members as alpha-tested cards at LOD1 and beyond, tubes at LOD0.

### 3.4 Small antennas

| Item | Position X, Y, Z | Notes |
|---|---|---|
| `NavRadar_P`, `NavRadar_S` | -5.0 / +5.0, +13.0, 20.6 | Slotted bar 2.0 long on a 0.5 gearbox |
| `MastRadar` | 0, +14.5, 26.4 | Box head 1.2 x 0.6 x 0.5 on the upper platform |
| Whip antennas x4 | +/-6.6, +24.5, 15.8 and +/-5.4, +8.0, 13.0 | 9 m and 8 m high, 0.06 diameter, 3 degrees outward lean. Mark `Fine_` |
| Whip antennas x2 | +/-2.4, +33.5, 15.8 | 7 m, on the bridge roof front corners |
| Jackstaff | 0, +62.0, 7.0 | 5.0 high, with a small crosstree and anchor light |
| Short post | +2.0, +29.5, 15.8 | 1.2 high GPS or light post beside dome 3 |

## 4. Deck fittings

- **Helideck** (Y -65 to -47, Z 5.4): dark non-skid. White markings, 0.3 line width: touchdown circle 9.0
  diameter centred Y -56.5; centreline from the transom to the hangar door; a transverse line through the
  circle centre from edge to edge; two diagonal lines fanning from the circle to the forward deck corners
  (`white_0050`). Perimeter line 0.6 inside the edge. Rail all round, drawn as upright (fixed).
- **Boats**: one 6.5 m grey RHIB each side on a cradle at X +/-6.4, Y -19.5, Z 7.4, under a pair of
  gooseneck davits 4.0 high, 3.6 apart. Fixed.
- **Life rafts**: 4 white canisters in a row each side on cradles at the deck edge, X +/-7.5, Y -13 to -6,
  each 1.3 long x 0.7 diameter, axis along Y.
- **Foredeck**: two capstans (1.2 diameter x 1.0, black) at X +/-1.6, Y +50; chain pipes and one swan-neck
  vent at Y +56; paired bollards at X +/-6.0, Y +42 and at X +/-4.0, Y +58; fairlead chocks at the deck edge.
- **Stern**: paired bollards on the mooring deck seen through the transom openings; none on the helideck.
- **Rails**: 3-bar, 1.1 high, stanchions every 1.8 m, on the foredeck (Y +37 to +57), all 01 deck edges,
  02 deck, roofs of blocks I and J, the helideck and inside every slot. Mark `Fine_`.
- **Lifebuoys**: orange, 0.75 diameter: one per slot, two each side on the 01 deck rail, two on the foredeck
  rail, one each side on the 02 deck.
- **Ladders**: inclined ladders at the front of block A (centre), aft of block B (starboard), both sides of
  the hangar and from the 01 deck to the aft house roof (port, Y -22).
- No cranes are visible in the refs; do not add one.

## 5. Materials (real-texture sets)

| Set | Base colour sRGB | Roughness | Metallic | Normal / roughness detail |
|---|---|---|---|---|
| Hull and houses, haze grey | #B3B9BF (PLAN light blue-grey) | 0.55 | 0 | Plate seams every 2.5 x 8 m, faint oil-canning between frames, weld beads, vertical rain streaks under ports and scuppers, rust streak at the anchors, door and hatch outlines, window frames |
| Antifouling red | #8A3A30 | 0.75 | 0 | Patchy fading, light fouling scuffs near the waterline; draft marks at bow and stern |
| Boot top | #1C1D1F, Z -0.1 to +0.4 | 0.6 | 0 | Crisp upper edge, worn lower edge |
| Deck non-skid | #5C6166 (helideck #474B4E) | 0.9 | 0 | Grit normal, panel joints 2.5 m, tie-down points on the helideck, drain stains; white markings #E4E4E0 at roughness 0.7 |
| Radome GRP white | #E3E5E2 (not pure white) | 0.4 | 0 | Geodesic seams 3 cm wide, slightly raised and glossier; faint grey streaks from the top; bolt ring at the collar |
| Glass | #18222A | 0.08 | 0 | Flat; frames belong to the hull set. No interiors |
| Funnel caps and dark boxes | #1B1C1E | 0.7 | 0 | Soot gradient, heat discolouration at the uptakes, panel seams |
| Mast and lattice | Hull grey | 0.55 | 0 | Bolt flanges; alpha cards for lattice at range |
| Slot interior | #3A3E42 | 0.8 | 0 | Doors, pipes and cable trays on the inner wall in the normal map only |
| Propellers | #B08D3C | 0.35 | 1 | Brushed radial pattern |
| Small parts | Lifebuoy #D5532A, rafts #E8E8E4, RHIB #6E7378 | 0.6 | 0 | - |

Hull number: the refs show **853**; the ship now carries **793**. Make the number a decal from the hull
markings system so either can be set; default to what Takeru chooses (question 1 below). It must read
correctly on both sides (not mirrored).

## 6. Sockets and attach points

Each socket is an empty at the base centre on the deck, +Y along the stowed heading. No weapon geometry.

| Socket | X | Y | Z | Stowed heading | Notes |
|---|---|---|---|---|---|
| `Gun37` | 0 | +43.0 | 5.2 | 000 | Twin 37 mm on the foredeck centreline. **Not in the refs** (the third-party model has no forward gun); placed as on the real ship. Ship provides a round plinth 3.2 diameter x 0.4. Arc limited aft by block A and `Dome_Fore` |
| `Gun25_P` | -6.6 | +35.0 | 7.4 | 315 | Twin 25 mm at the forward port corner of the 01 deck (top of block A). The refs show a small mount here |
| `Gun25_S` | +6.6 | +35.0 | 7.4 | 045 | Mirror of the above |
| `Exhaust_1` .. `Exhaust_4` | -4.2, -2.8, +2.8, +4.2 | -13.0 | 15.9 | - | The four uptake mouths, two per casing. Light diesel haze |
| `NavRadar_P`, `NavRadar_S`, `MastRadar` | section 3.4 | | | - | Each has a child pivot `NavRadar_P_Rot`, `NavRadar_S_Rot`, `MastRadar_Rot` on the vertical axis |
| `Flag` | 0 | +12.0 | 36.5 | - | Ensign at the topmast gaff |
| `Flag_Jack` | 0 | +62.0 | 11.8 | - | Jackstaff, used in port only |
| `Helipad` | 0 | -56.5 | 5.4 | 000 | Touchdown circle centre |
| `Wake_Bow`, `Wake_Stern` | 0 | +60.5 / -65 | 0 | - | Effect anchors |

## 7. Moving parts (each a 0-1 control)

| Control | Part | Axis and range | Note |
|---|---|---|---|
| `NavRadar_P_Rot`, `NavRadar_S_Rot` | Navigation radar bars | Z axis, continuous | Origin on the gearbox centre |
| `MastRadar_Rot` | Upper platform head | Z axis, continuous | Sweep must clear the topmast lattice (0.3 m minimum) |
| `Hangar_Door` | Roller door | Slides up 4.4 m into the lintel | Optional; default 0 (closed). If built, only a dark recess 2 m deep behind it, no interior |

Everything else is fixed: radomes, davits, boats, propellers and rudder (never seen at RTS range).

## 8. Checks

Likely faults:
1. **Radomes too small or too low.** Dome 1 is 7.6 against a 16.4 beam; dome 2's top (21.8) is higher than
   the bridge drum (21.4) and both stand well above the bridge roof (15.8). Check in a side render.
2. **Slab superstructure.** Blocks B, G, I and J must stay separate masses. Keep the open deck at Y -8 to +6
   (with dome 1 alone in it) and the gap at Y -21 to -16.5 lower than their neighbours. Do not join the
   funnel casings into one block: the 1.8 m gap and the two black caps must read from astern and above.
3. **Slots drawn as paint.** They are openings with depth, rails and shadow. Check that no deck, house or
   inner wall pokes through the shell, and that the gallery floor (4.4) does not z-fight with the slot sill.
4. **Deck steps lost.** Helideck 5.4, 01 deck 7.4, foredeck 4.4 to 7.0. A flush-decked hull is wrong.
5. **Underwater show-through.** Mooring deck (Z 2.4) and transom openings (sill Z 2.7) are close to the
   water: check with waves and at the game's pitch and roll limits that water does not show inside the
   hull. Close the hull under the mooring deck. Bulb top is 2.7 under water and must not break the surface
   when pitching at speed.
6. **Overlaps.** Dome 2 service ring against the rail of block I roof; dome 1 against the block B aft ladder
   landing; funnel cap flare against the RHIB davit heads (minimum 0.5 m); bridge roof visor against the
   drum base ring; `Gun25` swing circles against the rail and `Dome_Fore`; whips against the mast outriggers.
7. **Faceted spheres and coplanar faces**: smooth shading on all domes; windows, door and markings sit
   in the texture, not as coplanar quads.
8. **Mirrored text**: hull number on the port side.

Must read at 300 m: two large white spheres and the white drum; the twin black funnel caps between the
spheres; the tall mast with lattice top; the dark slot band along the hull; the helideck circle; red
underbody line and black boot top; the stepped hull top.

Suggested budget (same scheme as `jiangdao_design_spec.md`): LOD0 50k triangles without sockets;
`*_Far` 3.5k with slots, windows and markings baked into one atlas and the lattice mast as cards.
Rails, whips, lifebuoys, ladders, rafts and bollards are `Fine_` (hidden at range, no sun shadows).

## 9. The 8 silhouette features, in order

1. Mid sphere radome (7.6 m) standing alone on the open deck amidships.
2. Aft sphere radome (6.4 m) raised on its pyramid pedestal and lattice ring: the highest dome.
3. Tall main mast behind the bridge: tapered plated tower, outrigger ring, lattice top.
4. Twin side-by-side funnel casings with black flared caps, between the two spheres.
5. Drum radome with domed cap on the bridge roof, and the overhanging bridge with its visor roof.
6. Long dark gallery slots along the high hull side (four amidships, one under the helideck).
7. Stepped hull top: low foredeck with sheer and bulwark, high midbody, lower helideck and flat transom
   with openings.
8. Boxy hangar block facing the helideck, with two small bulb domes on its roof.

## 10. Open questions

1. Hull number: 853 (as the refs) or 793 (current)?
2. The refs show no forward 37 mm gun and only two small mounts at the forward corners of the 01 deck.
   `Gun37` is placed from the real ship's layout, not from the refs. Keep, move or drop?
3. The refs are a third-party model, not photos. Deck heights and the rudder count should be checked
   against photos of the real ship if any are added.
