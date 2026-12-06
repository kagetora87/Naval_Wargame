# Standing EMCON and unified emitter registry

Use when a unit's standing Emission Control (EMCON) posture should govern its active RF/acoustic emitters (radars, active sonar, jammers, Link 16, embarked aircraft radars), when configuring radar blink schedules or sector blanking, or when querying all currently radiating RF emitters in the scene.

## The pieces

| File | What it holds |
|---|---|
| `sensors/emcon/emcon_rules.tres` (`EmconRules`) | master on/off, default standing state (`Delta`), Charlie blink-cycle defaults (`DefaultBlinkOnSeconds`, `DefaultBlinkOffSeconds`), fire-control / reactive-jammer / active-sonar overrides, and RF power/gain defaults for jammers, active seekers, and datalinks |
| `sensors/emcon/EmconController.cs` | per-unit `Node` attached automatically to every `Ship` (and optionally to `Helicopter`/`Aircraft`): holds standing `EmconState`, blink clock, and sector-blanking arc, and merges with `ShipDoctrineController` reactive ARH EMCON |
| `sensors/emcon/EmitterRegistry.cs` | zero-allocation frame-cached snapshot of every currently radiating `ActiveEmitter` across `ShipRadar.All`, `Helicopter.All`, `Aircraft.All`, `Jammer.All`, active `Missile`/`Sm6Missile` seekers, and `Link16` terminals |
| `dev/emcon/EmconSelfTest.cs` | headless test (`--emcon-selftest`) and `.tres` field filler (`--emcon-fill`) |

All settings show on the Tuning screen (F1) under **Sensors** (`EMCON · Emission control`) with a live `IReadout` summarizing the permissions matrix, Charlie blink duty cycle, and live active emitter counts by band.

## Standing EMCON states (`EmconState`)

Ordered from least restrictive (`Delta = 0`) to full silence (`Alpha = 3`):

| State | Search Radar | Fire-Control Radar | Active Sonar | Jammer | Link 16 |
|---|---|---|---|---|---|
| `Delta` (default) | On | On | On | On | On |
| `Charlie` | Blink (`BlinkOnSeconds` / `BlinkOffSeconds`) | On (configurable) | Off | Reactive doctrine only | On |
| `Bravo` | Off | Off | Off | Off | On |
| `Alpha` | Off | Off | Off | Off | Off |

- **Priority merge with reactive ARH EMCON:** `EmconController.EffectiveState` takes the stricter of the standing `EmconState` and `ShipDoctrineController.ActiveEmconState` (`SilenceSearchRadars` → `Charlie` with search radars forced off; `FullRadarSilence` → `Bravo`). Clearing an incoming ARH threat never weakens a player-ordered `Bravo` or `Alpha` state.
- **Embarked helicopters:** `EmconController.Resolve(unit)` checks for an `EmconController` directly on the unit first; if absent on a `Helicopter`, it falls back to its live `HostShip`'s `EmconController`.
- **Non-destructive gating:** Standing EMCON never overwrites player toggles (`SonarSensor.ActiveEnabled`, `Jammer.Active`, `Helicopter.RadarEnabled`, `Ship.Link16Enabled`). Relaxing EMCON back to `Delta` restores previously enabled emitters immediately.

## Sector blanking & Charlie blinking

- **Charlie blinking:** Each `EmconController` tracks `BlinkElapsed` while `EffectiveState == EmconState.Charlie`. Window `[0, BlinkOnSeconds)` is radiating; `[BlinkOnSeconds, BlinkOnSeconds + BlinkOffSeconds)` is silent. `ShipRadar.ScansOf` pauses during silent windows and resumes in the next radiating window.
- **Sector blanking:** When `SectorBlankHalfWidthDeg > 0`, `ShipRadar.Scan` skips contacts whose true compass bearing from the ship (`0° = -Z`, clockwise) falls inside `[SectorBlankCenterDeg - half, SectorBlankCenterDeg + half]` wrapped modulo 360°, and `EmitterRegistry` clamps the emitter's radiating sector arc to the unblanked complement `(center + 180) ± (180 - half)`.

## `EmitterRegistry`

- `EmitterRegistry.Active()` returns a frame-stamped `IReadOnlyList<ActiveEmitter>` backed by a reusable static `List<ActiveEmitter>` with zero per-frame allocations (`EmitterRegistry.Invalidate()` or `Refresh()` forces an immediate rebuild after mid-frame state changes).
- `ActiveEmitter` records `Owner`, `Side`, `Position`, `AntennaHeightM`, `Band` (`SearchRadar`, `FireControlRadar`, `Jammer`, `ActiveSeeker`, `Datalink`), `PowerKw`, `GainDb`, `EmitterId`, `SectorCenterDeg`, and `SectorHalfWidthDeg`, plus `RadiatesToward(Vector3 worldPos)`.
- Silenced, submerged (`Submarine.CurrentDepthMeters > 19 m`), sunk, or battle-damaged (`DamageSystem.IsUp == false`) emitters are excluded from `EmitterRegistry.Active()`.

## Adding things & tests

- **New fields on `EmconRules`:** add `///` XML doc comments with a unit in brackets (e.g. `(s)`, `(kW)`, `(dB)`), then run `-- --emcon-fill` and commit `sensors/emcon/emcon_rules.tres`.
- **Headless verification:**

```bash
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --emcon-selftest   # exit 1 on failure
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --emcon-fill       # write all fields to emcon_rules.tres
```

- **Part A (Rules):** permissions matrix (`Delta`/`Charlie`/`Bravo`/`Alpha`), blink cycle timing, `355° ± 15°` sector-blanking wraparound, priority merge with `ArhEmconPolicy`.
- **Part B (Live DDG-51, x8 time):** `Delta → Bravo → Alpha → Charlie` transitions updating `EmitterRegistry.Active()`, `ShipRadar.ScansOf` pausing/blinking, and sector-blanked vs unblanked contact detection.
- **Part C (Integration):** damaged emitter exclusion, reactive ARH priority retention, reactive jammer override in `Charlie`, airborne `MH-60R` inheritance, and active `Missile` seeker registration.
