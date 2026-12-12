# Ship model from reference photos (Blender scripts -> Godot)

> Captures (2026-12-10): every ship now uses the standard ship review ([ship-review.md](ship-review.md)). Where the
> sections below name `--capture-<ship> <tag>` with `SHOTS=` letters, that command now runs the review for that
> class (`REVIEW_ONLY=` replaces `SHOTS=`), and the shots listed there live in `ships/review/classes/<class>.json`.

> Shared ship kit (2026-12-11): start every new ship with `tools/blender/shipkit/new_ship.py` and build it with the
> kit ([ship-kit.md](ship-kit.md)). The per-ship helper copies described below (lib, finish, geom/sweep checks) now
> live in the kit; hand-made textures go in the kit's library or are pinned, never overwritten by a build.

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

## On Takeru's PC: use the Blender tools

PC bakes, renders and live modelling go through the `blender` MCP tools ([blender-mcp.md](blender-mcp.md)) in the Remote
Control session, not shell commands: `blender_build ship "<ship>"` runs the `build.sh` below (bake cache and GPU bake
included) as a job, `blender_launch` opens the ship's .blend in a window Takeru can watch, `blender_run_script` runs
`render_refs.py` / `sweep_check.py` / `geom_check.py` on it, and `blender_render` / `blender_screenshot` return pictures.
Cloud builds keep using `BLENDER="python3 ../bpy_cli.py" ./build.sh`.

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
   (`Godot_..._console.exe --path . --import`, not headless). Capture with the standard ship review
   ([ship-review.md](ship-review.md)): write `ships/review/classes/<class>.json` (model, size, one shot per
   reference photo, detail and rig shots), then on the PC `game_ship_review ship "<class>"` through the game MCP
   (or `-- --capture-review <class> <tag>`). No per-ship capture code any more; the old `--capture-<ship>` modes
   below run the review.
7. **Critics.** Up to 2 Fable 5.2 critic passes on in-game captures (images, references, bar only). On pass 2,
   list what was fixed so it is not re-raised. Act as director: keep what a player would notice. Run them on the
   PC in the same RC session as the review ([pc-critic.md](pc-critic.md)): the session runs the `pc-critic`
   skill on its own `game_ship_review` folder and sends back only the kept findings, so no images are pulled
   between rounds.
8. **FPS.** `-- --fps-lcs2` measures the model shown / hidden / shown at close, RTS and far zoom in one run.
9. **Checks before merge.** `python3 tools/gltf_checks.py assets/ships/<ship>/<ship>.gltf` after each export (BC7,
   AO, far LOD, triangles, coplanar, floating pieces, waterline); the merge itself goes through
   `python3 tools/premerge_check.py` (docs/workflows/premerge-check.md).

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

## Second ship: Arleigh Burke Flight IIA (tools/blender/ddg51)

Rebuilt from 3 photos after a critic rejected an outside blockout (wrong variant, primitives). Same steps,
with these changes that later ships should copy:

- **Coordinates.** Build directly in Blender = spec space (+Y bow, +X starboard, +Z up, Z 0 waterline). Godot's
  glTF import gives the same frame as the LCS 2, and there is no axis conversion to get wrong.
- **`ddglib.py`.** Station table with monotone cubic interpolation (`pchip`), `section(y)` with a constant
  point count (V forward, U amidships, flat aft; knuckle crisp forward and fading aft; cambered deck),
  `hull_hb(y, z)` so deckhouse walls can sit flush on the deck edge, `yloft` deckhouse blocks lofted along Y
  (tumblehome lean, chamfered ends by shrinking the end stations, raked end faces), `Part.lathe/dome/plate`.
- **Transom.** The first hull ring is a full section moved onto the raked transom plane (`transom_y(z)`),
  capped; the stem collapses to a 0.1 m strip so the loft keeps one topology.
- **Text in textures.** The cloud `bpy` module has no GPU, so the Workbench text render fails;
  `texgen.py` draws hull numbers and the transom name with PIL (falls back to Blender on a desktop).
- **Unique deck maps.** Foredeck (gun circle, VERTREP box) and flight deck (circle, lineup, foul line) get
  their own UV modes in `finish.py`; transom faces get `M_Transom`.
- **Sweep check baseline.** `sweep_check.py` records the contacts in the stowed pose first and reports only
  new ones, so pedestals standing on decks need no exclusion lists.
- **Fine parts.** Builders mark small parts with `fine(...)`; `post.py` renames them `Fine_*`, and
  `ModelRig.Fine`/`NoShadow` hide them past 450 m and keep them out of sun shadows (generic, no per-ship list).
- **Cloud build.** `pip install bpy`, then `BLENDER="python3 ../bpy_cli.py" ./build.sh`. AO 4096 at 24
  samples takes about 10 minutes on the cloud CPU (2048/16 about 2 minutes for look checks).
