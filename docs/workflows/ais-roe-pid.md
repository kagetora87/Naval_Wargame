# Neutral Shipping, AIS & ROE / Positive ID Matrix

Phase 5 of the Dark Ocean slice adds neutral civilian shipping clutter (`VisionRules.NeutralSide = 2`), VHF **AIS transponders** (including dark and spoofing modes), a multi-source **Positive Identification (PID)** evidence ledger, and an opt-in **Rules of Engagement (ROE)** fire-clearance gate.

## Files
- AIS & neutral vessels:
  - `ships/ais/AisSettings.cs` (`res://ships/ais/ais_settings.tres`, F1 Tuning `IReadout`)
  - `ships/ais/AisTransponder.cs` (`AisMode`: `Normal` / `Dark` / `Spoofing`; VHF horizon + land check; civilian speed & military-ESM spoofing mismatch detection)
  - `ships/ais/NeutralVessel.cs` (factory helper spawning `Side = 2` merchant, tanker, and fishing vessels with procedural placeholder 3D shapes)
- ROE & PID:
  - `weapons/doctrine/RoeRules.cs` (`res://weapons/doctrine/roe_rules.tres`, F1 Tuning `IReadout`; `Enforced = false` default)
  - `weapons/doctrine/PidLedger.cs` (`PidSource` flags, `PidRecord`, `PidLedger`, `RoeEvaluator.CanEngage`)
- Integration:
  - `ships/vision/VisionRules.cs` (`NeutralSide = 2`)
  - `sensors/esm/BearingTrackFiles.cs` (feeds ESM military/fire-control/navigation emitter classifications into `PidLedger`)
  - `weapons/NsmLauncher.cs`, `weapons/torpedo/TorpedoLauncher.cs`, `weapons/sm6/Sm6VlsLauncher.cs` (opt-in `RoeEvaluator.CanEngage` gates)
- Selftest:
  - `dev/roe/RoeSelfTest.cs` (`--roe-fill`, `--roe-selftest`)

## Rules Contract
- `RoeRules.Enforced` defaults to `false` so existing weapon selftests remain 100% backward-compatible.
- Under `WeaponsTight`, offensive fire requires `Hostile` disposition backed by ≥ `TightMinHostileSources` (default 2) independent hostile PID sources, OR `HostileAct`, OR an explicit TAO `ForceAuthorize` override. `Neutral` vessels are never cleared under `WeaponsHold`, `WeaponsTight`, or `WeaponsFree`.
- Spoofing warships claiming civilian AIS automatically trigger `PidSource.AisMismatch` when observed speed exceeds `AisSettings.MaxCivilianSpeedKn` (default 22 kn) or when ESM classifies a military emitter on the same contact.

## CLI Commands
```powershell
dotnet build NavalWargame.csproj -v q -nologo
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path . res://dev/tuning/tuning_preview.tscn -- --roe-fill
& 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --headless --path . res://dev/tuning/tuning_preview.tscn -- --roe-selftest
```
