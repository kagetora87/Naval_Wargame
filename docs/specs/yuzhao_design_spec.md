# Type 071 Yuzhao LPD: 3D model design spec

Target: game-ready PLAN Type 071 amphibious transport dock for the Godot 4 naval RTS (camera 100-600 m, sometimes close). Working hangar, flight deck, opening stern gate with a modelled well deck. Weapons are sockets only; sensors and masts are modelled. No bridge interior.

**References:** `docs/reference/yuzhao/ref1..ref12` = renders of a hull-989 model (oblique views); `ref13` (plan, bow left) and `ref14` (port broadside, bow left) = renders of a second, more detailed model numbered 808.

**Tags:** [P] published (Wikipedia "Type 071 amphibious transport dock" and "Type 726 LCAC", naval-technology.com, seaforces.org; read 2026-12). [M] measured in ref13/ref14, scaled to LOA 210 m. [E] estimated. Heights [M] come from ref14 after removing its camera elevation (about 7.7 degrees: the far deck edge sits 3.4 m higher in the picture than the near edge).

**Measurement warning.** ref13 and ref14 are not true orthographic views. ref13 is tilted about 11 degrees to starboard; ref14 looks slightly down and far-side objects sit about 0.2 m further forward per metre of X. After correcting what I could, the two still disagree by up to 3-4 m in Y for things between Y = -55 and +35 (ref13 puts them further aft). Y values below are the mean of both views unless noted: treat superstructure Y as +/-2 m, X and Z as +/-0.4 m. Fix the base forms by rendering the same two angles with a perspective camera (about 250 m away) before adding fittings.

## 1. Coordinates and principal dimensions

1 unit = 1 m. +Y bow, +X starboard, +Z up, Z = 0 design waterline, Y = 0 at half LOA. Ship spans Y = -105 (flight deck aft edge) to +105 (stem head). Headings: degrees clockwise seen from above, 0 = bow, 90 = starboard.

| Item | Value | Tag |
|---|---|---|
| Length overall | 210.0 m | [P] |
| Beam, maximum (at the knuckle) | 28.0 m | [P]; knuckle position [M] |
| Beam at waterline | 26.4 m | [E] |
| Beam at flight deck edge | 26.9 m | [M] 25.8-26.5, [E] from side plane |
| Draught | 7.0 m | [P] (ref14 gives 7.1-7.4) |
| Main deck (forecastle and flight deck, one continuous level) | Z = 10.2 | [M] |
| Superstructure top deck | Z = 17.6 | [M] |
| Funnel tops | Z = 22.5 | [M] |
| Forward mast platform / topmast head / spike tip | Z = 32.5 / 36.6 / 38.7 | [M] |
| Waterline length | 195.4 m (Y -100.3 to +95.1) | [M] |
| Displacement, speed (not modelled) | 25,000 t full load, 25 kn | [P] |

## 2. Hull

Side shape: flared from the waterline out to a hard knuckle, then a flat plane leaning inboard 6.3 degrees that carries up flush through the superstructure to the top deck: `wall_x(z) = hb_knuckle - 0.111 * (z - z_knuckle)`. In ref14 the knuckle reads as the step from darker lower grey to lighter upper grey.

### 2.1 Station table (half-breadths, m)