- **Captures.** `-- --ddg51` swaps ship 0 for the DDG; `-- --capture-ddg51 <tag>` (SHOTS=a..o) gives the
  three reference angles, RTS heights, far LOD, close-ups and a trained/hangars-open pose. The ocean scene
  does not reach the first shot within the 2-minute limit on the cloud, so captures run on Takeru's PC.
  `-- --fps-ddg51` times the model shown/hidden/shown at close, RTS and far zoom.
- **Owner's reference renders.** When the owner sends better references mid-build (here DDG-81 model renders
  for the superstructure layout), save them as `docs/reference/<ship>/refN_*.png`, add same-angle shots to
  both `render_refs.py` and the capture mode, and note the changes as a spec revision.
- **PC import cache.** Before a PC capture, import twice with the GPU console exe and check that
  `.godot/imported` holds a `<ship>.gltf` cache newer than the pull. A stale cache pointing at deleted
  textures hangs the scene with no ship until the time-out.
- **Keep the .import files.** `build.sh` overwrites only the gltf, bin and pngs, so the BC7 settings in the
  committed `.import` files survive a rebuild.
- **Panels on leaning chamfers.** `ylr` moves every wall's top inboard in x only, so a 45-degree chamfer leans
  along x, not along its normal. Panels placed on it (SPY arrays) must use that plane or half of them sinks
  into the wall; measure the panel-to-wall distance in Blender rather than trusting a render.
- **Mesh nets.** Keep the alpha cover of a net texture around 25% so the mips stay under the alpha-scissor
  threshold; a dense grid turns into a solid black wall at range.


## Third ship: Type 054B Jiangkai III (tools/blender/type054b)

Same pipeline as the DDG; `jklib.py` is the DDG library with a station table for a flared, knuckled frigate hull.
Run: `BLENDER="python3 ../bpy_cli.py" ./build.sh` (texgen + AO 4096/16 about 15 minutes in the cloud).
Game: `-- --type054b`, `-- --capture-type054b <tag>` (SHOTS=a..m; m = gun cradle at three elevations),
`-- --fps-type054b`. Mount files in `ships/mounts/type054b/`.

- **Generic covers and sliding doors.** Any node `X_Cover_*` is a hinged cover about its local X, opening by
  its glTF extras `open_deg` (fallback 110); `X_Slide_*` slides along its local X by extras `slide_m`. Both join
  deploy group `X`, so `SetDeploy("VLS"|"Hangar"|"BoatBay"|...)` needs no per-ship code. Set the extras as
  custom properties in Blender (`ob["open_deg"] = 90`).
- **Gun cradles (lesson from Takeru, also open on the DDG and LCS).** A barrel must never be glued to the
  gunhouse face. Build: a slot down the front face and back over the roof, cut into the shield's loft rings
  (a notch whose depth collapses to zero behind the slot, then weld), bearing housings on the slot cheeks,
  and an `_Elev` holding a trunnion drum, cradle body, recuperator, rounded mantlet and barrel, pivoting
  on the trunnion axis. Size the slot from the cradle's swept envelope at min and max elevation.
- **In-mount sweep.** `sweep_check.py` now also swings every `_Elev` through its whole range against its
  own `_Train` and the train's other children (the ship-wide sweep skips those). It caught an HHQ-10 carriage
  clash above 13 degrees on its first run.
- **Embarked helicopter.** `Helicopter.ResolveHostDeckGeometry` picks the hangar and spot by model path;
  a new class needs its own branch, or the helo parks at another ship's deck coordinates (here on the roof).
- **Capture camera.** `RtsCamera` eases `Focus.Y` back to 0 within a few frames, so close-ups of raised
  parts must be framed from above (pitch -30 or steeper), not level with the part.
- **Pale paint.** Sunlit greys above about 165 sRGB clip in game; 158,162,164 reads as the pale 054B grey.

## Fourth ship: LHA America class (tools/blender/lha)

Same pipeline; `lhalib.py` is the 054B library with a station table for a big-deck hull (flight deck slab on a
soffit, stern galleries). Run: `BLENDER="python3 ../bpy_cli.py" ./build.sh` (texgen ~1.5 min; AO 4096 bake is
the long step on this many parts). Checks: `sweep_check.py`, `geom_check.py` (coplanar, floating pieces, and
parts other than the hull dipping under the waterline). Game: `-- --lha` puts it in the big-deck slot (4),
`-- --capture-lha <tag>` (SHOTS a..p; l = elevators down, m = mid-travel, n = doors closed + mounts trained,
p = hull numbers), `-- --fps-lha`. Mount files in `ships/mounts/lha/`.

- **Layout from oblique photos.** A spec writer working from photos can place things inside each other (here the
  forward mast inside a stack). Re-derive the island, mast and elevator stations from the broadside photos
  (ref4, ref8) before building, and list what stays uncertain for the report.
