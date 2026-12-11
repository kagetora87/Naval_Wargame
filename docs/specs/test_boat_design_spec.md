# Test boat ("800") design spec

Written from the three reference views only (`docs/reference/test_boat/ref1..3`, all starboard side).
Everything not visible from starboard is inferred; see section 9 for the full assumption list.

Frame: Blender = spec space, +Y bow, +X starboard, +Z up, Z 0 = waterline at rest.
Positions below are given as **s** = metres forward of the transom face and **x** = metres off
centreline (+ starboard), **z** = metres above the waterline. Put the model origin on the centreline,
at the waterline, at s = 4.0 (hull mid-length), so Y = s - 4.0.

## 1. Identification and overall size

An 8 m open rigid-hull boat with a fixed foam-filled (not inflatable) D-section collar, centre console,
tall aft frame and twin white outboards; all-orange workboat / rescue-boat finish with one black
rubbing band and the bow number "800".

| Item | Value | How estimated |
|---|---|---|
| Hull length (transom to bow tip) | 8.00 m | ref3: outboard total height (cowl top to skeg) taken as 1.85 m (250 hp class, 25 in leg) = 128 px, so 14.5 mm/px; hull = 557 px |
| Length overall, engines down | 8.75 m | engines and stern rail overhang the transom by 0.75 m |
| Beam over collar | 2.85 m | ref1 width-to-length ratio about 0.35; typical for the type |
| Deck well width (inside collar) | 1.95 m | beam minus two 0.45 m collars |
| Collar top above waterline (freeboard) | 0.70 m at transom, 0.78 m amidships, 1.05 m at bow | ref3 sheer line |
| Hull depth, keel to collar top, amidships | 1.20 m | ref3 |
| Draft at rest, hull | 0.45 m | not visible (boat shown out of water); placed so the chine aft sits at the waterline |
| Draft, skegs with engines down | 0.75 m | ref3 engine height |
| Deadrise | 22 deg at transom, 28 deg amidships, about 50 deg at the forefoot | ref2 shows a deep V with a fine entry |
| Deck (sole) height | z +0.25 | console and seat heights against the collar top |
| Top of aft frame | z +2.10 (1.85 m above deck) | ref3: 95 px above the collar top |
| Top of windscreen | z +1.57 (1.32 m above deck) | ref3 |
| Top of outboard cowlings | z +1.10 | ref3 |

Scale check: a standing driver (1.8 m) at the wheel has his head 0.25 m above the windscreen top and
level with the top of the aft frame. If the model does not look like that, the proportions are wrong.

## 2. Hull

- **Planform.** Parallel-sided from the transom to s 4.5 (full 2.85 m beam), then a smooth taper to a
  blunt, slightly squared bow about 0.55 m wide at s 8.0 (ref1). Not a pointed bow: the collar wraps
  round the nose as a rounded-square end.
- **Sheer.** Gentle continuous rise: collar top z 0.70 (s 0) -> 0.78 (s 4) -> 0.90 (s 6.5) -> 1.05
  (s 8.0). Most of the rise is in the forward third.
- **Bottom.** Deep-V planing hull, constant 22 deg deadrise over the aft third, twisting to about
  50 deg at the forefoot. Keel line straight and level from s 0 to s 4.5 at z -0.45, then curving up in
  one fair sweep to meet the stem at z +0.35 (s 7.9). Stem rakes forward about 35 deg from vertical
  (ref2, ref3).
- **Chine.** Hard chine with a 60 mm flat, turned down 5 deg. At z 0.00 at the transom, rising to
  z +0.45 at s 7.0 and fading into the stem. Half-breadth at the chine 1.10 m aft.
- **Spray strakes.** Two per side between keel and chine (ref2 and ref3 show two long light lines on the
  bottom): triangular section 50 mm wide, 30 mm deep. Inner one at 1/3 of the girth from the keel,
  running s 0 to s 5.5; outer at 2/3, running s 0 to s 6.5. Both taper to nothing at the forward end.
  Model the outer strake and chine as geometry (they catch light at close range); the inner strake may
  be normal map only on the far LOD.
- **Topside.** Between chine and collar a nearly vertical orange side panel, 0.20 m high aft growing to
  0.45 m at the bow, flaring outward about 10 deg forward of s 5.
