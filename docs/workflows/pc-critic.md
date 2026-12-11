# Critic passes on the PC (findings back, pictures stay)

Use for every critic pass on in-game pictures (project rules 8c and 9): ship models, fix rounds, effects,
terrain. The Remote Control (RC) session on Takeru's PC takes the captures, runs a fresh Fable 5.2 critic on
them right there, acts as director, and sends the cloud thread only the kept findings. The cloud thread never
pulls images between rounds (no folder hand-back, no extra Allow card); at the end the RC session commits the
report shots to the job branch and the thread pulls them from git ([pc-capture-permissions.md](pc-capture-permissions.md)).

## Pieces

| Piece | Where | What |
|---|---|---|
| Critic agent | `.claude/agents/visual-critic.md` | Fable 5.2 (`model: fable`), tools `Read, Glob` only, fixed reply format (verdict, ranked lines, GOOD). A fresh context every call. |
| PC procedure | `.claude/skills/pc-critic/SKILL.md` (skill `pc-critic`) | What the RC session does: critic pack, spawn, director, `findings.md`, report block. |
| Bars | `docs/workflows/pc-critic/bar-ship.md`, `bar-visual.md` | The bar the critic judges against (from the asset design principles). A job may add its own bar file. |
| References | `docs/reference/<class>/refN.jpg` (in git), listed in `ships/review/classes/<class>.json` | Already on the PC after the branch checkout. |
| Captures | `captures\mcp\review\<class>\<tag>\` (`game_ship_review`), or any `captures\mcp\<topic>\<round>\` | Sheets, side-by-sides, full shots, `index.json`. |
| Findings | `findings.md` in the same capture folder | Critic's raw reply + director table. Git-ignored, stays on the PC. |

All of these come from the repository, so any capture folder has them once its branch contains this workflow.
Agents and skills load when the RC session starts; if the session started on an older checkout, the skill
tells it to fall back to `general-purpose` with `model: fable` and the agent file pasted in (same result).

## Who does what

- **Cloud thread:** builds, writes the brief, tracks the pass count (up to 2 per rule 8c/9), lists what it fixed
  before pass 2, acts on the kept findings, logs critic rounds in `time-log.md`.
- **RC session (PC):** checkout, build, import, launch, `game_ship_review`, then the `pc-critic` skill. It is the
  director because it can see the pictures: it opens each cited image and keeps only findings a player will
  notice. It does not fix anything unless asked.
- **Critic (Fable 5.2 subagent of the RC session):** gets only the question, bar, references, image paths and the
  brief's factual notes (and on pass 2 the fixed list). Never code, history or anyone's opinion.

## RC brief (copy and fill in)

> Work only in D:\Naval Wargame-capture2 (standing capture folder, Takeru's rule 14b; or D:\Naval Wargame-deepseek
> if the coordinator says so). Run each command on its own, exactly as written (no `git -C`, `cd &&` or scripts). `git fetch origin <branch>`; `git checkout -B <branch> FETCH_HEAD`; `dotnet build`;
> game_import. game_launch args "<sandbox flag> --sandbox"; game_ship_review ship "<class>" tag "<tag>"; game_stop.
> Then do a critic pass with the pc-critic skill (`.claude/skills/pc-critic/SKILL.md`): kind ship, folder
> captures\mcp\review\<class>\<tag>\, pass <1|2>, notes for the critic: "<facts, e.g. weapon sockets are empty
> on purpose>"<; pass 2: fixed since pass 1: "...", pass-1 kept findings: "...">. Reply with the report block
> only. Keep this session open for the next round.

For a non-ship look check, replace the review call with the job's camera and screenshot calls and say
`kind visual`, the folder, the images to judge and the question.

Keep one RC session open per job (one Allow card); later rounds reuse it with a new brief message. Stop it only
when the job is done. Final pictures: last brief has the RC session `cp captures/mcp/<...>.jpg docs/reports/<job>/`,
`git add docs/reports/<job>`, `git commit -m "..."`, `git push origin <claude/branch>`; the thread pulls from git.

## Findings format

The RC session replies with this block (the cloud thread copies the `KEEP` lines into its fix list and the next
brief's "pass-1 kept findings"):

```
PC CRITIC taoe pc1 pass 1 (critic Fable 5.2 via visual-critic, 6 min)
VERDICT: ...
KEEP
K1 | high | standard_16_rts300.jpg | aft third, port side | <what> | fix: <fix> | cost M | (C3)
DROPPED
C2 nitpick (...); C5 not visible in the image
GOOD: ...
SAVED: captures\mcp\review\taoe\pc1\findings.md
```

Severity: high = noticed at RTS range or a rule break (primitive, placeholder, floating/clipping, wrong layout);
med = visible at 100-200 m; low = extreme close-up only (usually dropped).

## Lessons

- First PC round (pc1, 2026-12-10 evening PT, T-AOE on main, capture2): checkout + build + import 0.5 min,
  review 1 min (48 shots in 11 s), critic 2.5 min, director 1.5 min; about 5.5 min from brief to findings, no
  permission prompt, no image pulled to the cloud. 10 critic lines, 7 kept, 3 dropped (one contradicted the
  reference, two extreme close-ups); the director downgraded one high to med. The kept list matched the T-AOE's
  known open item (turquoise hull under the water) and added real new ones (flat values at RTS, a bright bridge
  roof, missing bridge galleries).
- The RC session started before the checkout, so `visual-critic` was not in its agent list yet and the fallback
  (`general-purpose` + `model: fable` + agent body pasted) ran; the agent type showed up a few minutes after the
  checkout. Either route gives the same fresh Fable critic. Once this workflow is on main every capture folder
  has the agent at session start.
- `findings.md` writes need the `Edit(./captures/**)` allow rule that the capture folders' settings already have.
