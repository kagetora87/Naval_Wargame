# Explosion effects: ship blast tiers, underwater blasts, water splashes

How the graded explosion family was built (December 2026), and how to extend or debug it. Graphics only:
nothing here touches the damage rules. `Blasts.Report` is unchanged, and `Explosion.Visual` never reports.

## Pieces

| What | Where |
|---|---|
| Spec (tiers S1-S5, U1-U3, W1-W3, sizes, timings, particle budgets, critic checklist) | `docs/specs/explosions_design_spec.md` |
| Look targets | `docs/reference/explosions/ref1..3` |
| Tiers and helpers | `weapons/BlastFx.cs`: `ShipBlastTier`, `UnderwaterBlastKind`, `SplashTier`, `SizeOf`, `TierForWarheadKg`, `SplashForCalibre`, `Splash`, `Column`, `Billow`, `Underwater`, `Sheet` |
| Ship blasts | `weapons/Explosion.cs`: `At(..., tier)` and `Visual(...)`; `TierExtras` adds blow-outs, mushroom, vent column, plates, secondaries, pressure ring, extra fires by tier |
| Water sprites | `weapons/fx/fx_water.gdshader` + `assets/effects/water_atlas.png` (`tools/fx/watergen.py`, needs scipy): velocity-aligned, eroding streaked sprites |
| Foam left on the sea | `weapons/fx/SeaFoam.cs`: drawn into the wake texture (R = foam, G = churn) |
| Review runs | `scenes/OceanTest.Blasts.cs` |

Picking a look: use `Explosion.At(world, at, dir, ship, warheadKg, tier: BlastFx.TierForWarheadKg(kg))` for a hit,
`BlastFx.Underwater(world, at, kind, size01)` for torpedoes and mines, and `GunFx.SeaSplash(world, at, BlastFx.SplashForCalibre(mm))` for misses.

## Runs (PC GPU only, through Remote Control in the capture folder)

`NSM_RUN=blast BLAST_PART=<part> <mono exe> --path . --fixed-fps 30 -- --capture-nsm <tag>`

Parts:
- `ship`: S1-S5 on the stopped frigate, with timed shots.
- `ladder`: all five tiers at once, from RTS height.
- `uw`: U2 under the keel, then U1, U3 and a missile bursting on the sea.
- `splash`: W1/W2/W3 salvos plus a raking missile sheet, and the foam they leave.
- `flicker`: 40 consecutive frames of a slow orbit past two big blasts.
- `fps`: real-time, no `--fixed-fps`. Frame time before, 0-3 s and 3-8 s after a worst-case scene. Use `BLAST_VIEW=rts|close`.

Images reach the cloud thread through the orphan branch `captures/blasts` (`blasts/<round>/`), pushed with a
temporary index. A thread that has started Remote Control loses its folder tools, so pushing is the only route.

## What made water read as water

- Thin, streaked, velocity-aligned sprites, with an erosion threshold that rises with age, so columns break into
  fingers and drops instead of round puffs.
- Drag plus gravity. `V0ForApex` gives the launch speed for a wanted apex height. Fall-back is thrown outward
  (`radial`) with wind, never a straight vertical rain.
- For underwater blasts, a white lit billow mass (`Billow`) fills only the lower part of each jet, so the streaked
  jets and the crown stand clear above it. It falls back by about 4 s.
- Foam goes into the wake texture's R. Keep G (churn) faint: the ocean turns churn above ~0.2 into solid white
  water, and a filled disc of it reads as a flat white plate.

## Fireball

- The flipbook cools by frame 16, so the temperature sat near 0.5 and read as flat salmon-orange. Fixed with:
  - `flame_hold` (holds the hot frames);
  - `core_boost` 0.85 at the sprite centre while young;
  - soot below t 0.3, so dying flame goes black, not red;
  - emission 0.95t² + 3t⁶. Lower powers leave the mid flame unlit and flat.
- Fire glow inside smoke (`Emission` on smoke specs) stays low and core-only (EmissionCore ~0.9). Otherwise it
  shows as flat red patches in the black cloud.

## Debugging flicker or popping (the smoke flicker hunt)

Symptom: single smoke puffs vanished or appeared for exactly one frame.

Cause: the atlas frame index went to the fragment shader as a smooth (interpolated) varying. On NVIDIA it could
land a hair off the integer, so the sprite sampled the edge of the neighbouring cell for a frame.