| Stn | Y | HB at WL | Knuckle Z | HB at knuckle | HB at main deck | Deck Z | Bottom Z (CL) | Note |
|---|---|---|---|---|---|---|---|---|
| 0 | -105.0 | - | - | - | 12.75 | 10.2 | - | transom top edge |
| 1 | -103.0 | - | 5.2 | 13.30 | 12.75 | 10.2 | - | transom at knuckle |
| 2 | -100.3 | 12.7 | 5.2 | 13.35 | 12.80 | 10.2 | -1.4 | transom foot, immersed 1.4 m |
| 3 | -95 | 12.9 | 5.2 | 13.50 | 12.95 | 10.2 | -1.7 | rudders |
| 4 | -85 | 13.0 | 5.2 | 13.70 | 13.15 | 10.2 | -2.2 | propellers |
| 5 | -75 | 13.1 | 5.2 | 13.85 | 13.30 | 10.2 | -3.0 | |
| 6 | -65 | 13.2 | 5.2 | 13.95 | 13.40 | 10.2 | -4.2 | shafts leave hull |
| 7 | -55 | 13.2 | 5.2 | 14.00 | 13.45 | 10.2 | -5.6 | |
| 8 | -45 | 13.2 | 5.2 | 14.00 | 13.45 | 10.2 | -6.7 | flat bottom ends |
| 9 | -35 | 13.2 | 5.2 | 14.00 | 13.45 | 10.2 | -7.0 | hangar face above |
| 10 | -20 | 13.2 | 5.2 | 14.00 | 13.45 | 10.2 | -7.0 | parallel midbody |
| 11 | 0 | 13.2 | 5.2 | 14.00 | 13.45 | 10.2 | -7.0 | maximum section |
| 12 | 20 | 13.2 | 5.2 | 14.00 | 13.45 | 10.2 | -7.0 | |
| 13 | 35 | 13.15 | 5.2 | 14.00 | 13.45 | 10.2 | -7.0 | |
| 14 | 45 | 12.9 | 5.4 | 13.90 | 13.35 | 10.2 | -7.0 | |
| 15 | 55 | 12.2 | 5.9 | 13.60 | 13.10 | 10.2 | -7.0 | superstructure front |
| 16 | 65 | 10.6 | 6.6 | 13.00 | 12.70 | 10.2 | -7.0 | gun |
| 17 | 75 | 8.2 | 7.4 | 12.10 | 11.95 | 10.25 | -7.0 | bulwark starts at Y = 77 |
| 18 | 82 | 6.1 | 8.1 | 11.10 | 11.00 | 10.3 | -7.0 | |
| 19 | 88 | 4.0 | 8.7 | 9.90 | 9.85 | 10.35 | -7.0 | bulb fairs in |
| 20 | 92 | 2.3 | 9.2 | 8.90 | 8.85 | 10.4 | -6.8 | forefoot |
| 21 | 95.1 | 0.0 | 9.6 | 7.90 | 7.90 | 10.45 | - | stem at waterline |
| 22 | 100 | - | 10.2 | 5.75 | 5.75 | 10.5 | - | knuckle merges into deck edge |
| 23 | 103 | - | - | - | 3.10 | 10.55 | - | |
| 24 | 105 | - | - | - | 0.6 | 10.6 | - | stem head, 0.6 m nose radius |

Deck-edge half-breadths forward (stations 15-24) are [M] from ref13; waterline values forward are [E] (fine entrance, strong flare); everything aft of station 14 at the knuckle is [M] within 0.3 m. Loft with at least 28 points per half-section and spline between stations. Bilge radius 2.2 m amidships; flat bottom half-width 11 m.

### 2.2 Shape notes

- **Stem:** raked and slightly concave. Profile (Z, Y): 0, 95.1 / 2, 95.6 / 4, 96.7 / 6, 98.2 / 8, 100.2 / 10, 102.7 / 11.9, 105.0. Mean rake 40 degrees from vertical. [M]
- **Bulbous bow:** round-nosed cylinder 4.6 m in diameter, axis Z = -3.4, tip at Y = +97.1 (2 m ahead of the waterline stem, well behind the stem head), top just under the surface (Z = -0.9), fairing into the hull by Y = 84. [M]
- **Flare and knuckle forward:** the knuckle rises from Z 5.2 at Y = 40 to the deck edge at Y = 100. Below it the bow flares hard; above it the plating is near vertical (no tumblehome forward of Y = 80).
- **Bulwark:** solid, on the forecastle only, Y = 77 to the stem, top Z = 11.6 rising to 11.9 at the stem head, with inboard stay brackets every 1.5 m and mooring ports cut through it (three per side). Aft of Y = 77 the deck edge has rails.
- **Transom:** flat, raked 22 degrees (top further aft), full width, with 1.5 m vertical chamfer facets at both corners (ref1, ref5). The well deck gate fills most of it (section 5).
- **Stern underbody:** wide flat buttock run rising from Z -7.0 at Y = -40 to -1.4 at the transom foot.
- **Skeg:** shallow centreline deadwood, 0.8 m wide, from Y = -40 fading out at Y = -72. [E]
- **Shafts, propellers, rudders:** two shafts at X = +/-7.0, leaving the hull at Y = -60, Z = -4.0, 0.6 m diameter, each held by one V-bracket at Y = -83. Five-blade controllable-pitch propellers, 4.6 m diameter, hub at Y = -86, Z = -4.6, bronze. Twin spade rudders at X = +/-7.0, stock at Y = -90, chord 5.5 m at the top and 4.0 m at the bottom, from the hull down to Z = -6.6. **Disagreement:** ref14 shows long faired shaft tubes from Y = -55; ref1/ref5/ref6 show open shafts on brackets. I followed the open shafts (the normal arrangement, and the view that shows the stern best).
- **Bilge keels:** Y = -28 to +14, 0.9 m deep, at the turn of the bilge, 45 degrees down and out. [M]
- **Antifouling red:** up to Z = +0.5, straight line, no black boot-top stripe (neither model shows one). ref14 has a rusty, speckled transition band 0.5 m wide; keep it in the texture.

