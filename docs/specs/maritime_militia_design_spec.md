# Sansha maritime militia fishing vessel (FT-18, Qiong San Sha Yu 00310) design spec

Authority: `docs/reference/maritime_militia/ref1_qiongsanshayu00310_stbd.jpg` (primary, the exact ship) and
`ref2_fishing_fleet_bows.jpg` (secondary: ordinary Chinese steel trawlers, used only for bow flare, livery and
lettering placement). Scope: the ship model only. No weapons or sensor implementation; water cannons and
other separately generated items are empty sockets (section 6). No bridge interior, no consoles.

Tags: **[P]** published, **[E]** estimated from the refs, **[I]** inferred from comparable vessels (not visible
in the refs). A tag at the head of a table or paragraph covers every number in it unless a cell says otherwise.

> **Build notes (thread, 2026-12-09 PT), these override the text below:**
> - ref1 shows the **port** side (bow at image left), not starboard. Everything marked "starboard, seen" is built on port
>   (`SEEN = -1` in the builders); the inferred side is starboard.
> - A camera fitted to six points of ref1 (stem head, stern top, both waterline ends, both mast tops; residuals under 25 px)
>   moved a few positions the linear px-to-metre reading got wrong: tyre fenders at Y +15.0, +7.5, -4.6, -12.4, -19.8;
>   wheelhouse front Y -3.4; funnels Y -16.4; funnel deck Z 7.45; crane boom stowed at 10 degrees; fleet lettering Y 22.5 to 18.0.
> - Hatch 2 moved from Y -1.5 (under the veranda, its lid hit it) to +6.6; both lids hinge on the starboard edge, away from the boom.
> - Sockets kept: water cannons (mast, bridge P/S, bow), bridge searchlight, workboat (moved to starboard, the unseen side).
>   Dropped: `DeckLoad_Fwd` and the crew MG seats (Takeru asked for no weapons).
> - Lettering: the fleet prefix "琼三沙渔" is baked (fixed for the whole Sansha fleet); the hull number comes from the ship
>   registry at runtime (style `pafmm`). Both sides read from the bow.

## 0. Conventions, method, uncertainty

- Metres. +Y bow, +X starboard, +Z up. Z = 0 design waterline, Y = 0 midships. Headings are degrees
  clockwise from the bow, seen from above.
- **Size used.** LOA 57.0 [P: ONI 2018 guide, type FT-18, hull series 00300, 55 to 59 m; 57 is the middle].
  Stem head Y = +28.5, transom top Y = -28.5. Beam 9.0 [I], draught 3.6 [I], light-to-load displacement about
  750 t [I]. No beam, draught or tonnage is published. They come from comparable 55-60 m Chinese steel
  fishery support / refrigerated fish-carrier vessels and large steel light-seiners (L/B 6.2 to 6.6,
  draught 3.4 to 3.8). AMTI: purpose-built, state-funded, operated by Sansha Fisheries Development Co. [P].
- **Which side each ref shows.** ref1: starboard broadside from about 25 to 30 degrees ahead of the beam,
  camera well above deck level (telephoto, slight look-down). It shows the starboard shell, the starboard
  and (obliquely) the forward faces of the superstructure, and no deck or roof from above. ref2: other ships, from
  ahead and above; both bows of several trawlers.
- **Not visible in any ref, so [I] throughout:** the port side (mirrored from starboard unless stated), the
  stern and transom, the aft deck, every deck seen from above (well deck layout, hatches, roof layouts), and
  the whole underwater body. Inference source: the vessel types named above, plus general Chinese steel
  trawler practice for stern, rudder and propeller.
- **How measured.** ref1 is 1900 x 1069 px. Hull spans x = 80 (stem head) to x = 1895 (stern, 5 px from the
  image edge, so the stern may be cropped by up to about 1 m). Lengthwise: 1815 px / 57 m = 31.8 px per
  ship-metre, so Y = 28.5 - (x - 80) / 31.8. Heights: about 35 px/m amidships (37 at the bow, 33 at the stern,
  because the bow is nearer), checked against a 1.0 m rail (35 px), a 1.9 m door (65 px) and truck-tyre
  fenders (45 px, 1.2 m). Waterline taken at y = 870 (bow), 850 (midships), 835 (stern); it is wave-covered.
- **Uncertainty.** Y positions +/-1.0 m (+/-1.5 m at the ends, perspective not removed). Heights +/-0.3 m.
  Every X (breadth) number is +/-0.5 m at best: ref1 gives almost no breadth information. Small fittings +/-0.5 m.
  Fix proportions against a same-angle render of ref1 before detailing.

## 1. Hull

