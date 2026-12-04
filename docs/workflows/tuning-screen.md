# Tuning screen (developer-only settings editor)

Use when adding a new weapon, sensor or unit that has tuning numbers, or when changing the Tuning screen itself.
The screen lets Takeru change every settings number while the game runs, and Save writes them into the project's
own `.tres` files, so they become the shipped values. Spec: `docs/specs/tuning_screen_design_spec.md`.

## Using it

- Run the game from the Godot editor binary (Play.bat, or F5 in the editor) and press **F1**.
- F2 (or a click) switches the keyboard between the panel and the game. While the panel has the keys, no test
  key or camera key acts.
- Changes apply at once. Save (Ctrl+S) writes the current file, Save all (Ctrl+Shift+S) every changed file.
  Then commit the `.tres` changes like any other change.
- Amber dot and amber label: changed, not saved. Row buttons: Revert puts back the saved value, Reset the
  default from the code (each shows only when it would change something). Ctrl+Z undoes, Ctrl+F searches all systems.
- Closing the window with unsaved changes asks first. The editor's Stop button cannot be caught: the amber
  "Tuning: n unsaved" chip at the top right is the reminder.
- Not in exported games: the autoload removes itself unless the run has the `editor` feature tag.

## Making a new system show up (no screen code needed)

**Standing rule (Takeru, 2026-12-04):** every new mechanic gets its numbers in a Tuning-visible settings file
when it is built, not hard-coded. That covers per-class numbers (aircraft flight, turret arcs and slew rates in
`ships/mounts/<class>/`) and shared rules (`ships/orders/rts_order_rules.tres`, `weapons/route_rules.tres`).

1. Put the numbers in a `[GlobalClass]` Resource with `[Export]` fields and a `.tres` beside it (as in
   [vertical-launch-missile.md](vertical-launch-missile.md) step 3). The screen finds every `.tres` with a
   script class anywhere under `res://` (except `captures/`, `addons/`, hidden folders).
2. Read the settings through the shared loaded instance (`GD.Load` / `ResourceLoader.Load`, cached), and read the
   numbers when they are used, not copied once at start, so edits are live. Values copied when something is
   created (a missile's range at launch) apply from the next one.
3. Write the comments for the screen, because they are its help text and its units:
   - One `/// <summary>` per field. A field with no comment directly after a commented one shares that comment
     (fine for min/max pairs with one unit); split the comment when the fields have different units.
   - Put the unit in brackets: `(m)`, `(s)`, `(m/s)`, `(deg)`, `(deg/s)`, `(mrad)`, `(dB)`, `(0-1)`, `(pixels)`,
     `(1/m)`, `(g)`. A comment starting "Seconds ..." gives `s`, "Rounds per minute" gives `rpm`. Units are never
     guessed from field names (except `...Mrad`, `...Db` and `...Chance`).
   - The words "Placeholder" or "Estimate" put a tag on the row; "Published" counts as sourced.
   - `[ExportGroup("...")]` becomes a collapsible heading; `PropertyHint.Range` adds a slider and clamps typing.
   - `DisplayName` (if the class has one) titles the system; otherwise the file name is tidied.
4. Check: `godot --headless --path . -- --tuning-selftest` prints every field with its group, unit, status and
   range, and round-trips a save on the chaff file (only the changed line differs; the file comes back
   byte-identical). Look for empty units where the comment should give one.

## Files

| Path | What |
|---|---|
| `dev/tuning/TuningCatalog.cs` | discovery, field descriptions from the property list and the source comments, in-place `.tres` save |
| `dev/tuning/TuningScreen.cs` | the panel (autoload `Tuning` in project.godot), keys, rows, undo, quit guard, capture run |
| `dev/tuning/TuningWidgets.cs` | style constants and theme, `NumberBox` (thin-space grouping, 1-2-5 stepping) |
| `dev/tuning/TuningSelfTest.cs` | headless check above |
| `dev/tuning/TuningPreview.cs`, `tuning_preview.tscn` | light scene for look captures (game screenshot as backdrop) |

## Look captures

The ocean scene does not reach the first shot inside the 2-minute limit on the cloud's software GPU, so look
captures use the preview scene with a PC game screenshot behind the panel (about 6 s):

```bash
TUNING_BACKDROP=/mnt/project-files/gun/pc1/pcg1_e_rts300.jpg timeout 120 xvfb-run -a -s "-screen 0 1920x1080x24" \
  $GODOT --path . --resolution 1920x1080 res://dev/tuning/tuning_preview.tscn -- --tuning-capture <tag>
```

Shots: `a_chaff` (as opened), `b_unsaved` (four edits), `c_gun` (long page scrolled), `d_search` ("range"),
`e_chip` (closed with unsaved edits). `SHOTS=ab` limits a run. The run puts every value back and saves nothing.
In the real game, `-- --tuning-open` opens the panel at start.

## Lessons

- Saving with `ResourceSaver` would rewrite the whole file and drop values equal to the code default. Writing
  only the `Name = value` lines in place (with `GD.VarToStr`) keeps the file's layout and makes the git diff
  show exactly the numbers changed; every field is written out, so a later change of a code default never
  silently changes a shipped value.
- `"res://".TrimEnd('/') + "/" + sub` gives `res:/sub`, which `DirAccess` cannot open: use `PathJoin`.
- A label with `ClipText` and `ShrinkBegin` collapses to zero width in an `HBoxContainer`; give it `ExpandFill`.
- The camera polls `Input.IsKeyPressed`, so key events being consumed by the panel is not enough: game code that
  polls keys checks `TuningScreen.HasKeys`.
- Windows checkouts have CRLF line endings (`core.autocrlf=true`). Save keeps the file's own line ending, or every
  line of the file shows as changed.
- Thousands of short-lived `Variant`s (the self-test reads every field of every file) left for the GC crash the
  exit (0xC0000005 in `Variant.Disposer.Finalize`) once .NET shuts down before the engine. `GameQuit` forces a
  collection while the engine is still alive.
