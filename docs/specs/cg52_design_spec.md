# USS Bunker Hill (CG-52) design spec

Ticonderoga-class guided-missile cruiser, VLS group (CG-52 to CG-73), as seen 2015-2024.
Sources: 13 store-model renders in `docs/reference/cg52/` and 20 US Navy photos in `docs/reference/cg52/photos/`. Where they disagree the photos win (section 11).

**Coordinates:** metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships. Transom Y -86.4, stem Y +86.4. Yaw = degrees clockwise from the bow, seen from above.
**Scale:** 172.8 m LOA, 16.8 m beam, 6.6 m hull draught, about 10 m at the sonar dome.
**How the numbers were made:** lengths from the level broadside `port_beam_anchored_cg56.jpg` (0.106 m per pixel), cross-checked on `stbd_beam_high_cg59.jpg`. Lengths are good to about 1 m and heights to about 0.4 m unless marked. **[G]** = guess (not measurable in the references; from class knowledge or proportion).

**Side labels are swapped in both index files.** `SOURCES.md` and `LIST.md` say "bow right = port side". It is the other way round: with the bow to the right you see the **starboard** side. The hull numbers read correctly, so no image is mirrored. So `port_*` photos show starboard, `stbd_*` photos show port, and render `4a42bfb56c` is the starboard profile. This spec uses true sides, and file names as they are.

Ship asymmetries to keep (all confirmed in photos):

| Item | Side |
|---|---|
| Forward deckhouse SPY-1 faces | forward and **starboard** |
| Aft deckhouse SPY-1 faces | aft and **port** |
| Forward funnel group | offset to **port** |
| Aft funnel group | offset to **starboard** |
| Aft SPG-62 pair | on the port (SPY) half of the aft deckhouse roof |
| Harpoon launchers | both on the **port** quarter |
| Side anchor | **starboard** bow only (plus one stem anchor) |
| Flight deck control cupola | forward **starboard** corner of the flight deck |

---

## 1. Hull

Spruance-derived: long raised main deck from the stem to Y -67.5, then one deck down to a short fantail. Sharply raked clipper stem (about 45 degrees), wall sides amidships, flat transom, large bow sonar dome.

### 1.1 Station table

Half-breadths at the waterline and deck edge are [G] (no body plan in the references), fitted to the 16.8 m beam, the measured deck plan and the transom width.

| Y | Half-breadth WL | Half-breadth deck edge | Keel Z | Deck-edge Z | Note |
|---|---|---|---|---|---|
| -86.4 | 5.6 | 6.2 | -0.9 | 3.4 | transom |
| -75 | 6.9 | 7.3 | -2.6 | 3.4 | fantail, buttock lines rising |
| -67.5 | 7.5 | 7.8 | -3.7 | 3.4 / 6.0 | deck break |
| -55 | 8.0 | 8.2 | -4.8 | 6.0 | |
| -40 | 8.3 | 8.4 | -6.0 | 6.0 | |
| -20 | 8.4 | 8.4 | -6.6 | 6.0 | |
| 0 | 8.4 | 8.4 | -6.6 | 6.0 | max beam |
| +20 | 8.1 | 8.4 | -6.6 | 6.0 | |
| +35 | 6.9 | 7.9 | -6.6 | 6.0 | forward deckhouse front, sheer starts |
| +50 | 4.9 | 6.9 | -6.6 | 6.7 | |
| +60 | 3.3 | 5.9 | -6.6 | 7.3 | |
| +70 | 1.5 | 4.4 | -6.5 | 7.9 | dome below |
| +76.5 | 0 | 3.0 | - | 8.3 | waterline meets stem |
| +86.4 | - | 0 | - | 8.9 | stem head; bulwark top 9.9 |

### 1.2 Sheer, knuckle, flare, bulwark

