# Type 072-III r1: PC critic pass 1

Critic: Fable 5.2 via visual-critic. Bar: docs/workflows/pc-critic/bar-ship.md. Images: captures/mcp/review/type072iii/r1 and r1b (copied here).
Question: does this read as the Type 072-III in the references, and do the opened bow, vehicle hold and stern dock look believable?

## Critic raw reply

VERDICT: Not yet at the bar. The layout and silhouette are recognisably the Type 072-III and the bow and stern openings work mechanically. The biggest problem is that the ship reads as one mid-grey mass with bare gun sockets and block-like fittings, so at RTS range it looks like a grey box, not hull 939.

- C1 | high | standard_16_rts300 (also 17, ref_a side) | whole ship | Hull sides are mid grey, only slightly lighter than the decks. The ship melts into one grey mass and the hull number is barely readable. Photos 01 and 10 show a near-white hull with darker decks and a strong red underbody line. | Bar 4, Bar 1 | fix: lift hull and superstructure paint to the light grey of photo 01, keep decks dark (about 0.4x), check number contrast at 300 m | S
- C2 | high | standard_10_close_fwd (also 11) | forecastle centre and both forward corners of the 01 deck | The three twin gun mounts are missing: only flat bolted discs where the references show domed twin-barrel turrets. | Bar 1, 2 | fix: fit twin 37 mm turrets on the three rings, or name the sockets as empty on purpose | M
- C3 | high | stern_ballast1_close (also standard_12, rig_Stern_open) | aft edge of helideck | The deck number reads "5EE" or "566" (mirrored glyphs) from every angle, and the centreline stripe runs through it. | Bar 7 | fix: re-lay the decal un-mirrored and clear of the centreline | S
- C4 | high | bow_doors_012_crack | bow door seam | At a small opening the door edges show as a jagged saw-tooth of loose triangles and dark holes instead of two clean edges parting. The number and anchor are also cut. | Bar 8, 5 | fix: give the doors a clean straight seam edge with a return lip, and check 0-0.2 travel for intersection with the stem and hull | M
- C5 | high | standard_10_close_fwd | forecastle and well deck fittings | Raw primitives: plain white cylinder radome, black cylinders on boxes for windlasses, red-topped pucks, plain box crane posts and jibs, plain cylinder foremast. | Bar 2 | fix: model the dome radome on a pedestal, real windlass and capstan forms with chain, tapered crane posts with sheaves and tackle | M
- C6 | high | standard_12_close_aft (also 13) | boat stations by the funnel | The davit boats are grey faceted blocks with a box cabin. The references show landing-craft hulls with a red bottom under curved gravity davits. | Bar 2, 1 | fix: real boat hull with a red lower hull and a bow ramp shape; curved davit arms | M
- C7 | med | standard_11 (also 13, detail_k) | hull sides and walls | Flat paint: no plating seams, no row of portholes along the hull (clear in 0000-1 and 003), blotchy flat decks. | Bar 3, 1 | fix: porthole row, plating seam normal/AO, deck tie-down grid | M
- C8 | med | standard_13 (also 12) | openings under the helideck and along the superstructure | The open gallery reads as a row of black rounded windows, like a ferry. The references show an open-sided deck with angled stanchions and a visible interior. | Bar 1, 4 | fix: open them with stanchions and railing, and light the space mid grey | M
- C9 | med | rig_Stern_open (also detail_j) | transom, three upper openings | Opening corners are stair-stepped (pixelated cut-out), and the centre panel is a flat dark blue pane. | Bar 5, 3 | fix: cut the openings in geometry with rounded corners; make the centre a recessed plated panel | S
- C10 | med | detail_i (also rig_Bow_open) | inner faces of the bow doors, ramp, hold floor | The door inner faces have a stretched diamond quilt pattern. The ramp and hold floor carry a double yellow road line not seen in photos 09 or 11. | Bar 3, 1 | fix: stiffener frames, tread bars, a visible hinge between the two ramp sections | M
- C11 | med | standard_12 (also 13) | main mast | A plain tapered box with one short yard. The references show a wide yardarm, platforms, radar antennas and a wire antenna fan. | Bar 1 | fix: add the wide yard, platforms, nav radar bars and wire antennas | M
- C12 | low | detail_k (with stern_ballast1_close) | whole ship, ballasted | The stern-down trim is strong, and the stern opening is almost fully under water. | Bar 8 | fix: reduce the trim to about half | S

GOOD: The overall layout and proportions match: raised forecastle, long well deck, superstructure aft with a white awning roof, black-capped funnel, helideck over the stern. The lit vehicle hold seen through the open bow and the stern dock interior look believable and continuous, with no see-through holes. The bow doors swing outward on side hinges and the stern door drops flat at the transom, as in photos 03, 09 and 11.

## Director (keep/drop)

| Line | Keep? | Why |
|---|---|---|
| C1 | keep, high to med | Visible at 300 m: the hull is mid grey against photo 01's near-white. The ship still reads at RTS range, so I lowered it to med. |
| C2 | keep | Bare bolted discs, clearly visible at close quarters. |
| C3 | keep | The helideck number reads "566" mirrored in three shots. |
| C4 | keep | Jagged seam visible at the start of door travel. |
| C5 | keep | Plain cylinders and pucks on the forecastle (project rule 7). C11 (the mast) is merged in here. |
| C6 | keep | Boats read as crates in standard_12. |
| C7 | keep (portholes only) | The missing porthole row is visible against 0000-1 and 003. The deck texture part is a nitpick. |
| C8 | keep | Black panes where the reference has an open gallery; visible at 200 m. |
| C9 | keep, low | Stair-stepped corners visible up close only. |
| C10 | keep | The quilt pattern and road line are clearly visible when the bow is open. |
| C11 | merged into C5 | |
| C12 | drop | In stern_ballast1_close the water fills about half the dock opening, which is the flooded state Takeru asked for. Trim depth is a design choice, not a defect. |
