# America-class LHA (Flight 0: LHA-6 America / LHA-7 Tripoli): 3D model design spec

Target: game-ready, rigged LHA for a Godot 4 naval RTS (camera 150-600 m, occasionally ~30 m). High Value Unit. Model and rig only: hull, flight deck, island, hangar bay, two working deck-edge elevators, sensors, weapon mounts, attach points and lanes for aircraft handling. No weapon or sensor logic. Flight 0 has **no well deck**: the transom is closed.

**Coordinates:** 1 unit = 1 m, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships at half LOA. Ship spans Y = -128.5 (flight deck aft edge) to +128.5 (flight deck forward edge). Bearings are degrees from the bow, positive to starboard.

**References** (all in `docs/reference/lha/`): ref1 = LHA-6 bow from high ahead; ref2 = LHA-6 from high astern (best for deck markings, stern weapons, island top); ref3 = LHA-6 stern, low; ref4 = LHA-6 port broadside (small; best for lengthwise positions); ref5 = third-party game render (lowest authority); ref6 = LHA-7 starboard stern quarter, high; ref7 = LHA-7 from high ahead; ref8 = LHA-7 starboard side (top) and bow (bottom); ref9 = LHA-7 port bow quarter (best island close-up, port elevator and opening).

**Confidence tags:** [P] published figure from the owner's brief (not re-checked). [E] estimated from the photos. [G] guess: not visible in any photo, placed where it is plausible. Lengthwise positions come mainly from ref4 corrected for perspective and are good to about +/-6 m; heights were scaled from the flight deck being 20 m above the water (ref4, ref8) and are good to about +/-10 %. Everything in the tables is [E] unless tagged.

**Reference conflicts and the build chosen**
1. **Which ship:** four photos each. Build **LHA-6 as in ref1/ref2** for deck paint and the stern, and use the LHA-7 photos (same class, same layout) for the island, sides and elevators. No structural difference between the two could be confirmed in these photos.
2. **Deck paint:** LHA-6 (ref2) has dark heat-resistant pads on the aft port spots and a worn, wide yellow line. LHA-7 (ref6, ref7) has a fresh even deck, a lighter lane along the yellow line and an extra thin yellow line with tick marks beside the white dashed line forward. Build the ref2 set, clean (low wear).
3. **Anchors:** yellow (gold) in ref1 and ref7. Gold anchors are an award marking, not standard. Build dark grey; see open questions.
4. **Crane:** the white crane aft of the island in ref2/ref3 is the wheeled crash crane ("Tilly") parked on deck, not a fixed ship's crane. It is absent in ref6-9. No fixed aircraft crane is visible on either ship. Built as an optional rigged prop (4.9).
5. **ref5 (game render):** puts a yellow line down the middle, generic helicopters and a simplified island with one mast in the wrong place. Ignore for layout; it only confirms the general read at RTS height.
6. **Elevator positions vs the brief:** the brief puts the port elevator "abreast/aft of the island's middle". ref2, ref4 and ref9 put its forward edge about level with the aft end of the island. Built from the photos.
7. **Published beam 32 m** is the hull. The flight deck is wider (36 m here) and the elevators stand outboard of that.

## 1. Principal dimensions

| Item | Value | Tag |
|---|---|---|
| Length overall (= flight deck length) | 257.0 m | [P] |
| Beam, hull at waterline and side shell | 32.3 m (half 16.15) | [P] |
| Flight deck width | 36.0 m (X = +/-18.0) | [E] |
| Width over lowered or raised elevator platforms | 63.2 m (X = +/-31.6) | [E] |
| Draft, keel | 7.9 m | [P] |
| Flight deck top | Z = 20.0 | [E] |
| Hangar deck | Z = 10.5 | [E] |
| Fantail (lower stern gallery) deck | Z = 11.5 | [E] |
| Upper stern gallery deck | Z = 15.5 | [E] |
| Island main block top | Z = 28.5 | [E] |
| Pilot house roof | Z = 33.5 | [E] |
| Stack tops, forward / aft | Z = 35.0 / 33.0 | [E] |
| Top of SPS-48 array (forward mast) | Z = 45.0 | [E] |
| Top of aft mast (highest point) | Z = 54.5 | [E] |

Waterline stem at Y = +117.0 (overhang 11.5 m). Transom plane at Y = -126.5; the fantail and flight deck overhang it by 2.0 m.

## 2. Hull

### 2.1 Station table (half-breadths in m, per side)

Slab-sided: from Y = -100 to +40 the side shell is vertical from Z = 2 up to the underside of the flight deck edge structure (Z = 17). There is no sheer and no knuckle amidships; the flight deck is flat and level end to end.

| Stn | Y | Half-breadth at WL | Half-breadth at Z = 10 | Half-breadth at Z = 17 | Keel Z | Note |
|---|---|---|---|---|---|---|
| 0 | -128.5 | - | - | 16.0 | - | flight deck and fantail aft edge |
| 1 | -126.5 | 15.4 | 16.15 | 16.15 | -1.8 | transom, flat and vertical |
| 2 | -115 | 15.9 | 16.15 | 16.15 | -4.0 | propellers, rudders |
| 3 | -100 | 16.15 | 16.15 | 16.15 | -6.6 | aft sponsons above |
| 4 | -80 | 16.15 | 16.15 | 16.15 | -7.9 | starboard elevator opening |
| 5 | -45 | 16.15 | 16.15 | 16.15 | -7.9 | port elevator opening |
| 6 | 0 | 16.15 | 16.15 | 16.15 | -7.9 | maximum section |
| 7 | 40 | 15.6 | 16.15 | 16.15 | -7.9 | flare begins |
| 8 | 60 | 14.0 | 15.6 | 16.15 | -7.9 | |
| 9 | 80 | 11.2 | 13.8 | 15.8 | -7.9 | |
| 10 | 95 | 8.0 | 11.6 | 14.8 | -7.8 | bow hull number area |
| 11 | 105 | 5.0 | 9.2 | 13.4 | -7.5 | anchors |
| 12 | 112 | 2.4 | 6.6 | 11.6 | -6.8 | |
| 13 | 117 | 0.0 | 4.2 | 9.6 | - | stem at waterline |
| 14 | 123 | - | 1.2 | 6.4 | - | stem in overhang |
| 15 | 126.5 | - | - | 3.0 | - | stem head under the deck, 0.4 m radius nose |

Loft with at least 28 points per half-section and a smooth spline between stations. Bilge radius 2.5 m amidships; flat bottom.

