# Water spray effects (design, build, review)

Use when adding or reworking a water effect made of particles, such as bow splashes, rooster tails, shell splashes or spray from wakes. This was first used for the bow plunge splash and the rooster tail: see `docs/spray-spec.md`.

## Steps

### 1. Spec

Give a Fable 5.2 subagent only the reference and the ask. It writes a short spec covering:

- named forms with sizes as multiples of L and B
- trigger logic with thresholds
- the rendering approach
- attach points
- reviewer checks

### 2. Measure the drivers first

Log the values that drive the effect in a scripted run before tuning any look. For the bow splash these were:

- maximum stem plunge speed and immersion
- the water-height range at the stem
- the splash rate

Wait in seconds, not frames: fps varies from about 80 to 190, which skews frame-based timings.

**Pitfall: ocean height steps.** The CPU ocean height (`Ocean.HeightAt`) comes from an async readback that updates in steps. Differentiate it over a time window (a least-squares slope), never frame to frame.

### 3. Build

- Use GPU particles in world space with `spray.gdshader` and the generated atlas (`SprayAtlas`).
- Mark the water with stamps drawn into the wake texture (`WakeSystem`):
  - R = foam
  - G = churn
  - B = surface height ÷ `HumpScale`
- The wake viewport stores sRGB-encoded values. This was measured with calibration squares (`WakeSystem.Calibration`), so decode B in the ocean shader.

### 4. Capture

```
Godot_v4.7.2-stable_mono_win64_console.exe --path . --resolution 1920x1080 -- --capture-spray <tag>
```

The run quits by itself in about 60 s. Run it with a 2-minute timeout.

It captures:

- the stern at 21 and 34 kn, from astern and from the beam
- the fleet at RTS distance
- a timed bow sequence at 0.15, 0.4, 0.8 and 1.5 s
- the bow at 300 m

It also prints the trigger statistics and the wake encoding check. For the wakes alone, use `--capture-wake <tag>`.

### 5. Review

Up to 2 passes by a fresh Fable 5.2 critic, given only the images, the reference and the bar. On pass 2, give it the pass-1 findings and ask for a fixed / improved / still-wrong verdict on each. As director, act only on findings a player would notice. Don't restyle things Takeru has not objected to.

### 6. FPS

```
... -- --fps-spray
```

This measures frame time with spray on, off, then on again, at a close view and an RTS view, in one run. Keep the cost under 1 ms per frame for the whole fleet.

## Live controls (in game)

| Key | Action |
|---|---|
| `[` / `]` | Fleet speed down / up, 2 kn steps. Ships accelerate at 0.25 m/s². |
| F4 | Fire a bow splash on the ship nearest the camera focus. |
| F3 | Cycle the ocean debug view: normal / raw wake texture (R, G) / final foam. |

## Look lessons from the first build

- **Cotton wool and smoke.** These came from flat camera-facing cards lit by the built-in material, plus soft round alpha. The fixes were hand lighting with a rounded normal, a broad soft-shouldered clump alpha, and a grainy droplet frame.
- **Picket fences.** These came from thin line emitters, same-size sprites and upright alignment. Use volume emitters, sizes varying 0.5–2x, and wider spread.
- **Spray ahead of the stem.** Never give bow spray a forward velocity component. Inheriting about 0.65 of the ship's velocity makes it fall aft naturally.
- **Decals on the hull.** Emit at the waterline with strong outward velocity, and fade before particles shrink into small, dense dots.

## Wakes (look from reference)

- Capture with `--capture-wake <tag>`: close astern, top-down, and `c_ref` (ahead quarter, 40 deg down, same framing as Takeru's destroyer photo), each in normal / raw wake texture / final foam views (F3 in game). It also prints the foam pattern's value percentiles.
- Wake texture channels: R foam intensity, G churn (low G, about 0.1 linear, marks the calm slick around a wake), B surface height / `HumpScale` (stern hump, bow-wave crest, diverging ripple crests). All of it is sRGB-encoded in the texture.
- Lessons:
  - Measure a noise texture's value distribution before thresholding it. The cellular `foam_pattern` sits low (median 0.27), and its high values are thin ridges that threshold into flakes. For foam islands, threshold a smooth simplex blob texture (`wake_noise`) instead.
  - Coverage should rise with intensity and stop short of 100%, so water shows through fresh wake. The threshold rising with age is what breaks old wake into islands instead of a haze.
  - Building the per-frame wake mesh with ImmediateMesh (two engine calls per vertex) cost about 3-10 ms of CPU for a fleet at speed. Build lists in C# and hand them over in one `AddSurfaceFromArrays` call per ship.
  - `--fps-spray` also toggles the ocean shader's `wake_detail` on, off, then on again, and prints CPU process time.
