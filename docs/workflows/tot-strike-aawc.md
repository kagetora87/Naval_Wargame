# Multi-Platform TOT Strike Packages & AAWC Sector Doctrine

Use when coordinating multi-platform anti-ship strikes (staged numbered Fire Missions, simultaneous launch, or staggered Time-on-Target with MALD precursors) or assigning AAWC escort defense sectors. Implements Kill-Web Phase 5 (`docs/specs/kill_web_plan.md`).

## Files

| File | Purpose |
|---|---|
| `weapons/strike/TotStrikePackage.cs` | `TotStrikePackage` ("Fire Mission 01", ...), `ShooterOrder` (Ship, Submarine, Aircraft/P-8A, NMESIS, or MALD/OWA precursor), `StrikeCoordinationMode` (`TimeOnTarget` / `SimultaneousLaunch`), `StrikePackageState` (`Staged` / `Executing` / `Completed` / `Cancelled`), iterative moving-target lead, per-order cancel & whole-mission scrap |
| `weapons/strike/TotScheduler.cs` | `TotScheduler` (`Shared` singleton + instantiable for tests): manages staged/executing packages, honors `RoeEvaluator.CanEngage`, fires each platform on its scheduled second (aborting sunk/out-of-ammo shooters cleanly without affecting siblings), tracks `ActiveProjectiles` for NTDS target lines |
| `ships/orders/AawcSectorDoctrine.cs` | Per-escort standing AAW azimuth sector (true north or formation-relative, 0°/360° wraparound), threat-class ownership (`ASBM`, `Supersonic`, `Subsonic`, `Drones`), and `12 nm` own-ship self-defense override |
| `weapons/sm6/Sm6VlsLauncher.cs` | Calls `AawcSectorDoctrine.Covers(Ship, t.Threat)` inside `CanEngage` (unrestricted by default when no sector doctrine is configured) |
| `dev/strike/TotSelfTest.cs` | CLI `--tot-selftest` (Part A pure math + Part B live LCS-2 / DDG-51 TOT strike & 2-DDG sector split) |

## Headless Tests

```powershell
godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --tot-selftest
```
