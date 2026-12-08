# Type 056A Jiangdao II corvette (hull 617) design spec

Authority: `docs/reference/jiangdao/ref1..ref13.jpg` (renders of one commercial model, 2560x1440). Public
figures are used only for overall size. Tags: **[P]** published, **[E]** estimated from the refs.

## 0. Conventions, method, uncertainty

- Metres. +Y bow, +X starboard, +Z up. Z = 0 design waterline, Y = 0 midships. LOA 89.0 [P]: stem head
  Y = +44.5, transom Y = -44.5. Beam 11.1 [P] (at the knuckle). Draught 4.0 [P] (keel Z = -4.0).
- Headings are degrees clockwise from the bow, seen from above.
- **Which side each ref shows.** Port: ref2, ref8, ref10, ref11, ref12, ref13. Starboard: ref1, ref3, ref4,
  ref6, ref9. ref5 looks forward over the flight deck (image left = port). ref7 is from astern (image left = port).
- **How measured.** No ref is orthographic; all are perspective 3/4 views.
  - Lengthwise positions: fraction along the hull in ref6 (starboard quarter) and ref9 (starboard bow),
    averaged so that the two opposite perspectives roughly cancel, then times 89 m.
  - Widths and stern heights: ref7 transom, scaled by taking the knuckle width there as 10.2 m
    (about 68 px/m at full resolution). Cross-checked against the flight deck net height in ref1 (taken as 1.0 m).
  - Other heights: chained from known-size items (doors 1.9 m, rails 1.1 m) in ref1, ref10, ref11, ref12, ref13.
- **Uncertainty.** Y positions +/-1.5 m. Half-breadths +/-0.3 m. Heights +/-0.6 m (deck levels relative to
  each other +/-0.3 m). Small fittings +/-1 m. Fix proportions against same-angle renders before detailing.
- The painted draught marks on the transom (ref7) imply a scale about 25% larger than the beam does. I
  followed the beam. If the marks are right, every height above the waterline is about 20% too tall (see 9).

## 1. Hull

**Form.** Slab-sided, hard-knuckle "stealth" hull. One knuckle runs the full length. Below it the side
flares out from the waterline at about 13 degrees; above it the side leans in (tumblehome) at about 9 degrees,
and that same plane carries on up to the top of the superstructure side with no break. Sharp raked stem
(about 25 degrees from vertical above water), moderate bow flare, and a round bulbous bow (sonar bulb) that
ends just short of the stem head in plan. Forward, the knuckle is the forecastle deck edge, with a 1.0 m
solid bulwark above it from the stem back to the gun, then open rails. From Y = +27 to +23 the shell top
climbs a straight diagonal (about 2.6 m up) to the bridge deck level and stays at that height to Y = -8.5.
There it steps up 1.1 m (a 45 degree chamfer) to the aft deckhouse roof level and runs aft to Y = -22.5.
Aft of that, on each side, the shell continues as a thin fin that sweeps down in a concave quarter-ellipse
(3.5 m long, 3.1 m drop) to flight deck level. The flight deck runs to a flat, near-vertical transom that
is six-sided in end view (flare, knuckle, tumblehome). Transom immersed about 1 m. The hull bottom rises
aft from about Y = -10 into a flat run over the shafts.

**Station table** [E]. hb = half-breadth. "Shell top" is the top of the side plating (bulwark or
superstructure side); "deck" is the weather deck behind it. Loft straight lines between waterline, knuckle
and shell top; round the bilge below the waterline (radius about 1.5 m amidships).

