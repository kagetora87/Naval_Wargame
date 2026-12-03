# Chaff Decoy Effect - Design Spec

Scope: visual and audio design of the seduction chaff round fired from the LCS 2 six-tube
decoy launchers. Godot 4, camera normally 300-1500 m, close-ups to ~10 m. No code here.

Basis: public descriptions of Mk 36 SRBOC / Mk 137 launcher and Mk 182 / Mk 214 seduction
chaff (130 mm mortar-fired cartridge, timed burst charge, aluminised glass-fibre dipoles),
plus remembered launch footage. Real timings and velocities are not published; every number
marked (est.) is an estimate. All numbers are **inspector defaults**, to be tuned.

Designer intent that overrides realism: burst about 100 ft (30 m) up, cloud hangs about
30 s (real clouds last minutes), fire at 3 nm (subsonic threat) or 5 nm (supersonic).

## 1. Launch (at the tube)

It is a mortar shot, not a rocket: one sharp event, no sustained flame.

- **Tube state:** hide that tube's cartridge mesh on the firing frame. The empty tube shows
  a dark bore; add a faint 1 s wisp of smoke curling from the muzzle.
- **Muzzle flash:** 1.2 m long x 0.7 m wide tongue along the tube axis, 0.08 s. Core
  near-white yellow (#FFF2C0), edge orange (#FF9A30). One frame of a 4 m radius warm light on
  the deck and superstructure side, so the launch is felt even when the flash is tiny.
- **Smoke jet:** grey-white (#D8D8D2, slightly warm) propellant smoke shot along the tube
  axis at about 15 m/s, slowing hard. Reaches 4 m long x 1.5 m wide in 0.3 s, then rolls
  into a 3-4 m ball that drifts aft with the relative wind (ship speed + wind) and is gone
  in 3 s. Opacity 0.6 at start, fading linearly. Lit by the sun, not self-lit.
- **Sound:** a hard, flat "THUNK-crack" like a large mortar, with a short metallic ring from
  the tube and deck (0.3 s tail). No whoosh. Loud at the ship, strongly attenuated past
  500 m, and delayed by distance (340 m/s) if the audio system supports it.
- **Salvo:** default 1 round per trigger; inspector setting for 2-4 rounds, 0.25 s apart,
  alternating between the 45 and 60 degree banks.

## 2. Cartridge flight

- **Projectile:** dark grey-green cylinder, 130 mm x 1.2 m, red-orange nose cap (same look
  as the loaded mesh), slow tumble-free flight, nose first.
- **Trajectory:** ballistic arc from the tube, straight outboard on the beam, inheriting the
  ship's velocity. Defaults (est., chosen to hit the designer's 100 ft, slower than real):

| Bank | Muzzle speed | Fuze time | Burst point (from tube) | Burst height above sea |
|---|---|---|---|---|
| 45 deg | 34 m/s | 3.7 s | ~89 m outboard | ~30 m (just past apex, apex ~38 m) |
| 60 deg | 34 m/s | 5.0 s | ~85 m outboard | ~33 m (descending, apex ~53 m) |

- **Trail:** almost none. A thin, broken grey wisp 0.3 m wide for the first 15 m of flight
  (leftover propellant smoke), lifetime 1 s. No flame, no rocket plume.
- **From 15 m:** the cylinder is clearly visible leaving through the smoke, cap colour
  readable, slight motion blur; it is out of a close frame in under half a second.
- **From 300 m:** a dark 2-3 pixel fleck rising on a clean arc from the smoke puff. Clamp
  the projectile to a minimum of 2 px on screen so the arc can be followed; beyond ~800 m it
  may drop out and only the launch puff and burst are read.

## 3. Burst

- **Flash:** small, pale yellow-white (#FFF6D8), 2 m across, 0.06 s. Much weaker than a
  warhead: it is a dispersal charge. One frame of light is enough.
- **Burst smoke:** dirty grey (#8C8C88) puff, 4 m across in 0.2 s, growing to 8 m and
  fading over 2 s. It sits in the middle of the forming chaff cloud and is quickly lost in it.
- **Sound:** a dull "pop / whump", much softer than the launch, no ring.

## 4. The cloud

### Growth and shape
- **Bloom:** explosive at first, then lazy. 60 % of full size in 0.4 s, 100 % in 2.0 s
  (ease-out). Real "rapid bloom" is the point of the system, so do not slow this down.
- **Full size:** flattened ellipsoid 40 m wide x 40 m long x 25 m tall, slightly stretched
  (about 1.2x) along the cartridge's direction of travel at burst. Ragged, lumpy outline with
  2-3 lobes, never a clean sphere.
- **Late growth:** keeps spreading slowly to about 60 m x 60 m x 30 m by the end of the hang,
  shearing downwind so the top leans ahead of the bottom.

### The "shredded glass" look
The payload is millions of hair-thin aluminised glass fibres, 1-2 cm long. Individually
invisible beyond a few metres; together they read as two layers:

1. **Haze body:** a very thin, cool silvery-grey veil (#C9D2D8, slightly bluer in shadow).
   Opacity about 0.35 at the centre for the first 3 s, settling to 0.20; falling smoothly to
   0 at the edge, with the outer third wispy and torn. It must stay see-through: horizon and
   ships remain visible behind it. Lighter than smoke, never brown or black.
2. **Glitter:** thousands of pin-point specular flashes as fibres tumble through the sun
   angle. Each glint lasts 0.05-0.2 s, then is dark for 0.5-2 s. Colour white to pale gold
   in sunlight (#FFFFFF to #FFF0C8), with occasional faint blue or pink tints. Density
   highest in the core, sparse at the edge and trailing below as heavier clumps sink.
   Strongest when the cloud is between camera and sun or sun is behind the camera; under
   overcast keep 30 % of the glint brightness so it still reads. Glints should bloom
   slightly (HDR above 1.0) but stay tiny.

In the first 2 s also show a few dozen short bright **streaks** flung outward from the burst
(fibre bundles opening; sprite of several parallel hairlines), each 1-2 m long, fading in
0.5 s. This is what sells "shredded".

### Drift, sink, thinning
- **Drift:** moves with the true wind at 100 % of wind speed from the moment of burst (the
  fibres stop relative to the air almost instantly). It does not follow the ship; a ship at
  speed leaves it astern, which is how it ends up "behind the ship".
- **Sink:** 0.4 m/s (est., real dipoles fall about 0.3-0.6 m/s), so about 12 m over 30 s.
  Sparse glint clumps fall faster (1 m/s) and form a faint curtain below the main body.
- **Thinning over the 30 s hang:** haze opacity 0.20 until 22 s, then to 0 by 30 s. Glint
  count holds at 100 % until 15 s, 50 % at 25 s, last few glints die at about 32 s. The
  cloud should feel like it dissolves, not like it switches off.

### Readability by distance

| Camera distance | Must read as | How |
|---|---|---|
| ~10-30 m | Individual fibres | Short tumbling slivers with real specular flicker; haze almost invisible, camera can fly through without a solid wall of sprite |
| 300 m | Sparkling silver cloud with a soft body | Full two-layer effect, hundreds of glints visible at once |
| 800 m | Pale shimmering patch, clearly different from gun smoke | Raise haze opacity about 1.3x; clamp glints to 1.5 px minimum, fewer but brighter |
| 1500 m | A distinct twinkling smudge about 25-40 px wide | Haze opacity about 1.6x, 20-40 large twinkles, never allowed to shrink below 20 px wide |

The distance boost is a deliberate gameplay exaggeration: a real cloud is nearly invisible
at 1500 m. Make the boost an inspector setting.

## 5. Missile seduction look

1. **Turn:** on seduction the missile makes a smooth, visibly committed turn toward the
   cloud centre (not an instant snap): its smoke/exhaust trail shows a clean bend. Aim point
   is the cloud centroid, which keeps drifting, so the track curves slightly.
2. **Fly-through:** the cloud is far too thin to stop or detonate anything. The missile
   crosses 40 m in about 0.15 s (subsonic, ~270 m/s) or about 0.05 s (supersonic).
3. **Disturbance:** a tunnel about 4-6 m wide is punched along the flight path and closes
   over 3-4 s. Haze and glints within about 8 m are dragged along the path and curl into a
   rolling wake that extends 15-25 m out of the exit side. A brief extra burst of glints
   (about 1 s, 2x density) along the tunnel as fibres are stirred into the light. For a
   supersonic missile add a faint, fast ring ripple through the haze (shock), 0.3 s.
4. **After:** the missile's own trail remains drawn straight through the cloud. The cloud
   keeps its remaining lifetime; it is not consumed. The missile flies on, straight and
   level, to maximum range and falls into the sea with a tall narrow white splash and no
   explosion.

## 6. Materials and textures

No flat, untextured quads or solid-colour spheres anywhere. Needed assets:

- **Fibre glint sprites (atlas of 4-6):** tiny needle-shaped highlights, a sharp bright
  core with a short streak and a very small soft halo, some slightly bent. Additive,
  HDR-bright, randomly rotated; flicker driven by per-particle random phase so no two flash
  together.
- **Close-range fibre slivers:** thin 1-2 cm lit strips with a metallic silver material
  (high metallic, low roughness, slight anisotropic highlight) that tumble; used only inside
  about 50 m.
- **Soft haze puffs (atlas of 4):** wispy, uneven cloud shapes with torn edges and internal
  holes, like thin cirrus rather than cotton-wool smoke. Alpha-blended, lit by the sun with a
  brighter sun-side rim and soft depth fade where they meet the ship or sea.
- **Propellant and burst smoke (flipbook, 8x8 frames):** rolling, turbulent smoke with real
  billow detail and self-shadowing; grey-white for launch, darker grey for burst.
- **Muzzle flash (flipbook, 4 frames):** ragged tongue-shaped flame with a hot core, not a
  disc or star.

## 7. Placement for seduction

- **Trigger range:** 3 nm for subsonic threats, 5 nm for supersonic (inspector settings).
- **Side:** fire from the launcher on the side that puts the cloud **across** the missile's
  line of sight from the ship, never directly between ship and missile or directly behind
  the ship along that line. Prefer the downwind side so the cloud drifts away from the ship.
- **Geometry:** the tubes are fixed on the beam, so the cloud always bursts about 85-90 m
  abeam at about 30 m height. Separation then comes from the ship moving ahead (at 20 kn the
  ship is about 300 m from the cloud after 30 s, at 40 kn about 600 m) and from wind drift.
  This is the "behind the ship" the designer describes.
- **Ideal picture at missile arrival:** cloud 150-400 m from the ship, offset 20-60 degrees
  from the ship as seen from the missile, so the turn toward it is clearly visible and the
  miss distance is obvious.