### 2.2 Shape notes
- **Bow (ref1, ref7, ref8):** strong concave flare from the waterline up to the deck underside; stem straight, raked about 35 deg from vertical, sharp. The flight deck stays full width (36 m) right to the bow, so it overhangs the flared hull as a wide rectangular shelf. Under the deck's forward edge is a rounded fairing plate ("round-down", 1.6 m deep, quarter-round section) carrying a row of 20 small fittings (ref1, ref7). Under the forward corners, open catwalks with nets.
- **Bulbous bow** [G: not visible]: modest bulb, Y = +108 to +120, centre Z = -5.0, 4.0 m wide x 4.5 m deep, faired into the forefoot.
- **Anchors (ref1, ref7, ref8):** two stockless anchors, one each side, housed on projecting cylindrical bolsters (1.8 m diameter, standing 1.2 m off the flared plating) at Y = +110, Z = 11.5. A small pod (bullnose with lights) sits on the stem at Z = 15.
- **Stern (ref2, ref3, ref8):** closed flat transom 31 m wide. On it: two full-height vertical guide slots 0.5 m wide at X = +/-12.5 (left-over stern gate lines; normal map plus a 0.1 m groove), two draft-mark symbols low at X = +/-13, and at each upper corner a rounded notch holding a pair of mooring chocks (dark twin openings, Z = 9 to 10.5). Ship's name area centred, Z = 8.5 (decal, see 4.10). Above the transom two gallery levels overhang it by 2 m on a concave fairing (dark underside in ref8):
  - **Fantail, Z = 11.5:** full width, 1.2 m solid bulwark with rounded corners, mooring bitts and capstans, an accommodation ladder stowed on the port part of the bulwark, a centre balcony bulging 1.5 m aft (ref2).
  - **Upper gallery, Z = 15.5:** set 1.5 m forward of the fantail edge, pipe rails, carries the aft missile launcher on the centreline; an equipment house on its port end (ref2).
  - The flight deck (Z = 20) roofs both, with chamfered corners (2.3).
- **Side openings (dark recesses with a modelled interior 4 m deep unless noted):**

| Opening | Side | Y aft to fwd | Z | Note |
|---|---|---|---|---|
| Elevator opening | S | -85.75 to -74.25 | 10.5 to 16.9 | into the hangar, see 3.4 |
| Elevator opening | P | -50.75 to -39.25 | 10.5 to 16.9 | into the hangar |
| Boat bay | S | -67.0 to -59.5 | 10.5 to 16.0 | rounded corners 0.8 m; RHIB on a slewing davit (ref8) |
| Side port | S | -40.0 to -31.0 | 10.5 to 16.0 | rounded corners, arched top; rail across; plain compartment inside (ref8) |
| Boat platform | P | +16 to +24 | 13.0 to 16.5 | recess with a boat cradle and folded ladder (ref4) |
| Side door | P | +10 to +13 | 6.0 to 9.0 | dark square door, closed (ref4): texture only |
| Small ports | both | scattered | 10 to 16 | 1 x 1.5 m dark rectangles in rows (ref8): texture plus 0.15 m inset |

- **Hull side details (ref6, ref8, ref9):** vertical half-round fender strakes / downpipes every 12 to 18 m from the gallery to Z = 2 (real geometry, 0.3 m); an accommodation ladder platform each side at Z = 5 to 8 (starboard Y = +5, port Y = -25); louvred intake boxes under the starboard gallery at Y = +12 and Y = -5 (4 x 3 m, 1 m proud); low-vis hull number areas (4.10).
- **Boot topping:** black band Z = -0.3 to +0.6. Antifouling red below.
- **Underwater body** [G]: two shafts with A-brackets, two 5-bladed propellers 5.0 m in diameter at Y = -113, X = +/-7.0; two spade rudders (3.5 m chord, 5 m deep) at Y = -120; bilge keels Y = -40 to +30.
- **Nothing shows through the waterline:** the hull is one closed watertight mesh. The lowest interior face is the hangar deck at Z = 10.5.

### 2.3 Flight deck plan (Z = 20.0)
- **Outline:** rectangle X = +/-18.0, Y = -128.5 to +128.5. Bow corners rounded 1.5 m. Stern corners chamfered at 45 deg over 4 m (ref2). Edge plate 0.5 m deep with a rounded lip.
- **Elevator cut-outs:** a notch 1.6 m deep in each deck edge where the platform's inboard strip sits when raised: starboard X = +16.4 to +18.0, Y = -87.0 to -73.0; port X = -18.0 to -16.4, Y = -52.0 to -38.0.
- **Island footprint:** X = +8.5 to +18.0, Y = -46 to +38 (section 3). Clear deck to port of the island is 26.5 m wide.
- **Catwalks and gallery (ref6, ref8, ref9):** along both sides, a catwalk 1.5 m wide at Z = 18.4, outboard of X = +/-18.0, with pipe rails, short ladders up to the deck every 20 m, and deck-edge safety nets (frames angled 20 deg up, 1.5 m wide, alpha-tested mesh). Below it the deck overhang is carried by a continuous sloping soffit from the side shell (X = 16.15, Z = 16.0) out to the catwalk edge (X = 19.5, Z = 18.2), with web brackets every 4 m. Catwalks are interrupted at the elevators, the island overhang and the sponsons.
- **Life raft canisters:** white capsules (1.4 x 0.6 m) in racks of 3 to 5 hung under the catwalk edge, about 60 each side in groups (ref6, ref9): the white dotted line that reads at RTS height. Instanced.

## 3. Island, hangar and elevators

### 3.1 Island blocks

All island walls are flat steel panels with sharp corners; the port face is one vertical wall, the starboard side overhangs the hull on platforms. Extents at the block base.

| Block (node name) | Y aft to fwd | X | Z base to top | Form |
|---|---|---|---|---|
| Island_FwdHouse | +18 to +38 | +9.5 to +17.5 | 20.0 to 24.0 | low weapons house; forward end chamfered 45 deg over 2 m; port face has three roller-door recesses with yellow sills (ref9); roof carries RAM_Fwd, ESSM_Fwd and a SATCOM dome |
| Island_Main | -36 to +18 | +8.5 to +17.5 | 20.0 to 28.5 | three levels; port face flat with the "BEWARE OF JET BLAST AND ROTORS" line (white, 0.6 m letters, Z = 24.5) and the island number area (4.10); doors, fire stations (red), ladders in the normal map; a walkway with rails along the port face top |
| Island_Bridge | +2 to +18 | +8.5 to +18.0 | 28.5 to 33.5 | pilot house, two levels; front face vertical with 45 deg chamfered corners over 1.5 m; open bridge wings 2 m wide each side at Z = 31.0; stacked open platforms on the starboard forward corner (ref8) |
| Island_PriFly | -36 to -28 | +7.0 to +10.0 | 28.5 to 31.5 | flight control booth standing 1.5 m proud of the port face at the aft corner, five-sided, outward-leaning dark windows (ref9) |
| Island_Top | -36 to +2 | +9.5 to +17.0 | 28.5 to 30.5 | low equipment level between the masts: lockers, vents, small domes, rails (ref2) |
| Cone_Fwd | centre Y = +5 | centre X = +13.0 | 33.5 to 37.0 | inverted ribbed cone platform, 3 m diameter at the foot, 7 m at the rim, 16 radial ribs underneath, rail on top, two 1.6 m domes on it (ref1, ref9) |
| Cone_Aft | centre Y = -34 | centre X = +13.5 | 30.5 to 34.0 | same form, 6 m rim, two 1.4 m domes (ref8, ref9) |
| Stack_Fwd | -8 to +4 | +13.5 to +18.0 at base | 20.0 to 35.0 | see 3.2 |
| Stack_Aft | -24 to -12 | +13.5 to +18.0 at base | 20.0 to 33.0 | see 3.2 |
| Island_AftHouse | -46 to -36 | +10.0 to +17.5 | 20.0 to 25.0 | lower aft house; roof carries two large SATCOM domes side by side (ref2, ref8) |

