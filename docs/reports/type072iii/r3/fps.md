# Type 072-III r3 FPS check (Takeru's PC, 2026-12-11)

- **Setup:** Blender closed, no llama-server.exe running. The game ran in the sandbox scene, which has 15 ships.
- **Build:** the game started through the naval-game MCP game_launch from the current `dotnet build`. This is not an exported release build.
- **Method:** one run. RTS camera at 300 m (auto pitch -36.4 deg) with the review ship in view, then the same camera moved 3,000 m to starboard over empty sea. Order A/B/A, 10 s game_wait each.

| View | avg ms | fps | p95 ms |
|---|---|---|---|
| A ship in view | 19.13 | 52.3 | 23.16 |
| B empty sea | 17.85 | 56.0 | 22.00 |
| A ship in view again | 18.97 | 52.7 | 22.55 |

- **Result:** the ship costs about **+1.2 ms avg** (about 7 %). That is inside the ~10 % noise band, but it repeated on the second A, so it is likely real and small.
- **Note:** the empty-sea baseline (17.9 ms) is the sandbox scene's own cost with its other ships, not idle.
