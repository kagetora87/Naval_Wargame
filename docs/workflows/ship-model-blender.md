# Ship model from reference photos (Blender scripts -> Godot)

Use for any new ship (or other rigged vehicle) model. First used for the Independence-class LCS 2,
built in about 80 minutes from 5 photos. Every step is a script, so a rebuild is one command and the
whole model can be changed by editing numbers.

## Files

| Path | What |
|---|---|
| `docs/reference/<ship>/` | Takeru's reference photos, renamed by view |
| `docs/specs/<ship>_design_spec.md` | Fable 5.2 design spec (forms, sizes, attach points, materials, LOD budgets) |
| `tools/blender/lcs2/lcs2lib.py` | Helpers: spec-to-Blender coords, `Part` (box/cyl/dome/tube/loft into one mesh with per-face materials), pivot empties |
| `build_hull.py` | Hull as one constant-topology loft of station sections, outriggers lofted and boolean-unioned |
| `build_super.py` | Superstructure as plan-view rings lofted in height (faceted walls, lean) |
| `build_fittings.py` | Weapons, sensors, mast, rails, nets, clutter, emitter empties |
| `run_all.py` | Runs the three builders, assigns materials by face orientation, hard edges by angle, saves `lcs2.blend` |
| `texgen.py` | numpy texture generator: paint, non-skid, flight deck markings, hull side map (two rows so the hull number reads on both sides), glass, louvres, nets |
| `finish.py` | Materials, projection UV1, one packed UV2 atlas, Cycles AO bake to UV2, far LOD (joined + decimated), glTF export |
| `sweep_check.py` | Every mount through its full train/elevation range, doors 0-1, radars a full turn; BVH overlap against everything else |
| `render_refs.py` | Same-angle renders against each reference photo (workbench or Eevee) |
| `build.sh` | geometry -> textures -> finish -> install into `assets/ships/lcs2/` (`./build.sh notex` skips textures) |
| `ships/ModelRig.cs` | Generic Godot rig, driven by node names (below) |

`tools/.gdignore` keeps Godot from importing the Blender outputs; `tools/blender/lcs2/.gitignore` keeps
`out/`, `tex/` and `.blend` files out of git (they are rebuilt).

## Steps

1. **Spec.** A Fable 5.2 subagent gets only the photos and the ask and writes the spec. Override it where
   Takeru's ask differs (LCS 2: the spec made NSM fixed; Takeru wanted every launcher to slew).
2. **Base forms.** Build hull and superstructure, then render the same angles as the photos
   (`render_refs.py`) and fix proportions before any detail. On LCS 2 this caught the weapon layout:
   the photo shows the NSM racks on a raised deck right in front of the bridge, so the Hellfire module
   went ahead of the gun.
3. **Fittings.** Every moving part is its own object with its origin on the pivot axis:
   `X` (empty at the mount) -> `X_Train` (turns about up) -> `X_Elev` (turns about the across axis).
   Spinning radars are `X_Rot` under an `X` empty. Hinged covers are `*_Door_P/S`. Emitter points are
   empties named `Exhaust_*`, `Jet_*`, `*_Muzzle`, `SSMM_Cell_NN`.
4. **Sweep check.** `blender -b lcs2.blend --python sweep_check.py`. Fix every hit by moving parts or
   narrowing limits, and keep the limits in `sweep_check.py` and the class's mount files
   (`ships/mounts/<class>/*.tres`) identical.
5. **Textures and finish.** `./build.sh`. AO is baked once for the whole ship into one UV2 atlas, which
   every material reads (glTF occlusion on texCoord 1; `ModelRig` sets `ao_on_uv2`).
6. **Godot.** Set `Ship.ModelPath` to the `.gltf`. Import with the GPU console exe
   (`Godot_..._console.exe --path . --import`, not headless). Capture with `-- --capture-lcs2 <tag>`
   (`SHOTS=abc` to pick shots).
7. **Critics.** Up to 2 Fable 5.2 critic passes on in-game captures (images, references, bar only). On pass 2,
   list what was fixed so it is not re-raised. Act as director: keep what a player would notice.
8. **FPS.** `-- --fps-lcs2` measures the model shown / hidden / shown at close, RTS and far zoom in one run.

## Rig conventions (ships/ModelRig.cs)

- Controls are 0-1. `SetMount(name, train01, elev01)`: train01 0 = stowed, v turns v x 360 deg clockwise from
  above, and blind arcs clamp to the nearest limit. elev01 0 = stowed, 1 = max, negative = depression.
  `SetDeploy(0..1)` opens hinged covers.
- Limits, slew rates and `StowYaw` come from one `MountSettings` file per mount, and radar rpm from one
  `SpinnerSettings` file per antenna, in `res://ships/mounts/<class>/` (class = the model's folder name, or
  `Ship.MountsDir`). They show on the Tuning screen (F1) and apply live. `ModelRig.Limits` / `SpinRpm` are only
  fallbacks for classes without files.
- `StowYaw` lets a mount built facing forward stow facing aft (SeaRAM).
- LOD: `*_Far` mesh from `FarDistance` (1400 m). Fine parts (rails, fittings, lattice, small sensors) hide at
  450 m and cast no shadow. Godot's import auto-LOD handles the middle ranges.
- Smoke: GPU particles at every `Exhaust_*`, lit, world-space so plumes trail, amount scaled by ship speed.

## Lessons

- In Blender 5.x, `bmesh.from_mesh` does not fill face normals: call `bm.normal_update()` before reading
  `f.normal` or edge angles. Without it, material-by-orientation and hard edges silently do nothing.
- `mesh.materials.clear()` resets polygon material indices. Append materials first, then set indices.
- Set an image's colour space before writing pixels, then call `img.update()` before `save()`, or the PNG is black.
- `BVHTree.FromObject` is in object space. For overlap tests between objects, build from a bmesh transformed by
  `matrix_world`.
- Export glTF + separate PNGs, not GLB: Godot extracts GLB-embedded images to new files, which doubles the repo size.
- Sunlit haze grey clips to white in game at about sRGB 150. About 128,126,120 (warm) reads like the photos.
