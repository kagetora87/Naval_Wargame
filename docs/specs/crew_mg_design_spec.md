# Crew figure and deck machine gun: Design Spec

Scope: two small assets (`Crew`, `MG`), their placement on the LCS 2 foredeck, and the look of crew reactions. Art only, no code.
Units and axes as `lcs2_design_spec.md`: metres, +Y up, bow toward -Z, starboard +X. Both assets are modelled facing -Z with the origin on the deck.
Tags: [P] published (class-typical real figure), [E] estimate (tuning start). Ship coordinates quoted from `lcs2_design_spec.md` are tagged [S].
All sizes are final game metres. They are already chunked up for readability, so do **not** apply the 1.2x fitting scale to either asset.
Style: deliberately stylised and cheap, a "toy sailor", but every part is a shaped form with textured materials. Nothing is a bare cube or cylinder, and all round forms are smooth-shaded.

## 1. Crew figure (node `Crew`)

At 300 m the figure is about 7 px tall [E], so it is designed as three colour blocks first and a character second.

### 1.1 Proportions

Total height 1.80 [E] including helmet, about 3.6 heads tall [E]. The guard rail (1.1 [S]) comes to its belly.

| Form | Shape | Size (m) [E] |
|---|---|---|
| Helmet | Rounded dome, slightly flattened on top, with a rolled rim that flares 0.02 and dips over the ears and nape. Chinstrap in the texture | 0.40 wide x 0.44 long x 0.24 high, sits Y 1.56 to 1.80 |
| Head / face | Egg-shaped, chin slightly narrower, small nose bump. Features are texture only | 0.30 wide x 0.32 high |
| Torso | Soft barrel in coveralls, slightly wider at the hips than the waist, collar roll at the neck | 0.44 wide x 0.30 deep, Y 0.62 to 1.26 |
| Lifejacket | Foam-panel vest: two front panels, one back panel, and a thick horseshoe collar that lies over the shoulders. Stands 0.05 proud of the torso | 0.56 wide x 0.40 deep, Y 0.80 to 1.32 |
| Arms | Tapered sleeves with a fold at the elbow and a cuff roll | 0.50 long, 0.14 to 0.11 diameter |
| Hands | Mitten shape with a thumb bump, bare skin | 0.12 long |
| Legs | Short tapered trouser legs, bagged over the boot top | 0.46 long, 0.19 to 0.16 diameter |
| Boots | Rounded toe cap, heel block, sole lip | 0.30 long x 0.14 wide x 0.16 high |

The collar is the reason for choosing the foam-panel vest over an inflatable: it puts orange on the shoulders, where a high camera sees it.

### 1.2 Budget, atlas, materials

- LOD0 (under 60 m [E]): 700 tris [E]. Helmet and head use at least 12 radial segments, limbs 8, all smooth-shaded.
- LOD1 (60 to 500 m [E], the normal RTS view): 140 tris [E]. Arms become one piece, hands and boots merge, and the vest merges into the torso but keeps its silhouette width.
- Beyond 500 m [E]: an 8-tri three-colour block (green cap, orange middle, blue base), culled at 900 m [E].
- One atlas, 512 x 512 [E], with albedo, normal and ORM. Nearest-colour mips must keep the three blocks unmixed, so leave 8 px gutters [E].

| Atlas region (px) [E] | Content | Albedo sRGB [E] | Roughness [E] |
|---|---|---|---|
| 0,0 to 256,256 | Coverall fabric: twill weave, seams, chest pocket, zip fly, knee and elbow folds in the normal map, paler worn knees | 38/78/158 | 0.85 |
| 256,0 to 512,192 | Lifejacket: coated nylon with stitched panel seams, two black webbing straps with grey buckles, two reflective tape bars on the chest and one across the collar back | 240/98/20, tape 215/220/215, webbing 30/30/32 | 0.70, tape 0.30, buckles 0.45 |
| 256,192 to 384,320 | Helmet: painted shell with edge chips to a darker primer, rim shadow, chinstrap | 40/62/42, chips 28/36/28 | 0.55 |
| 384,192 to 512,256 | Boots: black leather with scuffed toe and rubber sole | 28/28/30 | 0.60, sole 0.90 |
| 0,256 to 512,384 | Face tiles, 8 x (64 x 64) in one row | see 1.3 | 0.60 |
| rest | Spare | | |

No metal anywhere (metallic 0). Baked ambient occlusion under the vest, rim and collar.

### 1.3 Face and skin variants (8)

Each 64 x 64 tile holds the face in its top 48 rows and a plain skin strip for the hands in its bottom 16 rows. Face and hand UVs both sit in tile 0, so one per-instance value `face_index` (0 to 7) shifts both together. Assign by a random seed per figure.

