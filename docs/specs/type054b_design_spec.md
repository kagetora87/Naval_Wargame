# Type 054B (Jiangkai III) frigate, 545 Luohe: 3D model design spec

Target: game-ready Type 054B, pennant 545, for a Godot 4 naval RTS (camera 150-600 m, occasionally ~30 m). Model only: hull, superstructure, sensors, weapon mounts, all moving parts rigged; no weapon functionality. Built by Blender scripts: hull lofted through the station table, deckhouses lofted from plan-view rings in height.

**Coordinates:** 1 unit = 1 m, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships at half LOA. Ship spans Y = -73.5 (transom top) to +73.5 (stem head). Bearings are degrees from the bow, positive to starboard.

**References** (all in `docs/reference/type054b/`): ref1 = real photo, starboard bow (primary); ref2 = real photo, port stern quarter; ref3/ref4 = third-party 3D model, port bow low and starboard overhead; ref5/ref6 = VLS lids closed/open; ref7-9 = Type 1130; ref10-12 = HHQ-10.

**Confidence tags:** [P] published figure as given in the owner's brief (not re-checked by me; the brief itself marks length and beam as estimates). [E] estimated from the photos. Everything in the station and block tables is [E]. Heights were scaled from ref1 and ref2 by taking the hangar as about 5.4 m high; expect +/-10 %.

**Reference conflicts (photos win over the ref3/4 model)**
1. Gun shield: the model is angular with an exposed cradle; ref1 shows a smooth cupola with a rounded back and roof. Build the ref1 shape.
2. Gun deck ring: the model has a bright yellow ring with a notch; ref1 shows a thin pale ring, complete. Build ref1.
3. Boat bay door: the model has a horizontally slatted shutter; ref1 and ref2 show a smooth flush panel with a dark vertical strip at its forward edge. Build the photos.
4. Stack top: the model shows a light open well with four pipes; ref2 shows the stack top painted black. Build the four pipes in a well, painted black.
5. Flight deck: the model has a yellow dashed line and a single-ring pattern; ref2 shows white markings only, a double circle on a line grid. Build ref2. The deck number 545 in the model cannot be confirmed in ref2 (too blurred): see open questions.
6. HHQ-10 side arm: the brochure (ref10) puts the arm on the launcher's left, the real photo (ref12) and ref11 on its right. Build the right.
7. Weathering: the model has a heavily rusted red underbody; ref1 shows a new, clean ship. Build clean.
8. The blue strip on the model's aft mast is a render artefact. Ignore it.

## 1. Principal dimensions

| Item | Value | Tag |
|---|---|---|
| Length overall | 147.0 m | [P] (published estimate 147-150) |
| Length on waterline | 141.4 m | [E] |
| Beam, maximum (at the knuckle) | 17.4 m | [P] (published estimate 17-17.5) |
| Beam at waterline | 15.8 m | [E] |
| Draft, keel | 5.3 m | [E] |
| Draft, sonar bulb | 6.3 m | [E] |
| Freeboard at stem head | 8.0 m | [E] |
| Freeboard amidships (knuckle) | 5.2 m | [E] |
| Freeboard at flight deck | 5.0 m | [E] |
| Top of forward mast (radar head) | Z = 25.8, whiskers to 27.0 | [E] |
| Top of aft mast (highest point) | Z = 33.0 | [E] |

Waterline stem at Y = +68.5 (stem overhang 5.0 m); waterline transom at Y = -72.9.

## 2. Hull

### 2.1 Station table (half-breadths in m, per side)

The hull has one knuckle. Forward of Y = +25 and aft of Y = -48 it is the open deck edge. Between them the side plating carries on upward, flush, as the superstructure wall (section 3), and the knuckle is only a crease.

| Stn | Y | Half-breadth at WL | Half-breadth at knuckle / deck edge | Knuckle and deck Z | Keel Z | Note |
|---|---|---|---|---|---|---|
| 0 | -73.5 | - | 7.60 | 5.0 | - | transom top edge |
| 1 | -72.9 | 7.0 | 7.65 | 5.0 | -0.4 | transom at waterline |
| 2 | -65 | 7.4 | 8.10 | 5.0 | -1.6 | flight deck; propellers |
| 3 | -55 | 7.7 | 8.45 | 5.0 | -3.0 | flight deck |
| 4 | -48 | 7.8 | 8.55 | 5.0 | -3.8 | hangar face; wall above from here forward |
| 5 | -35 | 7.9 | 8.70 | 5.1 | -5.0 | |
| 6 | -20 | 7.9 | 8.70 | 5.2 | -5.3 | |
| 7 | -5 | 7.9 | 8.70 | 5.2 | -5.3 | maximum section, missile well above |
| 8 | 10 | 7.6 | 8.60 | 5.4 | -5.3 | under the bridge |
| 9 | 22 | 6.8 | 8.20 | 5.8 | -5.3 | open deck forward of Y = +25 |
| 10 | 33 | 5.5 | 7.40 | 6.2 | -5.3 | |
| 11 | 43 | 4.1 | 6.30 | 6.7 | -5.3 | VLS |
| 12 | 52 | 2.8 | 4.90 | 7.1 | -5.2 | gun at Y = +49 |
| 13 | 60 | 1.5 | 3.30 | 7.5 | -5.0 | bow number |
| 14 | 66 | 0.5 | 1.90 | 7.75 | -4.2 | bulb root below |
| 15 | 68.5 | 0.0 | 1.20 | 7.85 | - | stem at waterline |
| 16 | 71.5 | - | 0.55 | 7.95 | - | stem in overhang |
| 17 | 73.5 | - | 0.20 | 8.0 | - | stem head, 0.2 m radius nose |

