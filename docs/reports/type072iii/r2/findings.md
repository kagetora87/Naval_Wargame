# Type 072-III r2: PC critic pass 2

Critic: a fresh Fable 5.2 visual-critic (2.2 min). Bar: docs/workflows/pc-critic/bar-ship.md. The critic was given the r1 kept findings as prior findings; K2 (the 37 mm rings) was marked empty on purpose because those turrets are Takeru's own modules.
Images: captures/mcp/review/type072iii/r2 and r2b (copied here; the r2b shots carry an r2b_ prefix).

## detail_j ballast check

- Ballast really is 0 in the review's detail_j. In the class JSON, j (stern open) comes before k (Ballast 1), and this was the first review in a fresh game run.
- After the run I read the rig values: Ballast 0 gives BallastTrimDeg 0 and BallastSettle 0; Ballast 1 gives trim +1.2 deg (stern down) and settle -0.06 m.
- So the stern is not trimmed in detail_j. The stern door's sill sits at the static waterline, so the lowered door is under water even at Ballast 0, and wave heave/pitch can wash over the sill.
- In r2b I set Ballast from 1 back to 0 (instant, rig values read 0). The shots at Ballast 0 still showed waves over the sill, both straight away and after 4 s. In r1 the same shot happened to be dry, so it depends on the swell at the moment.

## Critic raw reply

VERDICT: Not yet at the bar. It now reads as a Type 072-III at RTS range (light hull, dark decks, portholes, open bow, stern dock). The opening bow is still the weakest part: at small door openings the port door edge is still a jagged saw-tooth.

Pass-1 findings:
- K1 FIXED: the hull is light grey and clearly lighter than the decks.
- K3 PARTLY: the centreline now stops short, but the number still does not read as a clean "939".
- K4 NOT FIXED: still a zigzag of light triangles on the port door edge.
- K5 PARTLY, mostly fixed: dome radome on a pedestal, windlass drums, platform and lights on the foremast, wide yard with radar and wires on the main mast. C11 is left over.
- K6 PARTLY: the boats have a red-bottom hull and curved davits but are still blocky.
- K7 FIXED: porthole row.
- K8 PARTLY: rails show, but the openings still read as flat panes.
- K9 PARTLY: the road line is gone; a diagonal grid is still on the door inner faces.
- K10 PARTLY: the corners are rounded; the centre opening is still a flat blue pane.

New and remaining lines:
- C1 | high | bow_doors_012_crack, rig_Bow_open | port bow door edge | zigzag of light triangles at 0.12; crumpled, ragged top edge when fully open | fix: one clean closed lip with thickness, fix flipped or loose faces at the hinge line, check 0.05-0.3 | M
- C2 | high | ref_a side, standard_13 | bow hull number | white slanted italic on the light hull, nearly vanishes; the reference shows upright black "939" with a black anchor | fix: near-black upright block digits and anchor, sized and placed as in 0000-1 | S
- C3 | high | standard_12, rts300 | decks | the helideck is saturated navy while the tank deck and forecastle are neutral mid grey, so the ship has two deck colours; the references show one | fix: one dark blue-grey for all weather decks at about 0.4x the hull value | S
- C4 | high | detail_m, standard_12 | helideck number | still reads like "93S" or mirrored, not "939" | fix: lay the decal un-mirrored so it reads from astern; check the UV flip | S
- C5 | high | detail_j, r2b stern | centre transom opening | flat dark blue pane with no depth | fix: open it into the gallery like the side openings, or make it a recessed plated panel | M
- C6 | med | standard_13 | gallery openings | a flat mid-grey back wall right behind the rail reads as glass | fix: push the back wall inboard, darken it, add the slanted pillars | M
- C7 | med | standard_12 | davit boats | grey tray with a box cabin; thin davit rods | fix: shape the cabin and coaming, add a bow ramp, box-section curved davits with falls | M
- C8 | med | detail_i | inner faces of the bow doors | diagonal grid pattern, darker than the hull | fix: re-unwrap, add stiffeners, lighten to hull grey | S
- C9 | med | rig_Bow_open | bow ramp | reads as a staircase with deep gaps; photo 11 shows a flat plate | fix: low anti-slip bars on a solid plate, side kerbs | S
- C10 | med | detail_i | bow flare and stem | a few large flat facets and a crooked, forked light stem band | fix: more segments in the flare, a narrow straight stem bar | M
- C11 | low | detail_l | main mast and crane jibs | plain tapered box mast, square jibs | fix: seams, brackets, jib sheaves | S
- C12 | low | standard_15 | waterline | a row of cyan dashes just outboard (bilge keel breaking through the tint?) | fix: lower or thin it | S

GOOD: The silhouette and layout read correctly at 300-600 m. The hold and stern dock interiors are believable, and the flooded dock at Ballast 1 reads well. The portholes, liferafts, helideck corner fittings, rails and ladders are right.

## Director (keep/drop)

| Line | Keep? | Why |
|---|---|---|
| C1 | keep, high | rig_Bow_open: the port door top edge is crumpled and ragged and the door face is faceted. Clearly visible. |
| C2 | keep, high | The white number on the light hull is faint in rig_Bow_open and bow_doors_012; photo 01 has it black. |
| C3 | keep, med (critic said high) | Two deck colours are visible in standard_12. Photo 03 shows a darker helideck too, so this is about matching, not a defect. |
| C4 | keep, high | The helideck number does not read as 939 from astern or the quarter. |
| C5 | keep, high | Flat blue pane in the transom centre, seen in every stern shot. |
| C6 | keep, med | Shallow, flat back wall in the side openings. |
| C7 | keep, low (critic said med) | The boats now have red hulls and curved davits; they read as boats at 200 m. Still blocky up close. |
| C8 | keep, med | Visible whenever the bow is open. |
| C9 | keep, med | The deep-gapped staircase ramp is visible in rig_Bow_open. |
| C10 | keep, low | Only noticeable at very close range. |
| C11 | drop | Nitpick; the mast silhouette is now right (K5 mostly fixed). |
| C12 | keep, low | Small, but worth checking that the bilge keel stays under the waterline. |
