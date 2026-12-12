# Standard ship review (one call, every ship the same shots)

Use for every ship look check: a new model, a fix round, a critic pass, a before/after. One call puts a ship
through a fixed set of camera angles, then its reference-photo angles (with side-by-side and overlay images), its
detail shots (doors open, mounts trained) and one shot per moving-part group, and returns a contact sheet. It
replaces the per-ship `--capture-<ship>` modes, which now run this review.

## Pieces

| Piece | Where | What |
|---|---|---|
| Runner | `ships/review/ShipReview.cs` | Shot sets, poses in the ship's frame, side-by-side/overlay/contact sheets, `index.json`. |
| Class files | `ships/review/classes/<class>.json` | Model, name, size, sandbox flag, and the class's ref and detail shots (data, no code). |
| Run mode | `scenes/OceanTest.Review.cs` | `-- --capture-review <class> [tag]`, quits when done. |
| MCP tool | `game_ship_review` (`dev/mcp/DevMcpServer.cs`, `tools/GameMcp/Tools.cs`) | Same review inside a running game, one call. |
| Cloud check | `dev/review/review_test.tscn` | Box test ship (red bow, green starboard marker, a door group, a gun): bearing sides, bounds, rig reset, images. |

## The shot sets

All shots are posed by **bearing** (where the camera stands: 0 ahead of the bow, 90 starboard, 180 astern, 270 port),
**distance**, **pitch** (negative looks down, omitted = the game's RTS pitch) and a focus **offset**
`[ahead, up, starboard]` in metres from the ship's centre (or from a model node named in `at`). The same convention
as `game_camera ship+bearing`.

- **standard** (every ship, sized from the model's own bounds): `01`-`06` bow/beam/stern quarters both sides, `07` bow,
  `08` stern, `09` top (from above the starboard side, bow to the right), `10`-`12` close quarters fore/mid/aft,
  `13` waterline (eye just above the water: boot top, turquoise shards), `14` bow at the waterline, `15` show-through
  (looking down past the side at the water against the hull), `16` RTS 320 m, `17` RTS 600 m, `18` far (past the far
  LOD switch). RTS and far distances are fixed so ships compare with each other.
- **ref**: class-file shots with a `ref` photo. Each also gets `<name>_side.jpg` (photo | game, same height) and
  `<name>_overlay.jpg` (photo at 50% over the game frame, scaled to cover). Set `fov` on the shot if the photo is
  clearly tele or wide.
- **detail**: class-file close-ups and rig states (`deploy`, `mounts`, `allMounts`, `doors`); everything is put back
  to 0 after the shot.
- **rig** (automatic): one shot per deploy group fully open, framed on its moving parts from the side they are on,
  and `mounts_trained` (every mount 43 deg, 45% elevation).

The ship is held stopped (no bow spray over the hull or numbers) unless `speed_kn` / `REVIEW_SPEED` says otherwise.

## Running it

**On the PC through the game MCP (default, rule 15).** RC brief:

> Work only in <capture folder> (standing capture folder, Takeru's rule 14b). Each command on its own, exactly as written. `git fetch origin <branch>`;
> `git checkout -B <branch> FETCH_HEAD`; `dotnet build`; game_import (the folder's import cache
> must match the branch, or models load as the grey placeholder hull). game_launch args "<sandbox flag> --sandbox" (e.g.
> "--zumwalt --sandbox"; no flag for ddg51/lcs2/lha or for classes without one), then game_ship_review ship "<class>"
> tag "<round>", then game_stop. Review the contact sheets against the references and send back findings only.

For a critic pass, end the brief with the `pc-critic` skill instead of "review the contact sheets" (template in
[pc-critic.md](pc-critic.md)): a fresh Fable 5.2 critic judges the review folder on the PC, the RC session acts
as director, and only the kept findings come back.

The tool returns the shot list and shows the contact sheet (and the reference sheet). Pictures stay on the PC in
`captures\mcp\review\<class>\<tag>\`; report shots go to the cloud by commit (`docs/reports/<job>/`, [pc-capture-permissions.md](pc-capture-permissions.md)). `sets` and `only` narrow a re-check
(`only: ["hangar"]`). With no `ship` it lists the classes.

**Command line** (scripted rounds, `capture-run.ps1`): `-- --capture-review <class> <tag>`; environment
`REVIEW_SETS=standard,ref,detail,rig`, `REVIEW_ONLY=hangar,bow`, `REVIEW_PNG=1`, `REVIEW_SPEED=<kn>`. The old
`-- --capture-zumwalt <tag>` style commands run the same review (the `SHOTS=` letters are gone; use `REVIEW_ONLY`).

**Which ship is used.** A class with a sandbox flag (`sandboxFlag` in its file) is reviewed in its sandbox slot with
its full fit (helicopter, code-fitted mounts); `--capture-review` sets the flag itself, the MCP needs it in
`game_launch`. Any other class, or a `res://` model path, is spawned stopped in open water clear of land (no file
needed: size comes from the model).

## Adding a ship

1. Export the model to `res://assets/ships/<class>/<class>.gltf` as usual (ship-model-blender.md).
2. Write `ships/review/classes/<class>.json`: `model`, `name`, `length`, `beam`, `draft`, then `shots` for every
   reference photo (`set: "ref"`, `ref: "res://docs/reference/<class>/refN.jpg"`) and the close-ups and rig states the
   ship needs. No C# per ship. A sandbox flag is only needed if the ship has code-fitted parts.
3. Round 1: check the ref side-by-sides first. A pose that shows the wrong side or end is fixed in the JSON (one
   number), not in code.

## Lessons

- Old capture code mixed two conventions (`YawTo(v)` puts the camera on the `v` side; `YawFrom(v)` on the other
  side), and the DDG and 054B "bow quarter" ref shots actually stood astern on the wrong side. Bearings in data remove
  the sign guessing; the ref poses of the DDG and 054B were reset from the photos (2026-12-10) and every class's ref
  poses should be checked against the side-by-sides in its first review round. The militia `ref1` pose (bearing 239)
  was kept from its last mode; its comment said "ahead of the beam", so check it first.
- A model without a `*_Far` mesh vanishes in the `18_far` shot (fine parts hide at 450 m, the rest at the far
  distance): that is the shot doing its job.
- The cloud can't import the game's assets in time (rule 13: captures run on the PC), so the cloud check uses the
  box test ship in `dev/review/review_test.tscn` (xvfb + lavapipe): 22 shots in 8 s, all bearing sides verified in
  numbers.
- First PC round (sr1, 2026-12-10, Zumwalt/DDG/militia): 29-37 shots in 5-8 s per ship, ~40 s per launch including
  load. The RC session started with the old bridge, so it ran `game_launch args "--capture-review <class> sr1"`
  instead of `game_ship_review` (works with any bridge). Without game_import after the branch switch the militia and
  LHA models failed to load. Ref pairs: every Zumwalt/militia pair on the right end and side (5-30 deg off, tuned);
  DDG ref3 foredeck was mirrored (photo is from the port bridge wing) and ref9 shows the port side; both fixed in the
  JSON. Auto rig shots were too tight and mounts_trained too far; widened.
