# Design Spec: Type 052D (Luyang III) destroyer, as built (DDG-172 Kunming)

**References:** `docs/reference/luyang3/ref1.jpg` .. `ref17.jpg` (all 17 viewed).
**Written from:** the references and the owner's ask only. Where sources disagree, the renders (ref1-ref11) win.

## 0. Conventions and how positions were measured

- Metres. +Y bow, +X starboard, +Z up. Z=0 design waterline, Y=0 midships.
- **Bow (stem head) Y = +78.5. Stern (transom top) Y = -78.5.** LOA 157.0 m. Max beam 18.0 m (at the knuckle).
- Heading in the socket table: degrees, 0 = toward the bow, +90 = starboard, 180 = astern.
- **Longitudinal (Y) and height (Z): ref9**, the flat port-side profile render. Stem head at pixel x=57, transom at
  x=1932, so 1 px = 0.0837 m; waterline (red/grey edge) at y=703. Read off 2x gridded crops, so about +/-0.3 m.
- **Half-breadths (X): ref12 plan**, scale 0.1158 m/px from its LOA. Its beam measures 19.4 m, so all widths were
  scaled by 0.928 to give the owner's 18 m. Waterline widths cannot be seen in any top view; they are estimates
  from the flare seen in ref8 and ref10.
- **Athwartships positions on the hangar: ref8** (stern view), scaled from the hull width at flight deck level
  (about 0.021 m/px). Perspective makes these +/-0.5 m.
- **ref12 warning.** In the plan the bow points left, so **starboard is the top edge** of the image. The profile
  below it also has the bow to the left, so it shows the **port** side, not starboard (as does ref9). More
  important: aft of the bridge, ref12 is a different ship layout (two funnel blocks, canister launchers
  amidships, a CIWS on the hangar, hull number 173). Use ref12 **only** for the hull outline in plan, the
  foredeck, forward VLS and forward deckhouse plan. Everything aft of the mast follows ref9, ref6 and ref11.

## 1. Hull

### 1.1 Overall form

- Long forecastle with flared bow; a single hard **knuckle** runs the full length. Below it the side flares out
  (about 10 deg from vertical amidships, 25-30 deg at the bow); above it the side leans **inboard about 8 deg**
  (tumblehome) and carries straight up into the deckhouse and hangar walls with no step.
- Knuckle height Z = 5.4 from the transom to Y = +40, then it rises gently and fades into the bulwark top
  near Y = +66 (Z about 8). The flight deck is at knuckle level.
- Three deck levels on the shell:
  - **Foredeck**, Y +78.5 to +33.9: deck Z 6.8 at the deckhouse rising to 7.6 at the stem (sheer).
  - **Upper deck amidships**, Y +33.9 to -36: Z = 8.8. The shell is carried up to this deck.
  - **Flight deck**, Y -55.7 to -78.5: Z = 5.5. The step down is hidden inside the hangar block; outboard the
    shell top sweeps down from Z 11.1 to 5.5 in a concave quarter curve between Y -56.9 and -59.7 (ref5, ref9).

### 1.2 Station table

Half-breadths in metres from centreline. "Deck edge" is the top of the shell at that station (bulwark top on the
foredeck). "-" means not present. Keel Z is the hull bottom on centreline (appendages excluded).

