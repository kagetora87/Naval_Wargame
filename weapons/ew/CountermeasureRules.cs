using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Ew;

/// <summary>
/// Cross-phase Seeker Kind contract (Kill-Web Plan Section 1.3): every guided missile exposes a
/// <see cref="SeekerType"/> and <c>EccmGrade</c> (0-1) so Chaff, Nulka, AECM, and HOJ all evaluate
/// against one shared countermeasure matrix (<see cref="CountermeasureRules"/>).
/// </summary>
public enum SeekerType
{
    /// <summary>Silent imaging infrared seeker (e.g. NSM): immune to RF chaff, Nulka, and RF AECM.</summary>
    PassiveIir = 0,
    /// <summary>Active RF radar seeker (e.g. Harpoon, SM-6 terminal ARH): vulnerable to Nulka, gated against static chaff.</summary>
    ActiveRf = 1,
    /// <summary>Semi-active RF homing seeker: vulnerable to Nulka/chaff/AECM on illumination frequency.</summary>
    SemiActiveRf = 2,
    /// <summary>Dual-mode RF + IIR seeker: requires both RF and IR disruption (half seduction from RF-only decoys).</summary>
    DualRfIir = 3,
    /// <summary>Anti-radiation homing seeker: homes on active radars/jammers, misses or coasts under EMCON silence.</summary>
    AntiRadiation = 4,
}

/// <summary>
/// Unified Seeker-vs-Countermeasure ECCM matrix and Hard-Kill / Soft-Kill deconfliction rules.
/// File: <c>res://weapons/ew/cm_rules.tres</c> (Tuning screen, F1).
/// Backward compatibility: <see cref="EnforceHardSoftFratricide"/> defaults to <c>false</c>.
/// </summary>
[GlobalClass]
public partial class CountermeasureRules : Resource, IReadout
{
    public const string DefaultPath = "res://weapons/ew/cm_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Countermeasures · Seeker ECCM & Deconfliction";

    [ExportGroup("Chaff vs Seeker")]
    /// <summary>Base seduction probability (0-1) of blooming static chaff against an ActiveRf seeker before ECCM Doppler gating. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float ChaffBaseSeductionRf = 0.35f;
    /// <summary>How strongly seeker EccmGrade degrades static chaff via Doppler velocity gate (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float ChaffEccmDegradation = 0.70f;
    /// <summary>Multiplier applied to RF-only chaff seduction against DualRfIir seekers (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float ChaffDualMultiplier = 0.50f;

    [ExportGroup("Nulka vs Seeker")]
    /// <summary>Base seduction probability (0-1) of a hovering Doppler-matched Mk 53 Nulka against an ActiveRf seeker. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float NulkaBaseSeductionRf = 0.78f;
    /// <summary>How strongly seeker EccmGrade degrades Nulka (0-1); low because Nulka matches ship Doppler velocity. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float NulkaEccmDegradation = 0.20f;
    /// <summary>Multiplier applied to RF-only Nulka seduction against DualRfIir seekers (0-1). Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float NulkaDualMultiplier = 0.50f;
    /// <summary>Maximum seduction probability bonus (0-1) when the defending ship executes a seduction turn away from Nulka's bearing. Estimate.</summary>
    [Export(PropertyHint.Range, "0,0.6,0.02")] public float SeductionTurnBonus = 0.35f;
    /// <summary>Ship turn-away separation angle (deg) from Nulka bearing relative to threat LOS at which full SeductionTurnBonus is achieved. Estimate.</summary>
    [Export(PropertyHint.Range, "10,90,5")] public float SeductionTurnMaxAngleDeg = 45f;

    [ExportGroup("AECM, HOJ & Anti-Radiation")]
    /// <summary>Maximum range degradation (0-1) applied by active shipboard RF AECM against an ActiveRf seeker without HOJ. Estimate.</summary>
    [Export(PropertyHint.Range, "0,0.9,0.02")] public float AecmBaseDegradationRf = 0.45f;
    /// <summary>Probability (0-1) that an AntiRadiation missile misses or coasts harmlessly when target ship enters EMCON silence. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float AntiRadiationSilenceMissChance = 0.90f;

