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
