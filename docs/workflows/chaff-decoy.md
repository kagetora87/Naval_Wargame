# Chaff decoy (seduction cloud)

Use for any soft-kill decoy that lures a missile seeker away (first used for the LCS 2's chaff from its two fixed
six-tube launchers). Spec: `docs/specs/chaff_design_spec.md`. Builds on [missile-effects.md](missile-effects.md)
(particle system, captures) and the threat/defence framework in `weapons/Threats.cs` (see point-defence).

## Files

| Path | What |
|---|---|
| `weapons/ChaffSettings.cs`, `weapons/chaff_settings.tres` | every tuning number (trigger ranges, seeker types fooled, seduction chance, muzzle speed, burst height, bloom, hang time, cloud size, sink, far readability boost) |
| `weapons/NsmSettings.cs`, `weapons/nsm_settings.tres` | NSM seeker type (free text) and max range |
| `weapons/Threats.cs` | `IThreat.SeekerType` (the seeker-type hook), `IThreat.Seduce`, `IDecoy` |
| `weapons/ChaffLauncher.cs` | `ChaffLauncher` (IDefence, doctrine hook, tube choice, firing, seduction rolls), `ChaffRound` (cartridge on an exact ballistic arc), `ChaffSfx`, `ChaffDoctrine` |
| `weapons/ChaffCloud.cs` | burst flash and smoke, fibre streaks, haze wisps, fibre glints, drift/sink/thinning, fly-through wake |
| `weapons/fx/fx_chaff.gdshader` | glint draw shader: tumbling fibre axis, flash when square to the sun/eye half-vector |
| `weapons/fx/fx_smoke.gdshader` | `far_boost` (opacity boost with distance, default 1 = off) |
| `tools/fx/chaffgen.py` | `assets/effects/chaff_haze.png` (torn wisps, smoke-atlas layout, 2x2) and `chaff_glint.png` (needle glints) |
| `tools/blender/chaff/` | cartridge model (`build_chaff_round.py`) and `render_check.py` |
| `scenes/OceanTest.Chaff.cs` | F12 (own SeaRAM on/off), F11 also switches target chaff; `--capture-chaff` runs |
| `weapons/Missile.cs` | lure states: Lured (steer at the cloud centre), Through (straight on), Ditching (fuel out: nose over, plain splash) |

## Model naming

Launcher X (`Chaff_S`, `Chaff_P`): muzzle empties `X_Muzzle_N`, loaded cartridges `X_Round_N` (hidden once
fired). Firing axis = round -> muzzle. Works on any ship model with these names.

## Steps

1. **Spec** by a Fable 5.2 subagent from the ask (timings are estimates, all exposed as settings).
2. **Textures**: `python3 tools/fx/chaffgen.py`; **model**: `python3 tools/blender/chaff/build_chaff_round.py`
   (`pip install bpy`), check with `render_check.py out.png`. Set the new `.import` files to BC7.
3. **Logic, headless** (~2 min): `CHAFF_RUN=logic NSM_NOLAND=1 TRIALS=3 godot --headless --path . --fixed-fps 30 -- --capture-chaff <tag>`
   prints lured / ship hits / ditched, closest pass to the ship and splash distance for slow, fast and an
   unaffected seeker. `CHAFF_RUN=path` writes `captures/<tag>_{slow,fast}_path.csv`.
4. **Look captures** (`--fixed-fps 30`): `CHAFF_RUN=launch` (tube, round at 15 m, arc and burst at 300 m),
   `cloud` (bloom at 80 m, 300 m with and against the sun, inside at 40 m, 800 m, 1500 m, thinning at 22/27/31 s),
   `seduce` (lure from 1.9 km, turn from above, approach, fly-through, wake, run-out, splash; `CHAFF_FAST_MISSILE=1`
   for supersonic). `SHOTS=a,b` limits a run. In the cloud only short sets fit the 2-minute limit
   (cloud a-f at 640x360); the full seduce run needs the PC GPU.
5. **Critics, PC pictures, FPS** as in missile-effects.md.

## Lessons

- `_Ready` runs inside `AddChild`: give a spawned effect node its `Position`/`Transform` in the initializer,
  or every effect it makes in `_Ready` appears at the world origin (the first cloud renders were empty sea).
- The tubes are fixed on the beam, so "behind the ship" comes from the ship sailing on while the cloud stops in
  the air. The "appropriate angle" is picked by predicting each loaded tube's cloud and the threat's straight line
  through it, and keeping the tube that leaves the ship furthest from that line.
- A real-size cloud is a few pixels from RTS height; readability needs a deliberate boost (settings `FarBoost`).
- Integrate a short ballistic arc exactly (p0 + v0 t - g t^2/2): Euler drift put bursts 4 m low.
- Sprites on a 2x2 atlas (`chaff_haze.png`) must set `atlas_grid` 2 on every material that uses it; the smoke
  shader's default of 4 shows a quarter of each wisp with straight cut edges ("semi-transparent squares").
- Thin wisp textures need alpha falling to exactly zero before the tile edge (tools/fx/chaffgen.py radial window).
- Tiny additive sprites: no mipmaps (an averaged thin needle samples near black), and thin them out with distance
  once they hit their minimum on-screen size (fx_chaff `keep_dist`), or a far cloud adds up to one white star.
- Thin lit veils: give them a self-lit floor (`HazeGlowFloor`) so the shadow side never reads as a dark smudge, and
  forward scatter toward the sun (`HazeSunScatter`) so they still show against the sea's sun glitter.
- The cloud renderer cannot fit even two cloud shots in 2 minutes on a slow day; check look fixes on the PC
  (`SHOTS=d,g,h CHAFF_RUN=cloud` takes ~20 s there).
- Seeker model (added 2026-12-03 on Takeru's ask): each missile fixes an expected target point at launch, flies
  there blind and switches its seeker on within `SeekerOnDistance` of it; the seeker sees only inside
  `SeekerConeWidth` (full width) and `SeekerRange` (NsmSettings). It locks the ship, or is lured by a cloud, only
  when it sees it. A cloud lures at full chance until `EffectiveTime`, fading to zero at `FadeOutTime`
  (ChaffSettings); it stays visible to `HangTime`, and the ship re-fires after `FadeOutTime`. Test overrides:
  `CHAFF_SEEKER_ON`, `CHAFF_SEEKER_CONE`, `CHAFF_EFFECTIVE=<full>,<zero>` with `CHAFF_RUN=logic`.
