using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Weapons.Decoys;

/// <summary>
/// Tuning parameters for expendable RF decoys (MALD) and One-Way Attack (OWA) saturation drones.
/// Files: `res://weapons/decoys/mald.tres`, `res://weapons/decoys/owa_drone.tres` (live-editable on F1 Tuning).
/// </summary>
[GlobalClass]
public partial class DecoyDroneSettings : Resource, IReadout
{
    public const string Folder = "res://weapons/decoys";
    public const string MaldPath = "res://weapons/decoys/mald.tres";
    public const string OwaDronePath = "res://weapons/decoys/owa_drone.tres";
    public const string Shahed136Path = "res://weapons/decoys/shahed136.tres";
    public const string Shahed136ModelPath = "res://assets/weapons/shahed136/shahed136.gltf";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "OWA Drone · Saturation Loitering Munition";
    /// <summary>Short tactical label used in readouts and logs.</summary>
    [Export] public string ShortName = "OWA Drone";
    /// <summary>True for expendable RF decoys (zero warhead, signature emulator); false for kinetic/explosive OWA attack drones.</summary>
    [Export] public bool IsDecoy = false;

    [ExportGroup("Flight & kinematics")]
    /// <summary>Cruise speed (m/s). MALD ~289 m/s (~0.85 Mach); OWA drone ~59 m/s (~115 kn). Estimate.</summary>
    [Export(PropertyHint.Range, "20,400,1")] public float CruiseSpeedMps = 59f;
    /// <summary>Nominal sea-skimming or loiter cruise altitude (m). Estimate.</summary>
    [Export(PropertyHint.Range, "10,5000,5")] public float CruiseAltitudeM = 60f;
    /// <summary>Terminal dive altitude onto ship superstructure (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "3,200,1")] public float TerminalAltitudeM = 6f;
    /// <summary>Maximum aerodynamic range before fuel exhaustion (km). Estimate.</summary>
    [Export(PropertyHint.Range, "10,2000,10")] public float MaxRangeKm = 250f;
    /// <summary>Maximum horizontal turn rate (deg/s). Placeholder.</summary>
    [Export(PropertyHint.Range, "5,90,1")] public float TurnRateDegPerSec = 32f;
    /// <summary>Distance (m) from target at which an OWA attack drone begins terminal dive (0 = holds cruise altitude). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,5000,50")] public float DiveStartDistanceM = 1200f;

    [ExportGroup("Radar signature & RF emulator")]
    /// <summary>Actual physical radar cross-section of the airframe (m^2). Estimate.</summary>
    [Export(PropertyHint.Range, "0.005,5,0.005")] public float ActualCrossSectionM2 = 0.05f;
    /// <summary>Emulated radar cross-section broadcast by an active RF signature emulator (m^2); 0 = no emulator. Estimate.</summary>
    [Export(PropertyHint.Range, "0,100,0.5")] public float EmulatedCrossSectionM2 = 0f;
    /// <summary>Range (km) inside which defending sensors can discriminate an RF decoy from a real fighter/AShM (0 = never discriminated by range). Estimate.</summary>
    [Export(PropertyHint.Range, "0,100,0.5")] public float DiscriminateRangeKm = 0f;
    /// <summary>Radiated power (kW) of the active RF signature emulator in EmitterRegistry (0 = silent). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,50,0.5")] public float EmulatorPowerKw = 0f;
    /// <summary>Antenna gain (dB) of the RF signature emulator in EmitterRegistry. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float EmulatorGainDb = 0f;

    [ExportGroup("Warhead & damage")]
    /// <summary>Warhead size in explosion units (x): 1 = heavy AShM, 0 = unarmed decoy; ~0.12 for OWA soft superstructure damage. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float ExplosionUnits = 0.12f;
    /// <summary>Share of full blast damage dealt on impact (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float BlastShare = 0.70f;
    /// <summary>Multiplier (x) on fragment damage (higher for pre-fragmented anti-radar/superstructure OWA payloads). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float FragmentShare = 1.20f;
    /// <summary>Multiplier (x) on fire-start probability. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float FireFactor = 0.80f;
    /// <summary>Direct kinetic hit points (HP) dealt on impact. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,200,5")] public float KineticDamage = 10f;

