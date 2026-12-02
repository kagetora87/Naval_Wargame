# LCS 2 (Independence class) - game model design spec

Target: Godot 4 naval RTS, Anno 1800 visual bar. Seen mostly from a high RTS camera, sometimes close.
Authority: photos in `docs/reference/lcs2/` (ref1 NSM close-up, ref2 side aerial, ref3 bow quarter, ref4 overhead, ref5 stern). Where this spec and a photo disagree, the photo wins.
Real ship: 127.4 m LOA, 31.6 m beam, 4.5 m draft, aluminium trimaran. No bridge interior.

## 1. Coordinates

- Units metres. +Y up. Bow toward -Z. Starboard = +X. Origin on centreline, at the waterline (Y=0), amidships.
- Bow tip Z=-63.7, transom Z=+63.7. Keel Y=-4.5. Positions below are (x, y, z). "+-x" means mirrored pair.
- Yaw angles: 0 deg = dead ahead (-Z), positive = clockwise seen from above (toward starboard).
- Export: one glTF, root `LCS2`, applied transforms, every pivoting part its own node with origin on its pivot axis.

## 2. Hull and structure

### 2.1 Deck levels (Y)

| Level | Y | Extent (Z) |
|---|---|---|
| Keel, centre hull | -4.5 | -55 to +63.7 |
| Keel, side hulls | -2.6 | +16 to +63.7 |
| Wet deck (underside of cross-structure) | +3.0 | +2 to +63.7 |
| Hull knuckle (widest point) | +4.5 | full length |
| Foredeck | +7.0 | -63.7 to -17 |
| Weapon-zone plinth | +8.2 | -17 to -9 |
| Flight deck and side decks | +9.0 | -9 to +63.7 |
| Hangar roof (01 roof) | +15.5 | +6 to +32 |
| Pilothouse roof | +16.5 | -3 to +6 |
| Mast enclosed top | +22.0 | at Z=+12 |
| Sea Giraffe platform | +29.5 | at Z=+12 |
| Mast pole top | +33.0 | |

### 2.2 Plan outline, half-breadths (m) at stations

| Z | Waterline, centre hull | Knuckle (Y=4.5) | Deck edge |
|---|---|---|---|
| -63.7 | - (stem above water) | 0.3 | 0.3 (Y=7.0) |
| -61.0 | 0.0 (stem meets water) | 0.9 | 0.7 |
| -55 | 0.7 | 2.2 | 1.6 |
| -45 | 1.7 | 3.7 | 2.9 |
| -35 | 2.7 | 5.0 | 4.0 |
| -25 | 3.5 | 6.1 | 5.0 |
| -17 | 4.1 | 7.0 | 5.8 |
| -12 | 4.5 | 8.2 | 6.6 |
| -4 | 5.0 | 11.5 | 10.0 |
| +4 | 5.4 | 14.6 | 13.5 |
| +10 | 5.6 | 15.8 | 14.5 |
| +20 to +63.7 | 5.8 (5.5 at transom) | 15.8 | 14.5 |

- Stem: straight, raked. Top at (0, 7.0, -63.7), waterline at Z=-61.0, forefoot rounds into keel by Z=-55. Knife-sharp entry, no bulb.
- The outline is a long needle forward (ref4), then a straight diagonal flare from Z=-12 to Z=+10 out to full beam, then parallel sides to a square transom.

### 2.3 Hull forms (node `Hull`)