## 3. Superstructure

One long slab, flush with the hull side plane from Y = +55 to -34.5, with concave swept "fairing" walls at both ends. All blocks are lofted faceted forms; no boxes.

| Block | Y range | X half-width | Z bottom / top | Form |
|---|---|---|---|---|
| Gun house | 54.0 to 71.5 | 3.0 at front, 6.2 at back (trapezoid plan) | 10.2 / 14.1 | vertical walls, doors and panel grid in texture, rails on roof, ladder aft port |
| Forward fairing (both sides) | 55 to 60 | on hull plane | 10.2 up to 16.3 | concave quarter-curve in profile, 0.4 m thick wall |
| Terrace | 48.5 to 54.0 | hull plane (about 12.9) | 10.2 / 15.2 | front wall vertical, rail plus 1.1 m bulwark at the sides; small sensor on a cone pedestal at X 0, Y 52 |
| Main block (holds hangar) | -34.5 to 48.5 | hull plane (13.45 at Z 10.2, 12.62 at Z 17.6) | 10.2 / 17.6 | flush sides, 6.3 degree lean; front wall vertical; solid 1.1 m bulwark around the front from Y 43.5 to 48.5, rails elsewhere |
| Bridge house | 21.0 to 47.5 | 7.6 for Y 43.3-47.5, 45-degree chamfer to 5.9 aft of Y 41 | 17.6 / 21.3 | window band Z 19.3-20.3 across the front and 3 m round each side, panes tilted 10 degrees (top forward); roof has a 1 m parapet |
| Upper house | 28.0 to 36.3 | 3.15 | 21.3 / 24.0 | front face sloped 10 degrees |
| Mid deckhouse | 10.0 to 13.3 | 3.0 | 17.6 / 20.7 | louvre panels on the aft face; two 1.3 m domes on its roof corners |
| Funnel casing, port and starboard | -25.0 to -10.5 at base, -24.0 to -11.0 at top | outer face on hull plane (X 12.6 to 12.1), inner face X = 7.0 | 17.6 / 22.5 | fore and aft faces lean 8 degrees; open black-painted top well 0.6 m deep holding 2 exhaust pipes of 1.9 m diameter and 5 of 0.7 m; six louvre panels on the inboard face (normal map) |
| Aft deckhouse, forward and mid part | -26.5 to -12.0 | 3.2 | 17.6 / 23.2 | window row Z 22.3-23.0 on the forward half |
| Aft deckhouse, aft part with flight control cabin | -35.2 to -26.5 | 3.2 widening to 4.5 | 17.6 / 20.7 | faceted bay of 7 slanted windows facing aft and quarters, overhanging the hangar face by 0.7 m |
| Aft fairing (both sides) | -41.5 to -34.5 | on hull plane | 17.6 down to 10.2 | concave curve, 0.4 m thick |

