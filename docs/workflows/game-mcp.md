# Game MCP: Claude looks at and drives the running game

Use for any PC round that needs in-game pictures, camera moves, value checks, live setting
comparisons or frame times. Claude Code on Takeru's PC (the Remote Control session) gets
`naval-game` tools: it launches the game, moves the camera, takes screenshots it can see
straight away, reads and sets values, and quits, with no shell commands and no permission
prompts. It replaces most scripted `--capture-*` runs and most `capture-run.ps1` calls.

## Pieces

| Piece | Where | What it does |
|---|---|---|
| In-game listener | `dev/mcp/DevMcpServer.cs` (autoload `DevMcp`) | Answers tool calls on 127.0.0.1 inside the game, on the main thread. |
| Bridge | `tools/GameMcp/` (built to `tools/GameMcp/bin/GameMcp.dll`) | Stdio MCP server Claude Code starts with the session. Launches the game, enforces the time-out, reads the log, forwards calls. |
| Config | `.mcp.json` (repo root) | Registers the bridge as server `naval-game`; `GODOT_EXE` = the mono Godot exe. |
| Permissions | `.claude\settings.local.json` in the capture folder (copy of [pc-capture-permissions/settings.local.json](pc-capture-permissions/settings.local.json)) | `enabledMcpjsonServers: ["naval-game"]` turns the server on without a prompt; allow rule `mcp__naval-game` lets every tool run without asking. |
| `--sandbox` game argument | `scenes/OceanTest.cs` | Skips the main menu and opens the development sandbox, still interactive. |

Why a bridge and not just a server inside the game: Claude Code connects to MCP servers only
when the session starts and does not retry a server that was not up yet (and Remote Control
sessions cannot reconnect one). The bridge is always up, so the tools always exist; the game
can be started and stopped any number of times within one session.

## Safety

- Compiled only into editor builds (`#if TOOLS`); exported games contain an empty node that
  frees itself.
- At run time it also needs the editor binary and the `NW_DEVMCP_PORT` and `NW_DEVMCP_TOKEN`
  environment variables, which only the bridge sets. Playing normally (Play.bat, F5) opens no port.
- Listens on 127.0.0.1 only, on a free port picked per launch; every request needs that
  launch's random 48-character token. Anything that is not a JSON request with the token is
  dropped (so a browser poking the port gets nothing).
- Same argument and environment rules as `capture-run.ps1`: no `--script`, `--editor`,
  `--export*`, `--import`, `--path`, `--log-file`; plain characters only; no `PATH`,
  `DOTNET_*`, `GODOT_*` variables.
- Hard time-out per launch (default 120 s, max 180 s, project rule 6): the bridge asks the game
  to quit through `GameQuit`, then ends the process tree 8 s later. The game also ends when the
  Claude session ends.
- `game_settings_set` changes Tuning values live only and never saves the `.tres` files
  (Takeru fills in tuning numbers himself). `game_time_scale` never goes to 0 (test scripts
  never freeze game time).
- Screenshots only go under `captures/mcp/`; logs under `captures/logs/` (both git-ignored).

## Tools