- `Hull_Centre`: wave-piercing centre hull. Section forward of Z=-12: flares outward from waterline to the knuckle at Y=4.5, then tumblehome (leans inboard about 12 deg) up to the deck edge. The knuckle is a hard crease line running the full length; keep it razor sharp. Below water: rounded V forward, flattening to a shallow U aft, 11 m wide flat transom underwater section.
- `Hull_Outrigger_P/S`: slender side hulls, waterline X from 12.8 to 15.0 (2.2 m wide), Z from +18 (fine pointed entry) to +63.7 (square end), keel Y=-2.6. Outer face is vertical from keel to knuckle (X=15.8 at Y=4.5 via a small flare above water), then tumblehome 12 deg to deck edge X=14.5 at Y=9.0.
- Cross-structure: the bridging box between centre hull and outriggers. Underside (wet deck) flat at Y=3.0, starting as a forward-sloping ramp from Y=7.0 at Z=-10 down to Y=3.0 at Z=+2. Each tunnel is X 5.8 to 12.8 (7 m wide).
- `Transom`: flat, vertical, full width at Z=+63.7 from Y=9.0 down. Two tunnel arches (ref5): each 7 m wide, opening from the water to a top at Y=3.0 with 1.2 m radius corner fillets, giving a flattened-arch look. Centre hull transom between them is 11.6 m wide; outrigger ends are 2.2 m wide pillars. Four waterjet nozzles on the centre hull transom at x = +-1.5 and +-4.0, y=-0.6, 1.1 m diameter black rings, half submerged.
- Hull side has one more soft crease: a chine at Y=+1.2 on the centre hull forward of Z=-10 (spray rail, 0.15 m step).
- Close the mesh: all three hulls and the tunnels are fully modelled below water, watertight, no open bottoms.
- Hull-side details (normal map only at LOD1+): mooring recesses with rounded-rectangle openings at (+-5.3, 5.8, -22) and (+-14.9, 6.5, +55); mission-bay side door outline starboard 6 x 4 m at (15.2, 6.5, +38); RHIB recess starboard 9 x 3 m at (14.6, 7.0, +22), modelled 1.5 m deep with a grey RHIB inside; louvre grilles (see 4).

### 2.4 Foredeck (node `Foredeck`)

- Deck Y=7.0, Z -63.7 to -17, bounded by the deck-edge outline. Stanchion-and-wire guard rail, 1.1 m high, with fold-down safety nets at the gun (ref1). Anchor pocket: recessed 1.5 m opening in the starboard bow side at (1.2, 5.5, -58). Two bollard pairs and a capstan at Z=-52.
- Weapon-zone plinth: raised box Y=7.0 to 8.2, Z -17 to -9, half-breadth 4.5, front face vertical, carries the SSMM.

### 2.5 Superstructure (node `Superstructure`) - faceted, keep every facet flat and hard-edged

- Forward glacis: one large plane rising from (y=8.2, z=-9) to the pilothouse window sill (y=13.3, z=-3), about 40 deg from horizontal. Its side edges run down and forward along the diagonal hull flare so that hull tumblehome and glacis sides merge into one continuous faceted face (ref1, ref3). Half-breadth 6.6 at bottom, 10.5 at sill.
- `Pilothouse`: Y 13.3 to 16.5, front at Z=-3, back at Z=+6. Octagonal front in plan: centre front panel 11 m wide; two corner facets angled 35 deg aft, each 4.5 m; side panels run aft at half-breadth 10.5. All walls lean inboard 12 deg. Roof overhangs 0.3 m as a brow.
- Window band: 1.3 m tall, sill Y=13.6. Front panel 7 windows, each corner facet 3, each side 2 (ref1). Windows are 1.25 m wide with 0.25 m mullions, rounded 0.1 m corners, inset 0.05 m. Dark reflective glass, opaque.
- Bridge wing platforms: open deck at Y=13.0 from the pilothouse side out to half-breadth 12.5, Z -1 to +5, railed.
- `Hangar_Block`: Y 9.0 to 15.5, Z +6 to +32, half-breadth 11.0 at the base leaning in 12 deg to 9.6 at the roof. Leaves a 3.5 m side deck each side at Y=9.0. Roof edge railed.
- Aft face (Z=+32, ref5): hangar door opening 15 m wide x 5.5 m high, sill at Y=9.0, centred x=-0.5, split by a 0.8 m pillar into a 9 m port door and a 5.2 m starboard door. Segmented roller doors modelled closed. Yellow/black diagonal hazard stripe 0.5 m tall across the door header. Two white vertical drainpipes/masts flanking the pillar. Personnel doors and ladders either side.
- Roof clutter (static): ventilation boxes, 4 life-raft canisters per side on the side decks, decoy launcher group (6-barrel tube clusters, 2 units) on the starboard forward side deck at (11.5, 9.0, -1) as in ref1.

### 2.6 Mast (node `Mast`, base centre (0, 16.5, +12))

- `Mast_Lower` (enclosed): truncated faceted pyramid, base 6.0 wide x 7.5 long at Y=15.5/16.5, top 2.6 x 3.0 at Y=22.0. A forward wedge block projects ahead of it to Z=+7 with a triangular front face (ref1) carrying the EO ball; block top at Y=19.0.
- `Mast_Upper` (lattice): four 0.25 m tube legs converging from the 2.6 x 3.0 top to a 1.6 m square platform at Y=29.5, X-braced on all four sides in three bays. Yardarm: 9 m wide tube at Y=26.0 with 4 whip aerials (3 m), signal halyards, small antennas. Two raked 6 m whip antennas at the mast base pointing up and aft. Pole mast from platform to Y=33.0 with wind sensor and lights.
- Lattice tubes are real geometry at LOD0/1 (6-sided), alpha-tested cards at LOD2, a solid tapered prism at far LOD.