**Windows:** pilot house band Z = 31.6 to 32.9: 9 panes across the front, 1 on each chamfer, 6 down each side (panes 1.2 x 1.3 m, 0.2 m mullions) with a 0.3 m brow; a second band of smaller panes at Z = 29.3 to 30.3 on the front only (ref1). PriFly: 5 panes. Glass opaque and reflective over a dark backing; no interiors.

### 3.2 Stacks (ref2, ref6, ref8)
Two identical faceted trunks on the starboard edge, the most recognisable shape from starboard. Each: a vertical lower trunk 12 m long x 4.5 m wide from Z = 20 to 27; above that the casing cranks **aft by 25 deg and outboard by 12 deg** and widens to 6 m, so the top overhangs the ship's side (top face X = +15 to +21). The side profile is a leaning parallelogram with a sloped forward face. Outboard face: two grids of dark louvre panels (3 wide x 4 high lower, 4 x 1 near the top; each 1.0 x 1.4 m, 0.1 m recessed). Top: flat cap with a low coaming, a dark grating well, and **two black exhaust pipes** (0.9 m diameter) that rise 1.5 m and bend 70 deg to point aft-outboard, with rolled rims. Platforms with rails wrap the forward face at two levels. Empties `Exhaust_GT_1..2` (forward stack) and `Exhaust_GT_3..4` (aft stack) at the pipe mouths, +Z of the empty along the pipe axis.

### 3.3 Masts and antennas

| Item (node) | Position (X, Y, Z) | Form | Tag |
|---|---|---|---|
| Mast_Fwd | (+13.0, -2.0), Z = 28.5 to 39.5 | round pole 1.2 m tapering to 0.9 m, braced by four raked lattice legs (tube frame, real geometry at LOD0); platforms with rails at Z = 33 and 36; yardarm 9 m at Z = 36 with small antennas; square top platform 5 x 5 m at Z = 39.5 | [E] |
| `SPS48` > `SPS48_Rot` | (+13.0, -2.0, 39.5) | AN/SPS-48G: square planar array 5.5 m wide x 5.2 m high, 0.5 m thick, tilted back 15 deg, on a pedestal and turntable; face is a fine horizontal slat pattern in a frame; rear has ribs, a feed box and an IFF bar on top. Top Z = 45.0 | [P] type, [E] place |
| Mast_Aft | (+12.5, -28.0), Z = 28.5 to 53.0 | taller stepped round pole 1.4 m to 0.5 m; platforms at Z = 36, 40.5 and 46; main yardarm 12 m at Z = 46 with rails, lights and whip antennas; signal halyards from the yardarm to the island top; national flag on a gaff at Z = 38 | [E] |
| `SPS49` > `SPS49_Rot` | (+12.5, -32.5, 36.5) | AN/SPS-49: open mesh reflector 7.3 m wide x 4.3 m high, rounded-rectangle outline, truss back frame, feed horn on a boom below and in front; on a platform projecting aft of the mast (ref2, ref8, ref9). Mesh is alpha-tested on a curved surface, truss real | [P] type, [E] place |
| `SPQ9B` > `SPQ9B_Rot` | (+12.5, -26.0, 47.5) | AN/SPQ-9B: flat slab radome 2.4 m wide x 2.0 m high x 0.5 m, rounded edges, on a short pedestal on a bracket forward of the pole (ref2, ref8, ref9) | [P] type, [E] place |
| `SPN43` > `SPN43_Rot` | (+10.5, -28.0, 40.5) | AN/SPN-43C: mesh orange-peel reflector 3.6 m wide x 1.8 m high with a feed arm, on the port bracket of the Z = 40.5 platform. A compact antenna is visible there in ref9 but cannot be identified | [P] type, [G] place |
| TACAN | (+12.5, -28.0, 51.0 to 53.5) | AN/URN-25: cylinder 1.3 m diameter x 1.6 m with a domed cap on a ringed collar, lightning rod to Z = 54.5 (ref2, ref3) | [E] |
| Nav radars `NavRadar_1`, `_2` > `_Rot` | (+15.5, +14.5, 33.5 on a 0.8 m post) and (+12.5, -28.0, 43.5 on a fwd bracket) | 2.4 m slotted bar on a gearbox | [G] |
| Dome_SATCOM_Fwd | (+13.5, +21.5, 24.0) | 3.8 m diameter radome on a 1.2 m drum, on Island_FwdHouse (ref1, ref7, ref9) | [E] |
| Dome_SATCOM_Aft_1 / _2 | (+12.0 / +16.0, -41.0, 25.0) | 3.6 m and 3.2 m radomes on drums (ref2, ref8) | [E] |
| Dome_Island_1..6 | Island_Top and platforms | 1.2 to 2.0 m domes on short posts: two beside Mast_Fwd, two on the port face platforms at Z = 25 (ref9), two beside Mast_Aft | [E] |
| Dome_Stack | (+20.0, -31.0, 27.0) | tall bulbous radome (2.0 m diameter, 4 m high, necked) on a platform outboard of the island, just aft of the aft stack (ref2) | [E] |
| Dome_Outrigger_S | (+21.0, -40.0, 22.5) | 3.0 m dome on a strutted platform outboard of the island's aft end (ref6) | [E] |
| Dome_Sponson_S_1 / _2 | (+20.8, +30.0, 15.0) / (+20.0, +48.0, 16.5) | 3.6 m and 2.0 m domes on sponsons below the deck edge (4.8) | [E] |
| Dome_Sponson_P | (-21.0, -95.0, 15.5) | 4.0 m dome on the port aft sponson (ref2, ref3, ref7, ref9) | [E] |
| Dome_Catwalk_P | (-19.6, -35.0, 19.0) | 1.6 m dome at the forward corner of the port elevator (ref9) | [E] |
| SLQ32_P / _S | (+8.0, +0.0, 26.5) / (+18.5, +10.0, 29.5) | AN/SLQ-32: faceted box 2.4 x 1.6 x 2.0 m with two outward-leaning flat antenna faces, on a bracket | [P] type, [G] place |
| Nulka_P / _S | (-19.2, +12.0, 18.4) / (+19.2, +56.0, 18.4) | Mk 53: fixed pack of four canister tubes raised 45 deg, pointing outboard, on a frame, per `nulka_design_spec.md` | [P] type, [G] place |
| Whip antennas | deck edges and island | 10 m whips on tilting bases: 4 each deck edge (rigged as a group, 4.9), 6 fixed on the island | [E] |

### 3.4 Hangar bay (interior, seen through the two side openings)

| Item | Value | Tag |
|---|---|---|
| Plan extent | X = -13.0 to +13.0, Y = -104 to 0 (26 x 104 m) | [G], sized to join both openings and read as a big bay |
| Deck | Z = 10.5 | [E] |
| Normal bay | Y = -64 to 0; overhead (beam undersides) Z = 16.9; clear height 6.4 m | [G] |
| High bay | Y = -104 to -64; overhead Z = 19.0; clear height 8.5 m | [G] |
| Side opening, each | 11.5 m wide x 6.4 m high (Z = 10.5 to 16.9), top corners rounded 0.8 m, passage 3.15 m deep through the side structure | width [E], height [G]: the raised platform's truss hides the top edge in every photo |
| Elevator platform | 13.7 m fore-aft x 15.2 m athwartships | size as generally published (50 x 45 ft), orientation [E] from ref2/ref7 |