| # | Skin sRGB [E] | Brow / hair at the temple [E] |
|---|---|---|
| 0 | 241/208/182 | Light brown 120/85/50 |
| 1 | 226/183/150 | Ginger 150/80/40 |
| 2 | 214/170/124 | Black 25/22/20 |
| 3 | 190/140/98 | Dark brown 50/35/25 |
| 4 | 160/108/72 | Black |
| 5 | 124/80/52 | Black |
| 6 | 92/58/40 | Black |
| 7 | 62/40/30 | Black, with grey flecks |

All faces use the same simple construction: two dark eye dots 4 px wide, a brow stroke, a soft nose shadow, a short mouth line and a cheek tint. Variation comes from skin tone, brow and hair colour, brow weight, and stubble or a moustache shade on two of the tiles. Do not vary eye or lip shapes into caricature. The dark tiles need a lighter cheek and nose highlight so the face still reads under the helmet shadow.

### 1.4 Skeleton and poses

Pivot heights are in metres above the deck [E]. LOD1 drops the forearm bones.

| Bone | Pivot (X, Y) | Parent |
|---|---|---|
| `Root` | 0, 0 (between the feet) | - |
| `Pelvis` | 0, 0.62 | Root |
| `Spine` | 0, 0.82 | Pelvis |
| `Head` | 0, 1.30 | Spine |
| `UpperArm_L/R` | -+0.25, 1.22 | Spine |
| `Forearm_L/R` (LOD0 only) | elbow, 0.25 down the arm | UpperArm |
| `Leg_L/R` (no knee) | -+0.11, 0.62 | Pelvis |

Each pose is driven by a 0-1 control. Angles are [E].

| Control | Pose |
|---|---|
| `idle01` (3 s loop) | Arms hang 10 degrees out, spine sways +-2 degrees, head turns +-15 degrees |
| `walk01` (0.8 s cycle, 1.4 m/s) | Legs swing +-30 degrees, arms counter-swing +-35 degrees, body bobs 0.03 m, spine leans 5 degrees forward |
| `mg01` (0 = idle, 1 = on the gun) | Feet 0.35 apart, spine 10 degrees forward, upper arms 55 degrees forward, forearms bent 40 degrees so both hands meet the grips 0.42 ahead of the chest at Y 1.22. `fire01` adds a 0.01 m, 8 Hz shake |
| `duck01` | From the gun pose: spine 45 degrees forward, helmet top at 1.25 |
| `flail01` (0.5 s loop) | Arms windmill +-80 degrees out of phase, legs kick +-40 degrees, head back 15 degrees |
| `float01` (3 s loop) | Body on its back, 30 degrees from horizontal, arms out 60 degrees, legs trailing, a slow arm wave every second loop |

### 1.5 Colour blocking (must hold from 300 m, 55 degrees above)

- Helmet top: a dark green disc, the largest single shape from above.
- Lifejacket collar and shoulders: an orange ring around the helmet. This is the "there is a person here" signal against a grey deck and blue sea.
- Coverall legs and sleeves: blue, visible below and beside the orange.
- The face is not needed at this range. It only has to read under about 60 m [E].

## 2. Machine gun mount (node `MG`)

A generic pintle-mounted heavy machine gun of the 12.7 mm class. Use generic forms only and do not reproduce any one real weapon's receiver details or markings.

### 2.1 Forms

| Node / form | Shape | Size (m) |
|---|---|---|
| `MG` base plate | Round plate with a chamfered edge, 6 bolt heads and a weld bead (normal map) | 0.50 diameter x 0.03 [E] |
| Pedestal | Tapered tube, wider at the foot, 4 gusset webs at the base, collar at the top | 1.05 high, 0.16 to 0.11 diameter [E] |
| `MG_Train` yoke | U-shaped fork with rounded cheeks, friction lock lever | 0.20 wide x 0.20 high [E] |
| `MG_Elev` cradle | Shallow tray with a soft-mount buffer block and two pins | 0.45 long x 0.12 wide [E] |
| Receiver | Long box with rounded edges, top cover with a hinge, rear sight block, charging handle on the right | 0.60 x 0.10 x 0.14 [E] |
| Barrel | Heavy tapered barrel with a carrying handle and a short perforated jacket at the root. Thickened about 1.3x for readability [E] | 1.10 long [P, class typical], 0.060 at the root to 0.045 [E] |
| Flash hider | Short cone with 4 slots | 0.10 long, 0.07 diameter [E] |
| Spade grips | Two vertical grips in a D-frame behind the receiver, butterfly trigger between them | Frame 0.20 wide x 0.16 high, grips 0.035 diameter [E] |
| Ammunition box | Lidded can on a tray on the left of the cradle, lid latch, stencil block | 0.30 x 0.16 x 0.19 [E] |
| Feed belt | Curved strip from the box to the feed slot, links and rounds in the normal map, brass and dark link colours | 0.25 long x 0.03 wide [E] |
| `MG_Shield` (optional) | Flat plate with clipped top corners, a barrel notch and a rolled edge, fixed to the yoke | 0.60 wide x 0.45 high x 0.012 [E] |

