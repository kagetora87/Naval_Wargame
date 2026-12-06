using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ai.Opfor;

/// <summary>
/// Built-in Adaptive OpFor Operational Doctrine presets (Slice 4 Phase 5):
/// <list type="bullet">
///   <item><c>res://ai/opfor/doctrines/cautious_bastion.tres</c> — high TQ gate, strict EMCON, early preservation retreat (40%).</item>
///   <item><c>res://ai/opfor/doctrines/aggressive_saturation.tres</c> — lower TQ gate, SaturationFactor 1.6, heavy precursors, late retreat (20%).</item>
///   <item><c>res://ai/opfor/doctrines/asymmetric_gray_zone.tres</c> — aggressive MilitiaShadower masking, Shahed swarms, rapid TEL shoot-and-scoot.</item>
/// </list>
/// </summary>
public static class OpforPresets
{
    public const string DirPath = "res://ai/opfor/doctrines";
    public const string CautiousBastionPath = DirPath + "/cautious_bastion.tres";
    public const string AggressiveSaturationPath = DirPath + "/aggressive_saturation.tres";
    public const string AsymmetricGrayZonePath = DirPath + "/asymmetric_gray_zone.tres";

    public static readonly OpforDoctrine[] AllDoctrines =
    {
        OpforDoctrine.CautiousBastion,
        OpforDoctrine.AggressiveSaturation,
        OpforDoctrine.AsymmetricGrayZone,
    };

    public static string PathFor(OpforDoctrine doctrine) => doctrine switch
    {
        OpforDoctrine.CautiousBastion => CautiousBastionPath,
        OpforDoctrine.AggressiveSaturation => AggressiveSaturationPath,
        OpforDoctrine.AsymmetricGrayZone => AsymmetricGrayZonePath,
        _ => CautiousBastionPath,
    };

    public static string CliNameFor(OpforDoctrine doctrine) => doctrine switch
    {
        OpforDoctrine.CautiousBastion => "cautious_bastion",
        OpforDoctrine.AggressiveSaturation => "aggressive_saturation",
        OpforDoctrine.AsymmetricGrayZone => "asymmetric_gray_zone",
        _ => "cautious_bastion",
    };

    public static string DisplayLabelFor(OpforDoctrine doctrine) => doctrine switch
    {
        OpforDoctrine.CautiousBastion => "Cautious Bastion",
        OpforDoctrine.AggressiveSaturation => "Aggressive Saturation",
        OpforDoctrine.AsymmetricGrayZone => "Asymmetric Gray Zone",
        _ => "Cautious Bastion",
    };

    /// <summary>Parses a CLI or display doctrine name (e.g. <c>aggressive_saturation</c> or <c>AggressiveSaturation</c>).</summary>
    public static bool TryParse(string raw, out OpforDoctrine doctrine)
    {
        doctrine = OpforDoctrine.CautiousBastion;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string norm = raw.Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
        switch (norm)
        {
            case "cautious_bastion":
            case "cautiousbastion":
            case "cautious":
            case "bastion":
                doctrine = OpforDoctrine.CautiousBastion;
                return true;
            case "aggressive_saturation":
            case "aggressivesaturation":
            case "aggressive":
            case "saturation":
                doctrine = OpforDoctrine.AggressiveSaturation;
                return true;
            case "asymmetric_gray_zone":
            case "asymmetricgrayzone":
            case "asymmetric":
            case "gray_zone":
            case "grayzone":
                doctrine = OpforDoctrine.AsymmetricGrayZone;
                return true;
            default:
                return Enum.TryParse(raw.Trim(), ignoreCase: true, out doctrine);
        }
    }

    public static OpforRules CreateDefault(OpforDoctrine doctrine) => doctrine switch
    {
        OpforDoctrine.CautiousBastion => CreateCautiousBastion(),
        OpforDoctrine.AggressiveSaturation => CreateAggressiveSaturation(),
        OpforDoctrine.AsymmetricGrayZone => CreateAsymmetricGrayZone(),
        _ => CreateCautiousBastion(),
    };