    [ExportGroup("Hard-Kill / Soft-Kill Deconfliction")]
    /// <summary>Opt-in gate: when true, friendly ChaffCloud or active Jammer inside the fratricide cone degrades own interceptor Pk and doctrine holds chaff during terminal intercept.</summary>
    [Export] public bool EnforceHardSoftFratricide = false;
    /// <summary>Half-angle (deg) of the fratricide cone along the ship-to-threat / interceptor-to-threat axis. Estimate.</summary>
    [Export(PropertyHint.Range, "5,60,1")] public float FratricideConeDeg = 25f;
    /// <summary>Maximum distance (m) from defending ship / interceptor within which friendly chaff or active jamming causes hard/soft fratricide. Estimate.</summary>
    [Export(PropertyHint.Range, "500,15000,250")] public float FratricideRangeM = 6000f;
    /// <summary>Pk penalty (0-1) subtracted from own SM-6 or SeaRAM interceptor when friendly chaff/AECM intrudes on terminal guidance. Estimate.</summary>
    [Export(PropertyHint.Range, "0,0.8,0.02")] public float HardSoftPkPenalty = 0.25f;
    /// <summary>Terminal intercept window (s) during which ShipDoctrineController.SoftKillInhibitedByHardKill holds chaff launches. Estimate.</summary>
    [Export(PropertyHint.Range, "1,20,0.5")] public float HardKillTerminalWindowSec = 6.0f;

    private static CountermeasureRules _cached;
    private static CountermeasureRules _override;

