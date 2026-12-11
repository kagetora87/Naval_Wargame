# Ship part damage: visual design spec

Written by a fresh Fable 5.2 spec agent (2026-12-10) from the ask and written damage accounts (it could not see photos).
Untagged sizes/angles/timings are design values; fire times are compressed for gameplay. All numbers are tunable.

## References
- [R1] USS Belknap 1975: aluminium superstructure burned almost to the main deck and collapsed when heat-weakened; steel hull rebuilt. https://en.wikipedia.org/wiki/USS_Belknap_(CG-26)
- [R2] USS Stark 1987: holes ~2.4 m above waterline; ~1 day of fire; molten aluminium blamed for re-ignitions. https://news.usni.org/2017/05/17/the-attack-uss-stark-at-30
- [R3] HMS Sheffield 1982: all mild-steel superstructure, did not melt (aluminium story is a myth). https://en.wikipedia.org/wiki/HMS_Sheffield_(D80)
- [R4] HMS Glamorgan 1982: 3.0 x 4.6 m hangar deck hole, hangar fire. https://en.wikipedia.org/wiki/HMS_Glamorgan
- [R5] USS Cole 2000: 12 x 18 m gash, deck above pushed up. https://en.wikipedia.org/wiki/USS_Cole_bombing
- [R6] Moskva 2022: scorch along upper hull edge, smoke staining, raft canisters and boats gone. https://www.hisutton.com/Russian-Navy-Moskva-Sinking.html
- [R7] SINKEX ex-USS Ingraham 2021: forward superstructure blown out. https://www.twz.com/42046/retired-frigate-uss-ingraham-just-got-pummeled-to-death-during-a-huge-navy-exercise
- [R8] INS Hanit 2006. https://en.wikipedia.org/wiki/INS_Hanit
- [R9] Aluminium melts ~660 C, loses strength above 150 C, does not burn. https://en.wikipedia.org/wiki/HMS_Amazon_(F169)

Governing rule: blast tears and bends; fire softens. Aluminium slumps in an ordinary ship fire; steel never melts (discolours, buckles, sags). Hulls keep their shape apart from the hole.

## 1. Part classes
| Class | Realistic states | Does NOT happen |
|---|---|---|
| Enclosed mast | dish/dent, far-side panels out, Mast_Head detaches; topple at base only for direct >= 0.6 EU; scorch; aluminium: sag | no clean snap; steel never topples from fire |
| Lattice mast | legs severed, fold toward cut side; top third detaches; yards bent | no melting; never falls rigid and unbent |
| Radar antenna on pedestal (*_Rot) | stops; tilts/torn off, pedestal stays; mesh reflectors crumple | flat arrays do not fly off; pedestals do not bend |
| Radome | shatters to shards, dish shows; burns away | no denting, no drips |
| Whips | snap at base or bend 20-90 deg; gone near a blast | no heat sag |
| Gun/missile mount | freezes at odd angle; shield dished; barrel bent 5-15 deg; cook-off jets; leaves its ring only at >= 1 EU within 5 m | barrels don't droop from fire; mounts don't fly far |
| Rails/lifelines | bend away from blast, kink at stanchions, span torn out, wires slack | not all at once, only the span near the event |
| Boats/RHIBs/rafts | blown off cradle; burn to hull skeleton; davit bent | don't survive adjacent fire |
| Funnel | skin dished, cap askew, soot; lean <= 10 deg at 1 EU; aluminium casing slumps | steel stack doesn't fall/melt |
| Light-alloy superstructure | sag, slump, melt-through with drips, collapse over long fires; bright torn edges | doesn't burn, doesn't flow like lava |
| Steel superstructure | dish between frames, tear, far-wall blow-out, heat buckle, paint burn-off, heat tint | no melting/slumping |
| Hull | holes (existing), dishing, deck dome above internal blast, burn-off band; keel break (existing) | no melt, no sag, nothing comes off |

## 2. Forms
Blast thresholds at 1 EU (scale distances by EU^(1/3); 0.3 EU x0.67, 0.05 EU x0.37): detach light parts within 12 m; bend/dish within 20 m; scorch within 35 m.

