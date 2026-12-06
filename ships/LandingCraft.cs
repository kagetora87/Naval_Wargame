using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Mobility;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Ships;

public enum LandingCraftKind
{
    /// <summary>Displacement utility landing craft (~12 kn).</summary>
    Lcu,
    /// <summary>Air-cushion hovercraft shuttle (~35 kn).</summary>
    Lcac,
}

public enum ShuttleState
{
    Idle,
    Transiting,
    HeldByWeather,
    Disembarked,
}

/// <summary>
/// Lightweight inter-island amphibious shuttle (LCU / LCAC) extending <see cref="Ship"/>.
/// Embarks 1–2 <see cref="GroundVehicleBase"/> units at a pier or coastal landing, transits over
/// open water at <see cref="TransitSpeedKn"/> (subject to <see cref="EaboRules.MaxLandingSeaState"/>),
/// and disembarks them onto the destination island's road/pad network.
/// </summary>
public partial class LandingCraft : Ship
{
    public static readonly List<LandingCraft> AllCraft = new();

    public LandingCraftKind Kind = LandingCraftKind.Lcu;
    public int MaxCapacity = 2;
    public bool AutoDisembarkOnArrival = true;

    public readonly List<GroundVehicleBase> EmbarkedVehicles = new();
    public TheaterSite DestinationSite { get; private set; }
    public ShuttleState State { get; private set; } = ShuttleState.Idle;

    public event Action<LandingCraft, GroundVehicleBase> VehicleEmbarked;
    public event Action<LandingCraft, TheaterSite> Disembarked;

    public float TransitSpeedKn => Kind == LandingCraftKind.Lcac
        ? EaboRules.Load().LcacTransitSpeedKn
        : EaboRules.Load().LcuTransitSpeedKn;

