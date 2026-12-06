using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Vehicles;
using NavalWargame.World.Theater;

namespace NavalWargame.World.Scenarios;

public enum ObjectiveStatus
{
    Pending,
    Completed,
    Failed,
}

public enum MissionResult
{
    Pending,
    Victory,
    Partial,
    Defeat,
}

/// <summary>Live tracked unit descriptor recorded at scenario spawn so losses remain detectable even if freed.</summary>
public sealed class TrackedUnitRef
{
    public string Id = "";
    public string Callsign = "";
    public string ClassId = "";
    public string NodeName = "";
    public int Side;
    public Node3D Node;
    public TheaterSite Site;
    public bool IsHvu;

    public bool IsAlive
    {
        get
        {
            if (Node == null || !GodotObject.IsInstanceValid(Node)) return false;
            if (Node is Ship s) return !s.Sunk && !(s.Damage?.State?.Foundering ?? false);
            if (Node is GroundVehicleBase gv) return !gv.Destroyed;
            if (Node is FixedRadarSite fr) return fr.IsOperational;
            if (Node is Helicopter h) return !h.Crashed;
            return true;
        }
    }

    public Vector3 CurrentPosition =>
        Node != null && GodotObject.IsInstanceValid(Node)
            ? (Node.IsInsideTree() ? Node.GlobalPosition : Node.Position)
            : Vector3.Zero;
}

/// <summary>Runtime evaluation state of one <see cref="ObjectiveSpec"/>.</summary>
public sealed class ObjectiveState
{
    public ObjectiveSpec Spec;
    public ObjectiveStatus Status = ObjectiveStatus.Pending;
    public float Progress01;
    public string StatusDetail = "Pending";
    public int MatchedInitialCount;
    public int CurrentCount;
    public float ZoneHoldElapsedSec;
}

/// <summary>
/// Live &amp; end-of-mission objective evaluator supporting <see cref="ObjectiveKind"/> conditions:
/// <c>SurviveUnit</c>, <c>DestroyUnitOrClass</c>, <c>NeutralizeSite</c>, <c>ProtectHvu</c>,
/// <c>HoldZone</c>, and <c>TimeLimitSec</c>.
/// </summary>
public partial class ObjectiveEvaluator : Node
{
    public readonly List<ObjectiveState> States = new();
    public readonly List<TrackedUnitRef> TrackedUnits = new();

    public double ElapsedSec { get; private set; }
    public bool Finalized { get; private set; }
    public MissionResult Result { get; private set; } = MissionResult.Pending;

    public int ObjectivesTotal => States.Count;
    public int ObjectivesCompleted => States.Count(s => s.Status == ObjectiveStatus.Completed);
    public int ObjectivesFailed => States.Count(s => s.Status == ObjectiveStatus.Failed);
    public float TotalWeight => States.Sum(s => Mathf.Max(s.Spec.Weight, 0.1f));
    public float CompletedWeight => States.Where(s => s.Status == ObjectiveStatus.Completed).Sum(s => Mathf.Max(s.Spec.Weight, 0.1f));

    public event Action<ObjectiveState, ObjectiveStatus> ObjectiveChanged;
    public event Action<MissionResult> MissionResultChanged;

    public void Initialize(IEnumerable<ObjectiveSpec> specs, IEnumerable<TrackedUnitRef> units = null)
    {
        States.Clear();
        TrackedUnits.Clear();
        ElapsedSec = 0.0;
        Finalized = false;
        Result = MissionResult.Pending;

        if (units != null)
            TrackedUnits.AddRange(units);

        if (specs != null)
        {
            foreach (var sp in specs)
            {
                if (sp == null) continue;
                States.Add(new ObjectiveState
                {
                    Spec = sp,
                    Status = ObjectiveStatus.Pending,
                    Progress01 = 0f,
                    StatusDetail = "Pending",
                });
            }
        }

        EvaluateNow(0.0, 0f);
    }

    public override void _Process(double delta)
    {
        if (Finalized || delta <= 0.0) return;
        ElapsedSec += delta;
        EvaluateNow(ElapsedSec, (float)delta);
    }