- Main deck edge is flat at Z 6.0 from Y -67.5 to +35, then rises in a smooth curve to Z 8.9 at the stem (measured: 6.0 at +33, 7.6 at +65, bulwark top 9.9 at the stem).
- Deck camber about 0.15 m at the centreline [G].
- Stem: straight, raked about 45 degrees from the waterline (Y +76.5) to the stem head (Y +86.4, Z 9.9).
- Bow flare: strong above a soft crease that runs about 2.4 m below the deck edge from Y +40 to the stem [G]. Model the crease as a soft shading line, not a hard chine.
- Bow bulwark: Y +64.7 to the stem, 1.0 m high at its aft end, 1.1 m at the stem. Its aft end drops to the deck in a 2 m slope. Inboard face has triangular stiffener brackets every 1.2 m (see `forecastle_from_bow_cg58.jpg`).

### 1.3 Deck break and fantail

- Main deck Z 6.0. Fantail Z 3.4 (step 2.6 m).
- Break bulkhead at Y -67.5, with chamfered corners in plan (centre part 9 m wide, corners cut back 2 m at 45 degrees), two watertight doors and an inclined ladder on the port side.
- Hull side: the sheer line sweeps down from the main deck (Y -63) to the fantail (Y -68.5) in a concave quarter curve. This curve is a class signature.

### 1.4 Transom

Flat, 12.4 m wide at the fantail deck [G +/-1], 11.2 m at the waterline, corners rounded 0.5 m. Raked about 5 degrees (top aft). Bottom edge about 0.9 m below the waterline. Details: one round opening 0.8 m across on the centreline at Z 1.9 (towed gear), two small square ports low on the starboard side at Z 0.9, draft marks on the starboard side.

### 1.5 Sonar dome (SQS-53)

Teardrop bulb under the forefoot. Y +64 to +79 (15 m), 5.5 m wide, 3.8 m deep, axis Z -7.9, bottom Z -9.8 [G on width and depth]. Bluntly rounded front, fines into the keel aft. The front reaches 2.5 m ahead of the waterline stem. Black rubber window on the lower half, red elsewhere.

### 1.6 Appendages (all [G], render-based)

| Part | Position | Size |
|---|---|---|
| Bilge keels x2 | Y -25 to +20, X +/-7.3, Z -5.3 | 0.9 m deep, canted 45 degrees |
| Skeg | centreline, Y -62 to -40 | fairs from keel Z -6.6 up to -3.7 |
| Shafts x2 | leave hull Y -52, X +/-4.4, slope down aft to hub | 0.6 m across |
| Struts | intermediate I-strut Y -62; main V-strut Y -73 | |
| Propellers x2 (CRP, 5 blades) | Y -75, X +/-4.4, hub Z -5.2 | 5.2 m across (tips below the keel line) |
| Rudders x2 (spade) | stock Y -80.5, X +/-4.4, Z -1.6 to -6.4 | chord 3.5 m top, 2.5 m bottom |

### 1.7 Boot top

Black band Z -0.4 to +0.8 (0.8 m shows above water in photos). Red anti-fouling below, haze grey above.

---

## 2. Superstructure

Deck levels used below: main 6.0, 01 = 8.7, 02 = 11.4, 03 = 14.0, 04 = 17.0 (tops of both radar blocks), bridge roof 20.0.

### 2.1 Layout along Y

