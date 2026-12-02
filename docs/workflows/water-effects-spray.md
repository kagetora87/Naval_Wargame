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
