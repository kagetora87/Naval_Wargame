# Modular Weapon Mounts Design Spec: RAM (Mk 49), ESSM (Mk 29), Mk 38 Mod 2

Scope: three swappable mount modules, built to match the photos in `docs/reference/mounts/`. The photos are the authority on form; numbers below are tagged **[P]** published or **[E]** estimated from the photos (scaled off known missile, cell and gun sizes). Where a photo and a number disagree, the photo wins and the number is corrected.

## 0. Shared rules

**Frame.** Root `MOUNT` at the centre of the base ring on the deck plane. +Y forward (stowed heading), +X starboard, +Z up, metres. Part positions below are in this frame with train 0 and elevation 0 (level).

**Rig.** `MOUNT` (fixed foundation) -> `MOUNT_Train` (origin on Z axis through base centre) -> `MOUNT_Elev` (origin on the trunnion X axis) -> `MOUNT_Muzzle_NN` empties (+Y out of the mouth). Root names: `RAM`, `ESSM`, `Mk38`. Every control is 0-1 mapped onto the limits given per mount; limits go in the settings files.

**Module boundary.** The module ends at the underside of its own foundation ring (Z = 0). Ships supply the deck, plinth or sponson. No ship-specific cabling or deck; cables stop at a gland on the foundation.

**Materials (one 2048 atlas set per mount: albedo, normal, ORM; BC7).**

| Material | Look |
|---|---|
| Haze grey paint | Semi-gloss grey sampled from the photos (about sRGB 150/156/160, slightly blue in shade), roughness 0.5-0.6. Subtle brush and roller texture, faint panel-to-panel tone shifts, chalking on top faces. |
| Weathering | Light rust weeps below bolts, hinges and drain points; salt streaks down vertical faces; chipped edges showing primer on handles and latches; soot only where stated. Restrained: a maintained warship, not a wreck. |
| Bare/dark metal | Gun barrel and brake (dark parkerised, roughness 0.45), wire rope, hydraulic rods (polished). |
| Rubber | Matt black gaskets, boots and cable jackets, roughness 0.85. |
| Sensor glass | Dark coated glass with faint green/magenta reflection, roughness 0.08. |
| Placards | Yellow CAUTION / red-white WARNING labels and white instruction plates, legible shapes with unreadable micro-text; must not mirror (unique UVs both sides). |

**In normal/roughness maps, not triangles:** bolt and rivet heads under 25 mm, panel seams, weld beads, door gaskets, label edges, hinge knuckles under 20 mm, brush marks. **In geometry:** anything that changes the silhouette or casts a readable shadow at 30 m (ribs, handles, latches, struts, door frames, padeyes).

**Curves.** Round forms at least 32 segments near LOD (48 for base rings and the ESSM drum), smooth shaded with hard edges only at real corners. Chamfers and fillets are bevels with weighted normals, never a single hard 90 degree edge on a cast or pressed part.

**LODs.** Near LOD as budgeted. Far LOD (`*_Far`, beyond about 1,400 m) is one merged mesh per rig node that keeps train and elevation. Parts named `Fine_*` are hidden beyond 450 m and cast no shadow. Baked AO in the ORM.

**Checks before hand-off.** Sweep train 0-1 and elevation 0-1 together and confirm no new intersections; measure the swing radius; render the same angles as each reference.

---

## 1. RAM launcher (Mk 49 GMLS, 21 cells)

Refs: `ram/ref1_ram_launcher.jpg` (form and detail authority), `ram/ref2_ram_launcher.jpg` (rear, paint, base at sea).

**Real data.** 21 cells for the 127 mm, 2.79 m RIM-116 [P]. Train 360 degrees continuous, elevation -25 to +80 degrees [P]. Above-deck weight about 5.8 t [P].

**Overall [E].** 2.50 m footprint diameter, 2.20 m wide over the uprights, 3.05 m long box, 2.65 m high at level. **Swing radius 1.80 m** (front face corner at level). Budget 1.93 m: inside, with 0.13 m spare.