| Block | Y from | Y to | Half-width | Z base to top | Notes |
|---|---|---|---|---|---|
| Forward radar block, lower | +21.3 | +35.0 | 7.5 | 6.0 to 11.4 | walls vertical, almost flush with the hull side |
| Forward radar block, upper | +21.3 | +35.0 (base) | 7.5 at base, 6.5 at top | 11.4 to 17.0 | all four walls lean in about 10 degrees |
| Bridge (pilothouse) | +22.0 | +30.0 | 5.5 | 17.0 to 20.0 | front set back 3.5 m from the block front |
| Bridge wings | +24.0 | +28.0 | out to 7.6 | deck 17.0 | open, solid waist-high screen |
| Forward funnel housing | +8.0 | +16.0 | 4.5, centre X -2.0 | 11.4 to 18.8 | port offset |
| Link house (01-03) | -3.5 | +21.3 | 6.3 | 6.0 to 14.0 | 01 walkways outboard, CIWS platforms on top |
| Boat deck (open) | -15.7 | -3.5 | full beam | deck 8.7 | lattice mast on centreline |
| Aft deckhouse, hangar block | -31.0 | -15.7 | 7.0 | 6.0 to 14.0 | walls vertical; gallery at Z 14.0 |
| Aft deckhouse, radar block | -31.0 | -20.0 | X -7.0 to +1.0 at base | 14.0 to 17.0 | port half; walls lean in about 10 degrees |
| Aft funnel housing | -23.0 | -16.5 | 3.5, centre X +3.0 | 14.0 to 17.5 | starboard offset |
| Flight deck | -52.5 | -31.0 | 7.2 | deck 8.7 | section 4 |

Half-widths other than the two radar blocks and the hangar face are [G +/-0.7].

### 2.2 Forward deckhouse and bridge

- The big faceted block is the main recognition feature from ahead. Front face: vertical to Z 11.4, then leaning back 10 degrees to Z 17.0. A visible horizontal crease marks the change.
- Front face fittings: ship's bell on the centreline at Z 8.5, two watertight doors at the outer ends at main-deck level, two small round ports high on the face.
- Bridge: 11 windows across the front, 3 more down each side, each about 0.75 m wide and 0.9 m tall, sill Z 18.3. Band of award letters/ribbons below the wing windows (decal, optional).
- Bridge roof carries the two forward SPG-62 and small domes (section 5). Two large SATCOM radomes stand just aft of the bridge, one each side.

### 2.3 Aft deckhouse

- The hangar (section 3) fills the block from the 01 level (Z 8.7, level with the flight deck) to the 03 level (Z 14.0). Below it, at main-deck level, are closed compartments.
- A gallery with rails runs round the aft face and sides at Z 14.0, carried on brackets.
- Upper radar block sits on the port half. The starboard half of the roof carries the aft funnel group, one large radome (3.2 m, at Y -25.5, X +3.5, top Z 20.4) and one smaller radome (1.8 m, at Y -30, X +5, top Z 19.0).

### 2.4 SPY-1 array faces

Each face: flat octagon 3.7 m across flats in a raised octagonal frame 4.2 m across, standing 0.1 m proud of the wall. It lies in the leaning wall, so it tilts back about 10 degrees. Photos show the frame as a clear raised rim and the array as a paler tan-grey than the wall.

| Face | Centre X | Centre Y | Centre Z | Faces (yaw) |
|---|---|---|---|---|
| Forward | +2.3 | on front wall (about +34.2) | 14.4 | 0 |
| Starboard | on side wall (about +6.9) | +26.8 | 14.4 | 90 |
| Aft | -2.5 | on aft wall (about -30.5) | 14.6 | 180 |
| Port | on side wall (about -6.9) | -25.3 | 14.6 | 270 |

### 2.5 Funnel groups

Plain round steel stacks rising from a slab-sided housing with louvred intakes on its sides. Dark soot-black rims.

| Group | Y range | Centre X | Stacks (bow to stern) | Stack top Z |
|---|---|---|---|---|
| Forward | +8.5 to +15.5 | -2.0 | 2 large (2.1 m across), then 1 slim (0.9 m) | 22.3 |
| Aft | -23.0 to -16.5 | +3.0 | 1 or 2 slim (0.9 m, 0.6 m), then 2 large (2.1 m) | 20.2 |

Stacks stand 3.5 m (forward) and 2.7 m (aft) above their housings. Black cap band 0.4 m. X offsets are [G +/-1].

### 2.6 Amidships and boats

