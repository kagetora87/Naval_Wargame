using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World;

namespace NavalWargame.Weapons;

/// <summary>
/// Designer-edited numbers for the Naval Strike Missile: open `res://weapons/nsm_settings.tres` in the FileSystem
/// dock or edit live on the Tuning screen (F1). Values shipped are placeholders unless noted.
/// </summary>
[GlobalClass]
public partial class NsmSettings : Resource, IReadout
{
    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "NSM · Missile & seeker";
    /// <summary>Seeker-type hook: free text. Decoys fool the missile only when this text is on their list
    /// (e.g. <see cref="ChaffSettings.AffectedSeekerTypes"/>). Placeholder "NSM" until the real type is entered.</summary>
    [Export] public string SeekerType = "NSM";
    /// <summary>Distance flown (m) after which the fuel is gone: a missile that has lost its target (decoyed, or
    /// target gone) noses over into the sea here. Published (> 185 km).</summary>
    [Export] public float MaxRange = 185000f;
    /// <summary>The seeker switches on when the missile comes within this distance (m) of where the target is
    /// expected to be. Until then it flies to that point blind and no decoy can lure it. 0 = always on.
    /// Placeholder.</summary>
    [Export] public float SeekerOnDistance = 15000f;
    /// <summary>Full width (deg) of the cone ahead of the nose that the seeker sees. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,180,1")] public float SeekerConeWidth = 40f;
    /// <summary>Furthest distance (m) at which the passive IR seeker sees a reference ship in clear weather.
    /// Placeholder.</summary>
    [Export] public float SeekerRange = 15000f;

    [ExportGroup("Track cueing")]
    /// <summary>Require a firm radar track (or coasting if allowed) before launching; tentative tracks are rejected.</summary>
    [Export] public bool RequireFirmTrack = true;
    /// <summary>Allow launching on a coasting track while its quality and error are still within limits.</summary>
    [Export] public bool AllowCoastingTrack = true;
    /// <summary>Lowest radar track quality (0-1) that can cue an NSM launch. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float MinTrackQuality = 0.35f;
    /// <summary>Largest track position error (m) allowed for launch cueing; 0 = no limit. Placeholder.</summary>
    [Export] public float MaxTrackError = 2500f;
    /// <summary>Refuse to launch an anti-ship NSM at a track classified as air.</summary>
    [Export] public bool RejectAirTracks = true;

    [ExportGroup("Midcourse datalink")]
    /// <summary>Midcourse guidance hook: MidcourseUpdate refreshes the expected target point from the launching
    /// side's track files over a datalink; FireAndForget flies strictly on the launch-time track estimate.</summary>
    [Export] public MissileGuidanceMode GuidanceMode = MissileGuidanceMode.MidcourseUpdate;
    /// <summary>Furthest unjammed distance (m) from the sending ship over which midcourse track updates reach the
    /// missile. Placeholder.</summary>
    [Export] public float DatalinkRange = 185000f;
    /// <summary>Seconds between midcourse track updates (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,30,0.2")] public float DatalinkInterval = 2f;
    /// <summary>How well the datalink resists EW jamming (0-1): 0 = full effect, 1 = immune. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float DatalinkJamResistance = 0.5f;
    /// <summary>Lowest track quality (0-1) accepted for a midcourse update; below this the missile keeps its last
    /// good point. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float DatalinkMinQuality = 0.2f;
    /// <summary>Accept midcourse updates from any ship of the launching side that updates the track (networked); off =
    /// only updates from the launching ship's own radar count.</summary>
    [Export] public bool UseNetworkTracks = true;