Overall gun length is 1.65 [P, class typical].

Shield: recommended, as a toggle that is on by default. It gives the mount a readable flat shape at RTS range, where the bare gun is a one-pixel line. It does not hide the gunner from the usual high camera.

### 2.2 Pivots and limits

- `MG`: mount root on the deck. Fixed parts are the base plate and pedestal.
- `MG_Train`: vertical axis through the pedestal centre, pivot at local (0, 1.10, 0) [E]. Control `train01`, 0 to 1, maps linearly across the arc in section 3.
- `MG_Elev`: horizontal athwart axis at local (0, 1.25, 0) [E]. Control `elev01`, 0 to 1, maps -20 to +45 degrees [E]. Level is `elev01` = 0.31.
- `MG_Muzzle`: empty at the flash hider tip, local (0, 1.25, -1.30) at level [E], pointing along the bore.
- `MG_Eject`: empty under the receiver on the right, for cases and links.
- Gunner: `Crew` root sits 0.60 [E] behind the train axis, as a child of `MG_Train` so he walks round with the gun. Grips are 0.18 behind the axis at Y 1.22 [E], which matches the `mg01` hand position.

### 2.3 Budget and materials

- LOD0 1,200 tris, LOD1 (over 60 m) 250 tris, with the belt, sights and bolts removed [E]. One 512 x 512 set [E].
- Gun: dark parkerised gunmetal, sRGB 46/48/50, metallic 1, roughness 0.55. Edges are worn to brighter steel (130/132/135, roughness 0.35) on the grips frame, top cover, handle and muzzle. Heat-blued tint on the front third of the barrel. [E]
- Grips: black rubberised, 25/25/26, metallic 0, roughness 0.80, with fine knurl in the normal map. [E]
- Pedestal, yoke and shield: painted the ship's grey, sampled from `M_Fit`, roughness 0.60, with chipped edges and small rust weeps at the base bolts. [E]
- Ammunition box: olive drab 78/84/56, roughness 0.65, with scuffed corners. [E] Paint it white if the foredeck ready-use lockers are white, so the two read as a set.

### 2.4 Firing look

- Rate about 500 rounds a minute [P, class typical], in bursts of 5 to 8 rounds with 0.6 s gaps [E].
- Muzzle flash: a four-point star, 0.35 long x 0.25 wide, sRGB 255/220/140 with a white core, one frame (0.03 s) per shot. A small warm light of 4 m range. A thin grey wisp of smoke 0.3 across that clears in 0.5 s. [E]
- Tracer: one visible round in five [P, common practice]. Red-orange 255/70/30 with an emissive core. A 6 m streak at 880 m/s [P, class typical], 0.10 wide, clamped to at least 1.5 px so it shows at RTS range. It burns out at the configured range, which defaults to 1,500 m [E] (real effective range is about 1,800 m [P]).
- Impacts: on water, a walking line of 0.6 m splashes. On ships, small yellow-white sparks and no mark. On boats, sparks plus a pale splinter puff, with no fire or smoke emitter. [E]
- Brass: small cases from `MG_Eject`, 3 to 4 visible per burst, LOD0 only [E].

## 3. Placement on the foredeck

| Node | Attach (X, Y, Z) | Train arc (0 = dead ahead, clockwise positive) |
|---|---|---|
| `MG_S` | (+2.45, 7.0, -42) [E] | -20 to +150 degrees [E] |
| `MG_P` | (-2.45, 7.0, -42) [E] | +20 to -150 degrees [E] |

