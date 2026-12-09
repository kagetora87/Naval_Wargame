using Godot;

namespace NavalWargame.Ships;

/// <summary>
/// Look of a ship whose keel snaps under an under-keel blast (heavy torpedo): midships lifts and hogs, drops back,
/// whips, then sags into a broken-back V that deepens as it floods. Graphics only. Values are for a 140 m frigate;
/// lift, angles and depths scale by 140/L, frequencies and late times as the spec says
/// (docs/specs/keel_break_design_spec.md). Shared file: res://ships/keel_break_settings.tres.
/// </summary>
[GlobalClass]
public partial class KeelBreakSettings : Resource
{
    /// <summary>Show the keel break when a heavy under-keel blast hits a surface ship.</summary>
    [Export] public bool Enabled = true;
    /// <summary>Hull length the values below are written for (m).</summary>
    [Export(PropertyHint.Range, "50,300,1")] public float RefLength = 140f;

    [ExportGroup("Lift and hog")]
    /// <summary>Instant upward jolt of the whole hull at the shock (m).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float ShockJolt = 0.2f;
    /// <summary>Peak lift of midships above its waterline (m).</summary>
    [Export(PropertyHint.Range, "0,8,0.1")] public float PeakLift = 3f;
    /// <summary>Smallest and largest peak lift after scaling by ship length (m).</summary>
    [Export(PropertyHint.Range, "0,8,0.1")] public float LiftMin = 1.5f;
    [Export(PropertyHint.Range, "0,8,0.1")] public float LiftMax = 4.5f;
    /// <summary>Hog angle of each half at the peak, ends down (deg).</summary>
    [Export(PropertyHint.Range, "0,8,0.1")] public float HogDeg = 3.5f;
    /// <summary>Seconds from the blast to the peak lift.</summary>
    [Export(PropertyHint.Range, "0.1,2,0.05")] public float TimeToPeak = 0.6f;
    /// <summary>Seconds the hull hangs at the peak.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float Hang = 0.3f;
    /// <summary>Seconds of the fall from the peak to the lowest point of the slam.</summary>
    [Export(PropertyHint.Range, "0.2,3,0.05")] public float DropTime = 0.7f;
    /// <summary>How far midships overshoots below its waterline at the slam (m).</summary>
    [Export(PropertyHint.Range, "0,5,0.1")] public float Overshoot = 1.5f;

    [ExportGroup("Whip")]
    /// <summary>Hull whipping frequency times hull length (Hz m): 200 gives 1.4 Hz on a 140 m hull.</summary>
    [Export(PropertyHint.Range, "50,500,5")] public float WhipHzLength = 200f;
    /// <summary>Lowest and highest whipping frequency (Hz).</summary>
    [Export(PropertyHint.Range, "0.2,4,0.05")] public float WhipHzMin = 0.8f;
    [Export(PropertyHint.Range, "0.2,4,0.05")] public float WhipHzMax = 2f;
    /// <summary>Whipping amplitude of each half after the slam (deg).</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float WhipDeg = 0.8f;
    /// <summary>Seconds for the whipping to fall to a third (time constant).</summary>
    [Export(PropertyHint.Range, "0.1,3,0.05")] public float WhipTau = 0.8f;

    [ExportGroup("Broken back")]
    /// <summary>Sag angle of each half right after the slam (deg).</summary>
    [Export(PropertyHint.Range, "0,10,0.1")] public float FirstSagDeg = 3f;
    /// <summary>Sag angle of each half once flooded (deg).</summary>
    [Export(PropertyHint.Range, "0,25,0.1")] public float LateSagDeg = 10f;
    /// <summary>Seconds from the slam to the full late sag (ease-in).</summary>
    [Export(PropertyHint.Range, "1,180,1")] public float LateSagTime = 35f;
    /// <summary>Final depth of the break below its waterline (m): about the main deck going awash.</summary>
    [Export(PropertyHint.Range, "0,15,0.1")] public float SettleDepth = 5.5f;
    /// <summary>Hulls longer than this only lift, hog and whip: the late sag and settle fade out up to 1.4 times this
    /// length (m). A 260 m LHA barely creases from one hit.</summary>
    [Export(PropertyHint.Range, "80,400,5")] public float BreakMaxLength = 200f;
    /// <summary>Roll the hull takes after the slam (deg).</summary>
    [Export(PropertyHint.Range, "0,15,0.1")] public float RollDeg = 4f;
    /// <summary>Yaw of each half after the slam, so the V is not a clean hinge (deg).</summary>
    [Export(PropertyHint.Range, "0,5,0.1")] public float YawDeg = 1.5f;
    /// <summary>How much the two halves differ in angle (0-1).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float Asymmetry = 0.25f;
    /// <summary>Length of the bend zone at the break (m): short, so it reads as a kink, not rubber. Also the spacing of
    /// the keel stations the meshes are skinned to (a change applies to the next ship prepared).</summary>
    [Export(PropertyHint.Range, "0.5,20,0.5")] public float BlendLength = 5f;

    [ExportGroup("Water")]
    /// <summary>Length of the midships span that sheds water and throws slam spray, as a fraction of hull length (0-1).</summary>
    [Export(PropertyHint.Range, "0.05,0.6,0.01")] public float SpanFraction = 0.27f;
    /// <summary>Height of the slam spray fans (m).</summary>
    [Export(PropertyHint.Range, "0,40,1")] public float SlamHeight = 20f;
    /// <summary>Radius of the foam boil at the break (m).</summary>
    [Export(PropertyHint.Range, "0,60,1")] public float BoilRadius = 18f;
    /// <summary>Seconds the break keeps boiling and venting.</summary>
    [Export(PropertyHint.Range, "0,180,1")] public float BoilTime = 60f;


    [ExportGroup("Tears")]
    /// <summary>Tear torn open in both hull sides at the break.</summary>
    [Export] public bool Tears = true;
    /// <summary>Width of each tear on a 140 m hull (m); scales with the square root of length.</summary>
    [Export(PropertyHint.Range, "0.5,6,0.1")] public float TearWidth = 2.4f;
    /// <summary>Height of a tear over its width (ratio).</summary>
    [Export(PropertyHint.Range, "1,5,0.1")] public float TearAspect = 2.6f;

    private static KeelBreakSettings _shared;
    public static KeelBreakSettings Shared => _shared ??=
        ResourceLoader.Exists(Path) ? GD.Load<KeelBreakSettings>(Path) : new KeelBreakSettings();
    public const string Path = "res://ships/keel_break_settings.tres";
}