**Form.** A steel, round-bilge (no chine) fishing-vessel hull with three levels in profile: a high
raised forecastle (front quarter), a long low well deck behind a solid bulwark (middle), and a full-breadth
deckhouse on the after 40% whose white sides rise flush from the blue shell [E]. Strongly raked straight stem,
about 45 degrees from vertical above water [E], with heavy bow flare (ref1, and ref2 for the flared, almost
clipper-like fishing bow). No bulbous bow [I]. The forecastle deck has a marked sheer, rising 0.9 m from the
break to the stem head [E]. The well deck is nearly flat, with a slight sheer rise aft [E]. The stern is a
shallow raked transom with large-radius rounded quarters and its lower edge just above the waterline; the
bottom rises in a long buttock run from Y = -18 [I, Chinese steel trawler practice; ref1 shows only the
rounded starboard quarter in profile]. Parallel midbody from Y = -12 to +6 with near-vertical sides, bilge
radius 1.2 [I], flat of bottom with 0.25 rise of floor [I].

**Station table.** hb = half-breadth. Waterline and keel columns are [I]; deck-edge hb is [I] (scaled to the
inferred 9.0 beam); Z columns and Y of features are [E]. "Shell top" is the top of the side plating (bulwark
top, or forecastle deck edge where there are open rails).

| # | Y | hb at WL | hb at deck edge | Deck Z | Shell top Z | Keel/profile Z | Notes |
|---|---|---|---|---|---|---|---|
| 1 | -28.5 | 0 (above water) | 3.60 | 1.7 | 2.7 | +0.5 | Transom top. Transom rakes 12 deg; its foot is at Y = -27.8, Z = +0.5. Corner radius 1.2 in plan |
| 2 | -26.0 | 3.00 | 4.00 | 1.6 | 2.6 | -0.5 | Aft mooring deck. Buttock run |
| 3 | -22.0 | 3.80 | 4.35 | 1.5 | 4.3 (house side) | -1.9 | Skeg and rudders below (appendages) |
| 4 | -18.0 | 4.20 | 4.50 | 1.4 | 4.3 | -3.2 | Start of buttock rise |
| 5 | -12.0 | 4.40 | 4.50 | 1.3 | 4.3 | -3.6 | Parallel midbody starts |
| 6 | -6.0 | 4.45 | 4.50 | 1.3 | 4.3 | -3.6 | House front is at Y = -5.0; forward of it shell top = 2.2 |
| 7 | 0 | 4.45 | 4.50 | 1.3 | 2.2 | -3.6 | Midships, well deck |
| 8 | +6.0 | 4.35 | 4.50 | 1.3 | 2.2 | -3.6 | Parallel midbody ends |
| 9 | +11.0 | 3.95 | 4.40 | 1.35 | 2.25 | -3.6 | |
| 10 | +14.7 | 3.40 | 4.20 | 1.4 aft / 4.0 fwd | 2.3 aft / 4.0 fwd | -3.6 | Forecastle break. Bulwark top climbs to the forecastle edge in a 1.2 m long S-curve |
| 11 | +18.0 | 2.60 | 3.75 | 4.2 | 4.2 | -3.5 | Foremast at Y = +18.6 |
| 12 | +21.0 | 1.70 | 3.10 | 4.4 | 4.4 | -2.3 | Forefoot curve (radius about 4) |
| 13 | +23.5 | 0.10 | 2.40 | 4.6 | 4.6 | 0.0 | Stem crosses the waterline here |
| 14 | +26.0 | 0 (above water) | 1.50 | 4.8 | 4.8 | +2.5 | Stem bar |
| 15 | +28.5 | 0 | 0.25 | 5.0 | 5.0 | +5.0 | Stem head, rounded soft-nose plate 0.5 wide |

- **Stem.** Straight from (Y +23.5, Z 0) to (Y +28.5, Z 5.0) [E], half-round stem bar 0.2 wide. Below water it
  curves through the forefoot to the keel at Y = +19 [I].
- **Sheer.** Forecastle deck edge 4.0 at the break to 5.0 at the stem [E]. Well-deck bulwark top 2.2 from
  Y = -5 to +11, 2.3 at the break [E]. Aft, the blue paint edge continues the bulwark line along the house
  side at Z = 2.2, rising to 2.7 at the transom [E].
- **Forecastle.** Y = +14.7 to +28.5, deck 2.7 above the well deck [E]. No solid bulwark: open three-bar rails
  1.0 high stand on the deck edge all round [E]. A half-round knuckle moulding 0.12 deep runs along the
  shell 0.55 below the deck edge from the stem to the break [E]. The break bulkhead (facing aft) has one
  centreline weathertight door 0.7 x 1.7 and two portholes [I].
- **Bulwarks.** Solid, 0.9 high, 8 mm plate look, with a 0.15 flat capping rail, Y = -5.0 to +14.7 [E]. Inside
  face: triangular stays every 1.2 m [I]. Freeing ports: 9 per side, rectangles 0.45 x 0.25 with a hinged
  flap, lower edge at deck level (Z = 1.3), evenly spaced from Y = -3 to +13 [E, count +/-2]. Aft mooring deck:
  bulwark 1.0 high around the stern with two closed fairleads per quarter [I].
