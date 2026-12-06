# Tactical Communications & SATCOM Pack — Asset Design Specification

**Target Engine:** Godot 4.7.2 .NET (C#, Forward+ Renderer)  
**Visual Benchmark:** Anno 1800 / Warno / Real-world EABO & island military Link-16 / SATCOM sites  
**Operational Hook:** Tied to `TheaterSite.Operational01` — destroying the comms site degrades island Link-16 / coastal VHF relay range.

---

## 1. Asset Roster (`assets/buildings/comms/`)

| Asset | Dimensions | Gameplay / Rig Hooks | Destructibility Fragments & Sockets |
| :--- | :--- | :--- | :--- |
| `comms_mast_lattice.gltf` | 7.5 m × 7.5 m pad × **35.0 m H** | `Antenna_Top` (Empty at `Z = 35.2 m` apex for Link-16 / VHF horizon), `Beacon_Light` (emissive red strobe at `Z = 35.0 m`) | `Foundation_Base`, `Frag_Cabinet`, `Frag_Mast_Lower`, `Frag_Mast_Upper`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `satcom_terminal_iso.gltf` | 10.5 m × 7.5 m pad × 5.2 m H (20-ft ISO shelter + 3.5 m parabolic SATCOM dish) | `Dish_Train` (0–1 azimuth yaw on pedestal turret), `Dish_Elev` (0–1 elevation pitch `0°..85°`, sweep-checked clear of pedestal & shelter) | `Foundation_Base`, `Frag_Shelter`, `Frag_Dish_Base`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