| Stn | Y | Half-b WL | Half-b knuckle | Half-b deck edge | Shell top Z | Deck Z | Keel Z |
|---|---|---|---|---|---|---|---|
| 0 | -78.5 | - (above WL) | 8.0 | 8.0 | 5.5 | 5.5 | - |
| 1 | -77.1 | 7.0 | 8.0 | 8.0 | 5.5 | 5.5 | -0.8 |
| 2 | -72.0 | 7.2 | 8.1 | 8.1 | 5.5 | 5.5 | -1.6 |
| 3 | -64.0 | 7.4 | 8.3 | 8.3 | 5.5 | 5.5 | -2.5 |
| 4 | -55.5 | 7.6 | 8.6 | 7.8 | 11.1 | 5.5 (hangar floor) | -3.5 |
| 5 | -47.0 | 7.8 | 8.8 | 8.0 | 11.1 | 5.5 (hangar floor) | -4.4 |
| 6 | -38.0 | 8.0 | 9.0 | 8.2 | 11.1 | 8.8 | -5.0 |
| 7 | -30.0 | 8.1 | 9.0 | 8.5 | 8.8 | 8.8 | -5.2 |
| 8 | -20.0 | 8.1 | 9.0 | 8.5 | 8.8 | 8.8 | -5.2 |
| 9 | -10.0 | 8.1 | 9.0 | 8.5 | 8.8 | 8.8 | -5.2 |
| 10 | 0.0 | 8.1 | 9.0 | 8.5 | 8.8 | 8.8 | -5.2 |
| 11 | +10.0 | 8.0 | 9.0 | 8.5 | 8.8 | 8.8 | -5.2 |
| 12 | +20.0 | 7.7 | 8.9 | 8.4 | 8.8 | 8.8 | -5.2 |
| 13 | +28.7 | 7.1 | 8.6 | 8.1 | 8.8 | 8.8 | -5.2 |
| 14 | +34.5 | 6.4 | 8.2 | 8.4 | 6.9 (notch) | 6.8 | -5.2 |
| 15 | +40.3 | 5.5 | 7.6 | 7.75 | 7.7 | 6.9 | -5.2 |
| 16 | +46.1 | 4.5 | 6.7 | 7.1 | 7.9 | 7.0 | -5.2 |
| 17 | +51.9 | 3.4 | 5.6 | 6.2 | 8.0 | 7.1 | -5.2 |
| 18 | +57.7 | 2.2 | 4.4 | 5.2 | 8.2 | 7.2 | -5.2 |
| 19 | +63.5 | 1.0 | 3.2 | 4.0 | 8.3 | 7.4 | -5.0 |
| 20 | +69.2 | 0.1 (stem at WL) | - | 2.6 | 8.4 | 7.5 | bulb |
| 21 | +75.0 | - | - | 1.07 | 8.5 | 7.6 | - |
| 22 | +78.5 | - | - | 0.15 (stem head) | 8.6 | 7.6 | - |

Measured: deck-edge column forward of Y +22 (ref12 plan), shell top Z, deck Z at the notch and flight deck,
keel Z (ref9). Estimated: WL column everywhere, knuckle column forward of Y +40, taper of the stern aft of Y -45.

### 1.3 Bow

- **Stem:** straight raked stem. Head at Y +78.5, Z 8.6; meets the waterline at Y +69.3. That is 9.2 m of
  overhang in 8.6 m of height, about 47 deg from vertical. Narrow rounded stem bar (radius about 0.15 m).
- **Bulbous sonar dome:** below the stem, smooth bulb. Nose at Y +68.6, centre Z -4.3, bottom Z -5.8 (0.6 m
  below the keel line), max half-breadth about 1.8 m, about 4.5 m high, fairing back into the hull by Y +55.
  Above the bulb the stem is hollow (concave) between Z -1 and -3 (ref5, ref10).
- **Flare:** strong and slightly concave between waterline and bulwark top forward of Y +50.
- **Bulwark:** solid, Y +78.5 to +38.5, about 1.0 m above the deck (1.0 at the stem, 0.8 at its aft end), with
  inboard stiffener brackets every 1.5 m (ref2, ref5) and a flat capping rail. It ends in a vertical cut.
- **Notch:** Y +38.5 to +32.6 the shell top drops to deck level (Z 6.9) with three-bar railings (ref2, ref9).
  At Y +32.6 the shell rises in a short concave sweep to the upper deck edge (Z 8.8).
- **Anchors:** one recessed pocket each side, a five-sided dark recess with the anchor stowed inside, Y +67.9 to
  +70.8, Z 3.2 to 5.7 (centre Y +69.3, Z 4.7). One stem anchor on the centreline, stowed on the stem at
  Z 4.0 (Y about +74), projecting about 1.2 m forward (ref2, ref9, ref17).
- **Foredeck fittings (part of ship):** jackstaff at the stem head (4.5 m), two anchor chains and capstans
  (Y +66 to +58, ref12), bitts, a breakwater-free flat deck, gun ring marking (white circle, 8.0 m diameter,
  centred on the gun socket, ref12 only), round bulwark fairleads at Y +64.8 and +51.4 (0.5 m ports with
  thick black rims, both sides).
- **Hull number:** "172" both sides, Y +44.8 to +54.4, Z 3.6 to 5.9 (2.3 m tall), white with black drop shadow.

### 1.4 Stern