- **Collar.** D-section, flat face inboard, 0.50 m high and 0.45 m wide, constant from transom to bow
  and continuous round the nose. Top is a smooth rounded orange surface (crew sit and step on it).
  Bottom of the collar is 0.20 m above the waterline at the transom. The collar ends square at the
  transom with a flat orange end cap carrying one small round fitting (ref1); it projects 0.10 m aft
  of the transom face.
- **Rubbing band.** A black/dark charcoal ribbed rubber band on the outer face of the collar: 0.20 m
  high, standing 25 mm proud, with a rounded bolster profile. Its top edge is 0.22 m below the collar
  top, and below it there is a 60 mm orange lip before the collar meets the hull side. It runs
  the full length and wraps the bow as a solid dark nose cap about 0.30 m high (ref2: the bow end is
  all dark). This band is the boat's main identifying line: it must follow the sheer exactly.
- **Transom.** Flat, raked aft 12 deg, full width between the collars (1.95 m), top edge at z +0.62
  with a 1.20 m wide engine cut-down to z +0.50 in the middle. Two bottom drain scuppers
  (60 mm, at x +-0.55, z +0.28) and a keel drain plug.
- **Above / below the waterline.** At rest everything below the chine aft is wet; the bow chine and
  both strakes forward of s 4 are dry. Same orange below the waterline (no antifouling colour is
  visible in the refs); see materials for the wet-zone treatment. No part other than the hull, outboard
  legs and props goes under z 0.

## 3. Deck items (aft to bow)

All orange unless stated. Deck sole at z +0.25, flat, with 1 deg camber.