    [ExportGroup("Terminal seeker & pairing")]
    /// <summary>Scale passive IR seeker range by the environment's infrared weather share (fog/rain reduce range).</summary>
    [Export] public bool SeekerUsesWeather = true;
    /// <summary>Limit passive IR seeker by the infrared horizon and block sight through land.</summary>
    [Export] public bool SeekerUsesHorizon = true;
    /// <summary>Autonomous Target Recognition (ATR): prefer ships whose size class matches the cued track's
    /// classification.</summary>
    [Export] public bool SeekerMatchSize = true;
    /// <summary>Distance penalty (m) added to a candidate ship whose size class does not match the cued track's
    /// classification. Placeholder.</summary>
    [Export] public float SizeMismatchPenalty = 3000f;
    /// <summary>Ignore ships of the launching side in the terminal seeker basket (off = passive IR has no IFF and can
    /// lock a friendly ship in the basket).</summary>
    [Export] public bool IgnoreOwnSide;
    /// <summary>Seconds a candidate ship must stay visible in the seeker cone before the seeker locks onto it (s).
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float LockConfirmTime = 0.5f;
    /// <summary>If the locked ship sinks or leaves the seeker's sight before impact, search and pair onto another
    /// valid ship in the basket.</summary>
    [Export] public bool ReacquireOnLoss = true;
    /// <summary>Standard deviation (m) of terminal impact point along the target hull from its centroid (normal curve;
    /// 0 = exact centre). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,80,1")] public float AimpointSpread = 18f;
    /// <summary>Standard deviation (m) of terminal impact height around 3.5 m above the waterline (normal curve;
    /// 0 = fixed 3.5 m). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,5,0.1")] public float AimpointVerticalSpread = 1.2f;

    [ExportGroup("Damage")]
    /// <summary>Warhead file for the damage rules (explosion units, blast and fragment shares, fire factor, kinetic
    /// hit points). The explosion's look stays set by the shared explosion effect (size 1).</summary>
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/nsm_warhead.tres";
    public Weapons.Damage.Rules.WarheadSettings Warhead => Weapons.Damage.Rules.WarheadSettings.Load(WarheadFile);

    private static NsmSettings _default;
    public static NsmSettings Default => _default ??=
        ResourceLoader.Exists("res://weapons/nsm_settings.tres") ? GD.Load<NsmSettings>("res://weapons/nsm_settings.tres") : new NsmSettings();

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        string mode = GuidanceMode == MissileGuidanceMode.MidcourseUpdate
            ? $"midcourse datalink every {DatalinkInterval:0.#} s out to {DatalinkRange / 1000f:0.#} km ({(UseNetworkTracks ? "side network" : "own radar only")}, jam resistance {DatalinkJamResistance:0.00})"
            : "fire-and-forget (launch-time track estimate only)";
        sb.Append($"Guidance: {mode}.\n");
        sb.Append($"Launch gate: {(RequireFirmTrack ? (AllowCoastingTrack ? "firm or coasting" : "firm only") : "any state")}, quality ≥ {MinTrackQuality:0.00}");
        if (MaxTrackError > 0f) sb.Append($", error ≤ {MaxTrackError:0} m");
        if (RejectAirTracks) sb.Append(", surface only");
        sb.Append($", range ≤ {MaxRange / 1000f:0.#} km.\n");

        float irWeather = SeekerUsesWeather ? Conditions.InfraredShare : 1f;
        float effBase = SeekerRange * irWeather;
        var vr = VisionRules.Load();
        float hz15 = SeekerUsesHorizon ? vr.Horizon(8f, 15f, SightBy.Infrared) : float.MaxValue;
        sb.Append($"Seeker: switches on at {SeekerOnDistance / 1000f:0.#} km, {SeekerConeWidth:0}° cone, {SeekerRange / 1000f:0.#} km base");
        sb.Append($" ({effBase / 1000f:0.#} km in current weather, horizon {Mathf.Min(effBase, hz15) / 1000f:0.#} km vs 15 m ship).\n");
        sb.Append($"Pairing: {(SeekerMatchSize ? $"ATR size match (+{SizeMismatchPenalty:0} m mismatch penalty)" : "closest to expected point")}, ");
        sb.Append($"{(IgnoreOwnSide ? "ignores own side" : "no IFF (can lock own side)")}, confirm {LockConfirmTime:0.##} s.\n");

        int tracks = 0, ready = 0;
        foreach (int side in TrackFiles.Sides)
            foreach (var t in TrackFiles.Of(side))
            {
                tracks++;
                if (NsmGuidance.CanFireOn(this, t, Vector3.Zero).Allowed) ready++;
            }
        sb.Append(tracks > 0 ? $"Current battle tracks: {ready} of {tracks} pass the launch gate (ignoring range)." : "No radar tracks in this battle.");
        return sb.ToString();
    }
}
