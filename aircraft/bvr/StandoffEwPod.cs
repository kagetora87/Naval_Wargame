using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Weapons.Ew;

namespace NavalWargame.Aircraft.Bvr;

/// <summary>
/// Airborne directional high-power standoff electronic warfare jamming pod (EA-18G Growler / J-16D).
/// Projects an azimuth jamming corridor (<see cref="BeamHalfWidthDeg"/> = 22° default) toward enemy
/// surface/air search radars, integrating directly with <see cref="Ew.RangeShare"/> and
/// <see cref="EmitterRegistry"/> to carve a low-detection ingress corridor for friendly strike flights.
/// </summary>
public partial class StandoffEwPod : Node3D
{
    public static readonly List<StandoffEwPod> All = new();

    public Aircraft HostAircraft;
    public int SideOverride = -1;

    /// <summary>True when the directional jammer pod is actively radiating.</summary>
    [Export] public bool Active = true;
    /// <summary>Half-width of the directional jamming azimuth cone (deg). Default ±22°.</summary>
    [Export(PropertyHint.Range, "5,90,1")] public float BeamHalfWidthDeg = 22f;
    /// <summary>Jamming strength in jam units fed into <see cref="EwRules.ShareFor"/> (x).</summary>
    [Export(PropertyHint.Range, "0.5,20,0.5")] public float JamStrength = 5.0f;
    /// <summary>Maximum standoff jamming reach (m).</summary>
    [Export(PropertyHint.Range, "20000,250000,5000")] public float MaxRangeM = 140000f;
    /// <summary>True compass azimuth center of the jamming corridor (deg, 0 = North clockwise).</summary>
    [Export(PropertyHint.Range, "0,360,1")] public float AimAzimuthDeg;
    /// <summary>Radiated ERP for ESM/ELINT registration in <see cref="EmitterRegistry"/> (kW).</summary>
    [Export] public float EmitterPowerKw = 140f;
    /// <summary>Directional antenna gain for ESM/ELINT registration (dB).</summary>
    [Export] public float EmitterGainDb = 24f;

    /// <summary>Optional live target node the directional beam automatically tracks.</summary>
    public Node3D TargetNode;
    /// <summary>Optional fixed threat-axis position the directional beam automatically tracks.</summary>
    public Vector3? TargetPosition;

    public int Side => HostAircraft != null && IsInstanceValid(HostAircraft) ? HostAircraft.Side : SideOverride;

    public bool Working
    {
        get
        {
            if (!Active || !IsInsideTree()) return false;
            if (HostAircraft != null && !IsInstanceValid(HostAircraft)) return false;
            Node3D owner = (Node3D)HostAircraft ?? (GetParent() as Node3D) ?? this;
            var emcon = EmconController.Resolve(owner);
            return emcon == null || emcon.AllowsJammer(false);
        }
    }

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        EmitterRegistry.Invalidate();
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        EmitterRegistry.Invalidate();
    }

    public override void _Ready()
    {
        HostAircraft ??= GetParent() as Aircraft;
        UpdateBeamAim();
    }

    public override void _Process(double delta)
    {
        UpdateBeamAim();
    }

    public void UpdateBeamAim()
    {
        if (TargetNode != null && IsInstanceValid(TargetNode) && TargetNode.IsInsideTree())
            AimAzimuthDeg = EmconRules.BearingDeg(GlobalPosition, TargetNode.GlobalPosition);
        else if (TargetPosition is Vector3 tp)
            AimAzimuthDeg = EmconRules.BearingDeg(GlobalPosition, tp);
    }

    /// <summary>Pure-C# corridor check: true when <paramref name="sensorPos"/> lies within <paramref name="maxRangeM"/> and ±<paramref name="beamHalfWidthDeg"/> of <paramref name="aimAzimuthDeg"/>.</summary>
    public static bool IsPointInCorridor(
        Vector3 podPos,
        float aimAzimuthDeg,
        float beamHalfWidthDeg,
        float maxRangeM,
        Vector3 sensorPos)
    {
        float dist = (podPos with { Y = 0f }).DistanceTo(sensorPos with { Y = 0f });
        if (dist > maxRangeM || dist < 1f) return false;
        float bearing = EmconRules.BearingDeg(podPos, sensorPos);
        return EmconRules.IsBearingInSector(bearing, aimAzimuthDeg, beamHalfWidthDeg);
    }

    /// <summary>Returns jamming strength applied by this pod onto a sensor at <paramref name="sensorPos"/> on <paramref name="band"/>.</summary>
    public float StrengthOn(Vector3 sensorPos, EwBand band, Node3D sensorOwner = null)
    {
        if (!Working) return 0f;
        if (band is not (EwBand.SearchRadar or EwBand.FireControlRadar or EwBand.RadarSeeker)) return 0f;
        if (sensorOwner != null && (sensorOwner == HostAircraft || sensorOwner == this)) return 0f;
        return IsPointInCorridor(GlobalPosition, AimAzimuthDeg, BeamHalfWidthDeg, MaxRangeM, sensorPos)
            ? Mathf.Max(JamStrength, 0f)
            : 0f;
    }

    public static StandoffEwPod AttachTo(Aircraft aircraft, float aimAzimuthDeg = 0f, float beamHalfWidthDeg = 22f, float jamStrength = 5.0f)
    {
        if (aircraft == null || !IsInstanceValid(aircraft)) return null;
        var pod = new StandoffEwPod
        {
            Name = "StandoffEwPod",
            HostAircraft = aircraft,
            AimAzimuthDeg = aimAzimuthDeg,
            BeamHalfWidthDeg = beamHalfWidthDeg,
            JamStrength = jamStrength,
        };
        aircraft.AddChild(pod);
        return pod;
    }
}
