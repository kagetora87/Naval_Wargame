using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ai.Opfor;

/// <summary>
/// Configurable OpFor operational doctrine profile (Phase 1 architectural contract;
/// full doctrine presets and AAR/COA integration are wired in Phase 5).
/// </summary>
public enum OpforDoctrine
{
    CautiousBastion = 0,
    AggressiveSaturation = 1,
    AsymmetricGrayZone = 2,
}

/// <summary>
/// Shared tuning rules for Adaptive OpFor Operational AI Phase 1: honest <see cref="OpforPicture"/>
/// thresholds, defense-weight estimation, and <see cref="OpforDirector"/> posture transition gates.
/// File: <c>res://ai/opfor/opfor_rules.tres</c> (live-editable on the F1 Tuning screen).
/// Backward compatibility: <see cref="Enabled"/> defaults to <c>false</c>.
/// </summary>
[GlobalClass]
public partial class OpforRules : Resource, IReadout
{
    public const string Path = "res://ai/opfor/opfor_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "OpFor · Picture & Director";

    /// <summary>Opt-in Phase 1 gate: when true, OpforDirector updates Red's honest picture and operational posture (off by default).</summary>
    [Export] public bool Enabled = false;

    /// <summary>Side index controlled by the OpFor AI director (0 = Blue, 1 = Red).</summary>
    [Export(PropertyHint.Range, "0,7,1")] public int RedSide = 1;

    /// <summary>Operational doctrine profile governing OpFor tactical posture.</summary>
    [Export] public OpforDoctrine Doctrine = OpforDoctrine.CautiousBastion;

    [ExportGroup("Intelligence Picture (OpforPicture)")]
    /// <summary>Seconds between live OpforPicture and OpforDirector evaluation ticks (s). Estimate.</summary>
    [Export(PropertyHint.Range, "0.2,10,0.2")] public float UpdateIntervalSec = 1.0f;

    /// <summary>Maximum 1-sigma positional error (m) for a firm radar or cross-fixed ESM track to qualify as FirmTrack. Placeholder.</summary>
    [Export(PropertyHint.Range, "200,15000,100")] public float StrikeMaxErrorM = 2500f;

    /// <summary>Minimum radar track quality (0-1) required for a firm radar track to qualify as FirmTrack. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,1,0.05")] public float FirmMinTrackQuality = 0.35f;

    /// <summary>Minimum Link 16 Track Quality (0-15) required for an active radar track to qualify as FirmTrack. Estimate.</summary>
    [Export(PropertyHint.Range, "0,15,1")] public int FirmMinTq = 4;

    /// <summary>Seconds before an unrefreshed observed missile LaunchDatum expires from OpforPicture (s). Estimate.</summary>
    [Export(PropertyHint.Range, "15,600,15")] public float LaunchDatumMaxAgeSec = 180f;

    /// <summary>Air track speed above which a contact is treated as an in-flight missile rather than an AirRelay aircraft (m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "120,500,10")] public float MissileMinSpeedMps = 230f;

    [ExportGroup("Defense Weight Estimation")]
    /// <summary>Estimated AAW defense weight (x) assigned to a single observed Escort combatant. Estimate.</summary>
    [Export(PropertyHint.Range, "1,16,0.5")] public float EscortDefenseWeight = 3f;

    /// <summary>Estimated AAW self-defense weight (x) assigned to an observed HighValueUnit before escort support. Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,12,0.5")] public float HvuSelfDefenseWeight = 2f;

    /// <summary>Estimated defense weight (x) assigned to an EaboSite, AirRelay, Submarine, or Unknown contact. Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,8,0.5")] public float BaseOtherDefenseWeight = 1f;

    /// <summary>Additional defense weight (x) added when a surface or coastal contact radiates a military search or fire-control emitter. Estimate.</summary>
    [Export(PropertyHint.Range, "0,8,0.5")] public float MilitaryEmitterDefenseBonus = 1f;

    /// <summary>Radius within which nearby observed escorts contribute mutual AAW channel support to a target (km). Estimate.</summary>
    [Export(PropertyHint.Range, "5,150,5")] public float EscortSupportRadiusKm = 45f;

    /// <summary>Share of each nearby supporting escort's weight added to a defended target's EstimatedDefenseWeight (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float NearbyEscortSupportShare = 0.75f;

    [ExportGroup("Director Posture & Thresholds")]
    /// <summary>Minimum ratio of available Red strike missiles to a target's EstimatedDefenseWeight required to enter StrikeCommit (x). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,4,0.1")] public float MinStrikeSalvoRatio = 1.0f;

    /// <summary>Fraction of Red combat power or strike missile inventory below which OpforDirector transitions to Preservation (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.8,0.05")] public float PreservationThreshold = 0.30f;

