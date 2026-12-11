using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;

namespace NavalWargame.Ships.PartDamage;

/// <summary>What a ship's superstructure is made of, for heat damage.</summary>
public enum PartMaterial { Steel, Aluminium, Composite }

/// <summary>
/// Phase 3, heat (spec section 3): blasts scorch the parts around them at once; fires (every <see cref="ShipFire"/> on
/// the ship) grow soot tongues up the structure, then burn the paint off (steel: mill scale, rust, tint bands; aluminium:
/// chalky oxide; composite: char), glow while burning. Steel buckles a little after a long fire; aluminium sags between
/// frames and then slumps toward the steel deck. Marks are one overlay material per ship over the parts near any heat.
/// </summary>
public partial class ShipPartDamage
{
    private sealed class HeatSrc
    {
        public ulong FireId;            // 0 = blast
        public ShipFire Fire;
        public Vector3 Pos;             // ship visual space
        public float Reach;             // m
        public float Scorch;            // blast scorch 0..1
        public float FireT;             // s of fire so far (scaled)
        public float Glow;
        public bool Buckled;
        public float Sag, Collapse;     // applied so far (aluminium)
        public float TestLeft;          // test fire without a ShipFire: burns this many seconds
    }

    /// <summary>Test runs: a fire of the given strength at a ship-space point, burning for 'seconds' (scaled time).</summary>
    public void HeatTestFire(Vector3 shipLocal, float strength, float seconds)
    {
        var s = PartDamageSettings.Shared;
        _heat.Add(new HeatSrc { FireId = 1UL + (ulong)_heat.Count, Pos = shipLocal, Reach = s.FireReach * Mathf.Sqrt(Mathf.Max(strength, 0.05f)), TestLeft = seconds });
        TrimHeat();
        MarkHeated();
    }

    private const int MaxHeat = 8;
    private readonly List<HeatSrc> _heat = new();
    private ShaderMaterial _heatMat, _heatHull;   // superstructure material; hull plates (always the hull metal)
    private readonly HashSet<MeshInstance3D> _heated = new();
    private float _heatTick, _slumpTick;
    private PartMaterial? _material;
    public int HeatSources => _heat.Count;
    public float MaxFireTime { get { float t = 0f; foreach (var h in _heat) t = Mathf.Max(t, h.FireT); return t; } }
    public int HeatedMeshes => _heated.Count;
    public float SagApplied, CollapseApplied;
    public int Buckles;

    /// <summary>The superstructure material: the settings' per-model list, else the ship's hull metal.</summary>
    public PartMaterial Material
    {
        get
        {
            if (_material is { } m) return m;
            var s = PartDamageSettings.Shared;
            string path = _ship?.ModelPath ?? "";
            foreach (var pair in s.SuperstructureByModel.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var kv = pair.Split('=', StringSplitOptions.TrimEntries);
                if (kv.Length == 2 && path.Contains("/" + kv[0] + "/") && Enum.TryParse<PartMaterial>(kv[1], true, out var pm)) { _material = pm; return pm; }
            }
            _material = _ship != null && _ship.Metal == HullMetal.Aluminium ? PartMaterial.Aluminium : PartMaterial.Steel;
            return _material.Value;
        }
    }

    /// <summary>A blast's scorch: soot close in, brown, faint yellowing out to ScorchReach x cube root of size.</summary>
    private void HeatBlast(Vector3 at, float size)
    {
        var s = PartDamageSettings.Shared;
        if (s.ScorchReach <= 0f) return;
        float reach = s.ScorchReach * Mathf.Pow(size, 1f / 3f);
        _heat.Add(new HeatSrc { Pos = at, Reach = reach, Scorch = 1f });
        TrimHeat();
        MarkHeated();
    }

