using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;

namespace NavalWargame.Weapons.Doctrine;

/// <summary>Assessed Battle Damage Assessment (BDA) category for a tracked target.</summary>
public enum BdaStatus
{
    Unassessed,
    Undamaged,
    LightDamage,
    ModerateDamageBurning,
    MobilityKill,
    MissionKillDisabled,
    SinkingFoundering,
    SunkConfirmed,
}

/// <summary>Intelligence source that produced the latest BDA assessment.</summary>
public enum BdaSource
{
    None,
    VisualEoIr,
    SatelliteIsr,
    TrackLostAfterHit,
}

/// <summary>Per-(side, target) Battle Damage Assessment record.</summary>
public sealed class BdaReport
{
    public BdaStatus Status = BdaStatus.Unassessed;
    public BdaSource Source = BdaSource.None;
    public string Detail = "No visual / ISR BDA";
    public double LastAssessedTime;

    /// <summary>False once BDA confirms the target is disabled (mission kill), sinking, or sunk.</summary>
    public bool IsStillThreat => Status is not (BdaStatus.MissionKillDisabled or BdaStatus.SinkingFoundering or BdaStatus.SunkConfirmed);
}

/// <summary>
/// Battle Damage Assessment (BDA) tracker evaluating real ship hull/fire/weapons damage
/// gated by observed intelligence sources (Visual / EO-IR sighting, Satellite / ISR, or Track Lost after hit).
/// </summary>
public static class BdaTracker
{
    private static readonly Dictionary<(int side, Node3D body), BdaReport> _reports = new();

    public static void ClearAll() => _reports.Clear();

    public static BdaReport GetExisting(int side, Node3D body) =>
        body != null && _reports.TryGetValue((side, body), out var r) ? r : null;

    /// <summary>Evaluates and updates BDA for <paramref name="track"/> using current intel sources.</summary>
    public static BdaReport Evaluate(int side, RadarTrack track)
    {
        if (track?.Echo?.Body is not Node3D body || !GodotObject.IsInstanceValid(body))
            return new BdaReport();

        if (!_reports.TryGetValue((side, body), out var rep))
        {
            rep = new BdaReport();
            _reports[(side, body)] = rep;
        }

        if (body is not Ship ship)
            return rep;

        // Check intelligence sources: Visual / EO-IR sighting, or Satellite / ISR radar tag
        bool hasVisual = track.VisuallySighted;
        bool hasSat = !string.IsNullOrEmpty(track.LastRadar)
            && (track.LastRadar.Contains("SAT", StringComparison.OrdinalIgnoreCase)
                || track.LastRadar.Contains("ISR", StringComparison.OrdinalIgnoreCase));

        // If ship actually sank while we were tracking it
        if (ship.Sunk && (hasVisual || hasSat || rep.Status != BdaStatus.Unassessed))
        {
            rep.Status = BdaStatus.SunkConfirmed;
            rep.Source = hasVisual ? BdaSource.VisualEoIr : (hasSat ? BdaSource.SatelliteIsr : BdaSource.TrackLostAfterHit);
            rep.Detail = $"SUNK ({SourceTag(rep.Source)})";
            rep.LastAssessedTime = TrackFiles.Now;
            return rep;
        }

        if (!hasVisual && !hasSat)
            return rep; // No direct visual/ISR observation — retain previous BDA (or Unassessed)

        BdaSource src = hasVisual ? BdaSource.VisualEoIr : BdaSource.SatelliteIsr;
        var sd = DamageSystem.For(ship);
        var st = sd?.State;

        if (st == null)
        {
            rep.Status = ship.Sunk ? BdaStatus.SunkConfirmed : BdaStatus.Undamaged;
            rep.Source = src;
            rep.Detail = ship.Sunk ? $"SUNK ({SourceTag(src)})" : $"UNDAMAGED ({SourceTag(src)})";
            rep.LastAssessedTime = TrackFiles.Now;
            return rep;
        }

        int destroyedSections = 0;
        float maxFire = 0f;
        foreach (var sec in st.Sections)
        {
            if (sec.Destroyed) destroyedSections++;
            if (sec.Fire > maxFire) maxFire = sec.Fire;
        }
        float flood = st.FloodShare;
        bool mobilityDead = !DamageSystem.IsUp(ship, "Propulsion") || ship.Speed <= 0.8f;
        bool weaponsDown = !DamageSystem.IsUp(ship, "NSM_S") && !DamageSystem.IsUp(ship, "NSM_P")
            && !DamageSystem.IsUp(ship, "VLS_Fwd") && !DamageSystem.IsUp(ship, "Gun");

        if (st.Foundering || ship.Sunk || flood >= 0.85f)
        {
            rep.Status = BdaStatus.SinkingFoundering;
            rep.Detail = $"SINKING / FOUNDERING ({SourceTag(src)})";
        }
        else if (destroyedSections >= 2 || (weaponsDown && (destroyedSections >= 1 || maxFire >= 0.35f)) || flood >= 0.55f)
        {
            rep.Status = BdaStatus.MissionKillDisabled;
            rep.Detail = $"MISSION KILL · DISABLED ({SourceTag(src)})";
        }
        else if (mobilityDead && (destroyedSections >= 1 || flood >= 0.20f))
        {
            rep.Status = BdaStatus.MobilityKill;
            rep.Detail = $"MOBILITY KILL · DIW ({SourceTag(src)})";
        }
        else if (destroyedSections >= 1 || maxFire >= 0.25f || flood >= 0.18f)
        {
            rep.Status = BdaStatus.ModerateDamageBurning;
            rep.Detail = maxFire >= 0.25f ? $"MODERATE DAMAGE · BURNING ({SourceTag(src)})" : $"MODERATE DAMAGE ({SourceTag(src)})";
        }
        else if (maxFire > 0.02f || flood > 0.02f || !st.Quiet)
        {
            rep.Status = BdaStatus.LightDamage;
            rep.Detail = $"LIGHT DAMAGE ({SourceTag(src)})";
        }
        else
        {
            rep.Status = BdaStatus.Undamaged;
            rep.Detail = $"UNDAMAGED ({SourceTag(src)})";
        }

        rep.Source = src;
        rep.LastAssessedTime = TrackFiles.Now;
        return rep;
    }

    /// <summary>Returns false if BDA has confirmed the target is disabled (mission kill), sinking, or sunk.</summary>
    public static bool IsTargetStillThreat(int side, RadarTrack track)
    {
        var rep = Evaluate(side, track);
        return rep.IsStillThreat;
    }

    public static string SourceTag(BdaSource src) => src switch
    {
        BdaSource.VisualEoIr => "EO/IR · VIS",
        BdaSource.SatelliteIsr => "SAT ISR",
        BdaSource.TrackLostAfterHit => "TRACK LOST",
        _ => "NONE",
    };
}
