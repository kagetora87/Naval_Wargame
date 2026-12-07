using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NavalWargame.Ships.Orders;

/// <summary>
/// Named formation layout: a list of station offsets in the formation's local frame
/// (X = starboard metres, Y = forward metres relative to formation center &amp; course).
/// </summary>
public sealed class FormationTemplate
{
    public string Name;
    public bool IsCustom;
    public readonly List<Vector2> Slots = new();

    public FormationTemplate(string name, IEnumerable<Vector2> slots, bool isCustom = false)
    {
        Name = name;
        IsCustom = isCustom;
        Slots.AddRange(slots);
    }
}

/// <summary>Built-in naval formation generators plus user-created custom formations from Screen Commander.</summary>
public static class FormationLibrary
{
    public static readonly string[] BuiltInNames =
    {
        "Line Ahead",
        "Line Abreast",
        "Wedge",
        "Diamond Screen",
        "Echelon Starboard",
        "Echelon Port",
    };

    public static readonly List<FormationTemplate> CustomTemplates = new();

    public static FormationTemplate SaveCustom(string name, IEnumerable<Vector2> slots)
    {
        string clean = string.IsNullOrWhiteSpace(name) ? $"Custom {CustomTemplates.Count + 1}" : name.Trim();
        var existing = CustomTemplates.FirstOrDefault(t => t.Name.Equals(clean, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Slots.Clear();
            existing.Slots.AddRange(slots);
            return existing;
        }
        var tpl = new FormationTemplate(clean, slots, isCustom: true);
        CustomTemplates.Add(tpl);
        return tpl;
    }

    public static List<string> AllNames()
    {
        var list = new List<string>(BuiltInNames);
        foreach (var c in CustomTemplates) list.Add(c.Name);
        return list;
    }

    public static FormationTemplate GetTemplate(string name, int shipCount, float spacing = -1f)
    {
        var custom = CustomTemplates.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (custom != null) return custom;
        if (spacing <= 0f) spacing = FormationRules.Load().DefaultSpacing;
        int n = Mathf.Max(shipCount, 1);
        var slots = new List<Vector2>(n);
        switch (name)
        {
            case "Line Abreast":
                for (int i = 0; i < n; i++)
                    slots.Add(new Vector2((i - (n - 1) * 0.5f) * spacing, 0f));
                break;
            case "Wedge":
                for (int i = 0; i < n; i++)
                {
                    if (i == 0) { slots.Add(new Vector2(0f, spacing * 0.6f)); continue; }
                    int rank = (i + 1) / 2;
                    float side = (i % 2 == 1) ? 1f : -1f;
                    slots.Add(new Vector2(side * rank * spacing * 0.85f, spacing * 0.6f - rank * spacing * 0.75f));
                }
                break;
            case "Diamond Screen":
                // Center guide + cardinal/ring screen stations around it
                slots.Add(Vector2.Zero);
                for (int i = 1; i < n; i++)
                {
                    int ring = 1 + (i - 1) / 4;
                    int idx = (i - 1) % 4;
                    float r = ring * spacing * 1.15f;
                    float ang = idx * Mathf.Pi * 0.5f + (ring > 1 ? Mathf.Pi * 0.25f : 0f);
                    slots.Add(new Vector2(Mathf.Sin(ang) * r, Mathf.Cos(ang) * r));
                }
                break;
            case "Echelon Starboard":
                for (int i = 0; i < n; i++)
                {
                    float off = i - (n - 1) * 0.5f;
                    slots.Add(new Vector2(off * spacing * 0.75f, -off * spacing * 0.75f));
                }
                break;
            case "Echelon Port":
                for (int i = 0; i < n; i++)
                {
                    float off = i - (n - 1) * 0.5f;
                    slots.Add(new Vector2(-off * spacing * 0.75f, -off * spacing * 0.75f));
                }
                break;
            default: // Line Ahead
                for (int i = 0; i < n; i++)
                    slots.Add(new Vector2(0f, ((n - 1) * 0.5f - i) * spacing));
                break;
        }
        return new FormationTemplate(name, slots, isCustom: false);
    }
}

/// <summary>
/// Live formation controller shared by a group of friendly ships.
/// Tracks the moving formation anchor, course, speed, queued waypoints, and each member's station offset.
/// </summary>
public sealed class FormationGroup
{
    public static readonly List<FormationGroup> All = new();

    public string Name = "Custom";
    public Vector3 Anchor;
    public float CourseDeg;
    /// <summary>Target course the formation is smoothly wheeling toward (deg, 0 = north, clockwise).</summary>
    public float OrderedCourseDeg;
    public float SpeedMs;
    public readonly List<Vector3> Waypoints = new();
    public readonly Dictionary<Ship, Vector2> Stations = new();
    /// <summary>Designated Task Force AAW Defender ship responsible for engaging incoming hostile aircraft for the group.</summary>
    public Ship AawDefender { get; set; }

