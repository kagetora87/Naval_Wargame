# Type 072-III (Yuting I) tank landing ship, hull 939 Putuo Shan - design spec

Sources: 15 TurboSquid renders in `docs/reference/type072iii/turbosquid/` (third-party model painted 939; forms
and proportions only) and 13 real photos in `docs/reference/type072iii/photos/` (see the README there).
Sizes are scaled to the published ship: 119.5 m LOA, 16.4 m beam, 2.8 m draught, 4,800 t full load, 2 shafts,
10 tanks or 250 troops, 3 twin 37 mm (H/PJ-76F), Type 756 navigation radar, stern helideck with no hangar.
Units metres. +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships (Y -59.75 transom,
+59.75 stem tip). `hb` = half-breadth. Lengths along Y are good to about 1 m, heights to about 0.4 m.
[G] = guess (not measurable in any reference). Angles are in degrees.

Refs used most: render `005` and `0000-1` (true side views, scale 15.4 px/m), `010` / `011` (plan), `003`,
`004`, `008` (bow, stern); photo `01` (939 side, heights), `03` / `04` (stern door open), `09` / `10` / `11`
(bow doors open), `06` (deck plan), `12` (ONI profile).

**Rule used:** where renders and photos disagree the real ship wins (list in section 12); elsewhere the renders.

## 0. Layout in one paragraph

Shallow, flat-bottomed, full-bodied hull with a strongly raked LST bow that splits into two bow doors. Three
hull-top levels seen from the side: a raised forecastle (22 m long) with one gun and a pole foremast; a long,
low, open cargo deck (42 m) with two jib cranes at its aft end; then everything aft of amidships is one deck
higher: a full-beam 01 deck carried on a colonnade of raked pillars with big trapezoid openings in the hull
side, ending in the helideck at the transom. The superstructure sits at the forward end of that raised part:
gun deck with two guns abreast, three-tier bridge block with a white awning on top, plated tower mast, one
funnel with a black cap, two large boats in gooseneck davits abreast the funnel. A vehicle (tank) deck runs
the full length inside the hull just above the waterline, open to the bow ramp and to a stern door.

## 1. Hull

### 1.1 Deck levels (Z)

| Deck | Z | Where |
|---|---|---|
| Tank deck (vehicle deck) | 0.6 | Y -32 to +47 inside the hull; section 6 |
| Stern dock floor | 0.6 falling to 0.2 | Y -32 to -59.75 (0.8 degree slope down aft); section 8 |
| Main deck (cargo deck, gallery deck) | 5.1 | Whole length under the forecastle and under the 01 deck; open to the sky Y -5 to +37 |
| Forecastle deck | 7.4 at the break (Y +37) rising to 8.0 at the stem | Y +37 to +59.75 |
| 01 deck = gun deck = boat deck = helideck | 8.0 | Y -59.75 to -5, full beam |
| 02 deck | 10.6 | Y -25 to -9 |
| 03 deck (flying bridge, wheelhouse top) | 13.2 | Y -16.5 to -10 |
| Awning top | 15.0 | White canvas awning over the flying bridge |

Side view steps: down 2.3 m at Y +37 (forecastle to main deck, as a curved swoop in the side plating from
Y +37 to +31, photo `10`); up 2.9 m at Y -5 (main deck to 01 deck).

### 1.2 Station table

"Deck edge" is the top of the shell at that station (forecastle, main deck or 01 deck).

| Y | hb at waterline | hb at deck edge | Keel Z | Deck edge Z | Note |
|---|---|---|---|---|---|
| -59.75 | 6.9 | 7.5 | -0.3 | 8.0 | Transom; bottom edge 0.3 immersed |
| -54 | 7.3 | 7.7 | -1.0 | 8.0 | Buttock-flow run; shafts, brackets and rudders below |
| -48 | 7.7 | 7.9 | -1.8 | 8.0 | |
| -42 | 8.0 | 8.1 | -2.6 | 8.0 | Run starts (flat bottom ends) |
| -36 | 8.2 | 8.2 | -2.8 | 8.0 | Helideck forward edge at Y -37 |
| -20 to +20 | 8.2 | 8.2 | -2.8 | 8.0 aft of Y -5, 5.1 forward | Parallel midbody, wall-sided, flat bottom, bilge radius 1.2 |
| +28 | 7.9 | 8.2 | -2.8 | 5.1 | |
| +36 | 6.9 | 7.9 | -2.7 | 5.1 rising to 7.4 | Forecastle break at +37 |
| +42 | 5.3 | 7.2 | -2.3 | 7.5 | Hull number here |
| +46 | 4.0 | 6.5 | -1.7 | 7.6 | Bow door hinge line crosses the waterline at Y +46.5 |
| +50 | 2.2 | 5.4 | -0.9 | 7.75 | Bow doors |
| +53.25 | 0 | 4.4 | 0 | 7.85 | Stem at the waterline |
| +57 | - | 2.6 | stem at Z 4.5 | 7.95 | Overhang |
| +59.75 | - | 0 (tip radius 1.2 in plan) | stem tip at Z 8.0 | 8.0 | Stem tip |

Freeboard: 5.1 along the cargo deck, 8.0 at the stern, 7.4 to 8.0 on the forecastle.

### 1.3 Bow form (beaching bow)

- Stem is a straight raked line in profile from the tip (Y +59.75, Z 8.0) to the waterline (Y +53.25, Z 0):
  40 degrees from vertical. Below the waterline it runs on at the same rake into the keel rise.