| Part | Node | Form | Size and position |
|---|---|---|---|
| Foundation ring | `RAM` | Fixed stepped ring with outer lip and a shallow groove, as at the bottom of ref1 | dia 2.50, Z 0 to 0.12; 24 bolts on a 2.36 circle |
| Turntable | Train | Low domed disc with a raised hub and a small bolted cover plate on the port-forward quarter | dia 2.30, Z 0.12 to 0.30 |
| Yoke uprights (2) | Train | Tapered box columns, wider at the foot, top face sloped; splayed foot with two triangular gussets front and rear. Outer face carries three bolted access doors stacked (each with a D-handle and a bolt border) plus a plain bolted panel; front face carries padeyes (lifting lugs), a grab handle and a yellow CAUTION placard near the foot | each 0.38 thick (X 0.72 to 1.10), 0.80 deep at foot tapering to 0.55 at top, Z 0.30 to 2.25, centred on Y = 0 |
| Carriage saddle | Train | Dark sloped wedge block joining the uprights under the box (seen in shadow in both refs) | between the uprights, top no higher than Z 0.45 inside the box sweep |
| Trunnions | Elev axis | Stub shafts with circular bolted caps on the upright outer faces | axis X through (0, 0, **1.95**) |
| Cell box | Elev | Long box of chamfered octagon-like section: flat top, wide 45 degree chamfers on the upper corners, vertical sides, rounded lower corners. Rear end slightly bulged | 1.06 wide, 1.40 high, Y -1.37 to +1.63 (pivot 0.13 aft of mid-length) |
| Front face plate | Elev | Flat plate proud of the box with rounded outline that follows the cell pattern (narrower top, full-width rounded bottom), bolt border, two hinge lugs on the port edge and two latches on the starboard edge | 1.10 x 1.44, 0.05 thick, front at Y +1.68 |
| Cell mouths (21) | Elev | Round ports with a raised pale blue-grey rim; frangible disc inside each | dia 0.19; pattern below |
| Side rib grids (2) | Elev | Open egg-crate of stiffening ribs let into each box side around the trunnion: 4 columns x 6 rows of pockets, with one long diagonal brace bar across it and a vertical cylinder (stow lock) at its front edge | 0.85 long (Y -0.75 to +0.10), 1.05 high, pockets 0.10 deep |
| Under-tray | Elev | Shallow equipment tray slung under the front half of the box, with a stepped front lip, drain pipes and cable loops | 0.90 wide, 0.26 deep, Y -0.30 to +1.25 |
| Rear face | Elev | Flat plate with 21 blow-out discs in the mirrored pattern | at Y -1.37 |

**Cell pattern** (in the Elev frame, origin on the trunnion axis; pitch 0.235 across, 0.204 between rows; rows from the top hold 3, 4, 3, 4, 3, 4 cells):
- Row Z: +0.51, +0.306, +0.102, -0.102, -0.306, -0.51.
- 3-cell rows: X = -0.235, 0, +0.235. 4-cell rows: X = -0.3525, -0.1175, +0.1175, +0.3525.
- `RAM_Muzzle_01..21` at Y = +1.68, numbered left to right, top to bottom.

**Mechanism.** At +80 degrees the lower rear corner of the box comes down to Z 0.48; at -25 degrees the lower front corner comes to Z 0.62 at radius 1.20. Both clear the turntable (top at 0.30). Keep the saddle and any cable loops under Z 0.45 between the uprights. Gap between box side and upright inner face: 0.19 each side, bridged only by the trunnion shaft.

**Covers.** Recommended: 21 front discs and 21 rear discs as separate objects (`RAM_Cover_F_NN`, `RAM_Cover_R_NN`), hidden when that cell has fired, showing a dark tube with a scorched rim behind. Ref2 shows exactly this state on the rear face, so it is part of the look.

**Materials.** Haze grey overall. Front discs are pale translucent-looking blue-white (ref1), matt, with a small pull tab; rims a lighter grey-blue. Fired cells get soot around the mouth. Non-skid: none. Placards: yellow CAUTION on the port upright foot, red/white warning on the starboard upright. Black cables and connectors on the rear face (ref2) are `Fine_`. Normal map: door gaskets, bolt borders, panel seams on the box sides, weld beads at the upright feet.

**Optional LHA foundation.** Ref2 shows the mount on a spoked foundation frame with wire-rope shock isolators (eight coils around the ring). Build it as a separate `RAM_Isolators` group (footprint 3.0 m, static, inside the 1.93 m budget) that a ship can switch on.

