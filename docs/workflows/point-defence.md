# Ship defences: threat list, doctrine hook, point-defence interceptor

Use for any system that reacts to incoming projectiles: hard-kill missiles (the LCS 2's SeaRAM mount, first user),
and later chaff, guns or jammers. Effects follow [missile-effects.md](missile-effects.md); this page covers the
parts that are new. Spec: `docs/specs/searam_design_spec.md`.

## Files

| Path | What |
|---|---|
| `weapons/Threats.cs` | `IThreat` (anything in flight that can be reacted to), `ThreatPicture` (per-ship list of incoming `Track`s, nearest arrival first), `IDefence`, `DefenceOrder`, the `DoctrineHook` delegate |
| `weapons/Missile.Threat.cs` | makes `Missile` an `IThreat` (registers itself, `Destroy()` when shot down) without touching `Missile.cs` |
| `weapons/PointDefence.cs` | `PointDefenceLauncher` (slews a mount, fires salvoes from cells, empty sooted cells, `Reload()`), `PointDefenceDoctrine.Default` |
| `weapons/Interceptor.cs` | interceptor flight, hit roll, fuze; `InterceptFx` (kill airburst, self-destruct puff, sounds) |
| `tools/blender/ram/build_ram.py` | bpy script: interceptor model and textures (`assets/weapons/ram/`) |
| `tools/blender/bpy_cli.py` | lets the ship build scripts run in the cloud with the `bpy` pip module (`BLENDER="python3 ../bpy_cli.py" sh build.sh`) |
| `scenes/OceanTest.Ram.cs` | F9/F10/F11 test keys and `--capture-ram` runs |

## How the pieces fit

1. Every projectile implements `IThreat` and calls `ThreatPicture.Register` / `Unregister`.
2. `ThreatPicture.For(ship)` gives that ship's picture. `Tracks` holds what is aimed at the ship (or would pass
   within `DangerRadius`), with range, closing speed, time to go, speed class (`Fast` = 340 m/s or more) and seeker
   kind. `Track.Committed` / `Resolved` / `LastResponse` are shared bookkeeping so defences do not double up.
3. A defence implements `IDefence` and owns a `DoctrineHook`: `DefenceOrder Hook(Track, IDefence)`. Each frame it
   asks the hook about every track and acts on the first order with `Rounds > 0`. Swap the hook to change
   behaviour (`launcher.Doctrine = PointDefenceDoctrine.HoldFire`, or your own function).
4. Game numbers live on the launcher: `PkSlow` 0.95, `PkFast` 0.80, `MinRange`, `MaxRange`, `SalvoInterval`.
   `PointDefenceDoctrine.SalvoFor(pk)` gives 2 at 0.9 or better, else 3.

A new decoy (chaff) is one class: implement `IDefence`, read `ThreatPicture.For(ship).Tracks`, filter on
`track.Seeker == SeekerKind.Radar`, time the puff from `track.TimeToGo`, and note it in `track.LastResponse`.

## Model conventions for a celled, slewable launcher

Mount `X` with `X_Train` / `X_Elev` (ModelRig), and under `X_Elev`: `X_NN` mouth empties, `X_Round_NN` (the
visible round, hidden when fired), `X_Cover_NN` (hinged at the top edge), `X_Muzzle` (aim point). Numbers may be
zero-padded or not. Cut the tube bores for real (boolean) so an empty cell has depth.

## Checks

- **Numbers, headless** (~1 min): `RAM_RUN=logic TRIALS=40 godot --headless --path . --fixed-fps 30 -- --capture-ram x`
  prints, per speed class, the hit chance per resolved round, first-salvo sizes and leakers.
- **Looks**: `RAM_RUN=launch|intercept|miss|salvo` with `--capture-ram <tag>` (and `--fixed-fps 30`); `SHOTS=01,02`
  limits a run. In the cloud add `NSM_NOLAND=1`.
- **Sound wiring**: `RAM_RUN=sound` (headless).
- **Burst alone** (fastest look loop): `RAM_RUN=burst DIST=1000` fires the kill airburst and a self-destruct puff
  side by side with no flight to wait for, shots from I+0.04 to I+11 at the given camera distance.
- **FPS** (PC, no `--fixed-fps`): `RAM_RUN=fps` prints frame ms idle, during a four-threat defence, and idle again.
- Test runs force the hit roll with `launcher.RollOverride` (1 or 0). Do not set `PkSlow`/`PkFast` for that: the
  doctrine sizes the salvo from them, so a forced 1.0 turns the fast-threat salvo of 3 into 2.

## Lessons

- **Size effects for the RTS camera, not for the spec sheet.** Small effects (a 0.15 m trail, a 4 m airburst) at
  real size are 1-5 px from 800-1000 m and vanish in sun glitter. Give every part an on-screen floor through
  `Spec.MinAngle` (radians; at 1080p and 45 deg fov, 0.001 rad is 1.3 px): trail 0.0026 (3-4 px) at opacity 0.5,
  kill flash 0.045, fireball 0.018, puff 0.014. Up close the real sizes still apply.
- Additive cards (flashes, glows, sparks) need `fog_disabled`: distance fog is added over the whole quad and shows as
  a pale square around every far flash. It only shows on the real GPU at 1-2.5 km, not in close shots.
- Do not let the capture script change the render scale on the PC (the 10% between-shot speed-up is cloud only):
  the window looks broken to anyone watching.
- Remote Control requests are checked on the PC: word them as game screenshot / frame-rate tasks, and a push from the
  PC needs Takeru to type the word in the thread himself (pictures come back on the `terrain-captures` branch,
  built with a temporary index so the working folder is untouched).
- Smoke that must read over open sea from above has to be light grey (albedo 0.45-0.8). A dark grey puff
  (0.26-0.55) could not be told from the water at 1000 m.
- A trail on something fast needs a particle budget of about 3 x speed (m/s) x life (s) / 3, or it turns into
  dots: `Fragment.TrailAmount` for debris thrown at missile speed.
- A boolean on a merged part can destroy its other shapes (the launcher bores dropped the radome cylinder). Bore
  the box as its own object, then merge it into the part.
- Cloud setup: `apt-get update` first, then `dotnet-sdk-8.0` and `mesa-vulkan-drivers` install from Ubuntu's own
  archive (dot.net downloads are blocked). The full LCS 2 rebuild with a 4096 px AO bake takes 30+ minutes on the
  cloud's 4 cores; run it in the background and install to a scratch folder (`INSTALL_TO=`), since the install
  step deletes the asset folder including its `.import` files.
