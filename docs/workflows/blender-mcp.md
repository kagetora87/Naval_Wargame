# Blender MCP: Claude drives Takeru's own Blender on the PC

Use for any Blender work that should run on Takeru's PC: AO and texture bakes (rule 13), same-angle renders, sweep and
geometry checks on the real file, and live modelling he can watch and steer. Claude Code on the PC (the Remote Control
session) gets `blender` tools: it opens Blender, runs Python in it, frames the viewport, takes screenshots and renders it
can see straight away, and runs a ship's whole `build.sh` as a background job, with no shell commands and no permission
prompts after the session's one Allow. Same pattern as the game link ([game-mcp.md](game-mcp.md)).

## Why not an existing Blender MCP

Checked 2026-12-10. The official Blender Lab MCP (Blender 5.1+, 26 tools) needs uv, a git clone of its server, its
extension installed from the Blender Lab repository and "Allow Online Access" turned on, and Takeru starts Blender himself;
it has no launch, no time-outs and no build jobs, and its docs say generated code runs "without any guards". The community
"MCP for Blender" (ahujasid) also needs uv, sends usage telemetry by default and is built around asset-store and 3D
generator services. Both default to port 9876 and clash with each other. Ours needs nothing beyond the game's own
`dotnet build` and one settings file, starts and closes Blender itself, picks a free port and a token per launch, and
knows the ship build and bake cache. If Takeru wants the official one for API look-ups later, give it another port.

## Pieces

| Piece | Where | What it does |
|---|---|---|
| Listener | `tools/blender/mcp/listener.py` | Runs inside Blender (`--python`). A thread takes requests on 127.0.0.1; they run on Blender's main thread (timer in a window, loop in `-b`). Does nothing unless the bridge's port and token are in the environment. |
| Bridge | `tools/BlenderMcp/` (built to `tools/BlenderMcp/bin/BlenderMcp.dll`) | Stdio MCP server Claude Code starts with the session. Starts Blender, idle time-out, log, build job, forwards calls. |
| Config | `.mcp.json` server `blender` | Optional env `BLENDER_EXE` (default: newest `C:\Program Files\Blender Foundation\Blender 5.x\blender.exe`, else `D:\Blender\blender.exe`) and `BASH_EXE` (default Git Bash). |
| Permissions | `.claude\settings.local.json` in the capture folder (copy of [pc-capture-permissions/settings.local.json](pc-capture-permissions/settings.local.json)) | `enabledMcpjsonServers` includes `blender`; allow rule `mcp__blender`. |

## Tools

| Tool | Use |
|---|---|
| `blender_launch` | `file` (a .blend in the repo, or an exported `.gltf` for the textured model), `background` (default false: a normal window Takeru can watch and use), `idle_timeout_min` (5-240, default 30), `tag`. |
| `blender_stop` | Close. Unsaved changes go to `captures/blender/autosave/` as a copy unless `save: true`; `force` ends the process. |
| `blender_log` | Blender's console output (`grep`, `lines`). |
| `blender_build` | `ship` (folder under `tools/blender`), `notex`, `ao_size`, `ao_samples`, `ao_full`, `reload` (default true), `wait_sec`. Runs `build.sh` with this Blender in Git Bash as a background job (log `captures/logs/build-<ship>-<time>.log`); reports bake-cache lines and timings. Afterwards reloads the ship's .blend in the window (changes made there are first saved as a copy in `captures/blender/autosave/`). |
| `blender_job` | Wait for (`wait_sec` up to 600), look at, or `cancel` the build. |
| `blender_status` | File, unsaved changes, objects, triangles, engine, version. |
| `blender_scene` | Objects by name pattern/type: parent, world location, tris, materials, size, custom properties (`open_deg`, `slide_m`, ...). |
| `blender_exec` | Python in the live session (`bpy`, `C`, `D`; variables persist). Set `result` to return a value. The window is busy while it runs. |
| `blender_run_script` | A repo script under `tools/` inside the live session with args (cwd = its folder): `render_refs.py`, `sweep_check.py`, `geom_check.py`, `grime.py` steps. |
| `blender_open` / `blender_save` | Open a repo .blend, or a `.gltf`/`.glb` into a fresh scene; save, or save a copy to a repo path. |
| `blender_view` | Frame the viewport like the game camera: `object`, `bearing` (0 bow, 90 starboard, 180 stern, 270 port), `pitch`, `distance`, `focus`, `offset`, `from`, `shading`. |
| `blender_screenshot` | The window (or `viewport_only`) as Takeru sees it, after a redraw and once shaders have compiled. PNG under `captures/blender/<folder>/`, JPEG returned. |
| `blender_render` | Workbench/Eevee/Cycles render of a framed view (or `use_scene_camera`), any resolution; works in background mode. The camera backs off until every part fits the frame and centres the model. Scenes with no lights get a temporary sun and grey sky (`lighting: "auto"`). |

## What the files hold

A ship's `<ship>.blend` is the build's geometry before `finish.py`: no textures, no AO, no lights. For a textured look
open the exported glTF (`blender_launch file "assets/ships/<ship>/<ship>.gltf"`). Renders of either get auto lighting.

## Safety

- Listens on 127.0.0.1 only, on a free port per launch, and answers only requests carrying that launch's 48-character
  token (passed to Blender in its environment, not on the command line). Anything else gets no answer.
