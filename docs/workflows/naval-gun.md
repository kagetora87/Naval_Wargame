# Naval gun (57 mm gun on the LCS 2)

Use for any deck gun: firing solution, shells, fuzes, muzzle and burst effects, the heat-shimmer trail, sounds.
First built for the 57 mm gun (`weapons/gun/`, spec `docs/specs/gun_57mm_design_spec.md`).

## Steps

1. **Spec.** A Fable 5.2 subagent gets Takeru's ask and the public figures and writes the spec. Tag every number
   [P] published or [E] estimate. Nothing about burst effects or lethality is public for this class of gun.
2. **Settings resource.** `NavalGunSettings` (`gun_57mm_settings.tres`): published figures as defaults, estimates
   labelled as estimates in the tooltip, groups Engagement / Mount / Ballistics / Fuze / Damage / Look.
   Takeru tunes these himself in the inspector.
3. **Gun logic** (`NavalGun.cs`): works on any model with `X_Train`, `X_Elev` mount nodes and an `X_Muzzle` empty.
   Ballistic solution with drag and lead, mount slews at its rates, one round per 60/rate seconds, shells are
   simulated points (no drawn body when the round has no tracer). Fuze by target size: proximity burst short of a
   small boat, impact on a ship (`HoleSpec.Gun()`, no fire). Events Fired / Hit / Missed / BoatDisabled.
4. **Effects** (`GunFx.cs`): muzzle flash (2-3 frames), faint smoke, airburst with fragment cone and peppered
   water, ship impact, sea splash.
5. **Heat-shimmer trail.** See the lessons below: 2D strips over the finished picture, not a refracting mesh in the scene.
6. **Sounds.** Takeru's ElevenLabs takes live in `Generated Assets/57mm` on his PC (the key is only there).
   Stage them to the cloud, measure them (length, peak, spectrum pictures with ffmpeg `showspectrumpic`), convert
   with silence trim, peak levelling and mono ogg, and wire them in `GunFx`. Nobody in the cloud can hear them:
   say which takes were picked by measurement and let Takeru judge by ear in a normal game run.
7. **Runs.** `GUN_RUN=fire|boat|ship|miss|path|fps` with `-- --capture-gun <tag>` and `--fixed-fps 30`
   (cloud adds `NSM_NOLAND=1`). `path` is the headless numbers check. Keys: F8 at the nearest TEST boat,
   Shift+F8 at the target ship.
8. **Critics, PC pictures, FPS** as in missile-effects.md.

## Lessons

- **Refraction over the sea must be drawn over the finished picture.** A spatial shader's screen texture is
  copied before the transparent pass, and the ocean is transparent, so a refracting strip in the scene shows the
  picture without the sea: a pale band. `ShimmerPost` projects each trail to the screen and draws it as a 2D
  strip on a canvas layer above the 3D picture; the canvas shader's screen texture is the finished image, ocean
  included. Any later heat haze (exhausts, fires) can be drawn the same way.
- **Do not use a full-screen map for it.** The first version drew the strips into a SubViewport strength map
  and bent the picture with a full-screen rectangle: 5-6 ms a frame on Takeru's PC (measured in one run with
  the shimmer on and off). Shading only the strips' own pixels costs next to nothing.
- 2D strips are not hidden by a hull in front of them. At 3 px for a quarter of a second nobody has seen it;
  if it ever shows, cull trail points on the CPU with `HullProbe`.
- **A flash shorter than two frames may never be drawn.** The 0.04 s muzzle flash showed in one frame at 30 fps
  and in none of the screenshots. Keep flashes at 0.08 s or more (`MuzzleFlashTime`), and in capture runs aim
  the camera before the event and save the frames as rendered: a shot taken after moving the camera is a frame
  late.
- `Basis.Scaled()` scales along world axes. To stretch a mesh along its own axis use
  `basis * Basis.FromScale(...)`; the flash cone was a flat disc until this was fixed.
- Generated one-shot takes come back with very different levels (the gun reports peaked at -20 dB, the hull
  hits at 0 dB). Level every take to the same peak before wiring.
