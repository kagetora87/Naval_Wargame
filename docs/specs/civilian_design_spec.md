# Civilian Coastal Village & Fishing Jetty Pack — Asset Design Specification

**Target Engine:** Godot 4.7.2 .NET (C#, Forward+ Renderer)  
**Visual Benchmark:** Anno 117 / Anno 1800 / Indo-Pacific & Mediterranean maritime villages  
**Faction / ROE Tag:** `NeutralCivilian` (registered with `DoctrineGrader` for collateral-damage ROE tracking; placed on non-military harbor fringes & central `Table` island outside military road-mask clearances).

---

## 1. Asset Roster (`assets/buildings/civilian/`)

| Asset | Dimensions | Gameplay / Placement Hooks | Destructibility Fragments & Sockets |
| :--- | :--- | :--- | :--- |
| `coastal_house_small.gltf` | 9.5 m × 7.0 m × 4.6 m H | Neutral civilian village 1-story house (`-0.60 m` terrain skirt) | `Foundation_Base`, `Frag_Walls`, `Frag_Roof`, `Rubble_Base`, `Fire_Socket_0`, `Smoke_Socket_0` |
| `coastal_house_med.gltf` | 12.0 m × 8.5 m × 7.8 m H | Neutral civilian village 2-story house with exterior stair, balcony & rooftop water tank | `Foundation_Base`, `Frag_Floor1`, `Frag_Floor2`, `Frag_Roof`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `fishing_jetty_wood.gltf` | 20.0 m L × 4.2 m W (deck `Z = +1.35 m`, pilings to `-4.5 m`) | `Moor_Point_1` & `Moor_Point_2` (waterline `Z = 0.0` along both sides to snap `harbor_tug_small.gltf`), `Snap_Shore` | `Foundation_Pilings`, `Frag_Deck`, `Frag_Boathouse`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `harbor_tug_small.gltf` | 16.0 m L × 4.8 m W (waterline `Z = 0.0`, keel `-1.5 m`) | Static/moored maritime harbor dressing snapping to `Moor_Point_1/2` | `Hull_Main`, `Wheelhouse`, `Mast_Boom`, `Fire_Socket_0`, `Smoke_Socket_0` |
