# Workflows

Index of established workflows. Read this before starting a task and follow any workflow that fits.

- [cloud-render-capture.md](cloud-render-capture.md): build, screenshot and render flythrough videos of the game in a GPU-less cloud session (software Vulkan), for look reviews.
- [water-effects-spray.md](water-effects-spray.md): design, build, capture, critic-review and FPS-check particle water effects (bow plunge splash, rooster tail); live speed/splash keys.
- [terrain-landmass.md](terrain-landmass.md): generate, texture and review landmasses (heightmap, erosion, roads, trees), PC capture rounds through Remote Control, critic passes, terrain FPS.
- [procedural-theatre.md](procedural-theatre.md): generate maps from a seed (landmass layout, scored site placement for bases, depots, radar, missile, shipyards, piers; tree road networks), preview and critic-check several seeds.
- [ship-model-blender.md](ship-model-blender.md): build a rigged ship model from reference photos with headless Blender scripts (spec, same-angle renders, sweep check, generated PBR textures, AO atlas, far LOD), the generic Godot ModelRig, captures, critics, FPS. Second example: Arleigh Burke Flight IIA (ddg51), incl. reviewing and replacing an outside model.
- [missile-effects.md](missile-effects.md): missile model, launch sequence, smooth flight (boost, sea skim, waypoints, terminal), impact explosion and smoke; headless flight plots, cloud/PC captures, critics.
- [impact-holes.md](impact-holes.md): real hull openings from weapon hits (stencil cut, burnt compartment, torn lip, steel glow / aluminium slump), growing scorch, smoke from the hole, fire spread; review run.
- [vertical-launch-missile.md](vertical-launch-missile.md): small missile fired straight up from a cell module (Light Missile on the LCS 2): model, tip-over flight, inspector settings resource, scaled explosion, hit roll and events, TEST boats, runs.
- [chaff-decoy.md](chaff-decoy.md): soft-kill chaff from fixed decoy launchers: seeker-type hook, tube choice by geometry, cartridge arc and burst, glinting cloud, missile lure / fly-through / fuel-out splash, logic and look runs.
- [naval-gun.md](naval-gun.md): deck gun (57 mm gun on the LCS 2): inspector settings from public figures, ballistics, proximity and impact fuzes, muzzle and airburst effects, heat shimmer drawn over the finished picture, generated sounds, runs.
- [crew-figures.md](crew-figures.md): crew figures on ships (skinned stylised figures, face variants, procedural poses), crew-served machine guns, blast reactions (thrown overboard, splat decals), re-manning; runs.
- [tuning-screen.md](tuning-screen.md): developer-only in-game Tuning screen (F1): edit every settings file live, save back into the .tres files; how to make a new system's settings show up with units, help and tags.
- [damage-rules.md](damage-rules.md): game-level damage rules: warheads in explosion units, hull sections with hit points, armour classes, knocked-out systems, fire, flooding, sinking, damage control; Tuning readouts; how to plug in a weapon or ship class; headless self-test.
- [mobility-environment-ew.md](mobility-environment-ew.md): ship handling (top speed, acceleration, turn circle, heading orders, sea-state penalty), the environment values other systems read (sea state, weather, light, visibility, sea clutter, gun spread), abstract jamming; Tuning readouts; headless self-test.
- [gun-parts-hit-rules.md](gun-parts-hit-rules.md): guns built from shared part files (round, mount, magazine), hits from spread, range and target size with the sea-state spread factor, chance tables checked against flown rounds, Tuning part picker; self-test.
- [fog-of-war.md](fog-of-war.md): sides, who sees whom (lookouts, radar, infrared against horizon, weather, land, jamming), enemy ships fading in and out; vision files per ship class, readouts, headless test.
- [radar-track-files.md](radar-track-files.md): radar detection and track files: return strength in dB from power, gain, cross-section and aspect, range, weather, sea clutter, jamming; horizon and land; track files per side (tentative, firm, coasting, quality, filtered position, classification); echoes for any object by node type; optional fog-of-war link; headless self-test.
- [nsm-sensor-pairing.md](nsm-sensor-pairing.md): NSM sensor-to-track pairing: launch cueing from radar tracks, midcourse datalink updates (with EW datalink jamming) and fire-and-forget hook, terminal passive IR seeker scanning all ships with ATR size matching, weather/horizon/land checks; headless self-test.

Lessons that apply to every workflow:
- Quit the game only through `GameQuit.Request(GetTree())`, never `GetTree().Quit()`: a quit with an ocean GPU readback in flight crashes at exit (access violation) on a real GPU.
- When the exit code matters on the PC, launch `Godot_v4.7.2-stable_mono_win64.exe`, not the `_console.exe` wrapper: the wrapper returns 0 even when the game crashed.