    private ulong _lastStepFrame = ulong.MaxValue;

    public Vector3 Forward => new(Mathf.Sin(Mathf.DegToRad(CourseDeg)), 0f, -Mathf.Cos(Mathf.DegToRad(CourseDeg)));
    public Vector3 Right => new(Mathf.Cos(Mathf.DegToRad(CourseDeg)), 0f, Mathf.Sin(Mathf.DegToRad(CourseDeg)));

    public float SpeedKnots => SpeedMs / Mobility.MobilitySettings.Knot;

    /// <summary>Creates a formation from the given ships, preserving their current relative layout around their centroid.</summary>
    public static FormationGroup CreateFromShips(IReadOnlyList<Ship> ships, string name = "Current Layout")
    {
        var valid = ships.Where(s => s != null && GodotObject.IsInstanceValid(s) && !s.Sunk).Distinct().ToList();
        if (valid.Count == 0) return null;

        // Detach ships from any previous formation
        foreach (var sh in valid) sh.LeaveFormation();

        Vector3 center = Vector3.Zero;
        float sinSum = 0f, cosSum = 0f, spdSum = 0f;
        foreach (var sh in valid)
        {
            center += sh.GlobalPosition with { Y = 0f };
            float rad = Mathf.DegToRad(sh.CurrentHeadingDeg);
            sinSum += Mathf.Sin(rad);
            cosSum += Mathf.Cos(rad);
            spdSum += sh.Speed;
        }
        center /= valid.Count;
        float avgCourse = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(sinSum, cosSum)), 360f);

        var grp = new FormationGroup
        {
            Name = name,
            Anchor = center,
            CourseDeg = avgCourse,
            OrderedCourseDeg = avgCourse,
            SpeedMs = Mathf.Max(spdSum / valid.Count, 0f),
        };

        Vector3 fwd = grp.Forward;
        Vector3 right = grp.Right;
        foreach (var sh in valid)
        {
            Vector3 rel = (sh.GlobalPosition with { Y = 0f }) - center;
            grp.Stations[sh] = new Vector2(rel.Dot(right), rel.Dot(fwd));
            sh.Formation = grp;
            sh.ClearIndividualMoveOrders();
            if (grp.AawDefender == null && sh.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls") != null)
                grp.AawDefender = sh;
        }
        All.Add(grp);
        return grp;
    }

    public void DesignateAawDefender(Ship s)
    {
        if (s != null && Stations.ContainsKey(s))
            AawDefender = s;
    }

    /// <summary>Returns the active Task Force AAW Defender (falling back to any SAM-armed member if unavailable/Winchester).</summary>
    public Ship ResolveAawDefender()
    {
        if (AawDefender != null && GodotObject.IsInstanceValid(AawDefender) && !AawDefender.Sunk && Stations.ContainsKey(AawDefender))
        {
            var sm6 = AawDefender.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls");
            if (sm6 != null && sm6.Ready > 0) return AawDefender;
        }
        foreach (var sh in Stations.Keys)
        {
            if (sh == null || !GodotObject.IsInstanceValid(sh) || sh.Sunk) continue;
            var sm6 = sh.GetNodeOrNull<Weapons.Sm6.Sm6VlsLauncher>("Sm6Vls");
            if (sm6 != null && sm6.Ready > 0) return sh;
        }
        return AawDefender;
    }

    public Vector3 WorldStationFor(Ship s)
    {
        if (s == null || !Stations.TryGetValue(s, out Vector2 off)) return Anchor;
        return Anchor + Right * off.X + Forward * off.Y;
    }

    public Vector2 WorldToLocal(Vector3 worldPos)
    {
        Vector3 rel = (worldPos with { Y = 0f }) - Anchor;
        return new Vector2(rel.Dot(Right), rel.Dot(Forward));
    }

    public Vector3 LocalToWorld(Vector2 localOffset) => Anchor + Right * localOffset.X + Forward * localOffset.Y;

    /// <summary>Orders the entire formation to wheel smoothly onto <paramref name="deg"/> while ships maintain stations.</summary>
    public void SetCourse(float deg)
    {
        OrderedCourseDeg = Mathf.PosMod(deg, 360f);
        Waypoints.Clear();
    }

    public void SetSpeedKnots(float knots)
    {
        float maxGroupKn = 32f;
        foreach (var sh in Stations.Keys)
            if (sh != null && GodotObject.IsInstanceValid(sh) && !sh.Sunk)
                maxGroupKn = Mathf.Min(maxGroupKn, sh.MaxSpeedKnots);
        SpeedMs = Mathf.Clamp(knots, 0f, Mathf.Max(maxGroupKn, 5f)) * Mobility.MobilitySettings.Knot;
    }