- **Deck:** dark grey non-skid with yellow tie-down cup grid (normal map), a white-and-yellow fore-aft guide line on the centreline, yellow-black hazard border 1 m wide at each opening sill, scuff lanes.
- **Overhead:** transverse deep beams every 4 m (0.9 m deep, real geometry) with fore-aft girders at X = +/-6.5; between them pipe and cable runs in the normal map; rows of rectangular light fittings (emissive, warm white) two per bay; sprinkler mains as two real pipes the length of the bay. The step up to the high bay at Y = -64 is a vertical white bulkhead face.
- **Bulkheads:** white upper and grey lower (split at 1.5 m), vertical stiffeners every 2 m, fire-station reels (red), ladders, two roller doors on the inboard walls, a conflagration-station window box high on the starboard wall at Y = -30. Forward end wall at Y = 0 with a large closed fire door outline; aft end wall at Y = -104.
- **Fittings (few, real forms):** two overhead bridge cranes in the high bay (4.9); four stowed tow tractors and two yellow maintenance stands as low props along the port wall; a fire-curtain track across the bay at Y = -64.
- **Lighting:** baked into the interior's AO/lightmap so the bay reads dim but not black from outside; emissive fittings only, no real-time lights required.
- The interior is one closed room: from any outside view through an opening, only modelled faces are seen. Hidden beyond 450 m (openings then show a dark card 0.5 m inside the shell).

### 3.5 Elevators (`Elevator_P`, `Elevator_S`)

| | Elevator_S | Elevator_P |
|---|---|---|
| Platform plan | X = +16.4 to +31.6, Y = -86.85 to -73.15 | X = -31.6 to -16.4, Y = -51.85 to -38.15 |
| Platform centre (`_Attach`) | (+24.0, -80.0) | (-24.0, -45.0) |
| Top surface, raised / lowered | Z = 20.0 / 10.5 | Z = 20.0 / 10.5 |
| Travel of `_Lift` | 9.5 m down (-Z) | 9.5 m down (-Z) |

- **Platform (`Elevator_X_Lift`):** deck plate 0.4 m thick with non-skid top and a red-and-yellow striped border 0.6 m wide on all four edges (ref2, ref7, ref9). Underneath, a deep welded truss: six athwartships trusses 3.2 m deep at the hull side tapering to 1.0 m at the outboard edge, tied by fore-aft members (ref8 shows it clearly; real geometry, tube and plate). Safety nets on the three open sides, frames angled 30 deg up, 1.8 m wide (they move with the platform).
- **Guides (fixed, on the hull):** two vertical guide rails per elevator, box section 1.0 m wide x 0.6 m proud, 1.2 m outside each jamb of the opening, from Z = 5.5 to Z = 19.0, with a flared foot (ref8, ref9). Four roller carriages on the platform's inboard truss ends ride on them. Wire-rope sheave housings at the rail heads under the deck edge.
- **Raised:** the inboard 1.6 m strip sits in the deck cut-out, flush, 0.05 m gap all round. **Lowered:** the top is flush with the hangar sill; a hinged sill flap bridges the 0.25 m gap to the shell (X = 16.15 to 16.4).
- **`Elevator_X_Guard_Slide_1`:** flight deck edge stanchion rail along the cut-out (14 m long, 1.1 m high, 8 stanchions with two wires): rises 1.1 m out of deck sockets when the platform leaves deck level.
- **`Elevator_X_HangarRail_Slide_1`:** rail across the hangar sill (visible across the openings in ref8 and ref9): 1.1 m high, drops 1.1 m into the sill when the platform arrives at hangar level.
- **`Hangar_Opening_X_Slide_Upper` / `_Lower`:** two-leaf vertically sliding weather door closing the opening: each leaf 11.7 x 3.3 m, ribbed; the upper leaf rises 3.3 m into the head pocket and the lower leaf sinks 3.3 m into the sill pocket. Default open (as in every photo) [G: door type not visible].
- **`Elevator_X_Attach`:** empty, child of `_Lift`, at the platform centre on the top surface, +Y of the empty toward the ship's bow.

## 4. Named fittings

### 4.1 RAM launchers, Mk 49, 21 cells [P] (`RAM_Fwd`, `RAM_Aft`)
- `RAM_Fwd`: train axis (+13.5, +35.0), base Z = 24.0, on the forward end of Island_FwdHouse (ref6, ref9) [E]. `RAM_Aft`: train axis (-17.5, -122.0), base Z = 15.0, on its own sponson at the port quarter (ref2, ref3, ref8) [E].
- **Form:** Phalanx-type pedestal and yoke (round base 1.6 m, two yoke arms) carrying a launcher box 1.4 m wide x 1.5 m high x 3.0 m long with rounded edges; the front face holds 21 round tube mouths in a hexagonal pattern (rows of 3-4-5-4-3-2) with flat covers; ribbed sides; a cable drum and electronics box on the pedestal's rear. Trunnion 1.9 m above the base. Swing radius 2.1 m. Stowed level, pointing outboard-forward (Fwd: bow; Aft: port beam).

### 4.2 ESSM launchers, Mk 29, 8 cells [P] (`ESSM_Fwd`, `ESSM_Aft`)
- `ESSM_Fwd`: train axis (+13.5, +29.0), base Z = 24.0, on Island_FwdHouse aft of the RAM (ref1, ref7) [E]. `ESSM_Aft`: train axis (0.0, -126.0), base Z = 15.5, centre of the upper stern gallery (ref2, ref3) [E].
- **Form:** turntable 2.2 m in diameter; central pedestal carriage with the trunnion 1.7 m up; **two 4-cell boxes**, one each side of the carriage, each 1.3 m wide x 1.3 m high x 3.9 m long holding 2 x 2 square cells with square frangible front covers (red-ringed discs on the covers in ref3) and square rear doors. Overall 4.0 m wide. Swing radius 2.9 m. Stowed level: Fwd pointing to the bow, Aft pointing astern.
- Empties `ESSM_X_Muzzle_1..8` at the cell mouths.

### 4.3 Phalanx CIWS, Mk 15 [P] (`CIWS_Fwd`, `CIWS_Aft`)
- `CIWS_Fwd`: train axis (+11.0, +12.0), base Z = 33.5, on the pilot house roof forward of Cone_Fwd (ref1, ref7, ref9) [E]. `CIWS_Aft`: train axis (+11.0, -125.5), base Z = 11.5, starboard end of the fantail (ref2, ref3, ref8) [E].
- **Form:** square barbette base 1.8 m with access panels; yoke; white radome: cylinder 1.0 m diameter with a hemispherical top, 2.6 m tall; under it the gun body with a six-barrel cluster 1.5 m long, black, with muzzle clamp; ammunition drum under the gun; a small FLIR box on the radome's left side (Block 1B). Overall height 4.7 m. Trunnion 2.5 m above the base. Swing radius 1.9 m.

### 4.4 Mk 38 Mod 2 25 mm [P] (`Mk38_Aft_C`, `Mk38_Aft_S`, `Mk38_Fwd_P`)
- `Mk38_Aft_C`: (0.0, -127.8), base Z = 11.5, on the fantail's centre balcony; `Mk38_Aft_S`: (+7.5, -126.5), base Z = 11.5. Both are the tarpaulin-covered mounts in ref2 [E that they are Mk 38]. `Mk38_Fwd_P`: (-19.8, +96.0), base Z = 18.4, on a widened catwalk platform at the port bow [G].
- **Form:** low pedestal; angular armoured gun housing 1.1 m wide x 1.6 m long with the M242 barrel (2.0 m, fluted, muzzle brake) on the centre; ammunition box on the right; EO sensor ball (0.4 m) on a bracket on the left that elevates with the gun. Height 1.9 m. Build uncovered.

