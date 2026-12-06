using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Ships.Orders;

/// <summary>
/// Per-escort standing AAWC Screen Sector Doctrine (Kill-Web Phase 5).
/// Assigns an azimuth sector (true north or relative to formation axis) and threat-class ownership
/// (ASBM, Supersonic, Subsonic, Drones) to an escort's AAW launchers (<see cref="Weapons.Sm6.Sm6VlsLauncher"/>).
/// Threats inside <see cref="SelfDefenseOverrideNm"/> (default 12 nm) always bypass sector restrictions
/// so an escort always defends itself. Unrestricted by default when not configured.
/// </summary>
public sealed class AawcSectorDoctrine
{
    public const float MetersPerNm = 1852f;

    /// <summary>When false (default), the escort covers full 360° azimuth.</summary>
    public bool SectorEnabled;
    /// <summary>Center bearing of the assigned AAW sector (deg, 0-360, clockwise from north or formation axis).</summary>
    public float SectorCenterDeg;
    /// <summary>Half-width of the assigned AAW sector (deg, e.g. 90° gives a 180° hemisphere).</summary>
    public float SectorHalfWidthDeg = 90f;
    /// <summary>When true, <see cref="SectorCenterDeg"/> is relative to formation axis / ship heading; when false, true north.</summary>
    public bool RelativeToFormationAxis;
    /// <summary>Optional formation axis heading override (deg, true north); if null, falls back to ship's own heading.</summary>
    public float? FormationAxisHeadingDeg;

    // Threat-class ownership toggles (all true by default)
    public bool EngageAsbm = true;
    public bool EngageSupersonic = true;
    public bool EngageSubsonic = true;
    public bool EngageDrones = true;

    /// <summary>Range (nm) inside which threats ALWAYS bypass sector &amp; class restrictions for own-ship self-defense.</summary>
    public float SelfDefenseOverrideNm = 12f;

    private static readonly Dictionary<ulong, AawcSectorDoctrine> _byShip = new();

    /// <summary>Gets or creates the standing <see cref="AawcSectorDoctrine"/> for <paramref name="ship"/>.</summary>
    public static AawcSectorDoctrine For(Ship ship)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return null;
        ulong id = ship.GetInstanceId();
        if (!_byShip.TryGetValue(id, out var d))
        {
            d = new AawcSectorDoctrine();
            _byShip[id] = d;
        }
        return d;
    }

    /// <summary>Returns the existing <see cref="AawcSectorDoctrine"/> for <paramref name="ship"/>, or null if unrestricted.</summary>
    public static AawcSectorDoctrine Find(Ship ship) =>
        ship != null && GodotObject.IsInstanceValid(ship) && _byShip.TryGetValue(ship.GetInstanceId(), out var d) ? d : null;

    public static void Remove(Ship ship)
    {
        if (ship != null) _byShip.Remove(ship.GetInstanceId());
    }

    public static void ClearAll() => _byShip.Clear();

    /// <summary>
    /// Live-ship entry point called by <see cref="Weapons.Sm6.Sm6VlsLauncher"/>.
    /// Returns <c>true</c> if <paramref name="ship"/> has no sector doctrine configured OR the doctrine covers <paramref name="threat"/>.
    /// </summary>
    public static bool Covers(Ship ship, IThreat threat)
    {
        var doc = Find(ship);
        if (doc == null || threat == null) return true;
        var cat = ThreatLibrary.ClassifyThreat(threat, ship);
        return doc.CoversPoint(ship.GlobalPosition, ship.CurrentHeadingDeg, threat.ThreatPosition, cat);
    }

    /// <summary>Pure-math azimuth + threat-class + self-defense override check (no scene nodes required).</summary>
    public bool CoversPoint(Vector3 shipPos, float shipHeadingDeg, Vector3 threatPos, ThreatCategory category)
    {
        Vector3 rel = threatPos - shipPos;
        float rangeM = rel.Length();
        float overrideM = Mathf.Max(SelfDefenseOverrideNm, 0f) * MetersPerNm;

        // Self-defense override: threats inside 12 nm always bypass sector/class restrictions
        if (rangeM <= overrideM)
            return true;

        // Threat-class ownership filter
        bool classOk = category switch
        {
            ThreatCategory.HighDiver => EngageAsbm,
            ThreatCategory.Supersonic => EngageSupersonic,
            ThreatCategory.Subsonic => EngageSubsonic,
            ThreatCategory.DroneOrDecoy => EngageDrones,
            _ => true,
        };
        if (!classOk) return false;

        // Azimuth sector filter (with 0°/360° wraparound)
        if (!SectorEnabled || SectorHalfWidthDeg >= 180f)
            return true;

        float bearingDeg = BearingDeg(shipPos, threatPos);
        float refHeading = RelativeToFormationAxis ? (FormationAxisHeadingDeg ?? shipHeadingDeg) : 0f;
        float centerDeg = Mathf.PosMod(refHeading + SectorCenterDeg, 360f);
        float diff = Mathf.Abs(Mathf.Wrap(bearingDeg - centerDeg, -180f, 180f));
        return diff <= Mathf.Max(SectorHalfWidthDeg, 0f) + 1e-3f;
    }

    /// <summary>True bearing (deg, 0 = north/-Z, 90 = east/+X, 0..360) from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static float BearingDeg(Vector3 from, Vector3 to)
    {
        float dx = to.X - from.X;
        float dz = to.Z - from.Z;
        if (dx * dx + dz * dz < 1e-6f) return 0f;
        return Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(dx, -dz)), 360f);
    }
}
