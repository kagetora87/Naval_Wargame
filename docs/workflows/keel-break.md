# Keel break (hull bending from an under-keel blast)

Use when a ship must bend, hog, sag or break at runtime without new modelling: the keel snapped by a torpedo or
mine under the hull, and any later "broken back" or hull-flex effect. Graphics only; damage rules are separate.

Code: `ships/KeelBreak.cs`, numbers in `ships/keel_break_settings.tres` (`KeelBreakSettings`, Tuning screen).
Spec: `docs/specs/keel_break_design_spec.md` (Fable, from SINKEX/Cheonan sources). Hooks: `Torpedo.Detonate`
(surface ship) calls `KeelBreak.Start(target, hitPos, 1)`, the torpedo's lock-on calls `KeelBreak.Prewarm`,
`MineField.DetonateInfluenceMine` calls `Start(victim, pos, 0.7)`.

## How the hull bends (works on every ship)

1. `Ship.Visual` is the node holding the model. `KeelBreak` walks it:
   - every plain `MeshInstance3D` (exact type, no skin, no blend shapes) gets a skinned copy of its mesh and its
     own `Skeleton3D` child ("KeelSkel") at identity, so skeleton space = mesh space whatever Godot's skinning
     convention is;
   - other visuals (decals, particles, lights, skinned crew skeletons) and small add-ons of their own type
     (impact holes, fires: anything spanning less than two station gaps along the hull) **follow** their half
     rigidly: their transform is set each frame from their rest transform; if their own code moves them, the new
     value becomes their rest;
   - plain `Node3D` containers are walked into; a rescan every 0.5 s picks up holes and fires added later.
2. Bones are **stations** every `BlendLength` m along the hull (not two halves), each vertex weighted between its
   two nearest stations. So meshes can be skinned before the hit point is known (prewarm), the break can fall
   anywhere, and the kink spreads over one station gap (4-6 m reads as a snap, longer reads as rubber).
3. Each frame the motion gives two transforms in visual space (stern half, bow half: lift, then rotation about a
   pivot at the break that slides from keel height (hog, gap opens at deck) to deck height (sag), roll, per-half
   yaw). Each bone gets `M^-1 * D * M` with M = mesh-to-visual, so turrets the rig turns stay correct.
4. Cost: skinning the 054B's 108 meshes (67k verts) takes ~100 ms in one frame, so a homing torpedo prewarms its
   locked ship at 2.5 ms a frame; a mine (no warning) pays it in the hit frame under the eruption. Skinned copies
   lose import LODs: fine for one ship at a time.

## Motion (all in the settings file, values for 140 m, scaled by 140/L)

Shock jolt 0.2 m; lift 3 m with 3.5 deg hog per half by 0.6 s; hang 0.3 s; gravity fall to 1.5 m below with
the hog flipping to 3 deg sag; damped whip (200/L Hz); flooding sag to 8 deg per half and 8.5 m settle over
35 s (ease-in), halves unequal (Asymmetry), roll and yaw after the slam. Hulls over `BreakMaxLength` only lift,
hog and whip. Torn openings (hole system, tall, cold, no fire) appear on both sides at the peak, one per frame;
they are children of the hull mesh, made from its rest shape, and follow the half they sit in.

## Water

Shedding curtain off the lifted sides with a foam fringe, slaps off the hull at bow and stern as the ends dip,
slam fans flung out along midships plus soft mist (not billows: those read as popcorn), foam rings, then the
boil: a foam patch on the break, many low scattered upwellings (one big billow reads as a cotton ball), a grey
plume from the gap chained in 6 s bursts (an `F.Spec.EmitTime` burst cannot outlast its particles' life), and
foam spreading along the sunken span as the deck goes awash.

## Runs

- `NSM_RUN=blast BLAST_PART=keel -- --capture-nsm <tag>` (`--fixed-fps 30`): stopped 054B, prewarm 2 s, then
  shots at 0.1-6 s (quarter `q`, profile `p`, RTS `r` at 0.6/6 s) and 20/45 s; `SHOTS=` filters by letter.
- `KEEL_COLUMN=0`: no eruption column, to judge the hull alone. `KEEL_PREWARM=0`: mine-style (all in the hit frame).
- `KEEL_FPS=1`: no shots; logs `keel-fps` avg/p95/worst real frame times before, 0-3, 3-10 and 10-20 s after.
- `FX_PROFILE=1` logs the hole build costs; `KeelBreak:` log line gives meshes, verts, stations, hit-frame ms.
- PC rounds through Remote Control in the capture folder (`pc-capture-permissions.md`), pull with folder access.

## Lessons

- Critics: make the ends drooping and the gap readable, never mirror the halves, keep the deep V from flooding
  (tens of seconds), not instant.
- The turquoise patches where a hull sits just under the surface come from the ocean shader's refraction of the
  hull through thin water (pre-existing, every ship); foam over the awash span hides most of it.