- Deck half-breadth at Z = -42 is about 3.2 (interpolated from the [S] table), so each pedestal is 0.78 inboard of the rail [E].
- The main gun is at Z = -30 [S] and its barrel tip reaches about 4.5 m from its axis [E]. The mounts are 12.2 m away, clear of the cupola and barrel sweep. They are also clear of the NSM racks at Z = -23 [S] and of the capstan and bollards at Z = -52 [S].
- Gunner footprint: a circle of 0.95 radius about the train axis [E]. This leaves a 3.0 m clear lane on the centreline between the two gunners. Paint a 1.9 m worn, slightly darker ring on the deck texture under each mount.
- Rail: the muzzle overhangs the rail by about 0.5 when trained abeam. Drop the rail to 0.80 high over a 2.0 m length at each mount [E] so the barrel clears it at full depression.
- Arcs stop 20 degrees across the bow and never point inboard, so neither gun can sweep the main gun or the other gunner.
- Open issue for the coder, not solved by art: the mounts are 11.5 degrees either side of the main gun's line ahead, and the 57 mm bore line is at Y = 8.45 [S], below the gunners' helmet tops at 8.80. When the main gun fires within about +-20 degrees of the bow below +10 degrees elevation, play `duck01` or hold the MG crew off the mounts. [E]
- The "little white mag boxes" could not be identified in the three reference images. If ready-use lockers already exist on the foredeck model, slide each mount along the rail to put a locker 0.6 to 1.0 m aft of the gunner, and keep the clearances above.

## 4. Reactions look

**Thrown overboard** (blast about 2 to 6 m away [E]). The figure leaves the deck up and away from the blast at 6 to 12 m/s [E], tumbling at 1 to 2 turns a second about a random horizontal axis with `flail01` running. It falls on a plain arc for about 1.5 to 2 s [E] from the 7 m deck. The splash is a white column 1.5 high and 2 wide with a 3 m foam ring, about 0.15x the shell splash, reusing the existing splash block [E]. The figure is under for 0.6 s, then pops up into `float01`: on its back with head and chest out, the orange collar framing the face, bobbing +-0.08 m on a 3 s period with a slow yaw drift [E]. The ship then sails away from it. In the water the orange vest and collar are the only strong colour, so keep them above the surface.

**Direct hit** (within about 2 m [E]). The figure is removed in one frame. In its place: a dark red mist puff 1.5 m across lasting 0.3 s, and one splatter decal on the nearest bulkhead within 4 m, or on the deck if there is none [E]. Optional: the helmet survives as a loose prop that drops and rolls to rest.

Splatter decal:
- Stylised and paint-like, not anatomical: a solid irregular blot with 5 to 8 pointed lobes thrown away from the blast point, and a few satellite dots. No texture inside the shape beyond a slightly darker rim.
- Size: blot 1.2 to 1.8 m across [E]. On vertical surfaces, 3 to 6 drips 0.3 to 0.8 m long and 0.04 wide with rounded ends, which grow downward over 2 s [E]. On the deck there are no drips, only radial streaks up to 1.0 m.
- Colour: fresh 120/14/14 with roughness 0.25, drying over 20 s to 60/12/12 with roughness 0.70 [E]. Alpha 0.9, with normal-map influence from the surface below kept so deck grit and panel seams show through.
- Atlas: 4 variants (2 wall, 2 deck) on one 512 x 512 alpha texture [E]. Random rotation for deck variants only. Wall variants always keep drips pointing down.

## 5. Builder checks

1. Same-angle render: match the camera of `pc2_cells_15m.jpg` and render the foredeck with both mounts and gunners. Compare colour and value against the deck and rail. Then a 300 m, 55 degree render at 1920 x 1080.
2. Scale: stand a figure at the rail. The rail top must cross the vest between Y 1.05 and 1.15, and the helmet top must be at 1.80. Stand it at the gun: both hands on the grips with no gap or intersection across the full train and elevation range.
3. Read test at 300 m: green dot, orange ring and blue base must be three separable colours in the frame grab, on both the grey deck and open water. If the orange and blue blur to brown, raise the saturation or the collar width rather than the figure size.
4. Face test at 15 m: all 8 tiles are distinguishable from each other, and hands match the face in every one.
5. Sweep test: run `train01` and `elev01` from 0 to 1 on both mounts with the gunner attached. No intersection with the rail, deck, shield, pedestal or the other gunner. The muzzle clears the dropped rail at -20 degrees.
6. Main gun check: sweep the 57 mm through its full arc and confirm no mesh contact with either mount or gunner, and record the bearings where its bore line passes within 1 m of a helmet.
7. Pose check: each 0-1 control at 0, 0.5 and 1, with no limb passing through the vest or helmet. Floating pose seen from above shows more orange than any other colour.
8. Rule check: no unshaded primitives, no visible facets on the helmet, head, pedestal or barrel at 15 m, texel density within 2x across the atlas, and triangle counts within budget for every LOD.
9. Decal check: all 4 splats on a light grey bulkhead and on the dark non-skid deck, fresh and dried. They must read as dark red paint, with nothing recognisable inside the shape.
