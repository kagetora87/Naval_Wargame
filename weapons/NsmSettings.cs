using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World;

namespace NavalWargame.Weapons;

/// <summary>
/// Designer-edited numbers for an anti-ship missile (NSM in `res://weapons/nsm_settings.tres`, Harpoon in
/// `res://weapons/harpoon_settings.tres`). Live-editable on the Tuning screen (F1).
/// </summary>
[GlobalClass]
public partial class NsmSettings : Resource, IReadout
{
    /// <summary>Name shown on the Tuning screen and in the tactical UI.</summary>
    [Export] public string DisplayName = "NSM · Missile & seeker";
    /// <summary>Seeker physics family: PassiveIir (silent imaging IR with ATR) or ActiveRadar (emitting J-band radar
    /// seeker affected by RCS, radar jamming and chaff).</summary>
    [Export] public MissileSeekerKind SeekerKind = MissileSeekerKind.PassiveIir;
    /// <summary>Unified countermeasure seeker contract (PassiveIir, ActiveRf, SemiActiveRf, DualRfIir, AntiRadiation).
    /// When left at PassiveIir on an ActiveRadar weapon, <see cref="EffectiveSeekerType"/> automatically resolves ActiveRf.</summary>
    [Export] public Ew.SeekerType SeekerProfile = Ew.SeekerType.PassiveIir;
    /// <summary>Seeker electronic counter-countermeasures (ECCM) grade (0-1). Higher values reject static chaff via Doppler gating and resist RF AECM. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float EccmGrade = 0.25f;
    /// <summary>Seeker-type hook: free text. Decoys fool the missile only when this text is on their list
    /// (e.g. <see cref="ChaffSettings.AffectedSeekerTypes"/>). "IIR" for NSM, "ActiveRadar" for Harpoon.</summary>
    [Export] public string SeekerType = "IIR";

    /// <summary>Resolves the effective <see cref="Ew.SeekerType"/> honoring explicit <see cref="SeekerProfile"/> and legacy <see cref="SeekerKind"/> / <see cref="SeekerType"/>.</summary>
    public Ew.SeekerType EffectiveSeekerType()
    {
        if (SeekerProfile != Ew.SeekerType.PassiveIir) return SeekerProfile;
        if (SeekerKind == MissileSeekerKind.ActiveRadar) return Ew.SeekerType.ActiveRf;
        return Ew.CountermeasureRules.ParseSeekerType(SeekerType);
    }
    /// <summary>Distance flown (m) after which the fuel is gone: a missile that has lost its target (decoyed, or
    /// target gone) noses over into the sea here. Published (> 185 km NSM, ~124 km RGM-84D Harpoon).</summary>
    [Export] public float MaxRange = 185000f;
    /// <summary>The seeker switches on when the missile comes within this distance (m) of where the target is
    /// expected to be (RBL search box). Until then it flies blind and no decoy can lure it. 0 = always on.
    /// Placeholder.</summary>
    [Export] public float SeekerOnDistance = 15000f;
    /// <summary>Full width (deg) of the cone ahead of the nose that the seeker sees. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,180,1")] public float SeekerConeWidth = 40f;
    /// <summary>Furthest distance (m) at which the seeker acquires a reference ship in clear weather. Placeholder.</summary>
    [Export] public float SeekerRange = 15000f;

    [ExportGroup("Active radar seeker")]
    /// <summary>Reference ship radar cross-section (m^2) at which an active radar seeker achieves <see cref="SeekerRange"/>;
    /// other targets scale by the fourth root of RCS. Placeholder.</summary>
    [Export] public float SeekerReferenceRcs = 1000f;
    /// <summary>How well an active radar seeker resists EW jamming (0-1): 0 = full effect, 1 = immune. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float SeekerJamResistance = 0.25f;
    /// <summary>Weather sensitivity (x) of an active radar seeker (1 = same weather attenuation as search radar).
    /// Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float SeekerWeatherSensitivity = 1f;

