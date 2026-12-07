# Hull markings and the ship registry

Use when a ship class gets hull numbers or a name, when adding a navy, or when a ship needs renaming.
Names and numbers are not baked into hull textures. The game paints them at runtime as decals from a ship
database, so renaming or renumbering a ship is a data change, live in game. Spec:
`docs/specs/hull_markings_design_spec.md`.

## Pieces

| Path | What |
|---|---|
| `ships/markings/ship_registry.json` | the ship database: Id, ClassId, Navy, Prefix, Name, LocalName, Designation, HullNumber |
| `ships/markings/ShipRegistry.cs` | load/save, `Claim` (spawn: RegistryId or next free record of the class), `Assign`, `Add`, `NotifyEdited` |
| `ships/markings/styles/<navy>_markings.tres` | `NavyMarkingStyle`: fonts (variable-font weight/width), colours per scheme, shadow, wear |
| `ships/markings/classes/<class>_markings.tres` | `ClassMarkingLayout`: target hull meshes, spots (bow, quarter, transom, deck) with station, height, size, scheme |
| `ships/markings/MarkingText.cs` | paints text on the CPU from the font's own glyph cache (works headless), shadow, wear |
| `ships/markings/ShipMarkings.cs` | finds the hull surface by ray against the target meshes and places the decals |
| `ui/tactical/ShipRegistryPanel.cs` | in-game editor (RENAME on the ship card; SHIP REGISTRY in the main menu) |
| `assets/fonts/markings/` | OFL fonts (Russo One, Archivo, Saira) with their licences |

Ships find their class from the model folder (`assets/ships/ddg51/ddg51.gltf` -> `ddg51`), so any model with
a layout file gets markings; nothing is per ship in code. Scenarios pick a ship with `RegistryId` on the unit
(Scenario editor: "Ship" dropdown); empty means the next free record of the class.

## Adding a class

1. Find the hull's mesh node names (`TargetMeshes`) and the deck edge height at the mark stations
   (the probe in step 2 or the class spec). Waterline is y = 0, midships is the model origin, bow is -Z.
2. Write `ships/markings/classes/<class>_markings.tres` from the class spec or a Fable spec pass over the
   reference photos (positions, sizes, scheme). Heights are mark centres; check them against the model's
   real deck edge, not the spec's assumed one.
3. Remove any baked number or name from the class's `texgen.py`, regenerate the textures and copy only the
   changed PNGs (diff every output against the installed set; only the marked maps should change).
4. Add records to `ship_registry.json`.
5. `godot --headless --path . -- --markings-selftest` (add the class to `Classes` in
   `dev/markings/MarkingsSelfTest.cs`): every spot must find the hull, sit on the right side and station,
   project inward and stay level.
6. On the PC: `--capture-markings <tag>` (add `--type054b` for the 054B slot) for close-ups of every mark, an RTS
   view, the registry panel and a rename. Critic pass on those shots.

## Adding a navy

Copy a style `.tres` to `styles/<navy>_markings.tres`, pick OFL fonts that match the reference lettering
(put the font and its OFL.txt in `assets/fonts/markings/`), set the colours. Records use the navy key.

## Notes

- Decals only land on render layer 20, which the target hull meshes join, so marks never spill onto water,
  crew or deck fittings. Holes and scorch decals still use layer 1.
- The text right axis is forced horizontal, so numbers stay level on flared, tapering bows.
- Edits on the Tuning screen (F1) to styles and layouts repaint live (checked every 30 frames).
- Registry saves go to `res://` in editor runs and to `user://ship_registry.json` in exported games.
  Exports must include `*.json` in the export filter for the default database.
- `RtsCamera.HoldFocusY` keeps a close-up capture's focus height (the camera otherwise eases it to sea level).
- Orientation: a side mark's frame is laid on the plating (Y = plane fitted to hull points across the
  mark, X level, Z down the plating). Projecting straight athwartships keeps strokes in frame planes, and
  on a flared, tapering bow that reads as italic on one side and back-slanted on the other. The self-test
  measures each mark's lean on the plating and checks that port and starboard mirror each other.
