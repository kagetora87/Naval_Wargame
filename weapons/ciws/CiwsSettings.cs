using Godot;

namespace NavalWargame.Weapons.Ciws;

/// <summary>
/// Tuning parameters for Mk 15 Phalanx CIWS Block 1B (Tuning screen: res://weapons/ciws/ciws_phalanx_1b.tres).
/// Autonomous Ku-band closed-loop radar + Block 1B FLIR/EO-IR terminal defense (does NOT feed TrackFiles TQ or Link 16).
/// </summary>
[GlobalClass]
public partial class CiwsSettings : Resource
{
    public const string DefaultPath = "res://weapons/ciws/ciws_phalanx_1b.tres";

    [Export] public string DisplayName = "Mk 15 Phalanx CIWS Block 1B";
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/weapons/ciws/phalanx_block1b.gltf";
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string FireSoundPath = "res://assets/audio/weapons/ciws_fire.mp3";

    [ExportGroup("Rotary Cannon")]
    /// <summary>Cyclic firing rate (rounds per minute). Phalanx Block 1B = 4,500 rpm; Type 1130 = 10,000 rpm.</summary>
    [Export(PropertyHint.Range, "1500,12000,100")] public float RoundsPerMinute = 4500f;
    /// <summary>Linkless drum magazine capacity (rounds). Block 1B = 1,550 rounds.</summary>
    [Export(PropertyHint.Range, "500,3000,50")] public int MagazineCapacity = 1550;
    /// <summary>Mk 244 ELC tungsten APDS muzzle velocity (m/s). Real-world ~1,113 m/s.</summary>
    [Export(PropertyHint.Range, "800,1400,10")] public float MuzzleVelocity = 1113f;
    /// <summary>Standard burst duration per engagement evaluation (s).</summary>
    [Export(PropertyHint.Range, "0.5,4.0,0.1")] public float BurstDuration = 1.6f;

    [ExportGroup("Autonomous Ku-Band Radar & FLIR")]
    /// <summary>Default maximum firing range (m). 1.0 nm = 1,852 m.</summary>
    [Export(PropertyHint.Range, "500,3500,50")] public float MaxFireRange = 1852f;
    /// <summary>Minimum engagement range (m).</summary>
    [Export(PropertyHint.Range, "50,500,10")] public float MinFireRange = 120f;
    /// <summary>Autonomous Ku-band search/track radar acquisition range (m). Local only — no TQ/Link 16.</summary>
    [Export(PropertyHint.Range, "2000,10000,250")] public float LocalRadarRange = 5500f;
    /// <summary>Block 1B stabilized FLIR/EO-IR passive optical track range (m). Excels on low/slow fliers &amp; surface craft.</summary>
    [Export(PropertyHint.Range, "1500,8000,250")] public float LocalFlirRange = 4500f;

    [ExportGroup("Mount Kinematics")]
    /// <summary>Azimuth train slew rate (deg/s). Real Phalanx ~115 deg/s.</summary>
    [Export(PropertyHint.Range, "30,180,5")] public float TrainRateDeg = 115f;
    /// <summary>Elevation slew rate (deg/s). Real Phalanx ~86 deg/s.</summary>
    [Export(PropertyHint.Range, "30,150,5")] public float ElevRateDeg = 86f;
    [Export(PropertyHint.Range, "-35,0,1")] public float MinElevDeg = -25f;
    [Export(PropertyHint.Range, "60,89,1")] public float MaxElevDeg = 85f;

    [ExportGroup("Engagement Pk (Per Burst)")]
    /// <summary>Probability of kill per burst against subsonic ASCMs (~0.75-0.82).</summary>
    [Export(PropertyHint.Range, "0.1,0.99,0.01")] public float PkSubsonicAscm = 0.78f;
    /// <summary>Probability of kill per burst against supersonic ASCMs (compressed 1 nm reaction window, ~0.30-0.40).</summary>
    [Export(PropertyHint.Range, "0.05,0.95,0.01")] public float PkSupersonicAscm = 0.35f;
    /// <summary>Probability of kill per burst against low, slow fliers (helicopters, UAVs, slow aircraft — Block 1B FLIR).</summary>
    [Export(PropertyHint.Range, "0.2,0.99,0.01")] public float PkLowSlowFlier = 0.90f;

    private static CiwsSettings _default;
    public static CiwsSettings Load(string path = DefaultPath)
    {
        if (path == DefaultPath && _default != null) return _default;
        var res = !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path)
            ? ResourceLoader.Load<CiwsSettings>(path)
            : new CiwsSettings();
        if (path == DefaultPath) _default = res;
        return res;
    }
}