    private void TrimHeat()
    {
        // too many: merge the two closest blasts (fires keep their own slot)
        while (_heat.Count > MaxHeat)
        {
            int bi = -1, bj = -1; float best = float.MaxValue;
            for (int i = 0; i < _heat.Count; i++)
                for (int j = i + 1; j < _heat.Count; j++)
                {
                    if (_heat[i].FireId != 0 || _heat[j].FireId != 0) continue;
                    float d = _heat[i].Pos.DistanceTo(_heat[j].Pos);
                    if (d < best) { best = d; bi = i; bj = j; }
                }
            if (bi < 0) { _heat.RemoveAt(0); continue; }
            var a = _heat[bi]; var b = _heat[bj];
            a.Pos = (a.Pos * a.Reach + b.Pos * b.Reach) / (a.Reach + b.Reach);
            a.Reach = Mathf.Max(a.Reach, b.Reach) + best * 0.5f;
            _heat.RemoveAt(bj);
        }
    }

    /// <summary>Puts the overlay on every part near any heat source.</summary>
    private void MarkHeated()
    {
        if (_heat.Count == 0 || _vis == null) return;
        Catalogue();
        EnsureHeatMats();
        var s = PartDamageSettings.Shared;
        void Try(MeshInstance3D mi, Aabb box, bool hull = false)
        {
            if (!IsInstanceValid(mi) || _heated.Contains(mi)) return;
            foreach (var h in _heat)
            {
                float r = h.FireId != 0 ? h.Reach * s.FireUpStretch : h.Reach;
                if (Dist(box, h.Pos) < r) { mi.MaterialOverlay = hull ? _heatHull : _heatMat; _heated.Add(mi); return; }
            }
        }
        foreach (var m in _meshes) Try(m.Mi, m.Box);
        foreach (var m in _plates) Try(m.Mi, m.Box, true);
        // a node that moved since (a toppled antenna) keeps its old box: close enough for "in reach"
        foreach (var (mi, box) in _nodeMeshes) Try(mi, box);
    }

    /// <summary>The overlay materials and the antenna/mount meshes, made once (the prewarm does it before any hit:
    /// at the hit it cost about 16 ms of the blast frame, hx6).</summary>
    private void EnsureHeatMats()
    {
        if (_heatMat != null) return;

            ShaderMaterial Make(PartMaterial m)
            {
                var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://ships/damage/heat_overlay.gdshader") };
                mat.SetShaderParameter("noise_tex", Weapons.Fx.Fx.Noise);
                mat.SetShaderParameter("material", (int)m);
                mat.SetShaderParameter("up_stretch", PartDamageSettings.Shared.FireUpStretch);
                return mat;
            }
            _heatMat = Make(Material);
            // a composite deckhouse sits on a steel hull (Zumwalt): the hull's plates get the hull metal's marks
            var hullMat = _ship?.Metal == HullMetal.Aluminium ? PartMaterial.Aluminium : PartMaterial.Steel;
            _heatHull = hullMat == Material ? _heatMat : Make(hullMat);
                _nodeMeshes = new List<(MeshInstance3D, Aabb)>();
        foreach (var np in _nodes)
            if (IsInstanceValid(np.Node))
                foreach (Node c in np.Node.FindChildren("*", "MeshInstance3D", true, false))
                    if (c is MeshInstance3D mi && !mi.Name.ToString().EndsWith("_Far")) _nodeMeshes.Add((mi, ShipXf(mi) * mi.GetAabb()));
    }
    private List<(MeshInstance3D, Aabb)> _nodeMeshes;