| # | Y | hb at WL | hb at knuckle | Knuckle Z | hb at shell top | Shell top Z | Deck Z | Keel Z |
|---|---|---|---|---|---|---|---|---|
| 1 | -44.5 (transom) | 4.60 | 5.10 | 2.8 | 4.70 | 5.3 | 5.3 | -1.05 |
| 2 | -40 | 4.75 | 5.20 | 2.8 | 4.80 | 5.3 | 5.3 | -1.4 |
| 3 | -35 | 4.90 | 5.30 | 2.85 | 4.90 | 5.3 | 5.3 | -2.0 |
| 4 | -30 | 5.05 | 5.40 | 2.9 | 5.00 | 5.3 | 5.3 | -2.6 |
| 5 | -26 (fin foot) | 5.10 | 5.45 | 2.9 | 5.05 | 5.3 | 5.3 | -3.1 |
| 6 | -22.5 (bulkhead) | 5.15 | 5.50 | 2.9 | 4.63 | 8.4 | 5.3 aft / 8.4 fwd | -3.4 |
| 7 | -15 | 5.20 | 5.55 | 3.0 | 4.70 | 8.4 | 8.4 | -3.8 |
| 8 | -9 | 5.20 | 5.55 | 3.0 | 4.70 | 8.4 | 8.4 | -4.0 |
| 9 | -8 (after step) | 5.20 | 5.55 | 3.0 | 4.87 | 7.3 | 6.0 | -4.0 |
| 10 | 0 | 5.15 | 5.55 | 3.1 | 4.89 | 7.3 | 6.0 | -4.0 |
| 11 | +5 | 5.00 | 5.50 | 3.2 | 4.85 | 7.3 | 6.0 | -4.0 |
| 12 | +10 | 4.70 | 5.35 | 3.3 | 4.72 | 7.3 | 6.0 | -4.0 |
| 13 | +15 | 4.25 | 5.05 | 3.4 | 4.43 | 7.3 | 7.3 | -4.0 |
| 14 | +20 | 3.65 | 4.60 | 3.55 | 4.00 | 7.3 | 7.3 | -4.0 |
| 15 | +23 (diagonal top) | 3.25 | 4.25 | 3.65 | 3.67 | 7.3 | 7.3 | -4.0 |
| 16 | +27 (diagonal foot) | 2.65 | 3.75 | 3.8 | 3.60 | 4.8 (rail) | 3.8 | -4.0 |
| 17 | +28 (gun) | 2.50 | 3.60 | 3.85 | 3.45 | 4.85 | 3.85 | -4.0 |
| 18 | +32 | 1.85 | 2.95 | 4.0 | 2.80 | 5.0 | 4.0 | -4.0 |
| 19 | +36 | 1.20 | 2.20 | 4.2 | 2.05 | 5.2 | 4.2 | -4.0 |
| 20 | +40 | 0.50 | 1.30 | 4.4 | 1.15 | 5.4 | 4.4 | -3.9 |
| 21 | +43 | 0 (stem at WL is Y = +41.5) | 0.55 | 4.55 | 0.45 | 5.55 | 4.55 | bulb |
| 22 | +44.5 (stem head) | - | 0 | 4.6 | 0 | 5.6 | 4.6 | - |

- **Bulb:** smooth ellipsoid of revolution, 5.5 long x 2.2 diameter, axis Z = -2.7, nose at Y = +43.5, faired
  into the forefoot with a concave hollow above it (ref13). At least 24 segments round, smooth shaded.
- **Boot topping:** the red antifouling runs up to **Z = +0.3**, a straight level line, with no black band (ref2, ref9).
- **Appendages** [E] (ref6, ref7, ref12):

| Item | Size | Position |
|---|---|---|
| Shafts x2 | 0.30 diameter, exposed for about 10 m, sloping down aft about 4 degrees | X = +/-2.25; leave the hull at Y = -28, Z = -2.9 |
| Shaft brackets x2 | open V-struts, two foil-section arms 0.25 thick x 0.6 chord, to a 0.5 diameter barrel | Y = -38.5 |
| Propellers x2 | 5 blades, 2.6 diameter, skewed, bronze (`Prop_P`, `Prop_S`) | Y = -39.6, hub Z = -2.6 |
| Rudders x2 | spade, 1.6 chord x 2.4 span, slight taper, red (`Rudder_P`, `Rudder_S`) | stock at Y = -42.2, X = +/-2.25, top at the hull bottom |
| Stabiliser fins x2 | trapezoid, 2.0 span x 1.3 root x 0.9 tip chord, pointing 35 degrees below horizontal | Y = -4, at the turn of the bilge, Z = -2.6 |
| Bilge keels | none visible in any ref; do not model (see 9) | - |
| Sonar dome | the bulb above; no separate dome | - |

## 2. Superstructure

All outer side faces between Y = -22.5 and +23 are the hull tumblehome plane carried up flush (no ledge, no
seam step). Inner blocks lean as stated. Heights are top Z.

