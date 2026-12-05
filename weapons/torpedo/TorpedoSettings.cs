using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Torpedo;

/// <summary>
/// Tuning parameters for heavyweight / lightweight homing torpedoes (Tuning screen: res://weapons/torpedo/mk48_settings.tres).
/// </summary>
[GlobalClass]
public partial class TorpedoSettings : Resource
{
    public const string DefaultPath = "res://weapons/torpedo/mk48_settings.tres";

    [Export] public string DisplayName = "Mk 48 Mod 7 ADCAP";
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/weapons/mk48/mk48.gltf";
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/mk48_warhead.tres";

    [ExportGroup("Kinematics")]
    [Export(PropertyHint.Range, "15,75,1")] public float CruiseSpeedKnots = 40f;
    [Export(PropertyHint.Range, "20,80,1")] public float AttackSpeedKnots = 55f;
    [Export(PropertyHint.Range, "2000,60000,500")] public float MaxRangeMeters = 38000f;
    [Export(PropertyHint.Range, "5,45,1")] public float TurnRateDegPerSec = 18f;
    [Export(PropertyHint.Range, "2,25,0.5")] public float DepthRateMetersPerSec = 8f;

    [ExportGroup("Acoustic Homing")]
    [Export(PropertyHint.Range, "500,10000,100")] public float SeekerRangeMeters = 3800f;
    [Export(PropertyHint.Range, "20,120,2")] public float SeekerConeDeg = 70f;
    [Export(PropertyHint.Range, "5,180,5")] public float TubeReloadSeconds = 25f;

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
                    ? ResourceLoader.Load<WarheadSettings>(WarheadFile)
                    : null;
            }
            return _warhead;
        }
    }

    private static TorpedoSettings _default;
    public static TorpedoSettings Load(string path = DefaultPath)
    {
        if (path == DefaultPath && _default != null) return _default;
        var res = !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path)
            ? ResourceLoader.Load<TorpedoSettings>(path)
            : new TorpedoSettings();
        if (path == DefaultPath) _default = res;
        return res;
    }
}