| Tool | Use |
|---|---|
| `game_launch` | `args` (default `--sandbox`), `env`, `tag`, `timeout_sec`, `fixed_fps`, `resolution`. Waits until the game answers. Ship modes: `--zumwalt --sandbox`, `--lha --sandbox`, ... Scripted modes still work (`--capture-zumwalt zw9`). |
| `game_stop` | Clean quit (GameQuit), log ERROR lines. |
| `game_log` | Tail of the log, optional `grep`. |
| `game_build` / `game_import` | `dotnet build` / GPU-less `--headless --import` with the console exe (game must be stopped). |
| `game_status` | Frame times (last 120 frames), draw calls, VRAM, camera and RTS view. |
| `game_screenshot` | `name`, `folder`, `hide_ui`, `show`, `max_width`, `wait_frames`. Full PNG saved; JPEG returned to Claude. |
| `game_camera` | `ship` + `bearing` (0 bow, 90 starboard, 180 stern) + `distance` + `pitch` + `offset [ahead, up, stbd]`; or `focus` + `yaw/distance/pitch`; or `focus` + `from`. `follow: true` keeps the camera on a moving ship until the next camera call. No args: read. |
| `game_ships` | Name, display name, path, model, side, position, heading, speed, rig groups. |
| `game_tree` / `game_get` / `game_set` | Scene tree, read values (Godot properties, or public C# members), set one value. Paths: `/root/...`, `ship:<name>/Sub/Path`, or a node name. |
| `game_rig` | Ship rig deploy groups 0-1 (doors, elevators, hangars). |
| `game_settings_find` / `_set` / `_revert` | Find, change live, and revert Tuning (F1) settings. |
| `game_wait` | Let the game run N s and get avg/p50/p95/p99/max/1% low frame times. |
| `game_time_scale` | 0.05-4. |
| `game_key` | Press a key (`M`, `F1`, with shift/ctrl/alt). |
| `game_ship_review` | Standard ship review in one call ([ship-review.md](ship-review.md)): `ship` (class, model path or name), `tag`, `sets`, `only`, `speed_kn`. Returns the shot list and the contact sheets. |

## A round with it

1. Remote Control session in the capture folder the job was given. Standard brief and allow-list: [pc-capture-permissions.md](pc-capture-permissions.md#rc-brief-standard-copy-and-fill-in) (exact command forms, one per line, no `git -C`/`cd &&`/scripts). Round part:
   > Work only in <capture folder> (standing capture folder, Takeru's rule 14b).
   > `git fetch origin <branch>`; `git checkout -B <branch> FETCH_HEAD`; `dotnet build`
   > (this also rebuilds the game bridge). Then use the naval-game tools: game_launch with
   > args "<mode> --sandbox", frame with game_camera, game_screenshot with folder
   > "<topic>/<round>" and hide_ui true, ... game_stop. Review the pictures yourself against
   > <reference> and send back findings only.
   For a critic pass (rules 8c/9) end the brief with the `pc-critic` skill instead
   ([pc-critic.md](pc-critic.md)).
2. One run tests one thing. Compare several values of a setting in one run with
   `game_settings_set` between screenshots, instead of adding a temporary Settings adjuster and
   relaunching (rule 6's adjuster is only needed when Takeru himself wants to compare by eye).
3. The Tuning catalog (290+ settings files) is scanned once, 90 frames after start (~0.8 s
   hitch, during loading), so `game_settings_*` calls don't stall a measurement later.
4. FPS checks: launch without `fixed_fps`, frame the view, `game_wait` 10 s, read p95 and
   1% low; compare within one run. Blender closed (rule 10).
5. Pictures stay on disk in `captures\mcp\<topic>\<round>\`. When the cloud thread needs some (report shots),
   the brief has the RC session copy them to `docs/reports/<job>/`, commit and `git push origin <claude/branch>`;
   the thread pulls from git (default route since 2026-12-11, [pc-capture-permissions.md](pc-capture-permissions.md)).

## Installing or updating on the PC

- The bridge is built by the game's own `dotnet build` (target `BuildGameMcp` in
  `NavalWargame.csproj`), so every round's build keeps it current. While a session has the
  bridge running its dll is locked; the build then prints a warning and keeps the old bridge
  (the game build itself never fails because of it). Changes to the bridge take effect in the
  next session.
- The first session in a folder must start after one `dotnet build` there, or the server has
  no dll and its tools are missing (run `/mcp` to check).
- Takeru copies the updated `settings.local.json` into `D:\Naval Wargame-deepseek\.claude\`
  by hand (Claude can't write into `.claude`). Without it Claude Code asks once whether to
  use the `.mcp.json` server and asks before each tool.
- In `D:\Naval Wargame` (no such settings file) Claude Code asks once whether to trust the
  `naval-game` server; either answer is fine.

## First PC round (mcp1, 2026-12-09)

Zumwalt in the sandbox, 14 tool calls, no permission prompt at all after the one Allow for the
session. Launch to ready 28.6 s; camera, screenshot, rig, settings and key calls about 1 s each;
clean quit. Ship-bearing framing matched (135 = starboard quarter). Found and fixed: the camera
did not follow the sailing ship (now `follow`), the stop report listed stack frames instead of
error lines, a 0.8 s hitch on the first settings search (now scanned during loading), and the
status reported the viewport size as the window size (now both).

## Testing the bridge without the game

Pipe JSON-RPC lines into `dotnet tools/GameMcp/bin/GameMcp.dll`: `initialize`,
`tools/list`, then `tools/call` (see `tools/GameMcp/test_bridge.py`, which also runs a
full launch, camera, screenshot, settings, wait and stop round against a real game).