| Block | Plan outline (Y range; hb) | Base Z / top Z | Lean, chamfers, notes |
|---|---|---|---|
| **A. Lower forward deckhouse** (under the bridge) | Y +13 to +24.6 at base. Full width, flush with the hull side. Front is 3 facets: centre facet hb 1.6; two corner facets angled 40 degrees in plan out to the hull side at Y = +23 | 3.7 / 7.3 | Front facets slope back 32 degrees from vertical (base Y = +24.6, top Y = +22.3). Each corner facet has a watertight door (ref9, ref10). The side diagonal of the hull shell meets the corner facets (the white triangle in ref2). A dark triangular recess, 1.6 long x 0.6 high, sits in each hull side at Y = +21.5, Z = 6.3 to 6.9 (ref2, ref8, ref9) |
| **B. Pilothouse** | Y +14.5 to +22.2. Sides hb 3.9 at Y = +14.5 tapering to 3.4 at Y = +19.5; corner facets to a flat front hb 2.2 at Y = +22.2 | 7.3 / 9.9 | Sides lean in 8 degrees. Window band is the upper 0.95 m; front windows rake forward at the top about 10 degrees under a 0.2 m eyebrow. Roof is a railed deck with a 0.15 m coaming. One door each side at Y = +16 |
| **C. Mast tower** | Base Y +5.5 to +14.5, hb 2.6. Shoulder platform at Z = 12.3 over Y +11 to +14.3, hb 1.6. Top Y +6.8 to +9.0, hb 0.9 | 6.0 / 16.8 | Faceted, truncated pyramid. Sides lean in 12 degrees. Aft face rakes forward 20 degrees. Front face above the shoulder rakes aft 30 degrees. Vertical edges are 0.4 m chamfers (ref8, ref11). Door at pilothouse-roof level on the port forward face, with a ladder |
| **D. Missile well** | Open deck Y -8.5 to +13, full width, behind the 1.3 m high side (shell top 7.3) | deck 6.0 | Holds the two missile launchers (Y 0 to +5.5), the two 30 mm guns, the decoy tubes and the life rafts. Side walks hb 2.6 to 4.8 past the tower and the funnel |
| **E. Funnel** | Base Y -7.0 to +0.2, hb 3.0. At the colour change (Z = 10.4): Y -6.3 to -0.4, hb 2.4. Top: Y -6.0 to -0.5, hb 2.1 | 6.0 (8.4 on its aft side) / 13.4 | Four-sided truncated pyramid. Sides lean in 10 degrees, front 12, aft face 25 degrees below Z = 10.4 and 12 above. **Top 3.0 m is black.** The top is an open-topped box (rim 0.15 thick, 1.2 deep) with two 1.0 m diameter uptake pipes inside, angled aft. Louvres: see 5 |
| **F. Aft deckhouse** (torpedo compartment under, HHQ-10 on the roof) | Y -22.5 to -7.0 (closed), full width, flush sides | 5.3 / 8.4 | Roof is a railed deck. Aft face is the vertical bulkhead facing the flight deck. The side shell steps down at Y = -8.5 with a 45 degree chamfer |
| **G. Side fins** | Y -26 to -22.5, each side, 0.15 thick, in the hull side plane | 5.3 / 8.4 down to 5.3 | Concave quarter-ellipse top edge (ref1, ref3, ref5). Flat capped edge 0.15 wide |
| **H. Aft radar pylon** | Centreline, Y -15.6 to -13.4, hb 1.0 at base, 0.45 at top | 8.4 / 12.0 | Truncated pyramid, all faces lean in 10 degrees. Two short side arms at Z = 10.6 carry upright antenna cans. Door on the starboard face. Raised dark panel strips on the aft face (ref3) |
| **I. Light sill** | Along the roof edge at Y = -22.5, hb 3.6, 0.5 high, 0.5 deep | 8.4 / 8.9 | Carries the flight deck lights (see 6) |

## 3. Mast