    /// <summary>Evaluates all objectives at <paramref name="elapsedSec"/> with step <paramref name="dt"/>.</summary>
    public void EvaluateNow(double elapsedSec, float dt = 0f)
    {
        ElapsedSec = elapsedSec;
        if (States.Count == 0)
        {
            Result = MissionResult.Victory;
            return;
        }

        // Pass 1: evaluate all non-TimeLimitSec objectives
        for (int i = 0; i < States.Count; i++)
        {
            var st = States[i];
            if (st.Spec.Kind == ObjectiveKind.TimeLimitSec) continue;
            var prev = st.Status;
            EvaluateSingle(st, elapsedSec, dt);
            if (st.Status != prev)
                ObjectiveChanged?.Invoke(st, st.Status);
        }

        // Pass 2: evaluate TimeLimitSec objectives against non-time objectives
        for (int i = 0; i < States.Count; i++)
        {
            var st = States[i];
            if (st.Spec.Kind != ObjectiveKind.TimeLimitSec) continue;
            var prev = st.Status;
            EvaluateTimeLimit(st, elapsedSec);
            if (st.Status != prev)
                ObjectiveChanged?.Invoke(st, st.Status);
        }

        UpdateMissionResult();
    }

    /// <summary>
    /// Adds a new objective mid-mission or updates an existing objective sharing <see cref="ObjectiveSpec.Id"/>.
    /// </summary>
    public ObjectiveState AddOrUpdateObjective(ObjectiveSpec spec)
    {
        if (spec == null) return null;
        ObjectiveState existing = !string.IsNullOrWhiteSpace(spec.Id)
            ? States.FirstOrDefault(s => string.Equals(s.Spec?.Id, spec.Id, StringComparison.OrdinalIgnoreCase))
            : null;
        if (existing != null)
        {
            existing.Spec = spec;
            existing.Status = ObjectiveStatus.Pending;
            existing.Progress01 = 0f;
            existing.StatusDetail = "Updated";
            existing.ZoneHoldElapsedSec = 0f;
            if (!Finalized) EvaluateNow(ElapsedSec, 0f);
            return existing;
        }

        var st = new ObjectiveState
        {
            Spec = spec,
            Status = ObjectiveStatus.Pending,
            Progress01 = 0f,
            StatusDetail = "Pending",
        };
        States.Add(st);
        if (!Finalized) EvaluateNow(ElapsedSec, 0f);
        return st;
    }

    /// <summary>
    /// Ends the mission immediately with an explicit <paramref name="outcome"/> (driven by <c>MissionDirector.EndMission</c>).
    /// </summary>
    public MissionResult ForceEnd(MissionResult outcome, string detail = "")
    {
        var prev = Result;
        Finalized = true;
        Result = outcome;
        if (!string.IsNullOrWhiteSpace(detail))
        {
            foreach (var st in States)
            {
                if (st.Status == ObjectiveStatus.Pending)
                    st.StatusDetail = detail;
            }
        }
        if (Result != prev)
            MissionResultChanged?.Invoke(Result);
        return Result;
    }

    /// <summary>
    /// Finalizes the mission at scenario end: surviving <c>SurviveUnit</c> / <c>ProtectHvu</c> objectives
    /// resolve to <see cref="ObjectiveStatus.Completed"/>, while unfinished attack/zone objectives resolve to <see cref="ObjectiveStatus.Failed"/>.
    /// </summary>
    public MissionResult FinalizeMission()
    {
        if (Finalized) return Result;
        EvaluateNow(ElapsedSec, 0f);
        Finalized = true;

        for (int i = 0; i < States.Count; i++)
        {
            var st = States[i];
            if (st.Status != ObjectiveStatus.Pending) continue;
            var prev = st.Status;
            if (st.Spec.Kind is ObjectiveKind.SurviveUnit or ObjectiveKind.ProtectHvu)
            {
                st.Status = ObjectiveStatus.Completed;
                st.Progress01 = 1f;
                st.StatusDetail = "Survived to end of sortie";
            }
            else if (st.Spec.Kind == ObjectiveKind.TimeLimitSec)
            {
                bool anyBlueAlive = TrackedUnits.Any(u => u.Side == 0 && u.IsAlive)
                    || Ship.All.Any(s => GodotObject.IsInstanceValid(s) && s.Side == 0 && !s.Sunk);
                st.Status = anyBlueAlive ? ObjectiveStatus.Completed : ObjectiveStatus.Failed;
                st.Progress01 = st.Status == ObjectiveStatus.Completed ? 1f : 0f;
                st.StatusDetail = st.Status == ObjectiveStatus.Completed ? "Time limit met" : "Failed before time limit";
            }
            else
            {
                st.Status = ObjectiveStatus.Failed;
                st.StatusDetail = "Incomplete at end of sortie";
            }
            if (st.Status != prev)
                ObjectiveChanged?.Invoke(st, st.Status);
        }

        // Re-evaluate TimeLimitSec if any survival objective just finalized
        for (int i = 0; i < States.Count; i++)
        {
            var st = States[i];
            if (st.Spec.Kind != ObjectiveKind.TimeLimitSec) continue;
            if (st.Status == ObjectiveStatus.Pending)
                EvaluateTimeLimit(st, ElapsedSec);
        }

        UpdateMissionResult();
        return Result;
    }