Loft with at least 24 points per half-section and a smooth spline between stations (no visible facets at 30 m). Sections are V-shaped forward, U-shaped amidships, flat and wide aft.

### 2.2 Shape notes
- **Flare and knuckle:** below the knuckle the side flares out, about 9 deg from vertical amidships, growing to about 25 deg at the bow, slightly concave in section forward of Y = +45. Above the knuckle the walls lean inboard 9 deg. The knuckle is one hard edge the full length of the ship; it is the long highlight break in ref1. The deck line rises 2.8 m from amidships to the stem in a gentle concave curve and is nearly flat aft.
- **Stem:** straight, raked about 32 deg from vertical, with a tight rounded nose. One stem anchor sits in a recessed pocket on the centreline at Z = 4.6 (the dark shape at the stem in ref1 and ref3). No side anchors.
- **Bulbous bow (sonar):** teardrop bulb, Y = +60 to +71, centre Z = -4.3, 3.6 m wide and 4.0 m deep, lowest point Z = -6.3, joined to the forefoot by a concave neck (ref3, ref4). Painted antifouling red like the rest of the underbody.
- **Underwater body:** keel flat at Z = -5.3 from Y = -25 to +55, rising aft to the transom immersion of 0.4 m. Two shafts with A-brackets; two 5-bladed propellers 4.0 m in diameter at Y = -64, X = +/-4.0; two spade rudders (2.6 m chord, 3.4 m deep) at Y = -68.5, X = +/-4.0. Bilge keels Y = -18 to +8. Two pairs of stabiliser fins (2.8 m span, 1.6 m chord, angled 35 deg below horizontal) at Y = +12 and Y = -22 (ref3, ref4).
- **Transom (ref2):** flat, raked so the top is 0.6 m aft of the waterline, square corners with a 0.3 m radius. Openings, all dark recesses 0.4 m deep with a rim:
  - towed-array port: round, 1.0 m diameter, X = -0.4, Z = 2.3;
  - three mooring ports: round, 0.5 m diameter, at X = -3.8, +3.2 and +5.0, Z = 3.0;
  - `VDS_Door`: flush rectangular door 2.0 m wide x 1.8 m high, X = +0.6 to +2.6, Z = 0.9 to 2.7. Not confirmed in ref2 (open question).
  - Two more 0.5 m mooring ports on each hull side at Y = -66 and -58, Z = 3.2.
- **Bow side details (ref1):** five small dark rectangular recesses (0.6 x 0.3 m) on each bow between Y = +50 and +68, 0.5 to 1.6 m below the deck edge; one flush tilted rectangular panel outline (2.5 x 1.5 m) below the number at Y = +60, Z = 2.5 (normal map only).
- **Boot topping:** black band Z = -0.2 to +0.4, level with the waterline, not the sheer. Antifouling red below.
- **Nothing shows through the waterline:** the hull is one closed watertight mesh with a closed bottom. No deck, well, hangar or recess face goes below Z = 4.8.

## 3. Superstructure

All outer walls from Y = -48 to +25 are flush with the hull side and lean inboard **9 deg** [E] from the knuckle. Flat panels, sharp corners. Extents are at the block base; a leaning wall moves inboard by tan(lean) x height.