| # | Item | s (m) | x (m) | Size and form |
|---|---|---|---|---|
| 1 | Stern rail (engine guard) | -0.75 to +0.35 | +-0.95 | One bent 50 mm tube: rises from the collar top each side at s 0.35, sweeps aft and up at 35 deg to z +1.20, then crosses over behind the cowlings as a 1.9 m bar at s -0.75. A second parallel bar 0.20 m below and inboard, joined by 4 short stand-offs (ref1 shows a double-bar guard). 100 mm base flanges on the collar. |
| 2 | Engine well / splash well | 0.0 to 0.45 | +-0.60 | Open tray behind the transom cut-down, floor at z +0.40, black hoses and cables to each engine (two 40 mm rigging tubes). |
| 3 | Aft lockers | 0.45 to 1.35 | +-0.975 full width | Raised step across the boat, top at z +0.62 (0.37 m above deck), with a 0.5 m wide walk-through notch on centreline (ref1 shows a lower centre). Two flush hatch lids 0.55 x 0.45 m with hinge lines and a recessed latch each. |
| 4 | Aft frame (roll bar / arch) | 0.55 to 1.30 | legs at +-0.72 | Four-leg goalpost of 60 mm tube. Each side is a ladder: two verticals 0.75 m apart fore-and-aft, joined by 4 rungs (40 mm tube) at 0.35 m spacing, feet on the aft locker top on 120 mm flanges. Top at z +2.10. The top is a flat plate, 1.50 m across x 0.80 m fore-aft x 30 mm thick with rounded corners and a tube edge (ref1 shows a solid panel, not open bars). Legs lean inboard 4 deg. One cross tube at mid-height on the aft face. Add an all-round white light on a 0.15 m stalk on the plate at x 0 and a short whip antenna at x -0.6 (assumed). |
| 5 | Tow post | 1.40 | 0 | Vertical 90 mm post, 0.75 m tall above deck, with a cross-pin 0.20 m wide near the top (visible between the frame legs in ref1). |
| 6 | Helm seat (leaning bench) | 2.20 to 2.70 | +-0.45 | Orange box base 0.90 wide x 0.50 long x 0.65 high (top z +0.90) with a toe recess at the front. Black cushion 80 mm thick with rounded edges on top; backrest pad 0.90 x 0.35 x 0.07 m on two tube stanchions at the aft edge, top at z +1.32, leaning aft 8 deg. Thin contrasting piping (ref1 shows a coloured edge strip: red to port end, green to starboard end; keep as texture). |
| 7 | Centre console | 3.05 to 3.80 | +-0.45 | 0.90 wide x 0.75 long, body top at z +1.22 (0.97 above deck). Aft face slopes 15 deg (top further forward), front face slopes 20 deg the other way, bevelled side edges: a faceted wedge-topped pedestal, not a box. Recessed foot kick at the aft base. Side grab tube 25 mm each side, vertical, 0.5 m long. |
| 8 | Dash and wheel | 3.10 | wheel at -0.18 | Dark grey dash panel on the aft slope, 0.80 x 0.30 m: two 110 mm round gauges, a 7 in chartplotter screen, a row of 6 rocker switches, compass bubble on top (all texture/normal except the compass). Black 3-spoke wheel 0.36 m diameter, 30 mm rim, hub at z +1.08, axis tilted 30 deg up from horizontal, offset to port. Twin-lever throttle box on the starboard side of the console top at x +0.30. |
| 9 | Windscreen | 3.25 to 3.60 | +-0.44 | Orange frame (40 mm section) trapezoid, 0.88 m wide at the base and 0.70 m at the top, 0.38 m high, raked aft 25 deg, top at z +1.57. Clear slightly smoked panel inside the frame. A grab rail formed by the top of the frame. |
| 10 | Forward console seat | 3.80 to 4.35 | +-0.40 | Lower box moulded onto the console front: 0.80 wide x 0.55 long, top z +0.72, bevelled top edges, hinged lid seam. No cushion visible; leave it orange non-skid. |
| 11 | Open deck well | 4.35 to 6.45 | +-0.975 | Clear flat deck. Collar inner face is a flat orange wall with a 30 mm grab line/handrail detail (normal map) 0.15 m below the top. |
| 12 | Deck drains | 0.50 and 6.30 | +-0.85 | Four 60 mm recessed drain cups in the sole corners; the aft pair feed the transom scuppers. |
| 13 | Bow locker / foredeck | 6.45 to 7.70 | tapering with the bow | Raised platform with its top at z +0.78 (0.53 above deck, 0.15-0.25 below the collar top), vertical aft face with a 20 mm radius. One trapezoid hatch lid 0.70 x 0.60 m with a hinge on the forward edge and a latch aft. |
| 14 | Bow post (samson post) | 7.55 | 0 | 100 mm round post rising 0.35 m above the collar top (top z +1.38), flat cap, 0.22 m cross-pin. Slightly paler orange/yellow in ref1; keep it the same orange, lightly worn. |
| 15 | Bow fairlead and eye | 7.95 | 0 | Small roller/fairlead notch on the nose of the collar; stainless U-bolt towing eye on the stem at z +0.45. |
| 16 | Cleats | 0.60, 4.0, 6.9 | +-1.20 (collar top) | Six 200 mm stainless horn cleats on small pads on the collar top, 3 per side (two are visible on the starboard side in ref1 at about s 0.6 and s 4). |
| 17 | Lifting eyes | 0.9 and 6.6 | +-0.80 | Four stainless D-rings on the deck/locker tops (assumed; standard for a davit-launched workboat). |
| 18 | Nav lights | 3.45 | +-0.45 | Red (port) / green (starboard) side lights on the windscreen frame feet (assumed). |

Leave a clear walkway 0.50 m wide each side of the console and seat (collar inner face at x +-0.975,
console side at +-0.45).

## 4. Twin outboards

- **Class.** 250 hp V6 four-stroke, 25 in leg. Each engine total height 1.85 m; cowling 0.80 m long x
  0.55 m wide x 0.62 m high.
- **Spacing and mount.** Centres at x +-0.36 (0.72 m apart; 0.17 m gap between cowlings). Clamp
  bracket on the transom cut-down at z +0.50; the engines sit parallel, toe-in 0.
- **Cowling.** White, smooth, one piece: rounded-rectangular in plan, top surface domed and falling
  toward the rear, a soft shoulder line round the sides at 60% height, a recessed air-intake slot
  across the upper rear face and a small moulded grab recess at the back. Seam line between top cowl
  and lower apron 0.10 m above the bracket. Not a rounded box: get the shoulder crease and the
  rear taper (top is 15% narrower at the rear than the front).
- **Markings.** Replace the maker's name with a generic dark grey sans-serif "250" plus a plain
  two-stripe graphic on each cowling side. No real brand name, logo or typeface.
- **Midsection / leg.** White-to-light-grey apron and leg, aerofoil section 0.14 m wide x 0.38 m
  chord, with the steering/swivel bracket in dark grey at the transom top.