Fix: `varying flat float v_frame` and `round()`. This was done in fx_smoke, fx_water and fx_chaff.

**Rule: any per-particle integer passed vertex→fragment is `flat` and rounded.**

What did not matter (A/B, no change):
- draw order (Lifetime, Index, ViewDepth);
- Interpolate;
- FixedFps 30 vs every frame;
- `SortingUseAabbCenter`;
- spinning parent nodes;
- off-screen culling, since blasts play on out of view.

Method that found it:
1. Measure pops as 1-frame spikes. A pixel brighter (or darker) than both its neighbouring frames by more than 20
   levels, opened twice, with blobs over 800 px counted. Python is in the thread history; the base rate was 17-34
   frames out of 40.
2. `FX_DEBUG_TINT=1` tints smoke by emitter type, and `=2` gives each emitter its own hue. The log gets
   `fx-burst`/`fx-free` lines with frame numbers.
3. One switch per run. Blasts are random, so compare counts, not single frames.

## FPS (RTX 4060 laptop, editor binary, worst-case scene: Massive + U2 + 4 heavy splashes)

| View | Before | 0-3 s | 3-8 s |
|---|---|---|---|
| RTS | 12.1 ms | 20.3 ms | 23.2 ms |
| Close | 12.9 ms | 21.2 ms | 21.2 ms |

There is one ~330 ms hitch when the effects first appear, likely pipeline or shader compile on first use. A
pre-warm of the water, fireball and smoke materials at scene load would remove it.

## Six-way-lit simulated smoke (tools/fx/smoke6, fx_smoke6.gdshader)

- `blender -b -P tools/fx/smoke6/smoke6.py -- --res 128 --cell 256 --samples 64 --gpu` on the PC (Mantaflow does not run in the cloud pip `bpy`; `--fake` tests the render and packing only). Two simulated variants of several uneven burst lobes, a low-res calibration pre-pass that sets framing and density, three Cycles passes (R/G/B suns right/top/front, left/bottom/back, flame emission), packed into two 8x8 atlases (frames 0-31 variant 0, 32-63 variant 1). `--skip-bake` re-renders from the cached sims in %TEMP%\smoke6 (~3.5 min); a full bake is ~13 min on the RTX 4060.
- Lessons, each measured: white scattering made all six maps equal (flat smoke) -> soot albedo 0.35; anisotropy 0.25 made back-lit twice front-lit -> 0; un-premultiplying thin rims made glow halos -> alpha floors; one source sphere made identical balls -> several lobes + random mirror per particle. Check the six maps' means inside the puff (front should be brightest).
- Game: `Spec.SixWay` on Massive smoke emitters, `FX_SIXWAY=0` old atlas; `BLAST_PART=sixway` captures one mode per launch.

## Big-blast stall (b14-b20)

`BLAST_PART=stall` times each blast part alone; `FX_PROFILE=1` prints per-step main-thread ms. Causes found: every hull hole compiled three stencil shaders for a new ref (refs now pooled to 8 and compiled at scene start by FxPrewarm), and the scorch sheet's ~1,500 rays (prepared meshes, spread over frames). Massive worst frame ~290 ms -> 62-105 ms.

## Frame hitches and flicker (2026-12-09)
- Hitch hunting: `FX_PROFILE=1` plus `BLAST_PART=fps` logs `blast-spike` lines with GC counts and pauses, new emitters by name (`weapons/fx/FrameProbe.cs`) and viewport cpu/gpu. Bisect a burst with `FX_SKIP=light,flash,ring,frags,plates,hole,extras`. Run 4-6 times; the spread between runs is large.
- Finding: the Massive start-frame cost (100-165 ms) was the sum of everything it started in one frame, not one part. Pooling emitters did not help. Fix: Heavy+ bursts start their parts over 4 frames (`FX_STAGGER=0` = old); the hole entry point is carried with the moving hull.
- Debris flicker through smoke: additive Spark/Glow draw after smoke (RenderPriority 3, `FX_GLOW_TOP=0` = old). Test `BLAST_PART=fragflicker FRAG_START=<s>` saves 60 frames in a row; count A->B->A pixel pops above the horizon (spread between identical runs ~20%).
- Smoke hybrid: fx_smoke6 puts the old atlas's puff shapes, creases and lobe normals under the six-way light (`FX_SIX_DETAIL=0` = pure six-way, which flickers more at the edges against sky).
