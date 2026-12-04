# Tuning screen: UX and design spec

A developer-only overlay for adjusting weapon, sensor and unit settings while the game runs. It exists only in editor and debug runs and is left out of release builds. Saving writes to the project's own settings files, so saved numbers are the shipped game values.

Items marked **(later)** are nice-to-have; everything else is the first build.

## 1. Opening, closing and placement

- **F1** opens and closes the screen. Closing only hides it: edits stay live and stay in memory.
- The screen is one panel docked to the right edge, **640 px wide, full height**. The left 1280 px of the game stays fully visible and nothing dims it.
- **F2** switches the keyboard between the panel and the game, as does clicking either one. The panel header shows which has the keys ("Keys: tuning" or "Keys: game"), and the panel border is lit only when the panel has them.
- While the panel has the keys, no game or test key fires (only F1 and F2 pass through). Mouse clicks and wheel over the panel never reach the game.
- When the panel is closed with unsaved edits, a small chip stays at the top right: "Tuning: 3 unsaved".
- Backquote is left unused because its position differs between keyboard layouts.

## 2. Layout

From top to bottom, the panel has four parts.

1. **Header (40 px):** title, key-owner indicator, search box.
2. **Body:** system list on the left (160 px) and fields on the right (480 px), each scrolling on its own.
3. **Help strip (84 px):** the full doc comment of the field under the mouse or keyboard focus, plus its raw name, range and default.
4. **Footer (44 px):** Undo, "Save all (n)", and the last status message ("Saved chaff_settings.tres. Remember to commit.").

**System list.** One row per settings file, found automatically and grouped by folder (Weapons, Crew, later Sensors and Units). The row name is the file's DisplayName if it has one, otherwise the file name tidied up ("gun_57mm_settings" becomes "Gun 57mm"). A system with unsaved edits shows an amber dot and a count. Twenty rows fit without scrolling.

**Fields pane.** At the top are the system name, its file path in small text, and the **Save** and **Revert file** buttons. Below, all the system's fields sit on one scrolling page under collapsible group headings (Engagement, Round, Cloud). Fields with no group come first with no heading. Collapsed groups are remembered for the session.

## 3. Field rows

Each row is 32 px high and reads left to right: unsaved dot, label and status tag (190 px), control, unit, then the two small row buttons.

| Field type | Control |
|---|---|
| Decimal with a range hint | Slider (130 px) plus number box. The slider snaps to the hint's step and typed values are clamped to the range. |
| Decimal with no range hint | Number box only. No slider, because an invented range would mislead. |
| Whole number | Number box with step 1, plus a slider when it has a range (Rounds per response, 1 to 6). |
| On/off | Toggle switch showing On or Off. |
| Text | Text box, applied on Enter or when focus leaves. |
| List of text | One text box with comma-separated items. **(later)** One chip per item, with suggestions taken from values in other files, so seeker type names cannot be mistyped. |
| Choice (enum) | Dropdown. |
| File path | Text box showing the file name, full path in the help strip, red outline if the file does not exist. **(later)** Browse button, and a play button for sounds. |

**Number boxes.**
- Digits are right-aligned, with thousands separated by a thin space (185 000), and typing accepts either form.
- Up and Down arrows step the value. With no range hint, the step is about 1% of the current value, rounded to a 1, 2 or 5 figure (185 000 steps by 2 000; 0.35 steps by 0.005). Shift gives ten times the step, Alt a tenth.
- The mouse wheel never changes a value, so scrolling the page cannot alter settings.
- Values are shown in the unit they are stored in, with no conversion to km or percent. **(later)** A secondary read-out such as "185 km".

**Units.** The unit is read from the bracketed unit in the doc comment ("Range (m) at which...") and shown in grey after the number box: m, s, m/s, deg, dB or 0–1. If the comment has none, nothing is shown. Nothing is guessed from the field name.

**Labels.** PascalCase names are split into words in sentence case, keeping abbreviations and numbers together: "FireRangeSupersonic" becomes "Fire range supersonic". The raw name appears in the help strip and is matched by search.

**Doc comment and status.**
- The help strip shows the comment for the hovered or focused field. It is used in place of tooltips because it also works from the keyboard and never covers the game.
- A comment containing "Placeholder" or "Estimate" puts a small text tag after the label: **placeholder** (violet) or **estimate** (grey-blue).
- **(later)** A filter to show only placeholders.