- Keel rises from the flat bottom (Z -2.8 at Y +30) to the waterline at the stem (table 1.2): the forefoot is a
  shallow sled, no bulb, so the ship can ground bow first. Bow draught is about 1.9 at the door frame (Y +45).
- Deck plan is full and blunt: hb 6.5 only 14 m from the tip, rounded tip. Moderate flare (hb 4.0 at the
  waterline against 6.5 at the deck at Y +46). Sections forward of Y +46 are V with slightly convex sides.
- The lower two thirds of the bow forward of a raked frame is the pair of bow doors (section 5). The upper part
  (above Z 5.8) is a fixed hollow "visor" carrying the forecastle deck, stem tip and bow rail.
- One stockless anchor each side in a recessed pocket at Y +45.2, Z 5.3, with a rust streak below (albedo
  and roughness only). Hull number **939**, black, numerals 2.0 high, Y +38.6 to +43.6, Z 4.3 to 6.3,
  just aft of the anchor. Decal from the hull markings system; must read correctly on both sides.
- Open pipe rail round the forecastle; small raised bow platform with rail and a tripod jackstaff at the tip.

### 1.4 Stern and underwater

- Flat vertical transom, hb 7.5 at the top, 6.9 at the waterline, corners radiused 0.4.
- Transom face, port to starboard (render `008`, photos `03`, `04`): stern anchor (kedge, used to haul off the
  beach) stowed upright in a rack at X -5.6, Z 0.5 to 4.5, with its fairlead pocket above; stern door at the
  centre (section 7); a small flush access hatch at X +5.4, Z 2.0. Above Z 5.1 the transom has three
  rounded-corner openings into the gallery deck: X -7.0 to -4.4, X -3.4 to +3.4 (over the door) and
  X +4.4 to +7.0, each Z 5.5 to 7.6, with rail inside.
- Underwater: twin shafts with one A-bracket each, 4-blade brass propellers 2.4 diameter at Y -51, X +/-3.6,
  Z -1.9; twin spade rudders at Y -53, X +/-3.6, 2.2 high x 1.8 chord, bottom at Z -2.9 (render `004`).
  Bilge keels Y -25 to +10. Keep the propeller tips above the keel line (Z -2.8) [G] so the ship can beach.
- Red antifouling meets the grey directly; there is no black boot-top band (photos `01`, `10`).

### 1.5 Hull side openings and ports (both sides, mirrored)

| Item | Y extent | Z | Notes |
|---|---|---|---|
| Colonnade openings x10 | -58 to -8 | 5.5 to 7.6 | Trapezoid openings between raked pillars: each about 4.3 long, pillars 0.5 wide leaning aft 25 degrees at the top (lower end forward). Six under the helideck (Y -58 to -37), four abreast the superstructure (Y -31 to -8). Solid shell Y -37 to -31 with two curved boat-davit rails running down it |
| Bulwark sill | -58 to -8 | 5.1 to 5.5 | Shell stands 0.4 above the main deck as a sill; 2-bar rail on top inside each opening |
| Portholes | row of about 26 | 3.4 | 0.4 diameter, irregular spacing in groups of 2 to 4 (render `005`); texture and normal only |
| Draught marks | bow, stern | -0.5 to 3 | Texture |

Behind the openings is a real walkway (gallery, 2.6 wide abreast the house; full width under the helideck)
with a dark inner wall. Under the helideck the main deck is an open mooring and troop deck: model the deck,
pillars, a few bollards and a dark forward bulkhead at Y -37 only.

## 2. Superstructure

All walls vertical unless noted. Windows are texture plus normal with dark glass; no interiors.

| Block | Y extent | hb | Z base / top | Form and detail |
|---|---|---|---|---|
| **A. Gallery house** | -37 to -5 | 5.6 | 5.1 / 8.0 | Inner house under the 01 deck, seen only through the colonnade. Doors and a porthole row in texture. Front face (Y -5) faces the cargo deck: two doors, two cable reels, winch platform |
| **B. 01 deck plate** | -59.75 to -5 | shell width | 8.0 | 0.25 thick edge. Forward part (Y -9 to -5) is the gun deck: overhangs the house front by 0.6, rail all round, two inclined ladders down to the cargo deck at X +/-2.2 |
| **C. 02 house** | -25 to -9 | 5.6 (walkway 2.6 each side) | 8.0 / 10.6 | Front face: 3 pairs of square windows. Sides: 5 windows and 2 doors each. Front corners chamfered 0.8. Lifebuoys on the rail outside |
| **D. Wheelhouse** | -16.5 to -10 | 6.0, open wings to 7.4 | 10.6 / 13.2 | Overhangs block C by 1.0 forward. Continuous window band Z 11.6 to 12.6 round the front and sides (about 13 panes on the front, 4 per side), panes lean out 8 degrees at the top. Wing ends have solid dodgers 1.1 high |
| **E. Flying bridge and awning** | -16.5 to -10 | 5.6 | 13.2 deck / 15.0 awning | Open deck with rail, compass binnacle and two signal lamps. White canvas awning on a pipe frame (6 posts), flat with a 0.2 valance. The white rectangle is a key recognition feature from above |
| **F. Mast house** | -22.5 to -17 | 2.6 | 10.6 / 13.2 | Plain block joined to the back of the wheelhouse; mast stands on it |
| **G. Aft house** | -37 to -24 | 3.4 | 8.0 / 10.6 | Under and around the funnel, between the two boats. Aft face (Y -37) faces the helideck: centre portal 3.6 wide x 2.9 high as a dark recess 3 m deep (photos `02`, `03`), a door each side of it, two inclined ladders to its roof |
| **H. Funnel** | -32 to -26.5 | 2.2 at base, 1.7 at top | 10.6 / 15.5 | Section 3.1 |

