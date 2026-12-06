using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Loadouts;

namespace NavalWargame.Aircraft.Aar;

/// <summary>
/// Aerial Refueling (AAR) tanker controller (MQ-25 / buddy-tanker / KC-130) flying a racetrack
/// orbit while carrying <see cref="OffloadFuelKg"/>. Transfers fuel to friendly receiving aircraft
/// within <see cref="AirWingRules.AarHookupRadiusM"/> matching altitude and speed, and notifies all
/// dependent strike aircraft to recompute Bingo RTB immediately if shot down, dry, or at tanker Bingo.
/// </summary>
public partial class TankerController : Node
{
    public static readonly List<TankerController> All = new();

    public Aircraft TankerAircraft { get; set; }
    public float OffloadFuelKg { get; set; } = 7000f;
    public float MaxOffloadFuelKg { get; set; } = 7000f;
    public float TotalOffloadedKg { get; private set; }
    public int HookupCount { get; private set; }

    public Vector3 OrbitAnchorA { get; private set; }
    public Vector3 OrbitAnchorB { get; private set; }
    public bool HasRacetrack { get; private set; }
    private bool _headingToB = true;
    private bool _unavailableNotified;

    public readonly List<Aircraft> ActiveReceivers = new();

    public int Side => TankerAircraft != null && IsInstanceValid(TankerAircraft) ? TankerAircraft.Side : -1;
    public bool TankerAtBingo => TankerAircraft?.Fuel != null && TankerAircraft.Fuel.BingoReachedFlag;
    public bool IsAvailableForAar =>
        TankerAircraft != null
        && IsInstanceValid(TankerAircraft)
        && TankerAircraft.IsInsideTree()
        && OffloadFuelKg > 10f
        && !TankerAtBingo;