- **Transom:** flat, raked: top at Y -78.5, waterline at Y -77.1 (about 14 deg, top aft). Width 16.0 m at the
  flight deck, about 14.0 m at the waterline, with rounded lower corners (radius about 1.5 m). The transom
  bottom is about 0.8 m below the waterline on centreline (ref4, ref8).
- **Buttock line:** hull bottom rises from Z -5.0 at Y -34 to -0.8 at the transom (see keel column).
- **Transom openings (ref8):** one large rectangular flush door right of centre (about 2.6 wide x 2.9 high,
  centre X +1.5, Z 2.0 to 4.9, two hinges on top) for the towed array; a smaller square door at X -3.5
  (1.1 x 1.3, Z 3.3 to 4.6) and one at X +3.6 (0.8 x 1.2); two round fairleads 0.7 m diameter at X -3.6 and
  X +3.3, Z 2.6 (the port one red inside); small square plates at X -5.2 and X -0.8, Z 2.4.
- **Side openings aft:** round fairlead each side at Y -75.8, Z 2.9. Flush rectangular door each side at
  Y -66 to -70, Z 2.6 to 5.0, three hinges on top (ref5): this is the torpedo door (see sockets).

### 1.5 Underwater

- Colour change at Z = 0; draught marks (white ladder ticks) at Y +59, Y -5 and Y -56 and on the stem.
- **Bilge keels:** one each side, Y +10.5 to -18.8, about 0.6 m deep, on the turn of the bilge.
- **Fin stabilisers:** two pairs, at Y +15 and Y -22, trapezoid fins about 2.5 m span x 1.5 m chord, angled
  down about 30 deg.
- **No centreline skeg** is visible (ref4, ref8); the bottom is a clean rising buttock.
- **Shafts:** twin, exposed. Leave the hull at Y -48, X +/-3.0; intermediate strut at Y -57; V-strut just
  ahead of each propeller. Shaft 0.5 m diameter, bronze; struts red.
- **Propellers:** two, 5 blades, bronze, 4.0 m diameter, hub at Y -66.6, X +/-3.4, Z -4.5. Rig: `Prop_P`, `Prop_S`.
- **Rudders:** two spade rudders directly aft of the propellers, Y -69.5 to -72.5, top at the hull, bottom
  Z -6.0, 3.0 m chord, tapered. Rig: `Rudder_P`, `Rudder_S`.

### 1.6 Other hull openings

- **Boat bay shutters:** one each side under the hangar, Y -44.2 to -51.1, Z 5.5 to 8.4 (6.9 x 2.9 m),
  rounded corners, horizontal-slat roller shutter flush with the shell (ref5, ref9, ref11). Model closed;
  optional `BoatBay_Door_P_Roll` / `BoatBay_Door_S_Roll` with a simple dark box and a RHIB behind.
- **Amidships recess:** each side at Y +7 to +3, the shell top is cut down in a concave sweep to a small
  alcove at Z 8.8 holding three tall brown slatted panels and a ladder (ref6, ref7).
- **Freeing slots:** a row of thin horizontal slots 0.35 m below the upper deck edge from Y +2 to -35 (ref6).
- Oval fairlead each side at Y -10.8, Z 8.2.

## 2. Superstructure, bow to stern

All outer side walls that stand on the deck edge continue the hull's 8 deg tumblehome. Inner blocks lean 5-6 deg.
Half-widths are at the base of each block.

### 2.1 Forward VLS (part of ship)

32 cells, Y +35.8 to +43.3, half-width 4.3 (7.5 m long x 8.6 m wide), on a raised coaming 0.45 m above the
foredeck with a chamfered edge. Hatches: 4 columns across of 8 cells each as two 4 x 4 groups side by side
(ref2, ref5 show two groups with a centre spine); every hatch a separate raised lid with a hinge edge.

### 2.2 Forward deckhouse (Y +33.9 to +5.0)

- **Tier A, base:** Y +33.9 to +23.8, from the upper deck (Z 8.8) up to Z 11.0. Plan is the front half of an
  octagon: front face half-width 4.0, 45 deg chamfers out to the full beam at Y +29. Its sides are the hull
  shell carried up. Doors and red lockers on the front face; liferaft canisters (white, pairs) on the shoulder
  platforms each side with railings. Roof = **CIWS platform**, Z 11.0, railings all round.