| Block (node name) | Y aft to fwd (at base) | Half-width X at base | Z base to top | Plan outline and lean |
|---|---|---|---|---|
| CIWS_House | 19.5 to 31.0 | 5.0 aft, 3.6 at the front | 5.6 to 9.4 | hexagon: straight sides to Y = 27, then 45 deg chamfers to a 3.0 m wide front; walls lean 12 deg; aft end runs into the bridge front |
| Deckhouse_Fwd | -1.0 to 19.0 | hull knuckle (8.7 to 8.3) | knuckle to 11.6 | follows the hull side; sides lean 9 deg; front face leans back 27 deg (Y = 19.0 at the base, 16.0 at the top); aft face leans forward 10 deg |
| Fairing_Fwd_P / _S | 16.0 to 25.0 | in the side-wall plane | deck edge to 11.6 | the side wall's forward edge is a concave quarter-curve falling from the bridge corner (Y = 16, Z = 11.6) to the deck edge at Y = 25 (ref1, ref4); 0.3 m thick |
| Bridge | 7.5 to 16.0 | flush with Deckhouse_Fwd top (7.6) | 11.6 to 14.3 | full width; sides lean 9 deg; front leans back 8 deg; front corners chamfered 45 deg over 1.5 m |
| Mast_Fwd shaft | 0.5 to 7.5 | 2.6 | 11.6 to 19.0 | rectangle tapering to Y = 2.0 to 6.2, half-width 1.75 at the top |
| Mast_Fwd collar | 1.6 to 6.4 | 2.1 | 19.0 to 22.0 | steps out 0.35 m over the shaft at Z = 19.6, then tapers to Y = 1.9 to 6.1, half-width 1.9; one flat array panel (1.4 m square, 0.05 m proud) on each of its four faces |
| Missile_Well | -15.0 to -1.0 | hull knuckle (8.7) | floor 5.2, bulwark top 8.6 | open-topped; bulwarks are the flush side walls, 0.3 m thick, leaning 9 deg |
| Deckhouse_Aft | -48.0 to -15.0 | hull knuckle (8.7 to 8.55) | knuckle to 10.4 | follows the hull side; forward face vertical; aft (hangar) face leans forward 12 deg (Y = -48.0 at the deck, -46.9 at the roof) |
| Fairing_Aft_P / _S | -51.0 to -48.0 | in the side-wall plane | 5.0 to 10.4 | concave curve from the hangar roof corner down to the flight deck edge (ref2) |
| Mast_Aft base | -22.0 to -16.0 | 2.8 | 10.4 to 24.0 | four-sided pyramid tapering to Y = -19.6 to -18.4, half-width 0.5 |
| Stack | -31.5 to -22.0 | 3.4 | 10.4 to 16.6 | hexagon elongated fore-aft (45 deg chamfers 1.5 m long at the aft corners); walls lean 12 deg; forward end runs into Mast_Aft base |
| HHQ10_Plinth | -46.0 to -43.0 | 1.8 | 10.4 to 11.0 | rectangle with chamfered top edge |
| Flight_Control_Cabin | -47.6 to -46.4 | X = -7.0 to -5.2 (port only) | 8.0 to 9.8 | box standing 0.6 m proud of the hangar face at the upper port corner, one aft-facing window (ref2) |
| Hangar_Interior | -47.0 to -31.0 | 3.0 | 5.0 to 9.9 | plain dark-grey room, seen only through the open door |

**Step-downs to reproduce**
- **Bow on (ref1, ref3):** clean foredeck, gun, flush VLS, low CIWS house, the 27 deg sloped bridge front with the window band on top, then the forward mast tower with its rotating head.
- **Profile (ref1):** wall tops at three heights: forward block 11.6, well bulwark 8.6, aft block and hangar 10.4. The well shows as a notch between the two masses.
- **Stern on (ref2):** flight deck 5.0, hangar face with one centred door, hangar roof 10.4 with the HHQ-10, black stack top, aft mast highest of all.

**Windows:** Bridge has one band, Z = 12.4 to 13.6: 7 panes across the front, 1 on each chamfer, 3 on each side (panes 1.1 x 1.2 m, 0.2 m mullions), with a 0.25 m brow above (ref1, ref9 style). Glass is opaque and reflective over a dark backing; no interior.

**Side wall details (ref1, ref2; both sides unless noted):** rounded-corner door outline 3 x 2 m at Y = +3 on Deckhouse_Fwd; rounded outline 4 x 2 m in the well bulwark at Y = -8; `BoatBay_Door` and `Torpedo_Door` (section 4.9); small personnel door outlines at Y = -40 and -44. All outlines are normal-map seams except the two rigged doors.

## 4. Named fittings

### 4.1 100 mm gun (node `Gun100`), train axis Y = +49.0, X = 0, deck Z = 7.0
- **Ring base:** 3.4 m diameter, 0.35 m high, with a bolted flange.
- **Shield (ref1):** smooth low-observable cupola 4.4 long x 3.4 wide x 2.9 high. Flat vertical sides; the roof and back are one continuous curve (about 1.4 m radius) from the roof down to the base; the front is two flat facets meeting at a vertical slot for the cradle. Access door outline on the port side.
- **Cradle and barrel:** boxy cradle with a rounded mantlet standing 0.9 m out of the slot. Barrel 5.5 m (55 calibres [P] for the H/PJ-87 family), 0.20 m diameter at the cradle tapering to 0.13 m, with a 0.5 m thicker muzzle section. Trunnion 0.9 m forward of the train axis, 1.9 m above the deck.
- **Deck ring:** thin pale-yellow line, 6.0 m radius, complete circle, clipped at the deck edge (ref1).

### 4.2 VLS (node `VLS`), centre Y = +39.0, X = 0
- 32 cells [P] in four 8-cell modules, two abreast and two fore-aft. Each module is 2 columns x 4 rows with a 0.75 m exhaust vent strip between its columns (ref5, ref6: these show the Type 054A launcher; the 054B is assumed to use the same pattern [E]).
- **Plinth:** Y = 35.0 to 43.0, X = +/-3.3, top Z = 7.0 (0.3 to 0.7 m above the sloping deck), dark grey, with a bevelled coaming.
- **Columns** (lid centres): X = -2.45, -0.75, +0.75, +2.45. **Rows** (lid centres, row 1 forward): Y = 42.525, 41.575, 40.625, 39.675, 38.325, 37.375, 36.425, 35.475.
- **Lids:** `VLS_Lid_01..32`, each 0.95 m (X) x 0.85 m (Y) x 0.08 m, with a raised frame, two hinge lugs and an actuator strut (ref5). Numbered row by row from the forward port corner: 01 = row 1, X = -2.45; 04 = row 1, X = +2.45; 32 = row 8, X = +2.45.
- **Hinges:** axis fore-aft (along Y), on the lid edge away from its module's vent strip, at Z = 7.0. Opening angle 90 deg [E].

