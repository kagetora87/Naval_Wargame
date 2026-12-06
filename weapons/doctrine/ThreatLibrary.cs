using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Decoys;

namespace NavalWargame.Weapons.Doctrine;

/// <summary>Standard threat speed/profile categories for unit self-defense doctrine.</summary>
public enum ThreatCategory
{
    Subsonic,
    Supersonic,
    HighDiver,
    Custom,
    DroneOrDecoy,
}

public enum ThreatSilhouetteKind
{
    SubsonicCruise,
    SupersonicRamjet,
    BallisticAsbm,
    SmallPrecision,
    LoiteringDrone,
}

/// <summary>Catalog entry for a known air/missile threat in the Threat Library.</summary>
public sealed class ThreatProfile
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string NatoCode { get; init; }
    public ThreatCategory Category { get; init; }
    public float SpeedMach { get; init; }
    public float SpeedKnots => SpeedMach * 661.5f;
    public float SpeedMetersPerSec => SpeedMach * 340.3f;
    public float MaxRangeNm { get; init; }
    public string SeekerType { get; init; }
    /// <summary>True when the threat uses Active Radar Homing (ARH) or Anti-Radiation Homing (ARM) — enables EMCON policy.</summary>
    public bool IsArh { get; init; }
    public string FlightProfile { get; init; }
    public int WarheadKg { get; init; }
    public ThreatSilhouetteKind Silhouette { get; init; }
    public string Description { get; init; }
    public string[] MatchKeywords { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Master catalog of known naval air &amp; missile threats used by the Threat Library,
/// Custom Doctrine Info Card, and live threat classification.
/// </summary>
public static class ThreatLibrary
{
    public const float MetersPerNm = 1852f;
    /// <summary>Maximum speed (m/s) for automatic low-and-slow OWA drone classification.</summary>
    public const float DroneMaxSpeedMps = 95f;
    /// <summary>Maximum altitude (m) for automatic low-and-slow OWA drone classification.</summary>
    public const float DroneMaxAltitudeM = 500f;

    /// <summary>Standard assumed speed (m/s) for generic category TTG calculations.</summary>
    public static float StandardSpeedMps(ThreatCategory cat) => cat switch
    {
        ThreatCategory.Subsonic => 0.88f * 340.3f,   // Mach 0.88 (~582 kn)
        ThreatCategory.Supersonic => 2.80f * 340.3f, // Mach 2.80 (~1,852 kn)
        ThreatCategory.HighDiver => 5.50f * 340.3f,  // Mach 5.50 (~3,638 kn)
        ThreatCategory.DroneOrDecoy => 59.2f,        // ~115 kn OWA drone
        _ => 0.90f * 340.3f,
    };

    public static string CategoryLabel(ThreatCategory cat) => cat switch
    {
        ThreatCategory.Subsonic => "Subsonic",
        ThreatCategory.Supersonic => "Supersonic",
        ThreatCategory.HighDiver => "High-Divers",
        ThreatCategory.Custom => "Custom",
        ThreatCategory.DroneOrDecoy => "Drone / Decoy",
        _ => cat.ToString(),
    };

    /// <summary>Relative lethality/severity weight for Threat-Cost WTA prioritization.</summary>
    public static float ThreatSeverityWeight(ThreatCategory cat) => cat switch
    {
        ThreatCategory.HighDiver => 5.0f,
        ThreatCategory.Supersonic => 3.0f,
        ThreatCategory.Subsonic => 1.5f,
        ThreatCategory.DroneOrDecoy => 0.25f,
        _ => 1.0f,
    };

    public static readonly IReadOnlyList<ThreatProfile> All = new List<ThreatProfile>
    {
        // ---- Subsonic ASCMs & Precision Weapons
        new()
        {
            Id = "rgm84d_harpoon",
            Name = "RGM-84D Harpoon",
            NatoCode = "Block IC",
            Category = ThreatCategory.Subsonic,
            SpeedMach = 0.85f,
            MaxRangeNm = 67f,
            SeekerType = "ARH (J-Band)",
            IsArh = true,
            FlightProfile = "Sea-Skimming / Pop-Up",
            WarheadKg = 221,
            Silhouette = ThreatSilhouetteKind.SubsonicCruise,
            Description = "Classic US/allied turbojet sea-skimming anti-ship cruise missile with active radar homing.",
            MatchKeywords = new[] { "harpoon", "rgm-84", "agm-84" },
        },
        new()
        {
            Id = "nsm",
            Name = "Naval Strike Missile (NSM)",
            NatoCode = "RGM-184A",
            Category = ThreatCategory.Subsonic,
            SpeedMach = 0.93f,
            MaxRangeNm = 100f,
            SeekerType = "Passive IIR",
            IsArh = false,
            FlightProfile = "Stealth Sea-Skimmer",
            WarheadKg = 125,
            Silhouette = ThreatSilhouetteKind.SubsonicCruise,
            Description = "Low-observable composite ASCM with passive imaging infrared seeker; immune to RF chaff/EMCON.",
            MatchKeywords = new[] { "nsm", "naval strike", "rgm-184" },
        },
        new()
        {
            Id = "bgm109_mst",
            Name = "BGM-109E Tomahawk MST",
            NatoCode = "Block Va",
            Category = ThreatCategory.Subsonic,
            SpeedMach = 0.74f,
            MaxRangeNm = 860f,
            SeekerType = "Multi-Mode ARH / IIR",
            IsArh = true,
            FlightProfile = "Long-Range Sea-Skimmer",
            WarheadKg = 450,
            Silhouette = ThreatSilhouetteKind.SubsonicCruise,
            Description = "Maritime Strike Tomahawk with two-way datalink and dual active radar / passive IIR terminal seeker.",
            MatchKeywords = new[] { "tomahawk", "bgm-109", "tlam", "mst" },
        },
        new()
        {
            Id = "yj83k",
            Name = "YJ-83K (C-802A)",
            NatoCode = "CSS-N-8 Saccade",
            Category = ThreatCategory.Subsonic,
            SpeedMach = 0.90f,
            MaxRangeNm = 97f,
            SeekerType = "ARH (Monopulse)",
            IsArh = true,
            FlightProfile = "Sea-Skimming (5-7 m)",
            WarheadKg = 165,
            Silhouette = ThreatSilhouetteKind.SubsonicCruise,
            Description = "Widely deployed PLAN subsonic sea-skimming ASCM with active monopulse radar seeker.",
            MatchKeywords = new[] { "yj-83", "c-802", "saccade" },
        },
        new()
        {
            Id = "kh35u",
            Name = "Kh-35U Uran",
            NatoCode = "SS-N-25 Switchblade",
            Category = ThreatCategory.Subsonic,
            SpeedMach = 0.85f,
            MaxRangeNm = 140f,
            SeekerType = "ARH (ARGS-35E)",
            IsArh = true,
            FlightProfile = "Sea-Skimming (4 m)",
            WarheadKg = 145,
            Silhouette = ThreatSilhouetteKind.SubsonicCruise,
            Description = "Compact turbofan anti-ship missile with terminal sea-skimming down to 4 meters.",
            MatchKeywords = new[] { "kh-35", "uran", "ss-n-25" },
        },
        new()
        {
            Id = "exocet_mm40",
            Name = "Exocet MM40 Block 3C",
            NatoCode = "MM40 B3C",
            Category = ThreatCategory.Subsonic,
            SpeedMach = 0.93f,
            MaxRangeNm = 108f,
            SeekerType = "ARH (Coherent J-Band)",
            IsArh = true,
            FlightProfile = "Sea-Skimming / 3D Waypoint",
            WarheadKg = 165,
            Silhouette = ThreatSilhouetteKind.SubsonicCruise,
            Description = "Modernized coherent active-radar sea-skimmer with high ECCM resistance.",
            MatchKeywords = new[] { "exocet", "mm40" },
        },
        new()
        {
            Id = "agm114r",
            Name = "AGM-114R Hellfire",
            NatoCode = "Romeo",
            Category = ThreatCategory.Subsonic,
            SpeedMach = 1.10f,
            MaxRangeNm = 6f,
            SeekerType = "Semi-Active Laser (SAL)",
            IsArh = false,
            FlightProfile = "Short-Range Direct / Loft",
            WarheadKg = 9,
            Silhouette = ThreatSilhouetteKind.SmallPrecision,
            Description = "Short-range helicopter- or boat-launched laser-guided tactical missile.",
            MatchKeywords = new[] { "hellfire", "agm-114", "light missile" },
        },
        new()
        {
            Id = "shahed136",
            Name = "Shahed-136 OWA-UAV",
            NatoCode = "Geran-2",
            Category = ThreatCategory.DroneOrDecoy,
            SpeedMach = 0.17f,
            MaxRangeNm = 1000f,
            SeekerType = "GNSS / EO-IR",
            IsArh = false,
            FlightProfile = "Low-Slow Loitering",
            WarheadKg = 40,
            Silhouette = ThreatSilhouetteKind.LoiteringDrone,
            Description = "Low-cost, low-RCS delta-wing one-way attack drone; ideal for gun/SeaRAM/CIWS conservation.",
            MatchKeywords = new[] { "shahed", "owa", "drone", "uav", "geran" },
        },
        new()
        {
            Id = "adm160_mald",
            Name = "ADM-160 MALD RF Decoy",
            NatoCode = "MALD",
            Category = ThreatCategory.DroneOrDecoy,
            SpeedMach = 0.85f,
            MaxRangeNm = 250f,
            SeekerType = "RF Signature Emulator",
            IsArh = false,
            FlightProfile = "Subsonic Waypoint Decoy",
            WarheadKg = 0,
            Silhouette = ThreatSilhouetteKind.LoiteringDrone,
            Description = "Expendable subsonic RF decoy mimicking a fighter or heavy AShM until close-in discrimination.",
            MatchKeywords = new[] { "mald", "adm-160", "decoy" },
        },

        // ---- Supersonic ASCMs
        new()
        {
            Id = "yj18",
            Name = "YJ-18",
            NatoCode = "CH-SS-NX-13",
            Category = ThreatCategory.Supersonic,
            SpeedMach = 3.00f,
            MaxRangeNm = 290f,
            SeekerType = "ARH (Terminal Sprint)",
            IsArh = true,
            FlightProfile = "Subsonic Cruise / Mach 3 Sprint",
            WarheadKg = 300,
            Silhouette = ThreatSilhouetteKind.SupersonicRamjet,
            Description = "Two-stage PLAN ASCM cruising subsonic then accelerating to Mach 3 at 20 nm with ARH.",
            MatchKeywords = new[] { "yj-18", "yj18" },
        },
        new()
        {
            Id = "yj12",
            Name = "YJ-12",
            NatoCode = "CH-AS-X-12",
            Category = ThreatCategory.Supersonic,
            SpeedMach = 3.20f,
            MaxRangeNm = 216f,
            SeekerType = "ARH (X-Band)",
            IsArh = true,
            FlightProfile = "High-Low Supersonic Ramjet",
            WarheadKg = 205,
            Silhouette = ThreatSilhouetteKind.SupersonicRamjet,
            Description = "Air-launched ramjet supersonic ASCM with evasive corkscrew terminal maneuvers.",
            MatchKeywords = new[] { "yj-12", "yj12" },
        },
        new()
        {
            Id = "p800_oniks",
            Name = "3M55 Oniks / Yakhont",
            NatoCode = "SS-N-26 Strobile",
            Category = ThreatCategory.Supersonic,
            SpeedMach = 2.60f,
            MaxRangeNm = 160f,
            SeekerType = "ARH / Passive Radar",
            IsArh = true,
            FlightProfile = "High-Low / Sea-Skimming",
            WarheadKg = 300,
            Silhouette = ThreatSilhouetteKind.SupersonicRamjet,
            Description = "Heavy ramjet supersonic ASCM capable of coordinated wolf-pack active/passive homing.",
            MatchKeywords = new[] { "oniks", "yakhont", "3m55", "ss-n-26" },
        },
        new()
        {
            Id = "kalibr_3m54",
            Name = "3M54E Klub / Kalibr",
            NatoCode = "SS-N-27 Sizzler",
            Category = ThreatCategory.Supersonic,
            SpeedMach = 2.90f,
            MaxRangeNm = 120f,
            SeekerType = "ARH (ARGS-54)",
            IsArh = true,
            FlightProfile = "Subsonic Cruise / Mach 2.9 Sprint",
            WarheadKg = 200,
            Silhouette = ThreatSilhouetteKind.SupersonicRamjet,
            Description = "Separating supersonic sprint warhead with active radar terminal lock at 10-15 nm.",
            MatchKeywords = new[] { "kalibr", "klub", "3m54", "sizzler" },
        },
        new()
        {
            Id = "kh31p",
            Name = "Kh-31P / Kh-31A",
            NatoCode = "AS-17 Krypton",
            Category = ThreatCategory.Supersonic,
            SpeedMach = 3.10f,
            MaxRangeNm = 60f,
            SeekerType = "ARH / Anti-Radiation (ARM)",
            IsArh = true,
            FlightProfile = "High-Speed Anti-Radar",
            WarheadKg = 90,
            Silhouette = ThreatSilhouetteKind.SupersonicRamjet,
            Description = "Supersonic ramjet anti-radiation / anti-ship missile; highly susceptible to timely EMCON.",
            MatchKeywords = new[] { "kh-31", "krypton", "as-17" },
        },

        // ---- High-Divers & ASBMs
        new()
        {
            Id = "df21d",
            Name = "DF-21D ASBM",
            NatoCode = "CSS-5 Mod 4",
            Category = ThreatCategory.HighDiver,
            SpeedMach = 6.00f,
            MaxRangeNm = 810f,
            SeekerType = "ARH + Terminal Optical",
            IsArh = true,
            FlightProfile = "Ballistic Steep Dive (MaRV)",
            WarheadKg = 600,
            Silhouette = ThreatSilhouetteKind.BallisticAsbm,
            Description = "Medium-range anti-ship ballistic missile with maneuvering reentry vehicle; requires SM-6 SBT.",
            MatchKeywords = new[] { "df-21", "df21", "asbm" },
        },
        new()
        {
            Id = "yj21",
            Name = "YJ-21 Shipborne ASBM",
            NatoCode = "CH-AS-X-13",
            Category = ThreatCategory.HighDiver,
            SpeedMach = 6.50f,
            MaxRangeNm = 800f,
            SeekerType = "ARH (Ka-Band MaRV)",
            IsArh = true,
            FlightProfile = "Hypersonic Steep Dive",
            WarheadKg = 500,
            Silhouette = ThreatSilhouetteKind.BallisticAsbm,
            Description = "Cold-launched hypersonic anti-ship ballistic missile fired from Type 055 cruisers.",
            MatchKeywords = new[] { "yj-21", "yj21" },
        },
        new()
        {
            Id = "kh32",
            Name = "Kh-32 (Kh-22M Upgrade)",
            NatoCode = "AS-4 Kitchen Mod",
            Category = ThreatCategory.HighDiver,
            SpeedMach = 4.00f,
            MaxRangeNm = 320f,
            SeekerType = "ARH (Radar-Inertial)",
            IsArh = true,
            FlightProfile = "High-Altitude (40 km) Steep Dive",
            WarheadKg = 500,
            Silhouette = ThreatSilhouetteKind.BallisticAsbm,
            Description = "High-altitude Mach 4 cruise missile diving steeply onto carrier/destroyer formations.",
            MatchKeywords = new[] { "kh-32", "kh-22", "kitchen" },
        },
        new()
        {
            Id = "zircon",
            Name = "3M22 Zircon",
            NatoCode = "SS-N-33",
            Category = ThreatCategory.HighDiver,
            SpeedMach = 6.00f,
            MaxRangeNm = 540f,
            SeekerType = "ARH (Plasma-Hardened)",
            IsArh = true,
            FlightProfile = "Hypersonic Scramjet High-Dive",
            WarheadKg = 300,
            Silhouette = ThreatSilhouetteKind.BallisticAsbm,
            Description = "Scramjet-powered hypersonic cruise missile with minimal reaction window.",
            MatchKeywords = new[] { "zircon", "3m22", "ss-n-33" },
        },
    };

    public static ThreatProfile ById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var p in All)
            if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
        return null;
    }

    /// <summary>Matches a live in-flight threat to its closest ThreatProfile (by weapon name / seeker / speed).</summary>
    public static ThreatProfile MatchLiveThreat(IThreat threat, float speedMps, float altitudeM)
    {
        if (threat == null) return null;
        string nameHint = "";
        if (threat is Missile m)
            nameHint = $"{m.Name} {m.SeekerType}".ToLowerInvariant();
        else if (threat is Godot.Node n)
            nameHint = $"{n.Name} {threat.SeekerType}".ToLowerInvariant();

        foreach (var p in All)
        {
            foreach (string kw in p.MatchKeywords)
            {
                if (!string.IsNullOrEmpty(kw) && nameHint.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
        }

        // Fallback by seeker & kinematics
        string sk = (threat.SeekerType ?? "").ToLowerInvariant();
        if (altitudeM > 1800f || speedMps > 850f) return ById("df21d");
        if (speedMps >= 340f) return ById("yj18");
        if (sk.Contains("iir") || sk.Contains("ir")) return ById("nsm");
        if (sk.Contains("radar") || sk.Contains("arh") || sk.Contains("rf")) return ById("rgm84d_harpoon");
        return ById("nsm");
    }

    public static ThreatCategory ClassifyCategory(float speedMps, float altitudeM, float verticalVelMps, bool discriminatedDecoy = false)
    {
        if (discriminatedDecoy)
            return ThreatCategory.DroneOrDecoy;
        if (altitudeM > 1800f || speedMps > 850f || verticalVelMps < -180f)
            return ThreatCategory.HighDiver;
        if (speedMps >= ThreatPicture.FastSpeed)
            return ThreatCategory.Supersonic;
        if (speedMps < DroneMaxSpeedMps && altitudeM < DroneMaxAltitudeM)
            return ThreatCategory.DroneOrDecoy;
        return ThreatCategory.Subsonic;
    }

    /// <summary>Classifies a live <see cref="IThreat"/> relative to <paramref name="observer"/> (handling MALD discrimination).</summary>
    public static ThreatCategory ClassifyThreat(IThreat threat, Ship observer = null)
    {
        if (threat == null) return ThreatCategory.Subsonic;
        Vector3 vel = threat.ThreatVelocity;
        bool discriminated = threat is DecoyDrone dd && dd.IsDiscriminatedBy(observer);
        return ClassifyCategory(vel.Length(), threat.ThreatPosition.Y, vel.Y, discriminated);
    }

    /// <summary>
    /// Threat-Cost WTA priority score: `(1 / TTI) * ThreatSeverityWeight`, ranking fast/high-value
    /// supersonic AShMs and ASBMs ahead of slow OWA drones or discriminated decoys.
    /// </summary>
    public static float ThreatPriorityScore(IThreat threat, Ship ship)
    {
        if (threat == null || !threat.ThreatAlive || ship == null || !GodotObject.IsInstanceValid(ship))
            return 0f;
        float tti = Mathf.Max(FireControlChannels.EstimateThreatTti(ship, threat), 0.5f);
        var cat = ClassifyThreat(threat, ship);
        return (1f / tti) * ThreatSeverityWeight(cat);
    }
}
