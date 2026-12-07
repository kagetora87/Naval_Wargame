# LHA-6 stern: design spec (revises the stern parts of `lha_design_spec.md`)

Scope: everything aft of Y = -116 above Z = 9, plus a check of all six weapon positions. Coordinates as in the main spec (1 unit = 1 m, +Y bow, +X starboard, +Z up, Z = 0 waterline).

**Tags:** [P] measured on a photo, [E] estimated, [G] guess (not visible). Heights and widths come from ref3 (telephoto, straight astern; 35.1 px/m, taking the transom as 31 m wide and the flight deck top as Z = 20) and are good to +/-0.3 m. Fore-aft depths come from ref2 only, using the 3.9 m ESSM cells and a 1.0 m rail as rulers, and are good to +/-1.5 m. Published facts used: two each of Mk 29, Mk 49 and Mk 15 (owner's brief). No web search was run; nothing here rests on an outside source.

## 0. What is wrong now (r7 captures against ref2/ref3)

1. **The flight deck covers the stern.** In ref2 the whole top of the ESSM launcher, the CIWS, a capstan and people on the fantail are in open sky aft of the deck edge. The real stern is a staircase in side view: flight deck, then the gallery 3 m lower, then the fantail 3 m lower again. The model has the deck edge and fantail edge at the same Y, which makes the hollow two-storey box.
2. **Both levels are 2.0 to 2.5 m too low.** Fantail deck is Z = 14.0, not 11.5; gallery is Z = 17.1, not 15.5 [P ref3].
3. **Nothing closes the back.** The real stern has a full-width stern bulkhead under the deck edge. The pillars and empty floors in r7_o do not exist.
4. **The gallery is a short balcony, not a full-width floor.** It spans X = -7 to +7 only. Starboard of X = +7 the fantail is open to the sky: that is the CIWS's "lower platform".
5. **The RAM sponson is too low, too small and too far forward**, and has no knee bracket. It sits at gallery level in the cut corner of the flight deck.

## 1. Stern layout

### 1.1 Stations (aft to forward)

| Y | What | Tag |
|---|---|---|
| -128.5 | fantail aft bulwark face: the ship's aft extreme (unchanged) | main spec |
| -128.0 | RAM sponson aft edge | [P] ref2 |
| -127.0 | gallery centre balcony aft edge | [P] ref2 |
| -126.5 | lower transom plane (unchanged) | main spec |
| -125.5 | gallery port part aft edge | [E] |
| -123.5 | **flight deck aft edge (was -128.5: trim 5.0 m)** | [P] ref2, 3.5 to 5.3 m |
| -123.0 | stern bulkhead (the closing face) | [E] |
| -119.0 | forward end of the flight deck corner chamfers | [P] ref2 |

**Decision for the owner:** the trim keeps length overall at 257 m. The other way to get the same staircase is to leave the flight deck alone and push fantail, gallery and transom 5 m aft (length 262 m, wrong); not recommended. With the trim, deck markings aft of Y = -121 move or shorten (tram line and foul line end at Y = -119.5).

### 1.2 Flight deck aft end
- Aft edge straight from X = -13.5 to +13.5 at Y = -123.5. Corners cut at 45 deg over 4.5 m to (+/-18.0, -119.0) [P ref2].
- Edge girder 0.5 m deep; safety-net frames along the aft edge and both chamfers (1.5 m wide, angled 20 deg up, alpha mesh). The deck overhangs the stern bulkhead by 0.5 m only.

### 1.3 Stern bulkhead (closes the box)
- Vertical plate at Y = -123.0, X = -15.5 to +15.5, Z = 14.0 to 19.5. Haze grey, sunlit in ref2. No pillars, no openings into the hull.
- Fantail level (Z = 14 to 16.9): four watertight doors at X = -12, -4, +4, +9 [E]; hose reels, lockers, cable runs, placards (normal map plus a few 0.2 m boxes). Gallery level: one door at X = +5 (a man stands in it in ref2), a red sign, two loudspeakers.

### 1.4 Upper gallery, deck Z = 17.1 [P ref3]
- Cantilevered balcony on the bulkhead, slab 0.35 m thick, fascia plate 0.4 m deep, six plate knees underneath [E]. Underside closed and dark.
- Plan: port part X = -7.0 to -2.9, 2.5 m deep (aft edge Y = -125.5); centre and starboard part X = -2.9 to +7.1, 4.0 m deep (aft edge Y = -127.0). It stops 1.5 m short of the fantail edge, so a strip of fantail is visible aft of it from above.
- Pipe rails 1.0 m high, three courses, stanchions every 1.5 m, on all open edges.
- **Starboard end (X = +7.1):** inclined ladder with hoop handrails down to the fantail, running aft to forward, 0.8 m wide (ref2).
- **Port end: equipment house** X = -10.3 to -7.0, Y = -126.0 to -123.0, Z = 17.1 to 19.4, flat roof. Aft face: a framed, recessed dark panel 2.4 x 1.6 m (ref3). It joins the RAM sponson to the gallery.

### 1.5 Fantail, deck Z = 14.0 [P ref3]
- Plan: X = -15.5 to +15.5, Y = -128.5 to -123.0 (5.5 m deep). The part under the gallery is in shadow; **starboard of X = +7.1 and port of X = -10.3 it is open to the sky.**
- **Bulwark:** solid plate 1.2 m high (top Z = 15.2), corners rounded 1.5 m. The side bulwarks are the hull shell carried up. The side shell's top edge steps down from Z = 19 to Z = 15.2 at Y = -121 in a concave quarter-round sweep, 2 m radius (ref8).
- **Rail openings in the aft bulwark** (pipe rail in place of plate) [P ref3]: port X = -12.9 to -10.6; centre X = -5.1 to +5.1; starboard X = +10.4 to +13.1 (the CIWS notch, section 3.2). Solid plate between.
- **Chocks:** oval openings 0.6 x 0.4 m with rolled rims through the bulwark at X = +/-14.0 and +/-9.2, centre Z = 14.5 [P ref3].
- **Centre ledge:** shelf 0.4 m deep at Z = 13.4 under the centre rail opening, on small brackets every 1 m (ref3).
- **Stern ladder:** vertical ladder with a yellow davit post on the aft face at X = -10.1, from Z = 15.6 down to 9.5 (ref3).
- **Fittings:** bitts (pairs of 0.4 m posts) at X = +/-13.5 and +14.2 near the aft bulwark; capstans under tan canvas at X = +9.6 and -9.5, Y = -125.5 (ref2); orange life ring on the centre rail at X = -2.5. The centre tarpaulin-covered mount with a white sensor ball (existing `Mk38_Aft_C`) goes to (0.0, -127.6, 14.0) [P ref3]. The existing `Mk38_Aft_S` is more likely the starboard capstan [E]: build the capstan and drop that mount unless the owner wants it.

### 1.6 Under the fantail (unchanged in plan, re-levelled)
- The fantail overhangs the transom by 2.0 m on a sloped dark soffit from (Y = -128.5, Z = 12.0) to (Y = -126.5, Z = 9.5) [E]. At each corner the soffit deepens into a concave fairing down to Z = 6 at the hull corner (ref8). ref8 hints the overhang may be more than 2 m, ref2 says it is not; keep 2.0 m.
- Twin-arch mooring recesses on the corner fairings: X = +/-13.5, Z = 10.4 to 11.8 [P ref3] (were Z = 9 to 10.5).
- Vertical guide slots at X = +/-12.5 and the name start below the soffit; name centre Z = 9.0 (ref3).

### 1.7 Other aft forms
- **Starboard quarter sponson:** platform at Z = 17.0 under the starboard chamfer, X = +13.5 to +18.0, Y = -123.0 to -117.0, pipe rails, lockers. Overhangs the side shell by 2.5 m on two raking tube struts down to the shell at Z = 14 [P ref3, ref2].
- **Port radome** (`Dome_Sponson_P`): keep the plan position, but raise the platform to Z = 16.6. Dome 3.6 m diameter on a short drum, top at Z = 19.9, level with the flight deck; inboard side touches the catwalk rail (centre X = -21.0) [P ref3, ref2]. ref2 puts it nearer Y = -102 than -95 [E, +/-5 m].
- **No boats** at the stern in any photo.

## 2. The six weapons

| Mount | Real location | Base (X, Y, Z) | Shown in | Confidence | Current model |
|---|---|---|---|---|---|
| `ESSM_Aft` | centreline, upper stern gallery, stowed pointing aft | (0.0, -125.3, 17.4) on a 0.3 m plinth | ref2, ref3 | high; Y +/-1.5 | (-1.0, -123.8, 15.5): **1.9 m too low, 1 m off the centreline** |
| `RAM_Aft` | port quarter sponson at gallery level, in the cut deck corner | (-14.5, -126.0, 17.1) | ref2, ref3, ref8 | high; X +/-1, Y +/-1.5 | (-19.8, -121.5, 15.0): **wrong. 5.3 m too far outboard, 4.5 m too far forward, 2.1 m too low** |
| `CIWS_Aft` | starboard end of the fantail, at the aft bulwark, in open sky | (+11.8, -127.2, 14.0) | ref2, ref3, ref8 | high; Y +/-0.7 | (11.6, -125.9, 11.5): **2.5 m too low**; move 1.3 m aft |
| `RAM_Fwd` | forward-most mount on the forward weapons house roof, port-forward corner | forward of `ESSM_Fwd`, roof level | ref9 | high for order, medium for place | (12.0, 14.8, 24.0): **order reversed, it is aft of the ESSM** |
| `ESSM_Fwd` | same roof, just aft of the RAM, starboard half; a flat blast plate forward and aft of it; SATCOM dome aft of that | aft of `RAM_Fwd`, roof level | ref9, ref1 | high for order | (13.5, 20.6, 24.0): place plausible, but it must be the aft one of the two |
| `CIWS_Fwd` | pilot house roof, forward of and below the forward cone platform | as now | ref1, ref9 | high for place | (10.6, 5.2, 33.75): no change |

Forward fix: swap the two so that bow to stern the roof reads RAM, blast plate, ESSM, blast plate, dome (ref9). Keep 6 m or more between the two train axes. The blast plates are flat sheets about 2.5 m high, leaning 15 deg [E].

## 3. The three aft platforms

### 3.1 ESSM platform: the gallery centre balcony (section 1.4)
- Plan: the 10.0 x 4.0 m centre and starboard part, deck Z = 17.1. Mount plinth 2.4 m diameter x 0.3 m at (0.0, -125.3).
- Ref3 check: cell faces span X = -1.6 to +1.7, Z = 18.4 to 19.6, with four white covers per box, each with a red ring. Cell undersides (Z = 18.4) clear the 1.0 m rail (Z = 18.1) by 0.3 m. Stowed, the cell mouths reach Y = -128.0, 1.0 m aft of the rail, as in ref2.
- Ties: slab welded to the stern bulkhead; knees under; top of launcher 0.4 m below the flight deck top and 1.8 m aft of the deck edge, so nothing is above it.
- **Clearance:** rear swing 1.9 m against 2.3 m to the bulkhead. Train +/-110 deg from astern. Within +/-45 deg of astern, elevation from -5 deg is clear. Beyond that, minimum elevation +15 deg: to port the house roof (Z = 19.4) and RAM, to starboard the CIWS radome (Z = 18.7). No training through the forward arc.

### 3.2 Starboard lower CIWS platform: the open starboard end of the fantail
- Plan: fantail deck X = +7.1 to +15.5, Y = -128.5 to -123.0, Z = 14.0, open to the sky. Bounded by the stern bulkhead, the starboard side bulwark, the aft bulwark, and the gallery ladder.
- **CIWS notch:** the aft bulwark is cut from X = +10.4 to +13.1. A 0.6 m deep step-out with a 1.0 m pipe rail (top Z = 14.9) stands in the gap [P ref3]. The mount is on a 0.15 m foundation ring 2.2 m in diameter, on the deck, right at the notch.
- Ref3 check: radome spans X = +11.4 to +12.5, top Z = 18.6 (4.7 m mount on Z = 14.0).
- On the same deck: the starboard capstan at (+9.6, -125.5), bitts at X = +13.5 and +14.2, the gallery ladder foot at (+7.5, -124.0).
- **Clearance:** swing radius 1.9 m. Nearest structures: aft rail 1.3 m (barrels at Z = 16.5 pass over it), side bulwark 3.7 m, bulkhead 4.2 m, starboard quarter sponson corner 4.5 m and 3 m up, gallery edge 4.7 m. Train 30 to 250 deg (bow through starboard to the port quarter); cut-out to port where the balcony and ESSM stand. Elevation -10 to +80 deg.

### 3.3 Port RAM platform: the port quarter sponson
- Plan: rectangle X = -20.5 to -10.3, Y = -128.0 to -122.5, deck Z = 17.1 [P ref3: X = -20.6 to -11.3]. Outer corners rounded 0.5 m. Inboard it butts the equipment house; forward it tucks under the port chamfer. **Outboard of X = -15.5 it overhangs the side shell by 5.0 m.**
- **Supports** [P ref3]: edge beam 0.7 m deep under the slab (Z = 15.9 to 16.6). Under it two plate knees at Y = -127.3 and -123.5: triangles from the tip (X = -19.6, Z = 16.3) to the shell (X = -15.5) from Z = 16.3 down to Z = 12.9, 0.15 m plate with a 0.3 m flange on the sloping edge, each with **three rounded-rectangle lightening holes** (about 1.2 x 0.7 m). Real geometry: they are the stern's port silhouette in ref3.
- **Rails:** solid plate bulwark 1.1 m high on the aft edge from X = -14.5 to -10.3, vertical stiffeners every 0.7 m on its aft face. Pipe rails everywhere else. Dark non-skid mats on the outboard half (ref2).
- **Mount:** train axis (-14.5, -126.0). Stowed pointing aft-port, raised about 25 deg, so the box top shows 0.8 m above the flight deck in ref3.
- **Clearance:** swing radius 2.1 m; 2.5 m to the chamfer edge, 4.2 m to the house. Train 175 to 300 deg at 0 deg elevation (astern through the port beam; forward of that the catwalk and radome block). Above +15 deg elevation, 150 to 320 deg. Elevation -10 to +80 deg.

## 4. Materials and reading at RTS height

| Surface | Material |
|---|---|
| Bulkhead, bulwarks, house, knees, soffit, rails | hull haze grey (same material as the side shell); panel seams, stiffeners, doors, rust weeps under scuppers and chocks in normal and roughness maps |
| Fantail, gallery and sponson decks | dark grey non-skid, roughness 0.9, lighter worn paths at doors and ladder; darker mats on the RAM sponson |
| Flight deck aft strip | as the flight deck; edge plate haze grey |
| Undersides (gallery, sponsons, deck overhang, soffit) | haze grey with baked AO strong enough to read as a dark band; never unlit black |
| CIWS radome | white, satin. ESSM covers: white with red rings. Life ring: orange. Davit: yellow. Covers: tan canvas |
| Nets | alpha-tested mesh on tube frames |

**Must read at 300 to 600 m:**
1. The staircase profile from the side: flight deck, gallery, fantail.
2. A solid lit bulkhead behind the weapons, with one dark shadow band under the gallery. No see-through box.
3. Three separate weapon shapes across the stern, each against sky or lit plate: RAM box breaking the port outline on its knees, ESSM twin boxes on the centreline, white CIWS dome low on the starboard side.
4. The asymmetry: port side builds out (sponson, radome ball), starboard side is cut down to the open fantail.

Rails, stanchions, bitts, chocks, doors, the ladder and the ledge brackets are fine parts (hidden at range, no sun shadows). Knees, house, bulwarks and the bulkhead stay in the far LOD.

**Sweep check:** train and elevate all three aft mounts through the arcs above; no intersection with rails, house, deck edge, nets or each other.
