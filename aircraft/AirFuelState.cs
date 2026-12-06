using System;
using Godot;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Ships.Mobility;

namespace NavalWargame.Aircraft;

/// <summary>
/// Pure-C# fixed-wing aircraft fuel endurance, afterburner burn, external drop-tank management,
/// and dynamic Joker/Bingo fuel calculator.
/// Burns external drop tanks before internal fuel, supports jettisoning tanks in combat to shed
/// drag and weight, and emits <see cref="JokerReached"/> and <see cref="BingoReached"/>.
/// </summary>
public sealed class AirFuelState
{
    public const float KnotToMps = MobilitySettings.Knot;

    public float EmptyWeightKg { get; set; } = 16380f;
    public float OrdnanceKg { get; set; } = 1600f;

    public float InternalFuelKg { get; set; } = 7200f;
    public float MaxInternalFuelKg { get; set; } = 7200f;

    public float ExternalFuelKg { get; set; } = 0f;
    public float MaxExternalFuelKg { get; set; } = 0f;
    public float DropTankDryKg { get; set; } = 0f;
    public float DropTankDragFactor { get; set; } = 0.10f;
    public bool HasDropTanks { get; set; } = false;

    public float CruiseBurnKgPerMin { get; set; } = 55f;
    public float AfterburnerMultiplier { get; set; } = 4.2f;
    public float TransitSpeedKn { get; set; } = 450f;
    public float DashSpeedKn { get; set; } = 900f;
    public float ReserveFuelMargin { get; set; } = 0.15f;
    public float JokerBingoFactor { get; set; } = 1.25f;

    public bool AfterburnerActive { get; set; }

    public float TransitSpeedMps => Mathf.Max(TransitSpeedKn, 50f) * KnotToMps;
    public float DashSpeedMps => Mathf.Max(DashSpeedKn, TransitSpeedKn) * KnotToMps;

    public float TotalFuelKg => Mathf.Max(0f, InternalFuelKg) + Mathf.Max(0f, ExternalFuelKg);
    public float MaxTotalFuelKg => Mathf.Max(0f, MaxInternalFuelKg) + (HasDropTanks ? Mathf.Max(0f, MaxExternalFuelKg) : 0f);
    public float FuelFraction01 => MaxTotalFuelKg > 0f ? Mathf.Clamp(TotalFuelKg / MaxTotalFuelKg, 0f, 1f) : 0f;
    public float InternalFuelFraction01 => MaxInternalFuelKg > 0f ? Mathf.Clamp(InternalFuelKg / MaxInternalFuelKg, 0f, 1f) : 0f;
    public float InternalFuelSpaceKg => Mathf.Max(0f, MaxInternalFuelKg - InternalFuelKg);
    public bool IsEmpty => TotalFuelKg <= 0.01f;

    public float CurrentWeightKg =>
        Mathf.Max(0f, EmptyWeightKg + InternalFuelKg + ExternalFuelKg + (HasDropTanks ? DropTankDryKg : 0f) + OrdnanceKg);

    public float LastBingoFuelKg { get; private set; }
    public float LastJokerFuelKg { get; private set; }
    public bool JokerReachedFlag { get; private set; }
    public bool BingoReachedFlag { get; private set; }
    private bool _exhaustedEmitted;

    public event Action<AirFuelState> JokerReached;
    public event Action<AirFuelState> BingoReached;
    public event Action<AirFuelState> DropTanksJettisoned;
    public event Action<AirFuelState> FuelExhausted;