### 4.5 Twin .50 cal mounts x7 [P] (`MG_1..7`)
Reuse the crew-served mount from `crew_mg_design_spec.md` (twin M2 on a pintle with a shield), same rig names. Positions [G], all on catwalk platforms at Z = 18.4: `MG_1` (-19.5, +118), `MG_2` (+19.5, +118), `MG_3` (-19.5, +40), `MG_4` (+19.5, +70), `MG_5` (-19.5, -70), `MG_6` (+19.5, -100), `MG_7` (-10.0, -127.5, Z = 11.5 on the fantail).

### 4.6 Flight deck markings (from ref1, ref2, ref7; all on the deck texture or a decal mesh 0.01 m proud)

| Marking | Geometry | Colour |
|---|---|---|
| Tram line (STOVL runway line) | X = -9.5, 0.9 m wide, continuous from Y = -124 to +127 | yellow |
| Bow bar | athwartships band 1.2 m wide at Y = +126.8, from X = -17.5 to -1.0 (port half only) | yellow |
| Safe-parking (foul) line | X = -1.0, 0.3 m wide, dashed 3 m on / 3 m off, from Y = -124 to +127 | white |
| Landing spot mark, each | athwartships line 0.5 m x 16 m centred on the spot; a diagonal line-up line 14 m long, 30 deg off athwartships, running from outboard-aft to inboard-forward through the spot centre; two short fore-aft wheel bars (0.5 x 4 m) 3 m outboard of the centre; spot numeral 2.0 m high beside the outboard end, top toward the bow | white |
| Heat-resistant pads | darker rectangles 20 m (X = -17 to +3 clipped to -1) x 34 m long under Spot 7 and Spot 9, and a 16 x 12 m one under Spot 5 (ref2) | dark blue-grey, smoother |
| Elevator outlines | red-and-yellow striped border on the platform (3.5); a yellow line 0.3 m wide around the deck cut-out, 0.5 m back from it | red / yellow |
| Island foul box | yellow line 0.3 m wide, 2 m off the island's port face, Y = -46 to +38 | yellow |
| Deck edge line | 0.2 m, 0.6 m inside all deck edges | white |
| Ordnance / fuel station marks | small red and purple squares along the deck edge every 25 m | red, purple |
| Deck numerals (reserved, decal) | see 4.10 | white |

Tie-down cups: dot grid in the normal map, 2 m pitch.

### 4.7 Spots, parking and lanes (empties; Z = 20.0 on the flight deck, 10.5 in the hangar; +Y of each empty is the parked or travel heading)

| Empty | X, Y | Heading | Note |
|---|---|---|---|
| `Spot_1` | +7.0, +96 | bow | starboard forward (overlaps the bow parking row) |
| `Spot_2` | -7.5, +92 | bow | port; the "2" is legible in ref1 |
| `Spot_3` | +7.0, +58 | bow | starboard, forward of the island |
| `Spot_4` | -7.5, +58 | bow | port |
| `Spot_5` | -7.5, +24 | bow | port, abreast the forward island |
| `Spot_6` | -7.5, -10 | bow | port, abreast the island |
| `Spot_7` | -7.5, -64 | bow | port, just aft of the port elevator |
| `Spot_8` | +6.0, -62 | bow | starboard, aft of the island; the "8" is legible in ref2 |
| `Spot_9` | -7.5, -98 | bow | port aft; the "9" is legible in ref2 |
| `Park_Bow_S_1..7` | +10.5, Y = +118 to +58 at 10 m pitch | 270 deg (nose to port) | starboard bow row, tails over the deck edge (ref1, ref7) |
| `Park_Bow_P_1..7` | -11.0, Y = +118 to +58 at 10 m pitch | 090 deg (nose to starboard) | port bow row (ref7); **fouls the runway**: use only when no rolling takeoff is planned |
| `Park_Aft_S_1..4` | +9 to +14, Y = -98 to -56 | 345 deg | aft of the island, starboard (ref7); slots 3-4 foul Spot_8 |
| `Park_Street_1..5` | +5.5, Y = -30 to +30 at 15 m pitch | bow | along the island's port face: tractors, helicopters folded (ref1, ref7) |
| `Lane_STO_Start_Long` | -9.5, -95 | bow | run 223.5 m |
| `Lane_STO_Start_Mid` | -9.5, -60 | bow | run 188.5 m |
| `Lane_STO_Start_Short` | -9.5, -25 | bow | run 153.5 m |
| `Lane_STO_End` | -9.5, +128.5 | bow | deck edge; the run line is the straight segment from the start to here along the tram line |
| `Lane_ElevS_1..5` | (+24, -80) > (+11, -80) > (+2, -86) > (-6, -93) > (-9.5, -95) | along path | starboard elevator to the long start point |
| `Lane_ElevS_Fwd_1..4` | (+24, -80) > (+11, -80) > (+4, -66) > (+4, -40) | along path | starboard elevator to the street and Spot_8 |
| `Lane_ElevP_1..4` | (-24, -45) > (-13, -45) > (-9.5, -52) > (-9.5, -60) | along path | port elevator to the mid start point (aircraft is turned to face the bow on the line) |
| `Lane_ElevP_Fwd_1..3` | (-24, -45) > (-13, -45) > (-9.5, -36) | along path | port elevator straight onto the tram line heading forward (short start) |
| `Lane_Street_1..6` | +4.0, Y = -60 to +50 | bow | taxi lane beside the island linking the aft deck, the street and the forward spots |
| `Hangar_Spot_S_1..3` | (+8, -80), (0, -80), (-6, -90) | S_1 090 deg, others bow | staging beside the starboard opening; S_1 is the roll-on position |
| `Hangar_Spot_P_1..3` | (-8, -45), (0, -45), (+6, -36) | P_1 270 deg, others bow | staging beside the port opening |
| `Hangar_Park_1..10` | X = -7 and +7, Y = -98 to -8 at about 20 m pitch | bow | hangar stowage, two rows; 1-4 are in the high bay |
| `Hangar_Lane_S_1..2`, `Hangar_Lane_P_1..2` | (+8, -80) > (+16.4, -80); (-8, -45) > (-16.4, -45) | athwartships | hangar spot to the platform edge |
| `Elevator_S_Attach`, `Elevator_P_Attach` | platform centres, children of `_Lift` | bow | travel with the platform |

Spot positions are [E] to about +/-8 m lengthwise; spots 1 and 3 are [G] in numbering (their marks show in ref1 and ref9, numerals unreadable). An MV-22 spread on a port spot overhangs the port deck edge by about 2 m, as on the real ship. F-35B wingtip on the tram line is 3.2 m inside the port edge.