| Column X | Hinge line X | Lid swings toward |
|---|---|---|
| -2.45 | -2.925 | port (-X) |
| -0.75 | -0.275 | centreline (+X) |
| +0.75 | +0.275 | centreline (-X) |
| +2.45 | +2.925 | starboard (+X) |

  Open, the two inner columns stand back to back 0.55 m apart (the double row of raised lids in ref6).
- **Cell pits:** under each lid a 0.8 m square pit 1.0 m deep with a dark canister cap at the bottom. Vent strips have a fixed grating (normal map).
- **Empties:** `VLS_Cell_01..32` at the lid centres, Z = 7.0, +Z up.

### 4.3 Type 1130 CIWS (node `CIWS`), train axis Y = +25.5, X = 0, base Z = 9.4 (roof of CIWS_House)
- **Mount (ref7-9):** turntable ring 2.6 m in diameter; body 3.2 m wide x 2.4 long x 2.0 high made of a centre cradle bay between two side housings, each with a large round drum cover (1.5 m diameter, bolted rim, small hatch) on its outer face.
- **Gun:** 11 barrels [P] in a ring 0.42 m in diameter, 2.3 m long from the trunnion, black, with two clamp discs. The rear half sits in a tapered open lattice shroud (triangulated plate frame, light grey): real geometry at LOD0. Trunnion 1.25 m above the base, on the train axis. Muzzle swing radius 2.5 m.
- **On-mount sensors (ref7, ref9):** tracking radar on the mount's port rear corner: a yoke post to 3.0 m carrying a 1.2 m dish with a shallow conical radome. EO director on the starboard rear corner: tapered post to 2.6 m carrying a 0.7 m ball head with a flat window. Both turn with the mount; each elevates on its own node. Overall height 3.9 m.
- Rail around the house roof, 0.9 m high, at least 3.0 m from the train axis.

### 4.4 HHQ-10 (node `HHQ10`), train axis Y = -44.5, X = 0, base Z = 11.0 (on HHQ10_Plinth)
- **Form (ref10-12):** faceted turntable base 1.9 m in diameter and 0.5 m high; one side arm (tower 0.9 wide x 1.6 long x 2.6 high) on the launcher's own right, with three raised access panels on its outer face; launcher box 2.6 long x 1.9 wide x 1.7 high carried on a trunnion 2.2 m above the base. The box cross-section is an octagon with a rectangular notch in the lower middle; the front face holds 24 [P] round tube mouths (0.22 m diameter) with flat covers; the rear is a plain cover of the same outline.
- Tube covers are dull red discs when loaded (ref12). Use red.
- Stowed pointing aft, level. Overall height 3.2 m; swing radius 2.0 m.

### 4.5 Anti-ship missile launchers (`YJ83_P`, `YJ83_S`), in the Missile_Well
- Two quad launchers [P], fixed (the real mounts do not train or elevate), set athwartships and crossed (ref4): `YJ83_P` at Y = -4.5 fires to port, `YJ83_S` at Y = -10.5 fires to starboard.
- Each: four box canisters (0.8 m square x 6.0 m, ribbed, with a domed square front cover and a flat rear cover) in a 2 x 2 pack, raised 15 deg [E], on an open lattice cradle (welded tube frame, real geometry). Pack centre X = 0; rear end 0.5 m above the well floor; front top edge at about Z = 8.9, 0.3 m above the bulwark.
- Blast deflector plates on the well floor behind each pack; ladders and lockers along the bulwark insides (normal map plus a few low boxes shaped as lockers with lids and hinges).
- Empties: `YJ83_P_Muzzle_1..4`, `YJ83_S_Muzzle_1..4` at the front cover centres, +Y of the empty along the canister axis.

### 4.6 Forward mast and main radar
- `Radar_Main` (empty at X = 0, Y = +4.0, Z = 22.1) > `Radar_Main_Rot`: the rotating head [P: dual-face rotating AESA]. A wedge: base 3.4 m (through the faces) x 3.0 m wide, top 1.8 m x 2.6 m, height 3.7 m (to Z = 25.8). The two opposite array faces lean back 12 deg and each carries a flat array panel 2.6 wide x 3.0 high, 0.06 m proud, in a 0.12 m frame, a lighter and warmer grey than the housing. The other two sides are plain trapezoids with one access panel. Four thin whisker rods (1.4 m) splay from the top corners (ref1, ref3) and turn with the head.
- A 0.25 m bearing ring sits between collar and head.
- **On the bridge roof (Z = 14.3):**
  - `Director_Fwd` at Y = +11.5, X = 0: fire-control director, 1.6 m pedestal, yoke, 1.4 m dish with domed radome and ribbed back (ref3, ref4).
  - `NavRadar_Fwd` at Y = +14.4, X = 0: 1.8 m slotted bar on a 1.6 m post (ref4).
  - Two small white domes (1.3 m diameter on 1.2 m posts) at Y = +10, X = +/-4.0 (ref1, ref3).
  - Pipe rail around the roof edge; two signal lamps; four whip antennas (6 m) at the roof corners.