    /// <summary>Cautious Bastion: high TQ gate, strict EMCON, early preservation retreat (40%), tight chokepoint defense.</summary>
    public static OpforRules CreateCautiousBastion() => new()
    {
        DisplayName = "OpFor Doctrine · Cautious Bastion",
        Enabled = false,
        RedSide = 1,
        Doctrine = OpforDoctrine.CautiousBastion,
        StrikeMaxErrorM = 1500f,
        FirmMinTrackQuality = 0.55f,
        FirmMinTq = 10,
        MinStrikeSalvoRatio = 1.2f,
        PreservationThreshold = 0.40f,
        EstimatedBlueSamEnvelopeKm = 32f,
        LobInvestigateRangeKm = 24f,
        ShadowRangeKm = 16f,
        MilitiaMaxSpeedKn = 14f,
        MilitiaRelayIntervalSec = 5f,
        RedLaunchEmconRangeKm = 60f,
        ManageRedEmcon = true,
        SaturationFactor = 1.15f,
        PrecursorArrivalOffsetSec = -15f,
        PrecursorWaveCount = 2,
        MultiAxisMinSeparationDeg = 45f,
        MultiAxisDoglegKm = 8f,
        StrikeReplanCooldownSec = 75f,
        CounterBatterySalvoCount = 2,
        CounterBatteryCooldownSec = 50f,
        BdaWindowSec = 90f,
        BdaSunkConfirmSec = 35f,
        FinisherSalvoMultiplier = 0.50f,
        WinchesterAmmoShare = 0.30f,
        RetreatHullFraction = 0.60f,
        RedTelAutoScoot = true,
    };

    /// <summary>Aggressive Saturation: lower TQ gate, SaturationFactor 1.6, heavy precursors & multi-axis raids, late retreat (20%).</summary>
    public static OpforRules CreateAggressiveSaturation() => new()
    {
        DisplayName = "OpFor Doctrine · Aggressive Saturation",
        Enabled = false,
        RedSide = 1,
        Doctrine = OpforDoctrine.AggressiveSaturation,
        StrikeMaxErrorM = 3500f,
        FirmMinTrackQuality = 0.30f,
        FirmMinTq = 4,
        MinStrikeSalvoRatio = 0.85f,
        PreservationThreshold = 0.20f,
        EstimatedBlueSamEnvelopeKm = 18f,
        LobInvestigateRangeKm = 36f,
        ShadowRangeKm = 12f,
        MilitiaMaxSpeedKn = 16f,
        MilitiaRelayIntervalSec = 3.5f,
        RedLaunchEmconRangeKm = 120f,
        ManageRedEmcon = false,
        SaturationFactor = 1.60f,
        PrecursorArrivalOffsetSec = -15f,
        PrecursorWaveCount = 6,
        MultiAxisMinSeparationDeg = 50f,
        MultiAxisDoglegKm = 10f,
        StrikeReplanCooldownSec = 45f,
        CounterBatterySalvoCount = 3,
        CounterBatteryCooldownSec = 35f,
        BdaWindowSec = 75f,
        BdaSunkConfirmSec = 25f,
        FinisherSalvoMultiplier = 0.65f,
        WinchesterAmmoShare = 0.15f,
        RetreatHullFraction = 0.35f,
        RedTelAutoScoot = true,
    };

    /// <summary>Asymmetric Gray Zone: MilitiaShadower AIS masking, coastal ambushes, Shahed attrition swarms, rapid TEL scoot.</summary>
    public static OpforRules CreateAsymmetricGrayZone() => new()
    {
        DisplayName = "OpFor Doctrine · Asymmetric Gray Zone",
        Enabled = false,
        RedSide = 1,
        Doctrine = OpforDoctrine.AsymmetricGrayZone,
        StrikeMaxErrorM = 2500f,
        FirmMinTrackQuality = 0.35f,
        FirmMinTq = 6,
        MinStrikeSalvoRatio = 0.90f,
        PreservationThreshold = 0.30f,
        EstimatedBlueSamEnvelopeKm = 24f,
        LobInvestigateRangeKm = 26f,
        ShadowRangeKm = 12f,
        MilitiaMaxSpeedKn = 16f,
        MilitiaRelayIntervalSec = 2.5f,
        MilitiaRelayErrorM = 250f,
        RedLaunchEmconRangeKm = 55f,
        ManageRedEmcon = true,
        SaturationFactor = 1.05f,
        PrecursorArrivalOffsetSec = -18f,
        PrecursorWaveCount = 8,
        MultiAxisMinSeparationDeg = 45f,
        MultiAxisDoglegKm = 7f,
        StrikeReplanCooldownSec = 55f,
        CounterBatterySalvoCount = 4,
        CounterBatteryCooldownSec = 30f,
        BdaWindowSec = 90f,
        BdaSunkConfirmSec = 30f,
        FinisherSalvoMultiplier = 0.45f,
        WinchesterAmmoShare = 0.25f,
        RetreatHullFraction = 0.50f,
        RedTelAutoScoot = true,
    };

