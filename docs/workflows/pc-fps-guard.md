# PC FPS guard

Run this before every FPS check on Takeru's PC. It makes sure the PC is in its normal state, and when it is
not, it records what is using the GPU and CPU while the slowdown is happening.

Why: on 2026-12-03 every PC FPS run from about 8 AM to 3:36 PM measured 3-4x slower than usual (chaff idle
31.6 ms), and an hour later the same build measured 6.9 ms. By then nothing was left to measure. Power plan,
AC, vsync, `--fixed-fps`, monitor and GPU routing, and Blender were all ruled out afterwards. Still running was an
orphaned `llama-server.exe` that the Aquila helper had left behind, holding 5.6 of the 8 GB of VRAM. A running game
pushes the card to about 7.7 of 8.2 GB.

## Steps

1. Close Blender (FPS rule) and check that no other thread is running the game in `D:\Naval Wargame`.
2. From the repo root:
   `powershell -ExecutionPolicy Bypass -File docs\workflows\pc-fps-guard.ps1`
   It launches the existing build (no `dotnet build`), with `--print-fps` at 1920x1080 on the default view, and takes
   about 10 s of idle frame times. Then it closes the window, which goes through `GameQuit`. Time-out is 2 minutes.
3. Read the exit code:
   - **0**: the idle median is at or below 12 ms (normal is about 7-8 ms with the forest and ships on the default view). Go on
     with the FPS check, and put the guard's idle number in the report.
   - **2**: the PC is slow. Do not measure. The report (`%TEMP%\naval-fps-guard\guard_<time>.report.txt`, path printed)
     was taken with the game still running. It lists:
     - Godot's priority and Efficiency mode (EcoQoS) state, and the same for its parent processes
     - the power plan and AC state
     - `nvidia-smi` clocks, use, VRAM, power and throttle reasons
     - GPU engine use and dedicated VRAM by process
     - the top CPU processes and the CPU clock
     Post the report to the coordinator and Takeru before doing anything else.
   - **1**: the game printed no frame times (crash or wrong path). Check the `.log` next to the report.
4. `-ThresholdMs 5` forces the slow path, to test the snapshot.

## Known suspects to look for in a slow report

- Another process holding VRAM (`llama-server.exe` from Aquila: 5.6 GB) or using a GPU engine.
- Godot or its parents running with EcoQoS on, or below Normal priority (a launch from a backgrounded session).
- `clocks_event_reasons` showing thermal slowdown (0x20/0x40/0x80) instead of the usual power cap (0x4).