**Budget.** Near 12,000 triangles (rib grids 2,400, face plate and mouths 2,000, uprights and doors 3,000, box 1,200, base 1,600, rest 1,800). Far 600. Fine parts: handles, padeyes, latches, hinge lugs, cables, drain pipes, placards if decals, isolator coils, the stow-lock cylinder.

**Critic checks.**
1. Front face shows 21 ports in rows of 3-4-3-4-3-4 on a rounded plate that is narrower at the top.
2. Box section is chamfered, not a plain rectangle; the top corners are clearly cut off (ref2).
3. Open rib grid with the diagonal brace is visible on the box side between the uprights.
4. Uprights taper, have splayed gusseted feet and three stacked access doors with D-handles.
5. Box sits high: clear daylight under the box above the turntable.

---

## 2. ESSM launcher (Mk 29 GMLS, 8 cells)

Ref: `essm/ref1_essm_launcher.png` (only reference; authority for all forms).

**Real data.** 8 cells in two 2 x 2 boxes for the 3.66 m Sea Sparrow / ESSM [P]. Train 360 degrees, elevation -5 to +85 degrees [P]. About 6.4 t loaded [P].

**Overall [E].** 3.86 m wide, 4.00 m long boxes, 2.85 m high at level, base flange 1.90 m. **Swing radius 2.92 m** (front outer corner at level, including latch dogs). Budget 3.01 m: inside, with only 0.09 m spare. Do not add anything that sticks out beyond the front outer corners.

| Part | Node | Form | Size and position |
|---|---|---|---|
| Base flange | `ESSM` | Thick round flange with a ring of large hex bolts and a raised inner step | dia 1.90, Z 0 to 0.08; 24 bolts on a 1.72 circle |
| Pedestal | Train | Waisted stand: flared foot, narrower neck, widening again into the carriage that cups the drum | dia 1.20 at foot, 0.85 at neck, Z 0.08 to 1.55; never wider than 1.10 above Z 0.15 |
| Central drum | Elev | Horizontal cylinder on the trunnion axis between the boxes, with a domed/bulged centre band and end flanges | dia 1.10, X -0.58 to +0.58, axis through (0, 0, **2.10**) |
| Cell boxes (2) | Elev | Rectangular riveted boxes, each holding 2 x 2 cells; visible rivet lines along the sides, small access panels and tie-down brackets on the outer side | each 1.35 wide x 1.36 high x 4.00 long; X 0.58 to 1.93 (and mirrored), Y -1.85 to +2.15, centred on the trunnion in Z |
| Front frame (per box) | Elev | Proud door frame dividing the face into four, with a hinge on the top or outer edge of each door and T-handle latch dogs on the outer edges | frame bars 0.06 wide, 0.05 proud |
| Frangible covers (8 front) | Elev | Square covers pressed into a shallow four-sided pyramid (the diagonal creases read as an X) | 0.60 square, apex 0.07 proud |
| Top rails (per box) | Elev | Two long hat-section stiffeners running fore and aft, a cross bar near the front, and four small raised pads | rails 0.10 wide, 0.06 high, at 0.30 either side of the box centreline |
| Front strut frame | Elev | Tubes between the inner front corners of the boxes: one across the top, one across the bottom, one diagonal from port-top to starboard-bottom; clevis ends pinned to corner brackets | tube dia 0.08, at Y +2.05 |
| Rear brace and cylinders | Elev | Curved tube hoop behind the drum and two short cylinders from the drum top to the box inner top edges | tube dia 0.07; cylinders dia 0.12, 0.6 long |
| Rear covers (8) | Elev | Flat square blow-out panels in a plain frame | 0.60 square, at Y -1.85 |

**Cells** (Elev frame): X = +/-0.925 and +/-1.585; Z = +0.33 and -0.33. `ESSM_Muzzle_01..08` at Y = +2.15, port box first, top row first.

**Mechanism.** At +85 degrees the lower rear edge of each box comes down to Z 0.20, at radius 0.8 to 2.0 from the train axis. The flange (top at Z 0.08) clears it; the ship's deck must be flat and clear to radius 2.0 m at the module's base level, or the launcher must sit on a plinth. Pedestal neck must stay inside X = +/-0.55 above the flange. At -5 degrees nothing comes close.