- Form: the tower (block C) is the mast. No lattice.
- **Shoulder platform** (Z = 12.3, forward): tracking dish on a pedestal and a small EO ball beside it (ref8, ref11).
- **Side brackets** at Z = 13.5 to 14.5, port and starboard: small sensor heads and one red-faced horn (port, ref8). Modelled on the ship.
- **Top platform** (Z = 16.8): a cruciform of four box-section yards, each 0.3 x 0.3. Athwartships yards reach
  X = +/-3.6; each carries a navigation radar bar on a small platform at X = +/-2.4 and upright dipoles at
  the tip (ref7, ref11). 14 signal halyards run from the yards down to the well deck aft of the tower
  (ref4, ref8); model as thin dark lines, fine parts.
- **Search radar** on a 0.9 m pedestal at the front of the top platform (ref2, ref8).
- **Pole mast** at the aft end of the top: square-section, 0.5 tapering to 0.25, from Z = 16.8 to 23.5, raked
  aft 5 degrees. It has two small platforms with red and white navigation lights and small ESM cans, and a
  whip to Z = 25.5.

## 4. Sockets

Each socket is an empty at the base centre on the deck, +Y of the empty along the stowed heading. Existing
modules: `gun_76mm`, `hhq10_launcher`, `type726_decoy`, `ciws_30mm`. Kinds marked NEW need to be generated.
**No CIWS and no trainable Type 726 decoy launcher appear in any ref**, so there are no sockets for them.

| Socket | Kind | X | Y | Z | Stowed heading | Notes |
|---|---|---|---|---|---|---|
| `Gun76` | `gun_76mm` (existing) | 0 | +28.0 | 4.3 | 000 | Ship models a low 3.4 m diameter blue-grey plinth ring, 0.45 high, on the deck at Z = 3.85 (ref10); the socket is on top of it. Yellow swing circle, 6.0 m diameter, on the deck |
| `HHQ10` | `hhq10_launcher` (existing; ref3 shows the 8-cell box) | 0 | -19.8 | 8.4 | 180 | Yellow circle 4.4 m diameter on the deck (ref3) |
| `YJ83_Fwd` | `yj83_twin_canister` NEW | 0 | +3.8 | 6.0 | 270 | Two box canisters stacked one above the other, each 6.6 x 0.9 x 0.9, on a frame at about 20 degrees elevation, crossing the well athwartships (ref4, ref8). Fixed |
| `YJ83_Aft` | `yj83_twin_canister` NEW | 0 | +1.6 | 6.0 | 090 | As above, firing to the other side. Which one fires to which side is not certain (see 9) |
| `Gun30_P` | `rws_30mm_hpj17` NEW | -3.7 | +9.6 | 6.0 | 000 | Single-barrel remote 30 mm with EO ball on the mount (ref8, ref11). Barrel stows pointing forward |
| `Gun30_S` | `rws_30mm_hpj17` NEW | +3.7 | +9.6 | 6.0 | 000 | Mirror |
| `Radar_Search` | `search_radar_type360` NEW | 0 | +8.6 | 17.7 | 000 | Curved open-mesh antenna about 3.2 wide x 1.6 high with a feed horn boom (ref2, ref8). Rotates |
| `Director_FC` | `fc_radar_dish_tr47` NEW | 0 | +12.6 | 12.3 | 000 | White solid dish about 1.4 m diameter on a yoke pedestal (ref8, ref11) |
| `EO_Fwd` | `eo_director_ball` NEW | -1.1 | +13.4 | 12.3 | 000 | Two-lens EO ball, 0.5 m, on a 0.6 m post (ref11) |
| `NavRadar_P` | `nav_radar_bar` NEW | -2.4 | +7.9 | 17.1 | 000 | White slotted bar 1.8 m on a gearbox (ref11). Rotates |
| `NavRadar_S` | `nav_radar_bar` NEW | +2.4 | +7.9 | 17.1 | 000 | Mirror |
| `NavRadar_Aft` | `nav_radar_bar` NEW (2.6 m bar) | 0 | -14.5 | 12.0 | 000 | On top of pylon H (ref3) |
| `Satcom_P` | `satcom_dome_1m5` NEW | -3.0 | -9.8 | 8.4 | 000 | White dome 1.5 m diameter, 1.6 high, on a 0.9 diameter x 0.5 drum base (ref4, ref5) |
| `Satcom_S` | `satcom_dome_1m5` NEW | +3.2 | -9.5 | 8.4 | 000 | As above (ref3, ref4) |
| `Decoy_Low_P`, `Decoy_Low_S` | `decoy_fixed_6tube` NEW | -/+3.9 | -7.6 | 6.0 | 225 / 135 | Fixed cluster of 6 tubes (2 x 3), each 0.25 diameter x 1.6 long, near level, strapped with a white band (ref4, ref8) |
| `Decoy_High_P`, `Decoy_High_S` | `decoy_fixed_8tube` NEW | -/+4.0 | -1.6 | 6.0 | 270 / 090 | Fixed cluster of about 8 thin tubes, 0.13 diameter x 1.3 long, at about 50 degrees elevation (ref4, ref8) |
| `Exhaust_1`, `Exhaust_2` | effect anchors | -/+0.8 | -3.6 | 13.2 | - | At the two uptake mouths inside the funnel top |

