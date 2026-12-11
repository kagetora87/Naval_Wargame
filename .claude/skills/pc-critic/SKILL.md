---
name: pc-critic
description: Run a critic pass on Takeru's PC (Remote Control session) on in-game captures you just took: fresh Fable 5.2 critic, you as director, findings only back to the cloud thread. Use when a brief says "critic pass" or "pc-critic".
---

# PC critic pass (run inside the Remote Control session)

Project rules 8c and 9: a fresh Fable 5.2 critic, given only the images, the references and the bar, then a
director keeps only findings a player will notice. Doing it here, next to the pictures, means the cloud thread
never pulls images between rounds. Full write-up: `docs/workflows/pc-critic.md`.

## What the brief gives you

- **kind**: `ship` (bar `docs/workflows/pc-critic/bar-ship.md`) or `visual` (bar `docs/workflows/pc-critic/bar-visual.md`),
  or a bar file the brief names.
- **folder**: where the captures are, e.g. `captures\mcp\review\<class>\<tag>\` (from `game_ship_review`).
- **references**: default for ships = every `ref` in `ships/review/classes/<class>.json` (`res://` = folder root).
- **question**: one sentence (default for ships: "Does this ship meet the bar against its references, and what
  must change before the owner sees it?").
- **pass**: 1 or 2. On pass 2, a **fixed** list (what the cloud thread changed since pass 1) and the pass-1 kept
  findings.
- Optional **notes for the critic** that are facts, not opinions (e.g. "weapon sockets are empty on purpose").

## Steps

1. **Critic pack.** List the folder. Take, as absolute paths: `sheet.jpg`, `sheet_refs.jpg`, every `*_side.jpg`,
   `standard_16_rts300.jpg`, `standard_17_rts600.jpg`, `standard_18_far.jpg`, `standard_13_waterline_stbd.jpg`,
   `standard_15_showthrough.jpg`, `standard_10/11/12_close_*.jpg` and every `rig_*.jpg`; plus the reference
   files and the bar file. Mention the folder so the critic can open any other shot from the sheets. For non-ship
   captures, the brief names the images.
2. **Spawn the critic** with the Agent tool: `subagent_type: "visual-critic"` if that agent is listed (file
   `.claude/agents/visual-critic.md`); if not (the session started before the branch had it), use
   `subagent_type: "general-purpose"`, `model: "fable"`, and paste the body of `.claude/agents/visual-critic.md`
   (below its front matter) at the top of the prompt. The prompt holds ONLY: that body (fallback only), the
   question, the bar path, the reference paths, the image paths and the folder, the brief's notes, and on pass 2
   the fixed list. Never add your own opinion, code, history, earlier critic text or the cloud thread's guesses.
   One critic per pass. Pass 2 is a new Agent call (fresh critic), never a continuation.
3. **Director (you).** For each critic line, open the image it names and look at the spot. Keep it only if:
   you can see it, a player would notice it (RTS shots, or the 100-200 m close quarters), it breaks a bar line,
   and it is not a re-raise of a fixed item that now looks right. Drop nitpicks, things caused by lighting,
   weather or compression, and things the brief says are out of scope. You may merge lines. You may add at most
   2 findings of your own, marked `D`, only if a player will clearly notice them. Keep the critic's fix
   suggestion unless it is plainly wrong; then write a better one.
4. **Save** `findings.md` in the capture folder: the critic's raw reply, then your table with keep/drop and why.
5. **Report** to the cloud thread with the block below as your reply (text only; no images, no uploads, no git
   push). Do not fix anything yourself unless the brief asks; the cloud thread builds.

## Report block

```
PC CRITIC <class or topic> <tag> pass <n> (critic Fable 5.2 via <visual-critic|general-purpose>, <m> min)
VERDICT: <critic's verdict, one sentence>
KEEP
K1 | high | standard_16_rts300.jpg | aft third, port side | <what> | fix: <fix> | cost <S/M/L> | (C3)
K2 | ...
DROPPED
C2 nitpick (<why>); C5 not visible in the image; C7 re-raise, fixed in pass 1 and looks right
GOOD: <critic's GOOD line>
SAVED: <folder>\findings.md
```

`(C3)` names the critic's line; `(D1)` marks your own. Severity is the critic's unless you changed it (then
say so). If the critic call failed or returned nothing usable, say so plainly; never write findings yourself
in its place.
