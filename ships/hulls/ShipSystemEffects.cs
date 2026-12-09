using System;
using Godot;

namespace NavalWargame.Ships.Hulls;

/// <summary>
/// Universal system-destruction evaluator for all ship classes (current and future).
/// Maps every hull-section system name into concrete gameplay consequences:
///   - Command / Steering (Bridge, Helm, Steering) -> turn authority, lookout, gun aim penalty
///   - Power (Generators*) -> radar power, VLS cadence, active ECM
///   - Sensors (Sonar, EO_Ball) -> hull sonar and optical/EO targeting
///   - Fire-Control Illuminators (Mk95*, SPG62*, XBandMast, Illuminator*) -> live SARH terminal channels
///   - Weapons (Gun, Mk110, Mk38*, CIWS*, VLS_F/VLS_A, ESSM*, MG*, Nulka*) -> hard-offline when destroyed
///   - Aviation (FlightDeck, Hangar*, Elevator_P/S) -> flight-deck lockout, hangar bay lockout, elevator loss
/// </summary>
public static class ShipSystemEffects
{
    public static bool HasSystem(Ship ship, string systemName)
    {
        var state = ship?.Damage?.State;
        return state != null && !string.IsNullOrEmpty(systemName) && state.Systems.ContainsKey(systemName);
    }

    /// <summary>Returns true if the named system is absent on this ship OR is currently operational.</summary>
    public static bool IsUpOrAbsent(Ship ship, string systemName)
    {
        var state = ship?.Damage?.State;
        if (state == null || string.IsNullOrEmpty(systemName)) return true;
        return !state.Systems.TryGetValue(systemName, out var st) || !st.Down;
    }

    /// <summary>Returns true if no systems match <paramref name="prefix"/> OR at least one matching system is operational.</summary>
    public static bool IsAnyPrefixUpOrAbsent(Ship ship, string prefix)
    {
        var state = ship?.Damage?.State;
        if (state == null || string.IsNullOrEmpty(prefix)) return true;
        bool found = false;
        foreach (var kv in state.Systems)
        {
            if (kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                found = true;
                if (!kv.Value.Down) return true;
            }
        }
        return !found;
    }

    /// <summary>Helm &amp; rudder turn-rate multiplier: Steering down = 0.15 (emergency screws), Bridge/Helm down = 0.50 (aft steering).</summary>
    public static float TurnAuthorityFactor(Ship ship)
    {
        if (!IsUpOrAbsent(ship, "Steering")) return 0.15f;
        if (!IsUpOrAbsent(ship, "Bridge") || !IsUpOrAbsent(ship, "Helm")) return 0.50f;
        return 1.0f;
    }

    /// <summary>True when visual bridge lookout is operational (Bridge &amp; Helm up).</summary>
    public static bool IsBridgeLookoutUp(Ship ship) =>
        IsUpOrAbsent(ship, "Bridge") && IsUpOrAbsent(ship, "Helm");

    /// <summary>True when EO/IR optical ball is operational (if fitted).</summary>
    public static bool IsEoSensorUp(Ship ship) => IsUpOrAbsent(ship, "EO_Ball");

    /// <summary>True when hull/bow sonar is operational (if fitted).</summary>
    public static bool IsSonarUp(Ship ship) => IsUpOrAbsent(ship, "Sonar");

    /// <summary>True when shipboard electrical generators are operational (if fitted).</summary>
    public static bool IsGeneratorsUp(Ship ship) => IsAnyPrefixUpOrAbsent(ship, "Generator");

    /// <summary>True when the ship's flight deck is operational (if fitted).</summary>
    public static bool IsFlightDeckUp(Ship ship) => IsUpOrAbsent(ship, "FlightDeck");

    /// <summary>True when the specified hangar bay (e.g. "P", "S", or generic "Hangar") is operational.</summary>
    public static bool IsHangarUp(Ship ship, string baySuffix = null)
    {
        if (!string.IsNullOrEmpty(baySuffix) && HasSystem(ship, $"Hangar_{baySuffix}"))
            return IsUpOrAbsent(ship, $"Hangar_{baySuffix}");
        return IsUpOrAbsent(ship, "Hangar");
    }