    private void EvaluateSingle(ObjectiveState st, double elapsedSec, float dt)
    {
        if (st.Status == ObjectiveStatus.Failed) return;

        switch (st.Spec.Kind)
        {
            case ObjectiveKind.SurviveUnit:
            case ObjectiveKind.ProtectHvu:
                EvaluateSurvival(st, elapsedSec);
                break;

            case ObjectiveKind.DestroyUnitOrClass:
                EvaluateDestroy(st, elapsedSec);
                break;

            case ObjectiveKind.NeutralizeSite:
                EvaluateNeutralizeSite(st, elapsedSec);
                break;

            case ObjectiveKind.HoldZone:
                EvaluateHoldZone(st, elapsedSec, dt);
                break;
        }
    }

    private void EvaluateSurvival(ObjectiveState st, double elapsedSec)
    {
        var sp = st.Spec;
        bool hvuOnly = sp.Kind == ObjectiveKind.ProtectHvu && string.IsNullOrWhiteSpace(sp.TargetUnitOrClass);
        var matched = MatchUnits(sp.TargetSide, sp.TargetUnitOrClass, hvuOnly);
        st.MatchedInitialCount = matched.Count;

        if (matched.Count == 0)
        {
            st.Status = ObjectiveStatus.Pending;
            st.StatusDetail = "No matching unit tracked";
            return;
        }

        int alive = matched.Count(u => u.IsAlive);
        st.CurrentCount = alive;
        int minAlive = sp.RequiredCount > 0 ? Math.Min(sp.RequiredCount, matched.Count) : matched.Count;

        if (alive < minAlive)
        {
            st.Status = ObjectiveStatus.Failed;
            st.Progress01 = 0f;
            st.StatusDetail = $"{alive}/{matched.Count} intact (needed {minAlive})";
            return;
        }

        if (sp.DurationSec > 0f)
        {
            st.Progress01 = Mathf.Clamp((float)(elapsedSec / sp.DurationSec), 0f, 1f);
            if (elapsedSec >= sp.DurationSec)
            {
                st.Status = ObjectiveStatus.Completed;
                st.StatusDetail = $"Protected {alive}/{matched.Count} for {sp.DurationSec:0} s";
                return;
            }
            st.StatusDetail = $"Protecting {alive}/{matched.Count} ({elapsedSec:0}/{sp.DurationSec:0} s)";
        }
        else
        {
            st.Progress01 = 1f;
            st.StatusDetail = $"Intact ({alive}/{matched.Count})";
        }
    }

    private void EvaluateDestroy(ObjectiveState st, double elapsedSec)
    {
        var sp = st.Spec;
        var matched = MatchUnits(sp.TargetSide, sp.TargetUnitOrClass, hvuOnly: false);
        st.MatchedInitialCount = matched.Count;
        if (matched.Count == 0)
        {
            st.Status = ObjectiveStatus.Pending;
            st.StatusDetail = "No matching targets";
            return;
        }

        int destroyed = matched.Count(u => !u.IsAlive);
        int needed = sp.RequiredCount > 0 ? Math.Min(sp.RequiredCount, matched.Count) : matched.Count;
        st.CurrentCount = destroyed;
        st.Progress01 = needed > 0 ? Mathf.Clamp(destroyed / (float)needed, 0f, 1f) : 1f;

        if (destroyed >= needed)
        {
            st.Status = ObjectiveStatus.Completed;
            st.StatusDetail = $"Destroyed {destroyed}/{needed}";
        }
        else if (sp.DurationSec > 0f && elapsedSec > sp.DurationSec)
        {
            st.Status = ObjectiveStatus.Failed;
            st.StatusDetail = $"Timed out ({destroyed}/{needed} destroyed)";
        }
        else
        {
            st.StatusDetail = $"{destroyed}/{needed} destroyed";
        }
    }