**Disagreements:** the 989 model has a proportionally higher flight deck (about 0.7 of top-deck height against 0.58 here), a lower gun house and a taller funnel grille; I followed ref14 for all heights. The 989 model also puts a 3.5 m white sphere on the top deck near Y = -3, which the 808 model lacks; I followed the 808 layout (section 7).

**Side recesses and doors (both sides unless noted):**

| Feature | Y range | Z range | Detail |
|---|---|---|---|
| Boat recess | 21.0 to 32.0 | 10.2 to 14.3 | cut 4 m deep into the side, ends slanted 45 degrees (long hexagon), dark grey inside, rail along the outer edge; holds one 9.5 m boat on a cradle (olive hull with small cabin in ref14, white launch in ref6). Static boat, fixed overhead davit beam |
| Stadium-shaped side opening | -57.5 to -46.0 | 6.7 to 8.7 | rounded ends, 1.5 m deep, rail and a stowed accommodation ladder inside |
| Stern gallery windows | -104.0 to -92.5 | 7.1 to 8.5 | six square openings 1.4 m wide, dark, plus one small slot below the first |
| Shell door / side ramp | 40.0 to 46.0 | 0.3 to 5.0 | rounded upper corners, closed; frame groove and hinge lugs in the normal map, not operable. Seen on the port side of ref14 only; mirrored to starboard [E] ([P] "two side doors and ramps") |
| Windows | rows at Z 7.3, 11.6 and 13.8 | | dark rectangles 1.0 x 0.7 m, mostly in pairs, irregular spacing as ref14 |

## 4. Hangar

"Twin-door cantilever hangar" for four Z-8 [P]. Sizes [E], fitted between the funnel uptakes.

| Item | Value |
|---|---|
| Interior | Y -34.0 to +3.5 (37.5 m), X +/-6.6 (13.2 m), floor Z 10.2, clear height 6.4 m (overhead Z 16.6) |
| Capacity | 4 parking spots, 2 x 2: `Hangar_Spot_1..4` at X = +/-3.3, Y = -24 and -5, heading 180 (tail in) |
| Doors | two, side by side in the aft face at Y = -34.5: port X -6.2 to -0.2, starboard X +0.2 to +6.2, each 6.0 m wide x 6.0 m high, sill at Z 10.2, 0.4 m centre post |
| Door type | vertical roll-up curtains (ref1 shows the port door open and the starboard closed). Split each into 6 flat panels; slats in the normal map |
| Drum housing | inside, behind the lintel, Z 16.3 to 17.3, one closed half-round housing per door |
| Inside | white walls with frames at 2.4 m, grey non-skid floor with tie-down points and yellow guide lines, 3 rows of overhead flood lights, fire-main piping, a workshop door forward |

## 5. Well deck

What the real ship has: a stern "ramp" gate and a floodable dock for up to four Type 726 LCAC [P]. No published dock dimensions were found. The 989 model (ref1, ref5, ref6) shows a two-leaf gate: a lower leaf lowered aft as a ramp and an upper leaf raised to horizontal. I followed that; opening angles are [E].

| Item | Value | Tag |
|---|---|---|
| Floor | Y -101.0 (sill) to +38.0, flat, Z = +0.5 | [E]; floor just above the red in ref1 |
| Width | 18.0 m (X +/-9.0) | [E] from the Type 726 beam of 16.8 m [P] |
| Overhead | Z = 8.4 (clear height 7.9 m) | [E] |
| Flooding | the real ship ballasts down by the stern about 2.5 m to float displacement craft; LCAC use the dock dry. The floor stays fixed in the model. Give a hidden water plane `WellDeck_Water` (Y -101 to -31) that the game can raise from Z 0.4 to 2.3 | |
| Gate opening | X +/-9.0, Z 0.5 to 8.2 in the raked transom plane (8.3 m along the slope) | [E] |
| Lower leaf | 18.4 x 4.6 m, 0.5 m thick, hinge along X at Y -101.0, Z 0.5; opens aft and down 76 degrees (tip at Y -105.6, Z -0.1) | [E] |
| Upper leaf | 18.4 x 3.7 m, hinge along X at Y -104.2, Z 8.2; opens aft and up 112 degrees to horizontal | [E] |
| Gate detail | A-frame hold-back struts and hydraulic rams each side (ref1), rubber seal, stiffener grid on the inner faces, anti-slip cleats on the lower leaf, yellow-black sill stripe | |