    public void OrderMoveTo(Vector3 seaPos)
    {
        Waypoints.Clear();
        Waypoints.Add(seaPos with { Y = 0f });
        if (SpeedMs < 4f)
            SpeedMs = Mathf.Max(SpeedMs, RtsOrderRules.Load().TransitSpeed);
    }

    public void AppendMoveWaypoint(Vector3 seaPos)
    {
        Waypoints.Add(seaPos with { Y = 0f });
        if (SpeedMs < 4f)
            SpeedMs = Mathf.Max(SpeedMs, RtsOrderRules.Load().TransitSpeed);
    }

    /// <summary>Reassigns all member ships to the given template's slots, greedily pairing nearest ships to minimize crossing.</summary>
    public void ApplyTemplate(FormationTemplate tpl)
    {
        if (tpl == null || tpl.Slots.Count == 0) return;
        Name = tpl.Name;
        var members = Stations.Keys.Where(s => s != null && GodotObject.IsInstanceValid(s) && !s.Sunk).ToList();
        var availableSlots = new List<Vector2>(tpl.Slots);

        // If more ships than slots, extend behind the last slot
        float sp = FormationRules.Load().DefaultSpacing;
        while (availableSlots.Count < members.Count)
        {
            Vector2 last = availableSlots[^1];
            availableSlots.Add(last + new Vector2(0f, -sp));
        }

        // Greedy nearest assignment so ships don't needlessly swap across the formation
        var unassigned = new List<Ship>(members);
        foreach (var slot in availableSlots)
        {
            if (unassigned.Count == 0) break;
            Vector3 worldSlot = LocalToWorld(slot);
            Ship best = unassigned[0];
            float bestD = float.MaxValue;
            foreach (var sh in unassigned)
            {
                float d = (sh.GlobalPosition with { Y = 0f }).DistanceSquaredTo(worldSlot);
                if (d < bestD) { bestD = d; best = sh; }
            }
            Stations[best] = slot;
            unassigned.Remove(best);
        }
    }

    public void SetShipStation(Ship s, Vector2 localOffset)
    {
        if (s == null || !GodotObject.IsInstanceValid(s) || s.Sunk) return;
        if (s.Formation != this) s.LeaveFormation();
        s.Formation = this;
        s.ClearIndividualMoveOrders();
        Stations[s] = localOffset;
    }

    public void RemoveShip(Ship s)
    {
        Stations.Remove(s);
        if (s != null && s.Formation == this) s.Formation = null;
        if (Stations.Count == 0) All.Remove(this);
    }

    public void Disband()
    {
        foreach (var sh in Stations.Keys.ToList())
            if (sh != null && GodotObject.IsInstanceValid(sh) && sh.Formation == this)
                sh.Formation = null;
        Stations.Clear();
        Waypoints.Clear();
        All.Remove(this);
    }

    /// <summary>Advances the formation anchor once per engine frame (safe when called from multiple member ships).</summary>
    public void StepOnce(float dt, ulong frame)
    {
        if (frame != 0 && frame == _lastStepFrame) return;
        _lastStepFrame = frame;

        // Prune dead/invalid members
        var dead = Stations.Keys.Where(s => s == null || !GodotObject.IsInstanceValid(s) || s.Sunk).ToList();
        foreach (var d in dead) Stations.Remove(d);
        if (Stations.Count == 0) { All.Remove(this); return; }

        var rules = FormationRules.Load();
        var rts = RtsOrderRules.Load();

        if (Waypoints.Count > 0)
        {
            Vector3 target = Waypoints[0];
            Vector3 to = target - Anchor;
            float dist = to.Length();
            if (dist < Mathf.Max(rts.ArrivalRadius, 140f))
            {
                Waypoints.RemoveAt(0);
                if (Waypoints.Count == 0 && rts.StopOnArrival)
                {
                    SpeedMs = 0f;
                    return;
                }
            }
            else if (dist > 1f)
            {
                OrderedCourseDeg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(to.X, -to.Z)), 360f);
            }
        }

        // Wheel the entire formation smoothly toward OrderedCourseDeg so ships keep station while turning
        float courseErr = Mathf.PosMod(OrderedCourseDeg - CourseDeg + 180f, 360f) - 180f;
        if (Mathf.Abs(courseErr) > 0.05f)
        {
            float turnStep = Mathf.Clamp(courseErr, -rules.AnchorTurnRate * dt, rules.AnchorTurnRate * dt);
            CourseDeg = Mathf.PosMod(CourseDeg + turnStep, 360f);
        }

        Anchor += Forward * SpeedMs * dt;
        Anchor.Y = 0f;
    }
}
