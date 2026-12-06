using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Hulls;

/// <summary>Standing commander-level Damage Control priority policy (zero locker micromanagement).</summary>
public enum DcPolicy
{
    /// <summary>BoundaryCoolMagazine &gt; Dewater &gt; FightFire &gt; RepairCombatSystem &gt; RepairPropulsion.</summary>
    Standard = 0,
    /// <summary>BoundaryCoolMagazine &gt; RepairCombatSystem &gt; FightFire &gt; Dewater &gt; RepairPropulsion.</summary>
    FightThrough = 1,
    /// <summary>BoundaryCoolMagazine &gt; Dewater &gt; FightFire &gt; RepairPropulsion &gt; RepairCombatSystem.</summary>
    SaveTheShip = 2,
}

/// <summary>Standing automatic Electrical Power &amp; Chilled Water load-shedding policy.</summary>
public enum LoadShedPolicy
{
    /// <summary>Allocates Power/CW to SPY Radar + VLS first; sheds AECM then caps SpeedFactor.</summary>
    CombatFirst = 0,
    /// <summary>Preserves Propulsion + VLS; drops SPY Radar to reduced-power factor and sheds AECM.</summary>
    MobilityFirst = 1,
    /// <summary>Scales all consumers proportionally to available Power/CW capacity.</summary>
    Balanced = 2,
}

/// <summary>Work queue categories assigned greedily to finite Repair Lockers each tick.</summary>
public enum DcTaskKind
{
    BoundaryCoolMagazine = 0,
    Dewater = 1,
    FightFire = 2,
    RepairCombatSystem = 3,
    RepairPropulsion = 4,
}

/// <summary>Snapshot of one Repair Locker's active assignment on the current tick.</summary>
public readonly record struct DcAssignment(int LockerIndex, DcTaskKind Task, int SectionIndex, string TargetName);

/// <summary>
/// Pure C# Priority-Policy Damage Control allocator and Magazine Boundary Cooling / Cook-Off engine.
/// Runs inside <see cref="HullState.Step"/> when <see cref="FightHurtRules.Enabled"/> is true.
/// </summary>
public static class DcAllocator
{
    private static readonly DcTaskKind[] OrderStandard =
    {
        DcTaskKind.BoundaryCoolMagazine,
        DcTaskKind.Dewater,
        DcTaskKind.FightFire,
        DcTaskKind.RepairCombatSystem,
        DcTaskKind.RepairPropulsion,
    };

    private static readonly DcTaskKind[] OrderFightThrough =
    {
        DcTaskKind.BoundaryCoolMagazine,
        DcTaskKind.RepairCombatSystem,
        DcTaskKind.FightFire,
        DcTaskKind.Dewater,
        DcTaskKind.RepairPropulsion,
    };

    private static readonly DcTaskKind[] OrderSaveTheShip =
    {
        DcTaskKind.BoundaryCoolMagazine,
        DcTaskKind.Dewater,
        DcTaskKind.FightFire,
        DcTaskKind.RepairPropulsion,
        DcTaskKind.RepairCombatSystem,
    };

    public static DcTaskKind[] PriorityOrder(DcPolicy policy) => policy switch
    {
        DcPolicy.FightThrough => OrderFightThrough,
        DcPolicy.SaveTheShip => OrderSaveTheShip,
        _ => OrderStandard,
    };

    /// <summary>Resolves finite Repair Locker count for a ship hull class (-1 override forces 0 lockers for tests).</summary>
    public static int ResolveLockerCount(HullState state, FightHurtRules rules)
    {
        if (state.RepairLockerCountOverride < 0) return 0;
        if (state.RepairLockerCountOverride > 0) return state.RepairLockerCountOverride;
        string name = state.Hull?.DisplayName ?? "";
        string path = state.Hull?.ResourcePath ?? "";
        if (name.Contains("DDG", StringComparison.OrdinalIgnoreCase) || path.Contains("ddg", StringComparison.OrdinalIgnoreCase))
            return rules.DefaultDdgLockers;
        if (name.Contains("LCS", StringComparison.OrdinalIgnoreCase) || path.Contains("lcs", StringComparison.OrdinalIgnoreCase))
            return rules.DefaultLcsLockers;
        if (name.Contains("SSN", StringComparison.OrdinalIgnoreCase) || name.Contains("Sub", StringComparison.OrdinalIgnoreCase))
            return rules.DefaultSubLockers;
        return Mathf.Max(state.Hull?.DamageControlTeams ?? 2, 1);
    }

