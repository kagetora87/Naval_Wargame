using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons.Strike;
using NavalWargame.World.Theater;

namespace NavalWargame.Aircraft.Ato;

/// <summary>Execution phase of a coordinated multi-role Alpha Strike package.</summary>
public enum AtoPackageState
{
    Staged,
    Launching,
    Ingress,
    WeaponRelease,
    Egress,
    Completed,
    Aborted,
}

/// <summary>Role slice inside a coordinated <see cref="AtoPackage"/>.</summary>
public enum AtoPackageRole
{
    SweepEscort,
    EwEscort,
    Strikers,
    SupportTanker,
}

/// <summary>One role element inside a coordinated <see cref="AtoPackage"/>.</summary>
public sealed class AtoPackageElement
{
    public AtoPackageRole Role;
    public AirbaseController Airbase;
    public readonly List<SquadronEntry> Entries = new();
    public readonly List<Vector3> IngressWaypoints = new();

    /// <summary>Seconds ahead of <see cref="AtoPackage.PushTime"/> that this role arrives on station/axis.</summary>
    public float LeadOffsetSec;
    /// <summary>Optional pure-math launch origin override when no live <see cref="Airbase"/> node is attached.</summary>
    public Vector3? OriginOverride;
    /// <summary>Optional transit airspeed override (m/s); &lt;= 0 uses loadout transit speed or 220 m/s.</summary>
    public float TransitSpeedOverrideMps;

    public double ScheduledLaunchTime { get; internal set; }
    public double ScheduledArriveTime { get; internal set; }
    public float TransitDistanceM { get; internal set; }
    public float TransitDurationSec { get; internal set; }
    public bool Launched { get; internal set; }
}

/// <summary>
/// Coordinated multi-role Alpha Strike package bundling <see cref="AtoPackageRole.SweepEscort"/>,
/// <see cref="AtoPackageRole.EwEscort"/> (T-60s ahead of strikers), <see cref="AtoPackageRole.Strikers"/>
/// (synchronized into a shared <see cref="TotStrikePackage"/>), and optional
/// <see cref="AtoPackageRole.SupportTanker"/> onto a single <see cref="PushTime"/>.
/// </summary>
public sealed class AtoPackage
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "Alpha Strike";
    public int Side { get; set; }
    public double PushTime { get; set; }

    public RadarTrack TargetTrack { get; set; }
    public TheaterSite TargetSite { get; set; }
    public Vector3? FallbackTargetPos { get; set; }

    /// <summary>Default lead time (s) for SweepEscort fighters ahead of Strikers.</summary>
    public float SweepLeadSec { get; set; } = 120f;
    /// <summary>Default lead time (s) for EwEscort standoff jammer ahead of Strikers (locked: 60 s).</summary>
    public float EwLeadSec { get; set; } = 60f;
    /// <summary>Default lead time (s) for SupportTanker establishing orbit ahead of Strikers.</summary>
    public float TankerLeadSec { get; set; } = 150f;
    /// <summary>Horizontal standoff range from target at which airborne strikers release their <see cref="TotStrikePackage"/> salvo (m).</summary>
    public float StrikeReleaseRangeM { get; set; } = 55000f;
    /// <summary>Salvo rounds per striker aircraft in the coordinated TOT release.</summary>
    public int RoundsPerStriker { get; set; } = 2;

    public readonly List<AtoPackageElement> Elements = new();

    public AtoPackageState State { get; internal set; } = AtoPackageState.Staged;
    public TotStrikePackage TotPackage { get; internal set; }
    public bool TotReleased { get; internal set; }

    public Vector3 EffectiveTargetPos
    {
        get
        {
            if (TargetTrack != null) return TrackFiles.EstimateNow(TargetTrack);
            if (TargetSite != null) return TargetSite.WorldPos;
            return FallbackTargetPos ?? Vector3.Zero;
        }
    }

    public AtoPackageElement AddElement(
        AtoPackageRole role,
        AirbaseController airbase,
        IEnumerable<SquadronEntry> entries,
        IEnumerable<Vector3> ingressWaypoints = null,
        float? leadOffsetOverrideSec = null)
    {
        float lead = leadOffsetOverrideSec ?? role switch
        {
            AtoPackageRole.SweepEscort => SweepLeadSec,
            AtoPackageRole.EwEscort => EwLeadSec,
            AtoPackageRole.SupportTanker => TankerLeadSec,
            _ => 0f,
        };
        var el = new AtoPackageElement
        {
            Role = role,
            Airbase = airbase,
            LeadOffsetSec = lead,
        };
        if (entries != null) el.Entries.AddRange(entries);
        if (ingressWaypoints != null) el.IngressWaypoints.AddRange(ingressWaypoints);
        Elements.Add(el);
        return el;
    }

    /// <summary>
    /// Computes staggered launch and arrival times for all package roles so SweepEscort, EwEscort (T-60s),
    /// and SupportTanker arrive on axis ahead of Strikers. Pure C# math (no scene nodes required).
    /// </summary>
    public void ComputeStaggeredSchedule(double now, float defaultTransitSpeedMps = 220f)
    {
        Vector3 target = EffectiveTargetPos;
        double earliestRequiredPush = Math.Max(PushTime, now);

        // First pass: compute per-element transit times and ensure no launch time falls in the past
        foreach (var el in Elements)
        {
            Vector3 origin = el.OriginOverride ?? (el.Airbase != null && GodotObject.IsInstanceValid(el.Airbase) ? el.Airbase.GlobalPosition : Vector3.Zero);
            float distM = TotStrikePackage.ComputePathLengthM(origin, el.IngressWaypoints, target);
            if (el.Role == AtoPackageRole.Strikers)
                distM = Mathf.Max(0f, distM - StrikeReleaseRangeM * 0.5f);
            else if (el.Role == AtoPackageRole.EwEscort)
                distM = Mathf.Max(0f, distM - 35000f);
            else if (el.Role == AtoPackageRole.SupportTanker)
                distM *= 0.55f;

            float speedMps = ResolveElementSpeedMps(el, defaultTransitSpeedMps);
            el.TransitDistanceM = distM;
            el.TransitDurationSec = distM / Mathf.Max(speedMps, 60f);

            double minPushForElement = now + el.TransitDurationSec + el.LeadOffsetSec;
            if (minPushForElement > earliestRequiredPush)
                earliestRequiredPush = minPushForElement;
        }

        PushTime = earliestRequiredPush;

        // Second pass: set synchronized arrive & staggered launch timestamps
        foreach (var el in Elements)
        {
            el.ScheduledArriveTime = PushTime - el.LeadOffsetSec;
            el.ScheduledLaunchTime = Math.Max(now, el.ScheduledArriveTime - el.TransitDurationSec);
        }
    }

    private static float ResolveElementSpeedMps(AtoPackageElement el, float fallbackMps)
    {
        if (el.TransitSpeedOverrideMps > 20f) return el.TransitSpeedOverrideMps;
        foreach (var e in el.Entries)
        {
            if (e?.Loadout is { TransitSpeedKn: > 50f } lo)
                return lo.TransitSpeedKn * AirFuelState.KnotToMps;
        }
        return Mathf.Max(fallbackMps, 80f);
    }
}
