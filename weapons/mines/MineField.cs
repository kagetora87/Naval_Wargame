using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Damage;
using NavalWargame.Weapons.Torpedo;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Weapons.Mines;

/// <summary>One individual naval mine inside a <see cref="MineField"/>.</summary>
public sealed class MineInstance
{
    public int Id;
    public Vector3 Position;
    public MineKind Kind;
    public int RemainingShipCount;
    public bool Detonated;
    public bool Neutralized;
    public bool Active => !Detonated && !Neutralized;
    internal Node3D Visual;
    internal readonly HashSet<Ship> InsideShips = new();
}

/// <summary>A swept Q-route corridor cleared by an MCM vessel through a <see cref="MineField"/>.</summary>
public readonly record struct ClearedCorridor(
    Vector3 Start,
    Vector3 End,
    float HalfWidthM,
    string ClearedBy);

/// <summary>
/// Chokepoint naval minefield supporting smart <see cref="MineKind.Influence"/> mines (keel breach via
/// <see cref="Blasts.Report"/>) and deep <see cref="MineKind.Captor"/> mines (releasing a homing
/// <see cref="Torpedo.Torpedo"/>). Tracks ship-count delays, minimum displacement thresholds (ignoring
/// small trawlers), and cleared Q-route MCM corridors.
/// </summary>
public partial class MineField : Node3D
{
    public static readonly List<MineField> All = new();

    public string FieldName = "Minefield";
    /// <summary>Owning side that laid this field (0 = Blue, 1 = Red, -1 = indiscriminate).</summary>
    public int FieldSide = 1;
    public MineSettings Settings;
    public Rect2 Bounds;
    public Node World;

    public readonly List<MineInstance> Mines = new();
    public readonly List<ClearedCorridor> ClearedCorridors = new();

    private const string MooredMineModel = "res://assets/props/maritime/mine_moored_horned.gltf";
    private const string BottomMineModel = "res://assets/props/maritime/mine_influence_bottom.gltf";
    private const string McmBuoyModel = "res://assets/props/maritime/buoy_mcm_yellow.gltf";
    private const float McmBuoySpacingM = 200f;

    private readonly Dictionary<string, Vector3> _lastBuoyWorldBySweeper = new();
    private Node3D _visualRoot;

    public int ActiveCount
    {
        get
        {
            int n = 0;
            foreach (var m in Mines) if (m.Active) n++;
            return n;
        }
    }
    public int NeutralizedCount
    {
        get
        {
            int n = 0;
            foreach (var m in Mines) if (m.Neutralized) n++;
            return n;
        }
    }
    public int DetonatedCount
    {
        get
        {
            int n = 0;
            foreach (var m in Mines) if (m.Detonated) n++;
            return n;
        }
    }