    public int EffectiveCapacity => Mathf.Clamp(MaxCapacity, 1, EaboRules.Load().MaxVehiclesPerCraft);

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!AllCraft.Contains(this)) AllCraft.Add(this);
    }

    public override void _ExitTree()
    {
        AllCraft.Remove(this);
        base._ExitTree();
    }

    public override void _Ready()
    {
        if (Kind == LandingCraftKind.Lcac)
        {
            Length = 27f;
            Beam = 14f;
            Draft = 0.6f;
        }
        else
        {
            Length = 41f;
            Beam = 9.5f;
            Draft = 1.6f;
        }
        HullColor = new Color(0.32f, 0.35f, 0.38f);
        GasTurbineOverride = false;
        base._Ready();
    }

    public static bool CanOperateInSeaState(int seaState, EaboRules rules = null)
    {
        rules ??= EaboRules.Load();
        return seaState <= rules.MaxLandingSeaState;
    }

    public static LandingCraft Spawn(
        Node parent,
        LandingCraftKind kind,
        Vector3 worldPos,
        float headingDeg,
        int side = 0,
        string craftName = null,
        TerrainWorld islands = null)
    {
        if (parent == null || !IsInstanceValid(parent)) return null;
        string prefix = kind == LandingCraftKind.Lcac ? "LCAC" : "LCU";
        var craft = new LandingCraft
        {
            Name = string.IsNullOrEmpty(craftName) ? $"{prefix}_{AllCraft.Count + 1}" : craftName,
            Kind = kind,
            Side = side,
            HeadingDeg = headingDeg,
            Speed = 0f,
            TargetSpeed = 0f,
            Acceleration = 1.8f,
            MobilityPath = "", // lightweight shuttle uses direct crisp turn rate + TransitSpeedKn
            Islands = islands ?? TerrainWorld.Current,
            Position = worldPos with { Y = 0f },
        };
        parent.AddChild(craft);
        craft.GlobalPosition = worldPos with { Y = 0f };
        return craft;
    }

    /// <summary>Embarks a friendly <see cref="GroundVehicleBase"/> at a pier or landing if within range and sea-state limits.</summary>
    public bool TryEmbark(GroundVehicleBase vehicle, TheaterSite site = null)
    {
        var rules = EaboRules.Load();
        if (Sunk || vehicle == null || !IsInstanceValid(vehicle) || vehicle.Destroyed || vehicle.Embarked)
            return false;
        if (vehicle.Side != Side) return false;
        if (EmbarkedVehicles.Count >= EffectiveCapacity) return false;
        if (!CanOperateInSeaState(Conditions.SeaState, rules)) return false;

        float dist = new Vector2(vehicle.GlobalPosition.X - GlobalPosition.X, vehicle.GlobalPosition.Z - GlobalPosition.Z).Length();
        bool atSameSite = site != null
            && site.DistanceToDock(GlobalPosition) <= LogisticsRules.Load().PierDockRadiusM * 1.25f
            && site.DistanceToSite(vehicle.GlobalPosition) <= rules.EmbarkRadiusM;
        if (dist > rules.EmbarkRadiusM && !atSameSite)
            return false;

        vehicle.SetEmbarked(true);
        vehicle.GlobalPosition = GlobalPosition + Vector3.Up * 1.6f;
        EmbarkedVehicles.Add(vehicle);
        VehicleEmbarked?.Invoke(this, vehicle);
        return true;
    }

    /// <summary>Orders this craft to transit over open water to <paramref name="destSite"/> and disembark embarked vehicles.</summary>
    public bool OrderShuttleTo(TheaterSite destSite)
    {
        if (Sunk || destSite == null) return false;
        DestinationSite = destSite;
        var wps = BuildWaterTransitWaypoints(GlobalPosition, destSite.DockWorldPos, Islands ?? TerrainWorld.Current);
        if (wps == null || wps.Count == 0) return false;

        ClearIndividualMoveOrders();
        LeaveFormation();
        foreach (var wp in wps)
            MoveWaypoints.Add(wp with { Y = 0f });

        if (Unrep != null) Unrep.DockTargetSite = null;

        // Unberth smoothly: if stationary at pier and facing shore, align bow toward the first open-water waypoint
        if (Speed < 0.5f && MoveWaypoints.Count > 0)
        {
            Vector3 toFirst = (MoveWaypoints[0] - GlobalPosition) with { Y = 0f };
            if (toFirst.LengthSquared() > 1f)
            {
                float hdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toFirst.X, -toFirst.Z)), 360f);
                HeadingDeg = hdg;
                Rotation = new Vector3(0f, -Mathf.DegToRad(hdg), 0f);
            }
        }

        var rules = EaboRules.Load();
        if (CanOperateInSeaState(Conditions.SeaState, rules))
        {
            State = ShuttleState.Transiting;
            TargetSpeed = TransitSpeedKn * MobilitySettings.Knot;
        }
        else
        {
            State = ShuttleState.HeldByWeather;
            TargetSpeed = 0f;
        }
        return true;
    }

    /// <summary>Disembarks all embarked vehicles onto dry land / road network at <paramref name="destSite"/>.</summary>
    public int DisembarkAll(TheaterSite destSite = null)
    {
        if (EmbarkedVehicles.Count == 0) return 0;
        var site = destSite ?? DestinationSite;
        Vector3 baseLand = site != null
            ? RoadNavigator.ResolveLandPointForSite(site)
            : FindNearestDryLand(GlobalPosition);

        int count = 0;
        Vector3 right = Forward.Cross(Vector3.Up).Normalized();
        if (right.LengthSquared() < 0.01f) right = Vector3.Right;

        for (int i = 0; i < EmbarkedVehicles.Count; i++)
        {
            var v = EmbarkedVehicles[i];
            if (v == null || !IsInstanceValid(v)) continue;
            Vector3 drop = baseLand + right * (i * 6f);
            if (TerrainWorld.SampleGroundHeight(new Vector2(drop.X, drop.Z)) <= 0.4f)
                drop = baseLand;
            v.SetEmbarked(false);
            v.PlaceOnRoad(drop, HeadingDeg);
            count++;
        }

        EmbarkedVehicles.Clear();
        MoveWaypoints.Clear();
        TargetSpeed = 0f;
        Speed = 0f;
        State = ShuttleState.Disembarked;
        Disembarked?.Invoke(this, site);
        return count;
    }

    public override void _Process(double delta)
    {
        var rules = EaboRules.Load();
        if (!Sunk && State is ShuttleState.Transiting or ShuttleState.HeldByWeather)
        {
            bool seaOk = CanOperateInSeaState(Conditions.SeaState, rules);
            if (!seaOk)
            {
                State = ShuttleState.HeldByWeather;
                TargetSpeed = 0f;
            }
            else
            {
                State = ShuttleState.Transiting;
                if (MoveWaypoints.Count > 0)
                    TargetSpeed = TransitSpeedKn * MobilitySettings.Knot;
            }
        }

        base._Process(delta);

        // Keep embarked vehicles riding on deck
        for (int i = EmbarkedVehicles.Count - 1; i >= 0; i--)
        {
            var v = EmbarkedVehicles[i];
            if (v == null || !IsInstanceValid(v)) { EmbarkedVehicles.RemoveAt(i); continue; }
            v.GlobalPosition = GlobalPosition + Vector3.Up * 1.6f;
        }

        if (State == ShuttleState.Transiting && DestinationSite != null)
        {
            float dockRad = Mathf.Max(LogisticsRules.Load().PierDockRadiusM * 0.85f, 260f);
            float d = DestinationSite.DistanceToDock(GlobalPosition);
            if (Unrep != null)
                Unrep.DockTargetSite = d <= 1200f ? DestinationSite : null;
            if (AutoDisembarkOnArrival && (d <= dockRad || (MoveWaypoints.Count == 0 && d <= dockRad * 1.5f)))
            {
                if (CanOperateInSeaState(Conditions.SeaState, rules))
                    DisembarkAll(DestinationSite);
            }
        }
    }

    private static Vector3 FindNearestDryLand(Vector3 from)
    {
        var center = new Vector2(from.X, from.Z);
        for (float r = 20f; r <= 800f; r += 20f)
        {
            for (int k = 0; k < 24; k++)
            {
                Vector2 p = center + Vector2.FromAngle(k * MathF.Tau / 24f) * r;
                float h = TerrainWorld.SampleGroundHeight(p);
                if (h > 1.0f) return new Vector3(p.X, h, p.Y);
            }
        }
        return from;
    }

    /// <summary>Builds open-water waypoints from <paramref name="start"/> to <paramref name="dest"/>, steering around islands via coarse water A*.</summary>
    public static List<Vector3> BuildWaterTransitWaypoints(Vector3 start, Vector3 dest, TerrainWorld terrain)
    {
        if (terrain?.Gen?.Heights == null || IsWaterSegmentClear(start, dest, terrain))
            return new List<Vector3> { dest };

        // If starting tight against a pier/cove, prepend a seaward unberth point into clear water first
        Vector3 aStarStart = start;
        Vector3? unberthWp = FindSeawardUnberthPoint(start, dest, terrain);
        if (unberthWp.HasValue)
        {
            aStarStart = unberthWp.Value;
            if (IsWaterSegmentClear(aStarStart, dest, terrain))
                return new List<Vector3> { aStarStart, dest };
        }

        const int grid = 128;
        float worldSize = TerrainGenerator.WorldSize;
        float half = worldSize * 0.5f;
        float cell = worldSize / grid;

        int ToCell(float v) => Math.Clamp((int)((v + half) / cell), 0, grid - 1);
        Vector2 ToWorld(int x, int z) => new(-half + (x + 0.5f) * cell, -half + (z + 0.5f) * cell);

        var water = new bool[grid * grid];
        for (int z = 0; z < grid; z++)
        for (int x = 0; x < grid; x++)
            water[z * grid + x] = terrain.HeightAt(ToWorld(x, z)) <= -1.5f;

        int sx = ToCell(aStarStart.X), sz = ToCell(aStarStart.Z);
        int gx = ToCell(dest.X), gz = ToCell(dest.Z);
        int sIdx = SnapToWaterCell(water, grid, sx, sz);
        int gIdx = SnapToWaterCell(water, grid, gx, gz);
        if (sIdx < 0 || gIdx < 0) return new List<Vector3> { dest };

        var gCost = new float[grid * grid];
        var cameFrom = new int[grid * grid];
        var closed = new bool[grid * grid];
        Array.Fill(gCost, float.PositiveInfinity);
        Array.Fill(cameFrom, -1);
        gCost[sIdx] = 0f;

        var open = new PriorityQueue<int, float>();
        float H(int idx)
        {
            int x = idx % grid, z = idx / grid;
            int tx = gIdx % grid, tz = gIdx / grid;
            return MathF.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z));
        }
        open.Enqueue(sIdx, H(sIdx));

        int[] dxs = { -1, 1, 0, 0, -1, 1, -1, 1 };
        int[] dzs = { 0, 0, -1, 1, -1, -1, 1, 1 };
        float[] costs = { 1f, 1f, 1f, 1f, 1.414f, 1.414f, 1.414f, 1.414f };

        while (open.Count > 0)
        {
            int cur = open.Dequeue();
            if (cur == gIdx) break;
            if (closed[cur]) continue;
            closed[cur] = true;
            int cx = cur % grid, cz = cur / grid;
            for (int k = 0; k < 8; k++)
            {
                int nx = cx + dxs[k], nz = cz + dzs[k];
                if (nx < 0 || nz < 0 || nx >= grid || nz >= grid) continue;
                int ni = nz * grid + nx;
                if (closed[ni] || !water[ni]) continue;
                float ng = gCost[cur] + costs[k];
                if (ng < gCost[ni])
                {
                    gCost[ni] = ng;
                    cameFrom[ni] = cur;
                    open.Enqueue(ni, ng + H(ni));
                }
            }
        }

        if (cameFrom[gIdx] < 0) return new List<Vector3> { dest };

        var raw = new List<Vector3>();
        for (int cur = gIdx; cur >= 0; cur = cameFrom[cur])
        {
            Vector2 w = ToWorld(cur % grid, cur / grid);
            raw.Add(new Vector3(w.X, 0f, w.Y));
        }
        raw.Reverse();
        raw[0] = aStarStart with { Y = 0f };
        raw[^1] = dest with { Y = 0f };

        // String-pull into clean long legs over open water
        var simplified = new List<Vector3>();
        if (unberthWp.HasValue)
            simplified.Add(unberthWp.Value);
        int anchor = 0;
        while (anchor < raw.Count - 1)
        {
            int far = anchor + 1;
            for (int j = raw.Count - 1; j > anchor + 1; j--)
            {
                if (IsWaterSegmentClear(raw[anchor], raw[j], terrain))
                {
                    far = j;
                    break;
                }
            }
            simplified.Add(raw[far]);
            anchor = far;
        }
        return simplified;
    }

    private static Vector3? FindSeawardUnberthPoint(Vector3 start, Vector3 dest, TerrainWorld terrain)
    {
        Vector2 s2 = new(start.X, start.Z);
        Vector2 toDest = (new Vector2(dest.X, dest.Z) - s2).Normalized();
        if (toDest.LengthSquared() < 0.01f) toDest = Vector2.Right;

        // If direct 250 m toward dest is already clear deep water, no unberth dogleg needed
        Vector3 direct250 = new(s2.X + toDest.X * 250f, 0f, s2.Y + toDest.Y * 250f);
        if (IsWaterSegmentClear(start, direct250, terrain))
            return null;

        Vector3? best = null;
        float bestScore = float.NegativeInfinity;
        for (int k = 0; k < 24; k++)
        {
            Vector2 dir = Vector2.FromAngle(k * MathF.Tau / 24f);
            bool clear = true;
            foreach (float d in new[] { 25f, 50f, 90f, 150f, 250f, 350f })
            {
                Vector2 p = s2 + dir * d;
                if (terrain.HeightAt(p) > -1.0f) { clear = false; break; }
            }
            if (!clear) continue;
            float score = dir.Dot(toDest) - terrain.HeightAt(s2 + dir * 350f) * 0.02f;
            if (score > bestScore)
            {
                bestScore = score;
                Vector2 wp = s2 + dir * 350f;
                best = new Vector3(wp.X, 0f, wp.Y);
            }
        }
        return best;
    }

    private static int SnapToWaterCell(bool[] water, int grid, int cx, int cz)
    {
        if (water[cz * grid + cx]) return cz * grid + cx;
        for (int r = 1; r <= 6; r++)
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            int x = cx + dx, z = cz + dz;
            if (x < 0 || z < 0 || x >= grid || z >= grid) continue;
            if (water[z * grid + x]) return z * grid + x;
        }
        return -1;
    }

    private static bool IsWaterSegmentClear(Vector3 a, Vector3 b, TerrainWorld terrain)
    {
        float dist = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        if (dist < 1f) return true;
        // Check tight near-shore samples at both ends so narrow coastal spits off a pier are never skipped
        float[] nearDists = { 25f, 50f, 80f, 120f };
        foreach (float nd in nearDists)
        {
            if (nd >= dist * 0.5f) break;
            float t = nd / dist;
            Vector3 p1 = a.Lerp(b, t);
            Vector3 p2 = a.Lerp(b, 1f - t);
            if (terrain.HeightAt(new Vector2(p1.X, p1.Z)) > -0.8f) return false;
            if (terrain.HeightAt(new Vector2(p2.X, p2.Z)) > -0.8f) return false;
        }
        int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 80f), 2, 400);
        for (int i = 1; i < steps; i++)
        {
            Vector3 p = a.Lerp(b, i / (float)steps);
            if (terrain.HeightAt(new Vector2(p.X, p.Z)) > -1.0f) return false;
        }
        return true;
    }
}