- Boat deck at 01 level, Y -15.7 to -3.5. One 7 m RHIB each side in a cradle, Y -14.5 to -7.5, X +/-5.8, keel Z about 9.6 [G]. Each has a single-arm slewing davit about 5 m high beside it, at Y -6.
- Port and starboard fuelling stations and an accommodation ladder stowed flat against the starboard side near Y -2 (detail only).
- Life raft canisters: a row of 6 white rounded canisters each side on the 01 deck edge, Y +2 to +9, and 3 more each side near Y -12.

---

## 3. Hangar

Two bays side by side in the aft deckhouse, opening aft onto the flight deck. Aft wall at Y -31.0.

| Part | X | Y | Z | Size |
|---|---|---|---|---|
| Port door opening | -6.4 to -2.2 (centre -4.3) | -31.0 | 8.7 to 13.2 | 4.2 wide, 4.5 high |
| Starboard door opening | +2.2 to +6.4 (centre +4.3) | -31.0 | 8.7 to 13.2 | 4.2 wide, 4.5 high |
| Centre pier | -2.2 to +2.2 | -31.0 | 8.7 to 14.0 | carries 4 white vertical line-up stripes, each 0.25 m wide, 0.9 m apart, Z 9.0 to 13.6 |
| Door housings | same X as each door | -31.3 to -30.5 | 13.2 to 13.9 | box 0.8 deep, 0.7 high, tucked under the gallery |
| Gallery over the doors | full width | -32.0 to -31.0 | deck 14.0 | 1.0 m wide catwalk with rails and floodlights |

- Doors are horizontal-slat roller shutters: about 9 panels of 0.5 m. Rig as `Hangar_Door_P` and `Hangar_Door_S`, 0 = shut, 1 = open, panels rising straight up into the housing. Guide rails 0.15 m wide each side.
- Interior: one simple lit box per bay, 4.6 m wide, 4.8 m high, 13 m deep (Y -31 to -18) [G]. Light grey walls, dark non-skid floor with the RAST track running in, two overhead strip lights. No fittings.
- Door widths come from `stern_on_cg61.jpg` (each door and the pier are close to one third of the wall); heights are [G +/-0.4].

---

## 4. Flight deck

- Extent Y -52.5 to -31.0 (21.5 m), 14.4 m wide, deck Z 8.7 (01 level). The aft corners are cut at 45 degrees (2.5 m). It stands on the main deck on a low house with open side galleries and stanchions; the main deck runs past beneath on both sides.
- Safety nets: hinged frames 1.4 m wide round the sides and aft end, drawn level (outboard) as in most photos. No fixed rails on the deck itself.
- Control cupola: glazed, 2.2 m across, 1.0 m high, at the forward starboard corner (X +5.8, Y -32.5).
- Markings (white unless noted), from `port_beam_high_cg59.jpg`, `stbd_quarter_high_cg59.jpg`, `flight_deck_cg67.jpg`:
  - perimeter line 0.3 m wide, 0.6 m inside the deck edge, following the cut corners;
  - landing circle 7.3 m across, line 0.4 m wide, centre Y -43, with a centre spot;
  - fore-and-aft line-up line on the centreline, running on up the hangar pier as the 4 stripes;
  - an athwartship line through the circle centre and short tick marks outside the circle;
  - small yellow dashes inside the circle.
- RAST: two recessed steel tracks 0.35 m wide, from the landing circle forward into each hangar bay, converging aft [G on the exact angle]. Rust-brown staining along them.
- Deck surface: dark non-skid with a grid of round tie-down points every 1.5 m.

---

## 5. Masts and sensors

### 5.1 Foremast (pole, with struts)

- Foot on the bridge roof, Y +17.5, X 0. Stout pole braced by two raked legs aft. Top Z 34.7.
- Yard at Z 30.0, 13 m span, with many small whip and dipole antennas.
- Platform at Z 27 on the forward side.

### 5.2 Main mast (lattice)