- **SATCOM domes:** two white domed radomes 2.2 m in diameter x 2.6 m high on the Deckhouse_Fwd top (Z = 11.6) at Y = +1.5, X = +/-5.4 (starboard one in ref1, port one in ref3).
- Life raft canisters (white capsules 1.3 x 0.6 m) in a row of four on each side of the Deckhouse_Fwd top at Y = -0.5 to +6, X = +/-6.8 (ref4).

### 4.7 Aft mast, EW and stack
- **Mast_Aft pole:** from the pyramid top (Z = 24.0) a tapered round pole 0.6 to 0.3 m in diameter to Z = 31.5. Yardarm at Z = 24.6, 7.0 m span, tapered box section with small antennas at the tips; platforms at Z = 26.5 and 28.5; top radome (cylinder 0.9 m diameter x 1.2 m with a domed cap) to Z = 33.0, lightning rod above. Signal halyards from the yardarm to the deck at Y = -24 (ref3).
- `NavRadar_Aft`: 1.8 m slotted bar on the Z = 26.5 platform, aft side (ref4).
- **EW sponsons** `EW_P`, `EW_S` [P]: faceted boxes 1.6 long x 1.2 wide x 1.8 high, centred X = +/-2.9, Y = -19, Z = 17.7, on tapered brackets off the pyramid faces; the outboard face leans back 15 deg and carries a flat panel (ref1 shows them either side at mid-height).
- **Stack:** on each side of the upper casing, 8 dark louvre panels in 2 rows x 4 (each 1.0 x 1.4 m, 0.1 m recessed, slats in the normal map) (ref1). The top 1.3 m of the casing is black (ref2). Top face is a well 0.8 m deep holding four uptake pipes 1.2 m in diameter in a 2 x 2 group at Y = -25.5 and -28.5, X = +/-1.0, each with a rolled rim and inner sleeve, ending 0.3 m below the rim (ref4).
- Empties: `Exhaust_Diesel_1..4` at the pipe mouths (Z = 16.3), +Z up.

### 4.8 Decoy launchers (`Decoy_P`, `Decoy_S`), Y = -37.0, X = -5.2 / +5.2, base Z = 10.4
- Type 726, 24 tubes [P]: tube pack 1.5 wide x 1.0 high x 1.6 long holding 3 rows x 8 tubes (0.14 m bore, dark mouths), in a U-shaped yoke on a 0.9 m pedestal with a ready-use locker beside it. Trunnion 1.3 m above the deck. Swing radius 1.3 m. Thin yellow deck ring 1.6 m radius (ref4).
- Starboard position is from ref4; a box with a dark face at the matching port position shows in ref2. Port position is [E].

### 4.9 Doors, boats, torpedoes
- **`Hangar_Door`:** one door, centred, 5.4 m wide x 4.6 m high (ref2), in a 0.25 m deep frame on the leaning hangar face; outer face textured as a roller shutter with 12 horizontal slats.
- **`BoatBay_Door_P` / `_S`:** smooth flush panel Y = -30.5 to -23.0, Z = 6.0 to 9.2 (7.5 x 3.2 m), with a dark louvred vertical strip 0.8 m wide at its forward edge (Y = -23.0 to -22.2) (ref1 starboard, ref2 port). Behind it a recess 4.5 m deep holding one 7 m RHIB on a cradle (grey hull, black collar, console, outboard leg) and a folded davit arm.
- **`Torpedo_Door_P` / `_S`** [E, proposed]: flush rounded-corner door 2.2 m long x 1.3 m high at Y = -38.0 to -35.8, Z = 6.2 to 7.5, where ref1 and the model show a small rounded hatch aft of the boat bay. Behind each, a fixed triple 324 mm launcher [P] pointing straight outboard: three tubes 0.4 m in diameter x 2.9 m in a triangle stack with domed muzzle caps, mouths 0.4 m inside the wall. Real torpedo positions are not published.
- **`VDS_Door`:** see 2.2.

### 4.10 Other fittings
- **Foredeck:** kept clean (ref1). Jackstaff at Y = +72; one flush anchor-chain hatch and two small capstans (0.7 m) at Y = +63 to +67; four twin-bitt bollards per side at Y = +66, +55, +44, +30 with closed chocks at the deck edge.
- **Rails:** three-bar rails on 1.1 m stanchions at 2 m spacing along the foredeck edge, the CIWS house roof, the bridge roof, both superstructure tops and the well bulwark tops. Thin real geometry (4-sided tubes) or alpha-tested cards at LOD0.
- **Flight deck (Y = -73.5 to -48.0), markings from ref2, all white, 0.15 m lines:** outer circle 9.0 m in diameter and inner circle 4.5 m in diameter, both centred Y = -61, X = 0; one athwartships line through the centre from edge to edge; two fore-aft lines at X = +/-1.3 from the hangar door to Y = -68; a rectangular border 0.8 m inside the deck edge. Tie-down points as a normal-map dot grid. Deck-edge safety nets 1.2 m wide in 3 m frames (alpha-tested mesh), shown horizontal. Ensign staff at Y = -73, X = 0.
- **Hull number:** "545" on both bows, centre Y = +58, digit tops 1.0 m below the deck edge, white block numerals 2.6 m high [E], 5.4 m total width, with a black drop shadow offset to the reader's lower right on **both** sides (so the shadow falls forward on the starboard side and aft on the port side). Each side has its own unmirrored UV island so the number reads 5-4-5 left to right on both.
- **Flag:** national flag on a short gaff on the forward mast shaft at Z = 20 (ref1); optional cloth card.

