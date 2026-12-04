using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>
/// Fires light missiles from a ship's vertical hatch module (spec: docs/specs/light_missile_design_spec.md section 2).
/// Works on any model that follows the naming convention: launch points `X_Cell_NN` (empties at the cell mouths,
/// firing along their +Y), the visible missile tops `X_Round_NN` (hidden for good once fired) and hatch doors
/// `X_Door_*` driven by <see cref="ModelRig.SetDeploy"/>. A model that still has all its rounds inside one
/// `X_Box` mesh gets them split out at start-up (<see cref="SplitRounds"/>).
///   order      doors open; ignition follows OrderToIgnition later
///   T+0        flash and a tight flame jet up out of the cell around the nose, seal fragments, sparks
///   T+0.15     tail clears the cell: the flame washes the module top, a low smoke sheet spreads and rolls up
///   T+0.2..8   a 3.5-4 m pale grey cloud drifts off with the wind; a wisp rises from the empty cell
///   after      the cell stays empty and dark with a soot ring; the doors close DoorsCloseAfter the last shot.
/// Tuning numbers live in <see cref="LightMissileSettings"/> (inspector). Results come back through
/// <see cref="Launched"/>, <see cref="Hit"/> and <see cref="Missed"/>.
/// </summary>
public partial class LightMissileLauncher : Node
{
    public Ship Ship;
    public Node World;
    public string Module = "SSMM";
    public LightMissileSettings Settings;

    /// <summary>missile, target</summary>
    public event Action<LightMissile, Ship> Launched;
    /// <summary>missile, target, point</summary>
    public event Action<LightMissile, Ship, Vector3> Hit;
    public event Action<LightMissile, Ship, Vector3> Missed;

    public sealed class Cell
    {
        public int Index;
        public Node3D Mouth, Round;
        public bool Fired;
    }

    public readonly List<Cell> Cells = new();
    private readonly RandomNumberGenerator _rng = new();
    private double _doorsCloseAt = -1, _clock;      // game seconds (follows time scale and fixed-fps capture runs)
    private int _pending;
    private Decal _fan;

    public int Remaining
    {
        get { int n = 0; foreach (var c in Cells) if (!c.Fired) n++; return n; }
    }

    public override void _Ready()
    {
        Settings ??= LightMissileSettings.Load();
        _rng.Randomize();
        Node model = Ship.Rig.Model;
        for (int k = 1; k <= 99; k++)
        {
            if (model.FindChild($"{Module}_Cell_{k:00}", true, false) is not Node3D mouth) break;
            Cells.Add(new Cell { Index = k, Mouth = mouth, Round = model.FindChild($"{Module}_Round_{k:00}", true, false) as Node3D });
        }
        if (Cells.Count > 0 && Cells[0].Round == null) SplitRounds(model);
        GD.Print($"LightMissileLauncher: {Cells.Count} cells on {Ship.Name}, rounds {(Cells.Count > 0 && Cells[0].Round != null ? "ok" : "MISSING")}");
    }