### 2.7 Flight deck (node `FlightDeck`)

- Y=9.0, Z +32 to +63.7 (31.7 m), half-breadth 14.5 (29 m). Flat, sharp edge, 0.25 m thick lip overhanging the transom by 0.3 m. Safety nets: 1.2 m wide frames angled 10 deg up, all round the three open sides, alpha-tested mesh.
- Markings (ref4, ref3), all white, 0.3 m line width: perimeter rectangle inset 2.5 m from the edges; centreline full length; athwartship line at Z=+47; landing circle 7 m diameter centred (0, 9.0, +47) with a 1 m centre ring; second touchdown box outline 9 x 9 m forward port at (-6, 9.0, +38); forward "T" line-up bars at Z=+35; hull number "2" 3 m tall near the aft edge reading from astern. Tie-down points: 0.25 m dark dots on a 1.5 m grid.

## 3. Weapons and sensors

Control convention for every animated mount: two normalised inputs.
`train01`: 0 = stowed heading, value v turns the train node by v x 360 deg clockwise (seen from above) from the stowed heading; values inside the blind arc are clamped to the nearest limit.
`elev01`: 0 = stowed elevation, 1 = maximum elevation, linear.
Train node rotates about its local +Y; elevation node about its local +X. Node origins sit on the axes given.

### 3.1 Mk 110 57 mm gun (node `Mk110`, attach (0, 7.0, -30))

- `Mk110_Base`: fixed ring, 3.0 m diameter x 0.35 m, with bolt circle.
- `Mk110_Train` (pivot: vertical axis through (0, 7.0, -30)): faceted low-RCS cupola, 3.6 wide x 4.6 long x 2.5 high, 9 flat facets - wedge front with a vertical 0.5 m wide barrel slot, sloped sides, flat back with an access door, flat top with a small radar-dome bump (0.4 m) on the starboard top front.
- `Mk110_Elev` (pivot: horizontal axis at local (0, 1.45, -0.6)): cradle + barrel. Barrel 3.3 m exposed, 0.11 m diameter at muzzle, 0.2 m at root, perforated muzzle sleeve 0.4 m, black elastomer slot seal that follows the barrel.
- Train: stowed 0 deg (ahead), limits +-150 deg (train01 0 to 0.417 and 0.583 to 1). Elevation: 0 deg stowed, max +77 deg (elev01 1). Depression to -10 deg allowed by script as elev01 = -0.13.
- Muzzle point node `Mk110_Muzzle` at the barrel tip.

### 3.2 SSMM Longbow Hellfire module (node `SSMM`, attach (0, 8.2, -13))

- `SSMM_Box`: 3.8 wide x 3.0 long x 0.9 high coaming on the plinth, grey, with lifting eyes and a cable trunk on the aft side.
- `SSMM_Cells`: 24 vertical cells, 4 rows (fore-aft) x 6 across, each a 0.42 m square frangible cap, 0.55 m pitch, light grey with dark rims.
- `SSMM_Door_P/S`: two flat cover doors, each 1.9 x 3.0 m, hinged along the outboard long edges (axis parallel to Z at x = +-1.9, y = 9.1). `deploy01` 0 = closed flat, 1 = open 100 deg outboard. No train or elevation.
- Launch points: 24 nodes `SSMM_Cell_01..24` at cap centres, direction +Y.

### 3.3 NSM quad launchers (nodes `NSM_P`, `NSM_S`, attach (-+2.3, 7.0, -23))

- Fixed, no pivots. Each: `NSM_Frame` - welded tube/plate A-frame cradle 3.0 long x 1.9 wide, two triangular side trusses, on a 0.25 m deck pedestal; `NSM_Canister_1..4` - four box canisters in a 2 x 2 stack, each 4.1 long x 0.82 x 0.82, ribbed with 3 reinforcing bands, flat frangible front cover, rear blast cover, light grey; red-orange safety covers on the rear connectors (the small orange dots in ref1).
- Orientation: canister axis elevated 25 deg; starboard launcher yawed +70 deg, port launcher -70 deg (firing outboard and slightly forward, crossing blast away from the gun). Rear of each rack overhangs the centreline, so the two racks sit back to back in a shallow V as in ref1.
- Launch points `NSM_S_1..4`, `NSM_P_1..4` at front cover centres, direction along the canister axis. Blast emitter at each rear cover, opposite direction.