## 5. Materials

| Material | sRGB | Rough | Metal | Normal and roughness map content |
|---|---|---|---|---|
| Hull_LightGrey | 168,173,176 | 0.55 | 0.0 | plate seams, weld lines, slight oil-canning, bow recesses, draft marks, door outlines |
| Superstructure_LightGrey | 172,177,180 | 0.6 | 0.0 | panel seams, door and hatch outlines with hinges and dogs, cable runs, ladders, lamp fittings |
| Deck_NonSkid | 70,78,90 (dark blue-grey) | 0.9 | 0.0 | coarse grit, application lanes, tie-down cups, lighter worn paths |
| FlightDeck_NonSkid | 66,72,82 | 0.9 | 0.0 | as the deck, plus tyre scuffs and the tie-down grid |
| Marking_White | 228,228,224 | 0.8 | 0.0 | grit showing through, slightly chipped edges |
| Marking_PaleYellow | 205,190,120 | 0.8 | 0.0 | as white (gun and decoy rings) |
| Number_Shadow_Black | 25,25,28 | 0.6 | 0.0 | flat |
| BootTop_Black | 22,22,24 | 0.45 | 0.0 | horizontal scum lines, salt bloom at the top edge |
| Antifoul_Red | 140,42,38 | 0.7 | 0.0 | light mottling only |
| Array_Face | 186,186,180 | 0.4 | 0.0 | fine element lattice, frame bolts |
| VLS_Lid | 120,126,134 | 0.5 | 0.1 | lid frames, hinge lugs, gasket line |
| Radome_White | 226,226,220 | 0.35 | 0.0 | faint gores, grime at the base |
| Exhaust_Black | 28,27,26 | 0.75 | 0.3 | soot, heat tint, pipe ribbing |
| Louvre_Dark | 38,40,44 | 0.6 | 0.2 | horizontal slats, frame |
| Glass_Bridge | 30,48,50 (dark green-blue) | 0.08 | 0.0 | flat; opaque, strongly reflective |
| Gun_Black (CIWS barrels) | 30,30,32 | 0.4 | 0.8 | barrel flutes, clamp bolts |
| Metal_Bare (chain, wire, prop shafts) | 95,95,95 | 0.4 | 0.9 | link and machining detail |
| Bronze_Prop | 150,115,60 | 0.35 | 1.0 | blade polish marks |
| Cover_Red (HHQ-10 tube covers) | 175,40,35 | 0.6 | 0.0 | disc rims |
| Rubber_RHIB | 30,30,32 | 0.8 | 0.0 | collar seams |
| Net (alpha-tested) | 150,150,145 | 0.9 | 0.0 | mesh in alpha |
| Hangar_Interior | 90,95,98 | 0.8 | 0.0 | frames and stiffeners, low detail |

- The light grey is the sunlit target from ref1 and ref2: a pale, slightly blue grey, clearly lighter than the DDG. Do not go to white.
- **Weathering level: low** (new ship in ref1). Keep to: faint vertical streaks (grey-brown 120,95,75 at 15 % opacity) under the bow recesses, scuppers and the stem anchor; a thin salt line above the boot top forward; light soot on the black stack top and the aft mast base behind it; slightly darker traffic lanes on decks. No rust patches, no red-brown streaks on the topsides.

## 6. Textures

| Set | Size | Covers |
|---|---|---|
| Hull (albedo, normal, ORM) | 4096 | hull sides both sides unmirrored at the bow numbers, transom, underbody |
| Superstructure | 4096 | all deckhouse blocks, masts, stack, hangar face and interior |
| Decks | 2048 | foredeck, block tops, well floor, flight deck with markings |
| Fittings atlas | 2048 | gun, CIWS, HHQ-10, VLS, YJ-83, decoys, radars, domes, boats, small parts |
| Far atlas | 1024 | LOD2 bake of everything, with AO and markings |

Texel density at least 40 px/m on hull sides and 60 px/m on decks. AO baked into the ORM red channel with fittings in place (contact shadows under the gun, VLS plinth, launchers, domes). BC7, keep the `.import` files. Mirrored UVs are allowed only where there is no text or marking.

## 7. Rig

All controls are 0-1 floats mapped linearly to the limits below. Pivots are empties on the mechanical axis: train turns about +Z, elevation about the across axis (local X). For train, 0.5 = stow bearing. Hinged covers: 0 = closed, 1 = open.