**Covers.** Recommended: separate `ESSM_Cover_F_NN` and `ESSM_Cover_R_NN` (16 objects). A fired cell shows a dark recess 0.5 m deep with guide rails and a scorched frame. Eight large pyramids are the launcher's face, so a missing one reads even at 300 m.

**Materials.** Haze grey overall, slightly glossier on the pyramid covers (smooth composite, roughness 0.4) than on the riveted boxes (0.6). Rust weeps under the latch dogs and strut clevises; chalky streaks down the box sides; exhaust soot on the rear frames. Polished rod on the two cylinders, black rubber boots at their ends. One red/white warning placard on each box outer side. Normal map: the rivet rows (dense double lines along every box edge and at three stations along the sides), panel seams, hex bolt heads on the flange if under budget pressure (prefer geometry for the 24 flange bolts).

**Budget.** Near 10,000 triangles (covers and frames 3,000, boxes and rails 2,000, drum and pedestal 2,200, struts and cylinders 1,400, flange and bolts 900, rest 500). Far 500. Fine parts: latch dogs, hinges, clevis pins, flange bolts, top pads, access panel handles, side brackets, placards.

**Critic checks.**
1. Two separate four-cell boxes with a clear gap between them, joined by a fat horizontal drum.
2. Each cover is a shallow pyramid with a visible X of creases, not a flat square.
3. Diagonal strut and two horizontal tubes cross the gap at the front.
4. Narrow waisted pedestal on a round bolted flange; the boxes overhang it widely.
5. Twin fore-and-aft rails on top of each box and rivet lines along the sides.

---

## 3. Mk 38 Mod 2 25 mm gun (Typhoon mount, M242, Toplite sensor)

Refs: `mk38/ref1_mk38_mod2.jpg` (real mount, port side, authority for detail and paint), `mk38/ref2_mk38.jpg` (starboard side, whole silhouette and pedestal).

**Real data.** M242 Bushmaster, 25 mm; gun 2.67 m long, barrel 2.18 m [P]. Elevation -20 to +40 degrees [P]. Train about +/-165 degrees with ship-specific cut-outs [P]. Mount about 1.0 t [P].

**Overall [E].** Base flange 1.15 m, platter 1.20 m, 2.10 m high to the top of the sensor, muzzle 2.20 m ahead of the train axis. **Swing radius 2.20 m** (muzzle at level). No budget was given for this mount; ships must keep 2.3 m clear.

| Part | Node | Form | Size and position |
|---|---|---|---|
| Base flange and fins | `Mk38` | Round flange with 12 small triangular gusset fins up the drum (ref2) | dia 1.15, Z 0 to 0.04; fins 0.12 high |
| Pedestal drum | `Mk38` | Fixed cylinder with a horizontal band, a latch/junction box with two round connectors on the front-port side, and a rectangular box on the starboard side (ref1) | dia 0.92, Z 0.04 to 0.60 |
| Platter | Train | Thick turntable disc overhanging the drum, bolt clusters on top, small sensor box on a bracket at its aft-port edge | dia 1.20, Z 0.60 to 0.70 |
| Cradle housing | Train | Faceted welded-plate housing: two cheek plates rising to the trunnions, each with an angled chamfer panel facing forward-outboard, open V notch at the front for the gun, sloped rear. Port cheek carries two white instruction plates and a hinged box lid with a third plate; lower front has a dark rectangular ejection slot in a raised frame | 0.80 wide, 0.95 long (Y -0.50 to +0.45), Z 0.70 to 1.45; slot 0.36 wide between cheeks |
| Trunnion caps (2) | Elev axis | Round bolted caps with a raised centre boss, on a larger circular flange | cap dia 0.22, flange 0.30; axis through (0, +0.10, **1.30**) |
| Gun cradle and cover | Elev | Long flat-topped box cover over the receiver with a sloped front, running back past the trunnion; feed chute and flex cable at the rear | 0.30 wide, 0.28 high, Y -0.50 to +0.75 |
| Barrel shroud | Elev | Tapered round sleeve at the barrel root | dia 0.20 tapering to 0.12, Y +0.55 to +1.00 |
| Barrel | Elev | Slender dark fluted barrel with a slotted multi-port muzzle brake | dia 0.045 to 0.06; brake dia 0.07, 0.18 long; muzzle at Y **+2.20** |
| Case ejection tube | Elev | Short open tube above and to port of the barrel, slightly flared mouth | dia 0.09, Y +0.60 to +1.10 |
| Top fittings | Elev | Backup sight bracket, a small tube (boresight) and brackets on the cover top (ref1) | within 0.20 above the cover |
| Sensor mast and Toplite | Train | Offset pedestal arm at aft-starboard, a short drum collar, then the EO head: a rounded-top turret with flat side cheeks and a flat face holding one large and two small round windows | arm top Z 1.55; collar dia 0.34; head 0.36 wide, 0.50 high, centre at (+0.30, -0.45, 1.85) |
| Catch basket | Train | Perforated-plate basket (diamond holes) with two yellow straps, hung low at the front (ref1 only) | 0.75 wide, 0.30 high, 0.45 deep, centre at (0, +0.80, 0.25) |