**Interior to model:** side walls with vertical frames at 2.4 m and horizontal timber fender battens from Z 0.8 to 3.5; catwalks both sides at Z 5.2, 1.0 m wide, bracketed off the walls with rails; overhead deck girders at 4.8 m; one travelling gantry beam on wall rails at Z 7.2, parked at Y = -60; flood lights under every second girder on both sides; red/green traffic lights and a depth board at the gate; guide stripes on the floor; at the forward end a fixed vehicle ramp from Y +38 (Z 0.5) to +50 (Z 3.3) into a dark portal, and dark portals in both walls at Y +40 to +46 toward the shell doors.

**Landing-craft spots (centre, heading 0 = facing the bow; craft drive in bow first and back out):**

| Spot | X | Y | Z | For |
|---|---|---|---|---|
| `WellDeck_Spot_1` | 0 | -83.0 | 0.5 | Type 726 LCAC (33 x 16.8 m) |
| `WellDeck_Spot_2` | 0 | -48.5 | 0.5 | Type 726 |
| `WellDeck_Spot_3` | 0 | -14.0 | 0.5 | Type 726 |
| `WellDeck_Spot_4` | 0 | +20.5 | 0.5 | Type 726 |
| `WellDeck_LCM_1`, `_2` | -4.5, +4.5 | -85.0 | 0.5 | conventional landing craft up to 26 x 6 m |
| `WellDeck_LCM_3`, `_4` | -4.5, +4.5 | -57.0 | 0.5 | same |

Four Type 726 need 132 m in single file, so they fill the floor with 1.5 m gaps and 0.6 m each side: check against the game's Type 726 model before building the walls.

**Lanes** (polyline empties, +Y = heading): `Lane_Well_n` = (0, -150, 0) > (0, -112, 0) > (0, -101, 0.5) > spot n. `Lane_LCM_n` = (X, -150, 0) > (X, -112, 0) > (X, -101, 0.5) > spot, with X = -4.5 or +4.5. Spot 1 must be empty for anything to pass; the game fills from spot 4 aft.

## 6. Flight deck

Y -105 to -34.5 (70.5 m), full width, Z 10.2 [M]. Two Z-8 spots [P].

| Item | Value |
|---|---|
| `Spot_1` (forward) | X +3.4, Y -53.7, heading 0 |
| `Spot_2` (aft) | X -3.6, Y -88.5, heading 0 |
| Spot marking | white circle, outer radius 4.1 m, line 0.45 m; a fore-aft diameter line plus a "V" opening forward from the circle centre |
| Other lines (white, 0.35 m) | perimeter line 1.0 m inside the edge, necking in 0.7 m forward of Y = -60; solid athwartships line at Y = -83; dashed line of T-shaped marks at Y = -66.5; double line at Y = -46; two parking boxes against the hangar (Y -44.5 to -36, X 6 to 12 each side); letter "H" at X +11.5, Y -87.5; hull number at Y -101 to -96, tops toward the bow |
| Edge | folding safety rails on both sides and the stern (ref14); build as one-face alpha panels. Deck-edge light every 6 m, flagstaff on the centreline at the stern, drop-light bar on the hangar lintel, tie-down grid in the normal map |
| Deck crane | cylindrical pedestal 1.8 m in diameter at X -10.3, Y -38.4, Z 10.2 to 14.6, slewing head with twin rams and a 17 m box jib stowed level across the hangar face toward starboard at Z 16. Static |
| Other | a 3 m tripod light stand at X -11.5, Y -38.5; a yellow cable reel at X +12, Y -40 |

**Disagreements:** ref13 staggers the two spots either side of the centreline; ref12 (989) has them nearly in line. I followed ref13. The crane is on the port side in ref13/ref14 and on the starboard side in ref1/ref5/ref6. I followed ref13/ref14.

## 7. Masts and sensors