- Four-leg open lattice. Forward legs vertical at Y -3.9; aft legs raked, from Y -9.0 at the foot to Y -5.5 at the top. Foot width 4.5 m athwartships, top 1.6 m. Foot Z 11.4, lattice top Z 31.5.
- Yard at Z 30.5, 15 m span, braced below.
- Pole topmast above: round platform at Z 33.6 (2.4 m across) with a small dome; second small platform at Z 38; top Z 41.5.

### 5.3 Sensors

| Sensor | X | Y | Z (centre) | Size | Stowed yaw | Notes |
|---|---|---|---|---|---|---|
| SPG-62 no. 1 | -3.6 | +23.5 | 22.9 | dish 2.3 m | 0 | on bridge roof, pedestal 2 m; elevated about 30 degrees |
| SPG-62 no. 2 | +3.6 | +23.5 | 22.9 | dish 2.3 m | 0 | abreast of no. 1 |
| SPG-62 no. 3 | -3.5 | -19.3 | 24.3 | dish 2.3 m | 180 | on a tower 5 m above the radar block roof |
| SPG-62 no. 4 | -3.5 | -24.3 | 22.1 | dish 2.3 m | 180 | lower, fires under no. 3 |
| SPQ-9B | 0 | +18.5 | 29.0 | slab 1.6 wide, 1.9 high, 0.5 thick | rotates | grey slab on the foremast forward side |
| Foremast radome | 0 | +19.5 | 26.4 | drum 2.2 across, 2.7 high, domed top | - | white, on the forward platform |
| SPS-73 nav radar | 0 | +17.5 | 35.0 | bar 2.0 m | rotates | foremast top |
| Surface search bar | 0 | +19.0 | 31.0 | bar 2.4 m | rotates | foremast, above the yard [G] |
| TACAN (URN-25) | 0 | -4.5 | 41.2 | disc 1.3 across, 0.5 high | - | main mast top |
| Main mast dome | 0 | -5.5 | 34.4 | 1.2 m | - | on the Z 33.6 platform |
| SPS-49 | 0 | -7.0 | about 27 | 7.3 wide, 4.3 high | rotates | **not fitted in any 2015-2024 photo**; see 11 |
| SLQ-32 x2 | +/-7.0 | +19.5 | 17.8 | box 2.2 long, 1.4 wide, 2.4 high | faces outboard | on side sponsons just aft of the bridge wings [G] |
| SATCOM radome, large x2 | +/-5.0 | +17.0 | 21.0 | 3.0 m | - | port and starboard, aft of the bridge |
| SATCOM dome, small | +3.5 | +0.0 | 18.4 | 1.4 m on a 3 m pedestal | - | starboard, by the CIWS |
| Aft radomes | see 2.3 | | | 3.2 m and 1.8 m | - | starboard half of the aft roof |

X positions of nos. 3 and 4 are [G +/-1.5]. Rig rotating antennas as `*_Rot`; SPG-62 as `*_Train` then `*_Elev`.

---

## 6. Weapons

### 6.1 Sockets

Module origin = centre of its base; +Y of the module = stowed heading. Z is the top of the plinth the ship provides.

| Socket | Module | X | Y | Z | Stowed yaw | Ship provides |
|---|---|---|---|---|---|---|
| `Socket_Mk45_Fwd` | mk45 (empty) | 0 | +53.3 | 7.3 | 0 | ring plinth 4.2 m across, 0.25 high |
| `Socket_Mk45_Aft` | mk45 (empty) | 0 | -72.0 | 3.75 | 180 | ring plinth 4.2 m across, 0.25 high |
| `Socket_CIWS_S` | ciws | +5.5 | +3.0 | 15.0 | 90 | platform 6 x 6 m on the link house, rails on three sides, clear to 2.9 m radius |
| `Socket_CIWS_P` | ciws | -5.5 | +3.0 | 15.0 | 270 | same |
| `Socket_Mk38_S` | mk38 | +6.6 | -54.5 | 6.3 | 90 | round pad 1.6 m across, 0.3 high, on the main deck |
| `Socket_Mk38_P` | mk38 | -6.6 | -54.5 | 6.3 | 270 | same |
| `Socket_Harpoon_A` | harpoon_quad (empty) | -4.8 | -83.2 | 3.5 | 90 | deck frame pad 3.2 x 2.6 m, 0.1 high |
| `Socket_Harpoon_B` | harpoon_quad (empty) | -4.8 | -80.2 | 3.5 | 270 | same |
| `Socket_SVTT_S` | svtt | +6.0 | -42.0 | 6.0 | 90 | inside the house under the flight deck; side opening 4.0 wide, 1.6 high [G] |
| `Socket_SVTT_P` | svtt | -6.0 | -42.0 | 6.0 | 270 | same |

