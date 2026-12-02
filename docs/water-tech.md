# Water tech plan

Goal: Anno 117-quality open sea seen from an RTS camera, scaling from deck level to a strategic
view of a whole theatre, with dozens to hundreds of ships, drones and USVs on it.

Engine: Godot 4.7 .NET (C#), Forward+ renderer (needs RenderingDevice for compute).

## What the prototype has (this PR)

| Area | Approach | Files |
|---|---|---|
| Waves | Tessendorf FFT on the GPU. JONSWAP spectrum with cos^2s directional spreading, finite-depth dispersion. 3 cascades of 256² (733 m, 151 m, 31 m tiles, non-commensurate to hide tiling), each owning its own wavenumber band so energy is not double counted. | `ocean/OceanFft.cs`, `ocean/compute/*.glsl` |
| FFT | One workgroup per row/column, radix-2 in shared memory, 4 complex buffers carry 8 real fields (displacement xyz, slopes, Jacobian terms). Mipmaps built by compute every frame. | `ocean/compute/fft.glsl`, `mipgen.glsl` |
| Choppiness and foam | Horizontal displacement (lambda ≈ 1) gives sharp crests. Foam is generated where the Jacobian drops below a threshold (folding crests) and decays over time in the displacement texture's alpha. | `ocean/compute/assemble.glsl` |
| Mesh and LOD | One connected camera-following grid (513² verts) whose cell size grows exponentially from the centre, so there are no LOD seams. Snapped to world space so near vertices don't swim. Base cell size doubles with camera height (0.5 m at deck level, 32 m+ at strategic zoom). Each cascade's displacement fades out where the local vertex spacing can't represent it; normals keep the detail via mipmapped, anisotropic sampling. The last ring reaches 120 km for the horizon. | `ocean/Ocean.cs` |
| Shading | Lit PBR: Godot's sky radiance and Fresnel give reflections and sun specular. Body colour from depth absorption (per-channel, red dies first) over a refracted copy of the seabed, turquoise in shallows. Subsurface glow on crests facing away from the sun. Distance-based roughness plus fwidth(normal) as specular anti-aliasing, so far water keeps a sheen instead of glitter. | `ocean/ocean_surface.gdshader` |
| Shoreline | Terrain heightmap and a shore-distance field (chamfer transform) are passed to the ocean. Waves shrink over the last ~14 m of depth, foam bands roll in toward the shore, and depth-buffer contact foam appears wherever water meets rock or hull. | `world/Islands.cs`, ocean shader |
| Wakes | All ships' wakes are drawn top-down into one 1024² texture around the camera focus (turbulent centre strip, Kelvin arms at 19.5°, bow waves). The ocean reads it as foam and roughness. One small draw per ship. | `ships/WakeSystem.cs` |
| Buoyancy | Async GPU readback of the two largest cascades every 0.1 s. Ships sample 4 points for heave, pitch and roll, damped for hull size. | `OceanFft.SampleHeight`, `ships/Ship.cs` |
| Camera | Orbit camera whose pitch flattens as you zoom in. | `camera/RtsCamera.cs` |

## Next steps for the water, in order

1. **Profile on real hardware.** The cloud renders on a software GPU at ~1 fps, so no performance numbers yet. Expect FFT + mips under 0.5 ms on a mid-range GPU. Check the 513² grid and the wake viewport.
2. **Look pass against Anno.** Water colour and sky reflection tuning, a real foam texture set (albedo + normal), whitecap shape, and a sea-state preset system (calm, moderate, rough) driving wind, choppiness and foam together.
3. **Wake upgrade.** Add a displacement channel to the wake texture so wakes and bow waves raise the surface, not only paint foam. Propeller wash turbulence and speed-dependent wake length. Small craft (USVs, drone boats) get scaled-down wakes for free.
4. **Shoreline waves.** Wave direction bent toward the shore using the distance-field gradient, plus breaking-wave foam lines. Needs the real landmass pipeline.
5. **Strategic zoom.** Above ~20 km, switch the ocean to a stylised map shader (bathymetry tint, no displacement), and add a floating origin so a global map keeps float precision.
6. **Gameplay hooks.** Splashes, missile impact rings and torpedo tracks written into the same top-down texture; underwater view for UUVs and mines (fog + caustics) as a separate mode.
7. **Weather.** Time of day, overcast skies, and storms by raising wind speed (the spectrum responds physically).

## Performance notes

- Ocean cost is fixed per frame and independent of unit count: 3×256² FFT, 1 grid draw.
- Wakes cost one ImmediateMesh rebuild and one draw per ship. For hundreds of units, move trail
  geometry to a single MultiMesh or a compute splat.
- Buoyancy readback is async (no GPU stall) and reads 2 MB each 0.1 s. For hundreds of units, sample the
  heights on the GPU in a compute pass and read back only the per-unit results.