- Lattice mast: fails low third, folds toward severed side; 0.5 s hesitation then 2.5-4 s accelerating fall; rests 70-110 deg from vertical, draped or hanging by cables; hinge legs creased.
- Enclosed mast: windward face dishes 0.3-0.8 m; 2-4 leeward panels out. Topple: lean 5-15 deg, hold 3-6 s, fall 4-6 s, ragged 1-2 m skirt.
- Stump: 1-3 m, jagged, plating curled out 30-60 deg, cables hanging 2-5 m.
- Antennas: pedestal survives; antenna tilts 20-45 deg or hangs by one trunnion; mesh reflectors fold on 1-2 creases; rotator stops within 1 s.
- Rails: 60-90 deg lean within 5 m, 20-40 deg at 5-10 m, 0 by 15 m; straight segments with kinks at stanchions (1.5-2 m); nearest 2-6 m missing, ends curl out; local displacement only (all rails are one mesh).
- Steel plating: pillows 0.6-0.8 m wide, 0.05-0.2 m deep (blast) / 0.02-0.08 (heat); far-wall panels hinged out 30-120 deg; deck dome 0.3-1 m over 6-10 m; heat buckle after ~3 min of fire, permanent.
- Aluminium slump (game minutes): 0-2 paint burns; 2-5 panels sag 0.1-0.4 m between frames; 5-10 melt-through 0.5-3 m with drooping lips, decks sag 0.5-1.5 m, drip runs and pools; 10+ collapse to 1-2 m above steel deck, steel items standing in it, grey-white slag. Top goes first; drapes over stiff supports.
- Radome: shatters in < 0.3 s into 6-12 curved shards 0.5-2 m. Boats: 5-20 m overboard or hanging bow-down; RHIB tubes burn away in ~1 min. Mount cook-off: 1-3 s jets and sparks.
- Overboard: anything outboard of the deck edge, mast tops, boats, rafts. On deck: inboard panels, lower mast sections, antenna pieces; they stay as wreckage.

## 3. Materials (tiling damaged set per base material, masked by blast distance / fire time, noise-broken edges)
| Surface | Albedo | Normal | Roughness/metal |
|---|---|---|---|
| Scorched paint | grey -> brown-yellow -> charcoal, patchy, streaked up | blisters 5-20 mm | 0.7-0.9 |
| Burnt-off paint on steel | dark mill scale, rust bloom, pale ash | flakes, pitting | 0.6-0.8, metal 0.6 |
| Soot | near-black, tongues 2-8 m up from openings | none | 0.95 |
| Torn steel edge | bright rim 5-30 mm, dark behind | burr | rim 0.3, metal 1 |
| Heat tint steel | grey scale -> blue-purple -> straw bands 0.1-0.4 m, subtle | none | 0.4-0.5 |
| Heated aluminium | chalk-white/pale grey oxide | softened edges | 0.7-0.85, metal 0.3 |
| Aluminium slag/drips | silver-grey, white crust, runs 0.02-0.1 m wide x 0.3-2 m | raised runs | 0.35/0.8, metal 0.8 |
| Charred composite | black-brown, pale fibre at breaks | frayed | 0.9 |
Emissive: dull orange-red only on metal still in the fire, fading 20-40 s after. Steel goes dark and rusty; aluminium pale and chalky.

## 4. Readability
Must read at 300-600 m: mast missing/folded/leaning (strongest cue); aluminium block slumped or blown open; funnel leaning; antenna stopped/tilted, radome gone; boats and rafts missing; scorch band >= 5 m with upward tongues; pale chalky burnt aluminium; deck dome >= 0.5 m. Close-up only: rail kinks, blistering, tint bands, drips, torn edges, hanging cables, pillowing, whip stubs. Silhouette states x1.2 for far view; Fine_* damage can be skipped when fine parts are hidden.

## 5. Debris
| Piece | Size | Launch | Tumble | Travel |
|---|---|---|---|---|
| Plate fragments | 0.3-2 m | 15-40 m/s | 1-3 rev/s | 30-120 m, mostly overboard |
| Rail sections | 2-6 m | 8-20 m/s | 0.5-1.5 rev/s | 10-40 m |
| Radome shards | 0.5-2 m | 10-25 m/s | 1-2 rev/s, flutter | 20-60 m |
| Whips/small fittings | < 1 m | 20-50 m/s | 3-6 rev/s | 40-150 m |
| Antenna / Mast_Head | 2-6 m | 3-10 m/s | 0.2-0.6 rev/s | 5-25 m, often onto deck |
| Boat/raft | 4-11 m | 5-12 m/s | 0.2-0.5 rev/s | 5-20 m overboard, floats |
| Toppled mast | 8-25 m | falls | about its hinge | within its own length |
1 EU: 15-30 pieces, ~70% overboard, 3-6 stay on deck; 57 mm: 2-4 small pieces. Stagger releases 0-0.4 s, heavy last and slowest. Splash 2-3x piece size, foam ring 3-5 s; steel sinks at once, boats/rafts/composite float and drift astern. Deck landing: at most one bounce, slide < 2 m, spark/dust puff. Fire collapse throws no debris.

## 6. Avoid
Rubbery bending (metal bends in straight segments with creases and stays bent); melting steel or drooping barrels; uniform blackening; everything flying at once or far parts reacting; clean cuts and round masks; parts vanishing; rigid toy topples; plastic bounces; lava aluminium; aluminium behaviour on steel ships; flat-colour burnt overlays.
