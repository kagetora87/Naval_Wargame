using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Link;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;

namespace NavalWargame.Weapons;

/// <summary>
/// A ship-relative azimuth exclusion wedge in degrees clockwise from the bow
/// (0° = bow, 90° = starboard, 180° = stern, 270° = port).
/// </summary>
public readonly record struct BlindWedge(float CenterRelDeg, float HalfWidthDeg)
{
    public bool Contains(float relBearingDeg) =>
        HalfWidthDeg > 0f && EmconRules.IsBearingInSector(relBearingDeg, CenterRelDeg, HalfWidthDeg);
}

/// <summary>
/// Evaluates ship-relative superstructure blind arcs for point-defence launchers (SeaRAM),
/// CIWS mounts, and Aegis SPG-62 terminal illuminators.
/// </summary>
public static class BlindArcs
{
    private static readonly string[] DdgSpg62Mounts = { "SPG62_Fwd", "SPG62_Aft_P", "SPG62_Aft_S" };
    private static readonly string[] LhaMk95Mounts = { "Mk95_Fwd", "Mk95_Aft" };
    private static readonly Dictionary<(ulong ShipId, string Mount), BlindWedge[]> _overrides = new();

    /// <summary>Assigns custom relative-bearing blind wedges for a specific ship mount (or clears with null/empty).</summary>
    public static void SetMountWedges(Ship ship, string mountName, params BlindWedge[] wedges)
    {
        if (ship == null || string.IsNullOrEmpty(mountName)) return;
        var key = (ship.GetInstanceId(), mountName);
        if (wedges == null || wedges.Length == 0) _overrides.Remove(key);
        else _overrides[key] = wedges;
    }

    /// <summary>Clears all custom per-ship blind-arc overrides (used between tests).</summary>
    public static void ClearOverrides() => _overrides.Clear();