    public event Action<MineField, MineInstance, Ship> MineDetonated;
    public event Action<MineField, MineInstance, Ship, Torpedo.Torpedo> CaptorReleased;
    public event Action<MineField, int, string> CorridorSwept;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        SyncAllMineVisuals();
    }

    public override void _ExitTree()
    {
        All.Remove(this);
    }

    /// <summary>Estimates vessel displacement (t) from hull dimensions so mines ignore small boats/trawlers.</summary>
    public static float EstimateDisplacementTons(Ship ship)
    {
        if (ship == null) return 0f;
        if (ship.Length < 45f) return Mathf.Max(ship.Length * ship.Beam * 0.45f, 40f);
        if (ship is Submarine) return 7800f;
        if (ship.GetNodeOrNull<Ships.Logistics.ClfShip>("ClfShip") != null) return 15000f;
        if (ship.Length >= 145f) return 9200f;  // DDG-51 class
        if (ship.Length >= 110f) return 3100f;  // LCS-2 class
        return ship.Length * ship.Beam * 1.4f;
    }

    /// <summary>Populates a deterministic seeded barrier/chokepoint minefield inside <paramref name="bounds"/>.</summary>
    public static MineField Spawn(
        Node parent,
        string name,
        int side,
        Rect2 bounds,
        int mineCount,
        MineSettings settings = null,
        ulong seed = 77)
    {
        var field = new MineField
        {
            Name = string.IsNullOrEmpty(name) ? "MineField" : name,
            FieldName = string.IsNullOrEmpty(name) ? "MineField" : name,
            FieldSide = side,
            Bounds = bounds,
            Settings = settings ?? MineSettings.LoadInfluence(),
            World = parent,
        };
        parent.AddChild(field);

        var rng = new RandomNumberGenerator { Seed = seed };
        for (int i = 0; i < mineCount; i++)
        {
            float x = rng.RandfRange(bounds.Position.X, bounds.End.X);
            float z = rng.RandfRange(bounds.Position.Y, bounds.End.Y);
            field.AddMine(new Vector3(x, 0f, z));
        }
        return field;
    }

    public MineInstance AddMine(Vector3 worldPos, int? shipCountOverride = null)
    {
        var s = Settings ?? MineSettings.LoadInfluence();
        var m = new MineInstance
        {
            Id = Mines.Count + 1,
            Position = worldPos with { Y = 0f },
            Kind = s.Kind,
            RemainingShipCount = shipCountOverride ?? s.ShipCountSetting,
        };
        Mines.Add(m);
        if (IsInsideTree())
            EnsureMineVisual(m);
        return m;
    }

    /// <summary>
    /// Pure-C# actuation check for one mine against one vessel transit.
    /// Returns <c>true</c> if the mine actuates (detonates / launches torpedo) on this pass;
    /// decrements <see cref="MineInstance.RemainingShipCount"/> when a qualifying ship passes while delayed.
    /// </summary>
    public static bool EvaluateShipPass(
        MineInstance mine,
        float shipDisplacementTons,
        float horizontalDistM,
        MineSettings settings,
        int shipSide = 0,
        int fieldSide = 1)
    {
        if (mine == null || !mine.Active || settings == null) return false;
        if (fieldSide >= 0 && shipSide == fieldSide) return false;
        if (shipDisplacementTons < settings.MinShipDisplacementTons) return false;

        float radius = mine.Kind == MineKind.Captor ? settings.AcousticTriggerRangeM : settings.InfluenceRadiusM;
        if (horizontalDistM > radius) return false;

        if (mine.RemainingShipCount > 0)
        {
            mine.RemainingShipCount--;
            return false;
        }
        mine.Detonated = true;
        return true;
    }

    /// <summary>Neutralizes active mines within <paramref name="halfWidthM"/> of the sweep segment and records a cleared Q-route corridor.</summary>
    public int NeutralizeInSwath(Vector3 segStart, Vector3 segEnd, float halfWidthM, string sweeperName, RandomNumberGenerator rng = null)
    {
        var s = Settings ?? MineSettings.LoadInfluence();
        Vector2 a = new(segStart.X, segStart.Z);
        Vector2 b = new(segEnd.X, segEnd.Z);
        float hwSq = halfWidthM * halfWidthM;
        int cleared = 0;

        foreach (var m in Mines)
        {
            if (!m.Active) continue;
            Vector2 p = new(m.Position.X, m.Position.Z);
            if (PointToSegmentDistSq(p, a, b) <= hwSq)
            {
                if (s.SweepNeutralizeProb >= 0.999f || (rng?.Randf() ?? 0f) <= s.SweepNeutralizeProb)
                {
                    m.Neutralized = true;
                    HideMineVisual(m);
                    cleared++;
                }
            }
        }

        ClearedCorridors.Add(new ClearedCorridor(segStart with { Y = 0f }, segEnd with { Y = 0f }, halfWidthM, sweeperName ?? "MCM"));
        if (IsInsideTree())
            TryPlaceClearedChannelBuoys(segStart with { Y = 0f }, segEnd with { Y = 0f }, halfWidthM, sweeperName ?? "MCM");
        if (cleared > 0)
            CorridorSwept?.Invoke(this, cleared, sweeperName ?? "MCM");
        return cleared;
    }

    public bool IsPointInClearedCorridor(Vector3 worldPos)
    {
        Vector2 p = new(worldPos.X, worldPos.Z);
        foreach (var c in ClearedCorridors)
        {
            Vector2 a = new(c.Start.X, c.Start.Z);
            Vector2 b = new(c.End.X, c.End.Z);
            if (PointToSegmentDistSq(p, a, b) <= c.HalfWidthM * c.HalfWidthM)
                return true;
        }
        return false;
    }

    public override void _Process(double delta)
    {
        var s = Settings ?? MineSettings.LoadInfluence();
        float radius = s.Kind == MineKind.Captor ? s.AcousticTriggerRangeM : s.InfluenceRadiusM;
        float rSq = radius * radius;

        foreach (var m in Mines)
        {
            if (!m.Active) continue;
            Vector2 mXz = new(m.Position.X, m.Position.Z);

            foreach (var ship in Ship.All)
            {
                if (ship == null || !IsInstanceValid(ship) || ship.Sunk) continue;
                if (FieldSide >= 0 && ship.Side == FieldSide) continue;

                // An actively sweeping MCM vessel neutralizes mines ahead of its hull rather than detonating them
                var mcm = McmSweepController.Find(ship);
                if (mcm != null && mcm.IsSweepingNow) continue;

                Vector2 sXz = new(ship.GlobalPosition.X, ship.GlobalPosition.Z);
                float dSq = (sXz - mXz).LengthSquared();
                if (dSq > rSq)
                {
                    m.InsideShips.Remove(ship);
                    continue;
                }
                if (m.InsideShips.Contains(ship)) continue;
                m.InsideShips.Add(ship);

                float disp = EstimateDisplacementTons(ship);
                if (EvaluateShipPass(m, disp, Mathf.Sqrt(dSq), s, ship.Side, FieldSide))
                {
                    HideMineVisual(m);
                    if (m.Kind == MineKind.Captor)
                        ReleaseCaptorTorpedo(m, ship);
                    else
                        DetonateInfluenceMine(m, ship, s);
                    break;
                }
            }
        }
    }

    private void DetonateInfluenceMine(MineInstance mine, Ship victim, MineSettings s)
    {
        Vector3 blastPos = new(victim.GlobalPosition.X, -2.5f, victim.GlobalPosition.Z);
        Blasts.Report(World ?? GetParent(), blastPos, s.WarheadExplosionUnits);
        if (DisplayServer.GetName() != "headless")
        {
            // graphics: the under-keel eruption (the damage goes through Blasts.Report above)
            BlastFx.Underwater(World ?? GetParent(), blastPos, UnderwaterBlastKind.Shallow, 0.3f);
            Sfx.Play(World ?? GetParent(), Sfx.TorpedoDetonation, blastPos with { Y = 0.5f });
            Ships.KeelBreak.Start(victim, blastPos, 0.7f);
        }
        MineDetonated?.Invoke(this, mine, victim);
    }

    private void ReleaseCaptorTorpedo(MineInstance mine, Ship target)
    {
        Node parent = World ?? GetParent();
        if (parent == null || !IsInstanceValid(parent)) return;
        Vector3 toTgt = (target.GlobalPosition - mine.Position) with { Y = 0f };
        float hdg = toTgt.LengthSquared() > 1f
            ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toTgt.X, -toTgt.Z)), 360f)
            : 0f;

        var torp = new Torpedo.Torpedo { Name = $"CAPTOR_Torp_{mine.Id}" };
        parent.AddChild(torp);
        torp.Initialize(mine.Position, hdg, 35f, track: null, shooter: null, side: FieldSide, settings: TorpedoSettings.Load());
        CaptorReleased?.Invoke(this, mine, target, torp);
    }

    private static float PointToSegmentDistSq(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-4f) return (p - a).LengthSquared();
        float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0f, 1f);
        Vector2 proj = a + ab * t;
        return (p - proj).LengthSquared();
    }

    private Node3D EnsureVisualRoot()
    {
        if (_visualRoot != null && IsInstanceValid(_visualRoot))
            return _visualRoot;
        _visualRoot = new Node3D { Name = "MineFieldVisuals" };
        AddChild(_visualRoot);
        return _visualRoot;
    }

    private void SyncAllMineVisuals()
    {
        if (!IsInsideTree()) return;
        foreach (MineInstance m in Mines)
        {
            if (m.Active) EnsureMineVisual(m);
            else HideMineVisual(m);
        }
    }

    private void EnsureMineVisual(MineInstance m)
    {
        if (m == null || !m.Active || !IsInsideTree()) return;
        if (m.Visual != null && IsInstanceValid(m.Visual)) return;

        float seabedY = TerrainWorld.Current != null
            ? TerrainWorld.SampleGroundHeight(new Vector2(m.Position.X, m.Position.Z))
            : -28f;
        bool useBottom = m.Kind == MineKind.Captor
            || FieldName.Contains("Bottom", StringComparison.OrdinalIgnoreCase)
            || (m.Id % 3 == 0 && seabedY > -28f && seabedY < -3f);

        string path = useBottom ? BottomMineModel : MooredMineModel;
        float y = useBottom ? Mathf.Min(-4f, seabedY + 0.15f) : -1.2f;
        Vector3 worldPos = new(m.Position.X, y, m.Position.Z);
        Vector3 localPos = ToLocal(worldPos);

        var rng = SiteAssetHooks.MakeRng(m.Id, $"{FieldName}:mine", m.Id);
        Basis rot = new(Vector3.Up, rng.RandfRange(0f, Mathf.Tau));
        Node3D vis = SiteAssetHooks.InstantiateAsset(path, localPos, rot, visibilityEndM: 2400f);
        if (vis == null) return;

        vis.Name = $"Mine_{m.Id}";
        EnsureVisualRoot().AddChild(vis);
        m.Visual = vis;
    }

    private static void HideMineVisual(MineInstance m)
    {
        if (m?.Visual == null || !GodotObject.IsInstanceValid(m.Visual)) return;
        m.Visual.Visible = false;
        m.Visual.QueueFree();
        m.Visual = null;
    }

    private void TryPlaceClearedChannelBuoys(Vector3 segStart, Vector3 segEnd, float halfWidthM, string sweeperName)
    {
        Vector3 mid = (segStart + segEnd) * 0.5f;
        Vector3 dir = (segEnd - segStart) with { Y = 0f };
        if (dir.LengthSquared() < 1f) return;

        if (_lastBuoyWorldBySweeper.TryGetValue(sweeperName, out Vector3 prev)
         && prev.DistanceSquaredTo(mid) < McmBuoySpacingM * McmBuoySpacingM)
            return;
        _lastBuoyWorldBySweeper[sweeperName] = mid;

        dir = dir.Normalized();
        Vector3 perp = new(-dir.Z, 0f, dir.X);
        float offset = Mathf.Clamp(halfWidthM * 0.92f, 25f, 350f);
        Node3D root = EnsureVisualRoot();

        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 buoyWorld = (mid + perp * (s * offset)) with { Y = 0f };
            Vector3 buoyLocal = ToLocal(buoyWorld);
            ulong seed = SiteAssetHooks.MakeSeed(11, $"mcm:{FieldName}:{sweeperName}", root.GetChildCount() + s);
            Node3D buoy = SiteAssetHooks.InstantiateAsset(
                McmBuoyModel,
                buoyLocal,
                new Basis(Vector3.Up, (seed % 360UL) * Mathf.Pi / 180f),
                visibilityEndM: 3200f);
            if (buoy == null) continue;

            buoy.Name = $"McmBuoy_{root.GetChildCount()}";
            root.AddChild(buoy);
            SiteAssetHooks.BindAssetHooks(buoy, null, seed, new Color(1.0f, 0.85f, 0.12f), "MCM Q-Route Buoy");
            buoy.AddChild(new SiteAssetHooks.WaterHeaveController
            {
                Name = "WaterHeave",
                HeaveAmplitude = 0.22f,
                TiltDeg = 4.2f,
                Phase = (seed % 628UL) * 0.01f,
            });
        }
    }
}
