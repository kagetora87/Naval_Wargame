# DDG-51 Flight IIA destroyer: 3D model design spec

Target: game-ready Arleigh Burke Flight IIA for a Godot 4 naval RTS (camera 150-600 m, occasionally ~30 m). Built by Blender scripts: hull lofted through station sections, deckhouses lofted from plan-view rings in height.

**Coordinates:** 1 unit = 1 m, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships at half LOA. Ship therefore spans Y = -77.65 (transom top) to +77.65 (stem head).

**References:** ref1 = DDG-80 starboard bow quarter, ref2 = DDG-89 port stern quarter (the visible side is port), ref3 = gun and forward VLS from the bridge.

**Confidence tags:** [P] published figure, [E] estimated from the photos and class proportions. Web search returned source links only, not page text, so [P] values are quoted from memory of those sources and were not re-read: US Navy Fact File "Destroyers (DDG 51)", Wikipedia "Arleigh Burke-class destroyer", NavWeaps "5"/62 Mark 45 Mod 4", Lockheed Martin Mk 41 product card. Everything in the station and block tables is [E].

**Two reference conflicts to be aware of**
- DDG-80 was built with the older round-shield 5"/54 Mk 45 Mod 2; the 5"/62 Mod 4 starts at DDG-81 [P]. This spec models the Mod 4 shown in ref3, as requested. That is correct for DDG-89, not strictly for DDG-80.
- CIWS fit differs: see section 4.4.

## 1. Principal dimensions

| Item | Value | Tag |
|---|---|---|
| Length overall | 155.3 m (509.5 ft) | [P] Navy Fact File |
| Length on waterline | 143.6 m (471 ft) | [E] Flight I is 466 ft; IIA adds 5 ft aft |
| Beam, maximum (at deck edge) | 20.1 m (66 ft) | [P] Wikipedia |
| Beam at waterline | 18.0 m (59 ft) | [P] Navy Fact File |
| Draft, keel amidships | 6.6 m | [E] |
| Draft, navigational (sonar dome) | 9.4 m (31 ft) | [P] Navy Fact File |
| Freeboard at stem head | 9.8 m | [E] |
| Freeboard amidships (main deck) | 6.4 m | [E] |
| Freeboard at flight deck | 3.7 m | [E] one deck (2.7 m) below main deck |
| Sheer | 3.4 m rise from Y = 0 to stem, concave curve, flat aft of Y = 0 | [E] |
| Deck height interval | 2.7 m | [E] |
| Masthead (TACAN top) | Z = 46 | [E] |

Stem overhang 8.15 m (waterline stem at Y = +69.5); transom overhang 3.55 m (waterline transom at Y = -74.1).

## 2. Hull

### 2.1 Station table (half-breadths in m, per side)

| Stn | Y | Half-breadth at WL | Knuckle Z | Half-breadth at knuckle | Half-breadth at deck edge | Deck Z | Note |
|---|---|---|---|---|---|---|---|
| 0 | -77.65 | - | - | - | 8.3 | 3.7 | transom top edge |
| 1 | -74.1 | 7.4 | - | - | 8.5 | 3.7 | transom at waterline, immersed 0.5 m |
| 2 | -66 | 8.1 | - | - | 9.1 | 3.7 | flight deck |
| 3 | -55 | 8.6 | - | - | 9.6 | 3.7 | flight deck, just aft of hangar face |
| 4 | -53 | 8.7 | - | - | 9.7 | 3.7 / 6.4 | deck step: main deck starts here |
| 5 | -40 | 8.9 | - | - | 9.95 | 6.4 | knuckle faded out |
| 6 | -25 | 9.0 | 4.3 | 9.5 | 10.05 | 6.4 | knuckle begins (soft) |
| 7 | -10 | 9.0 | 4.4 | 9.5 | 10.05 | 6.4 | maximum section |
| 8 | 5 | 8.9 | 4.5 | 9.4 | 10.05 | 6.5 | |
| 9 | 20 | 8.3 | 4.8 | 8.9 | 9.9 | 6.8 | |
| 10 | 33 | 7.0 | 5.2 | 7.8 | 9.3 | 7.3 | deckhouse front above |
| 11 | 45 | 5.2 | 5.8 | 6.2 | 8.1 | 7.9 | forward VLS |
| 12 | 55 | 3.4 | 6.4 | 4.5 | 6.3 | 8.5 | gun |
| 13 | 63 | 1.7 | 7.0 | 2.8 | 4.3 | 9.0 | |
| 14 | 69.5 | 0.0 | 7.6 | 1.2 | 2.4 | 9.4 | stem at waterline |
| 15 | 74 | - | 8.6 | 0.4 | 1.1 | 9.65 | stem in overhang |
| 16 | 77.65 | - | - | - | 0.25 | 9.8 | stem head, 0.25 m radius nose |