    /// <summary>
    /// Older models carry all the missile tops inside the one `X_Box` mesh. Cut each cell's round (the triangles
    /// within a body radius of the cell axis, below the mouth) out into its own `X_Round_NN` mesh so it can be
    /// removed when fired. Materials, UVs and the AO channel are kept (same vertex arrays, split index lists).
    /// </summary>
    private void SplitRounds(Node model)
    {
        if (model.FindChild($"{Module}_Box", true, false) is not MeshInstance3D box || box.Mesh is not ArrayMesh src) return;
        const float Radius = 0.1f, Depth = 0.34f;
        var centres = new List<Vector3>();
        foreach (var c in Cells) centres.Add(box.GlobalTransform.AffineInverse() * c.Mouth.GlobalPosition);
        var rest = new ArrayMesh();
        var parts = new ArrayMesh[Cells.Count];
        for (int s = 0; s < src.GetSurfaceCount(); s++)
        {
            var arrays = src.SurfaceGetArrays(s);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var keep = new List<int>();
            var cut = new List<int>[Cells.Count];
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                int owner = -1;
                for (int ci = 0; ci < centres.Count && owner < 0; ci++)
                {
                    bool all = true;
                    for (int k = 0; k < 3 && all; k++)
                    {
                        Vector3 d = verts[idx[t + k]] - centres[ci];
                        all = d.X * d.X + d.Z * d.Z < Radius * Radius && d.Y < 0f && d.Y > -Depth;
                    }
                    if (all) owner = ci;
                }
                var list = owner < 0 ? keep : cut[owner] ??= new List<int>();
                list.Add(idx[t]); list.Add(idx[t + 1]); list.Add(idx[t + 2]);
            }
            var mat = src.SurfaceGetMaterial(s);
            void Add(ArrayMesh m, List<int> ids)
            {
                if (ids == null || ids.Count == 0) return;
                var a = arrays.Duplicate();
                a[(int)Mesh.ArrayType.Index] = ids.ToArray();
                m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
                m.SurfaceSetMaterial(m.GetSurfaceCount() - 1, mat);
            }
            Add(rest, keep);
            for (int ci = 0; ci < Cells.Count; ci++) Add(parts[ci] ??= new ArrayMesh(), cut[ci]);
        }
        int made = 0;
        for (int ci = 0; ci < Cells.Count; ci++)
        {
            if (parts[ci].GetSurfaceCount() == 0) continue;
            var r = new MeshInstance3D
            {
                Name = $"{Module}_Round_{Cells[ci].Index:00}", Mesh = parts[ci], CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeEnd = box.VisibilityRangeEnd, VisibilityRangeEndMargin = box.VisibilityRangeEndMargin, VisibilityRangeFadeMode = box.VisibilityRangeFadeMode,
            };
            box.AddChild(r);
            Cells[ci].Round = r;
            made++;
        }
        if (made > 0) box.Mesh = rest;
        GD.Print($"LightMissileLauncher: split {made} rounds out of {box.Name}");
    }

    public Cell NextCell()
    {
        foreach (var c in Cells)
            if (!c.Fired) return c;
        return null;
    }

    public bool InRange(Ship target)
    {
        float d = (target.GlobalPosition - Ship.GlobalPosition).Length();
        return d >= Settings.MinRange && d <= Settings.MaxRange;
    }

    /// <summary>One fire order: a salvo of <see cref="LightMissileSettings.SalvoSize"/> at the target. Returns the
    /// missiles launched (empty when out of range or out of rounds).</summary>
    public async Task<List<LightMissile>> Engage(Ship target)
    {
        var fired = new List<LightMissile>();
        if (!Ships.Hulls.DamageSystem.IsUp(Ship, Module)) { GD.Print($"LightMissileLauncher: {Module} is knocked out"); return fired; }
        if (target == null || !InRange(target))
        {
            GD.Print($"LightMissileLauncher: target out of range ({(target == null ? 0 : (target.GlobalPosition - Ship.GlobalPosition).Length()):0} m)");
            return fired;
        }
        var tasks = new List<Task<LightMissile>>();
        for (int i = 0; i < Settings.SalvoSize; i++)
        {
            var c = NextCell();
            if (c == null) break;
            tasks.Add(Fire(c, target, i * Settings.SalvoInterval));
        }
        foreach (var t in tasks)
            if (await t is LightMissile m) fired.Add(m);
        return fired;
    }

    /// <summary>Opens the doors, waits for ignition time (plus a salvo delay) and launches from this cell.</summary>
    public async Task<LightMissile> Fire(Cell c, Ship target, float delay = 0f)
    {
        if (c == null || c.Fired) return null;
        c.Fired = true;
        _pending++;
        _doorsCloseAt = -1;
        Ship.Rig.SetDeploy(1f);
        await Wait(Settings.OrderToIgnition + delay);
        _pending--;
        if (!IsInstanceValid(c.Mouth)) return null;
        var m = Launch(c, target);
        _doorsCloseAt = _clock + Settings.DoorsCloseAfter;
        return m;
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        if (_doorsCloseAt > 0 && _pending == 0 && _clock > _doorsCloseAt)
        {
            _doorsCloseAt = -1;
            Ship.Rig.SetDeploy(0f);
        }
    }

    private async Task Wait(float s) => await ToSignal(GetTree().CreateTimer(Mathf.Max(s, 0.01f), false), SceneTreeTimer.SignalName.Timeout);

    private LightMissile Launch(Cell c, Ship target)
    {
        Vector3 up = c.Mouth.GlobalBasis.Y.Normalized();
        Vector3 mouth = c.Mouth.GlobalPosition;
        Vector3 shipVel = Ship.Forward * Ship.Speed;
        if (c.Round != null) c.Round.Visible = false;

        // the missile: nose where the visible round's dome was (0.1 m below the mouth), tail 1.78 m further down
        var m = LightMissile.Create(new Transform3D(Basis.LookingAt(up, Vector3.Forward), mouth - up * (0.1f + LightMissile.Length)));
        m.S = Settings;
        m.TubeLength = LightMissile.Length + 0.1f;
        m.TubeFrame = c.Mouth;
        m.Target = target;
        m.CarrierVelocity = shipVel;
        m.AimAlong = _rng.RandfRange(-0.5f, 0.5f);
        m.WillHit = _rng.Randf() < Settings.HitChance;
        if (!m.WillHit && target != null)
        {
            // miss: into the sea beside the target, clear of its outline as seen along the line of fire
            Vector3 los = ((target.GlobalPosition - mouth) with { Y = 0 }).Normalized();
            Vector3 side = los.Cross(Vector3.Up) * (_rng.Randf() < 0.5f ? -1f : 1f);
            float half = Mathf.Abs(target.Forward.Dot(side)) * target.Length * 0.5f + Mathf.Abs(target.Forward.Dot(los)) * target.Beam * 0.5f;
            m.MissOffset = side * (half + Settings.MissDistance) + los * _rng.RandfRange(-0.5f, 0.5f) * Settings.MissDistance;
        }
        float size = Settings.ExplosionSize;
        var warhead = Settings.Warhead;
        m.Impact = (ms, at, d, hit) =>
        {
            Explosion.At(World, at, d, hit ? target : null, hit ? Damage.HoleSpec.LightMissile() : null, size, warhead);
            if (hit) Hit?.Invoke(ms, target, at);
            else Missed?.Invoke(ms, target, at);
        };
        World.AddChild(m);
        Launched?.Invoke(m, target);

        Basis along = Explosion.BasisFromY(up);
        Vector3 wind = F.WindVelocity();
        Sfx.Play(World, Sfx.LightLaunch, mouth);

        // ---- T+0: flash in the cell and a tight jet of flame straight up around the nose (0.4 m wide, 1.5 m tall)
        F.Light(World, mouth + up * 0.6f, new Color(1f, 0.75f, 0.42f), 12f, 10f, 0.25f, 0.6f);
        F.Burst(World, new F.Spec
        {
            Amount = 2, LifeMin = 0.08f, LifeMax = 0.12f, EmitBox = Vector3.Zero, SpeedMin = 0, SpeedMax = 0, Tau = 100f,
            SizeStart = 1.4f, SizeEnd = 2.2f, Draw = F.Draw.Glow, Intensity = 5f, CoolTime = 0.12f, HotColor = new Color(1f, 0.95f, 0.8f),
            ColdColor = new Color(1f, 0.65f, 0.3f), VisibleRadius = 20f, EmitTime = 0f, FixedFps = 60, Velocity = shipVel, Inherit = 1f,
        }, mouth + up * 0.1f, default, "CellFlash");
        F.Burst(World, new F.Spec
        {
            Amount = 10, LifeMin = 0.18f, LifeMax = 0.32f, EmitBox = new Vector3(0.12f, 0, 0), Direction = Vector3.Up, Spread = 9f,
            SpeedMin = 5f, SpeedMax = 10f, Tau = 0.25f, Velocity = shipVel, Inherit = 1f, SizeStart = 0.35f, SizeEnd = 0.75f, GrowthPow = 1.5f,
            FadeIn = 0.01f, FadeOut = 0.35f, Draw = F.Draw.Fireball, Heat = 10f, HeatBias = 0.12f, VisibleRadius = 12f, EmitTime = 0.14f, FixedFps = 60,
        }, mouth - up * 0.1f, along, "CellJet");
        // seal fragments: 8 pale shards thrown up and out, tumbling, falling back within ~1.5 s
        F.Burst(World, new F.Spec
        {
            Amount = 8, LifeMin = 1.1f, LifeMax = 1.6f, EmitBox = new Vector3(0.15f, 0, 0), Direction = Vector3.Up, Spread = 38f,
            SpeedMin = 5f, SpeedMax = 12f, Tau = 4f, Gravity = new Vector3(0, -9.8f, 0), Velocity = shipVel, Inherit = 1f,
            SizeStart = 0.11f, SizeEnd = 0.11f, SizeRand = 0.5f, FadeIn = 0.01f, FadeOut = 0.08f, Spin = 6f,
            ColorStart = new Color(0.72f, 0.72f, 0.7f), ColorEnd = new Color(0.6f, 0.6f, 0.58f), Roundness = 0.15f, Density = 3f, Translucency = 0f,
            MinAngle = 0.0006f, VisibleRadius = 20f, EmitTime = 0.02f, FloorY = mouth.Y - 0.4f,
        }, mouth, along, "SealShards");
        F.Burst(World, new F.Spec
        {
            Amount = 26, LifeMin = 0.25f, LifeMax = 0.6f, EmitBox = new Vector3(0.12f, 0, 0), Direction = Vector3.Up, Spread = 30f,
            SpeedMin = 8f, SpeedMax = 22f, Tau = 1f, Gravity = new Vector3(0, -9.8f, 0), Velocity = shipVel, Inherit = 1f, SizeStart = 0.035f, SizeEnd = 0.025f,
            AlignVelocity = true, Stretch = 0.012f, Draw = F.Draw.Spark, Intensity = 8f, CoolTime = 0.5f, MinAngle = 0.0008f,
            VisibleRadius = 20f, EmitTime = 0.1f, FixedFps = 60,
        }, mouth, along, "CellSparks");
        // dirty first puff standing on the cell (the column that joins the trail), 1.2 m wide
        F.Burst(World, new F.Spec
        {
            Amount = 16, LifeMin = 2.5f, LifeMax = 4f, EmitBox = new Vector3(0.2f, 0, 0), Direction = Vector3.Up, Spread = 14f,
            SpeedMin = 3f, SpeedMax = 9f, Tau = 0.5f, Wind = wind, Velocity = shipVel, Inherit = 0.6f, RiseStart = 1.2f, RiseEnd = 0.4f, Swirl = 0.5f,
            SizeStart = 0.5f, SizeEnd = 1.9f, SizeRand = 0.3f, GrowthPow = 2f, FadeIn = 0.03f, FadeOut = 0.55f, Opacity = 0.85f,
            ColorStart = new Color(0.55f, 0.52f, 0.48f), ColorEnd = new Color(0.72f, 0.71f, 0.68f),
            Emission = 2.5f, EmissionDecay = 0.15f, EmissionCore = 0.8f, EmissionColor = new Color(1f, 0.5f, 0.15f), Translucency = 0.4f,
            VisibleRadius = 25f, EmitTime = 0.35f, SoftDistance = 0.4f, FixedFps = 60,
        }, mouth + up * 0.2f, along, "CellColumn");

        // ---- T+0.15: the nozzle clears the cell and washes the module top: a flat ring-shaped sheet, 3 m across,
        // that rolls up into a low pale cloud 3.5-4 m across (lit orange from below at first)
        var wash = F.Burst(World, new F.Spec
        {
            Amount = 80, LifeMin = 3.5f, LifeMax = 7f, EmitBox = new Vector3(0.25f, 0, 0), Direction = Vector3.Up, Spread = 86f,
            SpeedMin = 4f, SpeedMax = 9f, Tau = 0.3f, Wind = wind * 0.9f, Velocity = shipVel, Inherit = 0.55f, RiseStart = 0.15f, RiseEnd = 0.7f, Swirl = 0.6f,
            SizeStart = 0.6f, SizeEnd = 2.6f, SizeRand = 0.35f, GrowthPow = 2.6f, FadeIn = 0.04f, FadeOut = 0.6f, Opacity = 0.65f,
            ColorStart = new Color(0.72f, 0.7f, 0.66f), ColorEnd = new Color(0.78f, 0.77f, 0.75f),
            Emission = 2f, EmissionDecay = 0.2f, EmissionCore = 0.8f, EmissionColor = new Color(1f, 0.5f, 0.15f), Translucency = 0.5f,
            VisibleRadius = 30f, EmitTime = 0.3f, SoftDistance = 0.35f, FloorY = mouth.Y - 0.3f, FixedFps = 60,
        }, mouth + up * 0.15f, along, "DeckWash");
        wash.Emitting = false;
        var t1 = GetTree().CreateTimer(0.14, false);
        t1.Timeout += () =>
        {
            if (!IsInstanceValid(wash) || !IsInstanceValid(c.Mouth)) return;
            wash.GlobalPosition = c.Mouth.GlobalPosition + up * 0.15f;
            wash.Restart();
            wash.Emitting = true;
            F.Light(World, c.Mouth.GlobalPosition + up * 1.2f, new Color(1f, 0.7f, 0.38f), 10f, 7f, 0.2f, 0.5f);
        };

        // ---- wisp from the empty cell until ~T+3, riding with the ship; its puffs are left to the wind
        var wisp = new LingeringSmoke
        {
            Follow = c.Mouth, Local = new[] { new Vector3(0f, 0.1f, 0f) }, Delay = 0.5f, Leak = 2.5f, Free = 6f,
            Spec = new F.Spec
            {
                Amount = 26, LifeMin = 2.5f, LifeMax = 4.5f, EmitBox = new Vector3(0.12f, 0, 0), Direction = Vector3.Up, Spread = 20f,
                SpeedMin = 0.6f, SpeedMax = 1.5f, Inherit = 0.5f, Tau = 0.9f, Wind = F.WindVelocity(0.5f), RiseStart = 0.8f, RiseEnd = 0.4f, Swirl = 0.4f,
                SizeStart = 0.3f, SizeEnd = 1.5f, SizeRand = 0.3f, GrowthPow = 1.8f, FadeIn = 0.3f, FadeOut = 0.6f, Opacity = 0.4f,
                ColorStart = new Color(0.62f, 0.61f, 0.59f), ColorEnd = new Color(0.72f, 0.72f, 0.7f), Translucency = 0.5f,
                VisibleRadius = 25f, SoftDistance = 0.3f, FixedFps = 30,
            },
        };
        World.AddChild(wisp);

        // ---- soot: a ring round the fired cell and a faint fan over the module that builds up shot by shot
        var ring = new Decal
        {
            // pale motor residue, not black soot: the cell walls and dividers are black, so dark soot does not show
            TextureAlbedo = GD.Load<Texture2D>("res://assets/effects/residue_ring.png"), Size = new Vector3(0.8f, 0.3f, 0.8f),
            Modulate = new Color(1, 1, 1, 0.9f), UpperFade = 0.01f, LowerFade = 0.01f,
        };
        c.Mouth.AddChild(ring);
        // from the cell floor up to the divider tops (5-30 cm under the mouth), ending just below the closed doors
        ring.GlobalTransform = new Transform3D(along, mouth - up * 0.2f);
        if (_fan == null)
        {
            _fan = new Decal
            {
                TextureAlbedo = GD.Load<Texture2D>("res://assets/effects/soot_fan.png"), Size = new Vector3(4.6f, 0.7f, 4.2f),
                Modulate = new Color(1, 1, 1, 0f), UpperFade = 0.3f, LowerFade = 0.3f,
            };
            c.Mouth.GetParent().AddChild(_fan);
            // centred on the module, fan end pointing aft (downwind of a ship under way)
            Vector3 centre = Vector3.Zero;
            foreach (var cc in Cells) centre += cc.Mouth.GlobalPosition;
            centre /= Cells.Count;
            Vector3 aft = -Ship.Forward;
            _fan.GlobalTransform = new Transform3D(new Basis(aft.Cross(Vector3.Up) * -1f, Vector3.Up, aft), centre + aft * 0.4f - up * 0.45f);
        }
        _fan.Modulate = new Color(1, 1, 1, Mathf.Min(_fan.Modulate.A + 0.07f, 0.5f));
        return m;
    }
}