- **Working elevators and other machinery: sequenced slides.** `X_Slide_*` extras now take `lift_m` (local up),
  `fwd_m` (local forward) and `slide_m` (local X), plus `win0`/`win1`: the part of the group's 0-1 value over
  which this part moves. One group then runs a sequence: `Elevator_S` = guard rails rise (0-0.08), platform
  travels 9.5 m (0-1), sill plate drops (0.92-1). Groups starting `Elevator` move at 0.07/s (~14 s a trip).
  Weather doors (`HangarDoor_S`) and hangar cranes (`Hangar_Crane_n`) are separate groups.
- **Openings cut, not painted.** `post.py` boolean-cuts the hangar volume, both side openings, the boat bays
  and the stern recess out of the hull, then assigns hangar materials by face position, so the hangar is real
  and visible through the openings when an elevator is down.
- **Aircraft hooks without logic.** Empties for `Spot_n`, `Park_*`, `Hangar_Spot_*`, `Hangar_Park_n`,
  `Lane_*` (polyline empties, +Y = heading) and `Elevator_X_Attach` (rides the platform) are where deck
  handling code will attach aircraft later.
- **Double-sided nets.** Build nets and radar mesh as one face: alpha materials export double-sided, and a
  reversed twin face becomes a same-facing duplicate after `recalc_face_normals` (z-fighting).
- **Island numeral.** `ClassMarkingLayout` gained an Island group (port face, by station and height); list
  the island mesh in `TargetMeshes`.

## Fifth ship: Type 055 Renhai (tools/blender/renhai)

Same pipeline; `rhlib.py` holds the 24-station hull table (half-breadths at waterline, knuckle and deck edge,
knuckle height, keel), `wall_x(y, z)` for the flush side that carries up from the hull into the superstructure,
and the deck height table. Run: `BLENDER=... AO_SIZE=4096 AO_SAMPLES=64 ./build.sh` (final bake on Takeru's PC
GPU with Blender 5.3; cloud `python3 ../bpy_cli.py` with AO 2048/8 for previews only). Game: `-- --renhai`
(destroyer slot), `-- --capture-renhai <tag>` (SHOTS a..p; l0-l3 hangars 0/50/100%/inside, m/m2 VLS open,
n boat bay open, p/p2 numbers), `-- --fps-renhai`.

- **Weapons made elsewhere go in as sockets.** When Takeru makes a weapon himself (Gemini here: H/PJ-38,
  Type 1130, HHQ-10, Type 726), the ship gets only `Socket_<Name>` empties (mountlib.socket, kind = the module
  folder in `ships/mounts/kinds`) at the schematic's positions, plus a seat ring. Merge main before captures so
  the modules fill in.
- **Roll-up doors.** The curtain is split into horizontal panels; each panel is an `X_Slide_*` with `lift_m` =
  its distance to the top and a `win1` so the lowest panel moves over the whole 0-1 range and the top one only
  at the start. The panels rise into a closed drum housing (excluded from the sweep check against the panels).
  Keep the panels flat and put the slats in a normal map: 0.1 m geometric slats shimmer (moire) at range.
  Groups `Hangar*` / `BoatBay*` move at 0.12/s.
- **Flush faces must still read.** Flush square arrays vanish into the wall at RTS range unless they are a
  shade lighter and smoother than the paint and sit in a thin dark frame (6 cm, a little less proud).
- **Sloped faces catch the sun.** A face tilted toward the sky (here a 33-degree rake at the end of the slab)
  renders near-white in game. Keep bulkheads near vertical unless the reference shows a slope.
- **Seams as grooves.** Raised weld lines in the normal map read as light tile lines; use shallow grooves and
  a slightly darker albedo line, and keep the per-plate tint under about 1%.
- **Anchor pockets follow the flare.** Place pockets and anchors from `hull_hb(y, z)` at their own height, not
  from the knuckle half-breadth, or they float off a flared bow. Keep them forward of the hull number.
- **Open the VLS top.** Build the plinth top as a grid with the cell openings left out, or the open lids show
  a flat floor.

## Sixth ship: Type 071 Yuzhao LPD (tools/blender/yuzhao)

