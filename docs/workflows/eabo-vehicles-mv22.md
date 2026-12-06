# EABO Support Vehicles, AN/TPS-80 G/ATOR, Shahed-136 Launcher & MV-22B Osprey (Pass B)

Pass B wires the mobile EABO ground radar, containerized Shahed-136 OWA swarm truck, 6x6 road logistics trucks, and MV-22B tiltrotor into live simulation, sensors, EMCON, Link 16/CEC, procedural road logistics, scenarios, and headless self-tests.

## Platforms & Systems Implemented

- **AN/TPS-80 G/ATOR Mobile Radar (`vehicles/GatorVehicle.cs`, `vehicles/gator/GatorSettings.cs`, `gator_settings.tres`, `sensors/radar/sets/tps80_gator.tres`, `sensors/esm/emitters/tps80_gator.tres`):**
  - Road-mobile `GroundVehicleBase` subclass loading `res://assets/vehicles/gator/gator_system.gltf` with articulating outriggers (`Outrigger_FL/FR/RL/RR`), radar elevation (`Radar_Elevation_Pivot` to `+74°`), `360°` azimuth turntable (`Radar_Azimuth_Pivot`), trailer hitch yaw, and trailer wheel spin.
  - Emplaced/packed state machine (`OrderDeployRadar()`, `OrderPackRadar()`, `DeployImmediate()`, `PackImmediate()`) with automatic pack-up before road march.
  - Registers into `EmitterRegistry`, `Link16`, `CecNetwork`, `TrackFiles`, and `RadarEcho`, obeying `EmconController` silence gates (`EmconState.Alpha`).

- **Containerized 5-Rail Shahed-136 OWA Launcher (`vehicles/ShahedLauncherVehicle.cs`, `weapons/decoys/shahed136.tres`, `DecoyDroneSettings.cs`, `DecoyDrone.cs`):**
  - 6x6 `GroundVehicleBase` loading `res://assets/vehicles/shahed_launcher/shahed_launcher.gltf` with elevating `NLU_Elev` container, hydraulic cylinder, outriggers, 5 opening `Roof_Panel_1..5` hatches, and 5 stowed `shahed136.gltf` rails (`Drone_Slot_1..5`).
  - Binds directly to `SwarmLauncher` (firing `shahed136.gltf` OWA waves with RATO booster separation after `1.5 s` and pusher propeller rotation) and `EaboShootAndScoot` (post-salvo counter-battery exposure spike + automatic road reload/scoot).

- **6x6 Resupply Convoy Trucks (`vehicles/SupportResupplyVehicle.cs`):**
  - Handles `fuel_tanker_6x6.gltf` (`FuelTanker`) and `munitions_truck_6x6.gltf` (`MunitionsTruck`) aligned to Godot's `-Z` forward axis, animating `Wheel_FL/FR_Train` steering, 6x6 wheel roll (`Wheel_L1..3_Roll` / `Wheel_R1..3_Roll`), and `Crane_Train` munitions unloading.
  - Routes along `RoadNavigator` island graphs (`OrderResupplyRun`, `OrderResupplyToHelipad`) to replenish `TheaterSite` JP-8 fuel and NSM reserves, `AirbaseController` airbase stocks, and nearby expended `NmesisVehicle` / `ShahedLauncherVehicle` launchers.

- **MV-22B Osprey Tiltrotor (`aircraft/Mv22Aircraft.cs`, `aircraft/Mv22Settings.cs`, `aircraft/mv22_settings.tres`):**
  - Inherits `Aircraft` so it joins `Aircraft.All`, Fuel/Loadouts/AAR, Radar/EMCON, and Link 16/CEC cleanly (preserving `04_air_wing_bastion` AEW relay compatibility).
  - Animates `Nacelle_L` & `Nacelle_R` conversion between `0°` vertical helicopter hover and `-90°` horizontal airplane cruise, counter-rotating proprotors (`Rotor_Hub_L/R`), retractable landing gear, and aft cargo ramp.
  - Supports `OrderHoverMode`, `OrderCruiseMode`, `OrderShuttle`, and `OrderShuttleHelipads` for automated inter-island EABO fuel and NSM canister airlift.

- **Scenario & Tactical UI Integration:**
  - `ScenarioDefinition` & `ScenarioLoader` spawn native `GatorVehicle` (`gator`), `ShahedLauncherVehicle` (`shahed_launcher`), `SupportResupplyVehicle` (`fuel_tanker`, `munitions_truck`), and `Mv22Aircraft` (`mv22`).
  - `ScenarioEditor` and `CurriculumSelfTest` register `fuel_tanker` and `munitions_truck`; `TacticalHud` & `NtdsOverlay` display and support selecting/moving/convoying the new EABO ground vehicles.

## Self-Test & Build Verification

```powershell
dotnet build 'd:\Naval Wargame\NavalWargame.csproj' --no-restore -v q -nologo
D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --headless --path 'd:\Naval Wargame' res://dev/tuning/tuning_preview.tscn -- --asset-wiring-selftest
```

`--asset-wiring-selftest` exercises all resource/glTF rig validations, G/ATOR radiation + EMCON + CEC tracking, Shahed-136 wave launch + shoot-and-scoot, 6x6 support truck road resupply, MV-22 nacelle conversion + EABO helipad shuttle, and `ScenarioLoader` instantiation.

## Lessons Learned

- `TerrainWorld.SampleGroundHeight` returns `-999` when `TerrainWorld.Visible == false` unless `TerrainWorld.GroundHeightOverride` is bound; headless tests checking real terrain/radar sightlines on a procedurally generated map should bind `xz => terrain.HeightAt(xz)` and clear it in `finally`.
- `fuel_tanker_6x6.gltf` and `munitions_truck_6x6.gltf` were authored facing `+Z`; rotating the instantiated mesh `180°` around Y aligns the cab along `-Z` forward with `WheelSpinSign = 1f`.
- In `TuningCatalog.ParseSource`, every `[Export]` resource class implementing `IReadout` must inherit `Resource` directly with valid bracketed units (`[m/s]`, `[deg]`, `[1/s]`, `[t]`, `[x]`, `[0-1]`, `[s]`, `[m]`) and concise XML doc comments.