Modelled on the ship, not sockets (small): the 1.1 m drum radome on the pilothouse roof, the 0.4 m
mushroom domes, ESM cans, whips, searchlights.

## 5. Doors and openings

**Correction to the ask:** in the refs the two shutter doors are not on the ship's sides. They are on the
aft-facing bulkhead of the aft deckhouse, one to port and one to starboard, facing the flight deck (ref1,
ref3, ref5, ref7). The outboard firing openings are separate top-hinged flaps in each hull side (open on
the port side in ref5, closed on the starboard side in ref3 and ref9).

| Item | Type and size | Position | Rig |
|---|---|---|---|
| `Torpedo_Door_P`, `Torpedo_Door_S` | Roll-up slatted shutter, 2.4 wide x 2.4 high, about 20 horizontal slats (in the normal map), in a 0.1 m frame with a rounded top, light grey | In the bulkhead at Y = -22.5; X from 1.8 to 4.2 each side; Z 5.35 to 7.75 | 0-1. 0 = closed, 1 = open: the curtain slides up 2.4 m into a header box behind the bulkhead (move it up and hide it inside the 0.6 m header and the roof thickness; scale-to-zero is not allowed) |
| `Torpedo_Port_P`, `Torpedo_Port_S` | Top-hinged plate flap, 1.6 long x 1.8 high, rounded corners, flush with the hull side when closed (a seam only) | Hull side, Y -21.3 to -19.7, Z 5.6 to 7.4 | 0-1. 0 = closed, 1 = swung outboard and up 95 degrees about its top edge (ref5 shows it open and level) |
| Torpedo compartment (interior) | One bay each side, 3.1 wide x 5.3 long x 2.8 high. Plain grey painted walls, darker deck, one bulkhead light. The centre 3.4 m between the bays is a closed room (do not model its inside) | Y -22.3 to -17.0; X 1.5 to the shell; Z 5.3 to 8.1 | Interior shown only when a door or a port is more than 0 |
| Torpedo tubes | One triple set each side (6 tubes in all) [P for 324 mm]. Each tube 0.40 outside diameter x 3.3 long, in a triangle (two below, one above), with domed end caps and two clamp bands, on a 0.7 m diameter pedestal; tube stack axis 1.2 above the deck. **Fixed**, pointing straight outboard through the hull flap, mouths 0.3 m inside the shell | Stack centre X = +/-2.9, Y = -20.5, Z = 6.5 | None. Empties `Torpedo_P_Muzzle_1..3`, `Torpedo_S_Muzzle_1..3` at the mouths |
| Control room windows x2 | Dark glass, 1.15 wide x 0.9 high, in raised frames with a visor strip above | Bulkhead centre, X = +/-0.65, Z 6.6 to 7.5 | Tinted only |
| Boat bay shutter x2 (one each side) | White slatted roller shutter flush in the hull side, 6.3 long x 2.1 high, about 22 slats, rounded corners. Very visible (ref1, ref9, ref12) | Y -36.0 to -29.7, Z 2.75 to 4.85 | Fixed closed (see 9) |
| Side panel x2 | Raised rectangular plate outline, 1.7 x 1.0 | Hull side, Y -28.8 to -27.1, Z 3.9 to 4.9 | Normal map plus a 3 cm raised plate |
| Transom VDS opening | Open rectangular port, 1.7 wide x 3.2 high, with the towed sonar gear inside (a frame, a drum and a towed body shape, mid grey, in a 2.5 m deep recess) | Transom, X -2.6 to -0.9 (port of centre), Z 1.4 to 4.6 | Open, fixed (ref7) |
| Transom port window | Open port 1.25 wide x 0.95 high, dark recess | Transom, X -4.3 to -3.05, Z 3.6 to 4.55 | Fixed |
| Mesh grilles | 1.35 wide x 0.95 high, 3 x 2 panes of perforated mesh, rounded corners | Transom: two, centres X = +1.5 and +3.2, Z 3.6 to 4.55. Hull sides: two each side, centres Y = -42.9 and -41.3, Z 3.7 to 4.9 | Alpha or normal map |
| Bridge windows | 5 across the front, 1 on each corner facet, 2 on each side forward of the door. Each about 0.9 x 0.85, rounded corners, black rubber frames, a wiper on each | Pilothouse, Z 8.7 to 9.6 | Dark tinted, no interior |
| Watertight doors | 0.7 x 1.9, rounded corners, raised frame, lever handle, small red-and-white round sign | Corner facets of block A (2); pilothouse sides (2); tower port forward face; aft deckhouse front face in the well, starboard (ref4); pylon H | Fixed |
| Funnel louvres | Black top: on each side 2 x 2 louvre panels, each 1.2 x 0.9; on the aft face two open rectangular outlets 1.1 x 0.9 over two louvre panels. Grey part: the sloped aft face has 4 tall louvre panels with rounded corners (2.2 high) over 2 small ones; one upright louvre 0.6 x 1.6 on each side (ref3, ref4) | Funnel | Normal map, with outlets cut 0.3 m deep |
| Deck hatches | Black flush hatch with a diagonal cross, about 1.3 x 0.9 | Forecastle Y = +25.4, X = -1.6 (ref10); aft roof Y = -17.4, X = +0.6 (ref3) | Fixed |