## 3. Funnel, masts and antennas

### 3.1 Funnel (block H)

Single centreline casing, rectangular with 0.5 radiused corners, 5.5 long x 4.4 wide at the base tapering to
4.6 x 3.4 at Z 14.5. Black top band Z 14.5 to 15.5. On top a thin black cap plate (exhaust deflector) raked up
toward the stern: Z 15.6 at the forward edge, 16.3 at the aft edge, overhanging the aft face by 0.8 [photo
`01`; the renders show a longer 1.8 overhang]. Four round uptakes 0.7 diameter under the cap in a 2 x 2
group, mouths at Z 15.6. Louvre panel on each side at Z 11.5 to 12.5 (normal map). Vertical ladder on the
aft face. Soot staining on the cap and, lightly, on the aft face below it.

### 3.2 Main mast (block F), centre X 0, Y -20

- Plated tower, rectangular section 2.4 (X) x 3.0 (Y) at Z 13.2 tapering to 1.0 x 1.2 at Z 22.5. Forward
  face raked aft 8 degrees, aft face vertical with a black ladder strip up its full height.
- Lower platform at Z 17.0: round-fronted gallery 2.6 wide projecting 1.5 forward, with rail and two
  searchlights (0.6 diameter) on stub arms at X +/-1.8.
- Yardarm at Z 19.5: plated, span 9.0, swept aft 10 degrees, with signal halyards (8 per side) down to the
  02 deck rail. Halyards are `Fine_`, alpha cards at range.
- Top platform at Z 22.5: 2.4 x 2.4 with rail. `NavRadar` (Type 756, slotted bar 2.4 long on a 0.5 gearbox)
  on a stub at its forward edge, Z 23.2. Second small bar radar 1.4 long on a bracket at Z 18.2 facing
  forward [G].
- Pole topmast 0.25 diameter to Z 26.5 with a lattice ladder frame (3.0 high, 0.6 wide) aft of it, wind
  vane, anchor light and the ensign gaff pointing aft at Z 24.5.

### 3.3 Foremast and small antennas

| Item | Position X, Y, Z | Notes |
|---|---|---|
| Foremast | 0, +41.0, 7.5 | Tapered tube 0.55 to 0.3 diameter, top at Z 15.5; loudspeaker at Z 13, red band and steaming light at the top; two shrouds |
| Forecastle drum | 0, +38.5, 7.4 | White drum 2.0 diameter x 1.6 high with a slightly domed cap, on a 0.5 plinth (photos `02`, `03`; the renders show a small radome on a post instead) |
| Satcom dome | +1.6, -23.5, 10.6 | Sphere 1.1 on a 1.6 post, on the 02 deck aft of the mast |
| Whips x2 | +/-3.5, +43.5, 7.6 | 8 m, on the forecastle |
| Whips x4 | +/-5.4, -11.0, 13.2 and +/-5.4, -16.0, 13.2 | 7 m, at the awning corners |
| Whips x2 | +/-7.3, -57.0, 8.0 | 3 m, helideck aft corners, hinged bases (drawn upright) |
| Jackstaff | 0, +58.8, 8.0 | Tripod, 2.6 high |

## 4. Decks and fittings

### 4.1 Forecastle (Y +37 to +59.75)

`Gun37_Fwd` plinth on the centreline at Y +47.4 (round, 3.0 diameter x 0.35). Two anchor windlasses with
gypsies at X +/-2.6, Y +51.5, chain running to hawse pipes at X +/-4.2, Y +46; two capstans (0.9 diameter x
0.9, black with red tops) at X +/-1.5, Y +44; two cable reels at X +/-3.0, Y +39.5; paired bollards at
X +/-3.6, Y +55.5 and X +/-5.6, Y +44.5; roller fairleads at the deck edge; a timber plank stack 2.5 x 0.5
(render `010`). Aft face of the forecastle (Y +37): centre recess 7.0 wide x 2.0 high, 3 m deep, dark, with
an inclined ladder each side of it (X +/-4.4) from the main deck up to the forecastle.

### 4.2 Cargo deck (open main deck, Y -5 to +37)

- **Deck ramp well** (render `010`, `011`; photo `03` shows the dark strip): opening X +/-2.3, Y +20 to +36,
  with a pipe guard rail along both long sides. Section 6.3.
- **Cargo hatch**: flush cover 8.0 x 5.0, X +/-2.5, Y +1 to +9, 0.15 coaming, 4 panels (normal map) [G size].
- **Jib cranes** (the "cargo booms"): two, mirrored. Slewing post 0.9 diameter x 3.2 high on a 1.6 square
  pedestal at X +/-4.6, Y -3.0, Z 5.1. Box jib 9.0 long x 0.6 deep, tapered, hinged at the post head
  (Z 8.6), stowed level, pointing forward and 12 degrees inboard, tip on a crutch post at Y +5.8. Luffing
  ram under the jib, hook block and wire at the tip. Fixed (not rigged). Seen in profile as a white
  horizontal bar at Z 8.6 from Y -3 to +6 (photo `01`).
- **Tank-deck ventilators**: two mushroom vents 1.6 diameter x 1.7 high (white drum on a grey trunk) at
  X +/-3.6, Y +33.0; two smaller, 0.9 x 1.2, at X +/-5.6, Y +12.
