# JH-7A Fighter-Bomber & PLANAF Modular Ordnance Suite Design Spec

## 1. Stage A — Modular PLANAF Ordnance Assets (`tools/blender/plan_ordnance/build_plan_ordnance.py`)
All ordnance assets follow Blender `+Y` nose forward, `+Z` up → Godot `-Z` forward, `+Y` up (`export_yup=True`), centered on their geometric midpoint with `Exhaust_Rocket` / `Exhaust_Ramjet` at the nozzle exit and `Attach_Pylon` on the top centerline for modular mounting/detachment.

| Asset | Export Path | Dimensions (`L × D`) | Key Identifying Features |
|---|---|---|---|
| **PL-10** (SRAAM) | `assets/weapons/pl10/pl10.gltf` | `3.00 m × 0.160 m` | Glossy dark hemispherical IIR seeker dome, 4 small nose strakes, 4 long low-aspect mid-body strake wings, 4 iconic stepped/notched TVC tail fins, 3 dorsal rail lugs |
| **PL-12** (MRAAM) | `assets/weapons/pl12/pl12.gltf` | `3.93 m × 0.203 m` | White tangent-ogive radome, 4 large swept cropped-delta mid-body wings (`0.67 m` span), 4 large swept tail fins (`0.75 m` span), dark-bronze forward fairing strip |
| **PL-15** (BVRAAM) | `assets/weapons/pl15/pl15.gltf` | `4.00 m × 0.203 m` | Pointed light-grey/white radome, 4 compact clipped-delta mid-body wings (`0.50 m` span), 4 compact cropped trapezoidal tail fins (`0.50 m` span) |
| **YJ-12** (AShM) | `assets/weapons/yj12/yj12.gltf` | `6.30 m × 0.600 m` | Dark-grey sharp ogive radome, white body with bright orange-red nose bands & `YJ-12` stencil, 4 cruciform hollow oblique-shock supersonic ramjet air intakes, 4 swept mid wings (`1.48 m` span), 4 swept aft steering fins (`1.12 m` span) |
| **JH-7 Ventral Tank** | `assets/weapons/jh7_tank/jh7_tank.gltf` | `4.55 m × 0.620 m` | 1,400 L supersonic centerline drop tank with ogive nose, weld rings, sway-brace pads, top suspension lugs, and twin aft stabilizer fins |

## 2. Stage B — Xian JH-7A "Flounder" Fighter-Bomber (`tools/blender/jh7/build_jh7.py`)
- **Export Path:** `assets/aircraft/jh7/jh7.gltf`
- **Dimensions:** `L = 22.32 m` (incl. pitot), `Span = 12.70 m`, `H = 6.57 m`. Tires flush at Blender `Z = 0.0` (Godot `Y = 0.0`).
- **Airframe Forms:** Matte-black pointed radome + pitot boom, hollow lit tandem two-seat cockpit with dual ejection seats & framed canopies, hollow shoulder-mounted side supersonic intakes + dual auxiliary blow-in doors, high-mounted `-4°` anhedral swept wings with leading-edge dogtooth, tall swept vertical fin + single large ventral fin + low anhedral stabilators, twin recessed WS-9 afterburning exhaust nozzles (`Exhaust_L/R`), heavy dual-wheel tricycle gear (`Gear_Nose`, `Gear_Main_L/R`) with planar circular tire sidewall UVs.
- **Modular Hardpoint Empties (for C# attachment/detachment):**
  - `Pylon_Centerline` (ventral 1,400 L drop fuel tank)
  - `Pylon_Inner_L` / `Pylon_Inner_R` (heavy AShM: YJ-12 or PL-15)
  - `Pylon_Mid_L` / `Pylon_Mid_R` (YJ-12, PL-15, or PL-12)
  - `Pylon_Outer_L` / `Pylon_Outer_R` (PL-12 or PL-10)
  - `Pylon_Tip_L` / `Pylon_Tip_R` (wingtip SRAAM rails: PL-10)