## 6. Small fittings (all modelled on the ship; all are fine parts)

| Item | Detail | Position |
|---|---|---|
| Flight deck nets | Upright frames 2.0 long x 1.0 high, rounded top corners, square wire mesh (alpha), shown raised | Both edges and the transom, Y -44.3 to -26, 9 a side and 4 across the stern (ref1) |
| Pipe rails | 3-bar, 1.1 high, stanchions at 1.5 m | Aft deckhouse roof edges; pilothouse roof; shoulder platform; forecastle sides Y +23.5 to +27 (ref3, ref10, ref11) |
| Forecastle bulwark | 1.0 high, with triangular stiffener brackets every 1.8 m inside; two framed mesh panels 0.9 x 0.7 on its inner face each side (ref10) | Stem to Y = +27.5; aft end cut on a slope |
| Chocks | Black rounded-rectangle closed chocks, 0.7 x 0.45, through the plating | Forecastle bulwark, 3 each side (Y = +39, +33.5, +29.5); well side at Y = -2.5 each side; hull side at Y = -38.5 (Z = 4.4) and at the stern quarter Y = -44 (Z = 3.3) each side; transom, two (X = -3.6 at Z = 3.3 and X = -0.3 at Z = 4.0) |
| Anchor | One dark stockless anchor on a flat projecting bolster, 1.2 long, close to the stem; seen from both sides (ref2, ref9, ref13) | Y = +42, Z = 2.9 |
| Capstan and chain | One black capstan 0.9 diameter x 0.8 high, studded chain led forward over a roller to a deck pipe, chain stopper with a red handwheel (ref10) | Y = +34.5, X = -0.6 |
| Bollards | Twin-post, black, 0.35 diameter x 0.6 on a base plate | Forecastle: 2 pairs each side (Y = +37 and +31); Y = +25.5 each side; flight deck corners |
| Deck vents | White mushroom vents 0.5 diameter (3 on the forecastle); grey pedestal locker 0.5 x 0.6 x 1.0 at Y = +31.5, X = -1.4 | ref10 |
| Pilothouse roof | Drum radome 1.1 diameter x 0.8 on a 0.4 post (Y = +18.3, X = 0); 3 small domes; 2 searchlights on 1.2 m posts; 2 floodlights and one camera on the front rail; 7 whips, 2 to 6 m, along the edges (ref8, ref11) | Z = 9.9 |
| Vertical ladders | 0.45 wide, from the well deck to the pilothouse roof at Y = +14, both sides; from the pilothouse roof to the shoulder platform (port); from the well deck to the aft roof at Y = -8.2 (starboard, ref4) | - |
| Life rafts | White canisters 0.6 diameter x 1.3 with two bands, on cradles behind the well side. Port: 3 at Y +3.5 to +7. Starboard: 2 at Y +4 to +6.5 (ref4, ref8, ref11) | Z = 6.0 |
| Lifebuoy | Orange ring, 0.75 | Tower starboard side at well level (ref4) |
| Light sill items | 2 pairs of round floodlights (X = +/-3.0); two stepped slatted light boxes 0.8 wide x 1.1 high (X = +/-1.4); a red horn loudspeaker at the centre | Block I |
| Bulkhead clutter | 4 red box lights, 2 cameras on arms, 5 junction boxes, a cable tray, a red light at each top corner | Aft bulkhead face (ref3, ref5) |
| Aft roof | Whips 9 m tall on 0.25 diameter bases at (X -3.4, Y -17.2) and (X +3.5, Y -11.6); two 0.4 m domes in 1.4 m yellow rings at (-3.1, -17.6) and (+3.3, -13.2); a box pedestal 0.6 x 0.6 x 0.8 with a short tube on top in a 2.6 m yellow ring at (+0.6, -11.5); a deck locker 1.2 x 0.8 x 0.6 at (+2.2, -8.6); a gooseneck vent pipe at (+4.2, -21.8) | ref3, ref4 |
| Wall boxes | About 20 flat junction boxes and louvred vent plates 0.4 to 0.8 m, red extinguisher cans, small lamps | Tower and funnel sides in the well, block A front (ref4, ref8, ref10, ref11) |
| Stern | Ensign staff 2.5 m with a stern light, at X = 0; a 4 m whip at the port quarter | Y = -44.3 |
| Boats and davits | None visible on deck in any ref. Do not model (see 9) | - |