    /// <summary>True if a section houses a VLS / missile magazine.</summary>
    public static bool IsMagazineSection(HullState state, HullState.Section s)
    {
        if (s?.S == null) return false;
        foreach (string sys in s.S.Systems)
        {
            if (sys.Contains("vls", StringComparison.OrdinalIgnoreCase)
                || sys.Contains("missile", StringComparison.OrdinalIgnoreCase)
                || sys.Contains("mag", StringComparison.OrdinalIgnoreCase)
                || sys.Contains("torpedo", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return s.S.DisplayName.Contains("Magazine", StringComparison.OrdinalIgnoreCase)
            || s.S.DisplayName.Contains("VLS", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True if a system name represents propulsion / engineering / steering.</summary>
    public static bool IsPropulsionOrEngineeringSystem(HullState state, string sysName)
    {
        if (string.IsNullOrEmpty(sysName)) return false;
        if (state.Hull?.PropulsionSystems != null)
        {
            foreach (string p in state.Hull.PropulsionSystems)
                if (string.Equals(p, sysName, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return sysName.Contains("eng", StringComparison.OrdinalIgnoreCase)
            || sysName.Contains("gen", StringComparison.OrdinalIgnoreCase)
            || sysName.Contains("prop", StringComparison.OrdinalIgnoreCase)
            || sysName.Contains("steer", StringComparison.OrdinalIgnoreCase)
            || sysName.Contains("shaft", StringComparison.OrdinalIgnoreCase)
            || sysName.Contains("rudder", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True if a magazine section is currently exposed to fire (in itself or an adjacent section).</summary>
    public static bool IsMagazineThreatenedByFire(HullState state, HullState.Section magSec, FightHurtRules rules)
    {
        if (magSec.Destroyed || magSec.MagazineCookedOff) return false;
        float thresh = rules.CookOffFireThreshold;
        if (magSec.Fire >= thresh) return true;
        int idx = magSec.Index;
        if (idx > 0 && state.Sections[idx - 1].Fire >= thresh) return true;
        if (idx < state.Sections.Count - 1 && state.Sections[idx + 1].Fire >= thresh) return true;
        return false;
    }

    /// <summary>
    /// Runs one tick of priority-policy Repair Locker allocation, work execution, and magazine heat / cook-off.
    /// Tasks without an assigned locker progress at 0.
    /// </summary>
    public static void Step(HullState state, FightHurtRules rules, DcPolicy policy, float dt)
    {
        state.ActiveDcAssignments.Clear();
        int totalLockers = ResolveLockerCount(state, rules);
        int lockersLeft = totalLockers;
        int nextLockerId = 1;

        var cooledMagSections = new HashSet<int>();
        var dewaterSections = new HashSet<int>();
        var fireSections = new HashSet<int>();
        var repairSystems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (DcTaskKind task in PriorityOrder(policy))
        {
            if (lockersLeft <= 0) break;

            switch (task)
            {
                case DcTaskKind.BoundaryCoolMagazine:
                {
                    var mags = state.Sections
                        .Where(s => IsMagazineSection(state, s) && !s.Destroyed && !s.MagazineCookedOff
                            && (IsMagazineThreatenedByFire(state, s, rules) || s.MagazineHeat01 > 0.05f))
                        .OrderByDescending(s => s.MagazineHeat01)
                        .ToList();
                    foreach (var s in mags)
                    {
                        if (lockersLeft <= 0) break;
                        lockersLeft--;
                        cooledMagSections.Add(s.Index);
                        state.ActiveDcAssignments.Add(new DcAssignment(nextLockerId++, task, s.Index, s.S.DisplayName));
                    }
                    break;
                }
                case DcTaskKind.Dewater:
                {
                    var wet = state.Sections
                        .Where(s => s.Breach > 0f || s.Water > 0.5f)
                        .OrderByDescending(s => s.Breach * 10f + s.Water)
                        .ToList();
                    foreach (var s in wet)
                    {
                        if (lockersLeft <= 0) break;
                        lockersLeft--;
                        dewaterSections.Add(s.Index);
                        state.ActiveDcAssignments.Add(new DcAssignment(nextLockerId++, task, s.Index, s.S.DisplayName));
                    }
                    break;
                }
                case DcTaskKind.FightFire:
                {
                    var fires = state.Sections
                        .Where(s => s.Fire > 0f)
                        .OrderByDescending(s => s.Fire)
                        .ToList();
                    foreach (var s in fires)
                    {
                        if (lockersLeft <= 0) break;
                        lockersLeft--;
                        fireSections.Add(s.Index);
                        state.ActiveDcAssignments.Add(new DcAssignment(nextLockerId++, task, s.Index, s.S.DisplayName));
                    }
                    break;
                }
                case DcTaskKind.RepairCombatSystem:
                {
                    if (state.Hull.SystemRepairTime <= 0f) break;
                    var combatDown = state.Systems.Values
                        .Where(x => x.Down && !x.Permanent && !IsPropulsionOrEngineeringSystem(state, x.Name))
                        .OrderByDescending(x => x.Repair)
                        .ThenBy(x => x.Name, StringComparer.Ordinal)
                        .ToList();
                    foreach (var sys in combatDown)
                    {
                        if (lockersLeft <= 0) break;
                        lockersLeft--;
                        repairSystems.Add(sys.Name);
                        state.ActiveDcAssignments.Add(new DcAssignment(nextLockerId++, task, sys.Section, sys.Name));
                    }
                    break;
                }
                case DcTaskKind.RepairPropulsion:
                {
                    if (state.Hull.SystemRepairTime <= 0f) break;
                    var propDown = state.Systems.Values
                        .Where(x => x.Down && !x.Permanent && IsPropulsionOrEngineeringSystem(state, x.Name))
                        .OrderByDescending(x => x.Repair)
                        .ThenBy(x => x.Name, StringComparer.Ordinal)
                        .ToList();
                    foreach (var sys in propDown)
                    {
                        if (lockersLeft <= 0) break;
                        lockersLeft--;
                        repairSystems.Add(sys.Name);
                        state.ActiveDcAssignments.Add(new DcAssignment(nextLockerId++, task, sys.Section, sys.Name));
                    }
                    break;
                }
            }
        }

        // ---- Execute assigned locker work (unassigned tasks make 0 progress!) ----
        foreach (int idx in fireSections)
        {
            var s = state.Sections[idx];
            s.Fire -= state.Hull.FireFightRate * dt;
            if (s.Fire <= 0f)
            {
                s.Fire = 0f;
                state.NotifyFireOut(s);
            }
        }

        foreach (int idx in dewaterSections)
        {
            var s = state.Sections[idx];
            if (s.Breach > 0f)
                s.Breach = Mathf.Max(s.Breach - state.Hull.BreachRepairRate * dt, 0f);
            if (s.Water > 0f && state.Hull.PumpRate > 0f)
                s.Water = Mathf.Max(s.Water - state.Hull.PumpRate * dt, 0f);
        }

        if (state.Hull.SystemRepairTime > 0f)
        {
            foreach (string sysName in repairSystems)
            {
                if (!state.Systems.TryGetValue(sysName, out var sys) || !sys.Down || sys.Permanent) continue;
                sys.Repair += dt / state.Hull.SystemRepairTime;
                if (sys.Repair >= 1f)
                {
                    sys.Down = false;
                    sys.Repair = 0f;
                    state.NotifySystemChanged(sys.Name, true);
                }
            }
        }

        // ---- Magazine Boundary Cooling & Secondary Cook-Off ----
        foreach (var s in state.Sections)
        {
            if (!IsMagazineSection(state, s) || s.Destroyed || s.MagazineCookedOff) continue;

            bool threatened = IsMagazineThreatenedByFire(state, s, rules);
            if (cooledMagSections.Contains(s.Index))
            {
                // Assigned locker actively cools the magazine boundary (halts & reverses heat buildup)
                s.MagazineHeat01 = Mathf.Max(s.MagazineHeat01 - rules.BoundaryCoolRatePerSec * dt, 0f);
            }
            else if (threatened)
            {
                // Unattended fire near magazine drives heat up toward catastrophic cook-off
                float peakFire = s.Fire;
                if (s.Index > 0) peakFire = Mathf.Max(peakFire, state.Sections[s.Index - 1].Fire);
                if (s.Index < state.Sections.Count - 1) peakFire = Mathf.Max(peakFire, state.Sections[s.Index + 1].Fire);
                float intensityScale = Mathf.Clamp(peakFire / Mathf.Max(rules.CookOffFireThreshold, 0.1f), 1f, 2f);
                s.MagazineHeat01 = Mathf.Min(s.MagazineHeat01 + rules.HeatRisePerSec * intensityScale * dt, 1f);
            }
            else if (s.MagazineHeat01 > 0f)
            {
                s.MagazineHeat01 = Mathf.Max(s.MagazineHeat01 - rules.PassiveCoolRatePerSec * dt, 0f);
            }

            if (s.MagazineHeat01 >= 1f && !s.MagazineCookedOff)
            {
                s.MagazineCookedOff = true;
                state.TriggerMagazineCookOff(s, rules);
            }
        }
    }
}