    [ExportGroup("Track cueing")]
    /// <summary>Require a firm radar track (or coasting if allowed) before launching in RBL mode; tentative tracks are rejected.</summary>
    [Export] public bool RequireFirmTrack = true;
    /// <summary>Allow launching on a coasting track while its quality and error are still within limits.</summary>
    [Export] public bool AllowCoastingTrack = true;
    /// <summary>Lowest radar track quality (0-1) that can cue a launch. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float MinTrackQuality = 0.35f;
    /// <summary>Largest track position error (m) allowed for launch cueing; 0 = no limit. Placeholder.</summary>
    [Export] public float MaxTrackError = 2500f;
    /// <summary>Refuse to launch an anti-ship missile at a track classified as air.</summary>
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
    /// <summary>Scale seeker range by the environment's weather share (IR share for IIR, radar share for active radar).</summary>
    [Export] public bool SeekerUsesWeather = true;
    /// <summary>Limit seeker by horizon (IR or radar horizon) and block sight through land.</summary>
    [Export] public bool SeekerUsesHorizon = true;
    /// <summary>Autonomous Target Recognition (ATR): prefer ships whose size class matches the cued track's
    /// classification (used by passive IIR; active radar locks strongest return instead).</summary>
    [Export] public bool SeekerMatchSize = true;
    /// <summary>Distance penalty (m) added to a candidate ship whose size class does not match the cued track's
    /// classification. Placeholder.</summary>
    [Export] public float SizeMismatchPenalty = 3000f;
    /// <summary>Ignore ships of the launching side in the terminal seeker basket (off = seeker has no IFF and can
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

    [ExportGroup("Flight modes (Harpoon / RBL / BOL)")]
    /// <summary>Maximum lateral acceleration (g) during cruise and waypoint turns. Estimate.</summary>
    [Export(PropertyHint.Range, "2,18,0.5")] public float CruiseMaxG = 8f;
    /// <summary>Maximum lateral acceleration (g) during terminal seeker homing (RGM-84D ~12 g, NSM ~14 g). Estimate.</summary>
    [Export(PropertyHint.Range, "4,20,0.5")] public float TerminalMaxG = 14f;
    /// <summary>Perform an evasive terminal lateral weave (NSM = true, Harpoon = false).</summary>
    [Export] public bool TerminalWeave = true;
    /// <summary>Whether this missile supports the terminal Pop-Up dive profile (selectable in Fire Mission Planner).</summary>
    [Export] public bool AllowPopUp;
    /// <summary>Default terminal flight profile (SeaSkim or PopUp).</summary>
    [Export] public MissileTerminalProfile DefaultTerminalProfile = MissileTerminalProfile.SeaSkim;
    /// <summary>Distance (m) from the locked target at which a Pop-Up missile begins its climb. Placeholder.</summary>
    [Export] public float PopUpStartDistance = 1800f;
    /// <summary>Climb apex height (m) during a Pop-Up manoeuvre before diving onto the target deck. Placeholder.</summary>
    [Export] public float PopUpApexHeight = 95f;
    /// <summary>Whether this missile supports Bearing-Only Launch (BOL) without a range track.</summary>
    [Export] public bool AllowBol;
    /// <summary>Default distance flown (m) before the seeker switches on in Bearing-Only Launch (BOL) mode. Placeholder.</summary>
    [Export] public float BolEnableDistance = 12000f;
    /// <summary>Whether this active-radar missile supports passive Home-On-Jam (HOJ) against radar seeker jammers.</summary>
    [Export] public bool AllowHomeOnJam;
    /// <summary>Default Home-On-Jam toggle in the Fire Mission Planner.</summary>
    [Export] public bool DefaultHomeOnJam;

