# Ship spray spec: bow plunge splash and rooster tail

Design spec, written from real-world reference (destroyers and frigates driving into a head swell, and warships and fast craft at flank speed). It is implemented in `ships/ShipSpray.cs`, `ships/spray.gdshader`, `ships/SprayAtlas.cs` and `ships/WakeSystem.cs`.

Notation: L = ship length, B = beam, v = speed (m/s).

## Bow plunge splash

**Trigger.** The stem must cross from above the water to more than 0.5 m below it, while:

- plunge speed `vp` > 1.5 m/s
- v > 4 m/s
- the 2.5 s cooldown has passed

`vp` is the least-squares slope of stem immersion over the last 0.35 s. The ocean height comes from an async GPU readback that updates in steps, so a frame-to-frame difference spikes.

**Intensity.** `I = clamp((vp - 1.5) / 3.5) * clamp(v / 10, 0.3, 1)`

**Forms:**

| Form | What it does |
|---|---|
| A + B. Flare sheets | One per side, launched from the waterline along the first ~13% of the hull. Thrown about 37° up and well outboard, with no forward component, so the ship drives through and the spray lands abeam. Launch speed (8 + 8I) × 0.7–1.1 m/s. Heavy-water gravity of 13 m/s² puts the clumps back in the sea by about 1.2 s. Sprites start large and shrink as the sheet breaks into clumps. |
| C. Spindrift | A thin veil, peak alpha about 0.2, drifting aft over the forecastle for about 2.5 s. |
| D. Foam patch | Stamped into the wake texture abeam of the bow, 0.7 B wide by 0.14 L long. Fades over about 15 s. |
| Bow feather | A small, steady spray peeling off the stem above 6 m/s. |

## Rooster tail

**Intensity.** `R = smoothstep(11, 17, v) * clamp(150 / L, 0.6, 1.2)`, eased in over 1.5 s.

**Forms:**

| Form | What it does |
|---|---|
| E. Transom churn | Always on with way: boiling white water with short-lived (0.6 s) sprites. |
| F. Stern hump | Height (1 + 4R) R m, centred 0.06–0.12 L aft of the transom. Drawn into the wake texture's B channel (height / 6 m, sRGB-encoded) and raised by the ocean vertex shader. |
| G. Crest spray | A low wedge from the hump crest at water level, thrown 33° up and steeply aft, with 0.35 of the ship's velocity inherited. The top reaches 2 + 6R m and lands 2–3 beams aft. No wider than the beam. |
| H. Mist | A thin trail behind the stern, only when R > 0.6. |

## Rendering

**Sprites.** GPU particles in world space.

**Texture.** A 2x2 generated atlas:

- a dense, ragged clump
- a grainy, droplet-flecked spray frame
- two soft mist frames

**Shader.** `spray.gdshader` is unshaded and lit by hand:

- a rounded normal across each card gives a sun side and a sky-tinted shadow side
- thin texels glow when backlit
- soft fade where spray meets the water or the hull
- near-camera fade
- velocity-aligned or camera-facing sprites
- a minimum on-screen size and an opacity boost at RTS distance

**LOD by camera distance:**

| Distance | Particle counts |
|---|---|
| under 400 m | full |
| 400–1200 m | half |
| 1200–3000 m | 20% |
| beyond 3000 m | none (foam stamp and hump only) |

**Budget.** At most about 400 particles per ship. Measured cost for 8 ships at 34 kn: +0.0–0.7 ms per frame on an RTX 4060 Laptop GPU.

## Reviewer checks

- Spray never shows through the hull, and never sits on the plating like a decal.
- No hard sprite edges, picket-fence rows or hairline streaks.
- The bow spray goes outward and abeam, never ahead of the stem, and falls back within about 1.2 s.
- The rooster tail sits on the centreline, is no wider than the beam, is absent below 11 m/s, and is clearly bigger at 34 kn than at 28 kn.
- Spray is as white as the surface foam on its sunlit side.
- Both effects read at 1300 m.