- Same pipeline as the Renhai (bakecache, PC bakes, sockets for Takeru's weapon modules). PC round = build.sh + import twice + capture; incremental bakes took 21 s to 5.5 min vs 7.3 min full.
- Well deck: `WellGate_Cover_Upper/_Lower` covers with `win0`/`win1` windows of one 0-1 group and a per-group `rate` extra (ModelRig reads both). Landing craft get spot/lane empties only (`WellDeck_Spot_n`, `Lane_Well_n`).
- Open water inside a hull: add a `WaterMask_*` empty with extras `half_x`, `half_up`, `half_fwd`. ModelRig registers it in `Ocean.DryVolumes` and the ocean shader discards inside (max 8 boxes nearest the camera).
- Plan views: check which edge of a top-plan reference is starboard before placing side gear (ref13's top edge was starboard).
- Traps found here:
  - New texture `.import` files must be copied from a path-less template. Copying one with `uid=`, `path=` and `source_file=` lines gave six textures the same UID, so Godot drew the wrong texture (solid yellow rings). Then run `python3 tools/godot_imports.py fix assets/ships/<ship>` before committing: it fills in a fresh unique uid, path and dest exactly as Godot writes them. A path-less file left in git is rewritten by every PC import and blocks branch switches (2026-12-10: ~315 files per round).
  - `lathe()` caps a 2-point annulus into a filled disc; pass `caps=False` for painted rings.
  - Material rules keyed on a room's box (hangar, boat bay) also catch the outer wall's boolean-cut triangles. Exclude faces that face out of the room, or the wall shows triangles in a second paint.
  - Hard-edge rule: measure the area of the whole flat region, not each triangle.
- FPS (yz6, RTX PC): +1.5 ms close (~10%), under 1 ms at RTS and far (noise).

## Seventh ship: Type 052D Luyang III (tools/blender/luyang3)

- Same pipeline as the Yuzhao (Fable spec from refs only, cloud build, PC bakes and captures, 2 Fable critics, sockets). Full PC bake 13.7 min (AO 4096/64).
- Hull: one constant-topology loft of station sections; the side above the knuckle is a flush wall (`wall_x`, 8 deg lean) that the bridge block, forward base and hangar block reuse, so the superstructure sides are the hull plating carried up. Check the profile with an orthographic render against the flat profile ref (`render_refs.py ortho_port`) before trusting a critic's height reading from a perspective capture.
- Roll-up hangar door like the Renhai (16 `HangarDoor_Slide_NN` panels into a drum); the drum needs a cavity cut in the upper hangar block or every panel hits it in the sweep.
- Missing large sensors/weapons are sockets with a kind that has no module yet (`type366`, `type344`, `type364`, `type517`, `yu7_triple`): the game logs "no model yet" and skips them, ready for Takeru's modules. `mountlib.fit_preview` now imports a module's glTF when it has no .blend (Gemini modules), so the sweep covers them.
- Critic lessons: a "seam" across an array was a whip antenna standing in front of it; arrays need to be clearly lighter with a raised frame to read; decks must be about 0.4x the side brightness or the ship reads as one grey mass at RTS range; the flush side plating ends in concave fairings, not vertical edges.
- Bake cache fix: change detection now works per 3 m cell (`_cell_sig`): a change to a ship-long part (rails, deck fittings) used to dirty every part inside its bounding box (150 of 156 re-baked); now only parts near the changed cells (a moved whip: 6 of 158).

## Eighth ship: Type 056A Jiangdao II (tools/blender/jiangdao)

- Same pipeline as the Luyang III (refs only to a Fable spec, cloud build, PC bakes and captures, 2 Fable critics, sockets). Full PC bake 6.3 min, incremental 4.9 min.
- Aft "hangar" doors are roll-up shutters onto torpedo bays: `TorpDoor_P/S_Slide_01..12` into a drum housing, fixed triple tubes inside pointing outboard with `Torpedo_{P,S}_Muzzle_n` empties, and a top-hinged hull flap per side (`TorpPort_P/S_Cover_1`, 95 deg). Read the user's description of a space before trusting what a reference picture suggests.
- Funnel and other tapered blocks: drive the shape and every fitting on it from one function (`funnel_rect(z)`, `funnel_normals()` in jdlib) so a reshape moves the louvres and boxes with it.
- Window bands: keep the recess face vertical and put the glass on that plane plus 1-2 cm. A leaning recess buried the top half of each pane (critic read them as slits).
- Plate dishing ("oil-canning"): `dents()` in texgen, one bowl per plate cell, random depth with many near-flat cells, domain-warped. Normal-map slope is per pixel, so amplitude must scale with pixels per metre; at ~70 px/m an amplitude of 0.4 reads as real plating, 1.0 looked quilted.
- Trap: material rules meant for the transom (by x/z box) also caught bow faces where the hull narrows to the same x, painting a black streak and a stair-stepped dark patch round the bow number. Bound every stern rule in y as well. Before blaming shadows or AO for a dark patch, sample which material and AO texel the faces actually get.
- FPS (jd3, RTX PC, editor binary): +1.2 ms close, +0.6 ms RTS, +0.3 ms far, all within noise. Final bake 4.3 min incremental.
- Missing modules (empty sockets): type360, tr47c, hpj17 x2, yj83_twin x2, satcom_dome x2. The reused ak176 and HHQ-10 modules differ from this class (refs show the faceted H/PJ-26 76 mm and an 8-cell HHQ-10).

## Ninth ship: China Coast Guard Shucha II cutter, hull 1301 (tools/blender/shucha)

- Same pipeline as the Jiangdao. No weapons or big sensors, so no sockets: two rigged water monitors (`Monitor_P/S` train/elev/muzzle) and a roll-up store shutter in the aft tower (`Hangar_Slide_01..13`, group "Hangar").
- Refs disagreed with published figures (13.4 m beam measured vs 15.2 m published): ask once with a decision card, then scale every x with one `kx()` so the plan keeps its shape.
- Livery text (CJK and Latin) is rendered once in the cloud with PIL (`make_lettering.py` into `tex_src/*.png`, committed); texgen on the PC only loads those masks with bpy, so the PC Blender needs no CJK font or PIL. Hash `tex_src/*.png` into the texgen hash. Downsampled thin glyphs turn pale grey: dilate the mask before placing it.
- Hull numbers baked into the hull and flight deck textures (CCG style differs from the PLAN decals), so one hull number per model.
- Material-rule traps: a 48 deg sloped plate (n.z 0.74) passed the "up-facing = deck" test and showed as a green sliver; profile-prism tops (funnel) also went deck green. Give such objects their own rule.
- Critic 1 found pillowed plating that read as crumpled foil on a white ship: plate dishing amplitude that suits grey warships (0.4) is far too strong for white paint; 0.1-0.12 reads as flat plating with seams.
- Decals (crest) on a square plate show the square: build the plate in the badge's outline instead.
- Bakes: full PC bake 5.9 min, incremental 4.4 min (63 of 69 parts changed).

## Incremental rebuilds (all ships from the Renhai on; Takeru 2026-12-07)

Don't re-bake the whole ship for a local change. `tools/blender/bakecache.py` (shared) does it per part:
- `layout_uv2(meshes, size, cache)` gives every mesh a fixed square tile in the UV2 atlas (sized by surface area)
  and stores the layout and each part's UV2 islands in `out/ao_cache/`. Unchanged parts reuse their islands,
  so one part's edit never moves the others.
- `bake_ao(meshes, image, cache, distance)` reloads the last raw AO, clears and re-bakes only parts whose
  geometry hash changed plus parts with vertices within the AO distance of a changed 3 m cell (their shading changes too); all parts
  still occlude. `AO_FULL=1` or deleting `out/ao_cache` forces a full bake; a part that outgrows its tile gets
  free space or triggers one full re-layout.
- `build.sh` skips texgen when `texgen.py` and the lib are unchanged (`tex/.texgen_hash`) and quotes the
  Blender path (`C:/Program Files/...` works).
- Bakes run on Takeru's PC GPU (rule 13), and the cache lives there in the capture worktree
  (`D:\Naval Wargame-deepseek\tools\blender\<ship>\out\ao_cache`), so keep building in that folder. The
  first build after adopting it is a full bake; measured in the cloud: full layout + bake ~10 min, a
  one-part change 9 s (4 of 208 parts re-baked).
- To adopt it in an older ship: replace the global smart_project/pack_islands UV2 step and the `object.bake`
  call in its `finish.py` with the two calls above (see `tools/blender/renhai/finish.py`).

## Tenth ship: USS Zumwalt DDG-1000 (tools/blender/zumwalt)

- Same pipeline as the Shucha (refs only to a Fable spec, cloud build, PC bakes and captures, 2 Fable critics, sockets). Whole job about 1 h 45 min; PC bakes 2.7-3.5 min.
- Tumblehome hull: one loft with the side leaning in above the chine (`side_x(y, z)`), a smooth-max sonar dome (k 0.9, 24 bottom points) so the bulb has no steps, and x clamped to at least 3 cm so the mirrored halves never meet in zero-area faces at the knife stem (they rendered black).
- Hangar door on a leaning face: tilt the `Hangar_Slide_NN` empties to the face angle (`rotm(pitch=-12)`) and cut a header cavity for the rolled panels, or every panel hits the block in the sweep. Size the hangar from the parked helicopter (Helicopter.cs hangar point), not from the refs: the folded MH-60R stuck through the closed door until the hangar ran 5 m further forward.
- Window bands on twisted facets: where a leaning front meets a tumblehome side, the corner facets are not planar, so a flat plate sinks in at one corner and reads as a slanted tab. Ray-cast each pane's four corners and build the pane from the hits (`build_fittings.py`, bridge band).
- Tone: a near-white haze grey read far whiter than the other ships at RTS height. Check the RTS capture next to other ships, not only the close-ups.
- .import trap: ORM textures copied from a template with `compress/mode=0` stay uncompressed and Godot rewrites them to S3TC on the PC. Check every new .import has `compress/mode=2` and `high_quality=true`.
- Empty sockets for Takeru: `AGS_1/2` (kind `ags155`), `Mk46_P/S` (kind `mk46`).
- FPS (zw3, RTX PC): under 1 ms at close, RTS and far (noise).


## Eleventh ship: maritime militia trawler Qiong San Sha Yu 00310 (tools/blender/militia)

- Same pipeline as the Zumwalt (refs only to a Fable spec, cloud build, PC bakes and captures, 2 Fable critics, sockets). Only two photos, so size came from published data (ONI 2018: Sansha FT-18 type, 55-59 m); beam, draught, stern and underwater body are inferred and the spec says which.
- Sparse refs: fit a camera to the photo (6 known points, scipy least_squares over distance/azimuth/elevation/target/lens; `render_refs.py _ref1`) and read positions through it. Reading pixels linearly was ~3 m off, and the fit also showed the photo was the port side, not the starboard side the spec assumed.
- Low freeboard: a 1.3 m well deck sat under the wave crests of the default sea, so the ocean drew straight through it. Add `WaterMask_*` dry boxes over every open low deck (`sea_mask()` in `build_fittings.py`): start each box just under its deck and keep it no wider than the hull side at that height, so open sea beside the hull is never cut. Split long decks where the hull narrows.
- Flag UV trap: `finish.py` maps the flag over its part's bounding box, so a gaff in the same part squeezed the canton (stars) out of the cloth. Keep the gaff a separate part.
- Glass roughness 0.08 mirrored the bright sky on vertical side windows (grey panels); 0.18 with a dark blue-grey albedo reads as glass.
- White ships: paint albedo ~240 reads white in game; 214 read light grey (same lesson as the Shucha).
- Capture side check: verify in the first round which side each "port/starboard/ahead/astern" shot really shows (bow left = port) and fix the camera vectors; mm1 had every side shot mirrored.
- Empty sockets for Takeru: `WaterCannon_Mast/Bridge_P/Bridge_S/Bow` (kind `water_cannon_monitor`), `Searchlight_Bridge` (`searchlight_large`), `Workboat` (`workboat_small`). Rigged: crane (train/elev/telescoping slide), two hatch lids, foremast searchlight, nav radar spinner.
- Bakes: full PC bake 5.3 min, incremental 3.1 min (47 of 67 parts).

## Twelfth ship: USNS Supply T-AOE-6 fast combat support ship (tools/blender/taoe)

- Same pipeline as the militia ship (refs only to a Fable spec, cloud build, PC bake and captures, critics, weathering atlas). 14 refs (renders of a 3D model); published size from the class data (229.8 x 32.6 x 11.9 m).
- Stepped bulwark screens: `tolib.steps(y, table)` gives the deck and bulwark-top heights as piecewise-constant tables with 0.2 m ramps, and `build_hull.stations()` adds loft stations at +-0.06/0.12 m round every step, so one constant-topology loft carries the flight deck, UNREP deck, bridge base and forecastle with square steps. Paint lines are loft points (Z 0 and the 0.8 m boot top), so `post.py` assigns antifouling / boot top / grey per face with no side texture: the hull paint tiles (box mode, 9.6 m) and the rust runs come from the weathering atlas.
- UNREP machinery as generic rigs, no new code: fuel-rig outriggers are `Rig_N_Cover_k` (empty turned 90 deg so local X runs fore-aft, `open_deg` +-60 swings the arm outboard), sliding padeyes are `KP_N_Slide_1` (`lift_m` 12), cargo booms and davits are `_Train`/`_Elev` mounts with files in `ships/mounts/taoe/`. Attach empties for later logistics code ride on the moving parts: `Unrep_N_Span` / `_Hose` (outrigger tip), padeye spans, `Unrep_N_Load`, `Unrep_Lane_S/P` (receiver centreline 56 m off).
- Rotated pivots: `Part.build(parent=...)` and `empty(..., parent)` place children by subtracting the parent's translation only, so under a rotated empty (aft booms built at yaw 180, outriggers at yaw 90) build in world space and re-parent with `under()`. The elevation empty must carry the boom's yaw, or a positive elevation lowers an aft-pointing boom.
- Flight deck markings: own UV mode `fdeck` over X -16..16, Y -115..-83 (one 2048 map with circle, line-up, oblique and dashed VERTREP lines, perimeter, hazard sills). VERTREP hooks: `Spot_1`, `Vertrep_Hover` (18 m up), `Vertrep_Pickup`, `Vertrep_Stage_*`, `Lane_Hangar_P/S`, `Park_FD_S`, `Approach_P/S`.
- Two-bay hangar: inward-facing room per bay (`Hangar_Interior`, white paint, light strips), roll-up doors as 11 `Hangar_P/S_Slide_NN` panels into a drum housing above a 5.5 m opening (the 0.9 m above it holds the rolled panels), `Helicopter.cs` `/taoe/` branch parks bay 0 in the port bay.
- Stern openings are real holes: `post.py` boolean-cuts stadium prisms through the shell (unique part names per cutter, `Part.build` clears same-named objects) into a dark inward-facing mooring-deck room, or the far hull side shows through (back faces are culled).
- Funnel bands: UV mode `zband` maps v to height, so the MSC gold/blue/gold bands and black cap are one small texture.
- Spec conflict found by the sweep: the spec's RHIB sat inside the double fuel-rig posts; boats moved between the posts with the davit by the bulwark.
- Rigged must read from the RTS camera (critic 1): a 60 deg outrigger swing was invisible in game. The fuel rigs became telescoping arms: `Rig_N_Cover_k` swings 85 deg (`win0` 0 .. `win1` 0.55), `Rig_N_Slide_k` runs the inner section 6 m out of the outer box (`lift_m`, window 0.55 .. 1), and a hose trolley with probe hangs from the tip on its own `Rig_N_Cover_(k+2)` with `open_deg` = minus the arm's, so it stays plumb at every value. Nested covers and slides need nothing new in ModelRig (each moves in its parent's space); `sweep_check.py` now poses `matrix_basis` (local) with windows so nested rigs are checked as the game moves them.
- Sheer steps and side rows: spacing the side points evenly from the boot top to a stepped shell top slides every row at each step, giving a vertical crease and a dark sliver in game (critic 2). Keep the side rows at fixed heights below the lowest sheer and let only the top two follow the step, and ramp the flare reference height (average of shell_z over +-8 m) instead of using the stepped value.
- Boolean pockets keep the cutter's material only with `mod.material_mode = 'TRANSFER'`; by index they took the hull grey (stern openings looked filled).
- Ship review (rule 16): sandbox classes are reviewed in their sandbox slot, where traffic sailed through the hull. `ShipReview.Isolate` now stops ships within 3 km and moves the reviewed ship 2.5 km clear first (REVIEW_ISOLATE=0 keeps traffic). Ref shots against long-lens or wide-angle renders need `fov` per shot (20 for these renders, 40 for the close bow view).

## Thirteenth ship: Type 815G Dongdiao intelligence ship (tools/blender/type815)

- First ship built from start to finish on the shared ship kit ([ship-kit.md](ship-kit.md)): `new_ship.py` scaffold, Fable spec from 29 preview renders of a third-party model (forms and proportions only), cloud build, PC rounds in one Remote Control session (Blender MCP GPU bake, `game_ship_review`, `pc-critic`), commits of bakes and report shots from the PC (rule 14a).
- References the cloud can't reach: the cloud proxy blocked the listing's image host, so round 0 of the RC session downloaded them into `docs/reference/<ship>/` and pushed them. Ask Takeru first when the images are someone else's renders (they end up in repo history). Wikimedia returned HTTP 429 to the PC too; the README keeps the photo links.
- Check which variant the refs show before the spec: the previews were painted 853, a Type 815G, not the original 815 the listing named, so the spec and model follow the 815G.
- High hull sides with real openings: the loft (`StationHull`) runs only to the lowest deck at each station (mooring deck 2.4 aft, gallery deck 4.4 amidships, sheer forward; steps as 0.1 m ramps with extra loft stations), and everything above it is `pierced_wall()` (`type815lib.py`): a 0.2 m plate along any plan path (hull side at `hb_de(y)`, or an arc-length path round the transom corners) with rounded-rectangle holes. It builds outer/inner faces per column, hole sills and lintels, and side reveals where the solid profile changes between columns, so slots and transom openings are holes with depth and no booleans. Wall z0 must equal the loft top exactly (a 2 cm overlap gave 1.7 m2 of coplanar hull), and slabs that sit inside walls stop at the wall's inner face.
- Radome panels (critic 1 and 2 both said "plain white balls"): the seam mask used the distance from the panel middle, so seams only showed as dots where three lines met. Distance to the nearest seam is `(0.5 - |frac(u/p) - 0.5|) * p` per line family, min over the three 60 deg families. With 5 cm seams 30% darker, a per-panel tone (+-3.5%) and the GRP at sRGB 192 (not 226), the panels read. Look at a generated texture before baking when a critic calls it plain.
- Empty weapon sockets need a finished plinth top (deck grey, bolt circle): a bare `M_Super` cylinder top came out as a white disc at RTS range.
- Window panes 12 mm off the wall with dark frame strips round them at 6 mm (strips only outside the pane, so nothing overlaps); 30 mm reads as floating to `geom_check`.
- Far shot: `standard_18_far` shows a 130 m ship as a few pixels; the far LOD (4k tris) is there and draws, so judge it at RTS 600 instead.

## Fourteenth ship: Type 072-III Yuting I landing ship (tools/blender/type072iii)

- Working bow and stern on the kit: clamshell bow doors on raked hinges, a two-section folding ramp, a vehicle hold shown only when an opening is open, a bottom-hinged stern door into a small stern dock, and a `Ballast` control (0-1) that trims the stern down so the dock floods. Refs: a third-party model's previews (hull 939) plus public photos, downloaded by the PC; check the photos before trusting a brief (the doors do open sideways; the real ship has a stern dock the brief didn't expect, so Takeru was asked with a card).
- Opening a hull end: don't boolean the bow off a thin stem (EXACT left the cut empty; hole_tolerant/self shredded it). `open_bow()` in `build_hull.py` bisects the hull by the frame plane, the visor plane and a door-sill plane with bmesh, deletes the faces in between and `triangle_fill`s each cap (frame cap gets the hold opening for free). Cavities (hold, dock, stern door) are separate cutters unioned first, then one `boolean_cut`; a cutter end exactly on the dock end gave 0 non-manifold edges.
- Door shells are the hull's own bow plating (INTERSECT of an untouched hull copy with the door region), cap faces removed by plane AND normal (vertex distance alone also caught thin slivers next to the cut), then trimmed by planes offset 3 cm (1.5 cm at the centre line) and solidified 0.35 m inward. Moving vertices back by the seam instead folded the slivers into a zigzag seam (critic r1 and r2).
- Stop doors at a sill above the forefoot (here a plane 12 deg down from Z -0.3 at the frame): doors cut down to the keel swung 3 m below the water when open. The deployed ramp must clear that sill (sweep check).
- Generic rig additions (ModelRig): an empty `Ballast` (extras settle_m, trim_deg, rate) is a deploy group whose value `Ship` adds to its visual settle/trim; `WaterMask_*` with extras wet_group/wet_above stop masking water above that group value (dock floods); a non-mesh `Interior_*` empty with show_groups/show_dist hides its children unless one of those groups is open, and its meshes get a visibility range and no shadows.
- `pierced_wall()` moved to `shipkit/walls.py` and now takes each hole edge from the rounded corner at both column ends (trapezoid columns): one flat height per column read as stair-stepped corners from close up.
- Ship review JSON shots can set `deploy` per shot, e.g. `{"Stern": 1, "Ballast": 1}` for the flooded dock; Ballast has no moving nodes, so it gets no automatic rig shot.
- Hull number colour: on a light grey hull the PLAN white numbers vanish; the class layout uses `BowScheme = 3` (dark). Helideck numbers are read from astern: check the texture's u direction (here u runs to port, so the text is mirrored left-right, not flipped).