### 4.8 Sponsons
| Sponson | Position | Form |
|---|---|---|
| Sponson_RAM_Aft | port quarter, Y = -126 to -117, X = -20.5 to -16 | platform at Z = 15.0 with rails; plated underside sloping in to the shell at Z = 11, two web brackets (ref3) |
| Sponson_Dome_P | Y = -98 to -92, out to X = -23 | round platform at Z = 15.5 on a plate bracket with three lightening holes (ref9); a 10 m stowed boom lies in a cradle just aft of it at Z = 17 |
| Sponson_Dome_S_1 | Y = +27 to +33, out to X = +23 | round platform at Z = 15.0 on open tube bracing: two raking struts and a horizontal tie per side, real geometry (ref6, ref8) |
| Sponson_Dome_S_2 | Y = +46 to +50, out to X = +21.5 | smaller, same construction, Z = 16.5 |
| Sponson_Island_S | Y = -36 to +18, X = +18 to +20.5 | the island's starboard overhang: stepped platforms at Z = 20, 24 and 28 on raking brackets, rails, lockers, life rings |
| Sponson_Quarter_S | Y = -126 to -104, X = +16 to +19.5 | starboard quarter gallery at Z = 15.5 with rails and an equipment house, concave plated underside (ref8) |

### 4.9 Boats, cranes and other moving fittings
- **`Davit_S`** (starboard boat bay): slewing-arm davit, post at (+14.5, -61.0, 10.5), arm 5 m, carrying a 7 m RHIB (grey hull, black collar, console) on a two-point sling. A second RHIB on a cradle inside the bay.
- **Boat platform, port:** 11 m RHIB on a cradle with a fixed gantry frame (no rig).
- **`Hangar_Crane_1`, `Hangar_Crane_2`** (high bay): overhead bridge cranes [P that there are two]: twin box girders spanning X = -12.5 to +12.5 at Z = 17.6 on wall rails, yellow, with a trolley and hook block. Parked at Y = -98 and -72.
- **`Crane_Tilly`** (optional prop, ref2, ref3): wheeled crash crane, white, 9 x 4 m chassis on four large tyres, cab, lattice-free box boom 15 m. Parked at (+12, -52), heading bow, boom raised 35 deg over the island's aft end. Own node so the owner can hide it.
- **`Whips_P`, `Whips_S`:** deck-edge whip antennas on tilting bases; they tilt outboard to horizontal for flight operations.
- **Accommodation ladders:** stowed, no rig.
- **Mooring gear:** twin bitts and closed chocks on the fantail and on the forecastle gallery under the bow (Z = 16), two capstans each.

### 4.10 Reserved marking areas (runtime decals; nothing baked) and baked text
| Area | Position | Size | Note |
|---|---|---|---|
| Bow hull number | both bows, centre Y = +100, Z = 14.5 | text 3.0 m high, box 9 m wide | low-vis "LHA n" style (ref4, ref9) |
| Stern hull number | both sides, centre Y = -116, Z = 13.0 | text 2.2 m high, box 7 m | "LHA 7" in ref8 |
| Island number | port face, centre (+8.5, -8.0, 24.5) | numeral 6.5 m high, box 5 m wide | white with black shadow (ref4, ref9); the wall behind is kept free of fittings. A matching area on the stack side to starboard is reserved but not seen in the photos |
| Flight deck number, forward | centre (-4.0, +117) | numeral 7 m long x 4 m wide | top of the numeral toward the bow (reads from astern) (ref1, ref7) |
| Flight deck number, aft | centre (+4.0, -119) | same | same orientation (ref2) |
| Transom name | centre (0, -126.5, 8.5) | letters 0.6 m high, box 8 m | ref2, ref3 |

Baked (same on every ship): "BEWARE OF JET BLAST AND ROTORS" on the island's port face, draft marks, spot numerals 1 to 9, warning stripes.

## 5. Materials

| Material | sRGB | Rough | Metal | Normal and roughness map content |
|---|---|---|---|---|
| Hull_HazeGrey | 150,156,160 | 0.55 | 0.0 | plate seams, weld lines, slight oil-canning, small ports, door outlines, fender strakes' shadows |
| Island_HazeGrey | 152,158,162 | 0.6 | 0.0 | panel seams, doors with dogs, cable runs, ladders, fire stations, louvre slats |
| FlightDeck_NonSkid | 62,66,72 | 0.92 | 0.0 | coarse grit, application lanes, tie-down cups, tyre scuffs, faint jet-blast streaks aft of the spots |
| FlightDeck_HeatPad | 48,52,60 | 0.75 | 0.1 | finer sprayed texture, sharp rectangular edges |
| HangarDeck_NonSkid | 70,74,78 | 0.85 | 0.0 | grit, tie-down cups, scuffs |
| Hangar_White / Hangar_Grey | 205,208,205 / 120,125,128 | 0.7 | 0.0 | stiffeners, pipe and cable runs, stencils |
| Marking_White | 226,226,222 | 0.85 | 0.0 | grit showing through, chipped edges |
| Marking_Yellow | 214,170,48 | 0.85 | 0.0 | as white; worn along the tram line |
| Marking_Red | 170,40,36 | 0.8 | 0.0 | elevator and hazard stripes |
| BootTop_Black | 22,22,24 | 0.45 | 0.0 | scum lines, salt bloom |
| Antifoul_Red | 120,38,36 | 0.7 | 0.0 | light mottling |
| Radome_OffWhite | 214,216,212 | 0.4 | 0.0 | faint gores, base flange bolts, grime streaks |
| Array_Face (SPS-48, SPQ-9B) | 140,146,150 | 0.45 | 0.0 | fine slat lattice, frame bolts |
| Mesh_Antenna (alpha-tested) | 120,124,126 | 0.6 | 0.6 | wire mesh in alpha |
| Exhaust_Black | 28,27,26 | 0.75 | 0.3 | soot, heat tint |
| Louvre_Dark | 40,42,46 | 0.6 | 0.2 | horizontal slats, frame |
| Glass_Bridge | 28,44,48 | 0.08 | 0.0 | opaque, strongly reflective |
| Gun_Black | 30,30,32 | 0.4 | 0.8 | barrel flutes, clamp bolts |
| CIWS_White | 222,222,216 | 0.4 | 0.0 | radome seam, access panel |
| Launcher_Grey | 140,146,150 | 0.5 | 0.1 | ribs, cover rims, cable looms |
| Cover_Red | 175,40,35 | 0.6 | 0.0 | ESSM cover rings |
| LifeRaft_White | 220,220,214 | 0.5 | 0.0 | capsule seam, straps |
| Crane_Yellow | 205,160,40 | 0.6 | 0.0 | hangar cranes, stands |
| Net (alpha-tested) | 120,122,120 | 0.9 | 0.0 | mesh in alpha |
| Light_Emissive | 255,240,210 | - | - | hangar fittings; emission 2.0 |

- Haze grey here is a mid neutral grey, a touch darker than the Type 054B and close to the DDG-51. The flight deck is much darker than the sides; that contrast is the main read at RTS height.
- **Weathering: low to medium.** Faint rust-brown streaks (120,95,75 at 15 %) below scuppers, the anchors and the side openings (ref8 shows a few); soot on the stack caps and on the aft mast; darker traffic lanes and jet-blast marks on the deck. No heavy rust.

## 6. Textures

| Set | Size | Covers |
|---|---|---|
| Hull (albedo, normal, ORM) | 4096 | sides (unmirrored where numbers go), transom, stern galleries, underbody |
| Flight deck | 4096 | whole deck with markings at 16 px/m, plus a tiling 1024 non-skid detail normal/roughness at 250 px/m blended in the material |
| Deck markings atlas | 2048 | spot marks, numerals 1-9, stripes: used on decal meshes at 60 px/m so edges stay sharp at 30 m |
| Island | 4096 | island blocks, stacks, masts, cones |
| Hangar | 2048 | interior with baked lighting |
| Fittings atlas | 2048 | weapons, radars, domes, elevators, cranes, boats, rafts, small parts |
| Far atlas | 1024 | LOD2 bake with AO and markings |