- **Hull-side fender frame** [E] (a strong identifying feature, starboard seen, port mirrored [I]): welded
  box-section belting standing 0.15 proud of the shell. Forward panel Y = +15.7 to +20.6: horizontal bars at
  Z = 2.2 and Z = 0.5 joined by 4 vertical bars. After panel Y = +8.2 to +15.1: horizontal bars at Z = 1.2 and
  Z = 0.2 joined by 3 vertical bars. From the after panel a single half-round rubbing strake continues aft at
  Z = 1.2 to Y = -27 [E].
- **Bow thruster** [E]: a white circled-cross thruster mark 0.6 in diameter is painted at Y = +17.5, Z = 1.1 on
  the starboard bow, so there is a tunnel below it: 1.0 diameter, centre Y = +17.5, Z = -2.0, with a 5-bar grid [I].
- **Hawse and anchors.** Starboard: recessed oval hawse pocket 1.1 x 0.8 at Y = +22.7, Z = 2.2, holding a
  black stockless (Hall) anchor about 1.2 across the flukes [E]. Port mirrored [I]. A black tyre mat or bow
  pudding hangs over the stem head, 0.8 across, Z = 4.0 to 4.8 [E].
- **Appendages** [I, twin funnels in ref1 suggest twin engines]: twin screws on open shafts with single
  V-brackets; four-blade propellers 1.9 diameter, hubs at X = +/-1.9, Y = -24.0, Z = -2.4. Twin spade rudders
  1.3 chord x 1.9 high, stocks at X = +/-1.9, Y = -26.0. Centreline skeg 0.25 thick from Y = -12 fading out at
  Y = -22. Bar keel 0.15 x 0.2. Bilge keels 0.3 deep from Y = -10 to +8 at the turn of the bilge. Four zinc
  anode blocks per side aft, sea-chest grilles (0.6 x 0.4) at Y = -8 each side.

## 2. Superstructure

All Y, Z are [E] from ref1. All X are [I] except where marked. Port side mirrors starboard [I]. Walls have
0.05 radius corners in plan; every roof edge has a 0.1 coaming lip. Layout source for unseen faces:
Chinese fishery support vessels and Fisheries Law Enforcement cutters of this size.

| Block | Named form | Y extent | X extent | Z extent | Notes |
|---|---|---|---|---|---|
| A | Main deckhouse (lower tier) | -25.0 to -5.0 | full breadth, side flush with the shell (hb 4.5, tapering to 4.15 at Y = -25) | 1.3 to 4.3 | White above the blue line at Z = 2.2 to 2.7. Front wall is sheltered under B |
| B | Boat deck with forward veranda | -25.5 to +1.3 | +/-4.5 aft of Y = -5; veranda +/-3.6 | plate 4.2 to 4.3 | Veranda overhangs the well deck 6.3 m forward of A on 4 pipe stanchions (0.12 dia) at Y = +1.0 and -2.0, X = +/-3.4. Rails all round |
| C | Wheelhouse block (tall, bridge windows high up) | -13.0 to -2.0 | +/-3.6 | 4.3 to 8.2 | Roof brow overhangs the front 0.6 and the sides 0.15, 0.2 thick |
| D | After accommodation block | -24.5 to -13.0 | +/-3.6 | 4.3 to 6.9 | Its roof is the funnel deck. C steps down to D with a 45 degree chamfer 1.0 long at Y = -13 |
| E | Compass deck (roof of C) | -13.0 to -2.6 | +/-3.75 | 8.2 | Rails all round; carries the main mast, three covered mounts and whip aerials |
| F | Funnel deck (roof of D) | -24.5 to -13.0 | +/-3.6 | 6.9 | Rails around the after 5 m (Y = -19.5 to -24.5) and both sides |

**Side walkways** [E]: the boat deck runs 0.9 wide outboard of C and D on each side, from Y = -2.0 to -25.5,
with rails on the outboard edge and a 2 m rail return across the stern end.

**Windows and ports** (glass is opaque dark, inset 0.04, with a 0.05 white frame; counts are per side).
- C front [E]: one row of 5 windows, each 1.0 wide x 0.9 high, 0.3 mullions, sill Z = 6.5, head Z = 7.4. The
  window band leans forward 8 degrees (top forward) under the brow. Wipers on the 3 centre panes [I].
- C side [E]: 2 windows 0.75 x 0.9 at Y = -6.2 and -7.6, sill Z = 6.5; one small window 0.35 x 0.6 at Y = -10.3,
  Z = 5.6 to 6.2. C rear [I]: 2 windows 0.75 x 0.9 looking aft over D.
- D side [E]: 2 round-cornered windows 0.4 x 0.7 at Y = -15.5 and -22.0, centre Z = 5.7.
- A side [E]: 7 round portholes 0.35 diameter with a 0.05 raised rim, centre Z = 3.2, at
  Y = -7.5, -9.5, -12.5, -15.0, -17.5, -21.0, -23.5 (+/-1 m each). A aft wall [I]: 2 portholes and one door.

