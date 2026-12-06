using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Vehicles.Gator;

/// <summary>
/// Tuning settings for the USMC AN/TPS-80 G/ATOR mobile 360-degree AESA surveillance radar
/// towed by an Oshkosh MTVR MK23 6x6 prime mover.
/// File: <c>res://vehicles/gator/gator_settings.tres</c> (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class GatorSettings : Resource, IReadout
{
    public const string DefaultPath = "res://vehicles/gator/gator_settings.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "AN/TPS-80 G/ATOR · Mobile EABO Radar";

    [ExportGroup("Deployment & Articulation")]
    /// <summary>Start deployed with outriggers lowered and AESA array raised when spawned in scenarios.</summary>
    [Export] public bool StartDeployed = true;
    /// <summary>Seconds required to extend trailer outriggers and elevate the AESA array to search angle (s). Estimate.</summary>
    [Export(PropertyHint.Range, "2,180,1")] public float DeployDurationSec = 25f;
    /// <summary>Seconds required to stow the AESA array and retract outriggers before road march (s). Estimate.</summary>
    [Export(PropertyHint.Range, "2,180,1")] public float PackDurationSec = 20f;
    /// <summary>Operational AESA planar array elevation angle above horizontal when deployed (deg). Published (74 deg).</summary>
    [Export(PropertyHint.Range, "20,85,1")] public float ArrayElevAngleDeg = 74f;
    /// <summary>AESA turntable rotation rate when deployed and radiating (deg/s). Estimate (180 deg/s = 30 rpm).</summary>
    [Export(PropertyHint.Range, "30,360,10")] public float TurntableSlewDegPerSec = 180f;
    /// <summary>Deployed AESA phase-center elevation above local ground level (m). Published (~6.4 m).</summary>
    [Export(PropertyHint.Range, "3,15,0.2")] public float AntennaHeightM = 6.4f;
    /// <summary>Trailer wheel radius used for road roll rotation (m). Estimate.</summary>
    [Export(PropertyHint.Range, "0.25,1.0,0.01")] public float TrailerWheelRadiusM = 0.56f;

    [ExportGroup("Radar & Network")]
    /// <summary>Radar set resource defining AN/TPS-80 G/ATOR transmit power, gain, scan period, and clutter rejection.</summary>
    [Export(PropertyHint.File, "*.tres")] public string RadarFile = "res://sensors/radar/sets/tps80_gator.tres";
    /// <summary>3D glTF model path for the MTVR MK23 6x6 + AN/TPS-80 G/ATOR trailer system.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string ModelPath = "res://assets/vehicles/gator/gator_system.gltf";
    /// <summary>Automatically enable radar radiation once deployed (subject to EMCON state).</summary>
    [Export] public bool RadarOnWhenDeployed = true;
    /// <summary>Broadcast detected air and surface tracks onto friendly Link 16 network.</summary>
    [Export] public bool Link16Equipped = true;
    /// <summary>Estimated radar cross-section of the MTVR + G/ATOR trailer assembly (m^2). Estimate.</summary>
    [Export(PropertyHint.Range, "1,50,0.5")] public float RadarCrossSectionM2 = 12f;

    private static readonly Dictionary<string, GatorSettings> Cache = new();

    public static GatorSettings Load(string path = DefaultPath)
    {
        if (string.IsNullOrEmpty(path)) path = DefaultPath;
        if (Cache.TryGetValue(path, out var s)) return s;
        s = ResourceLoader.Exists(path) ? ResourceLoader.Load<GatorSettings>(path) : null;
        s ??= new GatorSettings();
        Cache[path] = s;
        return s;
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        var set = RadarSettings.Load(RadarFile);
        var vr = VisionRules.Load();
        float seaHzKm = vr.Horizon(AntennaHeightM, 25f, SightBy.Radar) / 1000f;
        float ridgeHzKm = vr.Horizon(120f + AntennaHeightM, 25f, SightBy.Radar) / 1000f;
        sb.Append($"Deploy {DeployDurationSec:0} s / Pack {PackDurationSec:0} s · Array +{ArrayElevAngleDeg:0}° @ {TurntableSlewDegPerSec / 6f:0} rpm · Antenna +{AntennaHeightM:0.#} m AGL.\n");
        sb.Append($"Radar horizon vs 25 m ship: {seaHzKm:0.#} km at sea level · {ridgeHzKm:0.#} km on 120 m ridge.\n");
        if (set != null)
        {
            var rr = RadarRules.Load();
            float rShip = RadarModel.DetectionRange(rr, set, 120f + AntennaHeightM, 1000f, 25f, 10f, out string cShip);
            float rAir = RadarModel.DetectionRange(rr, set, 120f + AntennaHeightM, 3f, 5000f, 250f, out string cAir);
            sb.Append($"{set.ShortName} ({set.Power:0} kW, {set.AntennaGain:0} dB, {set.ScanPeriod:0.#} s scan): " +
                      $"surface {RadarRules.Km(rShip)} km{cShip}, air target {RadarRules.Km(rAir)} km{cAir}.");
        }
        return sb.ToString();
    }
}
