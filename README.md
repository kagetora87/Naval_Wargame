# Naval Wargame

Global-scale modern naval wargame (Godot 4.7 .NET, C#, Forward+). First milestone: the ocean.

## Run

Open the folder in Godot 4.7.x .NET (needs the .NET 8 SDK) and press F5. The test scene is `scenes/ocean_test.tscn`.

Controls: WASD or arrows to pan, mouse wheel to zoom, Q/E or middle-drag to rotate, Shift to pan faster. `[` / `]` fleet speed, F4 bow splash on the nearest ship, F3 ocean debug view.

Screenshot run (saves to `captures/` and quits):

```
godot --path . --resolution 1920x1080 -- --capture <tag>
```

Flythrough video (renders every frame, so it works on slow machines too):

```
godot --path . --write-movie out.avi --fixed-fps 30 -- --flythrough
```

## Working rules

- Read `docs/workflows/README.md` before starting a task and follow any workflow that fits.
- Log actual minutes per action in `time-log.md`; base estimates on it.

## Layout

- `ocean/` FFT simulation (compute shaders), LOD grid, surface shader
- `ships/` placeholder ships and the wake system
- `world/` placeholder islands, terrain and sky
- `camera/` RTS camera
- `docs/water-tech.md` water tech plan and next steps