    /// <summary>Every frame: follow the fires on this ship, grow their marks, push the uniforms; aluminium slumps.</summary>
    private void HeatProcess(float dt)
    {
        var s = PartDamageSettings.Shared;
        _heatTick += dt;
        bool scan = _heatTick >= 0.25f;
        if (scan)
        {
            float step = _heatTick * s.HeatTimeScale;
            _heatTick = 0f;
            // new fires on this ship
            bool added = false;
            foreach (var f in ShipFire.Active)
            {
                if (!IsInstanceValid(f) || f.Ship != _ship || !f.IsInsideTree()) continue;
                ulong id = f.GetInstanceId();
                bool known = false;
                foreach (var h in _heat) if (h.FireId == id) { known = true; break; }
                if (known) continue;
                _heat.Add(new HeatSrc { FireId = id, Fire = f, Pos = _vis.ToLocal(f.GlobalPosition), Reach = s.FireReach * Mathf.Sqrt(Mathf.Max(f.Strength, 0.05f)) });
                added = true;
            }
            if (added) TrimHeat();
            foreach (var h in _heat)
            {
                if (h.FireId == 0) continue;
                bool real = h.Fire != null && IsInstanceValid(h.Fire) && h.Fire.Burning;
                bool burning = real || h.TestLeft > 0f;
                if (burning)
                {
                    float level = real ? Mathf.Clamp(h.Fire.Level, 0f, 1f) : 1f;
                    if (!real) h.TestLeft -= step;
                    h.FireT += step * Mathf.Max(level, 0.2f);
                    h.Glow = level * Mathf.Clamp((h.FireT - s.BurnOffTime * 0.5f) / Mathf.Max(s.BurnOffTime, 1f), 0f, 1f);
                }
                else h.Glow = Mathf.Max(0f, h.Glow - step / Mathf.Max(s.GlowFade, 0.1f));
            }
            if (added || _heat.Exists(h => h.FireId != 0 && h.FireT < s.FireGrowTime)) MarkHeated();
            HeatSteps(s);
        }
        if (_heatMat == null || _heat.Count == 0) return;
        var w2s = new Projection(_vis.GlobalTransform.AffineInverse());
        var pos = new Vector4[MaxHeat];
        var heat = new Vector4[MaxHeat];
        for (int i = 0; i < _heat.Count && i < MaxHeat; i++)
        {
            var h = _heat[i];
            float grow = h.FireId != 0 ? Mathf.Clamp(0.25f + 0.75f * h.FireT / Mathf.Max(s.FireGrowTime, 1f), 0f, 1f) : 0f;
            float burn = h.FireId != 0 ? Mathf.Clamp((h.FireT - s.BurnOffTime) / Mathf.Max(s.BurnOffTime, 1f), 0f, 1f) : 0f;
            pos[i] = new Vector4(h.Pos.X, h.Pos.Y, h.Pos.Z, h.Reach);
            heat[i] = new Vector4(h.Scorch, grow, burn, h.Glow);
        }
        foreach (var mat in _heatHull == _heatMat ? new[] { _heatMat } : new[] { _heatMat, _heatHull })
        {
            mat.SetShaderParameter("world_to_ship", w2s);
            mat.SetShaderParameter("count", Mathf.Min(_heat.Count, MaxHeat));
            mat.SetShaderParameter("src_pos", pos);
            mat.SetShaderParameter("src_heat", heat);
        }
    }

    /// <summary>Slow geometric heat damage: steel buckles once after a long fire, aluminium sags then slumps.</summary>
    private void HeatSteps(PartDamageSettings s)
    {
        var mat = Material;
        foreach (var h in _heat)
        {
            if (h.FireId == 0) continue;
            float reach = h.Reach * Mathf.Clamp(0.25f + 0.75f * h.FireT / Mathf.Max(s.FireGrowTime, 1f), 0f, 1f);
            if (mat == PartMaterial.Steel && !h.Buckled && h.FireT >= s.BuckleTime && s.BuckleDepth > 0f)
            {
                h.Buckled = true;
                var parts = new List<MeshPart>();
                foreach (var m in _meshes)
                    if (m.Kind == Kind.Structure && !m.Busy && IsInstanceValid(m.Mi) && Dist(m.Box, h.Pos) < reach) { m.Busy = true; parts.Add(m); }
                foreach (var m in _plates)
                    if (!m.Busy && IsInstanceValid(m.Mi) && Dist(m.Box, h.Pos) < reach) { m.Busy = true; parts.Add(m); }
                // heat buckling is all pillows between frames, shallow (spec 0.02-0.08 m)
                if (parts.Count > 0) { _jobs.Add(DentJob(parts, h.Pos + Vector3.Up * 1.5f, reach, s.BuckleDepth, s.DentFrame, 0.85f)); Buckles++; }
            }
            if (mat != PartMaterial.Aluminium) continue;
            float sag = s.SagMax * Mathf.SmoothStep(s.SagStart, Mathf.Max(s.SagFull, s.SagStart + 1f), h.FireT);
            float col = s.CollapseMax * Mathf.SmoothStep(s.CollapseStart, Mathf.Max(s.CollapseFull, s.CollapseStart + 1f), h.FireT);
            float dSag = sag - h.Sag, dCol = col - h.Collapse;
            // a few centimetres at a time, a step every half second at most
            if (dSag < 0.03f && dCol < 0.02f) continue;
            _slumpTick += 0.25f;
            if (_slumpTick < 0.5f) continue;
            _slumpTick = 0f;
            var near = new List<MeshPart>();
            foreach (var m in _meshes)
                if (m.Kind is Kind.Structure or Kind.Mast && !m.Busy && IsInstanceValid(m.Mi) && Dist(m.Box, h.Pos) < reach * s.FireUpStretch) { m.Busy = true; near.Add(m); }
            if (near.Count == 0) continue;
            h.Sag = sag; h.Collapse = col;
            SagApplied = Mathf.Max(SagApplied, sag); CollapseApplied = Mathf.Max(CollapseApplied, col);
            _jobs.Add(SlumpJob(near, h.Pos, reach, s.FireUpStretch, dSag, dCol, s.DentFrame));
        }
    }

