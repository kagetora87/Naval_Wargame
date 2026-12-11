# USNS Supply (T-AOE-6) Fast Combat Support Ship — Design Spec

Written from `docs/reference/taoe/ref1.jpg .. ref14.jpg` and the published data only. For the builder
(Blender scripts under `tools/blender/taoe/`, export to Godot). It is a spec, not code.

**Frame:** metres. +Y bow, +X starboard, +Z up. Z 0 = design waterline, Y 0 = midships.
Stem head Y +115, transom Y -115. Every position below is (X, Y, Z) in this frame.

**Confidence tags:** [P] published, [R] read directly off the refs, [E] estimated from the refs by
proportion against 229.8 m (good to about +/-3 m along Y, +/-1 m in X and Z), [G] guess for game use.

**The ask wins over the refs:** working hangar doors, working UNREP kingposts and booms, a flight deck
usable for VERTREP, no bridge interior, weapons as empty sockets only.

---

## 1. Identification and variant

| Item | Value |
|---|---|
| Ship | USNS Supply, T-AOE-6, lead ship of the Supply class |
| Variant shown | Military Sealift Command fit (after 2001 transfer): no weapons, MSC funnel bands, bow number "6" with no "T-AOE" prefix, stern text "U.S. NAVAL SHIP / SUPPLY" [R] |
| LOA / beam / draught | 229.8 / 32.6 / 11.9 m full load [P] |
| Machinery | 4 LM2500, 2 shafts, 25 kn [P]; two funnel casings [R] |
| Aviation | hangar for 2-3 MH-60S, flight deck aft [P][R] |
| UNREP | 6 STREAM stations, 3 port and 3 starboard, 4 x 10 t cargo booms [P] |

**Refs against published data: which to follow**

| Topic | Refs show | Follow |
|---|---|---|
| Principal dimensions | proportions agree to within reading error | published [P] |
| Waterline | ship rides about 1.5 m light; a band of red shows above the sea (ref3, ref8) | Z 0 = full-load line; paint line as in 2.3 |
| Station count | 5 posts or rigs a side (10 total), more than "3 a side" | refs for the posts (build all 10); number 6 of them as STREAM stations (section 4) |
| Booms | 2 diagonal booms forward, 2 lying level aft | refs; these are the 4 x 10 t booms |
| Weapons | none | refs; sockets only (section 8) |
| Port/starboard symmetry | nearly mirrored; port posts sit 1-3 m further aft than starboard in ref10 | build mirrored (difference is inside reading error) |

The refs are one artist's game-style model, not photos. Use them for layout and paint scheme; use real
forms for the named parts (kingpost, sliding padeye, gooseneck, radome).

---

## 2. Hull

### 2.1 Station table (transom to stem)

Half-breadths in metres. "Deck edge" is the top of the hull side plating at that station (bulwark top
where there is one). Flat keel at Z -11.9 between Y -55 and +95. Bilge radius 3.5 m midships. [E]

| Stn | Y | Half-breadth at WL | Half-breadth at deck edge | Deck edge Z | Keel Z | Notes |
|---|---|---|---|---|---|---|
| 0 | -115 | 11.5 | 12.6 | +11.5 | -1.0 | transom; flight deck edge |
| 1 | -108 | 12.9 | 13.8 | +11.5 | -2.6 | rudders at Y -109 |
| 2 | -100 | 14.1 | 14.8 | +11.5 | -4.6 | propellers at Y -103 |
| 3 | -90 | 15.2 | 15.7 | +11.5 | -7.0 | |
| 4 | -80 | 15.9 | 16.2 | +12.5 | -9.0 | side steps up 1.0 m at Y -86 |
| 5 | -65 | 16.3 | 16.3 | +12.5 | -11.0 | parallel body starts |
| 6 | -50 | 16.3 | 16.3 | +12.5 | -11.9 | |
| 7 | -30 | 16.3 | 16.3 | +12.5 | -11.9 | |
| 8 | -10 | 16.3 | 16.3 | +10.5 | -11.9 | low RAS cut Y -16 to -4 |
| 9 | +5 | 16.3 | 16.3 | +12.5 | -11.9 | |
| 10 | +25 | 16.3 | 16.3 | +13.5 | -11.9 | |
| 11 | +40 | 15.9 | 16.3 | +14.5 | -11.9 | parallel body ends about Y +35 |
| 12 | +55 | 14.4 | 16.1 | +16.5 | -11.9 | bridge block sits on this |
| 13 | +68 | 11.8 | 15.0 | +16.5 | -11.9 | |
| 14 | +80 | 8.9 | 13.3 | +16.5 | -11.9 | forward screen wall at Y +83 |
| 15 | +90 | 6.1 | 10.9 | +13.9 | -11.9 | forecastle deck; hull number here |
| 16 | +100 | 3.2 | 7.7 | +14.4 | -11.5 | anchors here |
| 17 | +108 | 0.0 | 4.6 | +14.8 | (stem) | stem meets WL |
| 18 | +112 | n/a | 2.3 | +14.9 | n/a | |
| 19 | +115 | n/a | 0.4 | +15.0 | n/a | stem head, 0.4 m nose radius |

Waterline plan: full parallel body Y -65 to +35 (100 m), fine entrance (half-angle about 17 deg),
wide run aft ending in a broad transom. Smooth-shade the whole shell; the only hard edges are the
deck edge, the transom edge and the bulwark steps.

