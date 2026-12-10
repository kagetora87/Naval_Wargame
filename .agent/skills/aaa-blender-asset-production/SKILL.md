---
name: aaa-blender-asset-production
description: Self-contained AAA 3D naval asset production playbook for Naval Wargame (Blender 5.2 Python + PBR texturing + Cycles 3D UV2 AO baking + orthographic verification + Godot 4.7.2 glTF rigging). Designed for autonomous 3D modeling agents (including Kimi 3.1).
---

# AAA 3D Asset Production Playbook (Naval Wargame)

You are building **AAA-grade 3D naval assets** (ships, weapon mounts, fire-control directors, radars, aircraft, missiles, props) for **Naval Wargame**, a modern naval RTS in **Godot 4.7.2 (.NET / C#, Forward+ Renderer)**.

- **Visual Bar:** *Anno 117* / *War Thunder* — clean, believable, crisp silhouettes at RTS height (100–600 m) and convincing mechanical/material craft up close. Never toy-like, never raw primitives.
- **Golden Rule:** Always confirm your understanding and proposed asset plan with the user **before** creating or editing files.

---

## 1. Environment & Workspace Rules

- **Active Repository:** `D:\Naval Wargame` (**NEVER** edit, build, or commit in `D:\Naval Wargame-deepseek`).
- **Blender Executable:** `D:\Blender\blender.exe` (Blender 5.2.2 LTS; embedded Python includes `numpy`, **does NOT include `PIL/Pillow`** — write PNGs via `bpy.data.images.new(...)` + `img.pixels.foreach_set(...)`).
- **Godot 4.7.2 .NET Console:** `D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`
- **C# Project File:** `D:\Naval Wargame\NavalWargame.csproj` (no space in filename).
- **Asset Output Paths:**
  - Modular weapon/sensor mounts: `D:\Naval Wargame\assets\mounts\<kind>\<kind>.gltf`
  - Modular ship radars: `D:\Naval Wargame\assets\radars\<kind>\<kind>.gltf`
  - Aircraft: `D:\Naval Wargame\assets\aircraft\<kind>\<kind>.gltf`
  - Reproducible Blender builder scripts: `D:\Naval Wargame\tools\blender\<category>\build_<name>.py`
  - Design specs: `D:\Naval Wargame\docs\specs\<name>_design_spec.md`
  - Saved references: `D:\Naval Wargame\docs\reference\<name>\refN_<view>.<ext>`

---

## 2. Coordinate System & Godot Rigging (`MountModules.cs` & `ModelRig.cs`)

Every modular mount or ship asset MUST follow these exact axis and naming rules so `ModelRig.cs` and `MountModules.cs` animate it automatically with zero extra code:

- **Origin & Axes (Blender space, exported with `export_yup=True`):**
  - Origin `(0, 0, 0)` at center of the mount's deck base (`Z = 0` sits flush on the deck).
  - `+Y` = stowed forward (becomes Godot `-Z`).
  - `+Z` = up (becomes Godot `+Y`).
  - `+X` = starboard (right when facing `+Y`).
- **Standard Rig Node Names (`MOUNT` token is auto-renamed on socket fit):**
  - `MOUNT` — root Empty at `(0, 0, 0)`.
  - `MOUNT_Base` — static deck pedestal / bolted flange / stationary housing.
  - `MOUNT_Train` — azimuth traverse node (rotates about local `+Z` in Blender / `+Y` in Godot).
  - `MOUNT_Elev` — elevation tilt node, child of `MOUNT_Train`, origin placed on the **exact physical trunnion pivot axis** (rotates about local `+X`).
  - `MOUNT_Barrels` — child of `MOUNT_Elev` for rotary CIWS cannons (spins about local `+Y` when firing).
  - `MOUNT_Rot` — continuous spinning radar node (automatically spun by `ModelRig.cs` at class RPM; keep stationary pedestal on `*_Base`!).
  - `MOUNT_Tilt` — optional elevation/upspot tilt child for radars (e.g., AN/SPS-49 upspot mode).
  - `MOUNT_Muzzle_01` .. `MOUNT_Muzzle_NN` — Empty emitters at every gun muzzle / launch tube mouth / radar boresight.
  - `MOUNT_Far` — low-poly far LOD silhouette mesh (~40–150 tris), direct child of `MOUNT`.
  - `Fine_*` — tiny fittings hidden at range and excluded from sun shadows/reflections.

---

## 3. Modeling & Geometry Guardrails (Hard-Won Lessons)

1. **No Raw Primitives:** Never leave an un-beveled cube, bare cylinder, or plain sphere standing in for a real named component. Model real forms: chamfered glacis plates, gusseted conical pedestals, stadium/oval trunnion caps, hollow launch tubes with outer reinforcing collars, recessed shutters, X-ribbed watertight doors, braided umbilical conduits (24-pt cubic Bezier curves).
2. **Smooth Curves & Crisp Hard Edges:** Set smooth shading on all polygons and apply an `EDGE_SPLIT` modifier (`split_angle = 32°–42°`) before glTF export (`export_apply=True`) so curved domes stay silky while armor chamfers stay razor-sharp.
3. **Avoid Fragile Booleans on Multi-Part Shells:** Blender's `EXACT` boolean on unmerged skirts/domes can detach collars or leave phantom cylinders. Whenever possible, build open U-slots, stepped cupolas, and faceted turrets via **direct parametric Z-contour lofting** or clean multi-block assemblies. If a boolean is used (e.g., carving a slot into a single watertight lofted hull), verify it immediately in **Ortho Side** and **Ortho Front** renders.
4. **Full-Range Sweep Checks:** Pivot `MOUNT_Elev` through its real combat elevation range (e.g., `+25°` to `+45°`) and render an **Ortho Side Elevated** view. Verify zero barrel/cradle clipping, zero floating hinges, and clean mechanical support through the trunnions.
5. **Reproducible Parameterized Scripts:** Write one clean Python builder script per asset family with `--only <asset1,asset2>` CLI filtering so single-asset polish passes rebuild in ~5 seconds.

---

## 4. PBR Texturing, Material Calibration & Cycles 3D UV2 AO Bake

Use the reusable helper library in `references/blender_pbr_ao_template.py` (or `D:\Naval Wargame\tools\blender\mounts\build_yuzhao_weapons.py`) for all materials and bakes:

1. **Unified `srgb_to_lin()` Calibration:** When mixing sRGB PNG albedo maps with solid Principled BSDF materials, **always** convert solid sRGB colors via `srgb_to_lin()` so textured and solid parts match 100% seamlessly.
2. **No "Cow-Spot" Rust & No Centerline UV Mirroring:**
   - Apply **asymmetric world-space box UVs** offset from `X = 0` (e.g., `u_off = 0.41` on `+X`, `1.73` on `-X`) so weathering never forms Rorschach butterfly patterns down the centerline.
   - Naval paint should be clean, slightly mottled haze grey (`PLAN ~0.65–0.77`, `USN ~0.46–0.52`) with faint vertical rain-grime streaks and subtle panel seams. Keep rust sparse and strictly vertical along high-threshold drips.
   - **Fiberglass / composite radomes CANNOT rust.** Give radomes a dedicated clean matte composite material (`roughness ~0.56`, `metallic 0.0`, zero rust).
3. **Readable Dark Metal:** Never make gunmetal pitch-black (`< 0.15` sRGB). Use satin machined gunmetal (`sRGB ~0.30–0.34`, `metallic 0.80`, `roughness 0.34`) so barrels, collars, and pedestals catch crisp specular highlights.
4. **Mandatory Cycles 3D UV2 Baked Ambient Occlusion (`ModelRig.cs` Standard):**
   - `ModelRig.cs` sets `m.AOOnUV2 = true; m.AOLightAffect = 0.45f;` on every material with AO enabled.
   - For every finished asset, unwrap a non-overlapping `UV2` atlas across all LOD0 meshes (excluding `MOUNT_Far`) using `smart_project(52°)` + `pack_islands(margin=0.002)`.
   - Bake a `1024×1024` (or `2048×2048` for ships/aircraft) Cycles GPU (`OPTIX`/`CUDA`/`HIP`, `32 spp`, `distance = 1.6 m`, `margin = 4`) AO map to `textures/<name>_ao.png`, apply a gentle floor lift (`0.32 + 0.68 * ao`), and wire:
     `UVMap (TEXCOORD_0)` → Albedo / Normal / ORM (Green=Roughness, Blue=Metallic)
     `UV2 (TEXCOORD_1)` → `AO_BAKE` (`<name>_ao.png`) → `SeparateColor.Red` → `glTF Material Output.Occlusion`.
   - Export glTF with `export_format='GLTF_SEPARATE'`, `export_apply=True`, `export_yup=True`, `export_extras=True`, `export_texture_dir='textures'`.

---

## 5. Mandatory Verification Workflow (Never Skip!)

### Step 1: References & Spec
1. Inspect **every** reference image carefully before writing a single line of modeling code. Identify exact variant, proportions, and secondary sub-assemblies.
2. Copy references to `docs/reference/<asset>/` and write a concise spec in `docs/specs/<asset>_design_spec.md` (dimensions, rig hierarchy, materials, LOD budget).
3. **Confirm the plan with the user** before building.

### Step 2: Build Pass 1 & Render 4 Mandatory Views
Always render **4 uncropped studio views** per asset (with `MOUNT_Far` hidden from render and generous camera margin so base flanges and muzzles/tips are never cropped):
1. `<name>_1_front34.png` — Front 3/4 perspective beauty
2. `<name>_2_rear34.png` — Rear 3/4 perspective detail
3. `<name>_3_ortho_side_elev.png` — **Orthographic Side** with `MOUNT_Elev` / `MOUNT_Tilt` pitched to verify silhouette, proportions, and sweep clearance
4. `<name>_4_ortho_front.png` (or `_ortho_top.png` for aircraft/ships) — **Orthographic Front/Top** to verify symmetry, width/height ratios, and alignment

*Why Ortho views are mandatory:* Perspective views hide proportion drift, floating gaps, wrong fin/glacis angles, and asymmetry. Ortho views expose them in 1 second.

### Step 3: Ruthless Self-Audit / Visual Critic Loop (Up to 2 Passes)
Inspect all 4 renders side-by-side against the reference images and check:
- [ ] **Silhouette & proportions** match references in Ortho Front/Side/Top
- [ ] **Zero floating parts, air gaps, phantom geometry, or clipping** (including at elevated sweep)
- [ ] **Zero raw primitives** — every hatch, handrail, cooling pipe, trunnion, and sight is modeled cleanly
- [ ] **Zero cow-spot rust, zero centerline UV mirroring, zero rust on radomes, readable satin gunmetal**
- [ ] **Cycles 3D UV2 AO baked** (`textures/<name>_ao.png` verified crisp and non-overlapping)

Fix every P0/P1 defect at its root cause and re-render Pass 2 before showing the user.

### Step 4: Godot 4.7.2 Import & Build Verification
Run headless import and C# build check in `D:\Naval Wargame`:
```powershell
& "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" --path "D:\Naval Wargame" --headless --import --quit
dotnet build "D:\Naval Wargame\NavalWargame.csproj" --nologo -v minimal
```
Verify exit code `0` for both and confirm `.import` files were generated for every `.gltf`, `.png`, and `*_ao.png`.

### Step 5: Present & Git Hygiene
- Present the 4-view preview renders, triangle counts (LOD0 + Far LOD), and a concise **Plain-English Summary** (everyday gameplay/visual terms, no code jargon).
- **Ask the user before committing/pushing.** When confirmed, stage **only** your explicit asset, `.import`, script, spec, and reference files (never `git commit -a`), pull `--rebase --autostash origin main`, and push to `origin/main`.