Notes:
- CIWS X and platform Z are [G +/-0.6]; Y is measured on both sides. The gun-mount tops reach about Z 19.6 in photos.
- Mk 38: seen in three photos at the aft end of the flight deck on the main deck, both sides. The renders do not have them.
- Harpoon: the two quad launchers stand one behind the other on the port quarter and fire across each other, one to each beam, canisters raised about 35 degrees. Which launcher fires to which side is [G]. `fantail_gun_harpoon_cg73.jpg` shows the bare A-frame racks with no canisters; the ship should look right with the socket empty, so model the low deck pads only.
- SVTT: the tubes are not visible from outside in any reference. Position is [G]; if the opening looks wrong in game, keep the socket and close the opening with a shutter.

### 6.2 Decoy launchers (positions only, all [G])

| Item | X | Y | Z | Yaw |
|---|---|---|---|---|
| Mk 36 SRBOC, 2 per side | +/-6.8 | +10.0 and +12.5 | 11.4 | 60 and 120 (mirror to port) |
| Nulka, 1 per side | +/-6.5 | +6.0 | 11.4 | 90 / 270 |

### 6.3 Mk 41 VLS (part of the ship)

Two identical 61-cell groups.

| Group | Cell field Y | Cell field X | Plinth Y | Plinth X | Deck Z | Plinth top Z |
|---|---|---|---|---|---|---|
| Forward | +36.5 to +45.2 | -3.15 to +3.15 | +36.0 to +45.7 | -3.9 to +3.9 | 6.2 | 6.6 |
| Aft | -65.7 to -57.0 | -3.15 to +3.15 | -66.2 to -56.5 | -3.9 to +3.9 | 6.1 | 6.6 |

- Field 8.7 m long, 6.3 m wide. The plinth stands 0.4 to 0.5 m above the deck with a sloped apron 0.5 m wide all round (clear in `fwd_gun_superstructure_cg55.jpg`).
- 8 modules: 4 along the ship, 2 across. Each module is 2.18 m (along Y) by 3.16 m (along X).
- Each module has two rows of 4 cell hatches running athwartships, with a narrow exhaust-uptake hatch strip (0.5 m) between the rows. Cell hatch about 0.70 x 0.85 m, hinged on the uptake side, standing 0.12 m proud, with a raised rim and two hinge lugs.
- Seen from above: 8 athwartship rows of 8 hatches in 4 pairs, 4 uptake strips, and a centreline seam. This matches the banding seen in `bow_on_high_cg59.jpg`.
- Crane module: one module per group has 5 cell hatches plus one long hatch covering 3 cells (the strikedown crane). Put it at the forward port corner of the forward group and the aft port corner of the aft group [G]; the photos do not resolve it.
- Colour: the hatch field reads paler than the deck (light grey, almost white in strong sun).

---

## 7. Fittings