| Node | Children and pivot (X, Y, Z) | Limits and stow |
|---|---|---|
| `Gun100` | `Gun100_Train` (0, 49.0, 7.0) > `Gun100_Elev` (trunnion 0.9 m forward, Z = 8.9) > `Gun100_Muzzle` (bore end, +Y out) | train +/-150 deg about the bow [E]; blind arc 150 to 210 deg (CIWS house, bridge). Elevation -5 to +85 deg [E]. Stow: bow, 0 deg |
| `VLS` | `VLS_Lid_01..32` (hinge lines in 4.2, Z = 7.0); `VLS_Cell_01..32` | each lid 0 to 90 deg about its fore-aft hinge, direction per the table in 4.2 |
| `CIWS` | `CIWS_Train` (0, 25.5, 9.4) > `CIWS_Elev` (Z = 10.65) > `CIWS_Barrel_Roll` > `CIWS_Muzzle`; also under Train: `CIWS_Radar_Elev` (Z = 12.4), `CIWS_EO_Elev` (Z = 12.0) | train +/-150 deg about the bow [E]; blind arc 150 to 210 deg (bridge front). Elevation -15 to +85 deg [E]; sensors follow the same angle. Roll continuous, 0-1 = 360 deg. Stow: bow, 0 deg |
| `HHQ10` | `HHQ10_Train` (0, -44.5, 11.0) > `HHQ10_Elev` (Z = 13.2) > `HHQ10_Muzzle` (face centre) | train +/-160 deg about the stern [E]; blind arc 340 to 20 deg (stack, aft mast). Elevation -5 to +80 deg [E]. Stow: stern, 0 deg |
| `Decoy_P`, `Decoy_S` | `_Train` (-/+5.2, -37.0, 10.4) > `_Elev` (Z = 11.7) > `_Muzzle` | train +/-80 deg about the outboard beam [E]; blind arc is the inboard half. Elevation 0 to +60 deg [E]. Stow: outboard beam, +30 deg |
| `Director_Fwd` | `Director_Fwd_Train` (0, 11.5, 14.3) > `Director_Fwd_Elev` (Z = 16.3) | train +/-170 deg about the bow; blind arc 170 to 190 deg (mast). Elevation -5 to +85 deg [E]. Stow: bow, 0 deg |
| `Radar_Main` | `Radar_Main_Rot` (0, 4.0, 22.1), axis +Z | continuous, 0-1 = 360 deg (suggest 30 rpm) |
| `NavRadar_Fwd` | `NavRadar_Fwd_Rot` (0, 14.4, 15.9), axis +Z | continuous (24 rpm) |
| `NavRadar_Aft` | `NavRadar_Aft_Rot` (0, -19.9, 27.0), axis +Z | continuous (24 rpm) |
| `Hangar_Door` | hinge along X at the door head (Y = -47.0, Z = 9.6) | 0 to 88 deg, swinging inward and up to lie under the hangar ceiling. Simplification of the real roller shutter so that one node does it (open question) |
| `BoatBay_Door_P`, `_S` | slide along +Y, 0.15 m inside the wall face | 0 to 7.6 m forward into a pocket inside the wall (Y = -22.9 to -15.4) |
| `Torpedo_Door_P`, `_S` | hinge along Y on the door's top edge (Z = 7.5) | 0 to 100 deg, swinging outboard and up. `Torpedo_P_Muzzle_1..3`, `Torpedo_S_Muzzle_1..3` at the tube mouths |
| `VDS_Door` | hinge along X on the top edge (Y = -73.2, Z = 2.7) | 0 to 95 deg, swinging aft and up |
| `YJ83_P`, `YJ83_S` | fixed; `_Muzzle_1..4` | no motion |
| `Rudder_P`, `Rudder_S` | stock axis (-/+4.0, -68.5) | 0-1 = -35 to +35 deg |
| `Prop_P`, `Prop_S` | shaft axis | continuous, 0-1 = 360 deg |
| `Exhaust_Diesel_1..4` | empties at the uptake mouths | effect anchors only |

**Sweep clearances to verify (measure, at every 5 deg of train and elevation):**
- `Gun100`: muzzle radius 6.5 m. At -5 deg the barrel underside is 1.4 m above the deck at the rail line (rail 1.1 m). The first VLS lid row is 6.0 m aft and lies inside the blind arc (bearing 151 to 209 deg); with all lids open (tops at Z = 7.95) the barrel axis is at Z = 8.9. Shield swing radius 2.6 m clears the VLS plinth (6 m).
- `CIWS`: muzzle radius 2.5 m and sensor posts inside 1.9 m; rail at 3.0 m; the bridge front at muzzle height is 8 m aft.
- `HHQ10`: 2.0 m swing radius; hangar roof rail at least 2.4 m from the axis; decoy launchers 9 m away; box underside clears the plinth at -5 deg.
- `Decoy_P/S`: 1.3 m radius; side rail at least 1.6 m away; clear of the boat bay pocket below (inside the wall).
- `Radar_Main_Rot`: head corner radius 2.3 m; nothing above Z = 22 within 2.6 m of the axis; whiskers included.
- `Director_Fwd`: dish radius 0.9 m; mast shaft front face is 4 m aft.
- VLS lids: open lids must not touch each other (inner pair 0.55 m apart) or the plinth coaming.
- `Hangar_Door` stays inside Hangar_Interior through the whole swing; `BoatBay_Door` stays inside the wall thickness and never shows in the well; `Torpedo_Door` and `VDS_Door` swing outside the hull only.

