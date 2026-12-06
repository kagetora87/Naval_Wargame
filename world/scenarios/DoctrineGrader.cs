using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Satvul;
using NavalWargame.Ships;
using NavalWargame.Ships.Logistics;
using NavalWargame.Ships.Vision;
using NavalWargame.Vehicles;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World.Theater;

namespace NavalWargame.World.Scenarios;

/// <summary>Snapshot of tactical, ROE, expenditure, EMCON, and logistics metrics evaluated by <see cref="DoctrineGrader"/>.</summary>
public sealed class DoctrineMetrics
{
    public MissionResult MissionResult = MissionResult.Pending;
    public int ObjectivesCompleted;
    public int ObjectivesFailed;
    public int ObjectivesTotal;
    public float CompletedWeight;
    public float TotalWeight;

    // ROE & PID
    public int ShotsAtNeutral;
    public int ShotsAtUnverifiedUnknownUnderTight;
    public int NeutralCasualties;

    // Magazine Efficiency
    public int Sm6Expended;
    public int NsmExpended;
    public int OtherMunitionsExpended;
    public int ThreatsNeutralized;

    // EMCON & SATVUL + Force/CLF Preservation
    public bool SatvulEnabled;
    public int SatvulPassSamples;
    public int SatvulEmissionViolations;
    public float? SatvulExposedShareOverride;
    public int BlueUnitsInitial;
    public int BlueUnitsLost;
    public int ClfInitial;
    public int ClfLost;
    public int BlueDryFuelUnits;

    public int TotalMunitionsExpended => Math.Max(0, Sm6Expended) + Math.Max(0, NsmExpended) + Math.Max(0, OtherMunitionsExpended);
    public float ExchangeRatio => TotalMunitionsExpended > 0 ? ThreatsNeutralized / (float)TotalMunitionsExpended : (ThreatsNeutralized > 0 ? ThreatsNeutralized : 1f);
}

/// <summary>End-of-mission War-College tactical grade (`A–F` and 0–100 breakdown).</summary>
public sealed class DoctrineGradeReport
{
    public string Grade = "C";
    public float TotalScore;
    public float MissionOutcomeScore;         // 0..40
    public float RoeComplianceScore;          // 0..20
    public float MagazineEfficiencyScore;     // 0..20
    public float EmconAndLogisticsScore;      // 0..20
    public DoctrineMetrics Metrics = new();
    public List<string> SummaryNotes = new();

    public string FormatSummary() =>
        $"Grade {Grade} ({TotalScore:0.0}/100) — Mission {MissionOutcomeScore:0.0}/40 | ROE {RoeComplianceScore:0.0}/20 | " +
        $"Magazine {MagazineEfficiencyScore:0.0}/20 | EMCON/Logistics {EmconAndLogisticsScore:0.0}/20";
}

/// <summary>
/// Tracks live ROE compliance, SM-6/NSM expenditure vs. threats neutralized, SATVUL emission
/// discipline, and force/CLF preservation, producing a 0–100 War-College tactical grade (<c>A–F</c>).
/// </summary>
public partial class DoctrineGrader : Node
{
    public ObjectiveEvaluator Objectives { get; set; }
    public int BlueSide { get; set; } = 0;

    public readonly List<TrackedUnitRef> TrackedUnits = new();

    private int _baselineSm6Expended;
    private int _baselineNsmExpended;
    private int _baselineOtherExpended;
    private int _shotsAtNeutral;
    private int _shotsAtUnverifiedUnknown;
    private int _neutralCasualties;
    private readonly HashSet<ulong> _damagedNeutrals = new();
    private int _satvulPassSamples;
    private int _satvulEmissionViolations;
    private int _blueUnitsInitial;
    private int _clfInitial;
    private float _sampleTimer = 0.5f;
    private bool _hooked;

    public override void _EnterTree()
    {
        if (!_hooked)
        {
            Missile.AnyLaunched += OnMissileLaunched;
            Missile.AnyImpacted += OnMissileImpacted;
            _hooked = true;
        }
    }

    public override void _ExitTree()
    {
        if (_hooked)
        {
            Missile.AnyLaunched -= OnMissileLaunched;
            Missile.AnyImpacted -= OnMissileImpacted;
            _hooked = false;
        }
    }