- **Tier B, bridge block:** Y +23.8 to +5.0, Z 8.8 to 18.3, an elongated octagon in plan:
  - front face Y +23.8, half-width 3.6, leaning back 8 deg (top at Y +22.8);
  - forward diagonal faces (45 deg in plan) from Y +23.8 to +19.3, out to half-width 8.2;
  - side faces Y +19.3 to +9.8, flush with the hull, tumblehome 8 deg (half-width at the roof about 6.9);
  - aft diagonal faces Y +9.8 to +5.0, in to half-width 3.5; aft face plain.
- **Type 346A array faces (part of ship):** four flat panels, one on each diagonal face, each 4.3 x 4.3 m,
  Z 11.3 to 15.7, proud of the wall by 0.08 m with a thin frame and a slightly lighter, smoother finish
  (ref2, ref7, ref17). The panel takes the lean of its wall.
- **Wheelhouse band:** the top 2.0 m (Z 16.3 to 18.3) is a slightly inset band. Windows Z 16.9 to 17.9: seven
  across the front, three on each forward diagonal, two on each side, dark glass in black frames with a thin
  eyebrow above (ref5, ref17). Open bridge wings: a small platform each side at Z 16.3, Y +19 to +15.
- **Bridge roof (Z 18.3):** socket for the Band Stand radome on centreline; small navigation radar and ESM
  posts at the forward edge; a cylindrical drum antenna each side at Y +14 (0.9 m diameter, 1.4 m tall);
  railings. Aft of the radome a small deckhouse, Y +14.5 to +10, half-width 2.2, roof Z 20.4, carrying the
  gun fire-control radar socket.

### 2.3 Integrated mast (Y +10 to +5)

- Four-sided tapered tower rising from the aft end of the bridge block. At Z 18.3: Y +10 to +5, half-width 2.5.
  At Z 27: Y +8.5 to +5.5, half-width 0.9. Front face rakes aft about 10 deg, aft face about 3 deg; its aft
  face continues down to the upper deck (Z 8.8).
- Small platforms with domes and horn antennas on the front and sides at Z 21.5, 23.5 and 25.5 (ref7, ref17).
- **Yardarm platform** at Z 27.9: swept-back cross-arms spanning X +/-5.0, with vertical pole and dipole
  antennas at the tips and a railing. Socket for the Type 364 radome on top (centre Z 29.1).
- **Pole mast** behind the radome: Y +6.0, from Z 28 to 38.2, with small yards and an anemometer at the head.
- Signal halyards and wire antennas fan from the yardarm down to the funnel top (thin alpha cards, `Fine_`).

### 2.4 Uptake house and funnel (Y +3.7 to -13.3)

- **Uptake house:** Y +3.7 to -3.0, half-width 4.5, a lean-to block: roof slopes from Z 12.8 at its aft edge down
  to 11.5 at the front. Doors, a vertical pipe and red lockers on the sides (ref6, ref7).
- **Funnel:** Y -4.0 to -12.4 at the top, aft face sloping to Y -13.3 at the deck; half-width 4.3 at the base,
  walls leaning 6 deg; top Z 15.2. Large louvre grilles on both sides and the front (four panels per side,
  Z 11 to 14.5). The roof is a recessed tray with a brown heat-stained deck.
- **Exhausts:** two round uptakes side by side at Y -5.8, X +/-1.5, 2.5 m diameter, rising from Z 15.2 to
  17.3, black, ribbed with five rings, open tops with inner liner. Smoke points `Exhaust_P`, `Exhaust_S`.
- On the funnel roof aft: two black pole antennas (6.5 m) and two white whips. On the deck at the funnel's
  aft corners: a lattice HF frame antenna each side at Y -13, X +/-5 (ref6, ref7).

### 2.5 Aft radar house (Y -15.1 to -28.9)

- **Low house:** Y -15.1 to -28.9, half-width 5.5, Z 8.8 to 11.0, forward corners chamfered 45 deg, walls leaning
  6 deg. Doors and louvres on the sides. A side walkway 3 m wide each side carries a row of liferaft canisters
  on the deck edge (five per side, Y -15 to -30).
- **Radar tower:** Y -19.3 to -22.6, half-width 1.6 at the base tapering to 1.2, Z 11.0 to 15.7, louvred, with a
  railed top platform and a 1.8 m pedestal. Socket for the Type 517 antenna on top.