    private void EvaluateNeutralizeSite(ObjectiveState st, double elapsedSec)
    {
        var sp = st.Spec;
        var reg = TheaterSiteRegistry.Current;
        if (reg == null)
        {
            st.StatusDetail = "No TheaterSiteRegistry";
            return;
        }

        var matched = new List<TheaterSite>();
        foreach (var site in reg.Sites)
        {
            if (site == null) continue;
            if (!string.IsNullOrWhiteSpace(sp.TargetUnitOrClass))
            {
                bool nameMatch = string.Equals(site.Name, sp.TargetUnitOrClass, StringComparison.OrdinalIgnoreCase);
                bool kindMatch = string.Equals(site.Kind.ToString(), sp.TargetUnitOrClass, StringComparison.OrdinalIgnoreCase)
                    && (sp.TargetSide < 0 || site.Side == sp.TargetSide);
                if (!nameMatch && !kindMatch) continue;
            }
            else if (sp.TargetSide >= 0 && site.Side != sp.TargetSide)
            {
                continue;
            }
            matched.Add(site);
        }

        st.MatchedInitialCount = matched.Count;
        if (matched.Count == 0)
        {
            st.StatusDetail = "No matching theater sites";
            return;
        }

        float thresh = Mathf.Clamp(sp.Threshold01 > 0f ? sp.Threshold01 : 0.35f, 0.01f, 0.99f);
        int neutralized = matched.Count(s => !s.IsOperational || s.Operational01 < thresh || s.Hp <= 0f);
        int needed = sp.RequiredCount > 0 ? Math.Min(sp.RequiredCount, matched.Count) : matched.Count;
        st.CurrentCount = neutralized;
        st.Progress01 = needed > 0 ? Mathf.Clamp(neutralized / (float)needed, 0f, 1f) : 1f;

        if (neutralized >= needed)
        {
            st.Status = ObjectiveStatus.Completed;
            st.StatusDetail = $"Neutralized {neutralized}/{needed} site(s)";
        }
        else if (sp.DurationSec > 0f && elapsedSec > sp.DurationSec)
        {
            st.Status = ObjectiveStatus.Failed;
            st.StatusDetail = $"Timed out ({neutralized}/{needed} neutralized)";
        }
        else
        {
            st.StatusDetail = $"{neutralized}/{needed} site(s) neutralized";
        }
    }

    private void EvaluateHoldZone(ObjectiveState st, double elapsedSec, float dt)
    {
        var sp = st.Spec;
        if (st.Status == ObjectiveStatus.Completed) return;

        var friendly = MatchUnits(sp.TargetSide, sp.TargetUnitOrClass, hvuOnly: false);
        int enemySide = sp.TargetSide == 0 ? 1 : 0;
        var enemy = MatchUnits(enemySide, "", hvuOnly: false);

        if (friendly.Count > 0 && !friendly.Any(u => u.IsAlive))
        {
            st.Status = ObjectiveStatus.Failed;
            st.StatusDetail = "Zone force lost";
            return;
        }

        bool friendlyInside = friendly.Any(u => u.IsAlive && PointInZone(sp, u.CurrentPosition));
        bool enemyInside = enemy.Any(u => u.IsAlive && PointInZone(sp, u.CurrentPosition));

        if (friendlyInside && !enemyInside)
        {
            if (dt > 0f) st.ZoneHoldElapsedSec += dt;
            float targetSec = Mathf.Max(sp.DurationSec, 0f);
            st.Progress01 = targetSec > 0f ? Mathf.Clamp(st.ZoneHoldElapsedSec / targetSec, 0f, 1f) : 1f;
            if (st.ZoneHoldElapsedSec >= targetSec)
            {
                st.Status = ObjectiveStatus.Completed;
                st.StatusDetail = targetSec > 0f
                    ? $"Held zone {st.ZoneHoldElapsedSec:0}/{targetSec:0} s"
                    : "Zone secured";
                return;
            }
            st.StatusDetail = $"Holding zone ({st.ZoneHoldElapsedSec:0}/{targetSec:0} s)";
        }
        else
        {
            float targetSec = Mathf.Max(sp.DurationSec, 0f);
            st.Progress01 = targetSec > 0f ? Mathf.Clamp(st.ZoneHoldElapsedSec / targetSec, 0f, 1f) : 0f;
            st.StatusDetail = enemyInside ? "Zone contested by hostile" : "En route to zone";
        }

        if (sp.DurationSec > 0f && elapsedSec > sp.DurationSec * 3f && st.ZoneHoldElapsedSec < sp.DurationSec && Finalized)
            st.Status = ObjectiveStatus.Failed;
    }