## 7. Materials and textures

In-game note from the workflow: sunlit haze grey clips to white above about sRGB 150, so author the paint
darker than the renders look. Values below are albedo targets.

| Material | sRGB | Roughness / metal | Albedo, normal and roughness content |
|---|---|---|---|
| Hull and superstructure grey | 142,146,150 (cool light grey) | 0.55 / 0 | Albedo: faint plate-to-plate tone shifts (about 3%) in a 2.4 x 6 m strake pattern, pale vertical salt streaks below chocks and scuppers, thin rust weeps under the chocks, the flap corners and the anchor. Normal: plate seams and weld lines, and the slight "oil-canning" dishing between frames that the refs show strongly on the hull sides (frame pitch about 0.6 m, depth under 5 mm). Roughness: streaks smoother, chalky top edges rougher |
| Aft bulkhead and well walls | 118,122,126 | 0.6 / 0 | Slightly darker grey (ref3, ref5), more clutter shadows in AO |
| Antifouling red | 150,34,32 | 0.7 / 0 | Albedo: darker scuffed band 0.3 m below the top edge, light fouling haze low down. Normal: plate seams only. Straight top edge at Z = +0.3 |
| Deck grey (all weather decks) | 66,68,78 (dark blue-grey) | 0.85 / 0 | Normal: fine non-skid grain; roughness mottled with worn smoother walk paths; albedo: pale scuffs, rust-brown staining near the capstan |
| Flight deck markings | white 225,225,220 | 0.8 | In the deck albedo: landing circle 6.0 m outside diameter, 0.3 line, centre Y = -36; a centreline line from the circle forward to Y = -25; an athwartships line right across at Y = -28.5 (the two make a cross, ref1); an athwartships row of 8 short cross ticks at Y = -40.2; **"617"** 1.8 m high, centred on X = 0 at Y = -42.3, tops of the digits toward the bow (read from astern). Yellow rings (200,160,30), 0.15 line, at the gun, HHQ-10 and the aft roof fittings |
| Hull number | white 230,230,230 with a dark grey (70,70,70) drop shadow to the lower right | 0.5 | "617", digits 2.0 high, block style, both bows, Y +33.5 to +38, Z 1.5 to 3.5, on the flare just below the knuckle (ref2, ref9). Separate UVs for each side so that neither is mirrored. Black draught marks at the stem and on the transom centreline |
| Funnel black | 34,34,36 | 0.75 | Soot matt, heavier toward the rim. Albedo: orange-brown rust runs down from the rim on the black part (clear in ref4), heat-greyed paint inside. Normal: louvre slats |
| Shutter white | 215,215,210 | 0.45 | Boat bay shutters. Normal: horizontal slats at 95 mm. Albedo: dirt in the slat grooves |
| Glass | 14,18,22, slight blue-green reflection | 0.08 / 0 | Bridge and control room windows, opaque |
| Gun plinth | 92,104,118 blue-grey, semi-gloss | 0.35 | ref10 |
| Black fittings | 28,28,30 | 0.6 / 0.3 | Capstan, bollards, chocks, chain (chain with rust 110,60,40) |
| Bronze | 150,120,60 | 0.35 / 1.0 | Propellers |
| Life raft white | 225,225,220 | 0.4 | Red "CSM"-style label and bands |
| Mesh | alpha-tested | 0.5 / 0.6 | Flight deck nets and grilles |