    /// <summary>True when the specified deck-edge aircraft elevator ("P" or "S") is operational.</summary>
    public static bool IsElevatorUp(Ship ship, string side) =>
        string.IsNullOrEmpty(side) || IsUpOrAbsent(ship, $"Elevator_{side}");

    /// <summary>Gun aiming spread multiplier from lost bridge/EO fire-control sensors (1.0 when healthy).</summary>
    public static float GunAimPenaltyFactor(Ship ship)
    {
        float f = 1.0f;
        if (!IsBridgeLookoutUp(ship)) f *= 1.35f;
        if (!IsEoSensorUp(ship)) f *= 1.25f;
        return f;
    }

    /// <summary>
    /// Fraction [0..1] of fitted fire-control illuminators (Mk95*, SPG62*, Illuminator*, XBandMast) still operational.
    /// Returns 1.0 if this ship's hull spec does not list discrete illuminator systems.
    /// </summary>
    public static float IlluminatorSurvivalFraction(Ship ship)
    {
        var state = ship?.Damage?.State;
        if (state == null) return 1.0f;
        int total = 0, up = 0;
        foreach (var kv in state.Systems)
        {
            string k = kv.Key;
            if (k.StartsWith("Mk95", StringComparison.OrdinalIgnoreCase)
                || k.StartsWith("SPG62", StringComparison.OrdinalIgnoreCase)
                || k.StartsWith("Illuminator", StringComparison.OrdinalIgnoreCase)
                || k.Equals("XBandMast", StringComparison.OrdinalIgnoreCase))
            {
                total++;
                if (!kv.Value.Down) up++;
            }
        }
        return total > 0 ? (float)up / total : 1.0f;
    }

    /// <summary>
    /// Universal weapon-system health check supporting exact mount names AND VLS bank/cell prefixes
    /// (e.g. "VLS_F_Cell_" -> checks "VLS_F", "VLS_A_Cell_" -> checks "VLS_A", "Gun" -> checks "Gun" / "Mk110").
    /// </summary>
    public static bool IsWeaponSystemUp(Ship ship, string systemOrMountKey)
    {
        var state = ship?.Damage?.State;
        if (state == null || string.IsNullOrEmpty(systemOrMountKey)) return true;

        // 1. Exact system match
        if (state.Systems.TryGetValue(systemOrMountKey, out var exact))
            return !exact.Down;

        // 2. VLS cell prefix -> bank mapping (VLS_F_Cell_ -> VLS_F, VLS_A_Cell_ -> VLS_A, ESSM_Fwd -> ESSM_Fwd)
        if (systemOrMountKey.StartsWith("VLS_F", StringComparison.OrdinalIgnoreCase) && state.Systems.TryGetValue("VLS_F", out var vlsF))
            return !vlsF.Down;
        if (systemOrMountKey.StartsWith("VLS_A", StringComparison.OrdinalIgnoreCase) && state.Systems.TryGetValue("VLS_A", out var vlsA))
            return !vlsA.Down;
        if (systemOrMountKey.Contains("ESSM_Fwd", StringComparison.OrdinalIgnoreCase) && state.Systems.TryGetValue("ESSM_Fwd", out var essmF))
            return !essmF.Down;
        if (systemOrMountKey.Contains("ESSM_Aft", StringComparison.OrdinalIgnoreCase) && state.Systems.TryGetValue("ESSM_Aft", out var essmA))
            return !essmA.Down;

        // 3. Generic Gun mount alias (Mk110 on LCS-2, Gun on Renhai/Warship)
        if (systemOrMountKey.Equals("Gun", StringComparison.OrdinalIgnoreCase) && state.Systems.TryGetValue("Mk110", out var mk110))
            return !mk110.Down;

        return true;
    }
}
