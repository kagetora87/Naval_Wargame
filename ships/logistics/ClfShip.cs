using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships.Mobility;

namespace NavalWargame.Ships.Logistics;

public enum ClfRole
{
    /// <summary>T-AO Fleet Replenishment Oiler: primary underway fuel supplier with modest stores.</summary>
    TaoOiler,
    /// <summary>T-AKE Dry Cargo / Ammunition Ship: primary non-VLS stores/ordnance carrier with solid fuel cargo.</summary>
    TakeDryCargo,
}

/// <summary>
/// Combat Logistics Force (CLF) replenishment ship controller (T-AO oiler / T-AKE dry cargo &amp; stores).
/// Attach as a child of a <see cref="Ships.Ship"/> or spawn via <see cref="Spawn"/>.
/// </summary>
public partial class ClfShip : Node
{
    public static readonly List<ClfShip> All = new();

    public Ship Ship { get; set; }
    public ClfRole Role = ClfRole.TaoOiler;

    /// <summary>Cargo fuel available for UNREP transfer (t). Negative initializes from <see cref="LogisticsRules"/>.</summary>
    public float CargoFuelTons { get; set; } = -1f;
    public float MaxCargoFuelTons { get; set; }
    /// <summary>Non-VLS gun rounds carried for UNREP transfer.</summary>
    public int CargoGunRounds { get; set; } = -1;
    /// <summary>Chaff cartridges carried for UNREP transfer.</summary>
    public int CargoChaffRounds { get; set; } = -1;
    /// <summary>Mk 53 Nulka decoys carried for UNREP transfer.</summary>
    public int CargoNulkaRounds { get; set; } = -1;
    /// <summary>Simultaneous port/starboard alongside UNREP stations supported.</summary>
    public int RigStations { get; set; } = 2;

    public readonly List<UnrepController> ActiveReceivers = new();
    public bool HasActiveUnrep => ActiveReceivers.Count > 0;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        ActiveReceivers.Clear();
        UpdateCombinedSignature();
    }

    public override void _Ready()
    {
        Ship ??= GetParent() as Ship;
        var rules = LogisticsRules.Load();
        if (MaxCargoFuelTons <= 0f)
            MaxCargoFuelTons = Role == ClfRole.TaoOiler ? rules.ClfCargoFuelTons : rules.ClfCargoFuelTons * 0.35f;
        if (CargoFuelTons < 0f)
            CargoFuelTons = MaxCargoFuelTons;
        if (CargoGunRounds < 0)
            CargoGunRounds = Role == ClfRole.TakeDryCargo ? 5000 : 800;
        if (CargoChaffRounds < 0)
            CargoChaffRounds = Role == ClfRole.TakeDryCargo ? 400 : 80;
        if (CargoNulkaRounds < 0)
            CargoNulkaRounds = Role == ClfRole.TakeDryCargo ? 48 : 8;

        Ship?.Fuel?.ConfigureFor(Ship, rules, refillToFull: true);
    }

    public static ClfShip Find(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        int n = ship.GetChildCount();
        for (int i = 0; i < n; i++)
            if (ship.GetChild(i) is ClfShip c) return c;
        return null;
    }

    public static ClfShip For(Ship ship, ClfRole role = ClfRole.TaoOiler)
    {
        if (Find(ship) is { } existing) return existing;
        var clf = new ClfShip { Name = "ClfShip", Ship = ship, Role = role };
        ship.AddChild(clf);
        return clf;
    }

    /// <summary>Spawns a ready T-AO or T-AKE replenishment ship in <paramref name="parent"/>.</summary>
    public static ClfShip Spawn(
        Node parent,
        ClfRole role,
        Vector3 worldPos,
        float headingDeg,
        float speedKn,
        int side = 0,
        string vesselName = null)
    {
        if (parent == null || !IsInstanceValid(parent)) return null;
        string prefix = role == ClfRole.TaoOiler ? "T-AO" : "T-AKE";
        string name = string.IsNullOrEmpty(vesselName) ? $"{prefix}_{All.Count + 1}" : vesselName;
        float speedMs = speedKn * MobilitySettings.Knot;

        var ship = new Ship
        {
            Name = name,
            Side = side,
            Length = 195f,
            Beam = 28f,
            Draft = 9f,
            HullColor = new Color(0.28f, 0.30f, 0.33f),
            HeadingDeg = headingDeg,
            Speed = speedMs,
            TargetSpeed = speedMs,
            MobilityPath = "res://ships/mobility/placeholder_warship_mobility.tres",
            RadarPath = "res://sensors/radar/classes/placeholder_warship_radar.tres",
            HullClassPath = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres",
            GasTurbineOverride = false,
            Position = worldPos with { Y = 0f },
        };
        parent.AddChild(ship);
        ship.GlobalPosition = worldPos with { Y = 0f };
        ship.OrderHeading(headingDeg);
        ship.OrderSpeedKnots(speedKn);

        var clf = new ClfShip { Name = "ClfShip", Ship = ship, Role = role };
        ship.AddChild(clf);
        return clf;
    }

    public float DispenseFuel(float requestedTons)
    {
        if (requestedTons <= 0f || CargoFuelTons <= 0f) return 0f;
        float drawn = Mathf.Min(CargoFuelTons, requestedTons);
        CargoFuelTons -= drawn;
        return drawn;
    }

    internal void RegisterReceiver(UnrepController receiver)
    {
        if (receiver != null && !ActiveReceivers.Contains(receiver))
            ActiveReceivers.Add(receiver);
        UpdateCombinedSignature();
    }

    internal void UnregisterReceiver(UnrepController receiver)
    {
        ActiveReceivers.Remove(receiver);
        UpdateCombinedSignature();
    }

    internal void UpdateCombinedSignature()
    {
        if (Ship == null || !IsInstanceValid(Ship)) return;
        var rules = LogisticsRules.Load();
        bool active = HasActiveUnrep;

        if (RadarEcho.For(Ship) is { } radarEcho)
            radarEcho.SignatureMultiplier = active ? rules.UnrepRadarRcsMultiplier : 1f;
        if (Ship.GetNodeOrNull<SonarEcho>("SonarEcho") is { } sonarEcho)
            sonarEcho.ExtraNoiseDb = active ? rules.UnrepAcousticNoiseDbBonus : 0f;
    }
}