`Mk38_Muzzle_01` at (0, +2.20, 1.30) at level, on the bore axis.

**Mechanism.** Gun cradle pivots between the cheeks with 0.03 clearance each side. Behind the trunnion the cradle is 0.60 long, so the slot floor must be at least 0.50 below the axis (at Z 0.80 or lower) to reach +40 degrees. The front V notch must be open down to Z 1.05 at Y +0.45 so the shroud clears at -20 degrees. The Toplite sits above and behind the gun and stays clear at all elevations. The basket clears the fixed drum by 0.10 at any train angle. Recommended extra controls: `Mk38_EO_Train` and `Mk38_EO_Elev` on the sensor head (origin on the collar axis and the head's cross axis), so it can look off the gun line; if not wanted, leave it fixed looking forward.

**Covers.** None. A removable canvas barrel/gun cover is not in the refs and is not recommended.

**Materials.** Haze grey on the mount, visibly more worn than the launchers (ref1): scuffed edges, pink-red primer rubbing through on the cheeks, rust at the platter bolts. The Toplite head is a darker, bluer grey with a yellow caution label. Barrel and brake dark parkerised steel with heat discolouration and soot at the brake. Dark sensor glass in the three windows. White instruction plates with red and black text blocks. Black rubber cable from the cradle rear to the housing. Basket is galvanised grey with yellow webbing. Normal map: weld beads along the plate joints, plate edges on the instruction panels, bolt heads on the platter, flutes on the barrel if under budget pressure.

**Budget.** Near 9,000 triangles (housing and cheeks 2,200, gun, shroud and barrel 1,800, Toplite and arm 1,500, pedestal and platter 1,500, basket 800 using an alpha-cut perforation texture, rest 1,200). Far 400. Fine parts: top fittings, cable, junction boxes, gusset fins, bolts, basket straps, instruction plates if decals, trunnion cap bolts.

**Critic checks.**
1. Long thin dark barrel with a slotted brake, fat tapered shroud at its root, and the short ejection tube beside it.
2. Round bolted trunnion cap on each faceted cheek plate; housing is angular plate, not a rounded turret.
3. Toplite head on its offset arm stands above and behind the gun, on the starboard side.
4. Cylindrical pedestal under an overhanging round platter.
5. White instruction plates on the port cheek and the dark ejection slot low at the front (ref1).

---

## 4. Attach notes

| Mount | Footprint dia | Bolt ring | Clear radius the ship must keep | Min. flat deck |
|---|---|---|---|---|
| RAM | 2.50 (3.00 with isolators) | 24 on 2.36 | 1.80 (budget 1.93) | dia 2.6 |
| ESSM | 1.90 | 24 on 1.72 | 2.92 (budget 3.01) | dia 2.0, plus clear deck to radius 2.0 at base level for high elevation |
| Mk 38 | 1.15 | 12 on 1.05 | 2.20 | dia 1.2 |

- Each module exports as its own scene with the root at the base centre; a ship places it with one transform and sets train limits (cut-out arcs) and the stowed heading in its settings file.
- Stowed pose is train 0, elevation 0 for all three. Ships that stow a mount facing aft rotate the root, not the train node.
- Open points for the owner: [E] sizes are scaled from photos and should be confirmed against one in-game same-angle comparison per mount; the RAM isolator foundation and the Mk 38 catch basket appear in only one photo each and are built as switchable parts.