    [ExportGroup("Air launch")]
    /// <summary>Free-fall time (s) after an aircraft releases the missile, before its turbojet lights: lets it drop clear
    /// of the wing. Real AGM-84D: roughly 1 s. Estimate.</summary>
    [Export(PropertyHint.Range, "0.2,5,0.05")] public float AirDropTime = 0.9f;
    /// <summary>Lowest speed (m/s) the missile is given at release, even if the aircraft is flying slower. Placeholder.</summary>
    [Export] public float AirDropMinSpeed = 180f;
    /// <summary>Steepest dive (deg) while descending from release altitude to sea-skim cruise. Placeholder.</summary>
    [Export(PropertyHint.Range, "5,45,1")] public float AirDescentMaxDive = 18f;
    /// <summary>Above this height (m) the missile uses the steeper air-launch descent; below it, the normal gentle
    /// sea-skim altitude hold. Placeholder.</summary>
    [Export] public float AirDescentAbove = 60f;
    /// <summary>Mid-course over-water cruise altitude (m). NSM = 10 m, Harpoon = 15 m, YJ-83J = 25 m, BGM-109 / MST = 40 m (~130 ft).</summary>
    [Export(PropertyHint.Range, "5,200,1")] public float CruiseAltitude = 10f;
    /// <summary>Terminal sea-skimming altitude (m) on final approach once locked inside 4.5 km.</summary>
    [Export(PropertyHint.Range, "2,25,0.5")] public float TerminalAltitude = 4.5f;
    /// <summary>Sustained subsonic cruise speed (m/s). NSM/YJ-83J = 295 m/s; Harpoon = 285 m/s; BGM-109 / MST (Williams F107) = 245 m/s.</summary>
    [Export(PropertyHint.Range, "150,400,5")] public float CruiseSpeed = 290f;

    [ExportGroup("Visuals")]
    /// <summary>3D missile model (glTF) loaded by <see cref="Missile"/>.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/weapons/nsm/nsm.gltf";
    /// <summary>Optional external quad-launcher model (glTF) mounted in place of the ship's NSM racks (e.g. Harpoon Mk 141).</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string LauncherModelPath = "";
    /// <summary>True when canister muzzle caps are frangible fiberglass membranes burst at ignition (Mk 141 Harpoon)
    /// instead of hinged lids that open before launch (NSM).</summary>
    [Export] public bool FrangibleCover;

    [ExportGroup("Accuracy & Reliability")]
    /// <summary>Baseline terminal P_hit (0-1) against an undefended frigate/destroyer once locked (e.g. NSM 0.90, Harpoon 0.80, MST/YJ-18A 0.85).</summary>
    [Export(PropertyHint.Range, "0.1,1,0.01")] public float BasePhit = WeaponAccuracyModel.DefaultBasePhit;
    /// <summary>Probability (0-1) that propulsion &amp; guidance operate without an in-flight failure (e.g. 0.97).</summary>
    [Export(PropertyHint.Range, "0.5,1,0.01")] public float InFlightReliability = WeaponAccuracyModel.DefaultReliability;
    /// <summary>Probability (0-1) that the warhead fuze is a dud on impact (kinetic hole only, no blast; e.g. 0.02).</summary>
    [Export(PropertyHint.Range, "0,0.25,0.005")] public float WarheadDudChance = WeaponAccuracyModel.DefaultWarheadDudChance;

    [ExportGroup("Damage")]
    /// <summary>Warhead file for the damage rules (explosion units, blast and fragment shares, fire factor, kinetic
    /// hit points). The explosion's look stays set by the shared explosion effect (size 1).</summary>
    [Export(PropertyHint.File, "*.tres")] public string WarheadFile = "res://weapons/warheads/nsm_warhead.tres";
    public Weapons.Damage.Rules.WarheadSettings Warhead => Weapons.Damage.Rules.WarheadSettings.Load(WarheadFile);