**Doors** (weathertight steel, 0.7 x 1.8, 0.15 sill, six dogs, lever handle; modelled closed).
- A front wall [E]: one door at X = +1.2, plus a red fire-hose cabinet 0.7 x 0.7 at X = +2.6, Z = 2.3 to 3.0. Port
  half [I]: a second door at X = -1.2.
- C side [E]: one door each side at Y = -9.3, sill at Z = 4.45, with a 0.9 x 0.4 drip canopy above it and a
  grey air-conditioner box (0.6 x 0.4 x 0.35) on a bracket at Y = -10.9, Z = 5.4.
- D side [I]: one door each side at Y = -18.5. A aft wall [I]: one door at X = 0 onto the mooring deck.

**Ladders and stairs.**
- Inclined ladder, starboard [E]: from the well deck (Y = +0.6, Z = 1.3) up and aft to the veranda
  (Y = -0.9, Z = 4.3) at X = +2.9, 0.65 wide, 10 treads, handrails both sides. Port: none [I].
- Inclined ladder boat deck to compass deck, port side aft of C at Y = -13 to -11.5 [I].
- Vertical ladder boat deck to funnel deck on the aft wall of D, X = -2.0 [I].
- Vertical ladder up the main mast (section 3). Crane access ladder (section 3).

**Railings** [E]: 1.0 high, three horizontal bars (top bar 0.042 tube, two 0.027 bars), stanchions every 1.5,
white. On the veranda front and the compass deck front the lower half is closed with white canvas dodgers
or plate (model as a thin panel 0.55 high between stanchions).

**Fittings on the house** [E unless tagged]: red fire-main pipes 0.08 diameter running vertically up A and C
at Y = -9.6 and -16.5 with a horizontal run at Z = 4.25 under the boat deck edge (the thin red line in ref1);
red fire box 0.6 x 0.6 on D at Y = -12.6, Z = 4.6; lifebuoy ring (orange-red, 0.75 diameter) on the walkway
rail at Y = -22.7; two orange life-float or lifebuoy-light racks 0.9 x 0.8 x 0.4 on the veranda rail corners
at Y = +0.8 (X = +3.6) and Y = -5.0 (X = +3.7); blue name board 2.2 x 0.55 with white characters on the
compass deck rail each side, Y = -10.5 to -12.7, Z = 8.5 to 9.05 (the text is runtime, see 7).

## 3. Masts, crane, funnels, deck gear

**Foremast with gallows** [E] (white). A square-section post 0.35 x 0.35 on the forecastle centreline at
Y = +18.6, from Z = 4.2 to 10.6. On top: a light platform 1.3 x 1.3 at Z = 10.7 with a 0.9 rail cage, a
searchlight (0.4 diameter drum on a yoke) on its starboard after corner, and a 1.3 pole with the forward
masthead light. A vertical ladder runs up the after face. The gallows is a tubular frame (0.2 tube) in the
centreline plane: a horizontal arm leaves the post at Z = 7.6, runs forward to Y = +22.2, turns down through
a 0.5 radius bend and lands on the deck at Y = +22.7; a straight diagonal brace runs from the arm at
Y = +21.5 up to the post at Z = 10.0. Two hanging blocks under the arm [I]. No moving boom is visible; treat
the frame as fixed.

**Forecastle gear.** Anchor windlass, painted the same blue as the hull [E]: twin gypsies and two warping
drums on a common shaft, 3.4 wide (X) x 1.8 long, 1.2 high, centred at Y = +20.5; chain runs to two
spurling pipes and two hawse pipes [I]. White items on the rail line at Y = +26.6 and +23.4, starboard [E]:
model as two mooring bitts under white canvas covers, 0.6 diameter x 0.9 high; mirrored to port [I].
Panama fairlead at the stem head [I]. A 0.8 flagstaff (jackstaff) at the stem head, 2.0 high [E].

**Well deck** (Y = -5 to +14.7) [I except the crane]. Two fish-hold hatches on the centreline with 0.6
coamings and hinged steel lids: 3.0 x 3.0 at Y = +10.5 and 3.0 x 3.0 at Y = -1.5. Four mooring bitts, two
mushroom vents (0.4 diameter) by the forecastle break, a fire hydrant with red hose reel each side at
Y = +13.5, and scuppers. This deck is the main site for separately generated deck loads (socket in 6).

**Deck crane** [E] (the "knuckle crane", pale blue-white boom, grey base). Pedestal: a round column 0.9
diameter from the well deck to Z = 4.9 at Y = +4.3; X = +1.5 [I, the ref cannot show X]. A caged vertical
access ladder and a 1.0 x 0.8 operator platform with rail on its after side at Z = 4.4. Slewing head (cast
housing 1.0 x 0.9 x 0.9, under a grey canvas cover in ref1) with the boom pivot at Z = 5.4. Boom: a
box-section stiff boom 0.38 x 0.30 at the root tapering to 0.25 x 0.22, 6.8 long, with a telescoping inner
section (stowed retracted), a hook block at the tip, and one luffing hydraulic cylinder (0.16 barrel, 0.09
rod) from the head 0.9 below the pivot to the boom 2.4 out. Stowed as in ref1: pointing forward (000),
raised 18 degrees, tip at about Y = +10.8, Z = 7.5.