- Tie-down grid: raised cloverleaf sockets on a 3.0 m grid over the whole deck (normal map; render `010`).
- Deck edge: 3-bar rail; a stowed accommodation ladder on the rail each side, Y +9 to +17; raft canisters
  (white, 1.3 x 0.7) in pairs at X +/-7.6, Y +30 and Y +14; paired bollards at X +/-7.2, Y +34, +22, +4.

### 4.3 01 deck, boats and helideck

- **Boats and davits**: one 11 m landing-craft-type boat each side (flat ramp bow, open well, grey with a red
  bottom) at X +/-6.0, Y -30.0, keel at Z 9.0, under a pair of gooseneck gravity davits 7.0 apart (Y -33.5
  and -26.5). Each davit is a curved box arm rising from the 01 deck edge to Z 12.0 with a fall block; the
  curved rails continue down the hull side to Z 5.5. Fixed.
- **Helideck** (Y -59.75 to -37, hb 7.5): markings from photo `03`: white touchdown circle 8.0 diameter
  centred Y -50.0; white centreline from the portal to the circle and from the circle to the aft edge; white
  athwartships line through the circle centre to both deck edges; red arc 10.5 diameter round the forward half
  of the circle only; white **939** 1.6 high at the aft edge, read from astern. Line width 0.3.
- Helideck forward corners: equipment tub with a white drum cover 1.6 diameter and a rack of four yellow
  drums each side at X +/-5.6, Y -39.5 (photo `03`) [G what they are; refuelling and foam stations].
- Rail: fold-down stanchion rail with horizontal nets round the helideck, drawn upright (fixed).
- Raft canisters: 3 each side on the 01 deck edge, Y -23 to -18. Lifebuoys (orange, 0.75): 2 each side on
  the gallery rail, 2 each side on the 02 deck rail, 1 each side of the forecastle recess, 1 on the transom.

### 4.4 Rails and ladders

3-bar pipe rail, 1.1 high, stanchions every 1.8: forecastle, cargo deck edge, gun deck, 02 and 03 decks, aft
house roof. All rails, ladders, buoys, rafts, bollards, reels and whips are `Fine_`.

## 5. Working bow

Photos `09`, `10`, `11` and the seam in photo `01` and render `005` agree: the door seam (hinge line) is not
vertical in profile. It is raked parallel to the stem; it only looks vertical from dead ahead. The hinge
axes below follow the real ship.

### 5.1 Bow frame and opening

- The fixed hull ends at a raked frame plane through the two hinge lines (41.5 degrees above horizontal).
- Clear vehicle opening in that frame: X +/-3.0, sill Z 0.6 at Y +47.0, head Z 5.2, upper corners radiused
  0.8. Seen from ahead with the doors open, the hull opening above it is an arch whose top is the fixed
  visor edge at Z 5.8 (photo `09`).
- Inside the doors, forward of the frame, there is no deck: only water under the ramp.

### 5.2 Doors (`Bow_Door_P`, `Bow_Door_S`)

| Item | Value |
|---|---|
| Shape | Each door is the bow shell from its hinge line to the centreline stem: a twisted parallelogram, 11.0 long along the hinge, 6.0 wide at right angles to it. It carries its half of the stem bar and of the forefoot |
| Top edge | Horizontal at Z 5.8, from the hinge (Y +53.0) to the stem (Y +57.9) |
| Bottom edge | Along the keel rise from (Y +44.8, Z -1.5) to the stem at the waterline |
| Thickness | 0.6: outer skin plus an inner grid of stiffeners (0.9 m squares, photo `11`), open on the inside, two cleat and latch brackets on the meeting edge |
| Hinge axis, starboard | Line from (X +3.6, Y +44.8, Z -1.5) to (X +4.0, Y +53.0, Z 5.8); port mirrored. Three hinge knuckles 0.5 diameter on the outside of the shell at 1.5, 5.5 and 9.5 along it |
| Origin | On the hinge line at its lower end; local axis along the hinge |
| Closed (0) | Flush with the shell; meeting seam on the centreline; 3 cm seam shown in the normal map round each door |
| Open (1) | 65 degrees outward about the hinge axis [G, from photos `09`, `10`, `11`]. Result: door stands fore and aft, splayed about 23 degrees outboard; leading edge at X +/-6.4, about 1 m further forward and 0.8 m lower than when closed. Clear gap between doors 8 m or more |
| Actuator | One hydraulic ram per door from the frame (X +/-3.3, Z 4.6) to the door's inner grid, 2.5 from the hinge (two-part, aims at its mount) |

Because the axis is raked, the lower forward corner of an open door goes down to about Z -2.3. Open the
doors before the bow grounds (photo `10` shows them open underway).

### 5.3 Ramp (`Bow_Ramp`, child `Bow_Ramp_Tip`)

Two-section folding ramp, 17.0 total (published), 5.0 wide (X +/-2.5), with 0.25 kerbs.

| Item | Value |
|---|---|
| Main section | 9.5 long, 0.45 thick box with stiffened underside. Hinge axis along X at Y +47.0, Z 0.6 (top surface flush with the tank deck) |
| Tip section | 7.5 long, 0.35 thick tapering to 0.08 at the toe. Hinge at the outer end of the main section, on its lower face |
| Stowed | Main raised 40 degrees above horizontal, lying in the bow frame and closing it (it is the inner watertight door). Outer end at Y +54.3, Z 6.7, inside the hollow visor. Tip folded 180 degrees back under it, against the forward (lower) face, toe at Y +48.5, Z 1.9 |
| Deployed, beach | Main 8 degrees below horizontal, tip in line: knuckle at Y +56.4, Z -0.7; toe at Y +63.8, Z -1.8 (4.1 m beyond the stem tip) |
| Deployed, pier | Main and tip level at Z 0.6, toe at Y +64.0 (photo `09`). Make the final main angle a setting (-12 to +3) |
| Surface | Non-skid with transverse traction bars every 0.4 (normal map); photo `11` shows the tip painted green |
| Hoist | Two wires from sheaves at the frame head (X +/-2.8, Z 5.4) to lugs 7.0 along the main section; show them as thin cylinders that aim at the lugs (`Fine_`) |