- Playing with Blender normally (Takeru's own shortcut) opens nothing: the listener only runs when the bridge starts Blender.
- File tools only take paths inside the repo folder; scripts only under `tools/`; pictures only under `captures/blender/`
  and logs under `captures/logs/` (both git-ignored).
- `blender_exec` runs any Python in Blender, as Claude's Bash would. That is the point (live modelling), and why the
  allow rule exists only in the capture folder's local settings.
- Blender closes itself after the idle time-out and when the Claude session ends, saving unsaved work as a copy first;
  a running build is ended with the session.
- Close Blender before FPS checks (rule 10): `blender_stop`.

## A round with it

Remote Control session in the capture folder the job was given (rule 14b). Standard brief and allow-list: [pc-capture-permissions.md](pc-capture-permissions.md#rc-brief-standard-copy-and-fill-in) (exact command forms, one per line, no `git -C`/`cd &&`/scripts). Brief:

> Work only in <capture folder> (Takeru's rule 14b). `git fetch origin <branch>`; `git checkout -B <branch>
> FETCH_HEAD`; `dotnet build` (this also rebuilds the Blender and game bridges). Then use the blender tools:
> blender_build ship "<ship>" (wait with blender_job until it finishes; report the bake-cache lines and minutes),
> blender_launch file "tools/blender/<ship>/<ship>.blend", blender_render the reference angles into folder "<ship>/<round>",
> blender_run_script tools/blender/<ship>/sweep_check.py, blender_stop. Then the naval-game tools for in-game pictures.
> Review the pictures yourself against <reference> and send back findings only. After a bake: `git add assets/ships/<ship>`;
> `git commit -m "<ship>: GPU bake (PC round <round>)"`; `git push origin <claude/branch>`; reply with the commit id.

- Bakes: `blender_build` replaces `bash build.sh` from the shell. The bake cache stays in this folder
  (`tools/blender/<ship>/out/ao_cache`), as [ship-model-blender.md](ship-model-blender.md) requires.
- Live modelling (project rule: model through live Blender so Takeru can watch): `blender_launch` with the ship's .blend,
  then `blender_exec` / `blender_run_script` for the change and `blender_view` + `blender_screenshot` to look. Copy any
  change that should last back into the ship's build scripts: the .blend is rebuilt by `build.sh`.
- Same-angle renders: `blender_render` with `bearing`/`pitch` matched to the photo, or `blender_run_script render_refs.py`.
- Verify looks with in-game pictures (naval-game tools), not Blender renders.

## Installing or updating on the PC

- The bridge is built by the game's own `dotnet build` (target `BuildBlenderMcp` in `NavalWargame.csproj`). While a session
  runs it, its dll is locked; on Windows the build moves it aside and writes the new one (both bridges do this now), so
  changes take effect in the next session without closing anything.
- The first session in a folder must start after one `dotnet build` there, or the server has no dll and its tools are
  missing (`/mcp` to check).
- Takeru copies the updated `settings.local.json` into `D:\Naval Wargame-deepseek\.claude\` by hand (Claude can't write
  into `.claude`). Without it Claude Code asks once whether to use the `blender` server and asks before each tool.
- If Blender is somewhere unusual, set `BLENDER_EXE` under the `blender` server's `env` in `.mcp.json` (Takeru's PC
  default is found automatically; `blender_launch` says which exe it used).

## First PC round (r1, 2026-12-10)

Militia, Blender 5.3.0 found automatically in `C:\Program Files\Blender Foundation\Blender 5.3`. No permission prompt after
the session's one Allow. `blender_build militia` with nothing changed: 2.1 min (texgen skipped, 0 of 68 parts re-baked,
OptiX); window ready in 7.7 s; exec, sweep check, stop and autosave fine. Found and fixed: render framing cut the bow and
stern and the build .blend rendered black (fit-to-frame + auto lighting; textured view through the glTF), a screenshot
taken while Eevee shaders compiled showed no ship (now waits), the reload after a build never happened because views and
renders mark the file changed (now keeps a copy and reloads), and `wait_sec` sent as a string fell back to 60 s.
Blender 5.3's first-run "Import 5.2 Preferences / Save New Preferences" splash covers the window until Takeru answers it once.

## Second PC round (r2, 2026-12-10)

All checks passed with no prompts: launch 3.8 s (no splash once preferences were imported), viewport framing centred,
a Material-view screenshot right after switching waited for shaders (1-2 s), Eevee render lit with bow and stern in frame,
build waited to the end and reloaded the .blend in the window, the glTF opened textured, and a `dotnet build` while the
bridge was running moved the locked dll aside (`BlenderMcp.dll.old<ticks>`) and wrote the new one. Fixed after it: the
viewport fit assumed a 36 mm sensor (the viewport's lens is on 72 mm, so ships filled only 40% of the width), flat render
lighting (lower sky fill), and glTF imports left everything selected with long empty axes over the ship.
`blender_build` changes tracked files under `assets/ships/<ship>` (same as `build.sh`); `git checkout -- assets/ships/<ship>`
undoes it when the build was only a test.

## Testing without a PC

`BLENDER_EXE=<blender or a wrapper around tools/blender/bpy_cli.py> python3 -I tools/BlenderMcp/test_bridge.py [ship]`
starts the bridge like Claude Code does, launches Blender in the background and runs exec, scene, save/open, a script,
a Cycles render, a wrong-token connection and (with a ship) a build job. Window-only tools (`blender_view`,
`blender_screenshot`) and reloading in a window can only be checked on the PC.
