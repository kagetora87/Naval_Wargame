using System.Collections.Generic;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Aircraft;

/// <summary>
/// Flight, STOVL, sensor, and weapons tuning parameters for the F-35B Lightning II (USMC STOVL 5th-gen fighter).
/// Real-world reference figures:
///   - Cruise ~480 kn (248 m/s), Mach 1.6 dash (540 m/s), ceiling 15,000 m, internal fuel 6,125 kg
///   - Short Takeoff (STO) roll ~160-188 m on LHA-6 port tram line with 3BSM nozzle at 50 deg
///   - Vertical Landing (VL) sideways slide-in from port side of stern onto heat-resistant Spot 7 / Spot 9 with nozzle at 90 deg
///   - Exact measured tire-bottom offset from f35b.gltf = 1.72 m
/// </summary>
[GlobalClass]
public partial class F35bSettings : Resource, IReadout
{
    public const string DefaultPath = "res://aircraft/f35b_settings.tres";

    [Export] public string DisplayName = "F-35B Lightning II (STOVL)";

    [ExportGroup("Flight & Fighter Kinematics")]
    [Export] public float CruiseSpeed = 248.0f;
    [Export] public float DashSpeed = 540.0f;
    [Export] public float SpeedChangeRate = 42.0f;
    [Export] public float CruiseAltitude = 4500.0f;
    [Export] public float MaxAltitude = 15000.0f;
    [Export] public float ClimbRate = 75.0f;
    [Export] public float TurnRate = 38.0f;
    [Export] public float MaxBank = 62.0f;
    [Export] public float BankPerHeadingError = 1.4f;
    [Export] public float RollRate = 110.0f;
    [Export] public float MinRunwayLengthM = 250.0f;

    [ExportGroup("STOVL (LHA-6 / Expeditionary)")]
    /// <summary>Exact measured distance from F35B root origin down to nose/main tire bottoms (1.718 m).</summary>
    [Export] public float WheelOffsetY = 1.72f;
    /// <summary>3BSM nozzle swivel angle (deg) during Short Takeoff (STO) rolling launch (~50 deg).</summary>
    [Export] public float StoNozzleDeg = 50.0f;
    /// <summary>3BSM nozzle swivel angle (deg) during Vertical Landing (VL) hover (~90 deg).</summary>
    [Export] public float VlNozzleDeg = 90.0f;
    /// <summary>STO rolling takeoff acceleration along LHA-6 port tram line (m/s^2).</summary>
    [Export] public float StoRollAccel = 11.5f;
    /// <summary>STO liftoff speed at bow deck edge (m/s, ~110 kn).</summary>
    [Export] public float StoLiftoffSpeed = 56.0f;
    /// <summary>Port-side hover offset outboard of ship centerline before sliding sideways onto Spot 7/9 (m).</summary>
    [Export] public float VlPortHoverOffsetX = -30.0f;
    /// <summary>Hover height above flight deck before vertical touchdown (m, ~45 ft).</summary>
    [Export] public float VlHoverHeightAboveDeck = 14.0f;
    /// <summary>Sideways lateral slide-in speed from port hover onto Spot 7/9 (m/s).</summary>
    [Export] public float VlSlideSpeed = 5.5f;
    /// <summary>Final vertical touchdown descent rate onto heat-resistant pad (m/s).</summary>
    [Export] public float VlDescentSpeed = 2.6f;

    [ExportGroup("Sensors, Stealth & Model")]
    [Export(PropertyHint.File, "*.tres")] public string RadarFile = "res://sensors/radar/sets/apg81.tres";
    [Export(PropertyHint.File, "*.tres")] public string EchoFile = "res://sensors/radar/echoes/f35b_echo.tres";
    [Export(PropertyHint.File, "*.tres")] public string AamFile = "res://weapons/aam/aim120d.tres";
    [Export(PropertyHint.File, "*.tres")] public string AntiShipWeaponFile = "res://weapons/nsm_settings.tres";
    [Export] public bool RadarOnAtStart = true;
    [Export] public string ModelPath = "res://assets/aircraft/f35b/f35b.gltf";
    [Export] public float FarModelDistance = 4500.0f;

    private static readonly Dictionary<string, F35bSettings> Cache = new();

    public static F35bSettings Load(string path = DefaultPath)
    {
        if (string.IsNullOrEmpty(path)) path = DefaultPath;
        if (Cache.TryGetValue(path, out var cached) && IsInstanceValid(cached))
            return cached;
        var loaded = ResourceLoader.Exists(path) ? ResourceLoader.Load<F35bSettings>(path) : null;
        loaded ??= new F35bSettings();
        Cache[path] = loaded;
        return loaded;
    }

    public string Readout() =>
        $"Cruise {CruiseSpeed:0} m/s ({CruiseSpeed * 1.94384f:0} kn) · Dash {DashSpeed:0} m/s (M1.6) · " +
        $"STOVL: STO {StoNozzleDeg:0}° nozzle ({StoLiftoffSpeed * 1.94384f:0} kn bow liftoff), VL {VlNozzleDeg:0}° port-sideways slide-in · " +
        $"AN/APG-81 AESA · Min runway {MinRunwayLengthM:0} m.";
}
