# Small planing craft (jet ski first): model, attitude, fine wake, spray

Use for any small fast craft that planes (jet skis, RHIBs, fast inshore attack craft under ~15 m): how it sits on the
water, the wake it leaves and its spray. First used for the IRGCN jet ski (placeholder model), 2026-12-09.
Spec: `docs/specs/irgcn_jetski_design_spec.md`.

## Files

| Path | What |
|---|---|
| `tools/blender/jetski/build_jetski.py` | One script: hull/deck loft (strakes, chines, footwells, hood), seat, pod, bars, mirrors, sponsons, rideplate, steering nozzle on a pivot empty, fittings, flag decals, attach empties, numpy textures, materials, UVs, AO bake (bakecache), far LOD, glTF |
| `tools/blender/jetski/build.sh` | build + install into `assets/ships/jetski` with path-less BC7 `.import` files for new textures |
| `tools/blender/jetski/render_check.py` | six Cycles check renders with a 1.75 m scale post (cloud CPU, ~25 s) |
| `ships/planing/PlaningCraft.cs` | `Ship` subclass: trim by speed, trim pivot aft, lift, bank into turns, water-only-pushes-up heave (skips), re-entry events, nozzle steering, rider |
| `ships/planing/PlaningSpray.cs` | chine sheets, jet tail, hump mound, jet burst, turn fan (+ foam crescents), bow burst, optional visibility spout |
| `ships/planing/PlaningSettings.cs`, `jetski_planing.tres` | every number above, on the Tuning screen (F1) |
| `ships/WakeSystem.Planing.cs` | fine wake geometry: slick ribbon, V ridges at 0.4/Fr from the slick edge, jet hump, mound, stamps; rebuilt every 2nd/4th frame per craft |
| `ships/WakeSystem.cs` | fine wake layer (19): second 1024 texture around the focus, only rendered while a planing craft exists |
| `ocean/ocean_surface.gdshader` | `wake_fine_tex`, `wake_fine_rect`, `fine_hump_scale`: height, slick, ripples and streaky foam from the fine texture |
| `ships/mobility/jetski_mobility.tres` | top speed 58 kn, 50 m turn circle (~1.5 g at 40 kn), quick rudder, sea-state slowdown from SS4 |
| `scenes/OceanTest.JetSki.cs` | `--jetski`, `--capture-jetski <tag>`, `--fps-jetski`, `--jetski-selftest` |
| `crew/CrewFigure.cs` | `Riding` pose (standing rider, leans with `RideLean`) |

Scenario class id: `jetski` (or `irgcn_jetski`), also in the scenario editor palette.

## Why a fine wake layer

The main wake texture covers 1.5-12 km in 1024 texels (1.5-12 m per texel) and its lookup is warped by up to ~12 m
so ship wakes look ragged. A jet ski's slick is 1.2-3 m wide and its V ridges 0.4 m: they vanish or get torn apart.
The fine layer is a second texture on its own render layer over `FineCoverage` (2.2 x camera distance, 120-1400 m:
0.12-1.4 m per texel) with only a small warp. Ship wakes are untouched. Beyond the fine square a small craft's wake
is not drawn (it is under a pixel wide at those zooms anyway). New render layers must also be removed from
`RtsCamera`'s cull mask.

## Physics that make it read as a PWC

- Trim follows speed: displacement 1.5 deg, hump peak 10 deg at 10 kn, planing 4.5 deg at 20 kn down to 2.8 deg at
  58 kn, pivoting about a point 0.6 m forward of the transom (the wetted part), so the bow lifts instead of the
  stern sinking.
- Bank = atan(v r / g), capped at 38 deg, eased over 0.3 s.
- Heave: damping acts on speed relative to the water surface; the water pushes up and holds down only weakly
  (`CrestHold`), so steep crests at speed throw the hull, which lands stern-first and fires the bow burst. The
  upward throw is capped at the surface's own rise rate + `LaunchMargin` (sampled surface rates spike in hard
  turns and once threw the craft 15 m).
- Height comes from `Ocean.SurfaceHeightAt`: the FFT surface is displaced sideways as well as up, so the water
  drawn above a point comes from a different lattice point (2 fixed-point steps). `HeightAt` is off by metres in
  choppy seas, which matters for a 3 m hull. The fine wake is likewise looked up at the displaced position in the
  ocean shader (`v_shift`), or the slick drifts off the transom and breaks into dashes.
- Wake half-angle: Kelvin 19.47 deg only below Fr 0.5, then ~1/(sqrt(2 pi) Fr) (Rabaud & Moisy): 4.4 deg at 58 kn.
  The lines leave from the slick's edge and are thin (0.35 m + 0.8%/m) or they read as bands beside the slick.

## Steps

1. Spec from a Fable 5.2 subagent (forms, sizes, materials, attitude, wake and spray numbers with thresholds).
2. `BLENDER="python3 ../bpy_cli.py" ./build.sh` in the cloud (pip `bpy`), then
   `python3 ../bpy_cli.py -b out/jetski.blend --python render_check.py -- out/r1` and look at the sheet.
3. `dotnet build`; `godot --headless --path . -- --jetski-selftest` (trim, wake angle, turn circle vs spec).
4. PC rounds: one pre-approved command per round (see `pc-capture-permissions.md`):
   `capture-run.ps1 -Branch <branch> -Import -Tag <t> -GameArgs "--capture-jetski <t>" -OutDir jetski\<t>`, and for FPS
   `-NoFixedFps -GameArgs "--fps-jetski"` (prints frame ms on/off plus per-system CPU ms: craft, spray, wake, rider).
   Keep one Remote Control session for the job; the PC session reads its own images and runs the critic there.
5. Up to 2 Fable critic passes on PC captures against the spec's reviewer checks.

## Lessons

- Colour space: the wake viewports hold sRGB-encoded values; the main wake reads R linear and G/B decoded. Reading the
  fine R decoded crushed mid-age slick to nothing (pads instead of a ribbon).
- Moving emitters: at 30 fps a 20 m/s craft moves ~1 m a frame and all of a frame's particles start at one point
  (dotted clumps). Stretch the emission box back over the frame's travel (`Smear`).
- Fleet collision avoidance used a fleet-size radius for everyone: a jet ski 350 m from a ship ran at half speed and a
  swarm yielded to itself. `AvoidanceRadiusFor` is now virtual; planing craft use a few lengths.
- Long quads with velocity alignment read as leaves/petals on small craft: keep droplet quads short (1 x 1.5).
- Cost (8 craft, RTX 4060 laptop): wake rebuild was 2-3 ms CPU, now 0.7-1.1 ms (staggered rebuild, 3 m trail
  spacing); spray 0.2, craft 0.13, riders 0.12 ms; about 2 ms a frame in all.

- `ShipMarkings.HullLayer` and `WakeSystem.WakeLayer` are both 20 (found while adding layer 19): hull meshes with
  markings are on the wake camera's layer. Not changed here; see the report.