    /// <summary>Returns the active rules resource (test override if set, else loaded from <see cref="DefaultPath"/>).</summary>
    public static CountermeasureRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath)
            ? ResourceLoader.Load<CountermeasureRules>(DefaultPath)
            : new CountermeasureRules();
        return _cached;
    }

    /// <summary>Test/scenario helper: temporarily swaps the active <see cref="CountermeasureRules"/> instance (pass null to restore).</summary>
    public static void SetOverride(CountermeasureRules rules) => _override = rules;

    /// <summary>Maps legacy free-text <c>IThreat.SeekerType</c> strings into the unified <see cref="SeekerType"/> enum.</summary>
    public static SeekerType ParseSeekerType(string freeText)
    {
        string s = freeText?.Trim() ?? "";
        if (s.Length == 0) return SeekerType.ActiveRf;
        if (s.Contains("ARM", StringComparison.OrdinalIgnoreCase)
            || s.Contains("AntiRad", StringComparison.OrdinalIgnoreCase)
            || s.Contains("HARM", StringComparison.OrdinalIgnoreCase))
            return SeekerType.AntiRadiation;
        if (s.Contains("Dual", StringComparison.OrdinalIgnoreCase)
            || (s.Contains("RF", StringComparison.OrdinalIgnoreCase) && s.Contains("IIR", StringComparison.OrdinalIgnoreCase)))
            return SeekerType.DualRfIir;
        if (s.Contains("SARH", StringComparison.OrdinalIgnoreCase)
            || s.Contains("SemiActive", StringComparison.OrdinalIgnoreCase))
            return SeekerType.SemiActiveRf;
        if (s.Equals("IIR", StringComparison.OrdinalIgnoreCase)
            || s.Contains("PassiveIir", StringComparison.OrdinalIgnoreCase)
            || s.Contains("Infrared", StringComparison.OrdinalIgnoreCase)
            || s.Equals("EO", StringComparison.OrdinalIgnoreCase))
            return SeekerType.PassiveIir;
        return SeekerType.ActiveRf;
    }

    /// <summary>
    /// Evaluates static chaff seduction probability (0-1) for a given seeker family and ECCM grade.
    /// PassiveIir and AntiRadiation are immune (0). ActiveRf is strongly degraded by EccmGrade (Doppler gate).
    /// DualRfIir takes half seduction from RF-only chaff.
    /// </summary>
    public float EvaluateChaffSeduction(SeekerType seeker, float eccmGrade, float cloudEffectiveness01 = 1f)
    {
        float eccm = Mathf.Clamp(eccmGrade, 0f, 1f);
        float eff = Mathf.Clamp(cloudEffectiveness01, 0f, 1f);
        if (eff <= 0f) return 0f;

        return seeker switch
        {
            SeekerType.PassiveIir => 0f,
            SeekerType.AntiRadiation => 0f,
            SeekerType.ActiveRf or SeekerType.SemiActiveRf =>
                Mathf.Clamp(ChaffBaseSeductionRf * (1f - eccm * ChaffEccmDegradation) * eff, 0f, 0.95f),
            SeekerType.DualRfIir =>
                Mathf.Clamp(ChaffBaseSeductionRf * (1f - eccm * ChaffEccmDegradation) * ChaffDualMultiplier * eff, 0f, 0.95f),
            _ => 0f,
        };
    }

    /// <summary>
    /// Computes the seduction turn bonus (0..<see cref="SeductionTurnBonus"/>) for a given angular
    /// separation (deg) opened by the defending ship turning away from the hovering Nulka decoy.
    /// </summary>
    public float ComputeSeductionTurnBonus(float turnAwayDeg)
    {
        if (turnAwayDeg <= 0f || SeductionTurnMaxAngleDeg <= 0.1f) return 0f;
        float share = Mathf.Clamp(turnAwayDeg / SeductionTurnMaxAngleDeg, 0f, 1f);
        return SeductionTurnBonus * share;
    }

    /// <summary>
    /// Computes the effective seduction turn-away angle (deg) from ship kinematics relative to Nulka and threat LOS.
    /// Positive when the ship is moving and angling away from the Nulka side of the threat-to-ship line.
    /// </summary>
    public static float ComputeSeductionTurnAngleDeg(
        Vector3 shipPos,
        Vector3 shipForward,
        float shipSpeedMps,
        Vector3 decoyPos,
        Vector3 threatPos)
    {
        if (shipSpeedMps < 1.5f) return 0f;
        Vector3 shipToThreat = (threatPos - shipPos) with { Y = 0f };
        Vector3 shipToDecoy = (decoyPos - shipPos) with { Y = 0f };
        Vector3 fwd = shipForward with { Y = 0f };
        if (shipToThreat.LengthSquared() < 1f || shipToDecoy.LengthSquared() < 1f || fwd.LengthSquared() < 1e-4f)
            return 0f;

        shipToThreat = shipToThreat.Normalized();
        shipToDecoy = shipToDecoy.Normalized();
        fwd = fwd.Normalized();

        // Lateral axis perpendicular to threat LOS pointing AWAY from the decoy
        Vector3 awayFromDecoy = shipToDecoy - shipToThreat * shipToDecoy.Dot(shipToThreat);
        if (awayFromDecoy.LengthSquared() < 1e-4f) return 0f;
        awayFromDecoy = (-awayFromDecoy).Normalized();

        // Ship moving away from decoy's side of the LOS opens angular separation between ship and Nulka
        float awayComponent = fwd.Dot(awayFromDecoy);
        if (awayComponent <= 0f) return 0f;

        float angleDeg = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(awayComponent, 0f, 1f)));
        // Scale down gently at very low headway (< 5 m/s)
        float speedFactor = Mathf.Clamp(shipSpeedMps / 5f, 0.25f, 1f);
        return angleDeg * speedFactor;
    }

    /// <summary>
    /// Evaluates hovering Mk 53 Nulka seduction probability (0-1) for a given seeker family, ECCM grade,
    /// and ship seduction turn-away angle.
    /// </summary>
    public float EvaluateNulkaSeduction(SeekerType seeker, float eccmGrade, float turnAwayDeg = 0f)
    {
        float eccm = Mathf.Clamp(eccmGrade, 0f, 1f);
        float bonus = ComputeSeductionTurnBonus(turnAwayDeg);

        return seeker switch
        {
            SeekerType.PassiveIir => 0f,
            SeekerType.AntiRadiation => 0f,
            SeekerType.ActiveRf or SeekerType.SemiActiveRf =>
                Mathf.Clamp(NulkaBaseSeductionRf * (1f - eccm * NulkaEccmDegradation) + bonus, 0f, 0.98f),
            SeekerType.DualRfIir =>
                Mathf.Clamp((NulkaBaseSeductionRf * (1f - eccm * NulkaEccmDegradation) + bonus) * NulkaDualMultiplier, 0f, 0.95f),
            _ => 0f,
        };
    }

    /// <summary>
    /// Evaluates shipboard RF AECM jammer effect on an incoming missile seeker.
    /// Returns <c>(rangeScale, locksOnJammer)</c>:
    /// - PassiveIir: immune (<c>(1, false)</c>).
    /// - ActiveRf/SemiActiveRf: if <paramref name="homeOnJam"/> and <paramref name="jammerActive"/>, locks onto jammer (<c>(1, true)</c>);
    ///   otherwise degrades seeker range by <see cref="AecmBaseDegradationRf"/> mitigated by ECCM.
    /// - DualRfIir: half degradation, or HOJ if enabled.
    /// - AntiRadiation: homes on active jammer (<c>(1, true)</c>).
    /// </summary>
    public (float rangeScale, bool locksOnJammer) EvaluateAecmEffect(
        SeekerType seeker,
        float eccmGrade,
        bool homeOnJam,
        bool jammerActive)
    {
        if (!jammerActive) return (1f, false);
        float eccm = Mathf.Clamp(eccmGrade, 0f, 1f);

        return seeker switch
        {
            SeekerType.PassiveIir => (1f, false),
            SeekerType.AntiRadiation => (1f, true),
            SeekerType.ActiveRf or SeekerType.SemiActiveRf =>
                homeOnJam
                    ? (1f, true)
                    : (Mathf.Clamp(1f - AecmBaseDegradationRf * (1f - eccm), 0.15f, 1f), false),
            SeekerType.DualRfIir =>
                homeOnJam
                    ? (1f, true)
                    : (Mathf.Clamp(1f - 0.5f * AecmBaseDegradationRf * (1f - eccm), 0.35f, 1f), false),
            _ => (1f, false),
        };
    }

    /// <summary>
    /// Evaluates whether an <see cref="SeekerType.AntiRadiation"/> missile maintains lock on its target.
    /// Returns <c>true</c> if the target has an active RF emitter; under EMCON silence returns <c>false</c>
    /// (coasts/misses with <see cref="AntiRadiationSilenceMissChance"/>).
    /// </summary>
    public bool EvaluateAntiRadiationLock(bool targetEmitting, float randomRoll01 = 0.5f)
    {
        if (targetEmitting) return true;
        return randomRoll01 >= AntiRadiationSilenceMissChance;
    }

    /// <summary>
    /// Pure-geometry Hard-Kill / Soft-Kill fratricide check: returns <see cref="HardSoftPkPenalty"/> when
    /// <see cref="EnforceHardSoftFratricide"/> is enabled and either a friendly chaff cloud lies inside
    /// <see cref="FratricideConeDeg"/> and <see cref="FratricideRangeM"/> along the ship-to-threat or
    /// interceptor-to-threat line, or a friendly jammer is active within <see cref="FratricideRangeM"/>.
    /// </summary>
    public float EvaluateHardSoftPkPenalty(
        Vector3 shipPos,
        Vector3 interceptorPos,
        Vector3 threatPos,
        IEnumerable<Vector3> friendlyChaffPositions,
        bool friendlyJammerActive)
    {
        if (!EnforceHardSoftFratricide) return 0f;

        float maxRange = Mathf.Max(FratricideRangeM, 1f);
        float maxConeRad = Mathf.DegToRad(Mathf.Clamp(FratricideConeDeg, 1f, 90f));

        if (friendlyJammerActive && shipPos.DistanceTo(threatPos) <= maxRange)
            return HardSoftPkPenalty;

        if (friendlyChaffPositions != null)
        {
            Vector3 shipToThreat = threatPos - shipPos;
            float shipDist = shipToThreat.Length();
            Vector3 shipDir = shipDist > 1f ? shipToThreat / shipDist : Vector3.Forward;

            Vector3 intToThreat = threatPos - interceptorPos;
            float intDist = intToThreat.Length();
            Vector3 intDir = intDist > 1f ? intToThreat / intDist : shipDir;

            foreach (Vector3 cloudPos in friendlyChaffPositions)
            {
                Vector3 shipToCloud = cloudPos - shipPos;
                float scDist = shipToCloud.Length();
                if (scDist <= maxRange && scDist > 1f && shipDir.AngleTo(shipToCloud / scDist) <= maxConeRad)
                    return HardSoftPkPenalty;

                Vector3 intToCloud = cloudPos - interceptorPos;
                float icDist = intToCloud.Length();
                if (icDist <= maxRange && icDist > 1f && intDir.AngleTo(intToCloud / icDist) <= maxConeRad)
                    return HardSoftPkPenalty;
            }
        }

        return 0f;
    }

    /// <summary>Live-scene wrapper for <see cref="EvaluateHardSoftPkPenalty"/> querying active <see cref="ChaffCloud.All"/> and <see cref="Jammer.All"/>.</summary>
    public float EvaluateHardSoftPkPenaltyLive(Ship defendingShip, Vector3 interceptorPos, Vector3 threatPos)
    {
        if (!EnforceHardSoftFratricide || defendingShip == null || !GodotObject.IsInstanceValid(defendingShip))
            return 0f;

        bool jammerActive = false;
        foreach (var j in Jammer.All)
        {
            if (!GodotObject.IsInstanceValid(j) || !j.Working || j.Ship == null) continue;
            if (j.Ship == defendingShip || j.Ship.Side == defendingShip.Side)
            {
                if (j.GlobalPosition.DistanceTo(threatPos) <= FratricideRangeM)
                {
                    jammerActive = true;
                    break;
                }
            }
        }

        List<Vector3> clouds = null;
        foreach (var c in ChaffCloud.All)
        {
            if (!GodotObject.IsInstanceValid(c) || !c.DecoyAlive) continue;
            if (c.OwnerShip == null || c.OwnerShip == defendingShip || c.OwnerShip.Side == defendingShip.Side)
            {
                clouds ??= new List<Vector3>();
                clouds.Add(c.DecoyPosition);
            }
        }

        return EvaluateHardSoftPkPenalty(defendingShip.GlobalPosition, interceptorPos, threatPos, clouds, jammerActive);
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Chaff vs ActiveRf (ECCM 0.25): {EvaluateChaffSeduction(SeekerType.ActiveRf, 0.25f) * 100f:0}% · ");
        sb.Append($"Nulka vs ActiveRf: {EvaluateNulkaSeduction(SeekerType.ActiveRf, 0.25f, 0f) * 100f:0}% ");
        sb.Append($"(45° seduction turn: {EvaluateNulkaSeduction(SeekerType.ActiveRf, 0.25f, 45f) * 100f:0}%).\n");
        sb.Append($"PassiveIir (NSM): 0% Chaff / 0% Nulka / 0% RF AECM · DualRfIir: {NulkaDualMultiplier * 100f:0}% RF-only · ");
        sb.Append($"ARM silence miss: {AntiRadiationSilenceMissChance * 100f:0}%.\n");
        sb.Append($"Hard/Soft fratricide: {(EnforceHardSoftFratricide ? "ACTIVE" : "OFF (default)")} ");
        sb.Append($"(cone ±{FratricideConeDeg:0}°, range {FratricideRangeM / 1000f:0.0} km, -{HardSoftPkPenalty * 100f:0}% Pk, inhibit {HardKillTerminalWindowSec:0.#} s).");
        return sb.ToString();
    }
}
