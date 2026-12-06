# Naval Shipyard Drydock & Slipway Pack — Asset Design Specification

**Target Engine:** Godot 4.7.2 .NET (C#, Forward+ Renderer)  
**Visual Benchmark:** Anno 1800 / Warno / Modern naval graving dock & frigate refit shipyard  
**Operational Hook:** Bound to `TheaterSite.Operational01` — bomb/missile strikes visibly disable shipyard repair throughput.

---

## 1. Asset Roster (`assets/buildings/shipyard/`)

| Asset | Dimensions | Gameplay / Rig Hooks | Destructibility Fragments & Sockets |
| :--- | :--- | :--- | :--- |
| `drydock_graving.gltf` | 130 m × 26 m inner bay (148 m × 42 m overall; floor `-8.2 m`, coping `+2.8 m`, waterline `0.0 m`) | `Dock_Berth` (Empty at centerline/waterline `0, 0, 0` facing `-Y` sea mouth), `Caisson_Gate_Slide` (0–1 sliding sea gate `+28 m` into side pocket) | `Foundation_Basin`, `Frag_Keel_Blocks`, `Frag_Utilities`, `Rubble_Base`, `Fire_Socket_0..2`, `Smoke_Socket_0..1` |
| `slipway_cradle.gltf` | 60 m sloped concrete ramp (`8.5°` grade, `+4.8 m` to `-4.2 m`) + 18 m wheeled hull cradle + upper winch house | `Cradle_Winch` (0–1 translation along `8.5°` twin steel rails) | `Foundation_Ramp`, `Frag_Winch_House`, `Rubble_Base`, `Fire_Socket_0..1`, `Smoke_Socket_0` |
| `shipyard_gantry_shed.gltf` | 45 m L × 24 m W × 18 m H open-ended steel fabrication hall | Open drive-through assembly bay (`21 m × 14.5 m` clearance) + visible interior yellow overhead bridge crane (`Z = 13.8 m`) | `Foundation_Base`, `Frag_Walls_L`, `Frag_Walls_R`, `Frag_Roof`, `Frag_Bridge_Crane`, `Rubble_Base`, `Fire_Socket_0..2`, `Smoke_Socket_0..1` |