- **Domes on the roof (part of ship):** two tall pill-shaped SATCOM radomes at the forward corners
  (Y -16.8, X +/-4.0, 2.5 m diameter, top Z 14.6, on short drums); three small domes aft
  (Y -24.5 to -27.5, 1.2 to 1.6 m diameter) and a whip antenna.

### 2.6 Aft VLS (part of ship)

32 cells, Y -29.5 to -37.0, half-width 4.3, on the upper deck (Z 8.8) with the same 0.45 m coaming and hatch
layout as the forward VLS.

### 2.7 Hangar block (Y -35.8 to -55.7)

- **Lower tier:** full beam, its sides are the hull shell carried up to Z 11.1. Front face slopes 30 deg
  (base Y -35.8, top Y -37.1). Aft face is the hangar wall at Y -55.7, vertical. Outboard of the wall the shell
  continues aft as a wing that sweeps down to the flight deck (1.1).
- **Upper tier:** Y -37.7 to -54.2, half-width 3.6, centred (possibly 0.5 m to port), Z 11.1 to 13.6, walls
  leaning 6 deg, aft face flush with the hangar wall. Roof railed.
- **Side steps:** the lower-tier roof left each side of the upper tier (Z 11.1, about 4 m wide, railed) carries
  two decoy launcher sockets per side. Lifebuoys and red lockers on the upper-tier walls.
- **Upper roof:** HHQ-10 socket at the forward end; small dome antennas along the aft edge.

## 3. Hangar and flight deck

- **Opening:** on the centreline of the aft wall, 5.5 m wide x 6.4 m high (Z 5.5 to 11.9), top corners rounded
  0.4 m, in a frame 0.25 m proud of the wall (ref5, ref8).
- **Door:** one roll-up shutter of horizontal slats, 0.32 m pitch (20 slats), recessed 0.2 m in the frame, with
  vertical guide rails. Node `Hangar_Door_Roll`, origin on the top edge at Z 11.9; 0 = closed, 1 = open
  (rolls up into the drum).
- **Drum housing:** the wall band above the door, Z 11.9 to 13.6, full width of the upper tier. Model the drum
  as a 1.0 m cylinder inside, visible from below when open. On its face: a horizontal light bar and two louvre
  grilles each side (ref5, ref8).
- **Aft wall details:** two personnel doors each side of the opening; a dark open doorway at each outer end
  (X +/-7.3, 1.3 x 2.1 m) leading to the side passages; flight-deck floodlights on short arms along the wall
  at Z 10; a glazed flight-control box on the starboard side at Z 11 to 12.5 (X +4.6); a red hose box.
- **Interior:** one room, Y -39.5 to -55.5 (16.0 m long), 6.4 m wide, 6.6 m high, floor Z 5.5 continuous with the
  flight deck. Light grey walls with vertical frames every 1.6 m, darker floor with tie-down points and a
  yellow centre guide line, overhead beams and four light fittings, a painted door and a fire-hose reel on
  each side wall. No equipment clutter. Own material and light so it can be culled when the door is closed.
- **Flight deck:** Y -55.7 to -78.5 (22.8 m), half-width 8.3 at the hangar narrowing to 8.0 at the transom.
  Edge: fold-down safety nets / mesh railings 1.0 m high on a 0.8 m outrigger frame (model upright, as in the
  renders). Small light post at the aft port corner.
- **Markings (white, ref1, ref5, ref6, ref11):**
  - perimeter line 0.3 m wide, inset 0.9 m from the deck edge, open toward the hangar;
  - landing circle centred Y -68.3, X 0: outer ring 9.5 m diameter, inner ring 5.5 m, lines 0.4 m wide;
  - line-up line on the centreline from the hangar door to the transom, broken through the circle, with
    short T-shaped ticks every 2 m aft of the circle and one athwartships tick each side of the circle;
  - athwartships line across the deck at Y -62 (forward of the circle);
  - "172" at the aft port corner, 2.0 m tall, reading upright from astern;
  - tie-down points as a 2 m grid of small dark dots (ref12). Ignore ref12's orange outlines.
- Helicopter spot for gameplay: (0, -68.3, 5.5), nose forward. The Ka-28 in the renders is not part of the ship.

## 4. Sockets

Socket origin = centre of the module's base on the deck or roof it stands on. Names follow `Socket_<name>`.