Loft with at least 24 points per half-section and interpolate between stations with a smooth spline (no visible facets at 30 m). Sections are V-shaped forward, U-shaped amidships, flat and wide aft (the Burke's broad transom).

### 2.2 Shape notes
- **Flare and knuckle:** the hull flares outward everywhere; there is no hull tumblehome. A long knuckle starts near the stem about 2 m below the deck edge and runs aft, falling gently to Z = 4.3 and fading out by Y = -30. Below it the side flares about 8-10 deg from vertical; above it the flare steepens to about 25-30 deg at the bow, easing to about 12 deg amidships. Model it as a real crease in the section (one hard edge forward of Y = +20, softening aft). Match the highlight break visible along the hull in ref1.
- **Stem:** straight and raked about 40 deg from vertical above water (8.15 m forward over 9.8 m of rise), with a tight rounded nose. A bullnose chock sits at the stem head. Stem anchor in a recessed pocket on the centreline just below the deck (visible in ref1 at the bow), rust streak beneath.
- **Sonar dome (SQS-53C):** bulb below water, Y = +60 to +72, lowest point Z = -9.4, about 5 m wide and 3.5 m deep, teardrop in plan, blended into the forefoot with a concave fillet. Rubber-window black, not hull red.
- **Keel and run:** keel flat at Z = -6.6 from Y = -30 to +45, rising aft to the transom immersion (Z = -0.5). Twin shafts with struts, two 5-bladed propellers 5.2 m in diameter at Y = -64, X = +/-4.6; twin spade rudders at Y = -70, X = +/-4.6. Bilge keels Y = -25 to +20.
- **Transom:** flat, raked so the top is 3.55 m aft of the waterline (about 40 deg from vertical in ref2), with rounded corners of about 0.8 m radius. Two brass-ringed towed-decoy (Nixie) ports, 0.5 m in diameter, sit low at Z = 1.2, X = -0.6 and -1.8. In ref2 they are right of centre in the image, which is the port side.
- **Boot-top:** black band Z = -0.3 to +0.9, following the waterline, not the sheer. Antifouling red below. A thin yellow-green algae line at Z = 0 to 0.2, as in ref1.
- **Nothing shows through the waterline:** the hull is one closed watertight mesh. No deck or interior faces below Z = 0, and the hull bottom is closed.

## 3. Superstructure

All deckhouse walls lean inboard **10 deg from vertical** [E] (tumblehome), with faceted flat panels and sharp chamfered corners. From Y = -53 to +33 the outer deckhouse and hangar walls are a continuation of the hull side plating, separated from it only by a crease at the main deck edge: the hull flares out up to the deck, the house leans in above it. SPY array faces lean back 15 deg [E]. Deck levels: main 6.4, 01 = 9.1, 02 = 11.8, 03 = 14.5, 04 = 17.2, 05 = 19.9.

Extents are given at the block base; the top is narrower by tan(10 deg) x height per side.

| Block (node name) | Y aft to fwd | Half-width X at base | Z base to top | Plan outline |
|---|---|---|---|---|
| Breakwater_Fwd | 38 to 39.5 | 7.0 | 7.6 to 8.8 | shallow V, apex forward |
| Deckhouse_Fwd_Lower (01-02 levels) | 14 to 37 | 9.6 | 6.8 to 12.0 | octagon: 45 deg chamfers 5 m long at all four corners |
| Deckhouse_Fwd_Upper (SPY block) | 16 to 33 | 7.6 | 12.0 to 17.2 | octagon; the four chamfer faces carry the arrays |
| Bridge (pilot house) | 24 to 32 | 6.0 | 17.2 to 19.9 | front in three facets (centre plus two angled 25 deg) |
| Bridge_Wing_P / _S | 25 to 29 | 6.0 to 9.0 | deck at 17.2 | open platforms with 1.1 m solid bulwark, underside braced |
| Director_Platform_Fwd | 22 to 27 | 2.5 | 19.9 to 21.2 | pedestal on the bridge roof for SPG62_Fwd |
| Mast_House | 12 to 18 | 3.0 | 17.2 to 20.5 | trapezoid, mast foot |
| Stack_Fwd_House | 1 to 13 | 5.5 | 12.0 to 22.5 | hexagon elongated fore-aft, sides lean 10 deg, top canted |
| Midships_Break (boat deck) | -12 to 1 | 9.6 (deck only) | deck at 9.1 | open 01-level deck, RHIBs to starboard, RAS station to port |
| Deckhouse_Aft (stack block) | -31 to -12 | 8.2 | 9.1 to 17.2 | octagon, large louvred intake panels on both sides |
| Stack_Aft_House | -26 to -15 | 4.8 | 17.2 to 21.5 | hexagon as forward stack, slightly lower |
| Director_Platform_Aft | -31 to -26 | 2.5 | 17.2 to 19.0 and 20.5 | two steps for the tandem SPG-62s |
| Hangar_P / Hangar_S | -53 to -36 | 3.6 to 9.7 | 3.7 to 11.8 | outer wall flush with the hull, inner wall vertical |
| Hangar_Centre (LSO station, VLS trunk) | -53 to -36 | 3.6 | 3.7 to 9.1 | box between the hangars; aft VLS is set into its top |
| Missile_Deck_Aft | -36 to -31 | 9.6 | deck at 9.1 | 01-level deck forward of the hangars, torpedo tubes here |

**Step-downs to reproduce**
- **Bow on (ref1):** foredeck, then breakwater, then the wide lower house, the narrower SPY block, the pilot house with its wings, the director pedestal, and the mast behind.
- **Stern on (ref2):** flight deck (3.7), hangar roofs (11.8) with the lower centre section (9.1) holding the VLS, the CIWS platform, the two stepped director platforms, the aft stack, then the mast.
- **Profile:** two separate superstructure masses with a clear gap (Midships_Break) between the forward stack and the aft block. This gap is a class signature.

**Windows:** the bridge has one band of 11 rectangular panes (1.0 x 0.9 m, 0.15 m mullions) around the front and angled sides, canted outward 10 deg at the top, tinted green (ref3). No interior: the glass is opaque and reflective over a dark backing. Rectangular dark panels in groups of three on the stack house sides (ref1, ref2) are louvred intakes, not windows.

## 4. Named fittings

### 4.1 Mk 45 Mod 4 gun (node `Mk45`), centre Y = +56, X = 0, deck Z = 8.5
- **Shield:** faceted and low-observable, 4.6 long x 3.3 wide x 2.8 high. Flat vertical lower sides, upper sides and front chamfered inward about 25 deg, wedge front with a slot for the barrel, flat roof, overhanging rear. Rectangular access door on the port side (0.7 x 1.1 m, three hinges, handle) as in ref3. Sits on a 3.0 m diameter, 0.5 m high ring base.
- **Barrel:** 62 calibres = 7.87 m [P] NavWeaps. 0.22 m diameter at the shield tapering to 0.17 m, a slightly thicker lighter-grey slide section for the first 1.5 m, no muzzle brake.
- **Deck markings (ref3):** red training-danger circle of 7.5 m radius centred on the gun (0.12 m line), white VERTREP outline box forward of the gun, and a white dashed athwartships line.

### 4.2 Mk 41 VLS
- 8-cell module about 3.2 m (4 cells, athwartships) x 2.1 m (2 cells plus the uptake hatch strip between them) [P/E]. Cell lids 0.68 m square at 0.78 m pitch, each with a raised frame, a hinge on its outboard edge and two lugs.
- **VLS_Fwd (32 cells):** 2 modules abreast x 2 fore-aft = 8 cells wide x 4 rows, 6.5 m wide x 4.4 m long, centre Y = +45. Raised coaming plinth 0.9 m above the deck, with a dark grey vertical wall, a walkway lip, a red warning placard on its aft face and a low guard rail aft (ref3). Lid tops are a lighter grey than the deck.
- **VLS_Aft (64 cells):** 2 modules abreast x 4 fore-aft = 8 wide x 8 rows, 6.5 x 8.8 m, centre Y = -42, top Z = 9.6, between the hangars.
- **Cell empties:** `VLS_Fwd_Cell_01..32` and `VLS_Aft_Cell_01..64`, at lid centres, +Z up, numbered row by row from the forward port corner. Lids are not individually rigged (the missile effect covers the launch).

### 4.3 SPY-1D(V) array faces (`SPY_Face_FwdP`, `_FwdS`, `_AftP`, `_AftS`)
- Octagon 3.7 m across the flats [P] (12 ft), on the four chamfer faces of Deckhouse_Fwd_Upper, facing 45, 135, 225 and 315 deg from the bow, leaning back 15 deg.
- Centre height Z = 14.6 for the forward pair. The aft pair is one deck higher at Z = 16.9 (Flight IIA raised them to clear the hangars; seen in ref2).
- Each is a slightly proud panel (0.08 m) with a 0.15 m frame. The face is a flatter, slightly warmer and lighter grey than the hull, with a very fine element pattern in the normal map only.

### 4.4 CIWS (Phalanx Block 1B)
- **DDG-80:** forward and aft (both visible in ref1) [P]. **DDG-89:** aft only (built without CIWS, one retrofitted aft; ref2 shows the aft mount) [P].
- Model `CIWS_Aft` always: Y = -32.5, X = 0, base Z = 14.5, on a platform at the aft end of Deckhouse_Aft.
- Model `CIWS_Fwd` as an optional variant node, visible for the DDG-80 fit and hidden for DDG-89: Y = +34, X = 0, base Z = 14.5, on a platform in front of the bridge.
- **Shape:** white domed radome cylinder 1.0 m in diameter x 2.2 m, a grey cradle with side arms, a six-barrel cluster 1.5 m long under the radome, and a FLIR box on the left side. Overall height 4.7 m.

### 4.5 Mast (`Mast`), foot Y = +15, Z = 20.5
- **Main pole:** rectangular section tapering from 1.6 m to 0.7 m, raked aft 12 deg, to Z = 40.
- **Legs:** two tubular legs splay forward and outboard to feet at Y = +19, X = +/-2.6.
- **Platforms:** Z = 25 (small, railed), Z = 30 (main yardarm level), Z = 36 (upper yardarm level).
- **Yardarms:** lower is 13 m span at Z = 30, upper is 9 m span at Z = 36. Both are box-truss, swept slightly aft, with diagonal braces, signal halyards down to the bridge roof, and small ESM/IFF antennas at the tips.
- **`SPS67`:** on a forward-facing platform at Z = 31.5; a bar antenna 2.1 m wide x 0.35 m high, rotating.
- **`SPQ9B`:** on a forward platform at Z = 27 on later ships; a back-to-back slab antenna inside a 1.3 m wide flattened radome housing, rotating. Optional variant node, not present in ref1 or ref2.
- **`NavRadar`:** slotted bar 1.8 m on a platform at Z = 25 on the forward face.
- **TACAN (URN-25):** squat cylinder 1.1 m in diameter x 0.6 m on a 3 m pole at the masthead, top Z = 46, with a lightning rod above.
- **Other:** white 1.4 m radome on the forward face at about Z = 34 (ref1); 4 whip antennas (5-10 m) on the yardarm tips and stack house corners; ensign gaff aft.

### 4.6 Stacks
- Each stack house carries an uptake cluster rising 1.5 m above the house top, raked aft about 10 deg: 2 large pipes (1.9 m in diameter) for the gas turbines and 2 small pipes (0.9 m) for the generators. All are matt black, with a rolled rim cap ring and an inner sleeve visible (ref1 shows them as dark ribbed drums).
- Forward cluster centre Y = +6, top Z = 24. Aft cluster centre Y = -21, top Z = 23.
- House sides carry large louvred intake panels (3 x 2.5 m, horizontal slats in the normal map plus real depth of 0.1 m).
- Empties: `Exhaust_GT_1`, `_2` (forward) and `_3`, `_4` (aft) at the large pipe mouths, +Z along the pipe axis.

### 4.7 SPG-62 illuminators
- 2.3 m parabolic dish with a feed horn on 4 struts, a ribbed back, a yoke and a pedestal 1.8 m high.
- `SPG62_Fwd`: Y = +24.5, X = 0, base Z = 21.2.
- The two aft directors are on the centreline in tandem, not side by side (ref2). The existing names are kept: `SPG62_Aft_P` is the forward, upper one (Y = -27, base Z = 20.5); `SPG62_Aft_S` is the aft, lower one (Y = -30, base Z = 19.0).

### 4.8 Other fittings
- **SATCOM and datalink domes:** two white WSC-6 radomes (1.5 m in diameter x 1.9 m, domed cylinder) at X = +/-5 on the bridge-roof level, Y = +21; two smaller OE-82 style domes (1.0 m) on the aft block at X = +/-5, Y = -14. At least four white domes are visible around the bridge in ref1.
- **SLQ-32(V)3:** boxy faceted ESM/ECM enclosures 2.0 x 1.4 x 1.8 m on sponsons at X = +/-8.3, Y = +21, Z = 15.5.
- **Boats:** two 7 m RHIBs on the starboard side of the boat deck, end to end (Y = -11 to -4 and -3 to +4, X = +7.6, Z = 9.1), on cradles. Grey hull, black rubber collar, console and outboard leg. One slewing-arm davit (`Davit_S`: 4.5 m post plus 5 m jib) between them.
- **Life rafts:** canisters (white capsules 1.3 x 0.6 m) in racks of 3-4 at the midships break (ref1) and on the hangar sides.
- **Mk 32 torpedo tubes (`Torpedo_P`, `Torpedo_S`):** triple tubes, 3.4 m long, 0.35 m tubes in a triangular stack with domed muzzle covers and a breech band, on a training base. Y = -33.5, X = +/-7.0, Z = 9.1, on the missile deck forward of the hangars (port mount visible in ref2), stowed fore-aft.
- **Mk 38 25 mm (`Mk38_P`, `Mk38_S`):** Mod 2 stabilised mount, 1.6 m high, with a 2.2 m barrel, sensor ball and ammunition box. Y = -6, X = +/-8.6, Z = 9.1. This is a retrofit fit kept for the game rig and is not clearly visible in the references.
- **Decoy launchers:** Mk 36 SRBOC, 6-tube mortar racks (tubes 0.13 m x 1.2 m at 45 and 60 deg) with ready-service lockers, four sets at X = +/-7.5, Y = +10 and Y = -13, Z = 12.
- **Anchors:** stem anchor on the centreline in a recessed pocket and one port bow anchor in a hawse recess at Y = +66, Z = 6.5. There is no starboard bow anchor (none visible in ref1). Two chain runs, two windlass capstans (0.9 m in diameter) and chain stoppers on the forecastle at Y = +62 to +68 (ref3).
- **Mooring:** twin-bitt bollards (two 0.35 m posts 0.6 m high on a base plate, light grey) at Y = +66, +50, +36, -5, -45 and -72 on both sides; closed chocks at the deck edge beside each. The forecastle deck edge has a low rounded gunwale bar.
- **Lifelines:** three-wire lines on 1.1 m stanchions at 2 m spacing along all open deck edges; pipe rails (three bars) on the superstructure platforms. Use real thin geometry for the near LOD (4-sided tubes or alpha-tested cards), not solid walls.
- **Flight deck (Y = -77 to -53):** hinged safety nets around the sides and stern, 1.5 m wide, in 3 m frames with an alpha-tested mesh, shown horizontal as deployed in ref2. Markings: white landing circle 7.3 m in diameter centred Y = -64; white centreline and lineup lines running up the hangar centre face as two vertical white stripes (ref2); white dashed peripheral line; red and white striped foul line at the hangar face; RAST track grooves into each hangar; tie-down points as a normal-map dot grid.
- **Hangar doors (`Hangar_Door_P`, `Hangar_Door_S`):** 5.0 m wide x 5.4 m high, sectional roll-up with 8 horizontal slats, slightly recessed (0.25 m) in a framed opening. Between them is the LSO control station window and a row of deck-edge and wave-off lights above the doors.
- **Numbers and name:** bow number ("80" or "89") on both sides at Y = +60, in white block numerals 2.4 m high with a black drop shadow to the lower aft. Small 0.9 m number near the stern on both quarters at Y = -72 (ref2). Ship name on the transom in black block capitals 0.5 m high, offset to port (centre X = -4.5, Z = 2.4), as "MUSTIN" appears in ref2. Number and name are decals driven by a per-ship texture so that one mesh serves both ships.

## 5. Materials

| Material | sRGB | Rough | Metal | Normal and roughness map content |
|---|---|---|---|---|
| Hull_HazeGrey | 128,126,120 | 0.55 | 0.0 | plate seams, weld beads, slight oil-canning between frames, draft marks, scuppers; roughness lighter where worn |
| Superstructure_Grey | 132,131,126 | 0.6 | 0.0 | panel seams, door and hatch outlines, cable runs, fire stations, louvre slats |
| Deck_NonSkid | 62,64,66 | 0.9 | 0.0 | coarse grit, fore-aft application lanes (ref3), tie-down cups, scuffed lighter paths |
| FlightDeck_NonSkid | 70,71,72 | 0.9 | 0.0 | as the deck, plus tyre scuffs and RAST track |
| Marking_White | 225,225,220 | 0.8 | 0.0 | grit showing through, chipped edges |
| Marking_Red | 170,35,30 | 0.8 | 0.0 | as white |
| BootTop_Black | 22,22,24 | 0.45 | 0.0 | horizontal scum lines, salt bloom at the top edge |
| Antifoul_Red | 110,32,28 | 0.7 | 0.0 | mottling, light fouling near the waterline |
| SPY_Face | 150,148,140 | 0.4 | 0.0 | fine element lattice, frame bolts |
| VLS_Lid | 140,140,136 | 0.5 | 0.1 | lid frames, hinges, gaskets |
| Radome_White | 220,220,212 | 0.35 | 0.0 | faint panel gores, grime at the base |
| Exhaust_Black | 28,27,26 | 0.75 | 0.3 | heat discolouration, soot, ribbing |
| Glass_Bridge | 40,70,62 (green tint) | 0.08 | 0.0 | flat; opaque with strong reflection, no interior |
| Rubber_RHIB | 30,30,32 | 0.8 | 0.0 | collar seams, rubbing strake |
| Metal_Bare (barrel slide, chain, wire) | 95,95,95 | 0.4 | 0.9 | machining and link detail |
| Brass (Nixie ports) | 150,120,60 | 0.35 | 1.0 | concentric rings |
| Rope_Net (alpha-tested) | 170,160,140 | 0.9 | 0.0 | mesh pattern in alpha |

- Haze grey is the sunlit appearance target. Do not go lighter: the photos show a mid grey, not white.
- **Texturing:** PBR albedo, normal and ORM at 4096 for the hull, 4096 for the superstructure, and 2048 each for the decks and fittings atlas. Texel density is at least 40 px/m on the hull sides and at least 60 px/m on the decks. AO is baked from the high-detail mesh into the ORM red channel with the fittings in place, so there are contact shadows under the gun, VLS coaming, boats and bollards.
- **Weathering (as in the photos, restrained):**
  - Vertical rust-brown streaks (120,70,40, partial opacity) below the anchor pockets and hawse, below each scupper and overboard discharge along the midships hull (ref1 shows 6-8 of them), and at the deck-edge step at Y = -53.
  - Soot darkening on the aft faces of the stack tops and on the mast above the forward stack.
  - Lighter salt wash along the forward hull above the boot-top.
  - Darker foot traffic lanes on the deck.
  - Patchy touch-up paint rectangles of slightly different grey on the hull (ref2, port quarter).

## 6. Rig

All controls are 0-1 floats mapped linearly to the stated limits. Pivots are empties at the mechanical axis with Z up for train and X athwartships for elevation. A train control of 0.5 means pointing at the stow bearing (forward for mounts forward of amidships, aft for mounts aft, outboard-forward for the side mounts).

| Node | Children and pivots | 0-1 control mapping |
|---|---|---|
| `Mk45` | `Mk45_Train` (ring centre) > `Mk45_Elev` (trunnion, 1.6 m above deck) > `Mk45_Muzzle` (empty at the bore end, +Y out) | train +/-170 deg [P]; elevation -15 to +65 deg [P]; optional recoil 0-1 = 0 to 0.5 m slide |
| `CIWS_Fwd` (DDG-80 fit only), `CIWS_Aft` | `_Train` > `_Elev` > `_Muzzle` | train +/-150 deg; elevation -25 to +85 deg [P]; barrel spin 0-1 = one revolution |
| `SPG62_Fwd`, `SPG62_Aft_P`, `SPG62_Aft_S` | `_Train` > `_Elev` | train +/-180 deg; elevation -5 to +85 deg [E] |
| `Mk38_P`, `Mk38_S` | `_Train` > `_Elev` > `_Muzzle` | train +/-120 deg about the outboard beam [E]; elevation -20 to +40 deg [P] |
| `Torpedo_P`, `Torpedo_S` | `_Train` (base centre), `_Muzzle_1..3` | train 0 (stowed fore-aft) to 1 = 45 deg outboard [E]; no elevation |
| `SPS67` | `SPS67_Rot` | continuous, 0-1 = 360 deg (15 rpm in game) |
| `NavRadar` | `NavRadar_Rot` | continuous, 0-1 = 360 deg (24 rpm) |
| `SPQ9B` (variant) | `SPQ9B_Rot` | continuous, 0-1 = 360 deg (30 rpm) |
| `Hangar_Door_P`, `Hangar_Door_S` | pivot at the door head; slats slide up | 0 = closed, 1 = open (5.4 m travel) |
| `Davit_S` | `Davit_S_Slew` | 0 = stowed inboard, 1 = 110 deg outboard |
| `Rudder_P`, `Rudder_S` | stock axis | 0-1 = -35 to +35 deg |
| `Prop_P`, `Prop_S` | shaft axis | continuous, 0-1 = 360 deg |
| `Exhaust_GT_1..4` | empties at the uptake mouths | effect anchors only |
| `VLS_Fwd_Cell_01..32`, `VLS_Aft_Cell_01..64` | empties at the lid centres | launch anchors only |

- Nodes new to this spec: `SPQ9B`, `Hangar_Door_P/S`, `Davit_S`, `Rudder_P/S`, `Prop_P/S`. All other names are the existing game rig names, unchanged.
- Clearance checks to build in: Mk45 at -15 deg must clear the lifelines and the VLS coaming; CIWS_Aft must clear the SPG-62 pedestals.

## 7. LOD and budgets

| LOD | Range | Triangles | Content |
|---|---|---|---|
| LOD0 | 0-450 m | 75k target, 90k maximum | everything above |
| LOD1 | 450-1400 m | 22-28k | small parts hidden, curves reduced |
| LOD2 | beyond 1400 m | about 5k | hull, deckhouse blocks, stacks, simplified mast, gun, SPY faces, domes |

**LOD0 allocation (triangles):** hull with underwater body 14k; deckhouses and hangars 16k; mast and antennas 9k; gun 3k; both VLS 5k; CIWS, SPG-62s, Mk 38s and torpedo tubes 9k; stacks 4k; boats, davit and rafts 4k; deck fittings, lifelines and nets 9k; miscellaneous 2k.

**Hidden beyond 450 m:** lifelines and stanchions, flight deck net frames, bollards, chocks, capstans and anchor chain, life rings, raft canisters, whip antennas, halyards, mast platform railings, yardarm braces, door handles and hinges, SRBOC tubes, the davit jib, the Mk45 door detail, VLS lid frames (baked to the normal map), propellers, rudders and bilge keels. Bow numbers, deck markings and the SPY faces stay, as texture.

**LOD2:** one material and one 1024 atlas baked from LOD0, including AO and the markings. The Mk45 train pivot and the radar rotators are kept; other controls are dropped. LOD2 must keep the two-mass silhouette with the gap, the raked mast and both stack clusters.

Shading is smooth with weighted normals. Hard edges are used only at real creases: the knuckle, the deck edge, the deckhouse facets and the gun shield facets. No draw call is used only for a far-hidden part.

## 8. What the player notices first at RTS height (priority order)

1. Plan shape of the hull: fine pointed bow widening to a very broad square stern, with the dark grey decks against lighter grey sides.
2. Two separate superstructure masses with the midships gap, and the octagonal chamfered forward deckhouse.
3. The tall aft-raked mast with two yardarms: the single strongest silhouette cue in any oblique view.
4. Two black uptake clusters on faceted stack houses.
5. The flight deck with its white circle and lineup lines, the twin hangar doors and the VLS between the hangars.
6. The foredeck group: gun shield with long barrel, red training circle and the raised VLS lid grid.
7. Four SPY octagons on the deckhouse corners (aft pair higher than the forward pair).
8. White domes (SATCOM and CIWS) against the grey, and the SPG-62 dishes.
9. The white shadowed bow number, the black boot-top line and the sheer rise to the raked stem.
10. At zoom: boats in the gap, lifelines, nets, rust streaks and the transom name.

## Revision 2 (2026-12-04, Takeru's DDG-81 model refs 4-9)
- Aft deckhouse narrowed to 11.6 m (hw 5.8, from the main deck to 14.4), stack house hw 5.0 to 21.5; stepped
  SPG-62 platforms (16.8 / 19.0) behind it, CIWS on its own pedestal ahead of the aft VLS.
- 01 level flush with the hull side under each mass only; between them (y -25..0) a well down to the main deck
  holding the two RHIBs, the starboard davit between them (jib stows fore-aft, trains outboard 0-180), the Mk 38s
  on raised tubs and the raft racks.
- Hangar block full width, flush with the hull, roof at the 01 level (aft VLS on it), concave fairings down to
  the flight deck; hangar doors 4.7 m.
- Forward stack house hw 5.4 on an 02-level ledge (hw 7.4). Uptakes: fore-aft triple of flared, ribbed bells
  (gas turbine, generator, gas turbine).