    public static AirFuelState FromLoadout(AircraftLoadout loadout, float? internalFuelOverrideKg = null, bool withExternalTanks = true)
    {
        if (loadout == null) return new AirFuelState();
        bool tanks = withExternalTanks && (loadout.ExternalFuelKg > 0f || loadout.DropTankDryKg > 0f);
        float intMax = Mathf.Max(loadout.InternalFuelKg, 1f);
        float intFuel = internalFuelOverrideKg.HasValue ? Mathf.Clamp(internalFuelOverrideKg.Value, 0f, intMax) : intMax;
        return new AirFuelState
        {
            EmptyWeightKg = loadout.EmptyWeightKg,
            OrdnanceKg = loadout.OrdnanceKg + loadout.OffloadFuelKg,
            MaxInternalFuelKg = intMax,
            InternalFuelKg = intFuel,
            MaxExternalFuelKg = tanks ? Mathf.Max(loadout.ExternalFuelKg, 0f) : 0f,
            ExternalFuelKg = tanks ? Mathf.Max(loadout.ExternalFuelKg, 0f) : 0f,
            DropTankDryKg = tanks ? Mathf.Max(loadout.DropTankDryKg, 0f) : 0f,
            DropTankDragFactor = Mathf.Max(loadout.DropTankDragFactor, 0f),
            HasDropTanks = tanks,
            CruiseBurnKgPerMin = Mathf.Max(loadout.CruiseBurnKgPerMin, 1f),
            AfterburnerMultiplier = Mathf.Max(loadout.AfterburnerMultiplier, 1f),
            TransitSpeedKn = Mathf.Max(loadout.TransitSpeedKn, 100f),
            DashSpeedKn = Mathf.Max(loadout.DashSpeedKn, loadout.TransitSpeedKn),
            ReserveFuelMargin = Mathf.Clamp(loadout.ReserveFuelMargin, 0.01f, 0.50f),
            JokerBingoFactor = Airbase.AirWingRules.Load().DefaultJokerBingoFactor,
        };
    }

    public static AirFuelState FromAircraftSettings(AircraftSettings settings)
    {
        float cruiseKn = settings != null ? settings.CruiseSpeed / KnotToMps : 370f;
        return new AirFuelState
        {
            EmptyWeightKg = 62730f,
            OrdnanceKg = 2270f,
            MaxInternalFuelKg = 20000f,
            InternalFuelKg = 20000f,
            CruiseBurnKgPerMin = 48f,
            AfterburnerMultiplier = 1.6f,
            TransitSpeedKn = cruiseKn,
            DashSpeedKn = cruiseKn * 1.2f,
            ReserveFuelMargin = Airbase.AirWingRules.Load().DefaultReserveFuelMargin,
            JokerBingoFactor = Airbase.AirWingRules.Load().DefaultJokerBingoFactor,
        };
    }

    /// <summary>Instantaneous fuel burn rate (kg/min), accounting for afterburner and drop-tank drag.</summary>
    public float CurrentBurnKgPerMin(bool? afterburnerOverride = null)
    {
        bool ab = afterburnerOverride ?? AfterburnerActive;
        float abMult = ab ? Mathf.Max(AfterburnerMultiplier, 1f) : 1f;
        float dragMult = HasDropTanks ? (1f + Mathf.Max(DropTankDragFactor, 0f)) : 1f;
        return Mathf.Max(CruiseBurnKgPerMin, 0.01f) * abMult * dragMult;
    }

    /// <summary>Advances fuel burn by <paramref name="dtSec"/> seconds; drains external drop tanks first, then internal fuel.</summary>
    public float Step(float dtSec, bool? afterburnerOverride = null)
    {
        if (dtSec <= 0f || IsEmpty) return 0f;

        float requested = CurrentBurnKgPerMin(afterburnerOverride) * (dtSec / 60f);
        float burned = 0f;

        if (ExternalFuelKg > 0f)
        {
            float extDraw = Mathf.Min(ExternalFuelKg, requested);
            ExternalFuelKg = Mathf.Max(0f, ExternalFuelKg - extDraw);
            burned += extDraw;
            requested -= extDraw;
        }

        if (requested > 0f && InternalFuelKg > 0f)
        {
            float intDraw = Mathf.Min(InternalFuelKg, requested);
            InternalFuelKg = Mathf.Max(0f, InternalFuelKg - intDraw);
            burned += intDraw;
        }

        if (IsEmpty && !_exhaustedEmitted)
        {
            _exhaustedEmitted = true;
            FuelExhausted?.Invoke(this);
        }
        return burned;
    }