Weathering level: a clean, maintained ship (the refs are nearly new). Restrained streaks only.
Texture sets: hull side (two rows so both hull numbers read), decks with markings, superstructure, details;
2048 each, BC7, with baked AO on UV2.

## 8. LOD budgets and recognition

| LOD | Range | Triangles | Content |
|---|---|---|---|
| LOD0 | 0 to 450 m | 45k target, 55k maximum (without socket modules) | Everything in this spec |
| Fine parts | hidden past 450 m, no shadows, out of reflections | about 14k of the above | Rails, nets, halyards, whips, wall boxes, bollards, ladders, lights, torpedo interior |
| `*_Far` | past 1,400 m | 3.5k | Hull, blocks A to H, funnel with black top, tower with yards and pole, markings baked into one 1024 atlas |

LOD0 allocation: hull and appendages 9k; superstructure blocks and funnel 8k; mast, yards and pole 5k;
torpedo bays and tubes 2k; doors, flaps and openings 3k; fittings 18k.

**Five features a player must recognise at RTS range:**
1. The unbroken slab side that rises in three steps: low forecastle, diagonal up to the bridge, step up to the aft deckhouse.
2. The concave sweep of the side fins down to a long, low flight deck (the last quarter of the ship).
3. The four-sided funnel with its black top third, just aft of midships.
4. The faceted pyramid tower mast with the cruciform yards, a curved mesh radar and a thin pole, right behind a low pilothouse with a faceted, sloped front.
5. The white boat bay shutter on each quarter, the red underbody with the bulb, and the white "617" on the bows and the flight deck.

## 9. Open questions and uncertainties

1. **Door location.** The ask says the doors are on each side; the refs put them on the aft bulkhead, with separate hull-side flaps. This spec follows the refs. Say if you want side doors instead.
2. **Tube stowage.** In ref5 the tubes lie fore-and-aft behind the shutters, on a turning pedestal, and would train outboard to fire. The ask says fixed and facing outboard, so they are specified that way; from the flight deck a player then sees the tube sides, not the end caps as in ref5.
3. **Height scale.** Beam-based scale gives a flight deck at Z = 5.3; the painted draught marks suggest about 4.3. Check the first base-form render against ref7 and ref12 before detailing.
4. **Well deck level** (6.0) is the least certain level; it may be the same as the flight deck (5.3).
5. **Y positions** come from averaged perspective views (+/-1.5 m). The order and the relative gaps are reliable; absolute values are not.
6. **Missile launchers.** Which of the two fires to port is not clear from ref4 and ref8.
7. **Decoy tubes.** The refs show fixed tube clusters, not a trainable Type 726. Listed as sockets with new kinds; they are small enough to model on the ship instead if you prefer.
8. **Boat bay shutter.** Assumed to be the boat bay (no boat or davit is visible on deck). No rig asked for; it could become a 0-1 door later.
9. **Anchor.** Seen close to the stem from both sides: either one stem anchor or one each side. Specified as one on the centreline bolster.
10. **Bilge keels and centreline skeg.** Not visible in any ref, so not modelled.
11. **Aft roof pedestal** in the yellow ring at Y = -11.5: purpose unknown; modelled as seen.
12. **Underwater hull** forward of the fins is only seen obliquely; the waterline half-breadths forward are the weakest numbers in the station table.