- **Guard rails:** 3-wire lifelines on stanchions 1.1 m high every 1.8 m along the main deck, fantail, 01 walkways and all platforms. Solid tube rails with mesh on the mast platforms.
- **Bulwark:** see 1.2.
- **Anchors:** (a) stem anchor in a hawse on the centreline at the forefoot of the stem head, Y +84, Z 6.5; often painted gold. (b) starboard bow anchor in a recessed pocket, Y +78.2, X on the hull side, Z 5.0. No port anchor.
- **Ground tackle:** two chains on the forecastle in shallow chain troughs, one to a deck hawse on the centreline at Y +83, one to starboard at Y +77. Two wildcat/capstan heads side by side at Y +67, X +/-1.6, 1.4 m across, 1.0 m high (port top red, starboard top green). Chain stoppers and pelican hooks between.
- **Forecastle gear:** two U-shaped steel screens 2.2 m wide and 1.4 m high at Y +63, X +/-3.6 (line reels with blue covers inside). Jackstaff at the stem. Bullnose and closed chocks in the bulwark.
- **Bitts and chocks:** double bitts (0.45 m posts, 1.0 m high) at X +/-(deck edge - 1.0) at Y +74, +58, +47, -45, -62, -78, with a roller chock outboard of each.
- **Boats and davits:** see 2.6.
- **Life rafts:** see 2.6.
- **Ladders:** inclined ladders from fantail to main deck (port side of the break), main deck to flight deck (aft end, both sides), and 01 to 02 beside the lattice mast. Vertical rungs up both masts.
- **Doors and hatches:** watertight doors 0.66 x 1.68 m with coamings on every deckhouse face at each level; two in the forward block front, two in the break bulkhead. Round scuttles and one yellow/red striped escape hatch border on the forecastle at Y +48, X -2. Round flush deck plates around the forward gun.
- **Draft marks:** white numerals on both bows (Y +74, below the hull number), amidships, both quarters and the transom.
- **Misc:** whip antennas 10 m long on the forward block corners, the aft deckhouse and two at the transom corners; ensign staff on the transom; floodlights under the hangar gallery.

---

## 8. Materials

Real-texture materials, each with albedo, normal and roughness.

| Material | Look | Notes from photos |
|---|---|---|
| Hull and superstructure grey | haze grey, mid-light neutral grey with a slight blue cast, matte | plating shows faint panel "oil-canning" between frames on the hull sides; paint patches of slightly different grey |
| Deck non-skid | darker grey, coarse | on Princeton 2024 the walked areas are worn to a warm tan-brown; on Antietam 2015 it is clean dark grey. Use dark grey with tan wear in traffic areas |
| Flight deck | same non-skid, more worn, tie-down dots, rust-brown along the RAST tracks | |
| VLS hatches | smooth light grey, semi-matte | paler than the deck |
| Boot top | black, satin | 1.2 m band, Z -0.4 to +0.8 |
| Anti-fouling | dull oxide red, matte | far duller than the render; shows only at the stem in photos |
| SPY-1 face | flat tan-grey panel, slightly warmer and paler than the wall, fine grid of radiating elements in the normal map | raised rim in hull grey |
| Radomes | off-white to very light grey, satin | SATCOM domes show a faint equator seam |
| Funnel caps | soot black, matte, fading down into grey | |
| Glass | dark, reflective, slight green tint | bridge windows, cupola |
| Rubber | black, matte | sonar dome window, fenders, RHIB tubes (RHIBs grey-black) |
| Bare steel | dark worn steel | anchor chain (rusty brown), capstan drums, RAST tracks, gun barrels |
| Bulwark inboard | white on Princeton and Antietam, grey on Philippine Sea | use grey |

Weathering (keep it moderate; Princeton 2024 is the heavy case):
- vertical rust streaks below every main-deck scupper along the whole hull side, strongest amidships and aft;
- rust and dark stain below the starboard anchor pocket and down the stem;
- a brown-green waterline scum band just above the boot top;
- soot on the mast legs and on the gear aft of each funnel group;
- wear tracks on the forecastle between capstans and bitts.

---

## 9. Hull number and name (runtime decals)

| Decal | Side | Centre Y | Centre Z | Size | Style |
|---|---|---|---|---|---|
| "52" bow | both | +72.2 | 6.0 | digits 2.5 m high, pair 4.3 m wide | white upright block digits with black drop shadow |
| "52" stern | both hull sides | -84.0 | 2.6 | digits 0.9 m high | white with black shadow |
| "BUNKER HILL" | transom | centred X 0 | 1.1 | letters 0.4 m high, about 6 m long | black, widely spaced capitals |

