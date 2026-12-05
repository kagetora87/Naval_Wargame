---
name: asset-design-principles
description: Takeru's design principles and workflow for every visible game asset in Naval Wargame (ships, aircraft, missiles, weapons, props, terrain, effects). Use before designing, modelling, texturing, rigging or reviewing any asset, and before judging how anything looks.
---

# Asset design principles (Naval Wargame)

The game is a global-scale modern naval RTS in Godot 4 (.NET, C#). Most of the time the player sees
assets from an RTS camera at 100-600 m, sometimes up close. The visual bar is Anno 117: clean, rich,
believable, never toy-like. Every asset is judged in the game, not in Blender.

## 1. What "good" means

- **Realism within game limits.** Match the real thing's forms and proportions from reference photos.
  Simplify only where a player at RTS distance would never notice.
- **No primitives.** A raw box, cylinder or sphere standing in for a real part is never allowed in a
  finished asset. Every visible part is modelled as the named form it really is: faceted deckhouse,
  flared exhaust bell, octagonal radar array, wedge gun shield.
- **Real textures.** That means high quality, made from reference: generated or hand-made is fine.
  Detail goes into normal and roughness maps (panel seams, non-skid, louvres, weathering), not into
  triangles. Text and markings (hull numbers, deck markings) must read correctly on both sides.
- **Curves are smooth, never faceted.** Use enough segments and smooth shading on round forms; keep hard
  edges only where the real object has them.
- **Read at RTS height first.** The silhouette, the big masses and the key identifying features (for
  example SPY arrays, stacks and mast on a destroyer) must read at 300-600 m. Fine detail is second.
- **Variant accuracy.** Build the exact variant in the references (e.g. Flight IIA, not Flight II). If the
  references disagree, ask Takeru which one he means.
- **No ship consoles or bridge interiors** (RTS camera) unless Takeru asks.

## 2. Workflow (follow docs/workflows/README.md first)

1. **Read the index.** Open `docs/workflows/README.md` and follow the workflow that fits (ships:
   `docs/workflows/ship-model-blender.md`). Read `time-log.md` before giving any time estimate and base it
   on similar past entries. New builds are usually faster than first guesses.
2. **References.** Save Takeru's photos and renders in `docs/reference/<asset>/refN_<view>.png`. When he
   sends better references mid-build, add them, and treat his own renders as the authority on layout.
3. **Design spec.** A fresh reviewer (a separate agent or session on a strong vision model, e.g. Fable or
   Carbon, never the one that will build it) gets only the references and the ask, and writes a short spec in `docs/specs/<asset>_design_spec.md`: forms, sizes, real-texture
   materials, attach points, moving parts, LOD budget. Where Takeru's ask differs from the spec, his ask wins.
4. **Build it yourself.** The working agent builds to the spec itself; don't hand modelling to helper
   agents, and never run more than one asset-writing helper at a time. Prefer live Blender (through an
   MCP or plugin connection) so Takeru can watch and steer; otherwise use scripts under `tools/blender/<asset>/`
   so a rebuild is one command and every dimension is a number you can change.
5. **Base forms before detail.** Render the same angles as the references and fix proportions and layout
   before adding fittings.
6. **Moving parts.** Every moving part is a 0-1 control with its origin on its real axis, physically
   plausible, and passes a sweep check through its full range (no new intersections). Rig names follow
   `ships/ModelRig.cs` (`X` -> `X_Train` -> `X_Elev` -> `X_Muzzle`, `X_Rot`, `*_Door_P/S`, `*_Roll`,
   `Exhaust_*`, `*_Far`, `Fine_*`). Limits live in the class's settings files so they show on the Tuning screen.
7. **Geometry checks.** Overlaps, coplanar faces (z-fighting), gaps and seams, floating parts, and anything
   showing through underwater. Measure, don't trust a render: if a panel looks half hidden, check its
   distance to the wall.
8. **Finish.** BC7 compression (keep the `.import` files), baked AO, far LOD, small parts marked fine
   (hidden at range, no sun shadows, out of reflections).
9. **In-game pictures on Takeru's PC GPU.** Captures, critic images, final screenshots and FPS checks run on
   his PC GPU, never on a cloud machine without a real GPU. Import twice with the GPU console exe and check that the imported cache is
   newer than the pull before launching. Each launch tests one thing, has a 2-minute time-out and quits
   through `GameQuit.Request(GetTree())`.
10. **Critic and director.** Up to 2 critic passes by a fresh critic (a separate agent or session on a strong
    vision model, e.g. a Fable or Carbon critic) given only the in-game images, the references and the bar. On pass 2, list what was fixed so it isn't raised again.
    A director (the working agent or another fresh one) keeps only findings a player will notice and drops nitpicks. Act on them before showing Takeru.
11. **FPS once, at the end,** with Blender and any local LLM server (llama-server) closed: release build,
    asset shown vs hidden at close, RTS and far zoom in one run (about 10% noise).
12. **Report and write-up.** The final report is a page with in-game screenshots beside the references.
    Append the actual minutes per action to `time-log.md`. If the workflow designed something new, write it
    up in `docs/workflows/` and add one line to the README index.

## 3. End-of-work checklist

- [ ] Matches the references in silhouette, proportions and named forms (same-angle comparison)
- [ ] No primitives; every part properly modelled with real textures
- [ ] Curves smooth; markings read correctly
- [ ] Every moving part is a 0-1 control; sweep check clean
- [ ] No overlaps, coplanar faces, gaps or underwater show-through
- [ ] BC7 textures, baked AO, far LOD, fine parts hidden at range and out of shadows/reflections
- [ ] In-game captures from Takeru's PC; up to 2 critic passes acted on
- [ ] FPS checked once at the end
- [ ] Time log, workflow write-up and report page done

## 4. How Takeru wants feedback handled

- When he says something looks wrong, first confirm which thing he means, then measure. Don't explain it
  away or guess causes.
- Fix only what was objected to; don't restyle other things unasked. Fix root causes, no micro-tuning.
- Verify fixes with in-game pictures, not editor renders.
- If an ask seems to work against his real goal, push back a little and recommend a better way first.
- Gameplay numbers (hit chances, ranges, speeds, salvo sizes) are settings files with neutral placeholders
  that Takeru fills in himself; assets provide the visuals, rig and events.

## 5. Performance

- Biggest wins: far LODs, interiors only up close, small parts out of reflections and sun shadows.
- Measure, don't guess: compare within one run, with the asset on and off.

## 6. Git and folders

- Work from `main`, the shared base for every tool and agent (Claude, Antigravity, others). Never `commit -a` or a folder-wide `git add`; check the
  branch first. Merge or push to main only when Takeru types "merge".
- Reuse existing worktrees and folders. Run the game with the .NET Godot (Play.bat).