    /// <summary>Observed post-strike target speed drop fraction required to flag SpeedDrop for Exploitation (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0.1,0.9,0.05")] public float ExploitationSpeedDropFraction = 0.35f;

    /// <summary>Minimum pre-strike observed target speed (m/s) needed before SpeedDrop can be flagged for Exploitation. Estimate.</summary>
    [Export(PropertyHint.Range, "1,20,0.5")] public float MinBaselineSpeedMps = 3.0f;

    [ExportGroup("ISR, Militia Shadowers & EMCON")]
    /// <summary>Investigation distance projected along a bearing-only LOB when no range fix exists (km). Estimate.</summary>
    [Export(PropertyHint.Range, "10,120,2")] public float LobInvestigateRangeKm = 28f;

    /// <summary>Estimated Blue escort SAM envelope radius that Red ISR scouts keep outside when investigating (km). Estimate.</summary>
    [Export(PropertyHint.Range, "5,150,5")] public float EstimatedBlueSamEnvelopeKm = 24f;

    /// <summary>Minimum interval before an assigned Red ISR scout is reassigned to a different datum (s). Estimate.</summary>
    [Export(PropertyHint.Range, "2,60,1")] public float ScoutReassignCooldownSec = 8f;

    /// <summary>Speed ordered to fast Red surface pickets (Houbei/corvette) investigating a datum (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "10,45,1")] public float PicketInvestigateSpeedKn = 28f;

    /// <summary>Safe standoff distance maintained by Maritime Militia shadowers tracking a Blue task group (km). Estimate.</summary>
    [Export(PropertyHint.Range, "4,30,1")] public float ShadowRangeKm = 14f;

    /// <summary>Maximum patrol and shadowing speed for Maritime Militia vessels to stay below civilian AIS anomaly limits (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "6,20,1")] public float MilitiaMaxSpeedKn = 16f;

    /// <summary>Seconds between covert datalink position relays from a MilitiaShadower holding visual/ESM contact (s). Estimate.</summary>
    [Export(PropertyHint.Range, "1,30,0.5")] public float MilitiaRelayIntervalSec = 4f;

    /// <summary>Positional error (m) of visual/optical covert datalink reports relayed by a MilitiaShadower into Red TrackFiles. Estimate.</summary>
    [Export(PropertyHint.Range, "50,2000,50")] public float MilitiaRelayErrorM = 350f;

    /// <summary>Range to priority target within which Red combatants shift to EmconState.Delta when closing to launch (km). Estimate.</summary>
    [Export(PropertyHint.Range, "10,200,5")] public float RedLaunchEmconRangeKm = 80f;

    /// <summary>Automatically manage Red surface combatant standing EMCON (Reconnaissance=Bravo, Stalking=Charlie, StrikeCommit=Delta).</summary>
    [Export] public bool ManageRedEmcon = true;

    [ExportGroup("Strike Commander & Counter-Battery")]
    /// <summary>Multiplier applied to a target's EstimatedDefenseWeight to size a Red saturation salvo (x). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,3,0.05")] public float SaturationFactor = 1.25f;

    /// <summary>Precursor drone/decoy wave arrival offset relative to the main AShM TOT (s). Estimate.</summary>
    [Export(PropertyHint.Range, "-60,0,1")] public float PrecursorArrivalOffsetSec = -15f;

    /// <summary>Default number of Shahed-136 OWA drones or MALD decoys launched in a strike precursor wave. Estimate.</summary>
    [Export(PropertyHint.Range, "0,12,1")] public int PrecursorWaveCount = 4;

    /// <summary>Minimum angular separation between multi-axis AShM arrival bearings when geometry allows (deg). Estimate.</summary>
    [Export(PropertyHint.Range, "15,120,5")] public float MultiAxisMinSeparationDeg = 45f;

    /// <summary>Dogleg offset radius around the target used to separate clustered Red shooters onto distinct arrival axes (km). Estimate.</summary>
    [Export(PropertyHint.Range, "2,30,1")] public float MultiAxisDoglegKm = 8f;

    /// <summary>Minimum cooldown between coordinated TOT strike packages against the same contact (s). Estimate.</summary>
    [Export(PropertyHint.Range, "10,300,5")] public float StrikeReplanCooldownSec = 60f;

    /// <summary>Number of OWA drones or missiles allocated per fast counter-battery strike against a Blue EABO launch datum. Estimate.</summary>
    [Export(PropertyHint.Range, "1,8,1")] public int CounterBatterySalvoCount = 2;

    /// <summary>Minimum cooldown between counter-battery strikes on the same EABO launch datum (s). Estimate.</summary>
    [Export(PropertyHint.Range, "10,180,5")] public float CounterBatteryCooldownSec = 45f;