## Fifteenth ship: USS Bunker Hill CG-52, Ticonderoga class (tools/blender/cg52)

- Refs were a third-party model's renders; they disagreed with the real ship (one anchor, no hangar doors, SPS-49, no Mk 38s), so 20 public-domain Navy photos of VLS Ticonderogas (2015-24) were fetched by the PC on Takeru's card. Check each photo's side yourself: half the downloaded names had port and starboard swapped (bow left and the ship heading left = you see her port side).
- Leaning SPY blocks: never build a leaning wall with `offset_poly(plan, d)` of a chamfered plan. A 45 deg chamfer shrinks by about 0.83 d, and at d 0.74-0.99 m (10 deg over 4-6 m) it inverted, twisting the corner walls. In game they showed as black slits and missing walls, and no check caught it. Use `leaning(name, plan_at, z0, z1)` with `plan_at(d)` = the same plan type inset by d with the same chamfer.
- `geom_check.py` now has a CHAIN check: every piece must reach the Hull through contacts (socket previews skipped). GAP alone passed a mast yard plus dipoles, a mast top and an anchor that only touched each other. Check it by moving a part off the ship on purpose; it must report CHAIN.
- Before every PC round, run geom_check (GAP + CHAIN + coplanar) and sweep_check, and look at the close `x_*` views of `render_check.py` (bridge, CIWS, aft block, under the flight deck, funnels, bow). Takeru judges in game at close range, and editor overviews hid all of this.
- `geom_check.py` also has a CLIP check (2c). It samples every edge of a piece that touches another closed piece, every 5 cm, and reports runs that enter and leave the other piece (`CLIP a passes through b`). Takeru's r4 report comments found rails through life rafts, domes speared by masts, a SATCOM platform in a funnel casing and stairs through flight deck nets, and every earlier check had passed all of them. Deckhouses set into each other are skipped (STRUCT names), and deep joints are listed as EMBED (info only). Read every CLIP line: yards crossing poles and module train/elevation joints are fine, while anything thin through something else is not. COPLANAR lines must also be clear before premerge, because premerge fails on more than 0.05 m2 of z-fighting.
- Forms that read as primitives at close range, and what replaced them: big SATCOM domes as three-quarter spheres on a 0.62 r collar on a railed platform on an equipment house (not domes on same-width drums or thin stalks); director towers as octagonal drums with railed grating platforms and a ladder (not box towers); Spruance-type funnels as a squared casing with pipes about 2.5 m clear and pipe diameter about 1.05 x the uptake (not stubs); 12 cm drip strips on deckhouse tops; lockers, pipe runs with clamps, and louvred vent trunks on the long walls.
- Boot top: the hull rule bisects the Hull at Z -1.6 (`cut_loop` in post.py) and paints black down to it, so the red antifouling does not show through clear water. The transom is grey down to the waterline, with its name at 1.4 m.
- Matte array paint (roughness 0.8): at 0.45 the forward faces mirrored the sea and read dull blue-grey from RTS height.
- RC briefs: run git add, commit and push as separate commands. One chained command was blocked by the PC safety check and became a permission prompt.