    /// <summary>Aluminium: the structure near a fire sags between frames (top first) and slumps toward its deck.</summary>
    private IEnumerator<bool> SlumpJob(List<MeshPart> parts, Vector3 fire, float reach, float up, float dSag, float dCol, float frame)
    {
        foreach (var m in parts)
        {
            if (!IsInstanceValid(m.Mi) || m.Mi.Skin != null) { m.Busy = false; continue; }
            MeshSplit.Raw raw = m.Split == null ? MeshSplit.Raw.Read(m.Mi) : null;
            var mi = m.Mi; var toShip = m.ToShip; var have = m.Split; var kind = m.Kind;
            if (raw != null) yield return false;
            var task = System.Threading.Tasks.Task.Run(() =>
            {
                var sp = have ?? new MeshSplit(mi, kind, toShip, raw);
                var all = new HashSet<int>();
                for (int i = 0; i < sp.IslandCount; i++) all.Add(i);
                int n = sp.Deform(all, (i, p) =>
                {
                    Vector3 d = p - fire;
                    float upY = d.Y > 0f ? d.Y / up : d.Y * 1.6f;
                    float e = new Vector3(d.X, upY, d.Z).Length() / Mathf.Max(reach, 0.1f);
                    if (e >= 1f) return null;
                    float w = (1f - e) * (1f - e);
                    var box = sp.IslandBox[i];
                    float hgt = Mathf.Max(box.Size.Y, 0.3f);
                    float hf = Mathf.Clamp((p.Y - box.Position.Y) / hgt, 0f, 1f);
                    if (hf <= 0.001f) return null;   // the steel deck it stands on stays
                    float pillow = Mathf.Abs(Mathf.Sin(p.X * Mathf.Pi / frame) * Mathf.Sin(p.Z * Mathf.Pi / frame));
                    float drop = dSag * w * (0.5f + 0.5f * hf) * (0.6f + 0.4f * pillow) + dCol * w * (p.Y - box.Position.Y);
                    return (p + Vector3.Down * drop, Basis.Identity);
                });
                return (sp, n, n > 0 ? sp.PrepareCommit() : null);
            });
            while (!task.IsCompleted) yield return true;
            m.Busy = false;
            if (task.IsFaulted) { GD.PrintErr($"PartDamage: slump failed: {task.Exception}"); continue; }
            var (split, moved, built) = task.Result;
            m.Split ??= split;
            if (built == null || !IsInstanceValid(m.Mi)) continue;
            var mesh = built.Make();
            yield return false;
            if (!IsInstanceValid(m.Mi)) continue;
            m.Split.ApplyMesh(mesh);
            yield return false;
        }
    }
}
