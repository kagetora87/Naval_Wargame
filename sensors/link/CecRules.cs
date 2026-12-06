using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Link;

/// <summary>
/// Cooperative Engagement Capability (CEC) / NIFC-CA engage-on-remote gating, per-ship fire-control
/// channel limits (SPG-62 terminal illuminators, Aegis midcourse uplinks, VLS ripple cadence), and
/// ship-relative superstructure blind arcs.
/// File: `res://sensors/link/cec_rules.tres` (live-editable on the F1 Tuning screen).
/// `EnforceHorizonAndChannels` defaults to `false` for backward compatibility with existing selftests.
/// </summary>
[GlobalClass]
public partial class CecRules : Resource, IReadout
{
    public const string Path = "res://sensors/link/cec_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "CEC / NIFC-CA · Fire-Control & Channels";

    [ExportGroup("Horizon & Engage-on-Remote")]
    /// <summary>Opt-in Phase 1 gate: when true, AAW weapons enforce radar horizon, CEC engage-on-remote, fire-control channels, and superstructure blind arcs (off by default).</summary>
    [Export] public bool EnforceHorizonAndChannels = false;
    /// <summary>Minimum datalink EW range share (0-1) required on both ends for CEC cueing and fleet salvo deconfliction. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float CecMinLinkShare = 0.50f;
    /// <summary>Fallback radar antenna height (m) when a ship has no RadarFit mount height. Estimate.</summary>
    [Export(PropertyHint.Range, "2,60,0.5")] public float DefaultShipRadarHeightM = 20f;
    /// <summary>Datalink EW jamming resistance (0-1) used when evaluating CEC link health. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float DatalinkJamResistance = 0.20f;
    /// <summary>Allow 1-hop airborne relay (airborne Helicopter or Aircraft with Link 16 up) to bridge CEC links.</summary>
    [Export] public bool AllowAirborneRelay = true;

    [ExportGroup("Fire-control channels & VLS cadence")]
    /// <summary>Maximum simultaneous terminal SARH illuminator channels on a DDG-51 class ship (SPG-62 count). Published (3 on Flight IIA).</summary>
    [Export(PropertyHint.Range, "1,8,1")] public int DdgMaxTerminalIlluminators = 3;
    /// <summary>Maximum simultaneous midcourse Aegis uplink channels on a DDG-51 class ship. Estimate.</summary>
    [Export(PropertyHint.Range, "1,32,1")] public int DdgMaxActiveUplinks = 12;
    /// <summary>Minimum Mk 41 VLS ripple interval (s) between consecutive SM-6 launches when channels are enforced. Estimate.</summary>
    [Export(PropertyHint.Range, "0.2,5,0.1")] public float VlsRippleIntervalSec = 1.5f;
    /// <summary>Maximum simultaneous terminal SARH illuminator channels on non-DDG ships. Estimate.</summary>
    [Export(PropertyHint.Range, "1,8,1")] public int DefaultMaxTerminalIlluminators = 1;
    /// <summary>Maximum simultaneous midcourse uplink channels on non-DDG ships. Estimate.</summary>
    [Export(PropertyHint.Range, "1,32,1")] public int DefaultMaxActiveUplinks = 4;
    /// <summary>Terminal SARH illumination window (s) before intercept when firing SM-6 in SARH mode (active ARH mode frees illuminators). Estimate.</summary>
    [Export(PropertyHint.Range, "1,30,0.5")] public float TerminalIllumSeconds = 10f;

    [ExportGroup("Superstructure blind arcs")]
    /// <summary>Enforce relative-bearing superstructure masking wedges on SeaRAM, CIWS, and SPG-62 illuminators when EnforceHorizonAndChannels is active.</summary>
    [Export] public bool EnforceBlindArcs = true;
    /// <summary>Aft SeaRAM forward superstructure blind-arc half-width (deg) centered on 0 deg bow. Estimate.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float AftSeaRamMaskHalfDeg = 35f;
    /// <summary>Aft CIWS forward superstructure blind-arc half-width (deg) centered on 0 deg bow. Estimate.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float AftCiwsMaskHalfDeg = 35f;
    /// <summary>Forward CIWS aft superstructure blind-arc half-width (deg) centered on 180 deg stern. Estimate.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float FwdCiwsMaskHalfDeg = 35f;
    /// <summary>Forward SPG-62 illuminator aft superstructure blind-arc half-width (deg) centered on 180 deg stern. Estimate.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float FwdIlluminatorMaskHalfDeg = 35f;
    /// <summary>Aft SPG-62 illuminators forward superstructure blind-arc half-width (deg) centered on 0 deg bow. Estimate.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float AftIlluminatorMaskHalfDeg = 35f;

    private static CecRules _loaded;
    private static CecRules _override;
    public static bool HasOverride => _override != null;
    public static void SetOverride(CecRules rules) => _override = rules;

    public static CecRules Load()
    {
        if (_override != null) return _override;
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as CecRules : null;
        return _loaded ??= new CecRules();
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"CEC / Channels gate: {(EnforceHorizonAndChannels ? "ACTIVE" : "OFF (legacy omniscient AAW)")}.\n");
        sb.Append($"CEC min link share: {CecMinLinkShare * 100f:0}% (datalink jam resistance {DatalinkJamResistance:0.00}), 1-hop airborne relay: {(AllowAirborneRelay ? "ON" : "OFF")}.\n");
        sb.Append($"DDG-51 channels: {DdgMaxTerminalIlluminators} terminal illuminators (SPG-62), {DdgMaxActiveUplinks} active uplinks, {VlsRippleIntervalSec:0.0#} s VLS ripple, {TerminalIllumSeconds:0.#} s SARH window.\n");
        sb.Append($"Blind arcs ({(EnforceBlindArcs ? "ON" : "OFF")}): Aft SeaRAM ±{AftSeaRamMaskHalfDeg:0}° fwd · Aft CIWS ±{AftCiwsMaskHalfDeg:0}° fwd · Fwd CIWS ±{FwdCiwsMaskHalfDeg:0}° aft · SPG-62 Fwd ±{FwdIlluminatorMaskHalfDeg:0}° aft / Aft ±{AftIlluminatorMaskHalfDeg:0}° fwd.");

        var ships = new List<Ship>();
        foreach (var sh in Ship.All)
            if (GodotObject.IsInstanceValid(sh) && sh.IsInsideTree() && !sh.Sunk)
                ships.Add(sh);

        if (ships.Count > 0)
        {
            sb.Append("\nLive units:");
            foreach (var sh in ships)
            {
                var ch = FireControlChannels.TryGet(sh);
                string chInfo = ch != null
                    ? $"uplinks {ch.ActiveUplinks}/{ch.EffectiveMaxActiveUplinks}, illum {ch.ActiveIlluminators}/{ch.EffectiveMaxTerminalIlluminators}, queued {ch.QueuedCount}"
                    : "idle";
                sb.Append($"\n  {sh.Name} (Side {sh.Side}): Link16={(Link16.IsUp(sh) ? "UP" : "DOWN")}, {chInfo}");
            }
        }
        return sb.ToString();
    }
}