### 2.2 Decks and sheer

| Deck | Z | Y range | Notes |
|---|---|---|---|
| Flight deck | +11.5 | -115 to -85 | flat, no camber [R] |
| Mooring deck (under flight deck) | +8.4 | -115 to -86 | seen only as dark space through the stern openings |
| UNREP (weather) deck | +9.0 | -62 to +50 | flat; lies 1.5 to 5.5 m below the bulwark top [E] |
| Forecastle deck | +13.5 at Y +83, rising to +15.0 at stem | +83 to +115 | 1.5 m sheer over 32 m; low 0.4 m bulwark lip [R] |

**Stepped bulwark (key side-view feature, ref2, ref4, ref9, ref14).** The hull side plating runs up
past the UNREP deck as a solid screen whose top steps down toward the stern. Top Z by Y range [E]:
+16.5 (Y +50 to +83, joins the forward screen wall) / +14.5 (+33 to +50) / +13.5 (+14 to +33) /
+12.5 (-4 to +14) / +10.5 (-16 to -4, the low cut) / +12.5 (-86 to -16) / +11.5 (aft of -86).
Steps are square (vertical) with a 0.3 m plate thickness visible on top. Inboard face is plain
plating with stiffener texture.

### 2.3 Underbody, colour line, bow and stern

| Feature | Spec |
|---|---|
| Colour line | red antifouling below Z 0.0; black boot-topping band Z 0.0 to +0.8; haze grey above. The refs show a thin dark line only [R]; the band height is [G] |
| Stem | straight raked stem, Y +115 at Z +15.0 to Y +108 at Z 0 (about 25 deg from vertical); below the WL it turns forward into the bulb [R] |
| Flare | moderate, concave, forward of Y +60; deck edge overhangs the WL by 4.4 m at Y +80. No knuckle [R] |
| Bulbous bow | large cylinder-with-dome "ram" bulb: axis at Z -7.5, 7.0 m diameter, nose at Y +114 (hemispherical), faired back into the forefoot by Y +96; top of bulb Z -4.0, so it stays under water at rest (shows as a glow in ref8) [R][E] |
| Run aft | buttocks rise from Z -11.9 at Y -55 to Z -1.0 at the transom; shallow centre skeg to Y -95 [R] |
| Transom | flat, raked 8 deg (top further aft), full width (half-breadth 12.6 at deck, 11.5 at WL), corners rounded 1.5 m radius in plan; bottom edge at Z -1.0; height to flight deck 12.5 m [R] |
| Running gear | 2 exposed shafts with A-brackets, 2 bronze 5-blade propellers 6.5 m diameter at (+/-6.5, -103, -8.0); 2 spade rudders at (+/-6.5, -109), blade Z -10.5 to -3, chord 5 m [R: ref6]. Rig: `Prop_P_Rot`, `Prop_S_Rot`, `Rudder_P`, `Rudder_S` |

### 2.4 Hull openings and markings

| Feature | Position | Spec |
|---|---|---|
| Stern side openings | 5 each side, centres Y -111, -106.5, -102, -97.5, -93; Z +8.9 to +10.4 | stadium-shaped (rounded ends), 3.6 x 1.5 m, cut through the shell to a dark mooring-deck interior (black unlit box 3 m deep, no detail) [R: ref6, ref12] |
| Transom openings | 4, centres X +/-3.6 and +/-9.4; Z +8.9 to +10.4 | same shape, 4.0 x 1.5 m [R] |
| Side gallery | each side, Y -86 to -62, Z +12.5 to +15.0 | open slot between hull-side top and the wing deck above, with posts every 4 m (section 3.4) [R] |
| RAS low cut | each side, Y -16 to -4, top Z +10.5 | where the RHIB davit and a curved pipe davit stand [R] |
| Anchors | (+/-6.4, +100, +8.5) | stockless anchor in a shallow recessed pocket with a bolster ring; rust streaks down and aft in the texture [R: ref1, ref5] |
| Stem fitting | (0, +114.5, +10) | small closed chock/bullring on the stem [R: ref5] |
| Bow number | "6", both sides, centre Y +92, Z +5.0 to +8.2 (3.2 m tall) | white with black drop shadow, slanted with the flare; must read correctly on both sides (not mirrored) [R] |
| Stern name | transom, centred, Z +5.5 to +7.5 | "U.S. NAVAL SHIP" (0.35 m letters) over "SUPPLY" (0.8 m), black [R: ref12] |
| Scuppers, discharges | about 12 a side between Z +2 and +7 | texture only (dark round ports with light streaks) [R] |
| Draught marks | bow, midships, stern | texture only [G] |

---

## 3. Superstructure blocks

All blocks are welded steel boxes with 0.15 m chamfered or radiused deck-edge returns where shown;
no raw boxes: give each its eyebrow, coaming, door frames and rail sockets in the normal map and its
real plan shape in geometry.