AO baked into the ORM red channel with fittings in place. BC7, keep the `.import` files. Mirrored UVs only where there is no text or marking.

## 7. Rig

All controls are 0-1 floats mapped linearly to the limits below. Train turns about +Z, elevation about the across axis (local X). For train, 0.5 = stow bearing. Slides: 0 = position given first, 1 = full travel; each `_Slide_` node carries a `slide_m` custom property, each `_Cover_` an `open_deg`.

| Node | Children and pivot (X, Y, Z) | Limits and stow |
|---|---|---|
| `Elevator_S` | `Elevator_S_Lift` (origin +24.0, -80.0, 20.0) > `Elevator_S_Attach` | lift 0 = flight deck, 1 = hangar deck: 9.5 m along -Z |
| `Elevator_P` | `Elevator_P_Lift` (origin -24.0, -45.0, 20.0) > `Elevator_P_Attach` | same |
| `Elevator_X_Guard_Slide_1` | under `Elevator_X`, in the deck edge | +1.1 m along +Z; up whenever Lift > 0.02 |
| `Elevator_X_HangarRail_Slide_1` | under `Elevator_X`, in the hangar sill | 1.1 m along -Z; down only when Lift > 0.98 |
| `Hangar_Opening_X_Slide_Upper`, `_Lower` | door leaves in the opening passage | 0 = open (default), 1 = closed: 3.3 m along -Z (upper) and +Z (lower). Close only with the platform at flight deck level |
| `RAM_Fwd` | `RAM_Fwd_Train` (+13.5, +35.0, 24.0) > `RAM_Fwd_Elev` (Z = 25.9) > `RAM_Fwd_Muzzle` | train +/-150 deg about the bow; blind arc 150 to 210 deg (ESSM, island). Elevation -10 to +80 deg |
| `RAM_Aft` | `RAM_Aft_Train` (-17.5, -122.0, 15.0) > `_Elev` (Z = 16.9) > `_Muzzle` | train +/-135 deg about the port beam (270 deg): clear arc 135 to 045 deg through port; blind toward the ship. Elevation -10 to +80 deg. Box top must stay below Z = 19.3 (deck soffit) inside 2.1 m of the shell: limit elevation to +35 deg when the bearing is within 30 deg of the hull side |
| `ESSM_Fwd` | `ESSM_Fwd_Train` (+13.5, +29.0, 24.0) > `_Elev` (Z = 25.7) > `_Muzzle_1..8` | train +/-140 deg about the bow; blind arc 140 to 220 deg (dome, island). Elevation -5 to +85 deg |
| `ESSM_Aft` | `ESSM_Aft_Train` (0.0, -126.0, 15.5) > `_Elev` (Z = 17.2) > `_Muzzle_1..8` | train +/-80 deg about the stern; elevation -5 to +30 deg only (flight deck overhang 4.5 m above the gallery): see open questions |
| `CIWS_Fwd` | `CIWS_Fwd_Train` (+11.0, +12.0, 33.5) > `_Elev` (Z = 36.0) > `_Barrel_Roll` > `_Muzzle` | train +/-150 deg about the bow; blind arc 150 to 210 deg (cone, mast). Elevation -20 to +80 deg |
| `CIWS_Aft` | `CIWS_Aft_Train` (+11.0, -125.5, 11.5) > `_Elev` (Z = 14.0) > `_Barrel_Roll` > `_Muzzle` | train from 070 deg through the stern to 200 deg (starboard beam and astern); elevation -20 to +80 deg, limited to +25 deg when pointing inboard of the fantail edge |
| `Mk38_Aft_C`, `Mk38_Aft_S`, `Mk38_Fwd_P` | `_Train` at the positions in 4.4 > `_Elev` (1.3 m above base) > `_Muzzle` | Aft_C: +/-85 deg about the stern. Aft_S: 090 to 200 deg. Fwd_P: 200 to 350 deg. Elevation -15 to +40 deg |
| `MG_1..7` | `_Train` > `_Elev` > `_Muzzle` | +/-80 deg about the outboard beam (MG_7 about the stern); elevation -20 to +50 deg |
| `SPS48` | `SPS48_Rot` (+13.0, -2.0, 39.5), axis +Z | continuous, 0-1 = 360 deg (15 rpm) |
| `SPS49` | `SPS49_Rot` (+12.5, -32.5, 36.5), axis +Z | continuous (6 or 12 rpm) |
| `SPQ9B` | `SPQ9B_Rot` (+12.5, -26.0, 47.5), axis +Z | continuous (30 rpm) |
| `SPN43` | `SPN43_Rot` (+10.5, -28.0, 40.5), axis +Z | continuous (15 rpm) |
| `NavRadar_1`, `_2` | `_Rot`, axis +Z | continuous (24 rpm) |
| `Davit_S` | `Davit_S_Train` (+14.5, -61.0, 10.5) > `Davit_S_Slide_Hook` | slew 0 to 110 deg (inboard to outboard); hook pays out 0 to 9 m along -Z |
| `Hangar_Crane_1`, `_2` | `Hangar_Crane_n_Slide_Bridge` > `Hangar_Crane_n_Slide_Trolley` > `Hangar_Crane_n_Slide_Hook` | bridge travels along Y within Y = -102 to -66 (cranes keep 6 m apart); trolley X = -10 to +10; hook 0 to 6 m down |
| `Crane_Tilly` | `Crane_Tilly_Train` (slew, chassis centre) > `Crane_Tilly_Elev` (boom foot) > `Crane_Tilly_Slide_Hook` | slew +/-90 deg; luff 0 to 70 deg; hook 0 to 12 m |
| `Whips_P`, `Whips_S` | `Whips_X_Cover_1..4` (hinge fore-aft at each base) | 0 = upright, 1 = 90 deg outboard |
| `Rudder_P`, `Rudder_S` | stock axis (-/+7.0, -120) | 0-1 = -35 to +35 deg |
| `Prop_P`, `Prop_S` | shaft axis | continuous |
| `Exhaust_GT_1..4` | empties at the stack pipe mouths | effect anchors only |
| `Nulka_P`, `Nulka_S`; `SLQ32_P/_S` | fixed; `Nulka_X_Muzzle_1..4` | no motion |

