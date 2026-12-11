# PC rounds without permission prompts

How Remote Control (RC) rounds on Takeru's PC (game MCP captures, Blender MCP bakes and renders, PC critic,
git fetch/checkout, committing bakes and report shots to the job's `claude/*` branch, pre-merge check) run
without stopping for permission prompts, and without loosening anything outside those steps.

Current file: [pc-capture-permissions/settings.local.json](pc-capture-permissions/settings.local.json)
(2026-12-11, replaces the 2026-12-08 file). Takeru installs it by hand, once, in both capture folders.

## Install (Takeru, once)

Copy `settings.local.json` over `.claude\settings.local.json` in **both** `D:\Naval Wargame-deepseek` and
`D:\Naval Wargame-capture2`. Then start a new RC session in each (a running session keeps the old rules).
Claude can't do this step: `.claude` is a protected folder that Claude on the PC and the folder tools refuse to
write, on purpose, so Claude can never widen its own permissions.

One-time Python packages for `tools/premerge_check.py` (the PC lacked `trimesh`): the first RC session that needs
the check runs `python -m pip install --user numpy scipy trimesh rtree` (allowed, exactly that line).

## Why the PC kept prompting (measured 2026-12-11)

1. **Script rules are switched off in auto mode.** RC sessions run in auto mode. On entering auto mode Claude
   Code drops allow rules that start an interpreter or a script path with a wildcard (`powershell ... -File
   x.ps1 *`, `.claude\capture-tools\x.ps1 *`), see
   [auto mode: how the classifier evaluates actions](https://code.claude.com/docs/en/permission-modes). So
   `capture-run.ps1` and `push-captures.ps1` were never pre-approved; each run went to the safety check, which
   sometimes refused (the "PC safety check blocked the upload" rounds).
2. **The old file forced a prompt for every commit and push.** It had `git commit *` and `git push *` as `ask`
   rules. An ask rule prompts even in auto mode, so every bake or report-shot commit cost an Allow.
3. **Steps nobody listed:** `git checkout --detach` (refused 2026-12-10), copying shots into `docs\reports`,
   `git add`, the pre-merge check, reading references in `D:\Naval Wargame\Generated Assets`.
4. Still true: a thread's PC folder tools are off while an RC session is requested or running, and folder-read
   prompts can only be approved at the PC, not from Takeru's phone. That is why the default route below no
   longer uses folder access.

The fix: only plain, narrow command rules (they stay on in auto mode and are decided before the safety check),
explicit deny rules for everything risky, no scripts.

## What each rule does

Every rule exists twice, once for the Bash tool and once for the PowerShell tool (same text; PowerShell also
accepts `\` paths). `*` stands for any text.

**Allowed without asking**

| Rule | What it lets Claude do | Why it is safe |
|---|---|---|
| `mcp__naval-game`, `mcp__blender` (+ `enabledMcpjsonServers`) | the game and Blender MCP tools: launch, camera, screenshots, settings, ship review, import, bakes, renders, live modelling | local tools on this PC only |
| `git fetch`, `git fetch origin *` | download branches from GitHub | changes no file in the folder |
| `git checkout -B claude/*`, `git checkout claude/*`, `git switch [-C] claude/*` | put the folder on a Claude job branch | only `claude/` branches; git refuses if it would overwrite uncommitted work |
| `git checkout --detach *`, `git switch --detach *` | leave a branch (e.g. back to plain main for Takeru's other app) | moves no branch; refuses to overwrite work |
| `git stash`, `git stash -u`, `git stash push *`, `git stash list` | park leftover changes before a switch | nothing is lost; drop/clear stay denied |
| `git status/log/diff/show/rev-parse *`, `git branch --show-current` | read-only checks | read only |
| `git add assets/*`, `git add docs/reports/*` | stage baked models/textures and report shots | only those two folders; `git add .`, `-A`, `-u`, anything with `.claude` are denied |
| `git add -f captures/mcp/*` | stage chosen capture images (captures are git-ignored, hence `-f`) | only under `captures\mcp` |
| `git commit -m *` | commit what was staged, on the current branch | local only; `-a`, `--all`, `--amend` denied |
| `git push origin claude/*`, `git push -u origin claude/*` | push the job branch to GitHub | only `claude/` names; see the push deny list |
| `cp captures/mcp/* docs/reports/*` (`Copy-Item` in PowerShell), `mkdir -p docs/reports/*` | copy report shots into the branch's report folder | copies from captures into reports only |
| `dotnet build [*]` | build the game and both MCP bridges | same as before |
| `python tools/premerge_check.py [claude/*]` (also `py`) | the pre-merge gate | read-only check, changes nothing |
| `python -m pip install --user numpy scipy trimesh rtree` (also `py`) | one-time packages for the gate | exactly these four packages, user folder |
| `Edit(./captures/**)`, `Edit(./docs/reports/**)` | write `findings.md`, notes, logs | only those folders |
| `Read(//d/Naval Wargame/Generated Assets/**)` | open Takeru's reference images for critics | read only |

**Asks Takeru (rare; briefs never use them):** `git merge`, `git rebase`, `git reset`, `git stash pop/apply`.

**Never (denied, even if asked):**

| Rule | Blocks |
|---|---|
| `git push` and `git push origin` bare, `*main*`, `*master*`, `*HEAD*`, `*:*` | any push to main, or a push whose target isn't spelled out as a `claude/` branch |
| `*--force*`, `-f`, `*+*`, `*--delete*`, `-d`, `*--mirror*`, `*--all*`, `*--tags*`, `*--prune*` | force pushes, deletes and bulk pushes |
| `git commit -a*`, `*--all*`, `*--amend*` | folder-wide commits (project rule) and rewriting commits |
| `git add .`, `* .`, `-A`, `--all`, `-u`, `--force`, `*.claude*`, `*settings.local*` | folder-wide adds (project rule) and committing the allow-list |
| `git clean`, `git stash drop/clear`, `git worktree remove`, `git branch -D`, `git restore`, `git checkout --`, `checkout/switch -f`, `--discard-changes`, `git update-ref` | anything that throws away work |
| `git remote *`, `git config *` | changing where pushes go or git's behaviour |
| `Edit(./.claude/**)`, `Read(~/.ssh/**)`, `Read(~/.elevenlabs/**)` | editing its own permissions, reading keys |

Anything not listed (e.g. `git checkout main`) goes to auto mode's safety check as before.

Limits, said plainly: rules match the command as written. A push written another way (`git -C dir push ...`)
isn't matched by these rules; it goes to the safety check instead, which by default allows pushes to this repo,
so briefs must use the exact forms below. Run commands from the folder itself, one per line; never `git -C`,
`cd x &&`, or a script.

## Default route: PC commits to the job branch, cloud pulls from git

Since 2026-12-11 (Takeru approved) this replaces folder-access staging and `push-captures.ps1`:

- **Critic rounds:** the PC critic (`pc-critic` skill) sends back findings only. No images move.
- **Bakes:** the RC session commits the baked files under `assets/` to the job branch and pushes it.
- **Pictures the cloud needs** (final report shots, or a few images the thread must see itself): the RC session
  copies the chosen ones into `docs/reports/<job>/` (final shots) or stages them from `captures/mcp/...` with
  `git add -f`, commits and pushes. Keep it to the shots needed (about 10 JPGs a round, no full review folders):
  everything committed stays in the repo history.
- **Cloud thread:** `git pull` (or `git fetch origin <branch> && git merge --ff-only FETCH_HEAD`) before its next
  change. The cloud's own pushes and the PC's go to the same branch, so push from one side at a time; if the PC's
  push is refused as not fast-forward, the RC session reports it and the cloud thread re-sends the round.
- Folder access (rule 14a's old route) stays a fallback only when Takeru is at the PC.
- No new branch names per round: the RC session checks out the job branch itself. Only if both capture folders
  work on one job at once does the second folder use `claude/<job>-b` (a branch can be checked out in one folder
  at a time).

## RC brief (standard; copy and fill in)

> Work only in <D:\Naval Wargame-capture2 | D:\Naval Wargame-deepseek> (standing capture folder, Takeru's rule
> 14b). Run each command on its own, exactly as written, from that folder (no `git -C`, no `cd ... &&`, no
> scripts). `git fetch origin <claude/branch>`; `git checkout -B <claude/branch> FETCH_HEAD` (if it refuses
> because of local changes: `git stash push -m "<round> leftovers <date>"`, then again); `dotnet build`;
> game_import. Then <the round: naval-game tools / game_ship_review / blender tools / pc-critic skill>.
> <If files go back:> `git add assets/ships/<ship>` / `cp captures/mcp/<...>.jpg docs/reports/<job>/` then
> `git add docs/reports/<job>`; `git commit -m "<ship>: <what> (PC round <round>)"`;
> `git push origin <claude/branch>`. Reply with the findings block / commit id. Keep this session open for the
> next round.

Keep one RC session open per job (one Allow card for the session); later rounds are new messages to it. The
workflow docs ([game-mcp.md](game-mcp.md), [blender-mcp.md](blender-mcp.md), [pc-critic.md](pc-critic.md),
[ship-review.md](ship-review.md)) use this template.

## Retired (kept for old branches)

`capture-run.ps1` and `push-captures.ps1` in [pc-capture-permissions/](pc-capture-permissions/) are no longer
installed in the capture folders (rule 15: rounds use the MCP tools) and their allow rules were never active in
auto mode anyway. `push-captures.ps1` pushed to `captures/<topic>` branches; old ones can still be read with
`git fetch origin captures/<topic> && git archive FETCH_HEAD ... | tar -x`.

## Two capture folders

Since 2026-12-11 there are two standing capture folders, both git worktrees of
`D:\Naval Wargame` with the same `.claude\settings.local.json` (the allow-list above):

| Folder | Use |
| --- | --- |
| `D:\Naval Wargame-deepseek` | capture folder 1 (also Takeru's DeepSeek/other-app folder) |
| `D:\Naval Wargame-capture2` | capture folder 2 |

- The coordinator hands each PC job one folder; two jobs can run rounds at the
  same time. Each folder is its own Remote Control folder: start the RC session
  with the folder the job was given. Rule 14b's standing approval covers both.
- Nothing in the tools names a folder: `.mcp.json` uses relative bridge paths, and the game and Blender MCP
  servers pick a free port and a fresh token per launch, so two sessions never
  collide.
- Both share one GPU (8 GB). Two capture rounds at once are fine; FPS checks and
  GPU bakes need the other folder idle (no game or Blender running there).
- Both share one `.git` (in `D:\Naval Wargame`), so a branch can be checked out
  in only one folder at a time. A job uses its own branch in the folder it was given;
  a second folder on the same job uses `claude/<job>-b`.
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