| Item | Position (X, Y, Z base) | Size and form | Rotates |
|---|---|---|---|
| Forward mast tower | 0, 25.0, 21.3 | four-sided tapered tower, base 6.0 long x 5.0 wide, top 2.2 x 2.2 at Z 32.5; forward face raked 14 degrees, aft face vertical; ladder on the port face | no |
| Mast platform and yards | 0, 25.0, 32.5 | octagonal railed platform 6 m across; cross-yard spanning X +/-5 at Z 31.5; three horn antennas on short arms on the forward face at Z 27.5, 28.8, 31.0; signal halyards to the yard | no |
| Type 360 (Seagull-S, SR60) air/surface search radar | 0, 25.5, 33.5 | planar slotted array 3.2 x 1.3 m with an IFF bar on top, on a 1.5 m pedestal, antenna centre Z 35.0 | yes: `Radar360_Rot` |
| Topmast | 0, 23.0, 32.5 | lattice pole to Z 36.6 with a small railed top and wind sensors, whip to Z 38.7 | no |
| Navigation radar, forward | 0, 27.5, 30.0 | 2.4 m slotted bar on a bracket on the tower front | yes: `NavRadar_Fwd_Rot` |
| Type 344 (MR34) gun fire-control radar | -0.5, 39.8, 21.3 | drum pedestal 2.6 m in diameter, 1.3 m high, with a 1.4 m dish director on a yoke | no |
| Type 364 (Seagull-C, SR64) radar dome | 0, -23.3, 23.2 | drum pedestal r 1.2 to Z 24.6 with a railed ring platform r 2.0; white sphere r 1.6, centre Z 25.8 | no (antenna hidden) |
| Aft mast | -2.0, -13.0, 23.2 | slim tapered rectangular pole to Z 29.9, small railed platform | no |
| Navigation radar, aft | -2.0, -13.0, 30.2 | 2.0 m slotted bar | yes: `NavRadar_Aft_Rot` |
| Aft CIWS fire-control director (Type 347G / TR47C family) | 0, -30.2, 20.7 | cylinder 1.6 m in diameter to Z 24.3 with a small radar and optical head | no |
| Satcom domes, port and starboard | +/-11.1, 21.5, 17.6 | white sphere 2.3 m on a waisted pedestal, centre Z 19.7 | no |
| Bullet radome | 0, 6.6, 17.6 | cylinder 1.9 m in diameter with a rounded cone top, 3.3 m tall | no |
| ESM/ECM domes | on the mid deckhouse roof corners and half-recessed in the bridge house walls at X +/-6.7, Y 34 | 1.3 m domes | no |
| Whip aerials | 10 to 12 around the bridge roof, top deck edges and aft deckhouse | 6 to 9 m, 5 cm base, fine parts | no |

**Disagreement:** the 989 model's Type 360 is a wider open frame and its aft mast is a broad slab pylon on the centreline; I followed the 808 model. Names of the two fire-control sets are from the published fit; which set sits where is [E].

## 8. Weapon and decoy sockets

Empties only (`mountlib.socket`), origin at the base centre on the deck, +Y = stowed heading, plus a 0.15 m seat ring in the ship mesh. Positions [M], +/-1.5 m in Y.

| Socket | Real weapon | X | Y | Z | Stowed heading | Clearance radius |
|---|---|---|---|---|---|---|
| `Socket_Gun_Fwd` | H/PJ-26 76 mm gun (AK-176 type) | 0 | 65.0 | 14.1 | 0 | 5.2 m (barrel sweep; painted ring r 5.0) |
| `Socket_CIWS_FP` | H/PJ-13 30 mm six-barrel (AK-630 type) | -9.3 | 3.0 | 17.6 | 270 | 2.8 m |
| `Socket_CIWS_FS` | H/PJ-13 | +9.3 | 3.0 | 17.6 | 90 | 2.8 m |
| `Socket_CIWS_AP` | H/PJ-13 | -9.3 | -31.6 | 17.6 | 270 | 2.8 m |
| `Socket_CIWS_AS` | H/PJ-13 | +9.3 | -31.6 | 17.6 | 90 | 2.8 m |
| `Socket_Decoy_P1` | Type 726-4 18-tube decoy launcher | -11.0 | 67.0 | 10.2 | 270 | 2.0 m |
| `Socket_Decoy_S1` | Type 726-4 | +11.0 | 67.0 | 10.2 | 90 | 2.0 m |
| `Socket_Decoy_P2` | Type 726-4 | -10.9 | 14.5 | 17.6 | 270 | 2.0 m |
| `Socket_Decoy_S2` | Type 726-4 | +10.9 | 14.5 | 17.6 | 90 | 2.0 m |