    private void EvaluateTimeLimit(ObjectiveState st, double elapsedSec)
    {
        var sp = st.Spec;
        float limit = Mathf.Max(sp.DurationSec, 1f);
        var others = States.Where(s => s.Spec.Kind != ObjectiveKind.TimeLimitSec).ToList();

        if (others.Count == 0)
        {
            st.Progress01 = Mathf.Clamp((float)(elapsedSec / limit), 0f, 1f);
            bool anyBlueAlive = TrackedUnits.Any(u => u.Side == 0 && u.IsAlive)
                || Ship.All.Any(s => GodotObject.IsInstanceValid(s) && s.Side == 0 && !s.Sunk);
            if (!anyBlueAlive && TrackedUnits.Any(u => u.Side == 0))
            {
                st.Status = ObjectiveStatus.Failed;
                st.StatusDetail = "Force lost before time limit";
            }
            else if (elapsedSec >= limit)
            {
                st.Status = ObjectiveStatus.Completed;
                st.Progress01 = 1f;
                st.StatusDetail = $"Time objective reached ({limit:0} s)";
            }
            else
            {
                st.Status = ObjectiveStatus.Pending;
                st.StatusDetail = $"{elapsedSec:0}/{limit:0} s";
            }
            return;
        }

        bool anyOtherFailed = others.Any(s => s.Spec.Required && s.Status == ObjectiveStatus.Failed);
        bool allOtherDone = others.Where(s => s.Spec.Required).All(s => s.Status == ObjectiveStatus.Completed);

        if (anyOtherFailed)
        {
            st.Status = ObjectiveStatus.Failed;
            st.Progress01 = 0f;
            st.StatusDetail = "Primary objective failed";
            return;
        }

        if (allOtherDone && elapsedSec <= limit)
        {
            st.Status = ObjectiveStatus.Completed;
            st.Progress01 = 1f;
            st.StatusDetail = $"Completed within {limit:0} s ({elapsedSec:0} s)";
            return;
        }

        if (elapsedSec > limit)
        {
            st.Status = ObjectiveStatus.Failed;
            st.Progress01 = 0f;
            st.StatusDetail = $"Exceeded time limit ({limit:0} s)";
            foreach (var o in others)
            {
                if (o.Status == ObjectiveStatus.Pending && o.Spec.Kind is not (ObjectiveKind.SurviveUnit or ObjectiveKind.ProtectHvu))
                    o.Status = ObjectiveStatus.Failed;
            }
            return;
        }

        st.Status = ObjectiveStatus.Pending;
        st.Progress01 = Mathf.Clamp((float)(1.0 - elapsedSec / limit), 0f, 1f);
        st.StatusDetail = $"{Math.Max(0, limit - elapsedSec):0} s remaining";
    }

