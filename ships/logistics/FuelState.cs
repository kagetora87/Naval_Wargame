using System;
using Godot;

namespace NavalWargame.Ships.Logistics;

/// <summary>
/// Pure-C# speed-cubed ship fuel endurance model:
///   burn(v) = HotelLoadTonsPerHour + CruiseBurnTonsPerHour * (v / CruiseKnots)^3.
/// Exposes <see cref="HoursRemaining"/> and <see cref="RangeRemainingNm"/>. Nuclear submarines
/// (<see cref="IsNuclear"/> = true) have unlimited endurance.
/// </summary>
public sealed class FuelState
{
    public float FuelTons { get; set; }
    public float MaxFuelTons { get; set; }
    public float CruiseKnots { get; set; } = 15f;
    public float CruiseBurnTonsPerHour { get; set; } = 2.2f;
    public float HotelLoadTonsPerHour { get; set; } = 0.4f;
    public bool IsNuclear { get; set; }

    public bool IsEmpty => !IsNuclear && FuelTons <= 1e-5f;
    public float FuelFraction01 => IsNuclear ? 1f : MaxFuelTons > 0f ? Mathf.Clamp(FuelTons / MaxFuelTons, 0f, 1f) : 0f;
    public float FuelSpaceTons => IsNuclear ? 0f : Mathf.Max(0f, MaxFuelTons - FuelTons);

    /// <summary>Propulsion-only fuel burn rate (t/h) following the cubic admiralty power law.</summary>
    public float PropulsionBurnTonsPerHour(float speedKn)
    {
        if (IsNuclear || speedKn <= 0f || CruiseKnots <= 0f) return 0f;
        float ratio = speedKn / CruiseKnots;
        return Mathf.Max(CruiseBurnTonsPerHour, 0f) * ratio * ratio * ratio;
    }

    /// <summary>Total fuel burn rate (t/h) including hotel electrical load plus speed-cubed propulsion.</summary>
    public float BurnRateTonsPerHour(float speedKn)
    {
        if (IsNuclear) return 0f;
        return Mathf.Max(HotelLoadTonsPerHour, 0f) + PropulsionBurnTonsPerHour(speedKn);
    }

    /// <summary>Hours of endurance remaining at <paramref name="speedKn"/>.</summary>
    public float HoursRemaining(float speedKn)
    {
        if (IsNuclear) return float.PositiveInfinity;
        if (FuelTons <= 0f) return 0f;
        float burn = BurnRateTonsPerHour(speedKn);
        return burn > 1e-6f ? FuelTons / burn : float.PositiveInfinity;
    }

    /// <summary>Nautical miles of range remaining at <paramref name="speedKn"/>.</summary>
    public float RangeRemainingNm(float speedKn)
    {
        if (IsNuclear) return float.PositiveInfinity;
        if (speedKn <= 0f || FuelTons <= 0f) return 0f;
        return HoursRemaining(speedKn) * speedKn;
    }

    /// <summary>Consumes fuel over <paramref name="dtSeconds"/> at <paramref name="speedKn"/>. Returns tons burned.</summary>
    public float Step(float dtSeconds, float speedKn)
    {
        if (dtSeconds <= 0f || IsNuclear || FuelTons <= 0f) return 0f;
        float burn = BurnRateTonsPerHour(speedKn) * (dtSeconds / 3600f);
        float used = Mathf.Min(FuelTons, burn);
        FuelTons -= used;
        return used;
    }

    /// <summary>Adds up to <paramref name="addTons"/> into the tank (clamped to <see cref="MaxFuelTons"/>). Returns tons added.</summary>
    public float Refuel(float addTons)
    {
        if (addTons <= 0f || IsNuclear) return 0f;
        float added = Mathf.Min(FuelSpaceTons, addTons);
        FuelTons += added;
        return added;
    }

    public static FuelState CreateFor(Ship ship, LogisticsRules rules = null)
    {
        var fs = new FuelState();
        fs.ConfigureFor(ship, rules ?? LogisticsRules.Load(), refillToFull: true);
        return fs;
    }

    public void ConfigureFor(Ship ship, LogisticsRules rules, bool refillToFull = false)
    {
        rules ??= LogisticsRules.Load();
        if (ship is Submarine)
        {
            IsNuclear = true;
            MaxFuelTons = 0f;
            FuelTons = 0f;
            CruiseKnots = 20f;
            CruiseBurnTonsPerHour = 0f;
            HotelLoadTonsPerHour = 0f;
            return;
        }

        IsNuclear = false;
        string mp = ship?.ModelPath ?? "";
        string nm = ship?.Name ?? "";
        bool isClf = ship != null && ClfShip.Find(ship) != null;
        if (isClf)
        {
            MaxFuelTons = rules.ClfMaxFuelTons;
            CruiseKnots = rules.ClfCruiseKnots;
            CruiseBurnTonsPerHour = rules.ClfCruiseBurnTonsPerHour;
            HotelLoadTonsPerHour = rules.ClfHotelLoadTonsPerHour;
        }
        else if (mp.Contains("ddg51", StringComparison.OrdinalIgnoreCase) || nm.Contains("DDG", StringComparison.OrdinalIgnoreCase))
        {
            MaxFuelTons = rules.DdgMaxFuelTons;
            CruiseKnots = rules.DdgCruiseKnots;
            CruiseBurnTonsPerHour = rules.DdgCruiseBurnTonsPerHour;
            HotelLoadTonsPerHour = rules.DdgHotelLoadTonsPerHour;
        }
        else if (mp.Contains("lcs2", StringComparison.OrdinalIgnoreCase) || nm.Contains("LCS", StringComparison.OrdinalIgnoreCase))
        {
            MaxFuelTons = rules.LcsMaxFuelTons;
            CruiseKnots = rules.LcsCruiseKnots;
            CruiseBurnTonsPerHour = rules.LcsCruiseBurnTonsPerHour;
            HotelLoadTonsPerHour = rules.LcsHotelLoadTonsPerHour;
        }
        else
        {
            MaxFuelTons = rules.DefaultMaxFuelTons;
            CruiseKnots = rules.DefaultCruiseKnots;
            CruiseBurnTonsPerHour = rules.DefaultCruiseBurnTonsPerHour;
            HotelLoadTonsPerHour = rules.DefaultHotelLoadTonsPerHour;
        }

        if (refillToFull || FuelTons > MaxFuelTons)
            FuelTons = MaxFuelTons;
    }
}
