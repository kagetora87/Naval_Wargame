using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Mines;

/// <summary>Naval sea-mine warhead and actuation modality.</summary>
public enum MineKind
{
    /// <summary>Bottom/moored magnetic-acoustic-pressure mine detonating under a passing hull via Blasts.Report.</summary>
    Influence,
    /// <summary>Moored deep acoustic CAPTOR mine releasing a homing torpedo when a qualifying target transits its sensor cone.</summary>
    Captor,
}

/// <summary>
/// Configurable naval sea-mine &amp; Mine Countermeasures (MCM) sweep settings.
/// Files: `res://weapons/mines/influence_mine.tres` and `res://weapons/mines/captor_mine.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class MineSettings : Resource, IReadout
{
    public const string InfluencePath = "res://weapons/mines/influence_mine.tres";
    public const string CaptorPath = "res://weapons/mines/captor_mine.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Naval Mine · Influence";

    [ExportGroup("Mine Classification & Discrimination")]
    /// <summary>Mine actuation modality (Influence keel breach vs Captor torpedo release).</summary>
    [Export] public MineKind Kind = MineKind.Influence;

    /// <summary>Minimum ship displacement required to actuate the mine fuse, ignoring small fishing trawlers (t). Estimate (500 t).</summary>
    [Export(PropertyHint.Range, "50,15000,50")] public float MinShipDisplacementTons = 500f;

    /// <summary>Ship-count delay setting: number of qualifying ships allowed to pass before the mine arms and fires (count). Estimate (0 = first ship).</summary>
    [Export(PropertyHint.Range, "0,10,1")] public int ShipCountSetting = 0;

    [ExportGroup("Actuation & Payload")]
    /// <summary>Horizontal magnetic/acoustic/pressure detonation radius for Influence mines (m). Estimate (65 m).</summary>
    [Export(PropertyHint.Range, "15,250,5")] public float InfluenceRadiusM = 65f;

    /// <summary>Horizontal acoustic detection and torpedo-release range for CAPTOR mines (m). Estimate (1200 m).</summary>
    [Export(PropertyHint.Range, "200,5000,50")] public float AcousticTriggerRangeM = 1200f;

    /// <summary>Underwater keel-breach warhead strength in explosion units for Blasts.Report (x). Estimate (1.6).</summary>
    [Export(PropertyHint.Range, "0.2,6.0,0.1")] public float WarheadExplosionUnits = 1.6f;

    [ExportGroup("LCS-2 MCM Q-Route Sweeping")]
    /// <summary>Width of the cleared Q-route corridor neutralized by an active MCM sweep (m). Estimate (280 m).</summary>
    [Export(PropertyHint.Range, "60,800,20")] public float SweepCorridorWidthM = 280f;

    /// <summary>Minimum ship speed for effective towed MCM sweep gear operation (kn). Estimate (6 kn).</summary>
    [Export(PropertyHint.Range, "2,12,0.5")] public float SweepMinSpeedKn = 6f;

    /// <summary>Maximum ship speed before MCM sweep gear loses sonar/wire effectiveness (kn). Estimate (10 kn).</summary>
    [Export(PropertyHint.Range, "6,20,0.5")] public float SweepMaxSpeedKn = 10f;

    /// <summary>Probability of neutralizing a mine inside an active MCM sweep corridor (0-1). Estimate (1.0).</summary>
    [Export(PropertyHint.Range, "0.1,1.0,0.05")] public float SweepNeutralizeProb = 1.0f;

    public static MineSettings CreateDefaultInfluence() => new()
    {
        DisplayName = "Influence Mine · Mk 62/65 Quickstrike",
        Kind = MineKind.Influence,
        MinShipDisplacementTons = 500f,
        ShipCountSetting = 0,
        InfluenceRadiusM = 65f,
        AcousticTriggerRangeM = 1200f,
        WarheadExplosionUnits = 1.6f,
        SweepCorridorWidthM = 280f,
        SweepMinSpeedKn = 6f,
        SweepMaxSpeedKn = 10f,
        SweepNeutralizeProb = 1.0f,
    };

    public static MineSettings CreateDefaultCaptor() => new()
    {
        DisplayName = "CAPTOR Mine · Mk 60 Encapsulated Torpedo",
        Kind = MineKind.Captor,
        MinShipDisplacementTons = 1200f,
        ShipCountSetting = 0,
        InfluenceRadiusM = 65f,
        AcousticTriggerRangeM = 1200f,
        WarheadExplosionUnits = 1.2f,
        SweepCorridorWidthM = 240f,
        SweepMinSpeedKn = 6f,
        SweepMaxSpeedKn = 10f,
        SweepNeutralizeProb = 1.0f,
    };

    private static MineSettings _influenceCache;
    private static MineSettings _captorCache;

    public static MineSettings LoadInfluence()
    {
        if (_influenceCache != null && IsInstanceValid(_influenceCache)) return _influenceCache;
        var loaded = ResourceLoader.Exists(InfluencePath) ? ResourceLoader.Load<MineSettings>(InfluencePath) : null;
        _influenceCache = loaded ?? CreateDefaultInfluence();
        return _influenceCache;
    }

    public static MineSettings LoadCaptor()
    {
        if (_captorCache != null && IsInstanceValid(_captorCache)) return _captorCache;
        var loaded = ResourceLoader.Exists(CaptorPath) ? ResourceLoader.Load<MineSettings>(CaptorPath) : null;
        _captorCache = loaded ?? CreateDefaultCaptor();
        return _captorCache;
    }

    public string Readout()
    {
        string trigger = Kind == MineKind.Captor
            ? $"acoustic release ≤ {AcousticTriggerRangeM:0} m (homing torpedo)"
            : $"influence breach ≤ {InfluenceRadiusM:0} m ({WarheadExplosionUnits:0.0} blast units)";
        return
            $"{DisplayName} ({Kind}): {trigger}.\n" +
            $"Discrimination: min displacement ≥ {MinShipDisplacementTons:0} t · ship-count delay {ShipCountSetting} pass(es).\n" +
            $"MCM sweep: {SweepMinSpeedKn:0}–{SweepMaxSpeedKn:0} kn, Q-route swath {SweepCorridorWidthM:0} m, p={SweepNeutralizeProb * 100f:0}%.";
    }
}