| Socket | Module kind | Position (X, Y, Z) | Stowed heading | Notes |
|---|---|---|---|---|
| `Socket_Gun_Main` | hpj38 | (0, +49.5, 7.0) | 0 | Foredeck. Agrees in ref9 (+49.2) and ref12 (+50.0). |
| `Socket_CIWS_Fwd` | type1130 | (0, +27.8, 11.0) | 0 | Tier A roof. The refs show the 7-barrel mount with its own radar and optical head. |
| `Socket_SAM_Aft` | hhq10 | (0, -40.2, 13.6) | 180 | Forward end of the upper hangar roof. X may be up to 1 m to starboard. |
| `Socket_Decoy_P1` | type726 | (-6.0, -44.6, 11.1) | 270 | Port step of the hangar roof. |
| `Socket_Decoy_P2` | type726 | (-6.0, -47.8, 11.1) | 270 | |
| `Socket_Decoy_S1` | type726 | (+6.0, -44.6, 11.1) | 90 | Starboard step. |
| `Socket_Decoy_S2` | type726 | (+6.0, -47.8, 11.1) | 90 | |
| `Socket_Radar_Surface` | MISSING: Type 364 surface-search radar radome | (0, +8.3, 27.9) | 0 | Sphere 3.1 m diameter on a short collar, centre Z 29.1. |
| `Socket_Radar_GunFC` | MISSING: Type 344 gun fire-control radar | (0, +12.9, 20.4) | 0 | Dish on a yoke, about 2.0 m; centre Z 22.3. |
| `Socket_Radar_Targeting` | MISSING: Type 366 "Band Stand" targeting radar radome | (0, +17.3, 18.3) | 0 | Domed cylinder 3.3 m diameter, top Z 21.8, on a 0.6 m drum. |
| `Socket_Radar_Air` | MISSING: Type 517 "Knife Rest" air-search radar | (0, -21.0, 17.5) | 0 | Yagi array about 8 m wide, centre Z 19.9; rotates. |
| `Socket_Torp_P` | MISSING: triple 324 mm torpedo tubes | (-7.4, -68.0, 2.8) | 270 | Inside the hull behind the port side door (1.4). Position is the least certain in this table. |
| `Socket_Torp_S` | MISSING: triple 324 mm torpedo tubes | (+7.4, -68.0, 2.8) | 90 | Starboard, mirrored. |

Not sockets (modelled in the ship): both VLS groups, the four array faces, navigation radars, optical
directors, all ESM/ECM/comms domes and whips. Missile launch points for gameplay: forward VLS centre
(0, +39.5, 7.3), aft VLS centre (0, -33.2, 9.3).

## 5. Materials

Albedo values are sRGB 0-255, chosen so that no grey goes above about 160 (the game clips above that in sun).
All detail below is for normal, roughness and AO maps unless it says "modelled".

