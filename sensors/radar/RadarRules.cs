using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Radar;

/// <summary>
/// Radar detection and track files, kept at game level and separate from every weapon (nothing here aims or fires).
/// Each radar scan works out a return strength for every contact in reach: dB above the detection threshold, from the
/// radar's power and antenna gain, the contact's radar cross-section and aspect, the range (fourth power), the weather,
/// sea clutter on low targets, jamming and the radar's own losses; the horizon and land cut it off. The return gives a
/// chance of detection on that scan; detections open and update track files, held per side, whose quality follows the
/// return strength. File: `res://sensors/radar/radar_rules.tres` (Tuning screen, F1). Every value is a neutral
/// placeholder for the designer to fill in.
/// </summary>
[GlobalClass]
public partial class RadarRules : Resource, IReadout
{
    public const string Path = "res://sensors/radar/radar_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Radar · Track files";
    /// <summary>Turns radar detection on or off (off: no scans, no new tracks; existing tracks coast and drop).</summary>
    [Export] public bool Enabled = true;

    [ExportGroup("Reference radar")]
    /// <summary>Transmitter power of the reference radar (kW). Other radars gain 10 dB of return for each 10 x more power.
    /// Placeholder.</summary>
    [Export] public float ReferencePower = 100f;
    /// <summary>Antenna gain of the reference radar (dB). Each dB more gain gives 2 dB more return (send and receive).
    /// Placeholder.</summary>
    [Export] public float ReferenceGain = 30f;
    /// <summary>Radar cross-section of the reference target (m^2). Placeholder.</summary>
    [Export] public float ReferenceCrossSection = 1000f;
    /// <summary>Range (km) at which the reference radar's return from the reference target is exactly at the detection
    /// threshold (0 dB, half the scans detect it). Placeholder.</summary>
    [Export] public float ReferenceRange = 40f;
    /// <summary>Return above the threshold (dB) that gives a 90 % chance of detection per scan; the same distance below
    /// gives 10 %. Larger = targets flicker in and out over a wider band of range. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,20,0.5")] public float Fluctuation = 4f;

    [ExportGroup("Track files")]
    /// <summary>Detections needed within the confirm window to make a new track firm. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,10,1")] public int ConfirmHits = 3;
    /// <summary>Seconds within which those detections must come. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,120,1")] public float ConfirmWindow = 15f;
    /// <summary>Seconds without a detection after which a tentative track (never firm) is dropped. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,120,1")] public float TentativeDropAfter = 12f;
    /// <summary>Seconds without a detection after which a firm track starts coasting (dead reckoning). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,120,1")] public float CoastAfter = 8f;
    /// <summary>Seconds without a detection after which a track is dropped. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,600,1")] public float DropAfter = 40f;

    [ExportGroup("Track quality")]
    /// <summary>Return above the threshold (dB) at which one detection is worth full quality (1); 0 dB is worth 0.1.
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "1,60,1")] public float QualityFullAt = 20f;
    /// <summary>How fast quality follows each new detection (0-1): 1 = the latest detection alone. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,1,0.05")] public float QualitySmoothing = 0.35f;
    /// <summary>Quality lost per second while a track coasts (1/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.005")] public float QualityDecay = 0.02f;
    /// <summary>How far the track's position moves toward each new detection (0-1); the velocity follows the same
    /// filter. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,1,0.05")] public float PositionSmoothing = 0.5f;
    /// <summary>Shortest gap between two detections (s) used to start a new track's velocity straight from those two
    /// points, so fast contacts (290 m/s missiles) are followed at once instead of lagging for many scans. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05")] public float VelocityStartGap = 0.35f;
    /// <summary>Smallest time step (s) the velocity filter divides by: stops several radars reporting the same contact
    /// a split second apart from blowing the velocity estimate up. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.1,10,0.1")] public float VelocityMinStep = 1.5f;
    /// <summary>Growth of a coasting track's position error (m/s): how far the contact may have manoeuvred.
    /// Placeholder.</summary>
    [Export] public float CoastErrorGrowth = 10f;
    /// <summary>Quality (0-1) at which a track is classified: surface or air, and small, medium or large. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float ClassifyQuality = 0.5f;
    /// <summary>A track higher than this is classed as air (m). Placeholder.</summary>
    [Export] public float AirAboveHeight = 30f;
    /// <summary>A track faster than this is classed as air, whatever its height (m/s); sea-skimmers. Placeholder.</summary>
    [Export] public float AirAboveSpeed = 60f;
    /// <summary>Cross-section below which a classified track is called small (m^2). Placeholder.</summary>
    [Export] public float SmallBelow = 100f;
    /// <summary>Cross-section above which a classified track is called large (m^2). Placeholder.</summary>
    [Export] public float LargeAbove = 3000f;

    [ExportGroup("Fog of war")]
    /// <summary>Firm radar tracks show enemy ships under the fog of war, in place of the fog of war's own radar range
    /// (lookouts and infrared stay as they are). Off: radar tracks are kept but change nothing on screen.</summary>
    [Export] public bool FogUsesTracks;
    /// <summary>Lowest track quality that shows a ship under the fog of war (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float FogMinQuality;

    private static RadarRules _loaded;

    public static RadarRules Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as RadarRules : null;
        return _loaded ??= new RadarRules();
    }

    /// <summary>Chance (0-1) that one scan detects a return this many dB above the threshold.</summary>
    public float Chance(float marginDb) => 1f / (1f + Mathf.Exp(-marginDb * Mathf.Log(9f) / Mathf.Max(Fluctuation, 0.1f)));

    /// <summary>Quality (0.1-1) one detection at this return is worth.</summary>
    public float QualityOf(float marginDb) => Mathf.Clamp(0.1f + 0.9f * marginDb / Mathf.Max(QualityFullAt, 0.1f), 0.1f, 1f);

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"Radar is {(Enabled ? "on" : "off")}. The reference radar ({ReferencePower:0.#} kW, {ReferenceGain:0.#} dB) sees a {ReferenceCrossSection:0.#} m² target at the threshold at {ReferenceRange:0.#} km.\n");
        sb.Append("Return = 10·log(power / ref) + 2·(gain − ref) + 10·log(cross-section / ref) + 40·log(ref range / range) − weather − sea clutter − jamming − radar losses.\n");
        sb.Append("\nChance of detection per scan by return:\n  ");
        foreach (float m in new[] { -12f, -8f, -4f, -2f, 0f, 2f, 4f, 8f, 12f })
            sb.Append($"{m:+0;-0;0} dB {Chance(m) * 100f:0}%   ");
        sb.Append($"\n\nA track is firm after {ConfirmHits} detections within {ConfirmWindow:0} s; tentative tracks drop after {TentativeDropAfter:0} s without one;\nfirm tracks coast after {CoastAfter:0} s and drop after {DropAfter:0} s. One detection is worth quality 0.1 at 0 dB, 1 at {QualityFullAt:0} dB.\n");
        sb.Append($"Classified at quality {ClassifyQuality:0.00}: air above {AirAboveHeight:0} m or faster than {AirAboveSpeed:0} m/s; small below {SmallBelow:0} m², large above {LargeAbove:0} m².\n");
        sb.Append(FogUsesTracks ? $"Fog of war: firm tracks of quality {FogMinQuality:0.00} or more show enemy ships (in place of the fog's own radar range).\n" : "Fog of war: not linked (the fog keeps its own radar range).\n");
        sb.Append('\n').Append(TrackFiles.Readout());
        return sb.ToString().TrimEnd();
    }

    internal static string Km(float m) => m >= float.MaxValue * 0.5f ? "no limit" : (m / 1000f).ToString("0.#");
}