Keep the hull plating smooth and free of fittings under these stations.

---

## 10. RTS readability

**Must read at 300-600 m (geometry and big value contrast):**
- hull profile: clipper bow, long flat sheer, concave drop to the low fantail;
- the two tall slab-sided radar blocks with the four pale SPY-1 octagons on the right sides;
- two funnel groups, each with paired large stacks and black caps, offset to opposite sides;
- lattice main mast with yard, and the pole foremast;
- white radomes (two by the bridge, two on the aft roof, foremast drum) against grey;
- two gun mounts, two pale VLS fields, flight deck with white circle;
- hull number, boot top line, the gap of the boat deck amidships;
- hangar doors opening and the lit bay behind.

**Detail only (normal maps, or "fine" parts hidden at range):**
- lifelines, stanchions, nets, ladders, doors, scuttles, tie-downs;
- bulwark brackets, chain, bitts, chocks, capstans;
- VLS hatch rims and hinges, louvres, panel seams, oil-canning;
- yard antennas, whips, floodlights, life raft canisters, decoy launchers;
- draft marks, rust streaks, deck wear.

---

## 11. Renders against photos

| # | Renders show | Photos show | Resolution |
|---|---|---|---|
| 1 | Hangar aft wall is solid, with two small personnel doors and three stripes | Two large roller doors with a striped pier between | Build the doors as in section 3 |
| 2 | SPS-49 air-search antenna on a platform on the main mast | No SPS-49 on any of the six ships photographed, 2015-2024 | Leave it off; keep it as an optional part (open question 1) |
| 3 | One anchor, at the stem | Stem anchor plus a starboard bow anchor in a pocket | Model both |
| 4 | No Mk 38 mounts | Mk 38 each side at the aft end of the flight deck, main deck | Add sockets |
| 5 | Each funnel group is two stacks | Two large plus one or two slim stacks per group | Follow photos |
| 6 | Foremast carries only a dome | Slab antenna (SPQ-9B) on the mast with a white drum radome below it | Follow photos |
| 7 | Sonar dome is a slim pod about 14 m long and 2.7 m deep | Not visible | Use the larger class-typical dome [G] |
| 8 | Hull number is slanted, plain white | Upright block digits with black shadow | Follow photos |
| 9 | Bright red bottom, thin boot top, blue-grey decks | Dull red, black band about 1 m, dark grey to tan decks | Follow photos |
| 10 | Bow bulwark is short and smooth inside | About 22 m long with stiffener brackets | Follow photos |
| 11 | Flight deck markings: one box and circle, V-shaped tracks | Perimeter box with cut corners, circle, line-up lines, two tracks | Follow photos |
| 12 | Forecastle box marking is a plain white square with a red ring | White or yellow outline box with dashed cross lines and a red arc round the gun | Follow photos (white) |
| 13 | Harpoon canisters fitted | Fitted on five ships, bare frames on Port Royal 2016 | Empty socket; pads only on the ship |
| 14 | Both index files call bow-right views "port" | They are starboard views | True sides used throughout |

Agreements worth noting: overall layout, the SPY-1 face sides, funnel offsets, forward SPG-62 abreast and aft pair in line, boats each side, the control cupola to starboard, the deck-break shape and the stern name and number.

## Open questions

1. SPS-49: the brief asks for it on the main mast, but no 2015-2024 photo shows one. Fit it anyway, or leave it off as photographed?
2. SVTT: no reference shows the tubes or their openings. Is a guessed side opening under the flight deck acceptable, or should they be hidden behind closed shutters?
3. Deck colour: clean dark grey (2015 look) or worn tan (2024 look)?
4. CIWS module height is given as about 2.0 m, but the real mount stands about 4.7 m. Is the module scaled correctly? The platform height here assumes the real size.
