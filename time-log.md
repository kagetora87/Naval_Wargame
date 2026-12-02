# Time log

One line per action: date | thread | action | actual minutes (from commit, file and tool timestamps, Pacific time).

| Date | Thread | Action | Minutes |
|---|---|---|---|
| 2026-12-01 | Build AAA ocean water prototype | Engine recommendation and decision (Godot 4) | 2 |
| 2026-12-01 | Build AAA ocean water prototype | Attach repo, install Godot 4.7.2 + software Vulkan in cloud | 5 |
| 2026-12-01 | Build AAA ocean water prototype | Write FFT ocean (5 compute shaders, LOD grid, surface shader), islands, ships, wakes, camera, scene | 10 |
| 2026-12-01 | Build AAA ocean water prototype | Look tuning vs Anno reference, 5 capture rounds (glitter, foam, wakes, islands, framing) | 11 |
| 2026-12-01 | Build AAA ocean water prototype | Water tech plan doc, README, PR #1 | 3 |
| 2026-12-01 | Build AAA ocean water prototype | Flythrough camera mode for movie rendering | 3 |
| 2026-12-01 | Build AAA ocean water prototype | Port all game scripts GDScript -> C# (.NET), clean build, capture check | 8 |
| 2026-12-01 | Build AAA ocean water prototype | Render 20 s 1080p flythrough on software GPU (background, ~3 s/frame) | 32 |
| 2026-12-01 | Build AAA ocean water prototype | Push C# port, launch on Takeru PC via Remote Control (clone, build, import, run) | 3 |
| 2026-12-02 | Build AAA ocean water prototype | Measure wake gaps (debug views, raw wake texture) and fix: bow wedge joined to Kelvin arm, fine-pattern foam breakup | 3 |
| 2026-12-02 | Build AAA ocean water prototype | Spray spec (Fable 5.2 subagent, parallel) | 1 |
| 2026-12-02 | Build AAA ocean water prototype | Build bow plunge splash + rooster tail (particles, generated atlas, stern hump via wake texture, speed keys, capture mode) | 5 |
| 2026-12-02 | Build AAA ocean water prototype | Measure trigger and wake encoding (readback-step spikes, sRGB calibration), first look tuning, 4 capture rounds | 6 |
| 2026-12-02 | Build AAA ocean water prototype | Critic pass 1 (8 findings) and fixes: hand-lit spray shader, outward bow fans, low rooster wedge | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Critic pass 2 (5 findings) and fixes, time-based capture timing | 3 |
| 2026-12-02 | Build AAA ocean water prototype | FPS check spray on/off A/B/A (+0.0-0.7 ms) | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Spec doc, workflow write-up, time log, report | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Rougher wakes from Takeru's photo: hull-hugging bow wave, faint Kelvin foam with diverging ripple crests, wider meandering lumpy wake, warped lookup, ripple normals, reference-matched capture view | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Wake critic pass 1 (6 findings) and fixes: flat-topped wake, slick, foam islands (measured noise distribution; cellular ridges -> simplex blobs) | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Wake critic pass 2 (4 findings) and fixes: hull-length foam band, coverage cap, stronger ripples | 2 |
| 2026-12-02 | Build AAA ocean water prototype | FPS check found +3 ms CPU (per-vertex ImmediateMesh); moved wake mesh to ArrayMesh batch commit, back to 4.8-6.7 ms | 4 |
| 2026-12-02 | Build AAA ocean water prototype | Docs, time log, report | 3 |
