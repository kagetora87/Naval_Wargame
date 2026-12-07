using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Sm6;

/// <summary>Target engagement mode for DDG-51 Aegis SM-6 VLS batteries.</summary>
public enum Sm6TargetMode
{
    /// <summary>Engage both incoming ASCMs (cruise missiles) and ASBMs (ballistic/high-diving threats) plus hostile aircraft.</summary>
    AutoAllAir = 0,
    /// <summary>Engage low-flying / supersonic Anti-Ship Cruise Missiles only.</summary>
    AscmOnly = 1,
    /// <summary>Sea-Based Terminal (SBT): prioritize high-altitude / high-speed Anti-Ship Ballistic Missiles.</summary>
    AsbmSbtOnly = 2,
    /// <summary>Weapons tight: Aegis will not auto-fire SM-6 (manual fire only).</summary>
    HoldFire = 3,
}

/// <summary>SM-6 Block variant identifier.</summary>
public enum Sm6BlockVariant
{
    /// <summary>RIM-174A Block I/IA: Extended-Range AAW (ASCM, aircraft, OTH NIFC-CA) + Dual-mode ARH/SARH.</summary>
    BlockIA = 0,
    /// <summary>RIM-174B Dual I (Sea-Based Terminal): enhanced terminal BMD / ASBM intercept processor + ASCM.</summary>
    DualISbt = 1,
    /// <summary>Block IB (21-inch enlarged second stage): hypersonic/long-range multi-role (future variant).</summary>
    BlockIB = 2,
}

/// <summary>
/// Tuning parameters for RIM-174 Standard ERAM (SM-6) variants (Tuning screen: res://weapons/sm6/*.tres).
/// Real-world reference data:
///   - Length 6.55 m, upper stage 13.5" (0.343 m), Mk 72 TVC booster 21" (0.533 m)
///   - Mk 72 booster burn ~6.0 s, TVC pitch-over begins at ~45-70 m altitude (1.2-1.8 s after VLS exit)
///   - Mk 104 Dual-Thrust Rocket Motor sustains Mach 3.5 (~1190 m/s) up to 34 km ceiling, 240+ km range
///   - Midcourse INS/Aegis datalink (CEC/NIFC-CA) + terminal AIM-120C-derived Active Radar Homing (ARH) / SARH
/// </summary>
[GlobalClass]
public partial class Sm6Settings : Resource
{
    public const string DefaultPath = "res://weapons/sm6/sm6_block1a.tres";
    public const string DualISbtPath = "res://weapons/sm6/sm6_dual1_sbt.tres";

    [Export] public string DisplayName = "SM-6 Block IA (RIM-174A)";
    [Export] public string ShortName = "SM-6 Blk IA";
    [Export] public Sm6BlockVariant Variant = Sm6BlockVariant.BlockIA;
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/weapons/sm6/sm6.gltf";
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/sm6_warhead.tres";

    [ExportGroup("Mk 72 Booster & Pitch-Over")]
    /// <summary>True for single-stage VLS SAMs (e.g. HHQ-16B) that do not drop a separate booster stage.</summary>
    [Export] public bool SingleStage = false;
    /// <summary>Mk 72 solid rocket booster burn duration (s). Real-world ~6.0 s.</summary>
    [Export(PropertyHint.Range, "2,12,0.2")] public float BoosterBurnTime = 6.0f;
    /// <summary>Time after VLS exit before Mk 72 tumbles away after burnout (s).</summary>
    [Export(PropertyHint.Range, "2,14,0.2")] public float BoosterSepTime = 6.3f;
    /// <summary>Vertical climb altitude above VLS deck before Mk 72 TVC begins pitching over onto intercept (m). Real-world ~50-80 m.</summary>
    [Export(PropertyHint.Range, "20,250,5")] public float PitchOverAltitude = 60f;
    /// <summary>Initial vertical launch acceleration out of Mk 41 VLS cell (m/s^2).</summary>
    [Export(PropertyHint.Range, "60,300,5")] public float BoosterAccel = 145f;

    [ExportGroup("Mk 104 DTRM & Kinematics")]
    /// <summary>Maximum sustained speed (m/s). Mach 3.5 = ~1190 m/s.</summary>
    [Export(PropertyHint.Range, "600,1800,10")] public float MaxSpeed = 1190f;
    /// <summary>Mk 104 sustainer acceleration (m/s^2).</summary>
    [Export(PropertyHint.Range, "20,160,5")] public float SustainerAccel = 75f;
    /// <summary>Maximum lateral maneuver load factor (g). SM-6 pulls ~30-35 g for agile ASCM/ASBM endgame.</summary>
    [Export(PropertyHint.Range, "10,50,1")] public float MaxG = 35f;
    /// <summary>Maximum intercept range (m). Real-world > 240 km.</summary>
    [Export(PropertyHint.Range, "20000,450000,5000")] public float MaxRange = 240000f;
    /// <summary>Minimum safe intercept range (m).</summary>
    [Export(PropertyHint.Range, "500,8000,250")] public float MinRange = 2500f;
    /// <summary>Flight ceiling (m). Real-world > 34,000 m.</summary>
    [Export(PropertyHint.Range, "15000,50000,1000")] public float MaxAltitude = 34000f;

    [ExportGroup("Guidance & Seeker")]
    /// <summary>Unified countermeasure seeker family (ActiveRf for SM-6 terminal ARH, SemiActiveRf in SARH mode).</summary>
    [Export] public Ew.SeekerType SeekerProfile = Ew.SeekerType.ActiveRf;
    /// <summary>Seeker ECCM grade (0-1) for SM-6 AIM-120-derived digital active radar seeker. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float EccmGrade = 0.75f;
    /// <summary>Active Radar Homing (ARH) seeker acquisition range (m).</summary>
    [Export(PropertyHint.Range, "5000,60000,1000")] public float ActiveSeekerRange = 28000f;
    /// <summary>Single-round hit probability against subsonic/supersonic ASCMs.</summary>
    [Export(PropertyHint.Range, "0.3,0.99,0.01")] public float PkAscm = 0.90f;
    /// <summary>Single-round hit probability against high-speed terminal ASBMs (higher on Dual I SBT).</summary>
    [Export(PropertyHint.Range, "0.2,0.99,0.01")] public float PkAsbm = 0.72f;
    /// <summary>Salvo ripple interval between consecutive Mk 41 VLS cells (s).</summary>
    [Export(PropertyHint.Range, "0.2,4.0,0.1")] public float SalvoInterval = 1.0f;
    /// <summary>Proximity blast-fragmentation fuze lethal radius (m).</summary>
    [Export(PropertyHint.Range, "8,60,2")] public float ProximityFuzeRadius = 24f;

    private WarheadSettings _warhead;
    private string _warheadPath;
    public WarheadSettings Warhead
    {
        get
        {
            if (WarheadFile != _warheadPath)
            {
                _warheadPath = WarheadFile;
                _warhead = !string.IsNullOrEmpty(WarheadFile) && ResourceLoader.Exists(WarheadFile)
                    ? ResourceLoader.Load<WarheadSettings>(WarheadFile) : null;
            }
            return _warhead;
        }
    }

    private static Sm6Settings _default;
    public static Sm6Settings Load(string path = DefaultPath)
    {
        if (path == DefaultPath && _default != null) return _default;
        var res = !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path)
            ? ResourceLoader.Load<Sm6Settings>(path)
            : new Sm6Settings();
        if (path == DefaultPath) _default = res;
        return res;
    }
}