Angles: `a` = main section above horizontal; `f` = fold angle between tip and main (180 folded, 0 straight).

### 5.4 Open sequence: one control `Bow_Open` 0-1 (settings give the time, default 90 s)

| Window | Part | Motion | Check pose at window end |
|---|---|---|---|
| 0.00 - 0.35 | `Bow_Door_P`, `Bow_Door_S` | 0 to 65 degrees, ease in and out | Doors clear of the ramp path (X +/-2.5) from 0.25 on |
| 0.35 - 0.60 | `Bow_Ramp_Tip` | `a` held at 40; `f` 180 to 85: the tip swings down and forward under the visor | Toe passes its lowest point Z -0.8 (hanging straight down at `f` 130), ends at Y +59.6, Z 1.4 |
| 0.60 - 1.00 | `Bow_Ramp` and `Bow_Ramp_Tip` together | `a` 40 to -8 and `f` 85 to 0, both linear | Halfway (`a` 16, `f` 42.5): knuckle Y +56.1, Z 3.2; toe Y +62.8, Z -0.1. End: beach pose above |

Closing is the exact reverse. The tip must never unfold upward: an arc over the top would hit the visor.
Sweep-check the whole range against the visor shell (worst place: tip corners at X +/-2.5 near Y +55,
Z 6.2, where the visor hb is about 3.2 [G]) and against both doors.

## 6. Vehicle deck interior (seen through the bow and stern openings)

### 6.1 Size

| Item | Value |
|---|---|
| Hold | Y -32 to +47 (79 m), deck at Z 0.6 |
| Clear width | 9.6 (X +/-4.8) from Y -32 to +36; tapers in straight lines to 6.0 (X +/-3.0) at the bow frame |
| Clear height | 4.0 under the beams (beam undersides Z 4.6); deckhead plate Z 5.0 |
| Continues aft as | Stern dock, 7.6 wide (section 8); the step in width at Y -32 is a pair of 1.0 m wing bulkheads |

### 6.2 What to model (cheap, plausible)

- **Deck**: dark non-skid steel. Tie-down grid of cloverleaf sockets every 1.5 m both ways (normal map),
  two yellow lane lines at X +/-0.15 and white edge lines at X +/-4.5 (texture), worn tyre and track marks.
- **Sides**: vertical web frames every 2.4 m, 0.35 deep x 0.15 wide with a flange, as real geometry only for
  the first 12 m inside each opening; further in they are in the normal map on flat walls. Between frames:
  a horizontal stringer at Z 2.6, a timber fender rail at Z 1.0 to 1.3, fire main pipe (red, 0.1 diameter)
  at Z 3.6 on the port wall, cable tray at Z 4.0 on the starboard wall. Wall colour white above Z 1.6,
  grey below.
