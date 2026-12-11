# PC capture runs without permission prompts

How Remote Control (RC) capture rounds on Takeru's PC run without stopping for
permission prompts, without loosening safety anywhere else.

## Why the PC kept prompting

1. **RC sessions started in the wrong folder.** Only `D:\Naval Wargame` was set
   up as a Remote Control folder, so every RC session started there and then
   worked in `D:\Naval Wargame-deepseek`. That folder was outside the session's
   working directory, so file writes and commands there needed approval, and
   the session did not read any settings from it.
2. **Auto mode's safety check sees Godot runs, kills and pushes as risky** when
   they are written as free-form commands (long exe paths, env vars, `taskkill`,
   `git push --force` to a new branch).
3. **A thread loses its folder tools while Remote Control is on.** Requesting or
   running an RC session turns that thread's PC folder tools off ("a permissions
   deny rule now blocks this tool"). A session that merely finishes its work is
   still "on". Fix: call `stop_remote_control` when the PC round is done. The
   folder tools come back on the thread's next turn (not the same turn),
   verified 2026-12-08.

## The fix

- `D:\Naval Wargame-deepseek` is its own Remote Control folder (Claude desktop
  app > Settings > Claude Code > Remote Control > Add folder). RC capture
  sessions start there: `start_remote_control` with folder
  `D:\Naval Wargame-deepseek`.