    [ExportGroup("Visuals")]
    /// <summary>Optional 3D glTF model path (e.g. res://assets/weapons/mald/mald.gltf); empty falls back to lightweight procedural mesh.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "";

    private static readonly Dictionary<string, DecoyDroneSettings> _cache = new();

    public static DecoyDroneSettings CreateMaldDefaults() => new()
    {
        DisplayName = "MALD · Expendable RF Decoy",
        ShortName = "MALD",
        IsDecoy = true,
        CruiseSpeedMps = 289f,
        CruiseAltitudeM = 120f,
        TerminalAltitudeM = 120f,
        MaxRangeKm = 460f,
        TurnRateDegPerSec = 24f,
        DiveStartDistanceM = 0f,
        ActualCrossSectionM2 = 0.15f,
        EmulatedCrossSectionM2 = 10f,
        DiscriminateRangeKm = 18f,
        EmulatorPowerKw = 2.5f,
        EmulatorGainDb = 12f,
        ExplosionUnits = 0f,
        BlastShare = 0f,
        FragmentShare = 0f,
        FireFactor = 0f,
        KineticDamage = 0f,
        ModelPath = "res://assets/weapons/mald/mald.gltf",
    };

    public static DecoyDroneSettings CreateOwaDefaults() => new()
    {
        DisplayName = "OWA Drone · Saturation Loitering Munition",
        ShortName = "OWA Drone",
        IsDecoy = false,
        CruiseSpeedMps = 59f,
        CruiseAltitudeM = 60f,
        TerminalAltitudeM = 6f,
        MaxRangeKm = 250f,
        TurnRateDegPerSec = 32f,
        DiveStartDistanceM = 1200f,
        ActualCrossSectionM2 = 0.05f,
        EmulatedCrossSectionM2 = 0f,
        DiscriminateRangeKm = 0f,
        EmulatorPowerKw = 0f,
        EmulatorGainDb = 0f,
        ExplosionUnits = 0.12f,
        BlastShare = 0.70f,
        FragmentShare = 1.20f,
        FireFactor = 0.80f,
        KineticDamage = 10f,
        ModelPath = Shahed136ModelPath,
    };

    public static DecoyDroneSettings CreateShahed136Defaults() => new()
    {
        DisplayName = "Shahed-136 · OWA Saturation Drone",
        ShortName = "Shahed-136",
        IsDecoy = false,
        CruiseSpeedMps = 52f,
        CruiseAltitudeM = 60f,
        TerminalAltitudeM = 6f,
        MaxRangeKm = 1800f,
        TurnRateDegPerSec = 30f,
        DiveStartDistanceM = 1200f,
        ActualCrossSectionM2 = 0.05f,
        EmulatedCrossSectionM2 = 0f,
        DiscriminateRangeKm = 0f,
        EmulatorPowerKw = 0f,
        EmulatorGainDb = 0f,
        ExplosionUnits = 0.14f,
        BlastShare = 0.70f,
        FragmentShare = 1.20f,
        FireFactor = 0.85f,
        KineticDamage = 12f,
        ModelPath = Shahed136ModelPath,
    };