**Live effect.** Every edit applies to the running game at once. Some values only affect things created afterwards (the next round fired, the next chaff cloud), so the header notes: "Some changes show on the next shot."

## 4. Changed, saved and default

Each field has three values. **Current** is what the game is using now. **Saved** is what is in the file on disk. **Default** is the value built into the code, which a brand-new settings file would have.

- **Unsaved (current differs from saved):** amber dot before the label and the label in bold. The row's **Revert** button appears and puts back the saved value.
- **Differs from default:** the row's **Reset** button appears and puts back the default. The button being there is the indicator; the help strip states the default value.
- Neither button is shown when it would do nothing, so an untouched row stays clean.

**File actions.**
- **Save** writes the current system's file.
- **Revert file** reloads the file from disk, after a confirmation.
- **Save all** writes every file with unsaved edits.
- **(later)** Reset a whole file to defaults.

After a save, the dots clear and the footer names the file saved. Saving overwrites the file on disk. **(later)** A warning if the file changed on disk since it was loaded.

## 5. Undo

- Ctrl+Z undoes the last change anywhere in the screen, and jumps to and briefly highlights the field.
- A slider drag counts as one step. Per-field Revert and Reset are undoable.
- Revert file and Save are not undoable, and Revert file clears that file's undo steps.
- A text box being typed in undoes its own typing first.
- **(later)** Redo with Ctrl+Y.

## 6. Search

- Ctrl+F jumps to the search box.
- Typing filters across all systems at once, matching labels, raw names, group names and doc comment text.
- Results are listed under system headings and can be edited in place. The system list shows a match count per system.

## 7. Unsaved-changes warning

- Closing the panel with F1 gives no warning, because nothing is lost; the "unsaved" chip remains.
- Quitting the game window with unsaved edits asks: **Save all and quit**, **Quit without saving**, or **Cancel**.
- Stopping the run from the Godot editor's Stop button kills the game with no chance to ask, so unsaved edits are lost. The amber chip is the only guard. **(later)** Keep a draft of unsaved edits and offer to restore it on the next run.

## 8. Keyboard

| Key | Action |
|---|---|
| F1 | Open or close |
| F2 | Switch keys between panel and game |
| Tab, Shift+Tab | Next or previous field |
| Up, Down (Shift ×10, Alt ×0.1) | Step a number |
| Enter | Apply the typed value |
| Esc | Cancel typing; otherwise clear the search; otherwise close |
| Ctrl+F | Search |
| Ctrl+S, Ctrl+Shift+S | Save this file, save all |
| Ctrl+Z | Undo |
| Ctrl+PageUp, Ctrl+PageDown **(later)** | Previous or next system |

## 9. Visual style

The panel must stay readable over bright sea and sky, so it is nearly solid, with no blur or see-through text areas.

- **Panel:** dark slate `#151B23` at 94% opacity, with a 1 px lighter line on its left edge. Alternate rows are very slightly lighter. Group headings sit on a `#1F2833` band.
- **Text:** main `#E6EAF0`, secondary (units, paths, help) `#9AA7B5`.
- **Accents:** focus and sliders in calm blue `#5AB0E0`; unsaved in amber `#F0B040`; placeholder in violet `#B49AE6`; estimate in grey-blue `#8FA3B8`; errors in red `#E8695A`; the "saved" message in green `#6CC08B`.
- Colour is never the only signal: every state also has a dot, a word or a button.
- **Font:** the project's UI font or Godot's default. Body 15 px, secondary 13 px, headings 17 px.
- **Sizes:** rows 32 px, buttons and click targets at least 28 px, number box 84 px wide.
- **Motion:** none, apart from a 150 ms highlight when undo jumps to a field.
- **(later)** Drag the panel's left edge to resize it, and dock it on the left.

## 10. Build order

1. Panel, F1/F2, key capture, system list from discovered files.
2. Field rows for all types, labels, units, help strip, live apply.
3. Unsaved tracking, per-field Revert and Reset, Save, Revert file, Save all, the chip.
4. Search, undo, quit warning.
5. Items marked **(later)**.