Fit is [P]: one 76 mm, four 30 mm, four decoy launchers, no missiles. Paint the orange training rings of ref13 on the deck at the clearance radius. The aft CIWS sit 2.9 m from the hangar-face edge; keep the rail there outside the ring. Name clash: the game's `type726` mount kind is the 32-tube 726-4A decoy launcher; the landing craft is also "Type 726".

## 9. Other fittings

| Fitting | Where |
|---|---|
| Bow anchors | one each side in a hawse recess at Y 94.5, Z 5.0, on the flared shell (place from the hull function at that height); rust streak below |
| Forecastle gear | raised light-grey platform Y 79.7 to 90.3, X +/-4.5 with two anchor windlasses and chain to deck pipes; 4 canvas-covered line reels at Y 77 to 80; 8 twin bollards; fairleads through the bulwark; two pairs of 2 m mooring drums at Y 78, X +/-9.5; jackstaff |
| Liferaft canisters | racks of 6 (2 x 3) at X +/-11.3, Y 33.5; racks of 3 at X +/-11.6, Y -9.5; white, on tilted cradles at the top deck edge |
| Rails | three-bar rails on all deck edges without bulwarks; fine parts |
| Ladders and doors | inclined ladders gun house to forecastle and terrace to top deck; watertight doors with coamings on deckhouses (normal map plus thin frame) |
| Funnels | section 3; heat-stained black tops; `Exhaust_P` and `Exhaust_S` empties at X +/-9.5, Y -14, Z 22.6 |
| Top deck | two-tone paint: lighter walkway panels round the CIWS and funnels (ref13) |
| Lights | masthead, side and stern lights; flight control cabin glass; searchlights on the bridge roof |
| Ensign and jack | fine parts: ensign staff at the stern, signal flags at the yard |
| Draught marks, hull number | by the game's hull-marking system: bow number Y 85 to 92.5, Z 4.5 to 7.5, both sides, reading correctly on each |

## 10. Materials

| Material | Albedo (sRGB) | Roughness | Notes |
|---|---|---|---|
| Hull and superstructure grey | 158, 162, 164 | 0.55 | plate seams as shallow grooves, per-plate tint under 1%; a slightly darker band below the knuckle comes from lighting, not paint |
| Antifouling red | 122, 40, 34 | 0.75 | speckled, fading and rust-brown in the 0.5 m band at the waterline |
| Weather deck | 78, 80, 82 | 0.85 | coarse non-skid in the normal map; lighter walkway panels 120, 122, 124 |
| Flight deck | 70, 72, 74 | 0.9 | non-skid, tyre and oil stains, markings 215, 215, 210 slightly worn |
| Well deck floor | 72, 76, 74 | 0.8, wet patches 0.3 | steel with weld beads and cleats, water staining to Z 2.5 on the walls, yellow-black sill stripes |
| Well and hangar walls | 188, 190, 186 (off-white) | 0.6 | frames, pipes and cable trays in the normal map; timber battens 120, 92, 60 |
| Roll-up doors | 150, 154, 156 | 0.5 | slat normal map, no geometric slats |
| Radomes | 205, 205, 200 | 0.45 | smooth, faint panel seams |
| Glass | 20, 30, 36 | 0.1 | bridge and flight control windows, dark, slightly reflective |
| Funnel tops, exhaust pipes | 30, 30, 30 | 0.8 | soot |
| Propellers | 150, 110, 60 | 0.35 | bronze |

Rust streaks: light. Below anchors, scuppers, mooring ports, window corners and the side openings; a little more along the waterline and under the stern gate hinges. Put seams, doors, hatches, louvres, non-skid, tie-downs, pipes and slats in normal and roughness maps; keep geometry for anything that changes the silhouette at 100 m.