- **Cavitation plate.** Flat horizontal plate 0.26 m wide x 0.42 m long at z -0.42 (25 mm above
  the keel line), with a smaller spray plate 0.12 m above it.
- **Gearcase and skeg.** Torpedo 0.11 m diameter x 0.45 m long, bullet nose, axis at z -0.56; skeg
  below it down to z -0.75, 0.18 m deep, swept.
- **Propeller.** 3 blades, 0.40 m diameter, stainless, on the rear of the torpedo at s -0.62.
  Counter-rotating pair: starboard turns clockwise seen from astern, port anticlockwise; mirror the
  blade twist, do not duplicate.
- Legs are light grey/silver where the refs show them out of the water.

## 5. Materials (real texture sets; albedo / normal / roughness, plus AO bake)

| Set | Albedo | Normal | Roughness |
|---|---|---|---|
| Orange gelcoat (hull, collar, mouldings) | Saturated safety orange, about sRGB (235, 110, 20); 5% lighter chalky fade on upward faces, faint darker scuff streaks near the waterline and at the collar top where crew step | Mould seams at collar-to-hull join, hatch outlines, soft 2 mm panel waviness, strake edges on far LOD | 0.30 clean gloss, 0.45 on sun-faded tops; 0.15 wet band from z -0.1 to +0.1 |
| Non-skid deck | Same orange, 8% darker and flatter | Fine diamond or grit pattern, 4 mm pitch, with smooth 30 mm borders round hatches and along the deck edge | 0.75 grit, 0.35 on the smooth borders |
| Rubbing band | Charcoal (38, 38, 40), slight grey chalking, scrape marks | 5 horizontal ribs along the whole band, joint lines every 2 m, bolt dimples | 0.80 |
| Outboard cowling | Warm white (238, 238, 232), generic dark grey graphics | Cowl seam, intake slot louvres, latch recess | 0.22 |
| Outboard leg and metal | Light grey paint; stainless prop | Casting part lines, anode block, bolt heads, water intake grille | Paint 0.40; stainless 0.25, metallic 1.0 |
| Tube frames | Orange paint over tube, chipped to grey metal at flanges and rung centres | Weld beads at joints, flange bolts | 0.40 |
| Cushions | Black marine vinyl, coloured piping | Stitch lines, slight pleat/sag, fine vinyl grain | 0.55 |
| Windscreen | Clear, 15% grey smoke tint, alpha about 0.25 | Flat; edge gasket line | 0.05; put it in its own small transparent material |
| Dash and fittings | Dark grey panel with gauges, screen (dark, faintly emissive), switches; stainless cleats | Gauge bezels, switch relief, screw heads | Panel 0.6; stainless 0.25 metallic |

- One 2K atlas for the hull, collar and deck, one 1K for outboards, one 1K for fittings is enough.
  BC7, baked AO in the ORM.
- **Markings.** "800" in black bold condensed block numerals, 0.22 m high, on the orange upper face
  of the collar above the black band, centred at s 6.85, on **both** sides, reading left to right on
  each side (do not mirror the UVs). Give the number its own decal quad or un-mirrored UV island.
- **Maker's badge.** The hull-side badge on the collar at s 0.5 to 1.3 (ref1, ref3) becomes a generic
  mark: a small dark grey chevron with the text "TEST CRAFT" in plain capitals, 0.07 m high, both
  sides, readable on both. Do not copy the original badge's shape, wording or lettering.
- **Bake, do not model:** band ribs, non-skid, hatch seams and hinges, latches, dash instruments,
  weld beads, bolt heads, cowl seams and louvres, cushion stitching, inner spray strakes (far LOD),
  collar grab-line detail, drain cup recesses (at RTS range), scuffs and water staining.

## 6. Moving parts and attach points

Controls are 0-1, origin on the real axis, named per `ships/ModelRig.cs` (limits go in the class
mount files, not in the model).