| Block | Y range | X half-width | Z base > top | Shape notes |
|---|---|---|---|---|
| Forward screen wall | +82.5 to +83.5 | to hull side (13.0) | +13.5 > +16.5 | full-beam breakwater-like wall joining the hull-side screens; top edge level [R: ref8] |
| Forward deckhouse | +83 to +88 | 5.0 | +13.5 > +17.0 | low house ahead of the screen, plain front with 2 doors, rail on top; its roof is the NSSM socket site [R] |
| Bridge block, levels 1-2 | +50 to +77 | 13.5 (walls) | +16.5 > +22.5 | two 3.0 m levels. Outboard of the walls each level has an open side gallery (deck out to X 16.0, rail, dark recess) from Y +52 to +75; front face plain with doors, vents, 2 red fire stations in texture [R: ref1, ref8] |
| Bridge block, level 3 (bridge) | +50 to +77.6 | 16.3 (full beam, enclosed wings) | +22.5 > +25.5 | front is 3 facets: flat centre X +/-11, then corners swept back 30 deg to the wing ends at Y +73. Overhangs level 2 by 0.6 m at the front. Rail around the roof [R: ref7, ref8] |
| Bridge window band | level 3, front and both swept corners, returning 6 m down each side | | sill +23.3, head +24.7 | about 30 square windows 1.0 x 1.4 m at 1.25 m pitch on the front, 5 per corner, 4 per side; dark glass, thin frames; 6 clear-view discs in texture. Glass is opaque (no interior) [R] |
| Pilot-house top (flying bridge house) | +60 to +71 | 5.5 | +25.5 > +28.3 | box with front face raked back 15 deg, light-grey (near white) roof, rail on top [R: ref4, ref9] |
| Centre spine | -20 to +50 | 4.5 | +9.0 > +17.5 | long narrow cargo trunk on the centreline; flat roof is a walkway with rails both edges, running bridge block to aft house [R: ref9, ref10] |
| Spine shoulders (cargo holds' deckhouses) | -20 to +50 | 4.5 to 9.5 | +9.0 > +13.0 | lower step each side with rail; outboard walls carry cargo doors 3 x 3 m about every 9 m (texture + 5 cm inset), red fire-station marks [R] |
| Elevator trunk | -27 to -19 | X -7 to +1 | +9.0 > +23.5 | tall plain block at the forward end of the aft house, top above the house roof by 3.5 m [R: ref4, ref6] |
| Aft house (machinery casing) | -66 to -20 | 11.0 | +9.0 > +20.0 | slab-sided; side walls vertical. Side decks outboard (X 11 to 16.3) at Z +9.0 continue the UNREP deck. A 1.5 m step down to the hangar roof at Y -66 with a ladder [R: ref12] |
| Aft house upper block | -74 to -64 | X -9 to -2 | +18.5 > +22.5 | box on the port side straddling the step, with a small locker box beside it [R: ref12] |
| Funnel casing, forward | -39 to -31 | 4.5 | +20.0 > +26.5 | section 3.1 |
| Intake houses | -50 to -40 | 4.0 | +20.0 > +24.5 | two louvred blocks back to back between the funnels; each side face has 2 x 3 louvre panels 1.4 x 1.8 m (normal map) [R] |
| Funnel casing, aft | -59 to -51 | 4.5 | +20.0 > +26.5 | section 3.1 |
| Hangar block | -85 to -66 | 10.0 | +11.5 > +18.5 | section 5 |
| Wing decks | -86 to -62 | 10.0 to 16.3 | deck at +15.0 | open platforms either side of the hangar, 0.3 m slab, rails, posts below at X 16.0 every 4 m; inclined ladder down to the side passage at Y -70; walkway beneath at Z +11.5 joins the flight deck [R: ref6, ref12] |
| Helo control station | -84.5 to -81.5 | X -3.5 to -0.5 | +18.5 > +21.0 | small cab on the hangar roof aft edge, windows on three sides facing aft, sloped glass, light-grey roof [R] |

### 3.1 Funnels and uptakes

Two identical casings on the centreline, centres Y -35 and Y -55 [E]. Each: rectangular 8 m (Y) x 9 m (X)
with 0.8 m radiused corners, vertical sides, flat top with a 0.3 m black coaming. On top of each: two
plain black cylindrical uptakes 2.2 m diameter, 2.0 m tall, side by side, plus a cluster of 3 smaller
black pipes (0.7 m diameter) with their tops bent aft 60 deg [R: ref4 zoom, ref12].
`Exhaust_Fwd` at (0, -35, +28.5) and `Exhaust_Aft` at (0, -55, +28.5).

**MSC bands** around the top of each casing, all four sides: black cap Z +26.0 to +26.5; gold +25.55
to +26.0; blue +25.1 to +25.55; gold +24.65 to +25.1; haze grey below [R; real MSC scheme]. Bands are
texture, not geometry.

---

## 4. UNREP stations, kingposts, booms and fuelling rigs

### 4.1 Layout (mirrored port and starboard; odd numbers starboard, even port)

Post centres at X = +/-12.0, standing on the UNREP deck (Z +9.0) just outboard of the shoulders. [E]

| Y | Name (S / P) | Type | Top Z | Seen in |
|---|---|---|---|---|
| +48 | `Rig_1` / `Rig_2` | single-hose fuelling rig at the aft corner of the bridge block, radome on top | +27.0 | ref7, ref9 |
| +30 | `KP_3` / `KP_4` | cargo kingpost with sliding padeye (STREAM cargo station) | +27.0 | ref4, ref9 |
| +12 | `KP_3B` / `KP_4B` | cargo kingpost (boom heel post; second padeye) | +25.0 | ref4, ref9 |
| -8 and -16 | `Rig_5` / `Rig_6` | double fuelling rig: two posts 8 m apart sharing a head girder, radome on the forward post | +27.0 | ref4, ref5, ref7 |
| -39 | `KP_7` / `KP_8` | aft cargo kingpost against the aft house side, with the aft boom | +26.0 | ref6, ref9, ref12 |

The six STREAM stations are 1/2 (fuel, forward), 3/4 (cargo, midships), 5/6 (fuel, double hose).
KP_3B/4B and KP_7/8 are boom posts and count as secondary cargo points.

### 4.2 Named forms

| Part | Form and size |
|---|---|
| Kingpost | welded box-section post 2.2 x 2.2 m, constant section, 0.2 m radiused corners; a dark vertical recess 0.5 m wide on the outboard face from Z +12 to +25 (the padeye track); small bracket platform 1.5 x 2 m on the fore side at Z +16; railed top platform 3 x 3 m (crow's nest) with a floodlight bar. Painted bands (texture): red line at Z +19.0 (0.2 m), yellow band Z +17.0 to +17.6 [R] |
| Sliding padeye | steel carriage 0.8 x 0.6 x 1.0 m riding the track, with a forged eye outboard |
| Fuelling rig | kingpost as above plus (a) an inclined box girder with stair treads and handrails running from the spine roof edge (X +/-4.5, Z +17.5) up and outboard to the post head, and (b) an outrigger arm at the head. The inclined girder with its rails is the strongest silhouette feature of the ship [R: ref1, ref4, ref7] |
| Outrigger (rig arm) | box arm 6.0 m long, 0.8 x 0.8 m, hinged at the post head outboard face, carrying 3 hose saddles |
| Saddle | curved steel trough 1.2 m long, 0.5 m wide, hung on a wire from the arm; the hose bight rests in it |
| Hose | black rubber, 0.25 m outside diameter (7 in. fuel hose). Stowed: 4 or 5 loops hanging from the saddles to within 1 m of the deck (ref4, ref9). Rig_5/6 carry two sets |
| Trolley | wheeled block on the span wire; exists only when deployed (engine-drawn or a small mesh at the attach point) |
| Hose reel | none visible in the refs; hoses stow in hanging bights. Do not model a reel [R] |
| Radome | white GRP dome 2.4 m diameter on a 1.2 m pedestal, on the top platform of Rig_1, Rig_2, Rig_5, Rig_6 (dome centre Z +29.4) [R: ref1 shows all four] |
| Cargo boom (10 t) | tapered steel tube, 19.0 m long (forward pair) or 14.5 m (aft pair), 0.6 m diameter at the heel to 0.4 m at the head, gooseneck heel fitting, head block and topping-lift lug [R] |
| Control cabs | small glazed operator boxes 1.6 x 1.6 x 2.2 m on the shoulders beside stations 3/4 and 5/6 (ref9: light-grey boxes with a dark window) |

### 4.3 Moving parts (each a 0-1 control, origin on the real axis)

| Control | Origin (X for starboard; mirror for port) | Motion | 0 | 1 |
|---|---|---|---|---|
| `KP_3_Slide_1`, `KP_4_Slide_1`, `KP_3B_Slide_1`, `KP_4B_Slide_1`, `KP_7_Slide_1`, `KP_8_Slide_1` (sliding padeye) | outboard face of post, (+/-13.1, Y of post, +12.5) | translate +Z, `lift_m` = 12.0 | Z +12.5 (load at deck) | Z +24.5 (rig tensioned high) |
| `Rig_1_Elev`, `Rig_2_Elev`, `Rig_5_Elev`, `Rig_6_Elev` (outrigger) | hinge at post head (+/-13.1, Y, +26.0), axis along Y | rotate outboard and down | arm upright against the post (0 deg), hoses hang at the post | arm 60 deg outboard of vertical; tip at X +/-18.3, Z +29.0, i.e. 2.0 m outside the hull side |
| `Rig_N_Hose_Stowed` (mesh) | n/a | visibility swap, not a transform | shown | hidden once the engine draws the deployed hose |
| `Boom_FS_Train`, `Boom_FP_Train` (forward booms, slew) | gooseneck on KP_3B/4B at (+/-12.0, +13.2, +12.0), axis Z | 0 to 110 deg, from pointing forward to pointing outboard and 20 deg aft | boom fore-and-aft, stowed | boom over the side |
| `Boom_FS_Elev`, `Boom_FP_Elev` (luff) | same gooseneck, child of `_Train`, axis horizontal | 15 to 75 deg above horizontal (0 = 15 deg, 1 = 75 deg) | stowed at 34 deg: head rests in a crutch near the top of KP_3/4 at Z +22.5 (the diagonal in ref4, ref9) | working range |
| `Boom_AS_Train`, `Boom_AP_Train` (aft booms) | gooseneck on KP_7/8 at (+/-12.0, -40.2, +14.0), axis Z | 0 to 100 deg, from pointing aft to pointing outboard | stowed, pointing aft | over the side |
| `Boom_AS_Elev`, `Boom_AP_Elev` | same, child of `_Train` | 0 to 70 deg | stowed level, head in a crutch on the aft-house side at Y -54.7, Z +14.0 (ref9, ref12) | working range |
| `Davit_S_Train`, `Davit_P_Train` (RHIB davit) | (+/-14.2, -10, +10.5), axis Z | 0 to 90 deg outboard | boat in cradle | boat over the side |

Stowed pose (all controls 0, booms at their stowed luff) must match the refs. Sweep-check each control
over its full range: the forward boom must clear KP_3/4 by luffing above 45 deg before it slews; the
outrigger must clear its own radome platform; the padeye must stay inside the track recess. Limits go in
the class settings files, not baked.

### 4.4 Attach points (empties; +Y of each points outboard along the rig line)

| Empty | Position (starboard; mirror X for port, even number) | Use |
|---|---|---|
| `Unrep_1_Span`, `Unrep_5_Span`, `Unrep_5B_Span` | outrigger tip, child of `Rig_N_Elev`: (+18.3, +48, +29.0), (+18.3, -8, +29.0), (+18.3, -16, +29.0) at control 1 | span-wire origin for fuel STREAM |
| `Unrep_1_Hose`, `Unrep_5_Hose`, `Unrep_5B_Hose` | 1.0 m below each span point | hose end leaving the ship (probe end travels to the receiver) |
| `Unrep_3_Span` | on the sliding padeye of KP_3: (+13.5, +30, +12.5 to +24.5) | highline origin for cargo STREAM; the trolley and load ride from here |
| `Unrep_3_Load` | deck landing spot (+14.0, +30, +9.0) | pallet pickup under the padeye |
| `Unrep_3B_Span`, `Unrep_7_Span` | padeyes of KP_3B and KP_7 | secondary cargo points |
| `Boom_FS_Hook`, `Boom_AS_Hook` | boom head, child of `_Elev` | cargo whip origin |
| `Unrep_Lane_S`, `Unrep_Lane_P` | (+/-56, 0, 0), heading bow | where a receiving ship's centreline sits: about 40 m of clear water between hulls for a 16 m beam customer |

---

## 5. Hangar

| Item | Value |
|---|---|
| Block | Y -85 to -66, X +/-10.0, Z +11.5 to +18.5 (7.0 m high outside) [E] |
| Bays | 2, side by side, divided by a centreline bulkhead 0.3 m thick with a 2 m personnel gap at the forward end [G: the refs show the door face split into panels with two separate hazard-striped sills, ref12, ref6] |
| Interior (each bay) | 9.2 m wide (X 0.15 to 9.35), 18.0 m deep (Y -84.6 to -66.6), 6.4 m clear height (Z +11.5 to +17.9) |
| Fit check | folded MH-60S 12.6 x 3.5 x 3.8 m: 5.4 m spare in length, 2.8 m each side, 2.6 m overhead. One per bay with room to walk round; a third airframe parks on the flight deck (published 2-3) |
| Doors | roll-up (vertical rolling steel curtain), one per bay: `Hangar_S_Roll` and `Hangar_P_Roll`. Origin on the top edge at Z +17.7 per the `_Roll` convention. Group rate uses the existing "Hangar" default |
| Door openings | each 6.6 m wide x 6.2 m high: starboard X +1.4 to +8.0, port X -8.0 to -1.4; sill Z +11.5, head Z +17.7; door plane Y -84.9 (0.1 m inside the face) |
| Door face detail | horizontal slat pattern in the normal map; yellow/black hazard chevron sill strip 0.5 m high across each opening on the deck coaming (ref12); a personnel door 0.9 x 2.0 m at X -9.2 |
| Interior finish (seen only with doors open) | white-painted walls and overhead with frames in the normal map, dark grey non-skid floor with tie-down grid, 2 overhead light strips per bay (emissive), no loose props. About 1,500 tris. Hide the interior mesh when both doors are closed and at the far LOD |
| Empties | `Hangar_Spot_S` (+4.7, -76.5, +11.5) and `Hangar_Spot_P` (-4.7, -76.5, +11.5), heading bow (helicopter nose forward, tail toward the door) |

---

## 6. Flight deck (VERTREP)

| Item | Value |
|---|---|
| Extent | Y -115 to -85; half-breadth 12.6 at the transom widening to 15.9 at Y -86; rounded aft corners (1.5 m radius). About 30 x 29 m [E] |
| Height | Z +11.5, flat |
| Surface | dark non-skid, darker than the UNREP deck (section 9) |
| Touchdown circle | white, centre (0, -100, +11.5), 7.3 m outside diameter (24 ft), line 0.3 m [R] |
| Lineup lines | white solid fore-and-aft line on the centreline from Y -86 to -114; white solid athwartships line through the circle centre; two white oblique approach lines from the circle centre to the aft corners (about +/-40 deg off the centreline) [R: ref11, ref12] |
| VERTREP lines | white dashed athwartships lines at Y -94 and Y -107 (1.0 m dash, 1.0 m gap) and a white perimeter line 0.6 m inside the deck edge. The "T" line at Y -94 marks the forward limit for a hovering helicopter's rotor [R dashed lines; meaning G] |
| Hangar foul line | hazard strip at the door sills (section 5) |
| Safety nets | hinged net frames 1.5 m wide along both sides (Y -113 to -87) and the transom, stowed flat (horizontal, outboard) at Z +11.3; steel tube frame with net as an alpha-tested texture. The refs draw plain rails here [R]; nets are the real fit and the ask is VERTREP, so use nets on the flight deck and rails elsewhere [G]. Static (no control) |
| Deck fittings | tie-down points on a 2.4 m grid (normal map), 2 wave-off/deck status light boxes on the hangar face at Z +18, HARS bar above the doors (texture) |

**Attach points (empties, Z +11.5, heading = +Y unless stated)**

| Empty | Position (X, Y) | Use |
|---|---|---|
| `Spot_1` | (0, -100) | landing spot (the circle) |
| `Vertrep_Hover` | (0, -103, Z +11.5 +18) | hover point for hook-up, 18 m above the deck |
| `Vertrep_Pickup` | (0, -106) | load pickup/drop point, aft of the circle |
| `Vertrep_Stage_1..6` | X = -9, -5.5, -2 and +2, +5.5, +9 at Y = -90 | pallet staging row just aft of the hangar face, clear of the doors' centre lane; each pallet 1.2 x 1.0 m with a net, 1.4 m high |
| `Vertrep_Stage_P_1..3`, `Vertrep_Stage_S_1..3` | (+/-13, -92 / -96 / -100) | staging along the deck edges |
| `Lane_Hangar_S_1..3` | (+4.7, -76.5) > (+4.7, -90) > (0, -100) | tow path, starboard bay to spot |
| `Lane_Hangar_P_1..3` | (-4.7, -76.5) > (-4.7, -90) > (0, -100) | tow path, port bay to spot |
| `Park_FD_S` | (+9.5, -93), heading 20 deg to port of bow | folded third helicopter, clear of the circle |
| `Approach_P`, `Approach_S` | (-/+40, -160, +30) | approach gates on the oblique lineup lines |

A spread MH-60S (16.4 m rotor diameter) centred on `Spot_1` clears the hangar face by 6.8 m and the
deck edges by 5 m.

---

## 7. Masts, sensors, boats and fittings

| Item | Position (X, Y, Z) | Form |
|---|---|---|
| Lattice foremast | base centre (0, +56, +25.5) | 4-leg tapering lattice tower, base 5 x 5 m, top 2 x 2 m at Z +37.5, 4 tiers of X-bracing (tube legs 0.3 m, braces 0.15 m; real tubes, not alpha cards, at LOD0). Top platform with a cross-shaped yard (two 6 m spars at 90 deg, the "star" in ref9, ref10); pole to Z +43.0 [R] |
| Navigation radars | (0, +56, +38.5) and (0, +57.5, +36.5) | two slotted-waveguide bar antennas 2.4 m and 3.6 m on turning units: `NavRadar_1_Rot`, `NavRadar_2_Rot` (reuse `docs/reference/navradar` asset if it fits) |
| Mainmast (pole) | base (0, -28, +20.0), top Z +46.0 | slim tapered tube 0.9 m to 0.4 m diameter, tallest point on the ship; short yard at Z +40, gaff with ensign on the aft side at Z +41, 3 small platforms/brackets, masthead light [R: ref2, ref4, ref6] |
| Whip antennas | (+/-9, -62, +20.0), 10 m long; (0, +66, +28.3), 6 m long | thin tapered rods [R: ref4, ref6] |
| Radomes (4) | on Rig_1, Rig_2, Rig_5, Rig_6 | section 4.2 |
| Jackstaff | (0, +114, +15.0), 6 m tall | thin pole [R] |
| Ensign staff | (0, -114.5, +11.5), 4 m | [G] |
| RHIB and davit (2) | cradles at (+/-13.5, -10, +9.0) | 7 m RHIB, grey tubes, on a cradle; single-arm slewing davit (curved tube 4 m high) beside it [R: ref9, ref10 show boat and curved davit at the low cut] |
| Liferaft canisters | 4 at each of (+/-15.6, +50.5, +14.6); 2 at each of (+/-13, +82, +16.6); 2 at each of (+/-15.5, -85, +15.2) | white GRP capsules 1.3 m long, 0.6 m diameter, in cradles, stacked 2 x 2 at the bridge-aft position [R: ref4, ref8, ref12] |
| Forecastle gear | windlass/capstan pairs at (+/-2.5, +99, deck) and (+/-2.5, +95, deck); bitts at (+/-6, +92); chain stoppers and chain to hawse pipes at (+/-4.5, +102); one cowl vent at (-3, +105) 1.5 m tall | capstans as waisted drums 1.2 m diameter, not cylinders [R: ref7, ref10] |
| UNREP deck gear | winch boxes 2 x 1.5 x 1.5 m at each post foot; operator cabs (4.2); bitts and chocks every 20 m along the bulwark; large stores box 5 x 4 x 4 m at (+7, -14, +13.0) on the starboard shoulder (ref9) | |
| Rails | 3-bar rails 1.1 m high on: bridge roof, pilot-house top, spine roof both edges, shoulders, aft-house roof edge, hangar roof, wing decks, forward house, post platforms and rig stairs | alpha-tested cards on `Fine_Rails_*` meshes, stanchions every 1.5 m |
| Ladders | inclined ladders: wing deck to side passage (Y -70 P/S), hangar roof to aft-house roof (Y -66), spine roof to shoulders at Y +45 and -15; vertical ladders on each post | `Fine_Ladders` |
| Cranes | none besides the 4 cargo booms and 2 boat davits [R] | |

---

## 8. Weapon sockets (empty)

Empties named `Socket_<Name>` with custom property `mount` left empty (""), origin on the deck at the
mount base centre, +Y = stowed heading. Positions are plausible navy-fit sites chosen on clear, strong
deck with good arcs; none is on the refs [G]. Each site gets a flat circular foundation plate 0.1 m
high in the normal map only, so the deck looks right with the socket empty.

| Socket | Kind when fitted | Position (X, Y, Z) | Stowed heading | Clear arc |
|---|---|---|---|---|
| `Socket_NSSM_Fwd` | `essm` (Mk 29 8-cell box launcher stands in for NSSM) | (0, +85.5, +17.0) forward deckhouse roof | bow | 240 deg over the bow |
| `Socket_CIWS_Fwd` | `ciws` | (0, +74.5, +25.5) bridge roof ahead of the pilot-house top | bow | 270 deg forward |
| `Socket_CIWS_Aft` | `ciws` | (+5.5, -80, +18.5) hangar roof, starboard of the helo control station | stern | 250 deg aft |
| `Socket_Decoy_FS`, `Socket_Decoy_FP` | decoy launcher (Mk 36 SRBOC; no kind yet) | (+/-14.5, +53, +25.5) bridge roof aft corners | 45 deg off the bow, outboard | |
| `Socket_Decoy_AS`, `Socket_Decoy_AP` | same | (+/-9.5, -63, +20.0) aft-house roof, aft corners | 45 deg off the stern, outboard | |

The CIWS needs a 2.6 m radius swept clear of rails; leave gaps in `Fine_Rails_*` there.

---

## 9. Materials

Real, reference-made textures; PBR metal/rough; BC7. Values are sRGB base colours before weathering.

| Material | Base colour (sRGB) | Roughness / metal | Texture description |
|---|---|---|---|
| `TAOE_HullPaint` (haze grey) | #9AA1A6 (154, 161, 166) | 0.55 / 0 | welded shell: plate seams every 2.4 m vertically and 8-10 m along, faint oil-canning between frames in the normal map; soft vertical streaking; salt bloom near the WL; rust weeps under scuppers and a strong brown fan under each anchor (ref1, ref5) |
| `TAOE_SuperPaint` (same grey) | #9AA1A6 | 0.6 / 0 | one grey for all vertical steel; the refs' darker upperworks are render shading, not a second colour. Doors, dogs, vents, cable runs, fire stations (red boxes), louvres, stiffeners in normal + AO |
| `TAOE_Underbody` | #8A3A2C (138, 58, 44) | 0.7 / 0 | red antifouling, blotchy, lighter scuffing along the bilge, slight green-brown slime in the top metre |
| `TAOE_BootTop` | #1C1D1F | 0.5 / 0 | black band Z 0 to +0.8, scuffed lower edge. Part of the hull texture, not a separate mesh |
| `TAOE_Deck` (deck grey non-skid) | #5E6163 (94, 97, 99) | 0.9 / 0 | coarse non-skid grain, lighter wear paths, rust stains at fittings, puddle-dark patches along the bulwark foot; padeye and tie-down studs in the normal map |
| `TAOE_FlightDeck` | #45484A (69, 72, 74) | 0.92 / 0 | darker non-skid, tyre scuffs and oil spots round the circle and the door lanes; markings baked in: white #E4E4DC, slightly worn |
| `TAOE_Markings` | white #E4E4DC, black #151515, hazard yellow #E2B416, band blue #2D62A8, band gold #E0AE2A, post red #B5281E | 0.6 / 0 | bow number, stern name, funnel bands, post bands, hazard sills. Decal quads 5 mm proud, or baked; text reads correctly on both sides |
| `TAOE_FunnelCap` | #18191A | 0.8 / 0 | matt black, soot streaks running aft onto the casing top |
| `TAOE_Glass` | #16242B | 0.08 / 0 | dark blue-green tinted, opaque, sky reflection only |
| `TAOE_Radome` | #E9E9E4 | 0.45 / 0 | off-white GRP with a faint gore seam pattern |
| `TAOE_Hose` | #121212 | 0.75 / 0 | black rubber with wrapped-ply ribbing; aluminium couplings at the ends |
| `TAOE_Bronze` | #B08D3C | 0.35 / 1 | propellers (the refs draw them bright yellow; use real nickel-aluminium bronze) |
| `TAOE_Wire` | #3A3A3A | 0.6 / 0.6 | greased wire rope, for whips and topping lifts |
| `TAOE_HangarInt` | #D8D8D2 | 0.7 / 0 | white interior paint, frames, cable trays |

**Into normal/roughness maps, not geometry:** plate seams and weld beads, hull scuppers and discharges,
draught marks, door outlines and dogs, cargo doors on the shoulders (5 cm inset only), louvres, non-skid
grain, tie-downs and deck studs, post bands and track rails, roll-door slats, bridge window frames and
clear-view discs, vent grilles, stiffeners on the inside of the bulwark, foundation plates for sockets,
funnel bands, small pipes and cable runs, rung detail on vertical ladders, net mesh (alpha).

**Geometry, always:** hull and bulb, bulwark steps, every block in section 3, bridge wings and
galleries, all 10 posts with their platforms, inclined rig girders, outriggers, booms, hose bights,
funnel uptakes, both masts (lattice members at LOD0), radomes, boats and davits, liferaft capsules,
stern openings (real holes), anchors, capstans.

Baked AO for hull and upperworks (AO is strongest under the wing decks, in the bridge galleries and
inside the bulwark).

---

## 10. LOD and triangle budget

| Group | LOD0 tris | Notes |
|---|---|---|
| Hull, bulb, transom, stern openings, running gear | 14,000 | 20 stations x 24 girth segments, smooth shaded |
| Decks, bulwark steps, forecastle gear | 6,000 | |
| Forward house, bridge block, pilot-house top | 9,000 | window band as inset quads |
| Spine, shoulders, elevator trunk, deck boxes | 7,000 | |
| Aft house, intake houses, funnels and uptakes | 9,000 | uptakes 24 sides |
| Hangar block, doors, wing decks, helo control | 5,000 | plus 1,500 interior, shown only with a door open |
| 10 posts, rig girders, outriggers, padeyes, 4 booms | 20,000 | about 1,600 per post with platform; booms 16 sides |
| Stowed hoses (about 30 bights) | 6,000 | 8-sided tubes, 12 segments per bight |
| Masts, radars, radomes, antennas | 7,000 | lattice about 3,500 |
| Boats, davits, liferafts | 4,000 | |
| Rails, nets, ladders (alpha cards) | 8,000 | |
| Flight deck and VERTREP fittings | 1,500 | |
| **Total LOD0** | **about 98,000** | target window 80-120k |

**Far LOD (`TAOE_Far`, about 10,000 tris, one mesh, one material, baked atlas):** hull at 12 stations x
10 girth (1,400); bulwark steps kept (they define the profile); each block of section 3 as a plain
closed shell (2,500); funnels with band texture and one merged uptake block each (600); posts as
square prisms with the inclined girders as single box beams, no rails (2,400); booms as 6-sided tubes
(300); masts as a tapered prism with an alpha lattice card (500); radomes as 8 x 6 spheres (400);
flight deck markings and bow number from the atlas; stern openings as dark texture, not holes. Moving
parts sit in their stowed pose in the far LOD; if a boom or outrigger is deployed at range, keep that
node visible from LOD0 instead (they are cheap).

**Fine parts (`Fine_*`: hidden at range, no sun shadow, out of reflections):** rails and stanchions,
safety nets, ladders, post-top floodlights and brackets, operator cabs' window frames, liferaft cradles
(capsules stay to mid range), bitts, chocks, capstans, cowl vent, winch boxes, whip antennas, yard and
gaff detail, lattice braces (legs stay), hose saddles and wires, small uptake pipes, anchors' chain,
jackstaff and ensign staff, helo deck light boxes, hangar interior, pallets. Stowed hose bights are
`Fine_` beyond mid range but should stay visible at the normal RTS height: they are an identifying
feature against the pale posts.

**Must read at 300-600 m:** red underbody line, stepped bulwark, full-beam bridge with its window band,
the row of pale posts with inclined girders and black hoses, 4 white radomes, lattice foremast, tall
pole mainmast, twin banded funnels, hangar face and the white circle.

---

## 11. Uncertain from the refs

1. **All Y positions are from oblique perspective renders,** no true profile or plan. Along-ship error is
   about +/-3 m; heights about +/-1 m. A real side profile photo would tighten sections 2.2, 3 and 4.1.
2. **UNREP deck height and bulwark step heights** (Z +9.0 deck; steps +10.5 to +16.5) are estimates; only
   the number and order of the steps is certain.
3. **Station numbering and types.** The refs show 10 posts; which are the 6 published STREAM stations is
   my mapping. Whether port truly mirrors starboard (ref10 hints at a 1-3 m stagger) is not resolved.
   Question for Takeru: mirrored is assumed; say if the stagger matters.
4. **Rig mechanics.** The refs model the rigs as static stairs-and-post shapes. The hinged outrigger and
   the 60 deg swing are a game mechanism on a real-looking form, not read from the refs.
5. **Hangar bay count and door type.** Two bays with roll-up doors is inferred from two hazard sills and
   panel seams in ref12; the refs could also be read as one wide sectional door. The interior is not shown.
6. **Flight deck length** (30 m) and the meaning of the dashed lines; the refs draw rails, not nets.
7. **Underwater form.** Bulb size and the twin shaft/rudder layout come from ref2, ref4 and ref6 only;
   propeller blade count and the skeg are partly guessed.
8. **Funnel band order** (gold/blue/gold under a black cap) is read from small pixels; the uptake pipe
   count per casing (2 large + 3 small) likewise.
9. **Aft house detail** between the funnels and the hangar (upper block, lockers, the tall elevator trunk)
   is blocky in the refs; positions are +/-3 m and its true function is assumed.
10. **Forward of the bridge:** the low deckhouse and screen wall are clear, but whether the house is where
    the navy NSSM launcher stood is assumed; all weapon socket sites are plausible, not sourced.
11. **Boats:** one RHIB and curved davit a side is read from ref9 and ref10; the port one is faint.
12. **Paint line:** the refs ride light and show a hairline dark stripe; the 0.8 m boot-topping is a choice.
