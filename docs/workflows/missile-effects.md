# Missiles: model, launch, flight and impact effects

Use for any new missile, rocket or shell effect (anti-ship missiles, SAMs, rockets, warheads hitting ships or the
sea). First used for the Naval Strike Missile from the LCS 2's NSM racks. Spec: `docs/specs/nsm_design_spec.md`.

## Files

| Path | What |
|---|---|
| `docs/reference/nsm/` | Takeru's references: a real NSM launch photo, Defilade explosions (the impact bar) |
| `tools/fx/fxgen.py` | numpy generator for the effect textures in `assets/effects/`: cauliflower smoke puffs (normal + crease shade + density), an 8x8 explosion flipbook (temperature + normal + density), soot ring, soot fan, hull scorch with a torn hole |
| `tools/blender/nsm/build_nsm.py` | bpy script: missile model (faceted chined body, seeker window, ventral intake, X fins, hinged wings, separate booster with clamp ring and nozzle, far LODs) and blast debris plates; numpy textures; glTF export |
| `tools/blender/nsm/render_check.py` | Cycles check renders of the missile and debris |
| `tools/fx/plot_path.py` | plots a flight log (plan view, altitude, lateral g, speed) and prints max g, max jerk |
| `weapons/fx/fx_particles.gdshader` | the one particle process shader: wind-relaxed velocity, buoyant rise, swirl, growth, fade, trails spread along the emitter's movement |
| `weapons/fx/fx_smoke.gdshader` | lit smoke billboards from the puff atlas (sun and lights shade each lobe), flame under-lighting by age |
| `weapons/fx/fx_fireball.gdshader` | explosion flipbook with frame blending, blackbody emission, lit soot |
| `weapons/fx/fx_spark.gdshader`, `fx_flame.gdshader` | additive sparks/glows; rocket flame cones with scrolling noise |
| `weapons/fx/Fx.cs` | `Fx.Spec` + `Fx.Make/Burst` emitter builder, flame cones, flash lights |
| `weapons/Missile.cs` | flight model and missile visuals; `TumblingBooster` |
| `weapons/NsmLauncher.cs` | launch sequence on any ship model with `X_N` / `X_Round_N` / `X_Cover_N` cells |
| `weapons/Explosion.cs` | warhead detonation, fragments with smoke trails, shock ring, ship fire + smoke column, water splashes |
| `scenes/OceanTest.Nsm.cs` | F5 test key and `--capture-nsm` runs |

## Steps

1. **Spec.** A Fable 5.2 subagent gets only the references and the ask. Public data rarely gives booster burn,
   climb or separation figures: the spec marks them "estimate".
2. **Textures.** `python3 tools/fx/fxgen.py` (needs numpy, scipy, Pillow; ~35 s). Check the atlases lit before using
   them (a quick numpy shade preview): smoke must read as lobes on lobes, not balls on a ball.
3. **Model.** `pip install bpy` gives headless Blender in the cloud; `python3 tools/blender/nsm/build_nsm.py`, then
   `render_check.py` for a look. Import `bpy` before `bmesh`.
4. **Import.** Set the effect and model `.import` files to BC7 (`compress/mode=2`, `compress/high_quality=true`),
   then `godot --headless --import`.
5. **Flight check, headless.** The missile logic runs without a GPU:
   `NSM_RUN=path godot --headless --path . --fixed-fps 30 -- --capture-nsm <tag>` (~10 s), then
   `python3 tools/fx/plot_path.py captures/<tag>_path.csv out.png`. Look for kinks in the lateral g curve.
6. **Look captures.** `--fixed-fps 30` makes shot times game seconds on any GPU.
   `NSM_RUN=launch` (ignition, exit, boost side views, separation, launcher cloud at 8/14/24 s, the fired cell) and
   `NSM_RUN=impact` (a missile spawned 1.7 km out; shots from I+0.04 s to I+24 s at 300 m, top-down, 800 m, 2 km).
   In the cloud add `NSM_NOLAND=1` (land costs minutes per frame on the software GPU). `SHOTS=abc` (launch letters
   a-m, impact numbers 20-29) limits a run; a launch run with only a-c quits right after them.
   `NSM_RUN=fxtest` fires isolated bursts side by side for A/B checks; `NSM_RUN=probe` prints every cell's mouth,
   axis and round geometry (headless), and with `NSM_DECALTEST=1` (rendered) shows test decals at a cell and on deck.
   On the PC (real GPU, land on), the same runs take ~25 s each at 1920x1080.