    [ExportGroup("BDA, Preservation & Red Logistics")]
    /// <summary>Post-strike observation window after TOT used to classify a target as Crippled, SunkAssumed, or Intact (s). Estimate.</summary>
    [Export(PropertyHint.Range, "15,300,5")] public float BdaWindowSec = 90f;

    /// <summary>Seconds a firm track must remain absent under active Red sensor coverage after TOT before classifying as SunkAssumed (s). Estimate.</summary>
    [Export(PropertyHint.Range, "10,120,5")] public float BdaSunkConfirmSec = 30f;

    /// <summary>Salvo multiplier applied when engaging an already-Crippled target during Exploitation (x). Estimate.</summary>
    [Export(PropertyHint.Range, "0.25,1,0.05")] public float FinisherSalvoMultiplier = 0.5f;

    /// <summary>Remaining strike/VLS ammo fraction below which a Red ship disengages to the nearest intact Red Pier to reload (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.6,0.05")] public float WinchesterAmmoShare = 0.25f;

    /// <summary>Remaining hull HP fraction below which a damaged Red ship disengages to the nearest intact Red Shipyard/Pier (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0.1,0.8,0.05")] public float RetreatHullFraction = 0.50f;

    /// <summary>Automatically enable EaboShootAndScoot along Red island roads for Red coastal TEL launchers after firing.</summary>
    [Export] public bool RedTelAutoScoot = true;

    private static OpforRules _loaded;
    private static OpforRules _override;

    public static void SetOverride(OpforRules rules) => _override = rules;

    public static OpforRules Load()
    {
        if (_override != null) return _override;
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load<OpforRules>(Path) : null;
        return _loaded ??= new OpforRules();
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"OpFor AI (Side {RedSide}, {Doctrine}): {(Enabled ? "ACTIVE" : "OFF (opt-in default)")} · tick {UpdateIntervalSec:0.#} s.\n");
        sb.Append($"FirmTrack gate: error ≤ {StrikeMaxErrorM:0} m, radar Q ≥ {FirmMinTrackQuality:0.00}, TQ ≥ {FirmMinTq}. Launch datum TTL {LaunchDatumMaxAgeSec:0} s.\n");
        sb.Append($"Defense weights: Escort {EscortDefenseWeight:0.#} (+{MilitaryEmitterDefenseBonus:0.#} mil emitter), HVU {HvuSelfDefenseWeight:0.#}, other {BaseOtherDefenseWeight:0.#}, support +{NearbyEscortSupportShare * 100f:0}% within {EscortSupportRadiusKm:0} km.\n");
        sb.Append($"Posture gates: StrikeCommit ≥ {MinStrikeSalvoRatio:0.#}× defWeight · Exploitation ≥ {ExploitationSpeedDropFraction * 100f:0}% speed drop or emitter silent · Preservation < {PreservationThreshold * 100f:0}% force/stock.\n");
        sb.Append($"ISR & EMCON: LOB probe {LobInvestigateRangeKm:0} km · SAM standoff {EstimatedBlueSamEnvelopeKm:0} km · Militia shadow {ShadowRangeKm:0} km (≤ {MilitiaMaxSpeedKn:0} kn) · Red EMCON {(ManageRedEmcon ? "ON" : "OFF")}.\n");
        sb.Append($"Strike & CB: saturation {SaturationFactor:0.00}× · precursor {PrecursorWaveCount}× @ {PrecursorArrivalOffsetSec:0} s · multi-axis ≥ {MultiAxisMinSeparationDeg:0}° ({MultiAxisDoglegKm:0} km dogleg) · CB {CounterBatterySalvoCount}×.\n");
        sb.Append($"BDA & Logistics: BDA window {BdaWindowSec:0} s (sunk {BdaSunkConfirmSec:0} s) · finisher {FinisherSalvoMultiplier:0.00}× · retreat < {WinchesterAmmoShare * 100f:0}% ammo or < {RetreatHullFraction * 100f:0}% hull · Red TEL scoot {(RedTelAutoScoot ? "ON" : "OFF")}.");

        if (OpforDirector.Current != null)
            sb.Append('\n').Append('\n').Append(OpforDirector.Current.Readout());
        if (OpforIsrCommander.Current != null)
            sb.Append('\n').Append('\n').Append(OpforIsrCommander.Current.Readout());
        if (OpforStrikeCommander.Current != null)
            sb.Append('\n').Append('\n').Append(OpforStrikeCommander.Current.Readout());
        if (OpforBdaAndLogistics.Current != null)
            sb.Append('\n').Append('\n').Append(OpforBdaAndLogistics.Current.Readout());

        return sb.ToString();
    }
}