| Node | Parent | Pivot | Range |
|---|---|---|---|
| `Outboard_P`, `Outboard_S` (empties) | hull | on the swivel axis at the transom bracket: s -0.12, x -+0.36, z +0.55 | fixed |
| `Outboard_P_Train`, `Outboard_S_Train` | mount | steering, about the swivel tube (up axis, tilted with the 12 deg transom rake) | +-30 deg; 0.5 = straight. Both engines move together (tie bar) |
| `Outboard_P_Elev`, `Outboard_S_Elev` | `_Train` | trim/tilt, about the across axis through the top of the clamp bracket (z +0.62, s -0.05) | 0 = trimmed in (-4 deg), 0.2 = running trim (+6 deg), 1 = fully tilted up 70 deg, props clear of the water |
| `Prop_P_Rot`, `Prop_S_Rot` | `_Elev` | prop shaft axis | continuous; counter-rotating, rpm from settings |
| `Helm_Wheel` (optional) | console | wheel shaft axis | +-270 deg, slaved to steering |

Note for the builder: on a real outboard the tilt axis is fixed to the transom and the steering axis
tilts with it (Elev above Train). The table uses the rig's Train -> Elev order; within the running
trim range the difference cannot be seen. Only allow full tilt with steering centred, and run the
sweep check for: full tilt against the stern rail (the cowling top swings forward and up; it must
clear the rail bars and the engine well by at least 30 mm), and +-30 deg steering against the
neighbouring cowling (0.17 m gap; reduce to +-28 deg if they touch).

Attach points (empties, -Z or +Y forward as the rig expects):

| Empty | s, x, z | Use |
|---|---|---|
| `Crew_Driver` | 2.90, -0.18, +0.25 | Standing driver at the wheel, facing the bow |
| `Crew_Seat_1`, `Crew_Seat_2` | 2.45, +-0.25, +0.98 | Seated on the bench |
| `Crew_Bow` | 5.4, 0, +0.25 | Standing crewman / lookout on the open deck |
| `Socket_MG_Bow` | 6.2, 0, +0.25 | Light weapon pedestal on the open deck just aft of the bow locker; clear 180 deg forward arc over the bow (pedestal top about z +1.35, above the bow post). The best spot on this deck |
| `Socket_MG_Aft` | 1.40, 0, +1.00 | Alternative mount on the tow post, arcs abeam only (frame legs and console block forward and aft) |
| `Wake_Bow` | 6.3, 0, 0 | Bow wave / spray origin at speed (planing: the hull meets the water about here) |
| `Spray_Chine_P`, `Spray_Chine_S` | 4.2, -+1.10, +0.05 | Chine spray sheets, directed outboard and aft |
| `Wake_Transom` | 0, 0, 0 | Flat transom wake |
| `Wake_Prop_P`, `Wake_Prop_S` | -0.70, -+0.36, -0.50 | Prop wash / rooster tail |
| `Exhaust_P`, `Exhaust_S` | -0.55, -+0.36, +0.05 | Faint idle exhaust haze (through-hub exhaust; keep very light) |
| `Tow_Aft` | 1.40, 0, +0.95 | Tow line on the tow post |
| `Tow_Bow` | 7.95, 0, +0.45 | Bow eye |
| `Lift_FP`, `Lift_FS`, `Lift_AP`, `Lift_AS` | 6.6 / 0.9, +-0.80, deck | Four-point davit sling |
| `Light_Mast` | 0.95, 0, +2.25 | All-round light on the frame top |

## 7. LOD and triangle budget

- **Near model (to about 150 m):** 28,000 triangles target, 35,000 limit.
  Hull, collar and band 6,000; deck, lockers, console, seat 5,000; two outboards 7,000 (props 600
  each); aft frame and stern rail 3,500; fittings 4,500; spare 2,000.
  Round sections: collar 12 segments over the D curve, 60 mm tubes 10 sides, rungs 8 sides, smooth
  shaded with hard edges only where the real part has them.
- **Far LOD (`TestBoat_Far`, beyond about 150 m):** 2,000 triangles. One hull-plus-collar shell with
  the band as texture, deck with console/seat/lockers as simple faceted masses, the aft frame as 4
  legs plus the top plate (6-sided tubes, rungs dropped, slightly thickened so it does not alias
  away), outboards as two shaped white blocks with legs, no props. Same atlas.
- **Mark fine (`Fine_*`: hidden at range, no sun shadow, out of reflections):** cleats, lifting eyes,
  drain cups, wheel, throttle box, compass, gauges, grab tubes, ladder rungs, stern-rail stand-offs
  and lower bar, bow fairlead and eye, nav lights and antenna, hoses in the engine well, hatch
  latches, cavitation and spray plates, propellers (replace with a blurred disc when spinning),
  tow-post and bow-post cross-pins, windscreen glass.