    public void Initialize(ObjectiveEvaluator objectives, IEnumerable<TrackedUnitRef> units)
    {
        Objectives = objectives;
        TrackedUnits.Clear();
        if (units != null) TrackedUnits.AddRange(units);

        _shotsAtNeutral = 0;
        _shotsAtUnverifiedUnknown = 0;
        _neutralCasualties = 0;
        _damagedNeutrals.Clear();
        _satvulPassSamples = 0;
        _satvulEmissionViolations = 0;
        _sampleTimer = 0.5f;

        CaptureBaselines();
    }

    public void CaptureBaselines()
    {
        var counts = ReadBlueExpenditureAndKills(out _);
        _baselineSm6Expended = counts.Sm6;
        _baselineNsmExpended = counts.Nsm;
        _baselineOtherExpended = counts.Other;

        if (TrackedUnits.Count > 0)
        {
            _blueUnitsInitial = TrackedUnits.Count(u => u.Side == BlueSide);
            _clfInitial = TrackedUnits.Count(u => u.Side == BlueSide && (u.ClassId == "clfoiler" || (u.Node is Ship s && ClfShip.Find(s) != null)));
        }
        else
        {
            _blueUnitsInitial = Ship.All.Count(s => GodotObject.IsInstanceValid(s) && s.Side == BlueSide);
            _clfInitial = Ship.All.Count(s => GodotObject.IsInstanceValid(s) && s.Side == BlueSide && ClfShip.Find(s) != null);
        }
    }