    private static readonly System.Collections.Generic.Dictionary<string, NsmSettings> _cache = new();
    private static NsmSettings _default, _harpoon;
    public static NsmSettings Default => _default ??= Load("res://weapons/nsm_settings.tres") ?? new NsmSettings();
    public static NsmSettings Harpoon => _harpoon ??= Load("res://weapons/harpoon_settings.tres") ?? new NsmSettings
        {
            DisplayName = "Harpoon · RGM-84D",
            SeekerKind = MissileSeekerKind.ActiveRadar,
            SeekerType = "ActiveRadar",
            GuidanceMode = MissileGuidanceMode.FireAndForget,
            MaxRange = 124000f,
            SeekerOnDistance = 18520f,
            SeekerConeWidth = 90f,
            SeekerRange = 25000f,
            SeekerMatchSize = false,
            AllowPopUp = true,
            CruiseMaxG = 8f,
            TerminalMaxG = 12f,
            TerminalWeave = false,
            AllowBol = true,
            AllowHomeOnJam = true,
            DefaultHomeOnJam = true,
            WarheadFile = "res://weapons/warheads/harpoon_warhead.tres",
        };

    public static NsmSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_cache.TryGetValue(path, out var cached) && cached != null) return cached;
        var loaded = ResourceLoader.Exists(path) ? ResourceLoader.Load<NsmSettings>(path) : null;
        if (loaded != null) _cache[path] = loaded;
        return loaded;
    }

    public string ShortName => DisplayName.Contains('·') ? DisplayName.Split('·')[0].Trim() : DisplayName;

    public string Readout()
    {
        var sb = new System.Text.StringBuilder();
        string seekerDesc = SeekerKind == MissileSeekerKind.ActiveRadar
            ? $"active radar (emitting, ref {SeekerReferenceRcs:0} m², jam res {SeekerJamResistance:0.00}{(AllowHomeOnJam ? ", HOJ capable" : "")})"
            : "passive imaging IR (silent)";
        sb.Append($"Seeker: {seekerDesc}, type \"{SeekerType}\", {SeekerConeWidth:0}° cone, {SeekerRange / 1000f:0.#} km base.\n");
        string mode = GuidanceMode == MissileGuidanceMode.MidcourseUpdate
            ? $"midcourse datalink every {DatalinkInterval:0.#} s out to {DatalinkRange / 1000f:0.#} km ({(UseNetworkTracks ? "side network" : "own radar only")}, jam resistance {DatalinkJamResistance:0.00})"
            : "fire-and-forget (launch-time track estimate only)";
        sb.Append($"Guidance: {mode}{(AllowBol ? " · BOL capable" : "")}{(AllowPopUp ? $" · Pop-Up ({PopUpApexHeight:0} m)" : "")}.\n");
        sb.Append($"Launch gate: {(RequireFirmTrack ? (AllowCoastingTrack ? "firm or coasting" : "firm only") : "any state")}, quality ≥ {MinTrackQuality:0.00}");
        if (MaxTrackError > 0f) sb.Append($", error ≤ {MaxTrackError:0} m");
        if (RejectAirTracks) sb.Append(", surface only");
        sb.Append($", range ≤ {MaxRange / 1000f:0.#} km.\n");

        SightBy by = SeekerKind == MissileSeekerKind.ActiveRadar ? SightBy.Radar : SightBy.Infrared;
        float weatherShare = SeekerUsesWeather
            ? (SeekerKind == MissileSeekerKind.ActiveRadar ? Conditions.RadarShare(15f) : Conditions.InfraredShare)
            : 1f;
        float effBase = SeekerRange * weatherShare;
        var vr = VisionRules.Load();
        float hz15 = SeekerUsesHorizon ? vr.Horizon(8f, 15f, by) : float.MaxValue;
        sb.Append($"Current weather reach vs 15 m ship: {Mathf.Min(effBase, hz15) / 1000f:0.#} km (weather {weatherShare:0.00}, horizon {hz15 / 1000f:0.#} km).\n");
        string pairDesc = SeekerKind == MissileSeekerKind.ActiveRadar
            ? "strongest radar return (RCS / range⁴)"
            : (SeekerMatchSize ? $"ATR size match (+{SizeMismatchPenalty:0} m mismatch penalty)" : "closest to expected point");
        sb.Append($"Pairing: {pairDesc}, {(IgnoreOwnSide ? "ignores own side" : "no IFF (can lock own side)")}, confirm {LockConfirmTime:0.##} s, spread ±{AimpointSpread:0} m.");
        return sb.ToString();
    }
}