    private void UpdateMissionResult()
    {
        var prev = Result;
        var required = States.Where(s => s.Spec.Required).ToList();
        if (required.Count == 0) required = States;

        bool anyReqFailed = required.Any(s => s.Status == ObjectiveStatus.Failed);
        bool allReqDone = required.All(s => s.Status == ObjectiveStatus.Completed);
        bool allDone = States.All(s => s.Status == ObjectiveStatus.Completed);
        bool anyPending = States.Any(s => s.Status == ObjectiveStatus.Pending);

        if (allDone)
        {
            Result = MissionResult.Victory;
        }
        else if (anyReqFailed)
        {
            bool anyFriendlyAlive = TrackedUnits.Count == 0
                || TrackedUnits.Any(u => u.Side == 0 && u.IsAlive);
            float doneWeight = States.Where(s => s.Status == ObjectiveStatus.Completed).Sum(s => Mathf.Max(s.Spec.Weight, 0.1f));
            float totalWeight = Math.Max(TotalWeight, 0.1f);
            Result = (anyFriendlyAlive && doneWeight / totalWeight > 0.5f && ObjectivesCompleted > 0)
                ? MissionResult.Partial
                : MissionResult.Defeat;
        }
        else if (allReqDone && !anyPending)
        {
            Result = MissionResult.Partial;
        }
        else if (Finalized)
        {
            Result = ObjectivesCompleted > 0 ? MissionResult.Partial : MissionResult.Defeat;
        }
        else
        {
            Result = MissionResult.Pending;
        }

        if (Result != prev)
            MissionResultChanged?.Invoke(Result);
    }

    private List<TrackedUnitRef> MatchUnits(int side, string targetUnitOrClass, bool hvuOnly)
    {
        string normClass = string.IsNullOrWhiteSpace(targetUnitOrClass) ? "" : ScenarioDefinition.NormalizeClassId(targetUnitOrClass);
        var list = new List<TrackedUnitRef>();

        if (TrackedUnits.Count > 0)
        {
            foreach (var u in TrackedUnits)
            {
                if (side >= 0 && u.Side != side) continue;
                if (hvuOnly && !u.IsHvu) continue;
                if (!string.IsNullOrWhiteSpace(targetUnitOrClass))
                {
                    bool match = string.Equals(u.Id, targetUnitOrClass, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(u.Callsign, targetUnitOrClass, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(u.NodeName, targetUnitOrClass, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(u.ClassId, normClass, StringComparison.OrdinalIgnoreCase);
                    if (!match) continue;
                }
                list.Add(u);
            }
            return list;
        }

        // Fallback scan of live scene registries if used standalone without ScenarioLoader
        foreach (var sh in Ship.All)
        {
            if (sh == null || !GodotObject.IsInstanceValid(sh)) continue;
            if (side >= 0 && sh.Side != side) continue;
            bool isHvu = ClfShip.Find(sh) != null || AirbaseController.For(sh) != null;
            if (hvuOnly && !isHvu) continue;
            string inferred = InferClassId(sh);
            if (!string.IsNullOrWhiteSpace(targetUnitOrClass)
                && !string.Equals(sh.Name.ToString(), targetUnitOrClass, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(inferred, normClass, StringComparison.OrdinalIgnoreCase))
                continue;
            list.Add(new TrackedUnitRef
            {
                Id = sh.Name,
                Callsign = sh.Name,
                NodeName = sh.Name,
                ClassId = inferred,
                Side = sh.Side,
                Node = sh,
                IsHvu = isHvu,
            });
        }
        return list;
    }

    private static string InferClassId(Ship sh)
    {
        if (sh is Submarine) return "ssn774";
        if (ClfShip.Find(sh) != null) return "clfoiler";
        string mp = sh.ModelPath ?? "";
        if (mp.Contains("ddg51", StringComparison.OrdinalIgnoreCase)) return "ddg51";
        if (mp.Contains("lcs2", StringComparison.OrdinalIgnoreCase)) return "lcs2";
        if (mp.Contains("houbei", StringComparison.OrdinalIgnoreCase)) return "houbei";
        if (mp.Contains("cargo_ship", StringComparison.OrdinalIgnoreCase)) return "cargo_ship";
        return sh.GetType().Name.ToLowerInvariant();
    }

    private static bool PointInZone(ObjectiveSpec sp, Vector3 pos)
    {
        if (sp.ZoneRadiusM > 0f)
        {
            Vector2 delta = new(pos.X - sp.ZoneCenter.X, pos.Z - sp.ZoneCenter.Z);
            return delta.LengthSquared() <= sp.ZoneRadiusM * sp.ZoneRadiusM;
        }
        return sp.ZoneBounds.ContainsXz(pos);
    }
}