## 11. Moving parts (all 0-1 controls, origins on the real axes)

| Control | Nodes | Motion |
|---|---|---|
| `HangarDoor_P` | `HangarDoor_P_Slide_01..06` | panels lift into the drum housing; `lift_m` per panel, lowest panel uses the whole range |
| `HangarDoor_S` | `HangarDoor_S_Slide_01..06` | same |
| `WellGate` | `WellGate_Cover_Upper` (`open_deg` 112), `WellGate_Cover_Lower` (`open_deg` 76) | upper leaf moves over 0 to 0.6, lower leaf over 0.3 to 1.0, so they never cross; struts and rams follow |
| `Radar360_Rot`, `NavRadar_Fwd_Rot`, `NavRadar_Aft_Rot` | antennas | continuous rotation about Z |
| `WellDeck_Water` (optional) | water plane | rises 1.9 m; hidden at 0 |

Static: crane, boats and davits, shell doors, anchors. Run the sweep check on both gate leaves against the transom, the struts and a Type 726 placed on the sill.

## 12. Identifying features (must read at 300-600 m)

1. Long flush slab side from forecastle to flight deck, with a hard knuckle and inward-leaning upper side, and one long hexagonal boat recess each side.
2. Concave swept fairing walls at both ends of the superstructure.
3. A 76 mm gun on its own raised gun house ahead of a stepped terrace and bridge.
4. One tapered square tower mast forward with an open yard platform, a rotating plank radar and a lattice topmast; one slim pole mast aft. Not the two enclosed octagonal pyramid masts of a San Antonio.
5. Two separate black-topped funnel casings side by side, flush with the ship's sides, with a narrow centre deckhouse between them carrying a white ball dome.
6. Four small CIWS at the corners of the top deck; no missile launchers.
7. Flight deck one third of the length with two circle spots, twin roll-up hangar doors, a crane at the hangar corner.
8. Full-width raked transom with a two-leaf gate, a row of six square openings each side near the stern, and a bulbous bow under a raked stem.

## 13. LOD budget

| LOD | Triangles | Contents |
|---|---|---|
| Close | 90-130k | hull 14k, superstructure blocks 16k, masts and sensors 18k, well deck interior 12k, hangar interior 6k, gate and doors 4k, flight deck fittings and crane 8k, forecastle gear 10k, rails, rafts, whips and other fine parts 20-30k |
| Far (`*_Far`) | 6-10k | hull, blocks, funnels, masts as simple lofts, dome, gun house; openings closed with dark faces; no interiors, rails or whips |

Mark rails, whips, rafts, lights, forecastle small gear and interior detail as `Fine_*` (hidden at range, no sun shadows, out of reflections). Show the well and hangar interiors only when their doors are open and the camera is close.

## 14. Open questions and uncertainties

1. **ref13 against ref14:** up to 3-4 m unexplained difference in Y amidships (see the warning at the top). Averaged here.
2. **Height of the main deck:** 10.2 m from ref14; the 989 model implies about 12.5 m. No published figure found.
3. **Well deck size and gate:** no published dimensions. Width, height, floor level and the two-leaf gate angles are estimates from the 989 model and the Type 726 size. Four craft only fit in single file along 139 m of floor, which may be longer than the real dock.
4. **Hangar size:** estimated from the door positions in ref1 and the funnel uptakes; published data only says twin doors and four Z-8.
5. **Crane side and spot stagger:** the two models disagree (section 6). Port crane and staggered spots chosen; easy to mirror.
6. **Shafts:** open shafts chosen over the faired tubes of ref14.
7. **Shell doors:** only the port one is visible (ref14); starboard assumed. The 989 model shows none.
8. **Fire-control sets and dome names:** which radar sits on which pedestal is an estimate; small domes are generic satcom/ESM forms.
9. **Decoy module:** the game's 32-tube 726-4A module would stand in for the real 18-tube launcher unless a new module is made.
10. **Hull number:** the references show 989 (Changbai Shan) and a fictional 808; the number is left to the hull-marking system.