| Material | sRGB | Rough | Metal | Texture content | Where |
|---|---|---|---|---|---|
| Hull_Grey | 134,141,146 | 0.55 | 0.0 | Plate seams as a faint grid (2.4 x 8 m strakes), weld beads, slight "hungry horse" dishing between frames in the normal map, fine orange-peel paint | Shell above the waterline, bulwark, transom |
| Super_Grey | 138,145,150 | 0.55 | 0.0 | Same paint, panel seams, door outlines, stiffener print-through | All deckhouses, mast, funnel casing, hangar |
| Array_Face | 150,155,156 | 0.4 | 0.0 | Smooth, very faint tile grid (0.5 m), thin frame line | The four Type 346A panels |
| Antifoul_Red | 118,30,28 | 0.7 | 0.0 | Matt red, light vertical scuffing, paler chalky band just under the waterline | Hull below Z 0, bulb, struts, rudders, fins |
| Waterline_Band | blend | 0.6 | 0.0 | No separate black boot-top is visible in the refs: red meets grey directly. Add a 0.3 m dirty green-brown scum line and salt fade on the grey just above Z 0 | Z -0.2 to +0.5 |
| Deck_NonSkid | 62,68,76 | 0.95 | 0.0 | Dark blue-grey coarse grit (normal noise at 2-4 cm), panel joints every 2 m, lighter wear paths near doors, tie-down cups | Foredeck, upper deck, all roofs and platforms |
| Flight_Deck | 56,61,68 | 0.95 | 0.0 | Coarser non-skid, tie-down grid, tyre scuffs and faint oil spots around the circle | Flight deck and hangar floor |
| Deck_Marking_White | 158,158,154 | 0.8 | 0.0 | Paint over grit, edges slightly worn | Flight deck lines, gun ring, hull and deck numbers |
| Number_Shadow | 20,20,22 | 0.7 | 0.0 | Flat black | Drop shadow of the hull number |
| VLS_Hatch | 118,124,130 | 0.5 | 0.1 | Hatch seams, hinge blocks, small warning marks | Both VLS groups |
| Radome_White | 156,158,158 | 0.45 | 0.0 | Smooth, faint gore seams | Domes that are part of the ship |
| Exhaust_Black | 26,26,28 | 0.6 | 0.3 | Sooty ribbed steel, heat blueing at the lip | Uptakes |
| Funnel_Top | 96,70,48 | 0.8 | 0.1 | Brown heat-stained plate, soot streaks aft | Funnel roof tray |
| Window_Glass | 18,24,30 | 0.1 | 0.0 | Dark, slightly reflective, black frames | Bridge windows, flight-control box |
| Shutter_Slat | 128,134,140 | 0.5 | 0.2 | Horizontal slats (modelled on the hangar door, normal map on boat bays) | Hangar door, boat bay shutters |
| Hangar_Interior | 150,152,150 | 0.6 | 0.0 | Painted frames, cable trays, yellow floor line | Hangar room walls and overhead |
| Bronze | 150,112,52 | 0.35 | 1.0 | Machined, slight tarnish | Propellers, shafts |
| Safety_Red | 150,30,26 | 0.6 | 0.0 | - | Lockers, lifebuoys (orange-red), hose boxes |
| Anchor_Black | 28,28,30 | 0.7 | 0.3 | Chipped paint, rust at the flukes | Anchors, chains, capstans, fairlead rims |
| Railing (alpha-tested) | 120,126,132 | 0.6 | 0.3 | Three-bar rails and mesh nets | Deck edges, platforms, flight deck nets |

**Weathering (kept light: a ship in service, as ref17, not a wreck):**
- Rust streaks running down from every fairlead, scupper, freeing slot, anchor pocket and the stem anchor;
  0.5 to 2.5 m long, narrow, orange-brown, strongest at the bow.
- Dark vertical water streaks under deck edges, array-face frames and louvres; soot fan on the mast aft face and
  the Type 517 tower from the exhausts.
- Salt fade and slight lightening on the bow flare and along the waterline; chipped red showing grey primer at
  the stem and bulb.
- Baked AO in corners, under platforms and inside the anchor pockets and hangar.

## 6. Unsure

1. **Draught.** The renders give keel Z -5.2; no figure was given in the ask. The bulb reaches Z -5.8.
2. **Waterline half-breadths** and all section shapes below the knuckle: no body plan or bow-on view exists.
3. **Where the knuckle ends forward** (taken as fading into the bulwark top near Y +66).
4. **Hangar door and upper tier in X.** ref8 reads as centred, perhaps 0.5 m to port; ref16 (a display model)
   puts the opening hard against one side. The renders were followed.
5. **Hangar door size** (5.5 x 6.4 m) and interior length: from one perspective view, +/-0.5 m.
6. **Torpedo tubes.** ref13 labels them near the stern but no ref shows them. The side door at Y -66 to -70
   is assumed to be theirs; it could instead be an accommodation or stores door.
7. **Boat bay** contents: only closed shutters are shown.
8. **Forward VLS hatch grouping** (two 4 x 4 groups vs. the plain 8 x 4 grid drawn in ref12 and ref13).
9. **CIWS type.** The refs show the 7-barrel Type 730 with a separate radar/optical head (ref13 and ref14 say
   730 / 30 mm); the socket uses the existing type1130 module as the ask lists.
10. **Anchors.** The renders show a pocket on both sides plus a stem anchor; the photo (ref17) confirms only the
    port pocket and the stem anchor.
11. **Deck height of the foredeck** behind the bulwark (6.8 to 7.6): the deck itself is hidden in profile.
12. **Upper-deck width items**: half-widths of the uptake house, funnel and aft radar house (4.3 to 5.5) are
    read from oblique views (ref6, ref11), +/-0.5 m.
13. **Transom door sizes and positions**: from ref8 only, +/-0.3 m.
14. **Small mast fittings**: count and type of the domes and horns on the mast platforms are indicative.
15. **Flight deck "172"**: clear in ref1 and ref5; exact size and whether it also appears forward are not.