    private static readonly Dictionary<OpforDoctrine, OpforRules> _presetCache = new();

    /// <summary>Loads a doctrine preset from its <c>.tres</c> file on disk (falling back to code defaults if absent).</summary>
    public static OpforRules Load(OpforDoctrine doctrine)
    {
        if (_presetCache.TryGetValue(doctrine, out var cached) && cached != null)
            return cached;
        string path = PathFor(doctrine);
        OpforRules res = ResourceLoader.Exists(path) ? ResourceLoader.Load<OpforRules>(path) : null;
        res ??= CreateDefault(doctrine);
        _presetCache[doctrine] = res;
        return res;
    }

    public static OpforRules LoadByName(string name) =>
        TryParse(name, out var d) ? Load(d) : Load(OpforDoctrine.CautiousBastion);

    /// <summary>
    /// Applies <paramref name="doctrine"/>'s parameters onto the active <see cref="OpforRules"/> instance
    /// (preserving current <see cref="OpforRules.Enabled"/> unless <paramref name="setEnabled"/> is provided).
    /// </summary>
    public static OpforRules Apply(OpforDoctrine doctrine, bool? setEnabled = null)
    {
        var preset = Load(doctrine);
        var active = OpforRules.Load();
        bool keepEnabled = setEnabled ?? active.Enabled;

        active.Doctrine = preset.Doctrine;
        active.Enabled = keepEnabled;
        active.StrikeMaxErrorM = preset.StrikeMaxErrorM;
        active.FirmMinTrackQuality = preset.FirmMinTrackQuality;
        active.FirmMinTq = preset.FirmMinTq;
        active.MinStrikeSalvoRatio = preset.MinStrikeSalvoRatio;
        active.PreservationThreshold = preset.PreservationThreshold;
        active.EstimatedBlueSamEnvelopeKm = preset.EstimatedBlueSamEnvelopeKm;
        active.LobInvestigateRangeKm = preset.LobInvestigateRangeKm;
        active.ShadowRangeKm = preset.ShadowRangeKm;
        active.MilitiaMaxSpeedKn = preset.MilitiaMaxSpeedKn;
        active.MilitiaRelayIntervalSec = preset.MilitiaRelayIntervalSec;
        active.MilitiaRelayErrorM = preset.MilitiaRelayErrorM;
        active.RedLaunchEmconRangeKm = preset.RedLaunchEmconRangeKm;
        active.ManageRedEmcon = preset.ManageRedEmcon;
        active.SaturationFactor = preset.SaturationFactor;
        active.PrecursorArrivalOffsetSec = preset.PrecursorArrivalOffsetSec;
        active.PrecursorWaveCount = preset.PrecursorWaveCount;
        active.MultiAxisMinSeparationDeg = preset.MultiAxisMinSeparationDeg;
        active.MultiAxisDoglegKm = preset.MultiAxisDoglegKm;
        active.StrikeReplanCooldownSec = preset.StrikeReplanCooldownSec;
        active.CounterBatterySalvoCount = preset.CounterBatterySalvoCount;
        active.CounterBatteryCooldownSec = preset.CounterBatteryCooldownSec;
        active.BdaWindowSec = preset.BdaWindowSec;
        active.BdaSunkConfirmSec = preset.BdaSunkConfirmSec;
        active.FinisherSalvoMultiplier = preset.FinisherSalvoMultiplier;
        active.WinchesterAmmoShare = preset.WinchesterAmmoShare;
        active.RetreatHullFraction = preset.RetreatHullFraction;
        active.RedTelAutoScoot = preset.RedTelAutoScoot;

        return active;
    }

    /// <summary>Creates/overwrites all three doctrine <c>.tres</c> files under <c>res://ai/opfor/doctrines/</c>.</summary>
    public static List<string> SaveAllPresets()
    {
        DirAccess.MakeDirRecursiveAbsolute(DirPath);
        var saved = new List<string>();
        foreach (var d in AllDoctrines)
        {
            string path = PathFor(d);
            var preset = CreateDefault(d);
            Error err = ResourceSaver.Save(preset, path);
            saved.Add($"{path}: {err}");
        }
        return saved;
    }
}
