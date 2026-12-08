# Type 055 (Renhai class) cruiser: 3D model design spec

Target: game-ready Type 055 for a Godot 4 naval RTS (camera 150-600 m, sometimes ~30 m). Model, rig and attach points only: hull, superstructure, flush radar faces, VLS with rigged lids, working roll-up hangar doors, boat bays. **Weapon mounts are sockets only** (section 6). Built by Blender scripts: hull lofted through the station table, deckhouses lofted from plan rings.

**Coordinates:** 1 unit = 1 m, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships at half LOA. Ship spans Y = -90.0 (transom top) to +90.0 (stem head). Bearings in degrees from the bow, positive to starboard. Plan rings give the starboard half (X >= 0), mirror for port.

**References** (`docs/reference/renhai/`): ref1 schematic (which mounts exist); ref2, ref3 real photos, port bow; ref4 real photo, starboard broadside (profile, heights, all Y positions); ref5 real photo from above (plan, widths, counts); ref6-ref12 third-party model.

**Tags:** [P] published (LOA and displacement as printed in ref1; beam and draft from the brief and common public figures, not re-checked). [E] estimated from the photos. Everything in the station, block and socket tables is [E] unless tagged.

**How heights and positions were scaled**
- ref4: LOA 180 m [P] spans 1341 px (transom top to stem head) = 7.45 px/m. All Y positions come from ref4.
- ref4 view elevation 17.8 deg, from the flight deck (18.5 m wide) showing 41 px deep. Vertical scale 7.45 x cos = 7.09 px/m. Centreline items corrected for the 2.28 px/m sideways shift. Cross-check: the gun shield measures 4.1 m high in ref4 against 3.68 m in `hpj38_design_spec.md`, so heights may run up to 10 % high.
- ref5 is not a true plan: the camera is aft and to port (tall parts lean toward the bow and starboard, about 0.5 m per metre of height). It was used for widths at one deck level, counts and order, never for Y.
- Expect +/-5 % on lengths, +/-10 % on heights and widths.