    /// <summary>Jettisons external drop tanks (and any remaining fuel in them) to shed drag and weight.</summary>
    public float JettisonDropTanks()
    {
        if (!HasDropTanks) return 0f;
        float shedKg = Mathf.Max(0f, ExternalFuelKg) + Mathf.Max(0f, DropTankDryKg);
        HasDropTanks = false;
        ExternalFuelKg = 0f;
        MaxExternalFuelKg = 0f;
        DropTankDryKg = 0f;
        DropTanksJettisoned?.Invoke(this);
        return shedKg;
    }

    /// <summary>Accepts aerial refueling transfer into internal tanks first (then external tanks if still mounted). Returns kg accepted.</summary>
    public float ReceiveFuelKg(float amountKg)
    {
        if (amountKg <= 0f) return 0f;
        float accepted = 0f;

        if (InternalFuelKg < MaxInternalFuelKg)
        {
            float add = Mathf.Min(amountKg, MaxInternalFuelKg - InternalFuelKg);
            InternalFuelKg += add;
            accepted += add;
            amountKg -= add;
        }

        if (amountKg > 0f && HasDropTanks && ExternalFuelKg < MaxExternalFuelKg)
        {
            float addExt = Mathf.Min(amountKg, MaxExternalFuelKg - ExternalFuelKg);
            ExternalFuelKg += addExt;
            accepted += addExt;
        }

        if (accepted > 0f && !IsEmpty)
            _exhaustedEmitted = false;
        return accepted;
    }

    /// <summary>Dynamic Bingo fuel (kg) needed to return <paramref name="distanceToBaseM"/> at cruise speed plus <see cref="ReserveFuelMargin"/>.</summary>
    public float ComputeBingoFuelKg(float distanceToBaseM)
    {
        float distM = Mathf.Max(distanceToBaseM, 0f);
        float minsHome = distM / (TransitSpeedMps * 60f);
        float transitFuelKg = minsHome * CurrentBurnKgPerMin(afterburnerOverride: false);
        float baseReserveKg = MaxInternalFuelKg * ReserveFuelMargin;
        return transitFuelKg * (1f + ReserveFuelMargin) + baseReserveKg;
    }

    /// <summary>Dynamic Joker fuel (kg) = <see cref="ComputeBingoFuelKg"/> × <see cref="JokerBingoFactor"/> (default 1.25x).</summary>
    public float ComputeJokerFuelKg(float distanceToBaseM) => ComputeBingoFuelKg(distanceToBaseM) * JokerBingoFactor;

    /// <summary>Remaining flight time (min) at current or specified burn mode.</summary>
    public float MinutesRemaining(bool? afterburnerOverride = null) =>
        TotalFuelKg / Mathf.Max(CurrentBurnKgPerMin(afterburnerOverride), 0.01f);

    /// <summary>Remaining range (km) at cruise or dash speed.</summary>
    public float RangeRemainingKm(bool? afterburnerOverride = null)
    {
        bool ab = afterburnerOverride ?? AfterburnerActive;
        float spdMps = ab ? DashSpeedMps : TransitSpeedMps;
        return (MinutesRemaining(ab) * 60f * spdMps) / 1000f;
    }

    /// <summary>Recomputes Bingo/Joker for <paramref name="distanceToBaseM"/> and emits events on crossing.</summary>
    public void EvaluateThresholds(float distanceToBaseM)
    {
        LastBingoFuelKg = ComputeBingoFuelKg(distanceToBaseM);
        LastJokerFuelKg = LastBingoFuelKg * JokerBingoFactor;

        if (TotalFuelKg <= LastJokerFuelKg)
        {
            if (!JokerReachedFlag)
            {
                JokerReachedFlag = true;
                JokerReached?.Invoke(this);
            }
        }
        else if (TotalFuelKg > LastJokerFuelKg * 1.05f)
        {
            JokerReachedFlag = false;
        }

        if (TotalFuelKg <= LastBingoFuelKg)
        {
            if (!BingoReachedFlag)
            {
                BingoReachedFlag = true;
                BingoReached?.Invoke(this);
            }
        }
        else if (TotalFuelKg > LastBingoFuelKg * 1.05f)
        {
            BingoReachedFlag = false;
        }
    }
}