**Main mast** [E] (white lattice tower, the tallest thing on the ship). Four-legged tapered lattice on the
compass deck, centre Y = -7.5, X = 0. Leg spread 2.8 (Y) x 2.2 (X) at Z = 8.2, tapering to 0.8 x 0.8 at
Z = 15.8. Legs 0.14 tube; horizontal rings at Z = 10.0, 11.8, 13.4, 14.8 with single diagonals per bay
(0.07 tube). Up the middle: a vertical ladder and a red fire-main riser pipe 0.12 diameter that feeds the
mast-top monitor (clearly red in ref1).
- Radar platform at Z = 12.8: 2.6 long x 1.6 wide, projecting forward of the mast (Y = -7.0 to -4.4), rail 0.9,
  carrying the navigation radar (slotted-waveguide bar 1.8 long on a 0.45 gearbox pedestal, see 5).
- Yardarm at Z = 14.2: a 0.09 tube 4.4 long athwartships with signal halyard blocks, two navigation light
  brackets, and a small dome antenna (0.35) on the starboard end [I for the dome].
- Mast-top monitor platform at Z = 16.0: 1.8 x 1.6 plate with a 1.0 rail, a white floodlight box on its
  forward port corner. The water cannon socket sits on its centre (section 6).
- Pole topmast 0.1 diameter on the after edge of the platform (Y = -8.4) from Z = 16.0 to 18.7 with an
  all-round light and the ensign gaff. Red national flag here (ref2 shows them on every boat) [I].
- Whip aerials (0.03 diameter, modelled as tapered rods) [E]: 3.5 long at (X +3.4, Y = -4.0) on the compass deck
  rail; 4.0 long at Y = -11.7; 6.5 long at Y = -15.8 on the funnel deck; 3.0 long at Y = -23.0. Mirror two to port [I].

**Compass deck covered mounts** [E]. Three pedestal-mounted items under grey canvas covers stand along the
forward rail of the compass deck at Z = 8.2, roughly 0.7 wide x 1.4 high: about (X +2.6, Y = -3.6),
(X 0, Y = -5.6) and (X -2.6, Y = -3.6) [X is I]. What is under the covers cannot be seen. This spec treats
the two outboard ones as water cannon sockets and the centre one as a searchlight socket (section 6); the
ship itself models only a 0.45 diameter x 0.5 flanged pedestal at each.

**Funnels** [E]. Twin funnels side by side on the funnel deck, centres X = +/-2.5 [I], Y = -15.0. Each is a
rectangular casing 2.6 long x 1.5 wide with 0.15 radius corners, Z = 6.9 to 10.3. Each has an extended top
cap: a thin plate that overhangs 0.5 forward and slopes up aft from Z = 10.2 to 10.7. Forward face: a
full-height grey louvred intake grille (louvres in the normal map, with a modelled frame). On top, one
exhaust pipe 0.45 diameter rising 0.7 and bending aft through 90 degrees into a mitred gooseneck outlet
(top at Z = 11.4), soot-blackened at the lip. Between the funnels: a grey axial vent fan housing (0.9
diameter drum on a box), a white liferaft canister (0.6 diameter x 1.2) in a cradle on each side at
Y = -17.5 [E starboard, I port], and a small storage locker.

**Fenders** [E]. Black truck tyres (1.2 diameter, 0.35 wide, modelled as real tyres with a rounded
shoulder, hung on two rope or chain legs from the bulwark cap). Starboard, hub centres: Y = +12.2 (Z 0.9),
+4.2 (Z 0.9), -7.9 (Z 0.6, half awash), -15.0 (Z 0.7), -21.8 (Z 1.1). Port mirrored [I]. Ref2 shows the same
habit on ordinary trawlers.

**Aft mooring deck** (Y = -28.5 to -25.0) [I]: a horizontal mooring capstan (0.5 drum) on the centreline, two
pairs of bitts, a stern-light post, and a rope coil. No stern ramp, no trawl gallows, no net drum: ref1
shows none above the bulwark line, and these vessels carry little real fishing gear.

**Boats** [I]: none is visible on the starboard side. An optional small workboat on the port side of the
funnel deck is a socket (section 6), not ship geometry.

## 4. Materials (real textures; detail in normal and roughness maps)

Sunlit colours above about 160 sRGB clip to white in this game, so every base colour below keeps all
channels at or under 160. ref1 is overexposed (sunlit blue reads 76,157,228; shaded blue 6,50,122; whites
are burnt out at 255), so the paint colours are the estimated true albedo between those, not raw samples.

