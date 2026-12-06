# Sea-Surface & Coastal Edge Prop Pack — Design Spec

## Overview
- **Asset Folder:** `assets/props/maritime/`
- **Build Scripts:** `tools/blender/maritime/`
- **Target Engine:** Godot 4.7.2 .NET (Forward+), Anno-117 / modern Indo-Pacific military RTS bar.

## Assets (11 `.gltf` Models)
1. **Navigation & MCM Buoys (`buoy_channel_red.gltf`, `buoy_channel_green.gltf`, `buoy_mcm_yellow.gltf`):**
   - 3.5 m above waterline (`Z = 0` to `+3.5 m`) + submerged counterweight skirt & mooring eye (`Z = -2.4 m` to `0.0 m`) so waves never expose hollow undersides.
   - Cylindrical steel buoy hull with salt/algae waterline band, 4-leg open lattice daymark tower, angled solar panel, octahedral radar reflector, IALA topmark (red can, green cone, yellow St. Andrew's X-cross), and top emissive `Beacon_Light`.
   - `buoy_mcm_yellow.gltf` spawns automatically along `McmSweepController` cleared Q-route corridors.
2. **Coastal Lighthouse (`coastal_lighthouse.gltf`):**
   - 22 m tapered concrete/stone cylindrical tower (whitewashed with bold red mid-band) resting on a deep concrete/stone rock-footing plinth (`Z = -3.0 m` to `+1.2 m`).
   - Gallery walkway with iron railing, glazed multi-pane lantern room with brass/glass Fresnel lens + `Beacon_Light`, red cupola dome + lightning rod, and adjacent whitewashed keeper/generator outbuilding with pitched red roof.
3. **Modular Harbor Breakwater (`breakwater_straight_20m.gltf`, `breakwater_endcap.gltf`):**
   - Seamless 20 m modular rubble-mound + concrete crown-wall breakwater arm lined with interlocking 4-legged concrete tetrapod armor units on the seaward slope and concrete quay ledge + mooring bollards on the leeward side.
   - Rounded `breakwater_endcap.gltf` adds wrapped tetrapod armor around the seaward nose plus a red/green port-entry beacon tower (`Beacon_Light`).
4. **Harbor Fuel / Munitions Barge (`fuel_barge_dumb.gltf`):**
   - 36 m × 11.5 m unmanned flat-deck steel barge with raked bow/stern, oxide-red anti-fouling lower hull, black freeboard, dark non-skid deck, twin cargo piping manifolds with valve handwheels, cargo expansion trunks/hatches, 6 twin-bitt mooring bollards, 10 hanging rubber tire fenders, and navigation `Beacon_Light`.
5. **Offshore Oil/Gas Platform (`offshore_platform.gltf`):**
   - Compact 4-leg steel jacket offshore platform (`32 m × 28 m` deck at `Z = +18.0 m`), 4 battered steel lattice legs descending to `Z = -25.0 m` below waterline with K/X bracing and boat-landing fenders.
   - Two-tier topsides with process vessels, accommodation block, deck crane, 22 m open-lattice drilling derrick (`Beacon_Light` at apex), cantilevered flare boom with flame tip, twin orange lifeboats on davits, and corner octagonal helideck (`Helideck_Spot` Empty) + `RadarEcho` registration.
6. **Sea Mines & Life Raft (`mine_moored_horned.gltf`, `mine_influence_bottom.gltf`, `life_raft_orange.gltf`):**
   - `mine_moored_horned.gltf`: Ø 1.05 m spherical cast-iron moored Hertz-horn sea mine with 14 chemical horns, welded seam collar, tether cable, and steel sinker anchor (`MineField.cs`).
   - `mine_influence_bottom.gltf`: 2.8 m cylindrical bottom influence / CAPTOR-style sea mine with acoustic/magnetic sensor ports, lifting lugs, and tail stabilizer shroud (`MineField.cs`).
   - `life_raft_orange.gltf`: 3.8 m octagonal inflatable high-vis international orange military life raft with twin stacked buoyancy tubes, arched canopy, retro-reflective SOLAS tape strips, boarding ladder, and top `Beacon_Light` strobe.

## Gameplay Rig Hooks
- `Beacon_Light`: Emissive night/fog strobe on buoys, lighthouse, breakwater endcap, fuel barge, offshore platform, and life raft (`Conditions.Light < 0.45`).
- `Helideck_Spot`: Touchdown Empty on `offshore_platform.gltf` corner helideck.
- `RadarEcho`: Strong clutter/landmark radar return tag on `offshore_platform.gltf` and `coastal_lighthouse.gltf`.