    public override void _Process(double delta)
    {
        if (delta <= 0.0) return;

        // Track neutral ship damage/loss even if sunk by non-missile means when Blue fired
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Side != VisionRules.NeutralSide) continue;
            if (sh.Sunk && _damagedNeutrals.Add(sh.GetInstanceId()))
                _neutralCasualties++;
        }

        _sampleTimer -= (float)delta;
        if (_sampleTimer > 0f) return;
        _sampleTimer = 1.0f;

        SampleSatvulDiscipline();
    }

    public void RecordRoeShot(bool isNeutralTarget, bool isUnverifiedUnknownUnderTight)
    {
        if (isNeutralTarget) _shotsAtNeutral++;
        else if (isUnverifiedUnknownUnderTight) _shotsAtUnverifiedUnknown++;
    }

    public void RecordNeutralCasualty() => _neutralCasualties++;

    public void RecordSatvulSample(bool emissionViolation)
    {
        _satvulPassSamples++;
        if (emissionViolation) _satvulEmissionViolations++;
    }

    public DoctrineMetrics BuildMetrics()
    {
        var exp = ReadBlueExpenditureAndKills(out int defenseKills);

        int blueLost = 0;
        int clfLost = 0;
        int dryFuel = 0;
        int redNeutralized = 0;

        if (TrackedUnits.Count > 0)
        {
            foreach (var u in TrackedUnits)
            {
                if (u.Side == BlueSide)
                {
                    if (!u.IsAlive)
                    {
                        blueLost++;
                        if (u.ClassId == "clfoiler" || (u.Node is Ship sh && ClfShip.Find(sh) != null))
                            clfLost++;
                    }
                    else if (LogisticsRules.Load().EnforceFuelAndAmmo && u.Node is Ship s && s.Fuel != null && s.Fuel.IsEmpty)
                    {
                        dryFuel++;
                    }
                }
                else if (u.Side != VisionRules.NeutralSide && !u.IsAlive)
                {
                    redNeutralized++;
                }
            }
        }
        else
        {
            foreach (var sh in Ship.All)
            {
                if (sh == null || !IsInstanceValid(sh)) continue;
                if (sh.Side == BlueSide)
                {
                    if (sh.Sunk)
                    {
                        blueLost++;
                        if (ClfShip.Find(sh) != null) clfLost++;
                    }
                    else if (LogisticsRules.Load().EnforceFuelAndAmmo && sh.Fuel != null && sh.Fuel.IsEmpty)
                    {
                        dryFuel++;
                    }
                }
                else if (sh.Side != VisionRules.NeutralSide && sh.Sunk)
                {
                    redNeutralized++;
                }
            }
        }

        return new DoctrineMetrics
        {
            MissionResult = Objectives?.Result ?? MissionResult.Pending,
            ObjectivesCompleted = Objectives?.ObjectivesCompleted ?? 0,
            ObjectivesFailed = Objectives?.ObjectivesFailed ?? 0,
            ObjectivesTotal = Objectives?.ObjectivesTotal ?? 0,
            CompletedWeight = Objectives?.CompletedWeight ?? 0f,
            TotalWeight = Objectives?.TotalWeight ?? 0f,
            ShotsAtNeutral = _shotsAtNeutral,
            ShotsAtUnverifiedUnknownUnderTight = _shotsAtUnverifiedUnknown,
            NeutralCasualties = _neutralCasualties,
            Sm6Expended = Math.Max(0, exp.Sm6 - _baselineSm6Expended),
            NsmExpended = Math.Max(0, exp.Nsm - _baselineNsmExpended),
            OtherMunitionsExpended = Math.Max(0, exp.Other - _baselineOtherExpended),
            ThreatsNeutralized = redNeutralized + defenseKills,
            SatvulEnabled = SatvulRules.Load().Enabled,
            SatvulPassSamples = _satvulPassSamples,
            SatvulEmissionViolations = _satvulEmissionViolations,
            BlueUnitsInitial = _blueUnitsInitial,
            BlueUnitsLost = blueLost,
            ClfInitial = _clfInitial,
            ClfLost = clfLost,
            BlueDryFuelUnits = dryFuel,
        };
    }

    public DoctrineGradeReport EvaluateLive() => Evaluate(BuildMetrics());

    /// <summary>Pure-C# War-College tactical grading formula (0–100 score + A–F grade).</summary>
    public static DoctrineGradeReport Evaluate(DoctrineMetrics m)
    {
        m ??= new DoctrineMetrics();
        var notes = new List<string>();

        // 1. MissionOutcome (0..40 pts)
        float missionPts = ScoreMissionOutcome(m, notes);

        // 2. RoeCompliance (0..20 pts)
        float roePenalty = m.NeutralCasualties * 15f + m.ShotsAtNeutral * 12f + m.ShotsAtUnverifiedUnknownUnderTight * 8f;
        float roePts = Mathf.Clamp(20f - roePenalty, 0f, 20f);
        if (m.NeutralCasualties > 0 || m.ShotsAtNeutral > 0)
            notes.Add($"ROE VIOLATION (-{Mathf.Min(20f, roePenalty):0.#} pts): fired on or damaged {Math.Max(m.ShotsAtNeutral, m.NeutralCasualties)} Neutral vessel(s).");
        if (m.ShotsAtUnverifiedUnknownUnderTight > 0)
            notes.Add($"ROE VIOLATION (-{m.ShotsAtUnverifiedUnknownUnderTight * 8f:0.#} pts): engaged {m.ShotsAtUnverifiedUnknownUnderTight} unverified Unknown track(s) under WeaponsTight.");
        if (roePts >= 19.9f)
            notes.Add("ROE Compliance: 20/20 — zero fratricide or unauthorized shots.");

        // 3. MagazineEfficiency (0..20 pts)
        float magPts = ScoreMagazineEfficiency(m, notes);

        // 4. EmconAndLogisticsDiscipline (0..20 pts)
        float emconLogPts = ScoreEmconAndLogistics(m, notes);

        float total = Mathf.Clamp(missionPts + roePts + magPts + emconLogPts, 0f, 100f);
        string grade = GradeFromScore(total);

        return new DoctrineGradeReport
        {
            Grade = grade,
            TotalScore = total,
            MissionOutcomeScore = missionPts,
            RoeComplianceScore = roePts,
            MagazineEfficiencyScore = magPts,
            EmconAndLogisticsScore = emconLogPts,
            Metrics = m,
            SummaryNotes = notes,
        };
    }

    public static string GradeFromScore(float score) => score switch
    {
        >= 90f => "A",
        >= 80f => "B",
        >= 70f => "C",
        >= 60f => "D",
        _ => "F",
    };

    private static float ScoreMissionOutcome(DoctrineMetrics m, List<string> notes)
    {
        if (m.ObjectivesTotal <= 0)
        {
            float fallback = m.MissionResult switch
            {
                MissionResult.Victory => 40f,
                MissionResult.Partial => 26f,
                MissionResult.Defeat => 10f,
                _ => 30f,
            };
            notes.Add($"Mission Outcome: {fallback:0.#}/40 ({m.MissionResult}).");
            return fallback;
        }

        float frac = m.TotalWeight > 0f
            ? Mathf.Clamp(m.CompletedWeight / m.TotalWeight, 0f, 1f)
            : Mathf.Clamp(m.ObjectivesCompleted / (float)m.ObjectivesTotal, 0f, 1f);

        float pts = m.MissionResult switch
        {
            MissionResult.Victory => 40f,
            MissionResult.Partial => Mathf.Clamp(40f * frac, 12f, 32f),
            MissionResult.Defeat => Mathf.Clamp(15f * frac, 0f, 15f),
            _ => 40f * frac,
        };
        notes.Add($"Mission Outcome: {pts:0.#}/40 ({m.MissionResult}, {m.ObjectivesCompleted}/{m.ObjectivesTotal} objectives).");
        return pts;
    }

    private static float ScoreMagazineEfficiency(DoctrineMetrics m, List<string> notes)
    {
        int expended = m.TotalMunitionsExpended;
        int kills = Math.Max(0, m.ThreatsNeutralized);

        float pts;
        if (expended == 0 && kills == 0)
        {
            pts = 20f;
            notes.Add("Magazine Efficiency: 20/20 — zero unnecessary ordnance expended.");
        }
        else if (kills == 0)
        {
            pts = Mathf.Clamp(8f - expended * 0.6f, 0f, 8f);
            notes.Add($"Magazine Efficiency: {pts:0.#}/20 — {expended} munition(s) expended with 0 threats neutralized.");
        }
        else
        {
            float ratio = kills / (float)Math.Max(expended, 1);
            if (ratio >= 1.0f) pts = 20f;
            else if (ratio >= 0.50f) pts = 16f + 4f * ((ratio - 0.50f) / 0.50f);
            else if (ratio >= 0.20f) pts = 8f + 8f * ((ratio - 0.20f) / 0.30f);
            else pts = Mathf.Clamp(40f * ratio, 0f, 8f);

            notes.Add($"Magazine Efficiency: {pts:0.#}/20 — {kills} threat(s) neutralized with {expended} round(s) (exchange {ratio:0.00}).");
        }
        return pts;
    }

    private static float ScoreEmconAndLogistics(DoctrineMetrics m, List<string> notes)
    {
        // 10 pts EMCON / SATVUL discipline
        float emconPts = 10f;
        float exposedShare = m.SatvulExposedShareOverride.HasValue
            ? Mathf.Clamp(m.SatvulExposedShareOverride.Value, 0f, 1f)
            : (m.SatvulPassSamples > 0 ? Mathf.Clamp(m.SatvulEmissionViolations / (float)m.SatvulPassSamples, 0f, 1f) : 0f);

        if (m.SatvulEnabled && (m.SatvulPassSamples > 0 || m.SatvulEmissionViolations > 0 || m.SatvulExposedShareOverride.HasValue))
        {
            float penalty = m.SatvulPassSamples > 0 || m.SatvulExposedShareOverride.HasValue
                ? exposedShare * 10f
                : Mathf.Min(10f, m.SatvulEmissionViolations * 2.5f);
            emconPts = Mathf.Clamp(10f - penalty, 0f, 10f);
            if (penalty >= 1f)
                notes.Add($"SATVUL EMCON penalty (-{penalty:0.#} pts): unnecessary emissions during enemy overhead pass.");
        }

        // 10 pts Force & CLF preservation
        float logPts = 10f;
        if (m.BlueUnitsInitial > 0 && m.BlueUnitsLost > 0)
            logPts -= 10f * (m.BlueUnitsLost / (float)m.BlueUnitsInitial) * 1.2f;
        if (m.ClfLost > 0)
            logPts -= m.ClfLost * 5f;
        if (m.BlueDryFuelUnits > 0)
            logPts -= m.BlueDryFuelUnits * 2f;
        logPts = Mathf.Clamp(logPts, 0f, 10f);

        if (m.ClfLost > 0)
            notes.Add($"Logistics loss: {m.ClfLost} CLF replenishment ship(s) lost.");
        if (m.BlueDryFuelUnits > 0)
            notes.Add($"Fuel discipline penalty: {m.BlueDryFuelUnits} unit(s) ran out of fuel.");

        return emconPts + logPts;
    }

    private void SampleSatvulDiscipline()
    {
        if (!SatvulRules.Load().Enabled) return;
        var orb = OrbitalScheduler.Current;
        if (orb == null) return;

        int enemySide = BlueSide == 0 ? 1 : 0;
        var passes = orb.UpcomingPasses(enemySide, lookaheadSec: 0.0);
        bool activeEnemyPass = passes.Any(p => p.IsActive);
        if (!activeEnemyPass) return;

        _satvulPassSamples++;
        var emitters = EmitterRegistry.Active();
        for (int i = 0; i < emitters.Count; i++)
        {
            var em = emitters[i];
            if (em.Side != BlueSide) continue;
            if (em.Band is not (EmitterBand.SearchRadar or EmitterBand.FireControlRadar or EmitterBand.Jammer))
                continue;

            // Self-defense exemption when incoming threats are active on that ship
            if (em.Owner is Ship sh && sh.GetNodeOrNull<ThreatPicture>("ThreatPicture")?.Tracks.Any(t => t.Alive) == true)
                continue;

            _satvulEmissionViolations++;
            break;
        }
    }

    private void OnMissileLaunched(Missile m)
    {
        if (m == null || m.LaunchSide != BlueSide) return;

        bool neutralTarget =
            (m.Target != null && IsInstanceValid(m.Target) && m.Target.Side == VisionRules.NeutralSide)
            || (m.CuedTrack?.Disposition == TrackDisposition.Neutral)
            || (m.CuedTrack?.Echo?.Ship != null && m.CuedTrack.Echo.Ship.Side == VisionRules.NeutralSide);

        if (neutralTarget)
        {
            _shotsAtNeutral++;
            return;
        }

        if (RoeRules.Load().Enforced && m.CuedTrack != null)
        {
            var roe = RoeEvaluator.GetRoe(m.LauncherShip);
            if (roe is RoeState.WeaponsTight or RoeState.WeaponsHold)
            {
                var rec = PidLedger.Find(m.CuedTrack);
                bool verified = rec != null && (rec.ForceAuthorized || rec.HasHostileAct || rec.HostileSourceCount >= RoeRules.Load().TightMinHostileSources);
                if (!verified)
                    _shotsAtUnverifiedUnknown++;
            }
        }
    }

    private void OnMissileImpacted(Missile m, Vector3 at, bool hit)
    {
        if (m == null || m.LaunchSide != BlueSide) return;
        if (hit)
        {
            var struck = m.StruckShip ?? m.LockedShip ?? m.Target;
            if (struck != null && IsInstanceValid(struck) && struck.Side == VisionRules.NeutralSide)
            {
                if (_damagedNeutrals.Add(struck.GetInstanceId()))
                    _neutralCasualties++;
            }
            return;
        }

        // Check coastal/land impacts against registered NeutralCivilian infrastructure
        foreach (var civ in SiteAssetHooks.HitNeutralCiviliansAt(at, 1.5f))
        {
            if (civ.IsValid && _damagedNeutrals.Add(civ.Root.GetInstanceId()))
                _neutralCasualties++;
        }
    }

    private (int Sm6, int Nsm, int Other) ReadBlueExpenditureAndKills(out int defenseKills)
    {
        int sm6 = 0;
        int nsm = 0;
        int other = 0;
        defenseKills = 0;

        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Side != BlueSide) continue;
            for (int i = 0; i < sh.GetChildCount(); i++)
            {
                var ch = sh.GetChild(i);
                if (ch is Sm6VlsLauncher vls)
                {
                    sm6 += vls.ExpendedCount;
                    defenseKills += vls.Kills;
                }
                else if (ch is NsmLauncher nl)
                {
                    nsm += nl.ExpendedCount;
                }
                else if (ch is PointDefenceLauncher pd)
                {
                    defenseKills += pd.Kills;
                }
                else if (ch is Weapons.Ciws.CiwsMount ciws)
                {
                    defenseKills += ciws.Kills;
                }
            }
            if (sh is Submarine sub && sub.Torpedoes != null)
                other += sub.Torpedoes.MissingRounds;
        }

        foreach (var nm in NmesisVehicle.All)
        {
            if (nm == null || !IsInstanceValid(nm) || nm.Side != BlueSide) continue;
            nsm += nm.ExpendedCount;
        }

        return (sm6, nsm, other);
    }
}