**Reference conflicts (photos win)**
| # | Third-party model / schematic | Photos | Build |
|---|---|---|---|
| 1 | ref10: forward VLS modules 4 across; ref8: aft VLS 3 across | ref5, ref3: both fields 8 lids across; modules 4 lids across x 2 fore-aft; forward 4 module rows, aft 3 | photos |
| 2 | ref9: three stacked panels on the mast front | ref2: two flush panels per face, in the upper half | photos |
| 3 | ref9: chunky wedge boxes round the bridge roof | ref5: long slim housings on the diagonal edges | photos |
| 4 | ref6, ref8: flight deck nets as upright mesh fences | ref4, ref5: low edge strip, nets lowered | photos |
| 5 | ref10: big capstan drums and many boxes on the foredeck | ref3, ref5: almost clean foredeck, small low fittings | photos |
| 6 | ref6, ref8: bluish hull, crimson underbody, deep recessed side panels | ref2, ref4: neutral light grey, maroon boot-top, faint flush panel outlines | photos |
| 7 | ref6, ref7: plain flat hangar door panels | not visible in any photo | slatted roll-up curtain (owner's ask) |
| 8 | ref1: no hull knuckle drawn; gun labelled H/PJ-45A | ref2, ref3, ref4: knuckle and diagonal crease clear | photos; gun socket kind `hpj38` (owner) |
| 9 | ref10-12: angular gun with exposed cradle and rungs | ref2, ref3: smooth faceted shield | not modelled here; note for the `hpj38` module |
| 10 | brief: forecastle breakwater | ref3, ref5: no raised breakwater; the yellow V aft of the gun is paint | no breakwater; paint the V (open question 3) |

## 1. Principal dimensions

| Item | Value | Tag |
|---|---|---|
| Length overall | 180.0 m | [P] |
| Length on waterline | 166.1 m (Y -88.6 to +77.5) | [E] |
| Beam, maximum (at the knuckle) | 20.4 m | [E], published ~20 [P] |
| Beam at waterline | 19.6 m | [E] |
| Draft, keel / sonar bulb | 5.9 / 6.6 m | [E] / [P] |
| Displacement (reference only) | ~13,000 t | [P] |
| Freeboard: flight deck / main deck amidships / stem head | 4.8 / 6.6 / 8.6 m | [E] |
| Flush side wall top (forward slab) | Z = 13.0 | [E] |
| Bridge roof deck | Z = 18.4 | [E] |
| Mast pyramid top / masthead radar | Z = 27.5 / 34.0 | [E] |

## 2. Hull

### 2.1 Station table (half-breadths per side, m)

One knuckle runs the full length. Below it the side flares out; above it the plating leans inboard. Wall plane aft of Y = +18.3: `X = knuckle half-breadth - (Z - 2.2) x 0.158` (9 deg). "Deck edge" is the open deck edge, or the wall at deck level where the wall carries on up.

| Stn | Y | Half-br. WL | Half-br. knuckle | Knuckle Z | Half-br. deck edge | Deck Z | Keel Z | Notes |
|---|---|---|---|---|---|---|---|---|
| 0 | -90.0 | - | - | - | 9.00 | 4.8 | - | transom top edge |
| 1 | -88.6 | 8.60 | 9.45 | 2.2 | 9.02 | 4.8 | -0.5 | transom at waterline (knuckle on the transom at Y -89.2) |
| 2 | -84.0 | 8.75 | 9.55 | 2.2 | 9.14 | 4.8 | -0.9 | rudders |
| 3 | -78.0 | 8.90 | 9.68 | 2.2 | 9.27 | 4.8 | -1.5 | propellers; helo spot above |
| 4 | -70.0 | 9.15 | 9.80 | 2.2 | 9.39 | 4.8 | -2.5 | flight deck |
| 5 | -63.7 | 9.30 | 9.90 | 2.2 | 9.49 | 4.8 | -3.2 | hangar face; wall above to Z 10.6 |
| 6 | -52.0 | 9.58 | 10.08 | 2.2 | 9.38 | 6.6 | -4.4 | wall above to 10.6 |
| 7 | -39.8 | 9.72 | 10.17 | 2.2 | 9.47 | 6.6 | -5.3 | front of aft block; open side deck forward of here |
| 8 | -30.0 | 9.80 | 10.20 | 2.2 | 9.50 | 6.6 | -5.7 | aft VLS deck |
| 9 | -15.0 | 9.81 | 10.20 | 2.2 | 9.50 | 6.6 | -5.9 | open side deck |
| 10 | 0.0 | 9.81 | 10.20 | 2.2 | 9.50 | 6.6 | -5.9 | maximum section; wall above to 13.0 |
| 11 | 10.0 | 9.81 | 10.20 | 2.2 | 9.50 | 6.65 | -5.9 | under the mast |
| 12 | 18.3 | 9.81 | 10.20 | 2.2 | 9.47 | 6.8 | -5.9 | crease foot; knuckle starts to rise and close in |
| 13 | 22.2 | 9.20 | 9.69 | 2.51 | 9.46 | 6.9 | -5.9 | crease head = superstructure front corner; open deck forward |
| 14 | 30.0 | 8.60 | 9.44 | 3.12 | 9.24 | 7.0 | -5.9 | CIWS house |
| 15 | 40.0 | 7.26 | 9.00 | 3.91 | 8.82 | 7.3 | -5.9 | forward VLS |
| 16 | 50.0 | 5.45 | 8.39 | 4.70 | 8.24 | 7.6 | -5.9 | forward VLS |
| 17 | 60.0 | 2.94 | 7.55 | 5.49 | 7.42 | 7.9 | -5.8 | gun (Y 59.5) |
| 18 | 70.0 | 0.78 | 6.05 | 6.28 | 5.95 | 8.2 | -5.2 | hull number; bulb neck below |
| 19 | 77.5 | 0.00 | 4.45 | 6.87 | 4.37 | 8.39 | 0.0 | stem at waterline |
| 20 | 80.0 | - | 3.85 | 7.07 | 3.78 | 8.45 | stem 1.72 | overhang |
| 21 | 85.0 | - | 2.30 | 7.46 | 2.24 | 8.53 | stem 5.16 | overhang |
| 22 | 88.0 | - | 1.15 | 7.70 | 1.10 | 8.58 | stem 7.22 | knuckle meets the stem at Y 88.7 |
| 23 | 90.0 | - | - | - | 0.25 | 8.6 | - | stem head, 0.25 m radius nose |

Loft: at least 28 points per half-section, spline between stations, no visible facets at 30 m. Sections: deep V forward, U amidships with a 1.5 m bilge radius, flat and wide aft.

### 2.2 Shape notes
| Feature | Specification | Source |
|---|---|---|
| Knuckle | One hard edge, the full length. Level at Z 2.2 from the transom to Y 18.3, then a straight rise of 0.079 m per m to Z 7.7 at the stem. The three bow mooring ports sit just under it. | ref2, ref3, ref4 |
| Flare (below the knuckle) | Chord angle from vertical: 10 deg amidships, 15 at Y 30, 24 at Y 40, 32 at Y 50, 40 from Y 60 forward; slightly concave forward of Y 45. Aft: 10 deg, growing to 20 at the transom. | ref2, ref6 |
| Above the knuckle, aft of the crease | Flat plane leaning inboard 9 deg, carried up without a break into the superstructure wall (section 3.1). No edge at deck level. | ref2, ref4 |
| Above the knuckle, forward of the crease | Bow strake, leaning inboard 3 deg, up to the open deck edge. | ref2, ref3 |
| Crease | Hard diagonal edge where the two planes meet: from the knuckle at (Y 18.3, Z 2.2) up and forward to the deck edge at (Y 22.2, Z 6.9). Reads as a slanted line at the front corner of the superstructure. | ref2 |
| Sheer | Main deck level at 6.6 from Y -39.8 to +10, rising 2.0 m to the stem in a gentle concave curve. Flight deck 1.8 m lower (4.8), level. | ref4 |
| Stem | Straight, raked 55.5 deg from vertical: stem head (Y 90.0, Z 8.6) to the waterline at Y 77.5 (12.5 m overhang), 0.25 m nose radius. Reads as a long clipper-like overhang in profile. | ref2, ref3, ref4 |
| Sonar bulb | Teardrop, Y 68 to 83.5, centre Z -4.0, 4.2 wide x 5.0 deep, lowest point Z -6.6, concave neck into the forefoot. Its nose stays 6.5 m short of the stem head. | ref1 only |
| Anchors | Stem anchor on the centreline in a pocket at Z 2.6 (Y 81); one port bower anchor in a rounded recessed pocket (2.2 x 1.8 m, 0.5 deep, dark) at Y 76, Z 3.4, just below the knuckle. None seen to starboard. Chain runs on the foredeck centreline, Y 80 to 87, to a stem hawse. | ref2, ref3, ref4, ref5 |
| Bow mooring ports (each side) | Three round ports 0.5 m at Y 54.3, 66.5, 78.1, 0.4 m below the knuckle, each with a 0.6 x 0.35 rectangular port 0.9 m above it in the strake. Dark recesses with a rim. | ref2, ref3, ref4 |
| Stern mooring ports | Each side: rectangular over round at Y -87.7 (Z 3.6 and 2.9), one round at Y -78.6 (Z 2.9). Transom: two sets (rectangular 0.9 x 0.5 over round 0.6) at X = +/-5.2, Z 3.4 and 2.6. | ref4; transom from ref6 only |
| Transom | Flat, wide, raked 16 deg with the top aft (Y -90.0 at the deck, -88.6 at the waterline). Six-sided: half-width 8.6 at the waterline, out to 9.45 at the knuckle (Z 2.2), in to 9.0 at the deck. The knuckle edge wraps round the corner. 0.5 m immersed. | ref4, ref6 |
| Underwater body | Keel flat at -5.9 from Y -20 to +60, rising aft to -0.5 at the transom. Centreline skeg Y -66 to -30, 0.6 m thick, to Z -5.6 at its heel. | ref1, ref6 |
| Shafts, propellers, rudders | Two shafts leaving the hull at Y -58, each with one A-bracket at Y -74. Two 5-bladed propellers, 5.0 m diameter, bronze, at Y -78, X = +/-4.6, hub Z -3.6. Two spade rudders, 3.6 chord x 4.6 deep, at Y -83.5, X = +/-4.6. | ref1, ref6 |
| Fins and bilge keels | Two pairs of fins (3.0 span x 1.8 chord, 35 deg below horizontal) at Y 18 and Y -28; bilge keels 0.5 m deep, Y -22 to +12. | ref1, ref8 |
| Boot-top | Maroon band Z -0.3 to +0.6, level, the full length; antifouling red below. No black band. | ref2, ref4 |
| Hull number areas | Runtime decal. Keep clear and flat-shaded: both bows Y 68.5 to 80, Z 1.2 to 5.6 (below the knuckle). | ref2, ref3, ref4 |
| Breakwater | None in the photos. Yellow V on the deck aft of the gun instead (section 8). | ref3, ref5 |
| Closed hull | One watertight mesh with a closed bottom. No deck, pit, bay or hangar face below Z 4.6. | - |

## 3. Superstructure

Flat panels, sharp corners, no raised frames. Lean is from vertical, inboard. Extents are at the base; a leaning face moves in by tan(lean) x height.

### 3.1 The flush side
| Stretch | Y | Wall top Z | What the side looks like |
|---|---|---|---|
| Foredeck | 22.2 to 90 | deck edge | open deck, rails |
| Forward slab | -6.8 to 22.2 | 13.0 | one flat plane from the knuckle to Z 13.0 (10.8 m high, 9 deg); half-breadth 8.49 at the top |
| Slab aft end | -11.0 to -6.8 | 13.0 falling to 6.6 | straight raked edge: top corner at Y -6.8, deck corner at Y -11.0 |
| Open side deck | -39.8 to -11.0 | 6.6 | main deck edge, rails; the central deckhouse stands inboard |
| Aft block | -63.7 to -39.8 | 10.6 | flat plane from the knuckle to the hangar roof (8.4 m high, 9 deg); half-breadth 8.57 to 8.84 at the top; front edge raked 10 deg |
| Flight deck | -90 to -63.7 | 4.8 | open deck, nets |

### 3.2 Blocks
| Block (node) | Z base to top | Plan ring at the base (X, Y), starboard half | Top ring / lean | Notes |
|---|---|---|---|---|
| `CIWS_House` | 7.0 to 9.6 | (0, 37.0) (4.2, 37.0) (4.2, 28.1) | roof (0, 36.3) (3.5, 36.3) (3.5, 28.1); 15 deg | aft end trimmed into the front and diagonal faces of `Super_Fwd`; door on the port side; rail round the roof |
| `Super_Fwd` | deck (6.9) to 13.0 | (0, 28.1) (3.6, 28.1) (9.46, 22.2), then the hull wall aft to Y 7.5 | at 13.0: (0, 27.25) (2.93, 27.25) (8.49, 21.7), wall | front face leans back 8 deg; diagonal faces lean 10 deg, normal at bearing +/-45; sides are the 9 deg hull wall |
| `Bridge_Block` | 13.0 to 18.4 | (0, 27.25) (2.93, 27.25) (6.9, 23.28) (6.9, 12.8) (3.2, 9.0) (3.2, 8.4) (0, 8.4) | at 18.4: (0, 26.5) (2.36, 26.5) (6.33, 22.53) (6.33, 13.0) (3.3, 9.6) (3.3, 8.4) | front and diagonal faces are the same planes as `Super_Fwd` (no break); sides set in 1.6 m from the slab and lean 6 deg |
| `Bridge_Walk_P/S` | deck at 11.8 | between X 6.9 and the slab wall, Y 12.8 to 22.5 | - | side walkway; the slab top (13.0) is its 1.2 m bulwark |
| `Array_Aft_P/S` | 13.0 to 19.6 | face from (7.0, 12.8) to (3.2, 9.0); wedge block behind it into the mast foot | face leans 12 deg, normal at bearing +/-135; flat top | stands 1.2 m above the bridge roof as a shoulder each side of the mast |
| `Mast` | 18.4 to 27.5 | (0, 16.2) (3.3, 16.2) (3.3, 8.4) (0, 8.4); aft face carried down to Z 16.5 | top (0, 14.4) (1.6, 14.4) (1.6, 9.7) (0, 9.7) | four-sided pyramid: front leans 11.2 deg, aft 8.1, sides 10.6; sharp edges |
| `Mast_Top` | 27.5 to 28.0 | cap (2.0, 14.8) (2.0, 9.3) | - | platform with a rail; two yardarms to X = +/-5.0 at Z 27.3 (0.35 m deep box section) each with two 0.5 m antenna pods |
| `Mast_Cone` | 28.0 to 30.4 | circle, 2.0 m diameter at (0, 12.0) | 1.2 m diameter | smooth tapered cylinder, lighter grey, 32 segments |
| `Mast_Pole` | 30.4 to 33.4 | 0.6 m diameter | - | two ring antennas (1.3 m diameter x 0.5 high) at Z 31.2 and 32.3; `NavRadar_Top` on the head; gaff aft for the ensign |
| `Gallery_P/S` | deck at 11.8 | between the wall and `Mid_A`, Y -6.8 to 7.5 | - | open-topped; wall is a 0.3 m bulwark 1.2 m high; 8 white life raft canisters per side |
| `Mid_A` (intake house) | 11.8 to 16.5 | (4.5, 8.4) (4.5, -2.0) | half-width 4.1 at the roof | runs into the mast aft face; two rounded removal plates 3.2 x 2.6 on the roof; louvre strip on each side |
| `Stack_Fwd` | 11.8 to 17.8 | (4.5, -2.0) (4.5, -6.8) | half-width 4.1 at the rim | exhaust well, section 3.3; side: one row of 3 louvre panels at Z 14.0 to 15.2 |
| `Mid_B` | 6.6 to 15.7 | (5.0, -6.8) (5.0, -15.0) | half-width 4.2; 5 deg | two domes 1.3 m, folded stores crane with a yellow slew ring (radius 1.7) at (0, -10.5) |
| `Stack_Aft` | 6.6 to 17.8 | (5.0, -15.0) (5.0, -19.8) | half-width 4.1 at the rim | exhaust well; side: 2 rows x 3 louvre panels (1.0 x 1.1) at Z 12.0 to 14.6 |
| `Mid_Slope` | 10.2 to 15.7 | from Y -19.8 at Z 15.7 down to Y -22.6 at Z 10.2 | 27 deg from vertical | aft face of the stack block: 2 rows x 6 louvre panels (1.0 x 1.1) |
| `Mid_Aft` | 6.6 to 10.2 | (5.9, -22.6) (5.9, -29.0) | half-width 5.6; 5 deg | low block; 6 windows on the aft face, 4 each side (0.8 x 0.8, dark glass); two roof plates |
| `Fairing_Mid_P/S` | 6.6 to 13.0 | wall from (8.49, -6.8) inboard at 45 deg to (5.0, -10.3) | 0.4 m thick | closes the gallery; outer edge is the raked slab end |
| `Deckhouse_Aft` | deck to 10.6 | (0, -63.7) (9.49, -63.7), hull wall, (9.47, -39.8) (0, -39.8) | at 10.6: (8.63, -63.1) (8.84, -40.5) | hangar face leans forward 6 deg; front face leans aft 10 deg; roof is one flat deck with a rail |
| `Aft_House` | 10.6 to 12.4 | (0, -40.4) (4.4, -40.4) (4.4, -52.0) (0, -52.0) | 8 deg | open-topped well in the roof, 3.6 x 5.0 x 1.2 deep, Y -51.2 to -46.2, dark, with a tube frame over it |
| `Aft_House_Upper` | 12.4 to 14.6 | (0, -40.6) (3.4, -40.6) (3.4, -46.0) (0, -46.0) | 8 deg | `Dome_Aft`: 2.2 m sphere on a 0.4 m collar, centre (0, -42.0, 15.9) |

### 3.3 Exhaust wells (ref5, ref8)
| Item | Value |
|---|---|
| Well opening | 7.0 (X) x 4.0 (Y), rim 0.25 thick, floor 1.5 below the rim |
| Uptakes | two per well, 2.6 m diameter tubes, 0.15 wall, mouths 0.3 below the rim, at X = +/-1.75; Y -4.4 (forward), -17.4 (aft) |
| Grilles | dark bar grating inside each uptake 0.6 below its mouth (normal map on a disc); well floor dark |
| Finish | stack casing top 0.6 m, rim, well and uptakes matt black; soot fading down the casing |
| Emitters | `Exhaust_Fwd_P/S`, `Exhaust_Aft_P/S` at the uptake mouths, Z 17.5, +Z up |

### 3.4 Windows and wall details
- **Bridge:** one band, Z 16.6 to 17.8, on the front (7 panes), each diagonal (5) and each side back to Y 19 (3). Panes 1.0 wide, 0.15 mullions, leaning with the wall. Flat brow 0.4 m deep above the band. Opaque dark reflective glass, no interior.
- **Bridge roof (Z 18.4):** 1.0 m bulwark; four slim flush-faced housings 4.5 x 0.9 x 1.1 on the diagonal edges (two forward, two aft); 6 white domes 1.0 to 1.5 m; two optical directors on pedestals; `NavRadar_Fwd` at (0, 24.0).
- **Normal-map outlines only (both sides):** panel 5.0 x 2.5 at Y 12 to 17, Z 8.5 to 11.0; panel 8.7 x 2.0 at Y -52 to -43.3, Z 6.0 to 8.0; personnel doors with rounded corners at Y 20, -42 and -60.

## 4. Flush arrays and apertures

All are flat panels **in the wall plane, 0.03 m proud, 0.02 m bevel, no frame, no bolts, square corners**. Colour within 5 % of the wall (slightly warmer and smoother), so they read as a clean square patch, not as a part.

| Node | Wall | Centre (X, Y, Z) | Size | Normal bearing | Tilt back |
|---|---|---|---|---|---|
| `Array_S_FwdS` | `Super_Fwd` / `Bridge_Block` starboard diagonal face | (4.95, 25.40, 12.4) | 4.6 x 4.6 | 45 | 10 |
| `Array_S_FwdP` | port diagonal face | (-4.95, 25.40, 12.4) | 4.6 x 4.6 | 315 | 10 |
| `Array_S_AftS` | `Array_Aft_S` face | (4.62, 11.38, 16.2) | 4.6 x 4.6 | 135 | 12 |
| `Array_S_AftP` | `Array_Aft_P` face | (-4.62, 11.38, 16.2) | 4.6 x 4.6 | 225 | 12 |
| `Array_X_Fwd` | `Mast` front | (0, 15.15, 23.7) | 2.0 x 2.0 | 0 | 11.2 |
| `Array_X_Aft` | `Mast` aft | (0, 9.16, 23.7) | 2.0 x 2.0 | 180 | 8.1 |
| `Array_X_S` / `_P` | `Mast` sides | (+/-2.31, 12.15, 23.7) | 2.0 x 2.0 | 90 / 270 | 10.6 |
| `Aperture_Up_Fwd` / `_Aft` | `Mast` front / aft | (0, 14.68, 26.1) / (0, 9.50, 26.1) | 1.3 wide x 1.5 high | 0 / 180 | as wall |
| `Aperture_Up_S` / `_P` | `Mast` sides | (+/-1.86, 12.05, 26.1) | 1.3 x 1.5 | 90 / 270 | as wall |
| `Panel_Front` | `Super_Fwd` front face | (0, 27.5, 11.5) | 3.0 x 3.0 | 0 | 8 |

The large arrays' bottom edges sit 3.2 m above the deck (forward pair) and 0.9 m above the slab top (aft pair). Blank wall round every array: at least 0.4 m.

## 5. VLS

The Type 054B lid design (`type054b_design_spec.md` 4.2): lid with raised frame, two hinge lugs, actuator strut fairing, 0.8 m square pit 1.0 m deep with a dark canister cap, fixed grating on the vent strip. **Each 8-cell module is the 054B module turned 90 deg** (ref5, ref3): 4 lids across, 2 fore-aft, the vent strip between its two rows, lugs on the outer athwartship edges. So the hinge axis is athwartship here.

| Item | Value |
|---|---|
| Lid | 0.85 (X) x 0.95 (Y) x 0.08 |
| Columns, lid centres X | -3.95, -2.85, -1.75, -0.65, +0.65, +1.75, +2.85, +3.95 |
| Module | 4 columns x 2 rows; vent strip 0.75 between the rows; module pitch 3.0 fore-aft |
| Rows in a module | lid centres at module centre +/-0.85 |
| Hinge | along X on the lid edge away from its vent strip; forward row swings forward, aft row swings aft; 90 deg |
| Hinge node | `VLS_F_Cover_NN` / `VLS_A_Cover_NN` (empty, local X along the hinge, custom property `open_deg` = 90), parent of the lid mesh |
| Numbering | row by row from the forward port corner: 01 = row 1, X -3.95; 08 = row 1, X +3.95 |

| Field | Cells | Modules | Module centres Y | Lid row centres Y (row 1 forward) | Plinth (X, Y, top Z) |
|---|---|---|---|---|---|
| `VLS_F` | 64 [P] | 2 across x 4 | 51.5, 48.5, 45.5, 42.5 | 52.35, 50.65, 49.35, 47.65, 46.35, 44.65, 43.35, 41.65 | +/-4.9, 40.6 to 53.4, 7.95 (0.25 high forward, 0.65 aft) |
| `VLS_A` | 48 [P] | 2 across x 3 | -31.4, -34.4, -37.4 | -30.55, -32.25, -33.55, -35.25, -36.55, -38.25 | +/-4.9, -39.2 to -29.6, 6.95 (0.35 high) |

Hinge lines Y: forward field 52.825, 50.175, 49.825, 47.175, 46.825, 44.175, 43.825, 41.175; aft field -30.075, -32.725, -33.075, -35.725, -36.075, -38.725. Open lids of neighbouring modules stand back to back 0.35 m apart. Plinths have a bevelled coaming 0.45 wide. Names: `VLS_F_Lid_01..64`, `VLS_F_Cell_01..64`, `VLS_A_Lid_01..48`, `VLS_A_Cell_01..48`; cell empties at the lid centres on the plinth top, +Z up.

## 6. Mount sockets (no weapon geometry)

Each is an empty `Socket_<Name>` with custom property `mount = <kind>`, turned to its stowed heading. Position is the base centre on the surface it stands on. Seven mounts in all: no others appear in ref1 or ref5.

| Socket | Kind | Position (X, Y, Z) | Stowed heading | Stands on | Clear swing radius |
|---|---|---|---|---|---|
| `Socket_Gun` | `hpj38` | (0, 59.5, 7.95) | 0 | `Gun_Seat`: level round pad 4.6 m diameter, top 7.95 (deck slopes 0.07 under it) | 6.2 at deck level (VLS plinth); unlimited above Z 9.0 over bearings 210 to 150; rail 7.4 away |
| `Socket_CIWS_Fwd` | `type1130` | (0, 33.0, 9.6) | 0 | `CIWS_House` roof, 7.0 x 8.2 | 3.0 (roof rail at 3.3; bridge face 5.3 aft) |
| `Socket_HHQ10` | `hhq10` | (0, -58.7, 10.65) | 180 | `HHQ10_Seat`: doubler plate 2.4 m diameter x 0.05 on the hangar roof | 4.2 (roof aft rail 4.4; `Aft_House` 6.7 forward) |
| `Socket_Decoy_1` | `type726` | (-6.8, -44.3, 10.65) | 270 | `Decoy_Seat_1..4`: plate 1.6 m diameter x 0.05 on the hangar roof | 1.6 (side rail 1.9; `Aft_House` wall 2.4) |
| `Socket_Decoy_2` | `type726` | (+6.8, -44.3, 10.65) | 90 | as above | 1.6 |
| `Socket_Decoy_3` | `type726` | (-6.8, -49.4, 10.65) | 270 | as above | 1.6 |
| `Socket_Decoy_4` | `type726` | (+6.8, -49.4, 10.65) | 90 | as above | 1.6 |

Deck rings (paint, section 8) mark each one: gun 8.0 m radius clipped at the deck edges, CIWS 2.9, HHQ-10 2.4, decoys 1.5.

## 7. Hangars and boat bays

### 7.1 Hangars (two, side by side, in `Deckhouse_Aft`)
| Item | Port / starboard | Value |
|---|---|---|
| Door opening | X = -/+1.8 to -/+7.2 | 5.4 wide x 4.5 high; sill coaming 0.1 at Z 4.8 to 4.9; lintel Z 9.4; in the 6 deg hangar face |
| Centre pier | X = -1.8 to +1.8 | 3.6 wide; `FlyCo_Window` 1.2 x 0.9 at Z 8.6, dark glass, 0.1 m frame (ref6, ref7 only) |
| Reveal | - | curtain set 0.30 m in from the outer face, parallel to it |
| Curtain `Hangar_Door_P_Roll` / `_S_Roll` | origin on the top edge at the lintel, local up along the 6 deg face | 5.5 wide x 4.5 high x 0.06; 45 slats of 0.10 m (curved face, normal map) plus a 0.15 m bottom bar with a black rubber seal |
| Guide rails `Hangar_Rail_*` | both jambs | channel 0.15 wide x 0.12 deep, full height, darker steel |
| Roll drum `Hangar_Drum_P/S` | inside, above the lintel | drum 0.7 m diameter x 5.6 long in a housing 0.9 x 0.9, Z 9.4 to 10.3. No exterior box. |
| Interior `Hangar_Interior_P/S` | X = -/+1.3 to -/+7.5, Y -63.4 to -45.0 | 6.2 wide x 18.4 deep; floor 4.8; ceiling 10.3 (5.5 clear) |
| Floor | - | dark non-skid, yellow centre guide line, tie-down cups (normal map), handling track on the door centreline |
| Walls | - | off-white, frames every 1.2 m, a pipe run at 3 m, a red fire station box, a grey locker bank on the end wall |
| Ceiling | - | beams 0.35 deep every 2.4 m; 2 rows x 4 strip lights 1.2 x 0.15 (`M_HangarLight`, emissive warm white) |
| Empties | - | `Hangar_Spot_P_1` (-4.4, -54.0, 4.8), `Hangar_Spot_S_1` (+4.4, -54.0, 4.8), heading 0 |

Control: 0 closed, 1 open. The rig shrinks an `X_Roll` node toward its top edge (`ModelRig.cs`), so the bottom bar rises to the lintel and the last 4 % sits behind the lintel face, in front of the drum. Interior meshes are hidden beyond 450 m and when the door value is 0.

### 7.2 Boat bays (ref1: covered bays; one each side)
| Item | Value |
|---|---|
| Opening | Y -1.5 to +7.5 (9.0 wide), Z 7.4 to 10.6 (3.2 high), in the forward slab |
| Door `BoatBay_Door_P_Roll` / `_S_Roll` | roll-up curtain in the wall plane (9 deg), 0.05 m in from the wall face so it reads flush; 32 slats of 0.10 m; origin on the top edge |
| Bay `BoatBay_Interior_P/S` | 9.4 long x 3.6 deep x 3.4 high, floor 7.3; off-white walls, dark floor, two cradles, overhead launch beam with a hoist, one strip light |
| Boat `RHIB_P`, `RHIB_S` | 8.5 m rigid inflatable: dark grey tubes, grey hull, console, outboard; on the cradles, bow forward |
| Closed look | a faint rectangular outline on the slab (ref2, ref4), same grey as the wall |

## 8. Decks, markings and fittings

| Item | Specification | Source |
|---|---|---|
| Flight deck | Y -90 to -63.7, Z 4.8, dark non-skid | ref4, ref5 |
| Markings (white) | edge line 0.25 wide, 0.6 in from both sides and the stern; centreline 0.3 wide from the hangar to the circle; circle 4.2 m radius (line 0.35) with an inner circle 1.8 m radius, centre (0, -78.0); athwartship bars at Y -71.2 (X +/-8.2) and Y -72.4 (X +/-5.1), short bars at Y -73.6 (X +/-5.4 to +/-8.0); three small stepped marks each side on Y -78.0 (X +/-5.5 to +/-8.0); bar 3.6 wide at Y -83.4; letter H 1.2 m at (-7.3, -86.5); two pairs of thin curved track lines from the door centres (X +/-4.5) to the circle | ref5, ref4 |
| Deck number | runtime decal. Keep X +/-4.5, Y -88.3 to -84.0 clear of marks, fittings and seams | ref5 |
| Deck plate | flush plate 0.9 x 4.5 on the centreline, Y -70 to -65.5 (normal map) | ref5 |
| `Spot_1` | (0, -78.0, 4.8), heading 0 | ref5 |
| Flight deck nets | lowered: frames 1.2 m wide, level, outboard of both sides and the stern, with mesh (alpha texture) | ref4, ref5 |
| Mount rings (orange-yellow, 0.15 wide) | at the seven sockets (section 6); a V on the foredeck from (+/-3.4, 54.6) to the point (0, 56.4) with 1 m flats; slew ring on `Mid_B`; two quarter arcs on the `Mid_Aft` roof corners and two on the `Aft_House` rear | ref5 |
| Rails | three-bar stanchion rail 1.1 m: foredeck edge to Y 22.2, open side decks, aft VLS deck, hangar roof, `CIWS_House` roof, mast top. Left open at the gun ring and decoy rings | ref2-ref5 |
| Foredeck | jackstaff 5 m at Y 88.5; chain and two low capstans (0.8 m) at Y 79, X +/-1.6; four pairs of bollards and closed chocks along the edge; three low hatches. Otherwise clean | ref3, ref5 |
| Side decks | bollard pairs at Y -17 and -26, a white rescue float rack, hose reels on the deckhouse wall | ref5 |
| Life rafts | 8 canisters per side in the galleries (0.7 m diameter x 1.3), 4 more at the foot of the bridge front | ref3, ref5 |
| Whips | 10 m: pair on `Aft_House_Upper` (X +/-2.6, Y -44.5), pair on `Mid_Aft` (X +/-5.0, Y -27); 7 m: pair on `Mid_B` (Y -12), pair on `Mid_A` (Y 3), pair at the bridge wings (Y 21). 0.06 m at the base, tapered | ref2, ref4 |
| Flag | ensign on the mast gaff (Z 33); ensign staff 4 m at the flight deck stern, port of centre, with a stay (ref6) | ref2, ref4 |
| Lifebuoys | orange rings on the walk and side deck walls, 3 each side | ref2 |
| `Crane_Mid` | folded knuckle-boom stores crane, 0.5 m pedestal, jib 4 m lying aft, on `Mid_B` | ref5 |

## 9. Materials and textures

| Material | Albedo (sRGB) | Roughness / metal | Detail in normal and roughness |
|---|---|---|---|
| `M_Hull` paint, sides and walls | 176, 182, 187 (#B0B6BB); neutral light grey, a touch cool | 0.50 / 0.05 | plate seams every 2.4 m, faint frame print-through, door and panel outlines, light rain streaks under ports and deck edges |
| `M_Array` flush panels | 182, 186, 188 | 0.38 / 0.0 | smooth, one fine border line |
| `M_Deck` non-skid | 94, 99, 103 (#5E6367) | 0.85 / 0.0 | coarse grit, panel joints, tie-downs, scuffs on walk routes |
| `M_VLS` | 74, 78, 82 (#4A4E52) | 0.60 / 0.2 | lid frames, bolt rows, vent grating |
| `M_BootTop` | 110, 43, 48 (#6E2B30) | 0.55 / 0.0 | waterline scum line at the top edge |
| `M_Antifoul` | 138, 53, 48 (#8A3530) | 0.70 / 0.0 | mottled, light growth streaks |
| `M_StackBlack` | 22, 23, 25 | 0.80 / 0.0 | soot, heat staining on the uptake lips |
| `M_Louvre` | 58, 62, 66 | 0.60 / 0.3 | horizontal blades, 12 per panel |
| `M_Glass` | 20, 26, 32 | 0.08 / 0.0 | opaque, reflective |
| `M_Dome` | 226, 228, 226 | 0.35 / 0.0 | one seam line |
| `M_Slat` (roll-up curtains) | 150, 156, 161 | 0.45 / 0.4 | curved slat profile every 0.10 m, guide wear at the edges |
| `M_Interior` | 205, 208, 204 | 0.60 / 0.0 | frames, pipes, stencils |
| `M_Bronze` propellers | 168, 132, 70 | 0.30 / 1.0 | - |
| Markings | white 235, 235, 230; ring yellow 217, 162, 30 | as deck | in the deck texture, slightly worn |

New, clean ship: light weathering only. Texel density at least 40 px/m on sides, 60 px/m on decks. AO baked with fittings in place. BC7, keep the `.import` files. No mirrored UVs under text.

## 10. Not a Burke

| Burke feature to avoid | Renhai instead |
|---|---|
| Octagonal SPY-1 arrays on raised, bolted frames | square arrays, 0.03 m proud, no frame, in the wall plane |
| Separate raked tripod or lattice mast with yards and platforms | one closed four-sided pyramid growing out of the bridge block, thin pole on top |
| Two separate raked funnels with caps and protruding uptake pipes | no funnels: two black-rimmed rectangular wells in one long deckhouse roof, uptakes below the rim |
| Hull with open deck edge amidships, bulwark break and a deck line that drops aft | side plating runs unbroken 10.8 m up into the wall; one low knuckle; long flat slabs |
| Vertical-sided bridge with a narrow window row and open bridge wings | sloped octagonal tower, windows wrapping front and diagonals under a brow, no projecting wings |
| Arrays only under the bridge, all four on one deckhouse front | two forward on the tower diagonals, two aft on raised shoulders beside the mast |
| Short forecastle, strongly curved sheer, vertical-ish stem | long foredeck (68 m), 12.5 m raked stem overhang, nearly flat sheer |
| Single-level fantail with VLS aft of the stacks at deck edge | sunken flight deck 1.8 m below the main deck, twin hangar doors, roof with one launcher and four decoy mounts |
| Dark haze grey | light neutral grey with dark decks and a maroon waterline |

**Must read at 300-600 m:** (1) the long light slab side with one slanted crease at its front; (2) the pyramid mast, twice the height of the bridge, with its pole; (3) large pale squares on the tower diagonals; (4) two black rectangles in the deckhouse roof; (5) the 8 x 8 and 8 x 6 lid grids, dark on dark-grey deck; (6) the long pointed foredeck with one gun and its yellow ring; (7) the white circle and bars on the flight deck with two door openings ahead of it.

## 11. Rig

### 11.1 Moving parts (every control 0-1)
| Node | Pivot (X, Y, Z) and axis | Travel | Group |
|---|---|---|---|
| `Hangar_Door_P_Roll`, `_S_Roll` | top edge centre (-/+4.5, -62.9, 9.4), local up along the 6 deg face | 0 closed, 1 rolled up (shrinks to 4 %) | `Hangar_Door_P`, `Hangar_Door_S` |
| `BoatBay_Door_P_Roll`, `_S_Roll` | top edge centre (-/+8.82, 3.0, 10.6), local up along the 9 deg wall | 0 closed, 1 rolled up | `BoatBay_Door_P`, `BoatBay_Door_S` |
| `VLS_F_Cover_01..64` | hinge lines in section 5, Z 7.95, about local X | 0 to 90 deg | `VLS_F` |
| `VLS_A_Cover_01..48` | hinge lines in section 5, Z 6.95 | 0 to 90 deg | `VLS_A` |
| `NavRadar_Top_Rot` under `NavRadar_Top` | (0, 12.0, 33.6), about +Z; bar 2.4 x 0.25 x 0.3 on a gearbox | continuous, 0-1 = 360 deg | - |
| `NavRadar_Fwd_Rot` under `NavRadar_Fwd` | (0, 24.0, 20.4), about +Z; bar 1.8 m on a 2.0 m pedestal | continuous | - |
| `Rudder_P`, `Rudder_S` | stock axis (-/+4.6, -83.5), about +Z | 0-1 = -35 to +35 deg | - |
| `Prop_P`, `Prop_S` | shaft axis at (-/+4.6, -78.0, -3.6) | continuous | - |

Lid numbering and hinge direction per section 5. The seven sockets carry their own train and elevation nodes once the modules are fitted.

### 11.2 Attach points
| Empty | Count | Position | Use |
|---|---|---|---|
| `Socket_Gun`, `Socket_CIWS_Fwd`, `Socket_HHQ10`, `Socket_Decoy_1..4` | 7 | section 6 | mount modules |
| `VLS_F_Cell_01..64` | 64 | section 5, Z 7.95 | launch points |
| `VLS_A_Cell_01..48` | 48 | section 5, Z 6.95 | launch points |
| `Spot_1` | 1 | (0, -78.0, 4.8) | helicopter landing spot |
| `Hangar_Spot_P_1`, `Hangar_Spot_S_1` | 2 | (-/+4.4, -54.0, 4.8) | helicopter parking |
| `Exhaust_Fwd_P/S`, `Exhaust_Aft_P/S` | 4 | (-/+1.75, -4.4, 17.5), (-/+1.75, -17.4, 17.5) | smoke emitters |
| `BoatBay_Spot_P/S` | 2 | (-/+7.0, 3.0, 7.3) | boat launch point |

### 11.3 Sweep checks (measure)
- Curtains stay inside their rails and behind the lintel at every value; nothing shows through the hangar roof or the slab.
- With every lid at 1: back-to-back lids 0.35 m apart; no lid touches the coaming; forward field lid tops at Z 8.9, below the gun barrel line (Z 10.2).
- With every door at 1, no view reaches the inside of the hull or the back of a face.
- Each socket: fit the module preview and confirm the clear radius in section 6 at every 5 deg.
- `NavRadar_Top_Rot`: 1.2 m radius, clear of the gaff and ring antennas.

## 12. LOD and budgets

| LOD | Range | Triangles | Content |
|---|---|---|---|
| LOD0 | 0-450 m | 105k target, 120k maximum (sockets empty) | everything above |
| LOD1 | 450-1400 m | 28-34k | fine parts and interiors hidden, pits closed, curves reduced |
| LOD2 (`Renhai_Far`) | beyond 1400 m | about 8k | hull with knuckle and crease, slabs, tower, mast and pole, stack block with black wells, aft block, lid fields as texture, domes |

**LOD0 allocation:** hull and underbody 16k; slabs, tower, bridge, array shoulders 12k; mast and masthead 6k; mid deckhouse, wells, louvres 10k; aft block and aft house 6k; hangars (doors, rails, drums, interiors) 9k; boat bays and boats 7k; VLS (112 lids, pits, plinths) 17k; flush panels and windows 3k; rails, nets, whips 9k; deck fittings, rafts, domes, crane 10k.

**Fine parts (`Fine_*`: hidden beyond 450 m, no sun shadow, out of reflections):** rails, nets, whips, bollards, chocks, capstans, life rafts, lifebuoys, hinge lugs and struts, door rails, yardarm pods, ring antennas, nav radars, crane, interiors, boats, propellers, rudders, fins, bilge keels. Arrays, windows, louvres, markings and lid grids stay, as texture at LOD2.

Shading: smooth with weighted normals; hard edges only at the knuckle, crease, deck edges, block corners and panel bevels. Round forms at least 24 segments (32 for domes and the mast cone).

## 13. Checks before hand-off

**Same-angle renders (base forms first, before fittings):**
| Render | Against | Check |
|---|---|---|
| Starboard broadside, 18 deg above the horizon, long lens | ref4 | profile, heights, Y of every block, stem rake, flight deck step |
| Port bow, low, about 35 deg off the bow | ref2 | crease, knuckle, flare, tower faces, array squares, mast taper |
| Port bow, high | ref3 | foredeck outline, VLS plinth, CIWS house, gallery and stack block |
| From above, camera aft and to port, about 25 deg off vertical | ref5 | deck outline, deckhouse plan, lid grids, rings, markings |
| Stern quarter | ref6 | transom shape and knuckle, hangar doors (0 and 1) |
| Hangar roof, close | ref7 | socket positions with module previews |
| RTS view at 300 m and 600 m | section 10 list | the seven identifiers |

**Geometry:** no interpenetrating double walls (blocks trimmed or sharing edges); panels 0.03 proud, markings in the texture, no coplanar faces; hull to deck, wall to deck, plinth to deck closed; closed lids and curtains show no slit over 0.01 m; nothing but hull, bulb, skeg, shafts, propellers, rudders, fins and bilge keels below Z 0; lowest non-hull face Z 4.6.

## 14. Open questions for the owner

1. **VLS hinge axis and lid size.** The brief says hinge axis fore-aft with vent strips between columns. ref5 and ref3 show the 054B module turned 90 deg (4 across, lugs on athwartship edges). The spec follows the photos. Keeping the 054B orientation would make each field wider than long (about 11.4 x 8.7 m forward) against 8.8 x 11.7 m in the photo.
2. **Real lid proportion.** In ref5 the lids look nearer 0.9 x 1.3 m (field 8.8 x 12 m). The 054B lid with its vent strip fills the same footprint; say if the lids should be stretched instead.
3. **Breakwater.** Asked for, but none is visible; only the yellow V is built.
4. **Flight deck height.** ref4 puts it 1.8 m below the main deck. If it should be one full deck lower (2.6 m), stations 0-5 and the hangar floor change.
5. **Beam.** 20.4 m used; the brief allows 20-23. ref5 supports 20-21.
6. **Boat bay.** Position, size and door type are from ref1 and faint outlines only; a roll-up curtain is assumed.
7. **Unidentified items with yellow arcs** on `Mid_B`, the `Mid_Aft` roof corners and the `Aft_House` rear: built as a folded crane and painted arcs, not as mounts.
8. **Starboard bower anchor:** not seen in ref4, so port only.
9. **Roll-up look.** The existing `_Roll` rig shrinks the curtain, which squeezes the slat pattern as it opens. A scrolling slat texture would need a small shader.