**Sweep clearances to verify (measure every 5 deg):**
- `Elevator_X_Lift`: through the whole 9.5 m, the platform, truss and nets keep at least 0.1 m from the guide rails, jambs, hull shell, soffit and catwalk ends; truss bottom never goes below Z = 6.8; nets clear `Dome_Catwalk_P` (port) and the starboard boat bay (its aft edge is 4.6 m forward of the net) with the davit swung out.
- Guard rail and hangar rail never pass through the platform at any Lift value (interlock noted above).
- `RAM_Fwd` 2.1 m and `ESSM_Fwd` 2.9 m swing radii: axes are 6.0 m apart, 1.0 m spare; ESSM to Dome_SATCOM_Fwd drum: 7.5 m apart, dome radius 1.9. House roof rails at least 3.0 m from the ESSM axis.
- `ESSM_Aft`: box tops stay under Z = 19.3 and clear of the gallery rail and the `Mk38_Aft_C` below.
- `CIWS_Fwd`: 1.9 m radius clear of Cone_Fwd (rim 3.5 m forward of its centre, 7 m aft of the gun) and of `NavRadar_1` (4.9 m away, bar radius 1.2 m). `CIWS_Aft`: clear of `Mk38_Aft_S` (3.5 m) and the bulwark.
- `SPS48_Rot`: array corner radius 3.1 m; nothing above Z = 39.5 within 3.4 m (halyards routed outside). `SPS49_Rot`: 3.7 m radius clear of Mast_Aft (4.5 m forward) and Cone_Aft below (top Z = 34 plus domes to 35.6; antenna lowest point Z = 36.9).
- `SPQ9B_Rot`: 1.25 m radius clear of the pole (2.0 m aft).
- Hangar cranes clear the overhead (Z = 19.0) and the normal-bay step; hooks clear parked aircraft only when raised (owner's logic).

## 8. LOD and budgets

| LOD | Range | Triangles | Content |
|---|---|---|---|
| LOD0 | 0-450 m | 170k target, 200k maximum | everything above |
| LOD1 | 450-1500 m | 45-55k | fine parts hidden, lattice and truss swapped for alpha cards or solid tapered forms, hangar replaced by dark cards, curves reduced |
| LOD2 (`*_Far`) | beyond 1500 m | about 5k | hull, deck slab with markings in the texture, elevator platforms, island blocks, two stacks, two masts with SPS-48 and SPS-49 masses, large domes, sponsons |

**LOD0 allocation:** hull, transom and underbody 14k; flight deck, edge, soffit, catwalks 16k; stern galleries and fantail gear 8k; island blocks, cones, platforms 18k; stacks 6k; masts and all antennas 22k; domes and sponsons 9k; RAM x2 6k; ESSM x2 6k; CIWS x2 8k; Mk 38 x3 6k; MG x7 3.5k; elevators x2 (platform, truss, guides, rails, doors) 10k; hangar interior with cranes and props 14k; boats, bays, davit, Tilly 7k; rails, nets, life rafts, whips, small fittings 14k; spare 2.5k.

**Fine parts (`Fine_*`): hidden beyond 450 m, no sun shadow, out of reflections:** rails and stanchions, nets, life raft racks (swap to one white strip card per group at LOD1), ladders, bitts and chocks, whips, halyards, mast platform rails, yardarm antennas, small domes under 1.5 m, lattice legs of Mast_Fwd, elevator truss members, sponson tube bracing, hangar props and light fittings, MG mounts, fender strakes.

**LOD2:** one material, the far atlas. Keeps `Elevator_P_Lift`, `Elevator_S_Lift` (flat slabs, so a lowered elevator still reads) and `SPS48_Rot`; all other controls dropped. Must keep: the long dark deck with the yellow line, the two outboard elevator squares, the island with two leaning stacks and two masts, the square bow and chamfered stern.

Shading: smooth with weighted normals; hard edges only at real creases (deck edge, island and stack facets, transom, sponson plates). Round forms use at least 24 segments at LOD0 (domes 32, with 12 rings), cones 32, pipes and whips 8.

## 9. Checks before hand-off

- **Overlaps:** island blocks trimmed where they join; fittings sit 0 to 0.02 m into their decks; sponson brackets end on the shell, not inside it.
- **Coplanar faces:** marking decals 0.01 m proud; elevator platform top 0.0 m level with the deck but separated by the 0.05 m gap; hangar walls at least 0.2 m inside the shell.
- **Gaps:** deck edge to soffit to shell closed; opening passages closed tubes from shell to hangar wall; no view from outside reaches the back of any face, with elevators at 0, 0.5 and 1 and doors open or closed.
- **Underwater show-through:** hull closed; nothing but hull, bulb, shafts, propellers, rudders and bilge keels below Z = 0.
- **Elevator cycle:** run Lift 0 > 1 > 0 for both; report minimum clearances; confirm an F-35B (15.6 x 10.7 m, 4.4 m high) and a folded MV-22 (19.2 x 5.6 m, 5.6 m high) placed at `_Attach` athwartships (nose inboard) fit the 13.7 x 15.2 m platform with tail overhang outboard only, pass under the opening head at Z = 16.9 and roll to `Hangar_Spot_X_1`.
- **Lanes:** every `Lane_*` polyline keeps a 12 m wide corridor clear of the island, parked-row slots (except those flagged) and deck-edge fittings.
- **Sweep:** section 7's list; report minimum clearance per mount.
- **Same-angle renders** against ref1, ref2, ref4, ref8 and ref9 at base-form stage, before fittings.

## 10. What the player notices first at RTS height

1. A long flat dark deck, square at the bow, on a tall slab-sided pale hull: an aircraft carrier shape, wider than its hull.
2. The yellow tram line down the port side with white spot marks, the white dashed line, and the big white deck numerals.
3. The two elevator squares standing outboard, and, when one is down, the lit hangar seen through the side opening.
4. The starboard island: two leaning faceted stacks with black pipes, two masts (square SPS-48 turning on the forward one, taller pole aft), white domes and the two upturned cones.
5. The white dotted line of life rafts under the deck edges, catwalks and nets.
6. The stern: flat transom, two galleries with the missile launcher and white CIWS under the deck overhang, the port-quarter RAM sponson and big dome.
7. At zoom: launcher cells, elevator truss and guide rails, sponson bracing, hangar beams, cranes and lights.

## 11. Open questions for the owner

1. **Elevator and spot positions** are from oblique photos (+/-6 to 8 m lengthwise). A top-down deck plan, if you have one, would fix elevator centres, spot positions and the spot numbering forward (1 and 3). Use the spec's values meanwhile?
2. **Hangar size and heights** (26 x 104 m, 6.4 m clear, 8.5 m high bay, opening 11.5 x 6.4 m) are guesses sized so an F-35B and a folded MV-22 fit. Confirm, or give real figures.
3. **Elevator platform orientation:** built 13.7 m fore-aft x 15.2 m athwartships from ref2/ref7. Aircraft ride athwartships (nose inboard). OK?
4. **`Elevator_X_Lift` naming:** `ships/ModelRig.cs` already drives `_Slide_` nodes with a `slide_m` property. Either add a `_Lift` rule or name the platforms `Elevator_P_Slide_Lift`; the brief's name is used here.
5. **Hangar opening doors:** not visible in any photo (always open). Keep the proposed two-leaf sliding doors, or leave the openings permanently open?
6. **Aft ESSM under the flight deck overhang:** as photographed it can only fire astern at low elevation. Accept the restricted arc for the visual rig?
7. **Positions not visible in the photos:** the third Mk 38, all seven .50 cal mounts, both Nulka launchers, SLQ-32 and SPN-43 are guesses. Keep, or supply photos?
8. **Anchors:** dark grey (proposed) or gold as in ref1 and ref7?
9. **Crash crane "Tilly":** include as a rigged deck prop (proposed), or leave it for the vehicle set? There is no fixed ship's crane to rig.
10. **Port bow parking row** blocks the rolling-takeoff line (it is from a display photo). Keep it as an optional row, or drop it?
11. **Island number on the starboard side** and a bow hull number larger than the low-vis one: reserve only what the photos show (proposed)?
