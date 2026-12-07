using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons;

/// <summary>
/// Tuning parameters for slewable short-range point-defence missile systems (RIM-116 SeaRAM, HHQ-10 / FL-3000N).
/// Edited on the F1 Tuning screen via `res://weapons/hhq10_settings.tres` (or custom `.tres`).
/// </summary>
[GlobalClass]
public partial class PointDefenceSettings : Resource
{
    public const string Hhq10Path = "res://weapons/hhq10_settings.tres";

    [Export] public string DisplayName = "HHQ-10 (FL-3000N · 24-Cell Point-Defence SAM)";
    [Export] public string ShortName = "HHQ-10";
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/weapons/hhq10/hhq10.gltf";
    [Export] public string FinPrefix = "HHQ10_Fin_";
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/hhq10_warhead.tres";

    [ExportGroup("Launcher & Engagement")]
    /// <summary>Fallback cell count when the ship model uses a single muzzle empty (e.g. Type 054B HHQ10_Muzzle).</summary>
    [Export(PropertyHint.Range, "4,32,1")] public int CellCount = 24;
    /// <summary>Minimum engagement range (m). Real-world HHQ-10 ~500 m.</summary>
    [Export(PropertyHint.Range, "100,2000,50")] public float MinRange = 500f;
    /// <summary>Maximum engagement range (m). Real-world HHQ-10 ~6 km vs sea-skimming ASCMs, up to 9 km vs aircraft.</summary>
    [Export(PropertyHint.Range, "2000,15000,250")] public float MaxRange = 6500f;
    /// <summary>Single-round Pk against subsonic threats.</summary>
    [Export(PropertyHint.Range, "0.2,0.99,0.01")] public float PkSlow = 0.92f;
    /// <summary>Single-round Pk against supersonic threats.</summary>
    [Export(PropertyHint.Range, "0.2,0.99,0.01")] public float PkFast = 0.78f;
    /// <summary>Ripple interval between consecutive rounds in a salvo (s).</summary>
    [Export(PropertyHint.Range, "0.15,2.0,0.05")] public float SalvoInterval = 0.4f;

    [ExportGroup("Missile Kinematics")]
    /// <summary>Model length (m). Real HHQ-10 = 2.00 m.</summary>
    [Export(PropertyHint.Range, "1.0,5.0,0.05")] public float MissileLength = 2.00f;
    /// <summary>Length held inside the launcher tube before clearing the muzzle (m).</summary>
    [Export(PropertyHint.Range, "0.8,4.0,0.05")] public float TubeHolds = 1.90f;
    /// <summary>Solid rocket motor burn duration (s).</summary>
    [Export(PropertyHint.Range, "0.5,5.0,0.1")] public float BurnTime = 1.8f;
    /// <summary>Booster acceleration (m/s^2).</summary>
    [Export(PropertyHint.Range, "150,700,10")] public float BoostAccel = 470f;
    /// <summary>Maximum flight speed (m/s). HHQ-10 ~Mach 2.5 (~850 m/s).</summary>
    [Export(PropertyHint.Range, "400,1200,10")] public float MaxSpeed = 850f;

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

    public static PointDefenceSettings Load(string path = Hhq10Path) =>
        !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path)
            ? ResourceLoader.Load<PointDefenceSettings>(path)
            : new PointDefenceSettings();
}