### 3.4 SeaRAM (node `SeaRAM`, attach (0, 15.5, +29.5), hangar roof aft edge on centreline)

- `SeaRAM_Pedestal`: fixed 1.6 m diameter x 0.9 m drum on a 2.4 m square plinth.
- `SeaRAM_Train` (vertical axis through attach point): yoke with two arms, electronics boxes on the back.
- `SeaRAM_Elev` (horizontal axis at local (0, 2.6, 0)): white radome (Phalanx type) - vertical capsule 1.0 m diameter x 1.9 m tall above the axis; below it the 11-cell launcher box 1.1 wide x 0.9 high x 2.0 long with 11 round tube covers on the front face; small FLIR box on the port side of the radome.
- Overall height 4.7 m. Stowed heading 180 deg (facing aft). Train limits +-155 deg either side of aft (train01 0 to 0.43 and 0.57 to 1). Elevation 0 deg stowed, max +80 deg; depression to -10 deg as elev01 = -0.125.
- Launch point `SeaRAM_Muzzle` at the centre of the tube face.

### 3.5 Radars and sensors

| Node | Form | Position | Motion |
|---|---|---|---|
| `SeaGiraffe` | Sea Giraffe AMB: flat slab antenna 2.2 wide x 1.9 high x 0.3 thick, tilted back 15 deg, on a 0.7 m turntable drum | (0, 29.5, +12) | rotates about Y, 60 rpm |
| `NavRadar_Fwd` | slotted bar 2.4 x 0.25 x 0.15 on a pedestal box (ref1, ahead of the mast) | (0, 17.6, +3) | rotates about Y, 24 rpm |
| `NavRadar_Mast` | slotted bar 1.8 m on a bracket on the mast front | (0, 24.0, +10.6) | rotates about Y, 24 rpm |
| `EO_Ball` | 0.6 m sensor ball on a short yoke, on the wedge block triangular face | (0, 18.2, +7.4) | train +-170 deg, elev -20 to +80, stowed ahead/0 |
| `Radome_Sat_P/S` | large SATCOM radomes, 3.4 m diameter sphere on a 1.0 m high x 2.4 m collar, smooth (16 segments min at LOD0) | (-+7.2, 15.5, +11) | static |
| `Radome_Small_1` | 1.4 m dome on 0.5 m collar, pilothouse roof starboard | (4.5, 16.5, +1) | static |
| `Radome_Small_2` | 1.0 m dome on top of the mast wedge block | (0, 19.0, +9) | static |
| `Radome_Small_3/4` | 0.8 m domes on hangar roof aft corners | (+-7.5, 15.5, +28) | static |
| `ESM_Array` | 4 flat panel boxes 0.6 m on the mast at Y=23 | around mast | static |

Large radomes are slightly lighter and smoother than the hull paint and must read as the two most prominent round shapes on the ship (ref1, ref4).

## 4. Smoke, exhaust and wake emitters

The class has no funnel. Exhaust leaves through outboard-facing outlets at the top of the hangar block sides and through hull-side louvres.

| Node | Position | Direction (unit, x y z) | Use |
|---|---|---|---|
| `Exhaust_GT_S` | (10.2, 14.6, +20) | (0.64, 0.64, 0.42) | starboard gas turbine, heat haze + thin grey-brown smoke, strongest above 25 kn |
| `Exhaust_GT_P` | (-10.2, 14.6, +20) | (-0.64, 0.64, 0.42) | port gas turbine |
| `Exhaust_Diesel_S` | (15.6, 6.2, +30) | (0.98, -0.17, 0.10) | starboard main diesel, faint dark puff on throttle-up, thin haze |
| `Exhaust_Diesel_P` | (-15.6, 6.2, +30) | (-0.98, -0.17, 0.10) | port main diesel |
| `Exhaust_Gen_S/P` | (+-15.6, 6.2, +44) | (+-1, 0, 0) | generators, very faint haze, always on |
| `Jet_1..4` | (+-1.5 / +-4.0, -0.6, +63.9) | (0, 0, 1) | waterjet rooster tail and wake origin |
| `BowSpray_P/S` | (+-0.6, 0.3, -59) | (+-0.5, 0.5, 0.7) | bow spray |
| `OutriggerSpray_P/S` | (+-14.0, 0.2, +19) | (+-0.3, 0.4, 0.86) | side-hull spray |