    public static DecoyDroneSettings Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return CreateOwaDefaults();
        if (_cache.TryGetValue(path, out var s)) return s;
        s = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as DecoyDroneSettings : null;
        s ??= path.Contains("mald", System.StringComparison.OrdinalIgnoreCase)
            ? CreateMaldDefaults()
            : path.Contains("shahed", System.StringComparison.OrdinalIgnoreCase)
                ? CreateShahed136Defaults()
                : CreateOwaDefaults();
        _cache[path] = s;
        return s;
    }

    public static IEnumerable<DecoyDroneSettings> All()
    {
        using var dir = DirAccess.Open(Folder);
        if (dir == null) yield break;
        foreach (string f in dir.GetFiles())
            if (f.EndsWith(".tres") && Load(Folder.PathJoin(f)) is { } s)
                yield return s;
    }

    /// <summary>
    /// Computes the apparent radar cross-section (m^2) seen by a sensor at <paramref name="rangeKm"/>.
    /// Beyond <see cref="DiscriminateRangeKm"/> without visual/IR sight, an RF decoy presents
    /// <see cref="EmulatedCrossSectionM2"/>; inside it (or on visual/IR sight), it reveals
    /// <see cref="ActualCrossSectionM2"/> and sets <paramref name="discriminated"/> to true.
    /// </summary>
    public float EffectiveRcsAtRange(float rangeKm, bool visualOrIrSight, out bool discriminated)
    {
        if (!IsDecoy || EmulatedCrossSectionM2 <= 0f)
        {
            discriminated = false;
            return Mathf.Max(ActualCrossSectionM2, 0.005f);
        }
        if (visualOrIrSight || (DiscriminateRangeKm > 0f && rangeKm <= DiscriminateRangeKm))
        {
            discriminated = true;
            return Mathf.Max(ActualCrossSectionM2, 0.005f);
        }
        discriminated = false;
        return EmulatedCrossSectionM2;
    }

    /// <summary>Builds a live <see cref="WarheadSettings"/> instance for damage-rule evaluation (null for unarmed decoys).</summary>
    public WarheadSettings BuildWarhead()
    {
        if (IsDecoy || (ExplosionUnits <= 0f && KineticDamage <= 0f)) return null;
        return new WarheadSettings
        {
            DisplayName = $"{ShortName} warhead",
            ExplosionUnits = ExplosionUnits,
            BlastShare = BlastShare,
            FragmentShare = FragmentShare,
            FireFactor = FireFactor,
            KineticDamage = KineticDamage,
        };
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        float knots = CruiseSpeedMps * 1.94384f;
        float mach = CruiseSpeedMps / 340.3f;
        sb.Append($"{ShortName} ({(IsDecoy ? "Expendable RF Decoy" : "OWA Attack Drone")}): {CruiseSpeedMps:0.#} m/s ({knots:0} kn / M{mach:0.00}), cruise {CruiseAltitudeM:0} m, max range {MaxRangeKm:0} km.\n");
        if (IsDecoy && EmulatedCrossSectionM2 > 0f)
        {
            sb.Append($"RF Signature Emulator: {EmulatedCrossSectionM2:0.##} m² emulated (> {DiscriminateRangeKm:0.#} km) -> {ActualCrossSectionM2:0.##} m² actual once discriminated ({EmulatorPowerKw:0.#} kW, {EmulatorGainDb:0.#} dB).\n");
            var catFar = ThreatLibrary.ClassifyCategory(CruiseSpeedMps, CruiseAltitudeM, 0f, discriminatedDecoy: false);
            var catNear = ThreatLibrary.ClassifyCategory(CruiseSpeedMps, CruiseAltitudeM, 0f, discriminatedDecoy: true);
            sb.Append($"Classification: {ThreatLibrary.CategoryLabel(catFar)} beyond {DiscriminateRangeKm:0.#} km -> {ThreatLibrary.CategoryLabel(catNear)} once discriminated. Warhead: none.");
        }
        else
        {
            var cat = ThreatLibrary.ClassifyCategory(CruiseSpeedMps, CruiseAltitudeM, 0f);
            sb.Append($"Radar signature: {ActualCrossSectionM2:0.##} m² actual. Classification: {ThreatLibrary.CategoryLabel(cat)}.\n");
            sb.Append($"Warhead: {ExplosionUnits:0.##} explosion units (blast {BlastShare:0.##}, frag {FragmentShare:0.##}, fire x{FireFactor:0.##}, kinetic {KineticDamage:0} HP).");
        }
        return sb.ToString();
    }
}