| Material | sRGB base | Rough / metal | Texture and wear |
|---|---|---|---|
| Hull blue (shell, bulwarks, windlass) [E] | 30, 92, 158 | 0.50 / 0 | Bright mid "fishing-fleet blue" gloss marine enamel over visibly wavy plating: weld seams every 2.4 m and frame "starving" in the normal map. Scuffed and chalky along the fender frame and at tyre contact rings (grey-black rub marks 45,48,55). Rust weeps (120,62,36) below freeing ports, hawse pocket, scuppers and fender-frame welds. Roller-painted patches in a slightly different blue |
| Boot-top and antifouling [E above water, I below] | 92, 40, 34 | 0.75 / 0 | Red-oxide antifouling from the keel to Z = +0.25, no separate boot-top stripe. Brown-green slime band and salt line within 0.3 of the waterline |
| Superstructure white [E] | 156, 156, 150 | 0.45 / 0 | Reads as white under the game sun without clipping. Gloss enamel with faint grey rain streaks below window sills, deck edges and porthole rims; rust pinpoints at rail stanchion feet and door dogs. Soot greying on the after faces of the funnels and on the mast above them |
| Fender frame highlight [E] | 36, 104, 160 | 0.45 / 0 | Same paint as the hull, slightly lighter from wear; bare steel and rust on outer corners |
| Decks, steel (well deck, forecastle, mooring deck) [I] | 84, 50, 42 | 0.85 / 0 | Red-oxide deck paint, worn to grey steel and rust on walk lines and under the crane; welded tread dots near ladders; puddle stains |
| Decks, upper (boat, compass, funnel decks) [I] | 58, 96, 78 | 0.80 / 0 | Green non-skid deck paint common on Chinese fishery vessels, faded |
| Hatch lids [I] | 58, 96, 78 | 0.75 / 0 | Green, with grey canvas-strap marks and rust at hinges |
| Glass [E] | 16, 20, 24 | 0.08 / 0 | Opaque, faint blue-green reflection |
| Crane boom [E] | 142, 152, 160 | 0.45 / 0 | Pale blue-white enamel, hydraulic oil stains near the cylinder, chrome rod (150,150,150, metal 1, rough 0.2) |
| Canvas covers [E] | 96, 98, 92 | 0.90 / 0 | Grey-green weathered tarpaulin with lashing lines in the normal map |
| Funnel grille and vent fan [E] | 120, 124, 126 | 0.60 / 0.3 | Galvanised grey, louvre normal map, soot at the top |
| Exhaust pipes [E] | 150, 150, 146 body; 30, 28, 26 lip | 0.55 / 0.5 | Heat-tinted, soot-black outlet |
| Safety red (fire main, cabinets, hydrants; the monitors are modules) [E] | 158, 34, 28 | 0.45 / 0 | Glossy, chipped at flanges |
| Safety orange (lifebuoys, float racks) [E] | 160, 72, 26 | 0.60 / 0 | Sun-faded, white reflective tape bands |
| Tyres and black fittings [E] | 22, 22, 24 | 0.85 / 0 | Old truck tyres: tread and sidewall lettering in the normal map, salt-grey bloom on the lower half. Anchors and bitts: black paint with rust (110,60,40) |
| Rope [E] | 150, 138, 104 | 0.95 / 0 | Tan polypropylene tyre lanyards and mooring coils |
| Propellers [I] | 150, 120, 60 | 0.35 / 1.0 | Bronze |

Weathering level: a fairly new, state-funded ship in working use. Cleaner than the trawlers in ref2, but with
real scuffing along the sides (these ships shoulder other vessels). Texture sets: hull (both sides laid out
separately so port and starboard wear differ), decks, superstructure, details; 1024 each (2048 for the hull),
BC7, baked AO on UV2.

## 5. Moving parts

Each is a 0-1 control, origin on its real axis, named per `ships/ModelRig.cs`. Limits go in the class settings
file. All must pass a full-range sweep with no new intersections.

| Control | Pivot (X, Y, Z) | Axis | Range (0 to 1) | Notes |
|---|---|---|---|---|
| `Crane_Train` | (+1.5, +4.3, 4.9) [E, X is I] | Z | -150 to +150 deg, 0.5 = boom forward (stowed) | Stops keep the boom off the veranda rails (top Z = 5.3) directly aft |
| `Crane_Elev` | (+1.5, +4.6, 5.4) [E] | athwartship axis of the head | 0 to 70 deg above horizontal; stowed 18 deg (0.26) | Luff cylinder body and rod track the boom (two child pivots, aim constraint baked to the control) |
| `Crane_Ext` | boom axis | slide | 0 to 2.6 m extension [I] | Inner box section |
| `NavRadar_Rot` | (0, -5.4, 13.3) [E] | Z | 0 to 360 deg, continuous | Bar scanner on the radar platform. Visual only |
| `Searchlight_Fwd_Train` | (+0.5, +18.2, 11.0) [E] | Z | -120 to +120 deg | Foremast platform searchlight; `Searchlight_Fwd_Elev` -20 to +45 deg on its yoke |
| `Hatch_1_Door`, `Hatch_2_Door` | port coaming edge of each hold hatch, Z = 1.9 [I] | Y | 0 to 85 deg open to port | Lids are one piece each. Hold interior: a dark recess 1.5 deep with a fish-crate texture, nothing more |
| `Rudder_P_Rot`, `Rudder_S_Rot` | (-/+1.9, -26.0, -1.2) [I] | Z | -35 to +35 deg, 0.5 = amidships | |
| `Prop_P_Rot`, `Prop_S_Rot` | (-/+1.9, -24.0, -2.4) [I] | shaft axis (3 deg down aft) | continuous | Outward turning |