    /// <summary>
    /// Computes ship-relative horizontal bearing (0..360° clockwise from bow) to <paramref name="worldPos"/>.
    /// </summary>
    public static float RelativeBearingDeg(Ship ship, Vector3 worldPos)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return 0f;
        Vector3 local = ship.GlobalBasis.Inverse() * (worldPos - ship.GlobalPosition);
        if (local.X * local.X + local.Z * local.Z < 1e-8f) return 0f;
        return Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(local.X, -local.Z)), 360f);
    }

    /// <summary>
    /// Pure-math relative horizontal bearing (0..360° clockwise from bow) given <paramref name="shipHeadingDeg"/>
    /// (0° = North / -Z, clockwise) and positions.
    /// </summary>
    public static float RelativeBearingDeg(float shipHeadingDeg, Vector3 shipPos, Vector3 worldPos)
    {
        float trueBearing = EmconRules.BearingDeg(shipPos, worldPos);
        return Mathf.PosMod(trueBearing - shipHeadingDeg, 360f);
    }

    /// <summary>Returns the active exclusion wedges for <paramref name="mountName"/> on <paramref name="ship"/>.</summary>
    public static BlindWedge[] WedgesForMount(Ship ship, string mountName)
    {
        if (string.IsNullOrEmpty(mountName)) return Array.Empty<BlindWedge>();
        if (ship != null && GodotObject.IsInstanceValid(ship)
            && _overrides.TryGetValue((ship.GetInstanceId(), mountName), out var custom))
            return custom;

        var rules = CecRules.Load();
        if (mountName.Equals("SeaRAM", StringComparison.OrdinalIgnoreCase))
            return rules.AftSeaRamMaskHalfDeg > 0f ? new[] { new BlindWedge(0f, rules.AftSeaRamMaskHalfDeg) } : Array.Empty<BlindWedge>();
        if (mountName.Equals("CIWS_Aft", StringComparison.OrdinalIgnoreCase))
            return rules.AftCiwsMaskHalfDeg > 0f ? new[] { new BlindWedge(0f, rules.AftCiwsMaskHalfDeg) } : Array.Empty<BlindWedge>();
        if (mountName.Equals("CIWS_Fwd", StringComparison.OrdinalIgnoreCase))
            return rules.FwdCiwsMaskHalfDeg > 0f ? new[] { new BlindWedge(180f, rules.FwdCiwsMaskHalfDeg) } : Array.Empty<BlindWedge>();
        if (mountName.Equals("SPG62_Fwd", StringComparison.OrdinalIgnoreCase)
            || mountName.Equals("Mk95_Fwd", StringComparison.OrdinalIgnoreCase))
            return rules.FwdIlluminatorMaskHalfDeg > 0f ? new[] { new BlindWedge(180f, rules.FwdIlluminatorMaskHalfDeg) } : Array.Empty<BlindWedge>();
        if (mountName.Equals("SPG62_Aft_P", StringComparison.OrdinalIgnoreCase)
            || mountName.Equals("SPG62_Aft_S", StringComparison.OrdinalIgnoreCase)
            || mountName.Equals("Mk95_Aft", StringComparison.OrdinalIgnoreCase))
            return rules.AftIlluminatorMaskHalfDeg > 0f ? new[] { new BlindWedge(0f, rules.AftIlluminatorMaskHalfDeg) } : Array.Empty<BlindWedge>();

        return Array.Empty<BlindWedge>();
    }

    /// <summary>
    /// True when <paramref name="threatPos"/> lies inside a superstructure blind arc for <paramref name="mountName"/>
    /// on <paramref name="ship"/>.
    /// </summary>
    public static bool IsMasked(Ship ship, string mountName, Vector3 threatPos, out float relBearingDeg)
    {
        relBearingDeg = RelativeBearingDeg(ship, threatPos);
        var rules = CecRules.Load();
        if (!rules.EnforceBlindArcs) return false;
        var wedges = WedgesForMount(ship, mountName);
        for (int i = 0; i < wedges.Length; i++)
            if (wedges[i].Contains(relBearingDeg)) return true;
        return false;
    }

    /// <summary>
    /// Pure-math blind-arc check using explicit ship heading and position (no scene transform required).
    /// </summary>
    public static bool IsMasked(
        float shipHeadingDeg,
        Vector3 shipPos,
        string mountName,
        Vector3 threatPos,
        out float relBearingDeg,
        Ship shipForOverrides = null)
    {
        relBearingDeg = RelativeBearingDeg(shipHeadingDeg, shipPos, threatPos);
        var rules = CecRules.Load();
        if (!rules.EnforceBlindArcs) return false;
        var wedges = WedgesForMount(shipForOverrides, mountName);
        for (int i = 0; i < wedges.Length; i++)
            if (wedges[i].Contains(relBearingDeg)) return true;
        return false;
    }

    /// <summary>
    /// Returns how many terminal SARH illuminators on <paramref name="ship"/> can bear on <paramref name="targetPos"/>
    /// without being damaged or masked by superstructure blind arcs, capped by <paramref name="maxIlluminators"/>.
    /// </summary>
    public static int AvailableIlluminatorsForTarget(Ship ship, Vector3 targetPos, int maxIlluminators)
    {
        if (maxIlluminators <= 0) return 0;
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return maxIlluminators;

        string mp = ship.ModelPath ?? "";
        var rules = CecRules.Load();

        bool isDdg = mp.Contains("ddg51", StringComparison.OrdinalIgnoreCase)
            || (ship.Rig?.Mounts.ContainsKey("SPG62_Fwd") ?? false);
        if (isDdg)
        {
            int clear = 0;
            for (int i = 0; i < DdgSpg62Mounts.Length; i++)
            {
                string m = DdgSpg62Mounts[i];
                if (!DamageSystem.IsUp(ship, m)) continue;
                if (rules.EnforceBlindArcs && IsMasked(ship, m, targetPos, out _)) continue;
                clear++;
            }
            return Mathf.Min(maxIlluminators, clear);
        }

        if (mp.Contains("lha", StringComparison.OrdinalIgnoreCase))
        {
            int clear = 0;
            for (int i = 0; i < LhaMk95Mounts.Length; i++)
            {
                string m = LhaMk95Mounts[i];
                if (!DamageSystem.IsUp(ship, m)) continue;
                if (rules.EnforceBlindArcs && IsMasked(ship, m, targetPos, out _)) continue;
                clear++;
            }
            return Mathf.Min(maxIlluminators, clear);
        }

        if (mp.Contains("type054b", StringComparison.OrdinalIgnoreCase)
            || mp.Contains("renhai", StringComparison.OrdinalIgnoreCase)
            || mp.Contains("luyang3", StringComparison.OrdinalIgnoreCase))
        {
            // Type 054B / Type 052D Luyang III / Type 055 Renhai use 360-degree mast/AESA ICWI channels (tied to radar health)
            return DamageSystem.IsUp(ship, "Radar") ? maxIlluminators : 0;
        }

        return maxIlluminators;
    }

    /// <summary>Returns the physical trainable illuminator mount names on <paramref name="ship"/> that can bear on <paramref name="targetPos"/>.</summary>
    public static void GetClearIlluminatorMounts(Ship ship, Vector3 targetPos, List<string> dst)
    {
        dst.Clear();
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return;
        string mp = ship.ModelPath ?? "";
        bool isDdg = mp.Contains("ddg51", StringComparison.OrdinalIgnoreCase)
            || (ship.Rig?.Mounts.ContainsKey("SPG62_Fwd") ?? false);
        if (!isDdg) return;
        var rules = CecRules.Load();
        for (int i = 0; i < DdgSpg62Mounts.Length; i++)
        {
            string m = DdgSpg62Mounts[i];
            if (!DamageSystem.IsUp(ship, m)) continue;
            if (rules.EnforceBlindArcs && IsMasked(ship, m, targetPos, out _)) continue;
            dst.Add(m);
        }
    }
}