- Not fine, always visible: hull, collar, black band, "800", console, windscreen frame, seat, aft
  frame legs and top plate, stern rail top bar, both outboards.
- One shadow-casting mesh for the near model; the far LOD casts no detail shadows.

## 8. Reviewer checks

Compare same-angle renders to each reference (ref3 for the profile first, orthographic).

1. **Profile silhouette (ref3):** long low orange hull, rising sheer, raked stem; three things stand
   above the collar in this order from aft: white outboards under an arched rail, a tall narrow
   ladder-like frame, a lower console with a raked windscreen. Frame top about twice as high above
   the collar as the windscreen top (1.40 m against 0.87 m).
2. **Proportions:** length to beam 2.8; hull depth 15% of length; frame at 7-16% of length from the
   transom, seat back at 31%, console at 38-48%, bow locker from 81%.
3. **Black band:** unbroken, constant width, parallel to the sheer, wrapping a dark nose; orange above
   and a thin orange lip below. It must read at 600 m as a dark line splitting the hull side.
4. **Collar:** a fat rounded D tube, clearly proud of the hull side, not a flat gunwale. Bow is
   blunt in plan.
5. **Outboards:** two, white, clearly separate, shaped cowlings with shoulders; cowling tops below
   the stern rail bar and well above the collar; legs and props below the keel line aft.
6. **Aft frame:** four legs with side rungs and a solid top plate (ref1), feet on the raised aft
   lockers; not a single hoop.
7. **Deck layout (ref1):** bow post, raised bow locker with hatch, long clear deck, box seat on the
   console front, console with wheel to port and windscreen, black-cushioned bench with backrest, tow
   post between the frame legs.
8. **Bottom (ref2):** deep V, chine and two strakes, no flat bottom; nothing but hull, legs and props
   below the waterline; chine at the waterline aft at rest.
9. **Markings:** "800" both sides, reading correctly, on the orange above the band near the bow; no
   real brand names anywhere; generic badge aft.
10. **Colour at RTS range:** one strong orange, black band, two white engine dots at the stern. If the
    boat reads as red or yellow in game lighting, fix the albedo.
11. **No primitives:** console is faceted with sloped faces, cowlings have their shoulder crease and
    rear taper, lockers have radiused edges, tubes have bends rather than mitred corners.

## 9. Assumptions (not visible in the references)

1. Port side mirrors starboard for hull, collar, band, cleats, lockers, frame, rail and markings.
2. Wheel and driver offset to port, throttles to starboard: read from ref1 (wheel on the far half of
   the console); low confidence, could be on centreline.
3. Bow shape in plan (blunt, 0.55 m wide) and the dark nose cap come from ref1/ref2 only; the front
   view is not shown.
4. Beam 2.85 m, deck width and all x positions are estimated from one perspective view (ref1).
5. Draft, waterline position and static trim: the boat is shown out of the water in all views. Level
   trim assumed; in reality the stern would sit 1-2 deg down with engines and crew.
6. Deadrise angles, keel line, forefoot and the number and run of the strakes are read from ref2/ref3
   shading; the transom below the collar and the bottom aft are not seen directly.
7. Bottom colour is the same orange (no antifouling paint visible).
8. Transom layout: cut-down, splash well, scuppers, rigging hoses are standard practice, not seen.
9. Outboard class (250 hp, 25 in leg) from the type and the scale estimate; counter-rotating props
   assumed. Outboard port sides mirror the starboard sides.
10. The aft frame top is taken as a solid plate (ref1); ref2/ref3 see it edge-on. Its light, antenna
    and the cross tube are added.
11. Aft locker walk-through notch, hatch lids, deck drains, lifting eyes, nav lights, bow fairlead and
    bow eye, grab tubes, compass and dash contents are plausible fittings, not confirmed.
12. The number is modelled as "800" per the owner's instruction (in ref3 the middle digit could be
    read as 9).
13. Cushion piping colours (red/green) are a reading of a few pixels in ref1; plain black is equally
    acceptable.
14. Weapon mount and crew positions are game additions; the references show no weapon or crew.