- That folder has `.claude\settings.local.json` (copy of
  [pc-capture-permissions/settings.local.json](pc-capture-permissions/settings.local.json)).
  On Windows Claude Code reads the local settings file from the folder the
  session starts in, so it applies only to sessions started in the capture
  folder. It is untracked, so branch checkouts never change it.
  - **Allowed without asking:** `git fetch origin`, checkout/switch of
    `claude/*` branches, `git stash push`, read-only git, `dotnet build`, the two
    scripts below, and edits under `captures\`.
  - **Still asks Takeru:** any other `git push`, `git merge`, `git commit`,
    `git reset`.
  - **Never:** `git clean`, dropping/clearing stashes, removing worktrees,
    editing `.claude\` (also a protected path), reading `~/.ssh` or the
    ElevenLabs key.
  - Anything not listed goes to auto mode's normal check as before.
- Two fixed scripts in `D:\Naval Wargame-deepseek\.claude\capture-tools\`
  (copies of the ones in [pc-capture-permissions/](pc-capture-permissions/)).
  `.claude\` is a protected path, so Claude cannot quietly change them:
  - `capture-run.ps1 -Tag <t> -Env "A=1;B=2" -GameArgs "--capture-x t" [-OutDir sub\dir] [-TimeoutSec 120] [-Headless]`
    runs the mono Godot exe at 1920x1080, `--fixed-fps 30`, with a hard
    time-out (max 180 s) that ends the game's process tree, saves the log to
    `captures\logs\`, prints ERROR lines, and optionally moves `<Tag>_*.png`
    into `captures\<OutDir>\`. It refuses `--script`, editor and export flags.
  - `push-captures.ps1 -Name <topic> -From captures\a,captures\b` pushes only
    image/log files from under `captures\` to the branch `captures/<topic>`,
    using a temporary index, so the working tree, the index and the checked-out
    branch are untouched. It cannot push code, `main` or `claude/*`.
- Both are run exactly as
  `powershell -NoProfile -ExecutionPolicy Bypass -File .claude\capture-tools\<script>.ps1 ...`
  so the allow rules match. Put that exact form in RC briefs.

## Game MCP (preferred for driven rounds)

The same settings file also turns on the `naval-game` MCP server from `.mcp.json` and allows its
tools (`mcp__naval-game`), so a Remote Control session can launch the game, move the camera, take
screenshots and read values with no prompts and no shell commands. See [game-mcp.md](game-mcp.md).
`capture-run.ps1` stays for scripted `--capture-*` runs.

## RC brief template

> Work only in D:\Naval Wargame-deepseek (standing capture folder, Takeru's rule
> 14b). Run exactly one command per round, in exactly this form:
> `powershell -NoProfile -ExecutionPolicy Bypass -File .claude\capture-tools\capture-run.ps1 -Branch <claude/branch> [-Import] -Tag <t> -Env "<VARS>" -GameArgs "<args>" -OutDir <topic>\<t>`
> then
> `powershell -NoProfile -ExecutionPolicy Bypass -File .claude\capture-tools\push-captures.ps1 -Name <topic> -From captures\<topic>\<t>`.
> Report the script output. Do not run git, Godot, dotnet, copy, taskkill or
> git push any other way, and do not shorten the powershell form.

Every command outside the allow-list is a prompt for Takeru. Lessons from
2026-12-09 (jet ski thread, two prompts per round): briefs that asked for a
free-form fast-forward (`git merge --ff-only`), a direct Godot `--import`, a log
copy, or `powershell -File ...` without `-NoProfile -ExecutionPolicy Bypass`
all fell outside the list. `-Branch` and `-Import` now do the branch, build and
import inside the allowed script, and the log path is quoted (it used to land in
a stray `D:\Naval` file).

Always pass `-Import` with `-Branch`: the branch step stashes the tracked
`.import` files the last import rewrote, and without a fresh import new models
fail to load ("Failed loading resource", grey stand-in hull; js5, 2026-12-09).
For FPS runs add `-NoFixedFps` (the default `--fixed-fps 30` skews frame times).

## Pulling the captures into the cloud thread

- Preferred since 2026-12-09: keep ONE Remote Control session open for the
  whole job and pull each round by branch (push-captures.ps1 + `git archive`,
  below). Takeru gave a standing OK for uploading captures to `captures/<topic>`
  (explosions thread, 2026-12-08). Stopping the session after every round costs
  him a fresh Allow card each round.

- Without a push (rule 14a): after the RC round reports, call `stop_remote_control`,
  end the turn, then on the next turn stage the files from
  `D:\Naval Wargame-deepseek\captures\...` with read-only folder access.
- Fallback, only with Takeru's OK (rule 14a says no PC pushes) - by branch: `git fetch origin captures/<topic> && git archive FETCH_HEAD captures/<topic>/<t> | tar -x -C <dir>`
  (same pattern as `terrain-captures`).

## Two capture folders

Since 2026-12-11 there are two standing capture folders, both git worktrees of
`D:\Naval Wargame` with the same `.claude` folder (allow-list + capture-tools):

| Folder | Use |
| --- | --- |
| `D:\Naval Wargame-deepseek` | capture folder 1 (also Takeru's DeepSeek/other-app folder) |
| `D:\Naval Wargame-capture2` | capture folder 2 |

- The coordinator hands each PC job one folder; two jobs can run rounds at the
  same time. Each folder is its own Remote Control folder: start the RC session
  with the folder the job was given. Rule 14b's standing approval covers both.
- Nothing in the tools names a folder: `capture-run.ps1` works from the folder it
  sits in, `.mcp.json` uses relative bridge paths, and the game and Blender MCP
  servers pick a free port and a fresh token per launch, so two sessions never
  collide.
- Both share one GPU (8 GB). Two capture rounds at once are fine; FPS checks and
  GPU bakes need the other folder idle (no game or Blender running there).
- Both share one `.git` (in `D:\Naval Wargame`), so a branch can be checked out
  in only one folder at a time. Use a round branch per folder (`claude/<job>-<round>`).
- Setting up another one: on the PC, `git fetch origin` then
  `git worktree add --detach "D:\Naval Wargame-<name>" origin/main` from
  `D:\Naval Wargame`, `dotnet build` and one headless Godot `--import` in the new
  folder; Takeru copies the `.claude` folder from the deepseek folder into it
  (Claude can't write `.claude`) and adds it as a Remote Control folder.

## Why rounds used to leave ~300 changed .import files

Measured 2026-12-10 on the deepseek folder's stashes: every round's stash was
the same 315 `.import` files (jet ski, Yuzhao, Luyang III, militia, 3 effects
textures), +3,443 lines, nothing removed. Those files were committed as
path-less templates (no `uid`, `path`, `source_file`, `dest_files`, and only half
the texture params). Godot fills them in on every fresh import, and the next
`-Branch` switch stashed them again. `project.godot` also showed as changed
whenever something rewrote it with CRLF line endings.

Fix (branch `claude/project-thread-svd7jd`):
- `tools/godot_imports.py fix [paths]` completes `.import` files exactly as Godot
  4.7 writes them (checked: 411 of 411 files byte-identical to Godot's own output
  apart from the random uid), with a fresh unique uid per file. `check` lists
  incomplete files or shared uids (exit 1). Run `fix` on a new ship's asset folder
  before committing it (`ship-model-blender.md`); the jet ski build runs it itself.
- `.gitattributes` stores text as LF (`.bat`/`.cmd`/`.ps1` as CRLF), so CRLF-only
  rewrites no longer count as changes.
- A branch cut before this fix still holds the old templates; merge main into it
  (or run `fix` on it) and its rounds stay clean too.
- Second gap, found by the capture2 test (2026-12-11): 329 files Godot generates
  were never committed (`.import` for music, UI fonts, `docs/reference` photos and
  3 LHA files; `.uid` for 105 scripts/shaders). Each folder wrote its own copies as
  untracked files, with different random uids per folder. They are now committed
  from the capture2 import. Every importable file and script now has its
  `.import`/`.uid` in git; keep it that way (commit the `.uid` Godot writes next to
  a new script).
- Migration: git refuses to overwrite an untracked file on checkout or pull, even an
  identical one, unless it is ignored. So the paths are listed in
  [generated-files-2026-12-11.txt](pc-capture-permissions/generated-files-2026-12-11.txt);
  append that list once to `D:\Naval Wargame\.git\info\exclude` (shared by every
  worktree of that repo), and the old untracked copies are replaced on the next
  checkout. The entries are harmless afterwards (exclude never affects tracked files).
- 11 building/prop textures got a new uid on a second full import in capture2
  (only the uid line changed; no clash in any folder's uid cache or file). The
  committed files carry Godot's new uids.
- Verified 2026-12-11 (capture2 at d0b2648): after the checkout, two headless
  imports and a `dotnet build`, `git status` showed 0 changed and 0 untracked files.
  The exclude list was appended to `D:\Naval Wargame\.git\info\exclude` the same day
  (Takeru's OK), so the deepseek folder and `D:\Naval Wargame` take the new files on
  their next checkout or pull.

## Installing or updating on the PC

Copy `settings.local.json` to `D:\Naval Wargame-deepseek\.claude\` and the two
scripts to `D:\Naval Wargame-deepseek\.claude\capture-tools\`. Takeru has to
place `settings.local.json` himself: remote folder tools refuse writes into
`.claude`, and Claude on the PC won't write its own allow-list even when asked.
It can copy the scripts (one prompt). Since 2026-12-10 the file also enables the `blender` server and allows
`mcp__blender` ([blender-mcp.md](blender-mcp.md)). Installed 2026-12-08; the capture folder
was added as a Remote Control folder the same night.