Fixed, not rigged: the foremast gallows (no boom seen), doors (closed), anchors (housed), tyre fenders.
`Exhaust_P`, `Exhaust_S` effect empties at the gooseneck outlets (-/+2.5, -13.6, 11.2), pointing aft.

## 6. Modular mount sockets

Each socket is an empty at the base centre on its seat, +Y of the empty along the stowed heading, +Z up. The
ship models the seat (flanged pedestal or deck ring) and the red supply pipe up to it; the module brings
everything above the flange. All kinds are NEW (to be generated as their own models) unless noted.

| Socket | Kind | X | Y | Z | Stowed heading | Base dia | Seen or inferred |
|---|---|---|---|---|---|---|---|
| `WaterCannon_Mast` | `water_cannon_monitor` | 0 | -7.6 | 16.05 | 000 | 0.50 | **Seen** [E]: the red monitor on the mast-top platform in ref1 (trained aft and elevated about 20 deg in the photo; barrel about 1.6 long, top at Z 17.7). Module should stay inside a 1.0 radius swing circle to clear the rail |
| `WaterCannon_Bridge_S` | `water_cannon_monitor` | +2.6 | -3.6 | 8.70 | 000 | 0.45 | Covered mount **seen** [E]; that it is a monitor is **inferred** [I] (FLEC/CCG cutters and Sansha militia boats carry bridge-top monitors) |
| `WaterCannon_Bridge_P` | `water_cannon_monitor` | -2.6 | -3.6 | 8.70 | 000 | 0.45 | As above, port. Mount seen as a third covered shape, position [I] |
| `WaterCannon_Bow` | `water_cannon_monitor` | 0 | +24.8 | 4.75 | 000 | 0.50 | **Inferred** [I]: not in ref1. A forecastle monitor on a 1.0 high pedestal is common on Chinese fishery enforcement and newer militia hulls. Ship models only a deck ring here; leave empty if unwanted |
| `Searchlight_Bridge` | `searchlight_large` | 0 | -5.6 | 8.70 | 000 | 0.45 | Covered mount **seen** [E]; identity **inferred** [I] |
| `DeckLoad_Fwd` | `deck_cargo_small` | 0 | +6.5 | 1.30 | 000 | 4.0 x 3.0 pad | **Inferred** [I]: clear well-deck area between the hatches for nets, crates, fuel drums or buoys generated separately |
| `Workboat` | `workboat_small` | -2.4 | -21.5 | 6.90 | 180 | 4.5 x 1.8 cradle | **Inferred** [I]: port side of the funnel deck, a 4.5 m skiff or RHIB in chocks. Not visible from starboard |
| `CrewMG_S`, `CrewMG_P` | `crew_mg` (existing) | +/-3.3 | -1.0 | 4.30 | 090 / 270 | 0.25 | **Inferred** [I], optional, empty by default: pintle seats on the veranda corners. Reports say these hulls have small-arms stores; nothing is visible in ref1 and the owner asked for no weapons, so the ship models only a blanked socket plate |

Module notes for `water_cannon_monitor` (for whoever generates it, not part of this build): red fire monitor,
flanged riser, swivel elbow pair, tapered barrel 1.4 to 1.7 long with a nozzle, handwheel or tiller bar,
`X_Train` / `X_Elev` / `X_Muzzle` pivots. One model serves all four sockets.

## 7. Markings (layout only; the game paints text at runtime from its registry)

Do not bake any lettering into the textures. Leave the paint clean and flat in these zones and provide the
UV-contiguous areas below. Zones for `ships/markings/classes/*.tres`:

| Mark | Side | Station (Y) | Height | Char h | Max w | Style | Conf. |
|---|---|---|---|---|---|---|---|
| Hull name "琼三沙渔00310" | Starboard bow [E] | +15.4 to +20.5 (centre +17.9) | centre Z = 3.0, between the knuckle moulding (above) and the fender-frame top bar (below); baseline parallel to the sheer (rises about 3 deg forward) | 0.85 | 5.1 | White, bold; 4 hanzi then 5 numerals in slanted italics; first character at the forward end, so it reads bow to stern | H |
| Hull name | Port bow [I, ref2 shows both bows lettered on every boat] | same | same | 0.85 | 5.1 | Same; reads left to right, so the first character is at the after end (stern to bow) | M |
| Thruster mark | Both bows [E stbd, I port] | +17.5 | Z = 1.1 | 0.6 dia | - | White circled cross. Fixed symbol: this one may be baked | H |
| Name board | Compass deck rail, both sides [E] | -10.5 to -12.7 | Z = 8.5 to 9.05 | 0.35 | 2.0 | White on a blue board (the board is geometry, text runtime) | M |
| Port of registry / name | Transom [I] | centre | Z = 1.9 | 0.45 | 3.5 | White on blue | L |
| Draught marks | Stem and stern, both sides [I] | - | Z = -0.5 to +1.5 | 0.1 | - | White numerals; may be baked | L |

The curved, flared bow plating in the hull-name zone needs a low-distortion UV patch about 5.4 x 1.1 m per side.

## 8. LOD and performance budget

| LOD | Range | Triangles | Content |
|---|---|---|---|
| LOD0 | 0 to 350 m | 15k target, 18k maximum (without socket modules) | Everything in this spec |
| Fine parts (`Fine_*`) | hidden past 350 m, no sun shadows, out of reflections | about 5k of the above | Rails, ladders, whips, pipes, tyre lanyards, freeing-port flaps, bitts, lights, wipers, door dogs, anodes |
| `MaritimeMilitia_Far` | past 900 m | 1.5k | Hull with forecastle step and bulwark, blocks A, C, D as three solids, twin funnels, crane boom, foremast with gallows, main mast as a tapered 4-sided tower with an alpha lattice texture, tyres as dark decals; one 512 atlas |

LOD0 allocation: hull and appendages 3.5k; superstructure blocks, windows and brow 2.5k; funnels and
exhausts 0.8k; main mast lattice and platforms 2.2k (legs 6-sided, bracing 4-sided); foremast and gallows
0.6k; crane 0.9k; windlass and deck gear 1.2k; 10 tyres 0.8k; rails 1.5k (top bar as geometry, lower bars as
alpha-tested strips); everything else 1.0k. Round forms (tyres, exhaust goosenecks, pedestals, gallows bend)
get 12 to 16 segments with smooth shading.

**Five features a player must recognise at RTS range:**
1. Bright blue hull, all-white deckhouse on the after 40%, long low well deck in the middle.
2. High flared forecastle with a 45 degree raked stem, white hull name on the bow.
3. White foremast with the tubular gallows frame leaning forward of it.
4. Tall white lattice main mast on the wheelhouse with the red water cannon on its top platform.
5. Twin white funnels with gooseneck exhausts, the pale crane boom amidships, and black tyre fenders along the side.

## 9. Open questions and uncertain items (one number to change for each)

1. **Length.** Published range is 55 to 59; 57.0 used. Change: uniform scale factor (55/57 = 0.965 to 59/57 = 1.035).
2. **Beam** is inferred. Change: max half-breadth 4.5 (plausible range 4.2 to 4.8); scale all X by the same ratio.
3. **Draught** is inferred. Change: keel Z = -3.6 (range -3.3 to -4.0).
4. **Stern cropped?** The stern is 5 px from the edge of ref1. If cropped, the aft mooring deck is longer. Change: transom Y = -28.5 to -29.5 and shift everything else +0.5 (scale stays).
5. **Deckhouse full breadth or inset?** ref1 shows white wall rising straight from the blue with no doors in the lower tier, read here as flush sides. If there is a side deck instead: block A half-width 4.5 to 3.7, and the bulwark continues aft.
6. **Funnels side by side or in tandem?** ref1 shows two casings about 3.5 m apart along the image. Side by side at X = +/-2.5 explains most of that from this camera angle; if a same-angle render shows them too close, change funnel Y to -13.5 (port) and -16.5 (starboard), or go fully tandem at X = 0.
7. **Wheelhouse front.** Read as a flat face with 5 windows. If the same-angle render shows it too narrow, the front is three-faceted: add 1.2 wide corner facets at 30 degrees (one number: facet width 0 to 1.2).
8. **Crane X.** Cannot be seen. Change: X = +1.5 (0 if a centreline crane suits the hatches better).
9. **Covered mounts on the compass deck.** Three seen; treated as two monitors and a searchlight. Change: the `kind` on each socket.
10. **Twin or single screw.** Inferred twin from the twin funnels. Change: propeller count 2 to 1 (centreline, 2.4 diameter, single rudder on the skeg).
11. **Hull blue.** The photo is overexposed. Change: base colour 30,92,158 (darker option 24,74,140, nearer the ref2 trawlers).
12. **Deck colours** are inferred (red-oxide well deck, green upper decks). Change: either base colour.
13. **Bow water cannon and workboat** are inferred sockets. Change: delete the socket.
14. **Well-deck height.** Freeing ports put the deck at Z = 1.3; the wave-covered waterline makes this +/-0.3. Change: well deck Z (bulwark top stays at deck + 0.9).