- GT outlets are modelled: rectangular 2.2 x 1.4 m openings cut into the roof-edge chamfer of the hangar block, canted 45 deg outboard, 0.6 m deep, black heat-stained interior with a louvre grid.
- Diesel and generator outlets are 1.6 x 1.0 m louvred rectangles on the hull side above the knuckle, 0.1 m recess, soot streak trailing aft and down.

## 5. Materials (PBR, real texture detail, Godot ORM packing)

Four material sets. All unique-unwrapped; mirrored UVs allowed except where text or asymmetric detail appears.

| Set | Maps | Texel density |
|---|---|---|
| `M_Hull` (hull, transom, underwater) | 4096 albedo, normal, ORM | 40 px/m |
| `M_Super` (superstructure, mast, hangar) | 4096 albedo, normal, ORM | 64 px/m |
| `M_Deck` (foredeck, side decks, flight deck, roofs) | 4096 albedo, normal, ORM | 56 px/m |
| `M_Fit` (weapons, radars, radomes, rails, clutter) | 2048 albedo, normal, ORM + alpha for nets/rails | 128 px/m |

Plus one shared tiling detail set (512, 0.5 m tile, on UV2): fine paint orange-peel normal for painted metal, coarse grit normal for non-skid. This carries close-zoom sharpness.

- Haze grey paint (hull and superstructure). Albedo: neutral light grey, sRGB about (150, 153, 155), with large-scale tonal blotching +-4 %, slightly different tint per plate, faint lighter repaint rectangles, bare unpainted-aluminium look is NOT used above the boot line. Normal: plate butt welds as raised 8 mm beads on a roughly 2.4 m x 6 m plate grid, faint "hungry horse" dishing between frames (very low amplitude, visible only in grazing light), door and hatch outlines, vent louvres, pad-eyes, rivet-free. Roughness: 0.55 base, 0.45 where rubbed, 0.7 in streaks and salt-dried areas. Metallic 0.
- Weathering level: light to moderate, a working ship, not a wreck. Vertical grey-brown streaks below every scupper, louvre and deck edge (0.5 to 3 m long); orange-brown rust weeps only at steel fittings (bollards, rail sockets, anchor pocket, tie-downs), small and sparse; soot fan aft of each exhaust outlet; salt bloom band 0 to 1.5 m above the waterline (lighter, rougher); scuffing where fenders sit along the outrigger sides.
- Boot topping and underwater: black band from Y=-0.3 to Y=+0.6 with a crisp top edge, roughness 0.5, light green-brown slime line at the water. Below it dark blue-black antifouling (ref1 shows blue at the bow), sRGB about (25, 35, 60), roughness 0.65, faint scrape marks. Draft marks in white at bow and transom.
- Hull number "2": low-visibility dark grey with thin black shadow edge, 2.4 m tall on both bow sides at (+-2.5, 5.6, -53) (ref3), and 2.0 m tall on the port half of the transom at (-9.5, 6.5, +63.7) (ref5). Baked into `M_Hull` albedo; no mirrored UVs there.
- Non-skid deck. Albedo: dark grey sRGB about (72, 74, 76), noticeably darker than the hull; lighter-grey painted walkway lines 0.1 m wide forming the rectangular panel pattern seen in ref1 (roughly 1.2 x 2.4 m cells on the foredeck and roofs); worn paler traffic lanes; rust-brown tie-down cups on a 1.5 m grid; dark stains near the gun and behind the NSM rear covers (blast scorch). Normal: coarse grit from the detail map, recessed tie-down cups, deck seams, flush hatch outlines. Roughness 0.85, dropping to 0.6 in worn lanes and puddle-prone edges.
- Flight deck markings: white, slightly chipped and tyre-scuffed, roughness 0.7, same grit normal as the deck (paint does not hide the grit). Hazard stripe at the hangar door: yellow/black, faded.
- Windows: albedo near-black blue-green (10, 18, 22), roughness 0.08, metallic 0, specular high so they pick up sky reflection; thin lighter gasket frame in the normal map; no transparency, no interior.
- Radomes: off-white grey (185, 187, 186), roughness 0.4, smooth normal with one equatorial seam and gore panel seams, light dust streaks from the top.
- Rubber/black parts (gun slot seal, cable runs, fenders, RHIB tubes, waterjet rings, antenna bases): albedo (20, 20, 20), roughness 0.8, no metal.
- Bare metal: only the 57 mm barrel muzzle sleeve and waterjet nozzles (metallic 1, roughness 0.4, dark). Life-raft canisters white, life rings orange, decoy tube caps red-orange: small saturated accents as in ref1.
- AO: bake per set into ORM red; include contact AO under every fitting.