## 8. LOD and budgets

| LOD | Range | Triangles | Content |
|---|---|---|---|
| LOD0 | 0-450 m | 70k target, 85k maximum | everything above |
| LOD1 | 450-1400 m | 20-26k | fine parts hidden, curves reduced, recesses closed |
| LOD2 (`*_Far`) | beyond 1400 m | about 5k | hull, blocks, both masts, radar head, stack, gun, CIWS and HHQ-10 as simplified but correctly shaped masses, domes |

**LOD0 allocation:** hull and underbody 13k; deckhouse blocks, fairings and hangar 12k; forward mast and radar head 4k; aft mast, EW and stack 7k; gun 3k; VLS (lids, pits, plinth) 7k; CIWS 5k; HHQ-10 3k; YJ-83 and well fittings 5k; decoys, director, nav radars, domes 4k; boats and recesses 3k; rails, nets, deck fittings 6k.

**Fine parts (`Fine_*`): hidden beyond 450 m, no sun shadow, out of reflections:** rails and stanchions, flight deck nets, bollards, chocks, capstans, life raft canisters, whip antennas, whisker rods, halyards, mast platforms and their rails, yardarm tip antennas, signal lamps, CIWS lattice shroud (swap to a solid tapered sleeve at LOD1), VLS hinge lugs and struts, YJ-83 lattice cradles (swap to plain cradles), well lockers, door hinges, propellers, rudders, fins and bilge keels. Hull number, deck markings, array faces and louvres stay, as texture.

**LOD2:** one material, the 1024 far atlas. Keeps `Gun100_Train`, `HHQ10_Train` and `Radar_Main_Rot`; other controls dropped; lids and doors closed. Must keep: the three wall heights with the well notch, the forward tower with its wedge head, the taller thin aft mast, the black stack top.

Shading: smooth with weighted normals. Hard edges only at real creases: the knuckle, deck edges, block corners, radar head and gun shield facets. Round forms use at least 24 segments at LOD0 (domes, gun ring, uptakes, CIWS drums) and 32 for the gun shield curve.

## 9. Checks before hand-off

- **Overlaps:** no block ring pokes through another except the listed joins (CIWS_House into the bridge front, stack into Mast_Aft base, fairings into walls); joined blocks are trimmed or share edges, not interpenetrating double walls. Fittings sit on their decks (base 0 to 0.02 m into the surface, never floating).
- **Coplanar faces:** markings, array panels, door panels and lids are at least 0.01 m proud or inset from the surface behind, or are in the texture. Flush wall tops and hull side share one edge at the knuckle, not two stacked faces.
- **Gaps:** hull to deck edge, wall to deck, fairing to wall, plinth to deck and door frames are closed. Closed lids and doors show no slit wider than 0.01 m.
- **Underwater show-through:** hull closed and watertight; lowest non-hull face is Z = 4.8; view from below and from Z = -2 looking up to confirm nothing but hull, bulb, shafts, propellers, rudders, fins and bilge keels.
- **Open-state check:** with every lid and door at 1, no view reaches the inside of the hull or the back of a face: each opening has its pit, recess or room.
- **Sweep:** run section 7's list; report minimum clearance per mount.
- **Text:** 545 reads left to right on both bows; shadow lower right on both.
- **Same-angle renders** against ref1, ref2 and ref4 before adding fine parts.

## 10. What the player notices first at RTS height

1. One long flush hull-and-wall slab each side with the knuckle highlight, and the notch of the missile well.
2. The forward tower with its turning wedge radar head; the thinner, taller aft mast with side sponsons.
3. Dark blue-grey decks against pale grey sides; the flight deck's white double circle and grid.
4. The foredeck group: rounded gun cupola, pale ring, VLS lid grid, CIWS on its low house under the sloped bridge front.
5. The black stack top with dark louvre panels; white domes each side of the forward mast.
6. HHQ-10 box on the hangar roof and the single centred hangar door.
7. White shadowed 545 on the bows, black boot line, red underbody at the bow wave.
8. At zoom: YJ-83 packs in the well, CIWS lattice, lid hinges, rails and nets.

## 11. Open questions for the owner

1. Torpedo launchers: positions are not published. Proposed behind a small side door at Y = -37 each side. Keep, move, or omit?
2. VDS door on the transom is not visible in ref2. Keep the proposed rigged door, or texture only?
3. Hangar door as a one-node tilt-up (proposed) or a true multi-slat roller shutter (more nodes)?
4. YJ-83 launchers and torpedo tubes are fixed in reality, so they have no train or elevation. Confirm that is acceptable.
5. Flight deck number 545 (in the model render, not confirmable in the photo): add or leave off? Left off in this spec.
6. Port decoy launcher position and the exact hangar-roof equipment are only loosely supported (ref2 is blurred). A clear photo of the aft superstructure from above would settle them, and the CIWS sensor sides.