- **Overhead**: transverse deck beams 0.4 deep every 2.4 m on the frames, one centreline girder 0.5 deep.
  Flood lights: caged fittings under every second beam at X +/-2.4 (emissive boxes 0.5 x 0.2, warm white
  #FFE9C4). Real lights only on the 4 fittings nearest each opening; the rest are emissive only.
- **Ventilation trunks**: two rectangular trunks 1.2 x 0.8 down the walls at X +/-4.4, Y +33 (under the deck
  mushroom vents), ending in grilles at Z 3.0; one round duct 0.6 diameter along each upper corner the
  full length with outlet stubs every 4.8 m.
- **Hatch overhead**: the cargo hatch (Y +1 to +9) shows as a framed panel with 4 cover sections.
- **Bow end**: frame head at Z 5.2 with the ramp hoist sheaves, two hydraulic power packs (boxes with pipe
  runs, 1.2 x 0.8 x 1.4) at X +/-3.6, Y +44, control stand on the starboard side, yellow and black chevrons
  round the opening.
- **Aft end**: the hold runs straight into the dock; no bulkhead. If section 8 is not built, close the hold
  with a plain bulkhead at Y -32 with one watertight door.
- Budget 8k triangles. One 2k atlas. The whole interior is one node `Interior_Hold`, shown only when
  `Bow_Open` or `Stern_Open` is above 0 and the camera is within 250 m; dropped from `*_Far`.

### 6.3 Ramp between main deck and tank deck (`Deck_Ramp`, optional)

Hinged plate 16.0 x 4.6 in the well of section 4.2, hinge along X at its aft end (Y +20, Z 5.1). Raised (0,
default) it is flush with the main deck and forms the hatch cover. Lowered (1) its forward end rests on the
tank deck at Y +35.4 (16.3 degrees down). Lowered, it blocks the two forward rows of vehicle spots, so the
game should only lower it when those are empty. Build it static in the raised pose unless Takeru asks for
upper-deck vehicles.

## 7. Stern door (OPTIONAL - owner still deciding)

Photos `03`, `04`, `07`; render `008`. Hinge at the bottom, lowers aft to the water.

| Item | Value |
|---|---|
| Opening | X +/-3.5 (7.0 wide), Z 0.2 to 4.4 (4.2 high), square corners, 0.3 frame standing 0.1 proud |
| Door `Stern_Door` | One leaf 7.0 x 4.4 x 0.4. Outer face: stiffener grid, about 6 x 7 panels (render `008`, photo `02`); inner face: non-skid with traction bars, used as the ramp |
| Hinge axis | Along X at Y -59.75, Z 0.2; origin there |
| Closed (0) | Upright, flush with the transom |
| Open (1) | 105 degrees aft and down: toe at Y -64.0, Z -0.9 (photo `04`: toe under water, amphibious vehicles swim off it). Setting for the end angle (90 = level, for a pier or a causeway) |
| Hoist | Two wires from sheaves at the lintel corners (X +/-3.3, Z 4.6) to the door's outer corners; side guard chains (`Fine_`) |
| Control | `Stern_Open` 0-1, single window 0.00 - 1.00, default 40 s |

If the door is not built: model it closed as part of the transom with the grid in geometry (it is large enough
to read at 300 m) and keep the hinge line and seam in the normal map.

## 8. Stern dock (OPTIONAL - owner still deciding)

Small dock behind the vehicle deck for two Type 724 air-cushion landing craft (12.4 x 4.7 m each, photo
`13`), carried one behind the other.

| Item | Value |
|---|---|
| Extent | Y -59.75 to -32 (27.75 long), 7.6 wide (X +/-3.8), under the main deck (deckhead Z 5.0, beams to 4.6) |
| Floor | Z 0.6 at Y -32 falling evenly to 0.2 at the sill (0.83 degrees), dark non-skid with two rows of low timber skid battens at X +/-1.6 |
| Walls | Horizontal timber fender battens Z 0.5 to 3.0, vertical frames every 2.4 m, a 0.8 wide catwalk each side at Z 3.2 with rail, flood lights under the catwalks, red and green signal lights and a depth board at the door |
| Craft spots | `Dock_Spot_1` (0, -52.5, 0.3) and `Dock_Spot_2` (0, -38.8, 0.5), heading 180 (bows aft) [G] |
| Budget | 4k triangles, part of `Interior_Hold` |

**Floor height against the waterline.** At the design waterline the whole dock floor is dry: the sill is
0.2 above the water and the forward end 0.6 above. A hovercraft does not need water; it climbs the lowered
door. Flooding is only needed to float off swimming vehicles or boats. Trimming by the stern about a point
near Y -3 [G] (lever 56.75 to the transom, 29 to the forward end of the dock):

| State | Trim angle by the stern | Stern sinks | Trim over the length | Water over the sill | Wet floor length |
|---|---|---|---|---|---|
| Sill just awash | 0.2 | 0.2 | 0.4 | 0 | 0 |
| 0.5 over the sill | 0.7 | 0.7 | 1.5 | 0.5 | 18.7 from the transom |
| Whole dock floor wet | 1.2 | 1.2 | 2.5 | 1.0 | 27.75 (all) |
| 0.5 over the whole floor [G: limit] | 2.2 | 2.2 | 4.5 | 1.9 | All, and 13 m of the tank deck |

So about 1.2 degrees of stern-down trim (stern draught about 4.0, bow draught about 1.5) floods the dock
floor. The helideck (Z 8.0) and the gallery sill (Z 5.5) stay far above water in every row. If the game
ballasts the stern down, it needs a water plane inside the dock (same shader as the sea, clipped to the dock
walls) and the hull must be closed below the dock floor.

## 9. Materials (real-texture sets)

| Set | Base colour sRGB | Roughness | Metallic | Normal / roughness detail |
|---|---|---|---|---|
| Hull and houses, PLAN light grey | #BFC4C6 | 0.55 | 0 | Plate seams 2.4 x 7 m, light oil-canning between frames, weld beads, rain streaks under ports and scuppers, rust streak under each anchor, door and hatch outlines, bow door seams and hinge knuckle shadows |
| Antifouling red | #7E2A26 | 0.75 | 0 | Patchy fading, scuffed bare patches under the forefoot (beaching wear), draught marks |
| Waterline grime (no boot top) | #4A4B48 over the red and grey, Z -0.2 to +0.3 | 0.7 | 0 | Soft-edged, uneven; albedo and roughness only |
| Weather deck (forecastle, cargo deck, 01, 02, 03) | #4E565E (dark slate grey) | 0.9 | 0 | Grit, panel joints 2.4 m, cloverleaf tie-downs, drain stains, lighter wear lanes on the cargo deck |
| Helideck | #3A4658 (dark blue-grey, photo `03`) | 0.9 | 0 | Grit, tie-down points; markings white #E6E6E1 and red #C5362B at roughness 0.7 |
| Tank deck and ramps non-skid | #3F4447 | 0.85 | 0.1 | Coarse grit, traction bars, cloverleaf grid 1.5 m, track scuffs to bare steel #7A7D7F, lane lines yellow #D8B23A |
| Hold walls and deckhead | #D9DBD6 above Z 1.6, #8A9094 below | 0.6 | 0 | Frames, stringers, pipes, cable trays, stencil numbers; dirt in the lower corners |
| Bow door and stern door inner faces | #AEB4B6 | 0.6 | 0 | Stiffener grid, grease at hinges and rams |
| Ramp tip (option, photo `11`) | #3E8C5C | 0.8 | 0 | Same traction-bar normal; default to the tank deck grey unless Takeru wants the green |
| Glass | #18222A | 0.08 | 0 | Flat; frames belong to the hull set |
| Funnel cap and uptakes | #1B1C1E | 0.7 | 0 | Soot gradient, heat tint at the mouths |
| Awning canvas | #EDEDE8 | 0.8 | 0 | Cloth weave, sag between frame bars (normal), lacing along the edge |
| Drum covers, raft canisters | #E4E6E3 | 0.5 | 0 | Strap bands, seam |
| Capstans, bollards, anchors, chain | #1E1F21 | 0.6 | 0.2 | Worn bright edges; red capstan tops #A7302A |
| Timber (fenders, plank stack, battens) | #7A5A3A | 0.8 | 0 | Grain, chafe marks |
| Propellers | #B08D3C | 0.35 | 1 | Brushed radial pattern |
| Small parts | Lifebuoy #D5532A, yellow drums #D9B62E, boat hull #9CA2A6, boat bottom #8A2E28 | 0.6 | 0 | - |
| Lights | Hold floods #FFE9C4, signal red #E0251B, green #1FB45A | - | - | Emissive |

The renders' light blue decks (#7FA3BB) are not followed. Weathering: light overall; more below the anchors,
round the bow door seams, on the forefoot and on the stern door.

## 10. Sockets and attach points

Each is an empty; +Y of the empty is the stowed or travel heading. No weapon geometry on the ship.

### 10.1 Weapon and effect sockets

| Socket | X | Y | Z | Heading | Notes |
|---|---|---|---|---|---|
| `Gun37_Fwd` | 0 | +47.4 | 8.05 | 000 | Twin 37 mm on the forecastle centreline, on its plinth (deck 7.7 + 0.35). Clear arc about 250 to 110 through the bow; foremast at Y +41 limits it aft |
| `Gun37_P` | -4.6 | -7.3 | 8.0 | 000 | Twin 37 mm on the gun deck, port (renders `003`, `010`; photo `06`). Arc about 190 to 010 through the port beam; fires over the stowed crane jib (top at Z 9.0) only above 5 degrees elevation |
| `Gun37_S` | +4.6 | -7.3 | 8.0 | 000 | Mirror of the above |
| Decoy launchers | - | - | - | - | None visible in any render or photo. No socket placed (question 4) |
| `NavRadar` | 0 | -18.6 | 23.2 | - | Type 756; child pivot `NavRadar_Rot` on the vertical axis |
| `Exhaust_1` .. `Exhaust_4` | +/-0.6 | -28.6 and -29.8 | 15.6 | - | Uptake mouths; dark diesel smoke (photo `01`) |
| `Flag` | 0 | -21.5 | 24.5 | - | Ensign gaff |
| `Flag_Jack` | 0 | +58.8 | 10.6 | - | In port only |
| `Wake_Bow`, `Wake_Stern` | 0 | +53.25 / -59.75 | 0 | - | Effect anchors |

### 10.2 Vehicle, craft and aircraft attach points

| Empty | X | Y | Z | Heading | Notes |
|---|---|---|---|---|---|
| `Veh_01` .. `Veh_10` | -2.4 (odd), +2.4 (even) | +28, +18, +8, -2, -12 (two per row, 01 and 02 forward) | 0.6 | 000 | Ten tank spots, 10 m pitch, two lanes. Each spot is 9.6 x 3.6 |
| `Veh_Aft_1` .. `Veh_Aft_4` | +/-2.4 | -20, -28 | 0.6 | 000 | Spare spots for light vehicles [G] |
| `Lane_Bow_0` | 0 | +38.0 | 0.6 | 000 | Form-up point inside the hold; both lanes merge here |
| `Lane_Bow_1` | 0 | +47.0 | 0.6 | 000 | Bow sill |
| `Lane_Bow_2` | 0 | +56.4 | -0.7 | 000 | Ramp knuckle: child of `Bow_Ramp`, at its outer end |
| `Lane_Bow_3` | 0 | +63.8 | -1.8 | 000 | Ramp toe: child of `Bow_Ramp_Tip`, at its toe |
| `Lane_Bow_4` | 0 | +70.0 | -1.8 | 000 | Beach point ahead; the game snaps it to the ground or water |
| `Lane_Stern_0` | 0 | -34.0 | 0.6 | 180 | OPTIONAL. Form-up point at the dock entrance |
| `Lane_Stern_1` | 0 | -59.75 | 0.2 | 180 | Stern sill |
| `Lane_Stern_2` | 0 | -64.0 | -0.9 | 180 | Door toe: child of `Stern_Door` |
| `Lane_Stern_3` | 0 | -72.0 | 0 | 180 | Water point astern |
| `Dock_Spot_1`, `Dock_Spot_2` | section 8 | | | 180 | OPTIONAL |
| `Helipad` | 0 | -50.0 | 8.0 | 000 | Touchdown circle centre; one medium helicopter (Z-8 size, photo `04`), no hangar |
| `Davit_P`, `Davit_S` | -6.0 / +6.0 | -30.0 | 12.0 | 000 | Mid-point between each pair of davit heads (fall point) |
| `Boat_P`, `Boat_S` | -6.0 / +6.0 | -30.0 | 9.0 | 000 | Boat keel point in the stowed cradle |
| `Boat_Water_P`, `Boat_Water_S` | -10.5 / +10.5 | -30.0 | 0 | 000 | Where a lowered boat meets the water |
| `Deck_Veh_1` .. `Deck_Veh_4` | +/-3.4 | +14, -1 [G] | 5.1 | 000 | Upper-deck cargo spots (trucks); only if `Deck_Ramp` is built |

## 11. Moving parts (each a 0-1 control, origin on its real axis)

| Control | Parts | Axis and range | Note |
|---|---|---|---|
| `Bow_Open` | `Bow_Door_P`, `Bow_Door_S`, `Bow_Ramp`, `Bow_Ramp_Tip`, two door rams, two hoist wires | Section 5.4 windows | One master value; limits and time in the class settings file |
| `Stern_Open` | `Stern_Door`, two hoist wires | Section 7 | OPTIONAL |
| `Deck_Ramp` | Deck ramp plate | X axis at Y +20, Z 5.1; 0 to 16.3 degrees down | OPTIONAL, default static |
| `NavRadar_Rot` | Type 756 bar | Z axis, continuous | Clear of the topmast ladder frame by 0.3 |

Everything else is fixed: cranes, davits, boats, anchors, propellers, rudders.

## 12. Where the renders and the photos disagree (photos followed)

| # | Renders | Real photos | Used |
|---|---|---|---|
| 1 | Heights above the main deck about 6% larger (forecastle 8.4 to 9.0, helideck 8.4, funnel top 16.6, mast platform 24) | Photo `01`: forecastle 7.4 to 8.0, helideck 8.0, funnel 15.5, mast platform 22.5 | Photo |
| 2 | Light blue decks | Dark slate grey decks, dark blue-grey helideck (`03`, `07`, `08`) | Photo |
| 3 | Helideck: white circle and cross, orange three-quarter arc | White circle and cross, red arc on the forward half, 939 at the aft edge (`03`) | Photo |
| 4 | Aft house has a plain aft face with ladders | Dark centre portal at helideck level (`02`, `03`) | Photo, as a recess only |
| 5 | Small radome on a post on the forecastle | Large white drum (`02`, `03`) | Photo |
| 6 | Funnel cap plate overhangs 1.8 aft | Shorter cap (`01`, `08`) | Photo, 0.8 |
| 7 | Bow doors only a seam; nothing behind them | Doors on raked hinges, folding ramp, arch opening (`09`, `10`, `11`) | Photo |
| 8 | Stern door shut, nothing behind | Opening 7.0 x 4.2 into the vehicle deck and dock (`03`, `04`) | Photo |
| 9 | Helicopter on deck, national flag at the gaff | - | Not part of the ship model |

Agreeing in both: three-level hull top, colonnade openings, two guns abreast on the gun deck and one on the
forecastle, pole foremast, tower mast with wide yard, single funnel, boats in gooseneck davits, twin jib
cranes, deck ramp well with rails, stern anchor on the port side of the transom, no black boot top.

## 13. Checks

Likely faults:
1. **Bow sweep.** Tip section against the visor shell and the stem bar; main section's outer end inside the
   visor when stowed (needs hb 2.8 at Y +54.3, Z 6.7 [G]: widen the visor or narrow the ramp to 4.6 if it
   does not fit); doors against the hull side aft of the hinge, the anchors and each other at the seam.
2. **Door hinge drawn vertical.** The seam must run from Y +53.0 at Z 5.8 down and aft to Y +46.5 at the
   waterline, parallel to the stem, as in photo `01`.
3. **Flush-decked hull.** Forecastle 7.4 to 8.0, cargo deck 5.1, 01 deck 8.0. The low cargo deck between two
   high ends is the main recognition feature.
4. **Colonnade as paint.** The side openings are real, with the gallery, rail and inner wall behind them.
5. **Water inside the hull.** Tank deck is 0.6 and the stern sill 0.2 above the waterline: with waves, pitch
   or trim the sea surface will show inside. Close the hull under the tank deck, and clip or mask the ocean
   inside `Interior_Hold` (and add the dock water plane of section 8 if the stern is ballasted down).
6. **Interior cost.** `Interior_Hold` hidden unless an opening is open and the camera is close; no sun
   shadows from interior parts; only 8 real lights.
7. **Coplanar faces.** Closed bow doors against the shell; raised `Deck_Ramp` against the main deck; stern
   door against the transom; ramp top against the tank deck at the sill (leave 1 cm).
8. **Mirrored text.** 939 on the port bow and on the helideck.
9. **Beaching.** Open door corners reach Z -2.3 and the ramp toe Z -1.8; propeller tips must stay above -2.8.

Must read at 300 m: raked LST bow with the door seam and 939; raised forecastle with gun and pole mast; long
low cargo deck with the two crane jibs; white awning on the bridge; tower mast; black-capped funnel; the
dark colonnade band along the aft half; helideck circle; red underbody.

Suggested budget: LOD0 55k triangles without sockets (hull 9k, bow doors and ramp 4k, superstructure 12k,
mast and funnel 6k, cranes, boats and davits 7k, deck gear 7k, rails and fine parts 10k) plus `Interior_Hold`
8k (12k with the dock). `*_Far` 4k: doors shut, no interior, colonnade openings and windows baked into one
atlas, halyards and rails dropped.

## 14. Open questions

1. **Ramp length.** 17.0 m is the published figure and is used here (9.5 + 7.5). Photo `11` (a Type 072A with
   the same bow) suggests the toe ends near the stem tip, which would be about 14 m. Keep 17?
2. **Bow door open angle** (65 degrees) and the tank deck height (0.6) are read from three oblique photos; no
   drawing was available.
3. **Stern door and dock**: sections 7 and 8 are optional until Takeru decides. The hold is specified so that
   either choice works.
4. **Decoy launchers**: none found in the references. Add sockets only if a photo shows them.
5. **Aft house portal** (photo `03`): it may be a drive-through passage. Modelled as a dark recess only.
6. **Deck ramp** (main deck to tank deck): static and raised unless upper-deck vehicles are wanted.
7. Photo `10` (hull 947) is of an unconfirmed Yuting-family type; it was used only for the open-door pose.
