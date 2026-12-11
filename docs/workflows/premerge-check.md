# Pre-merge check (compile gate + end-of-job asset checklist)

Use before **every** merge to main, by the thread that does the merge, after Takeru has typed "merge" and before
the push. Only a PASS may reach main. One command, cloud-runnable, changes nothing in the folder:

```bash
python3 tools/premerge_check.py                 # current branch (HEAD) into origin/main
python3 tools/premerge_check.py claude/project-thread-xg8z72   # any branch
```

Exit 0 = PASS, 1 = FAIL, 2 = could not run. Paste the `RESULT` line into the merge reply.

## Setup (once per cloud container)

```bash
sudo apt-get install -y dotnet-sdk-8.0          # or: curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0
pip install numpy scipy trimesh rtree           # model checks (gaps need trimesh + rtree)
```

On the PC it also runs (Python 3 + .NET 8 SDK + the same pip packages), but there is no need: the cloud has
every committed file, and the PC steps below are separate.

## What it checks

The merge is made in memory (`git merge-tree`, git 2.38+), and the merged files are written to a temp folder
through a private index. No worktree, no branch switch, no change to the working folder or index.

| Step | What | Fails when |
|---|---|---|
| merge | branch merges into main | conflicts |
| build | `dotnet build` of the **merged tree from committed files only** (game + GameMcp + BlenderMcp bridges) | any compile error. If a missing type is declared in an *untracked* file of this folder, it names the file (the MissionEditorUiSelfTest / PestoTypes case: it existed only on one machine) |
| refs | every `res://` path the branch adds (string literals in .cs, whole .tscn/.tres ext_resources, .json, shaders; glTF image/buffer uris) exists in the merged tree | path missing (says "exists here uncommitted" when it does) |
| refs | added importable files (png, gltf, wav, fonts...) carry a `.import`; added .cs/.gdshader/.gd carry a `.uid` | missing: every PC import would create them as untracked churn |
| imports | `tools/godot_imports.py check` over the whole merged tree | incomplete `.import` or two files sharing a uid |
| assets | `tools/gltf_checks.py` on every model whose folder the branch touched | see below |
| pc-steps | lists the PC-only steps still due when visual files changed | never fails (TODO line) |

A `.cs` line that loads a path only if it exists can end with `// premerge: optional` to skip the refs check.

### Asset checks (tools/gltf_checks.py)

Reads the exported `.gltf` + `.bin` (or `.glb`) with numpy, so it needs no Blender. Coordinates are reported in Blender/spec
space (+X starboard, +Y bow, +Z up, Z 0 waterline).

| Check | Rule |
|---|---|
| textures | every image exists, has a `.import`, is BC7 (`compress/mode=2`, `high_quality=true`) with mipmaps |
| ao | every textured, non-blended material has a baked AO map (`occlusionTexture`) on a UV set its meshes carry; untextured flat-colour materials warn |
| far-lod | a `*_Far` node exists (required for ships, aircraft, mounts, radars) and is within `far_tris` |
| triangles | full model (far LOD excluded) within `tris` |
| coplanar | faces of different parts in the same plane (4 mm), facing the same way and overlapping: z-fighting. Downward faces (part bottoms resting on a deck) are skipped: the camera never sees them. Fails above 0.05 m2 in total |
| gaps | connected pieces that neither touch (3 cm) nor cut into another piece. Fails for pieces more than 5 cm from anything, warns for 3-5 cm |
| wet | ships: non-hull parts below the waterline (names not matching hull/prop/rudder/sonar/... ) warn |

Budgets per folder are in `tools/asset_budgets.json` (longest path prefix wins). They were set on 2026-12-11 from
the models on main (largest ship LHA 105k tris / far 14.5k); change them only with Takeru's OK.

Run it alone on any model while building: `python3 tools/gltf_checks.py assets/ships/<ship>/<ship>.gltf`
(about 5-25 s per ship).

### Known issues (baseline)

`tools/asset_baseline.json` records, per model, the failures that were already on main when the gate started
(2026-12-11: many outside-made models have uncompressed textures or no AO; most ships have some coplanar
overlap). A failure that is **no worse** than its baseline (2% slack for float noise on a rebuild) shows as `KNOWN` and does not block, so a small fix to
an old ship is not held up by old problems. Anything new, or worse than recorded, fails.

- When a branch makes a model better, the check says so (`better than baseline`). After the merge, run
  `python3 tools/premerge_check.py --no-build --assets <model> --write-baseline` on main and commit the file.
- Never raise a baseline to get a branch through. Accepting a new known issue needs Takeru's OK in the thread.

## How a merge thread uses it

1. Takeru types "merge" in the thread.
2. `git fetch origin main`, then `python3 tools/premerge_check.py` on the branch.
3. FAIL: fix on the branch (commit the missing file, run `godot_imports.py fix`, re-export with BC7, add the far
   LOD...), re-run. Do not merge. If a FAIL is a false alarm, tell Takeru what it is and merge only on his OK,
   naming the overridden line in the merge commit message.
4. PASS: merge and push to main as usual. If the push is refused because main moved, fetch and run it again.
5. Reply with the `RESULT` line and any `TODO pc-steps` line still open (FPS check, game_ship_review look).

FPS checks and in-game looks stay PC steps (project rules 10, 13, 16); the script only reminds.

## Timing (cloud, 2026-12-11)

Branch with no models: about 30 s (most of it the build). Each touched ship adds 5-25 s. `--assets all` over the
164 models on main: about 4 minutes.

## What the first full run found on main (2026-12-11)

Recorded in the baseline, not fixed here:
- 141 of 164 models have textures that are not BC7 (mostly the outside-made buildings, props, weapons,
  aircraft; ships: cargo ship, Houbei, LCS 2 (s3tc, not BC7), LHA deck maps, Shucha, Zumwalt, SSN 774).
- 120 models have textured materials without baked AO.
- T-AOE: 6 ORM textures and 14 reference photos (docs/reference/taoe) were merged without `.import` files, so
  every PC import creates them as untracked files; its `Shoulders` and `Spine` blocks share their aft wall
  (34 m2 z-fighting at Y -20).
- Main menu montage and PESTO self-test load `res://ships/hulls/ddg51/ddg51_hull.tres`, which does not exist
  (the file is `ships/hulls/ddg51_hull.tres`).

## Self-test of the gate

A throwaway branch with seven planted faults (code using a class that existed only as an untracked file,
a res:// path to nothing in code, a scene with a missing ext_resource, a png without `.import`, a .cs without
`.uid`, a texture switched off BC7, a ref in a comment that must be ignored) gave 7 FAIL lines and nothing
else. Replaying Takeru's 46345ae (main broke on MissionEditorUiSelfTest) fails at build with the missing type.
