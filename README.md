# Naval Wargame

Global-scale modern naval wargame (Godot 4.7, Forward+). First milestone: the ocean.

## Run

Open the folder in Godot 4.7.x and press F5. The test scene is `scenes/ocean_test.tscn`.

Controls: WASD or arrows to pan, mouse wheel to zoom, Q/E or middle-drag to rotate, Shift to pan faster.

Screenshot run (saves to `captures/` and quits):

```
godot --path . --resolution 1920x1080 -- --capture <tag>
```

## Layout

- `ocean/` FFT simulation (compute shaders), LOD grid, surface shader
- `ships/` placeholder ships and the wake system
- `world/` placeholder islands, terrain and sky
- `camera/` RTS camera
- `docs/water-tech.md` water tech plan and next steps