    public event Action<TankerController, Aircraft> ReceiverHookedUp;
    public event Action<TankerController, Aircraft, float> FuelTransferred;
    public event Action<TankerController> TankerUnavailable;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        NotifyUnavailable();
    }

    public override void _Ready()
    {
        TankerAircraft ??= GetParent() as Aircraft;
        if (TankerAircraft?.Loadout is { OffloadFuelKg: > 0f } lo)
        {
            if (MaxOffloadFuelKg <= 0f) MaxOffloadFuelKg = lo.OffloadFuelKg;
            if (OffloadFuelKg <= 0f) OffloadFuelKg = lo.OffloadFuelKg;
        }
        if (!HasRacetrack && TankerAircraft != null && IsInstanceValid(TankerAircraft))
        {
            Vector3 p = TankerAircraft.GlobalPosition with { Y = 0f };
            SetRacetrack(p + new Vector3(-3000f, 0f, 0f), p + new Vector3(3000f, 0f, 0f));
        }
    }

    public void SetRacetrack(Vector3 anchorA, Vector3 anchorB)
    {
        OrbitAnchorA = anchorA with { Y = 0f };
        OrbitAnchorB = anchorB with { Y = 0f };
        HasRacetrack = true;
        _headingToB = true;
        if (TankerAircraft != null && IsInstanceValid(TankerAircraft))
            TankerAircraft.OrderMoveTo(OrbitAnchorB);
    }

    /// <summary>Spawns a live tanker <see cref="Aircraft"/> with an attached <see cref="TankerController"/> flying a racetrack orbit.</summary>
    public static TankerController Spawn(
        Node world,
        int side,
        Vector3 anchorA,
        Vector3 anchorB,
        float offloadFuelKg = 7000f,
        string callsign = "TEXACO-1",
        string loadoutPath = AircraftLoadout.TankerBuddyPath,
        AirbaseController homeAirbase = null)
    {
        if (world == null || !IsInstanceValid(world)) return null;
        Vector3 startPos = new(anchorA.X, 850f, anchorA.Z);
        var ac = new Aircraft
        {
            Name = callsign.Replace(' ', '_'),
            Side = side,
            Callsign = callsign,
            LoadoutPath = loadoutPath,
            HomeAirbase = homeAirbase,
            World = world,
            Position = startPos,
        };
        world.AddChild(ac);
        ac.GlobalPosition = startPos;
        Vector3 legDir = (anchorB - anchorA) with { Y = 0f };
        if (legDir.LengthSquared() > 1f)
            ac.SetHeadingImmediate(Aircraft.HeadingOf(legDir));

        var tc = new TankerController
        {
            Name = "TankerController",
            TankerAircraft = ac,
            OffloadFuelKg = offloadFuelKg,
            MaxOffloadFuelKg = offloadFuelKg,
        };
        ac.AddChild(tc);
        tc.SetRacetrack(anchorA, anchorB);
        return tc;
    }

    /// <summary>Finds the nearest available friendly tanker with at least <paramref name="minOffloadKg"/> remaining.</summary>
    public static TankerController FindNearestAvailable(int side, Vector3 fromPos, float minOffloadKg = 200f)
    {
        TankerController best = null;
        float bestDistSq = float.MaxValue;
        Vector3 fromXz = fromPos with { Y = 0f };
        foreach (var tc in All)
        {
            if (tc == null || !IsInstanceValid(tc) || !tc.IsAvailableForAar) continue;
            if (tc.Side != side || tc.OffloadFuelKg < minOffloadKg) continue;
            Vector3 tXz = tc.TankerAircraft.GlobalPosition with { Y = 0f };
            float dSq = fromXz.DistanceSquaredTo(tXz);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = tc;
            }
        }
        return best;
    }

    /// <summary>Pure-C# AAR hookup envelope evaluation (distance, altitude, speed, offload stock, tanker Bingo).</summary>
    public static (bool Eligible, string Reason) EvaluateHookup(
        Vector3 tankerPos,
        float tankerSpeedMps,
        Vector3 receiverPos,
        float receiverSpeedMps,
        float offloadFuelKg,
        bool tankerAtBingo,
        AirWingRules rules = null)
    {
        rules ??= AirWingRules.Load();
        if (tankerAtBingo) return (false, "Tanker at Bingo");
        if (offloadFuelKg <= 1f) return (false, "Tanker offload fuel empty");

        float distXz = (tankerPos with { Y = 0f }).DistanceTo(receiverPos with { Y = 0f });
        if (distXz > rules.AarHookupRadiusM)
            return (false, $"Outside AAR hookup radius ({distXz:0} m > {rules.AarHookupRadiusM:0} m)");

        float altDiff = Mathf.Abs(tankerPos.Y - receiverPos.Y);
        if (altDiff > rules.AarMaxAltitudeDiffM)
            return (false, $"Altitude mismatch ({altDiff:0} m > {rules.AarMaxAltitudeDiffM:0} m)");

        float spdDiff = Mathf.Abs(tankerSpeedMps - receiverSpeedMps);
        if (spdDiff > rules.AarMaxSpeedDiffMps)
            return (false, $"Speed mismatch ({spdDiff:0.0} m/s > {rules.AarMaxSpeedDiffMps:0.0} m/s)");

        return (true, "AAR hookup clear");
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        if (TankerAircraft == null || !IsInstanceValid(TankerAircraft))
        {
            NotifyUnavailable();
            return;
        }

        if (!IsAvailableForAar)
        {
            NotifyUnavailable();
            return;
        }

        // Maintain racetrack orbit unless tanker is returning to base on Bingo
        if (HasRacetrack && !TankerAircraft.IsRtbBingo)
        {
            Vector3 target = _headingToB ? OrbitAnchorB : OrbitAnchorA;
            Vector3 curXz = TankerAircraft.GlobalPosition with { Y = 0f };
            float switchDist = Mathf.Max(TankerAircraft.Settings.ArrivalRadius + 250f, 1500f);
            if (curXz.DistanceTo(target) <= switchDist)
            {
                _headingToB = !_headingToB;
                target = _headingToB ? OrbitAnchorB : OrbitAnchorA;
                TankerAircraft.OrderMoveTo(target);
            }
            else if (TankerAircraft.MoveWaypoints.Count == 0)
            {
                TankerAircraft.OrderMoveTo(target);
            }
        }

        var rules = AirWingRules.Load();
        float scale = AirWingRules.EffectiveLogisticsTimeScale;
        float transferKgThisTick = (rules.AarTransferRateKgPerSec / scale) * dt;

        // Evaluate friendly receivers wanting fuel
        for (int i = ActiveReceivers.Count - 1; i >= 0; i--)
        {
            var r = ActiveReceivers[i];
            if (r == null || !IsInstanceValid(r) || !r.IsInsideTree() || r.Fuel == null)
                ActiveReceivers.RemoveAt(i);
        }

        foreach (var ac in Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || ac == TankerAircraft || ac.Side != Side) continue;
            if (ac.Fuel == null) continue;
            if (ac.AssignedTanker != this) continue;
            if (ac.Fuel.InternalFuelSpaceKg <= 1f)
            {
                ActiveReceivers.Remove(ac);
                ac.OnRefuelComplete(this);
                continue;
            }

            var (ok, _) = EvaluateHookup(
                TankerAircraft.GlobalPosition, TankerAircraft.Speed,
                ac.GlobalPosition, ac.Speed,
                OffloadFuelKg, TankerAtBingo, rules);
            if (!ok)
            {
                ActiveReceivers.Remove(ac);
                continue;
            }

            if (!ActiveReceivers.Contains(ac))
            {
                ActiveReceivers.Add(ac);
                HookupCount++;
                ReceiverHookedUp?.Invoke(this, ac);
            }

            float draw = Mathf.Min(OffloadFuelKg, Mathf.Min(transferKgThisTick, ac.Fuel.InternalFuelSpaceKg));
            if (draw > 0f)
            {
                float accepted = ac.Fuel.ReceiveFuelKg(draw);
                OffloadFuelKg = Mathf.Max(0f, OffloadFuelKg - accepted);
                TotalOffloadedKg += accepted;
                FuelTransferred?.Invoke(this, ac, accepted);

                if (ac.Fuel.InternalFuelSpaceKg <= 1f)
                {
                    ActiveReceivers.Remove(ac);
                    ac.OnRefuelComplete(this);
                }
            }

            if (!IsAvailableForAar)
            {
                NotifyUnavailable();
                break;
            }
        }
    }

    private void NotifyUnavailable()
    {
        if (_unavailableNotified) return;
        _unavailableNotified = true;
        ActiveReceivers.Clear();

        foreach (var ac in Aircraft.All.ToArray())
        {
            if (ac != null && IsInstanceValid(ac) && ac.AssignedTanker == this)
                ac.OnAssignedTankerUnavailable(this);
        }
        TankerUnavailable?.Invoke(this);
    }
}