## 6. Triangle budgets and LODs

| LOD | Camera distance | Triangles | Notes |
|---|---|---|---|
| LOD0 | under 150 m | 70,000 | everything modelled: rails, nets, lattice tubes, window insets, tie-down cups in normal only |
| LOD1 | 150 to 400 m | 28,000 | rails become alpha cards, window insets flattened, NSM frames simplified, small clutter merged |
| LOD2 | 400 to 900 m | 9,000 | lattice becomes cards, rails and nets removed, whips removed, small radomes kept as 8-sided domes, NSM = 2 boxes on wedges |
| Far (RTS default zoom) | over 900 m | 2,500 | hull + superstructure silhouette, gun, NSM blocks, SeaRAM, 2 big radomes, solid mast prism; single 1024 atlas baked from LOD0 |

- Share of LOD0: hull 14k, superstructure 12k, decks and nets 8k, mast 9k, Mk 110 5k, NSM pair 7k, SSMM 2k, SeaRAM 5k, radars/radomes 5k, clutter 3k.
- Animated nodes (gun, SeaRAM, Sea Giraffe, nav radars, SSMM doors) keep the same node names and pivots at every LOD; EO ball and nav radars stop animating at LOD2; only Sea Giraffe, gun and SeaRAM animate at far LOD.
- Shadow casting: rails, nets, whip aerials, halyards, tie-downs, life rings never cast shadows. From LOD1: lattice bracing, small radomes 3/4, ESM boxes, nav radars and deck clutter stop casting. From LOD2: only hull, superstructure, mast, gun, NSM, SeaRAM and big radomes cast. Far LOD: one simplified shadow proxy (600 tris).
- Water reflection pass: always uses LOD2 or lower; excludes rails, nets, aerials, lattice cards, deck clutter and all underwater geometry.
- Silhouette rule: the knuckle line, the pilothouse facets, the two big radomes and the mast outline must survive unchanged down to the far LOD.

## 7. Modeller checks (all must pass before hand-off)

1. Same-angle renders: for each of ref1 to ref5, match camera position, lens and sun direction and render the model beside the photo at the same size. Compare silhouette, facet edges, proportions of foredeck : superstructure : flight deck (about 47 : 28 : 25 in length), radome sizes, mast height, tunnel arch shape. Fix anything that reads differently before texturing, and repeat after texturing.
2. Dimension check: bounding box 127.4 long x 31.6 wide; keel at Y=-4.5; waterline exactly at Y=0; flight deck at Y=9.0.
3. Overlap check: sweep every mount through its full train and elevation range and confirm no intersection - gun barrel vs NSM racks and guard rails (lower the rails/nets around the gun if needed), SeaRAM vs roof rail and small radomes, Sea Giraffe vs mast pole, SSMM doors vs glacis and plinth edge. No z-fighting coplanar faces anywhere.
4. Underwater show-through: view from below and through transparent water at a low angle. All three hulls closed and watertight, tunnels have a roof, no interior faces, no backfaces visible, nothing unintended crossing Y=0 (only hulls, boot topping and half-submerged waterjet rings do). Wet deck must clear the water by 3.0 m everywhere.
5. Smooth vs faceted: radomes, gun barrel, SeaRAM radome, waterjet rings, hull underwater curvature, tunnel fillets and bow forefoot must look round at LOD0 close zoom (smooth shading, enough segments, no visible polygon steps on the silhouette). Hull knuckle, tumblehome planes, glacis, pilothouse, mast lower and gun cupola must stay flat with hard edges - no accidental smoothing across them.
6. Normals and shading: weighted normals on large flat panels, no shading gradients on flat facets, no flipped faces.
7. Pivots: each train node spins cleanly about its vertical axis with no wobble; elevation nodes hinge at the stated axis; at control value 0 every mount is in its stowed pose.
8. RTS-zoom read test: render at 1920x1080 with the ship about 250 px long from 55 deg above. It must still read as LCS 2: needle bow, wide square stern, dark flight deck with white markings, two pale radomes, dark window band.
9. Texture check: no visible mirroring seams on the centreline, hull numbers not mirrored, texel density within 20 % of target on each set, no flat untextured colour on any surface over 0.5 m.