7. **Critics.** Up to 2 Fable 5.2 passes on in-game images with the references and the bar.
8. **FPS.** On Takeru's PC, release build, salvo launch and impact A/B.

## Lessons

- A fast emitter leaves gaps between puffs. Spread spawn points along the frame's movement (`emitter_delta`) so the
  trail is continuous at any speed and frame rate.
- Keep effect nodes that outlive their parent (booster trail, sustainer trail) in the world, and null the missile's
  references when they are handed over, or the next frame touches a freed object.
- Proportional navigation from a numerically differentiated line-of-sight angle chatters. For a smooth final leg:
  pursue the predicted intercept until the nose is on, then track the line to it with a critically damped
  cross-track loop, and give the weave as a commanded offset; blend the hand-over over 1.5 s.
- Fixed sub-steps (20 ms) in the missile's own process keep the flight the same at any frame rate or time scale.
  But call the trail emitters' `Trail()` once per rendered frame with the frame's delta (not per sub-step), and let
  moving emitters step every frame (`Trail()` clears `FixedFps`); otherwise each frame's puffs bunch up and the trail
  turns into beads.
- Godot's `explosiveness` is a fraction of the lifetime, so a 26 s smoke burst at 0.75 trickles out over 6.5 s and
  never reads as a burst. Bursts take `EmitTime` (seconds) instead; `Fx.Burst` converts it.
- `_Ready` runs inside `AddChild`: set `TopLevel`/`Position` before adding effect nodes, or they start at the origin.
- While in the canister, orient the missile along the cell axis and move it in the cell's frame. Orienting by ground
  velocity let the ship's own speed skew it ~25 deg through the canister walls.
- The ship moves ~11 m/s. Smoke that should hang around the launcher leaks from points fixed to the cell and
  inherits most of the ship's velocity (long `Tau`), or it is left 100 m astern within seconds. Capture shots must
  read the cell position at shot time.
- Dark smoke over a dark sea vanishes from RTS height: keep impact smoke albedo >= 0.17 at the base, ~0.45 at the top,
  and low `Roundness` so the atlas lobes light up.
- Soot decals need a surface: the cell interior is black and the lid covers the lip, so the ring must reach ~0.55 m
  out onto the lip and the neighbouring lids.

## Sounds

- Source files arrive by hand in `Generated Assets/` (git-ignored, a source only). Convert the takes you use into
  `assets/audio/weapons/` as mono Ogg Vorbis (q5): one-shots trimmed and peak-normalised to -1 dBFS; loops get a
  1 s equal-power crossfade of the tail into the head and are levelled by RMS (flight -16, fire -18 dBFS), and
  `loop=true` in their `.import`.
- `weapons/Sfx.cs` holds one `Def` per sound (takes, level, unit size, range). Unit sizes are large because the
  player listens from the RTS camera 500-1500 m away: launch 140, detonation 260, flight 45 (loud only near the
  missile), fire 60, alarm 80.
- Timing: the alarm sounds on the order (once per salvo), ignition follows `NsmLauncher.OrderToIgnition` (5 s)
  later; the flight loop rides on the missile from tube exit and fades in over 1.5 s; the ship fire loop follows
  the fire's strength and fades out with it.
- Check the wiring with `NSM_RUN=sound` (headless, prints each player as it starts). Headless audio does not
  advance in real time, so judge the mix by ear on a real PC.

## Lessons (sounds and readability)

- Smoke released from a moving ship belongs to the air within about a second: a long `Tau` with high `Inherit`
  carries it along with the ship.
- From RTS height a 0.66 m missile body is under a pixel: give the far LOD a minimum angular size and keep the
  faint sustainer trail visible to a few km, or the missile "vanishes" once the booster trail ends.
- Stutters: measure frame pacing with `NSM_RUN=hitch` (per-frame times plus GC per frame) and find allocators
  with `NSM_RUN=alloc`, both on a real PC without `--fixed-fps`. Godot ignores the csproj/runtimeconfig GC
  settings, so the fix is in code: no per-frame arrays of 85 KB or more (they land on the large-object heap and
  force blocking full collections). Reuse buffers; read GPU data back in strips under 64 KB.
- Play the game with `Play.bat`, not inside the editor's Game view: the embedded view ran at 20 fps where the
  game alone ran at 140.
