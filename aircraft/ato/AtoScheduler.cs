using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Aircraft.Aar;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Bvr;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Aam;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Strike;

namespace NavalWargame.Aircraft.Ato;

/// <summary>
/// Air Tasking Order (ATO) scheduler driving:
///   1. Standing orbits (<see cref="AtoMission"/>) with automatic Joker/loss Relief-on-Station.
///   2. Coordinated multi-role Alpha Strike packages (<see cref="AtoPackage"/>) integrated with
///      <see cref="TotStrikePackage"/> / <see cref="TotScheduler"/>.
///   3. Alert-5 CAP scramble launches (<see cref="ScrambleAlert"/>).
/// </summary>
public partial class AtoScheduler : Node
{
    public static AtoScheduler Current { get; private set; }
    public static readonly List<AtoScheduler> All = new();

    public Node World { get; set; }
    public TotScheduler TotScheduler { get; set; } = TotScheduler.Shared;
    public double SimClockSec { get; private set; }

    public readonly List<AtoMission> Missions = new();
    public readonly List<AtoPackage> Packages = new();
    public int AlertScramblesExecuted { get; private set; }

    public event Action<AtoMission, SquadronEntry> ReliefLaunched;
    public event Action<AtoMission, string> ReliefBlocked;
    public event Action<AtoPackage> PackagePushed;
    public event Action<AtoPackage, TotStrikePackage> PackageTotReleased;
    public event Action<AirbaseController, SquadronEntry> AlertScrambled;

    public override void _EnterTree()
    {
        Current = this;
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        if (Current == this) Current = All.Count > 0 ? All[^1] : null;
    }

    public void AddMission(AtoMission mission)
    {
        if (mission == null) return;
        if (string.IsNullOrEmpty(mission.Id))
            mission.Id = $"ATO-M{Missions.Count + 1:00}";
        if (!Missions.Contains(mission))
            Missions.Add(mission);
    }

    public bool RemoveMission(AtoMission mission) => Missions.Remove(mission);

    public bool CommitPackage(AtoPackage package)
    {
        if (package == null || package.Elements.Count == 0) return false;
        if (string.IsNullOrEmpty(package.Id))
            package.Id = $"ATO-P{Packages.Count + 1:00}";
        package.ComputeStaggeredSchedule(SimClockSec);
        package.State = AtoPackageState.Launching;
        if (!Packages.Contains(package))
            Packages.Add(package);
        PackagePushed?.Invoke(package);
        return true;
    }

    /// <summary>
    /// Pure-callable relief-on-station decision: checks if <paramref name="mission"/> needs relief
    /// and selects an available airbase + matching airframe (or returns the exact deck/attrition block reason).
    /// </summary>
    public bool EvaluateMissionRelief(
        AtoMission mission,
        out AirbaseController chosenAirbase,
        out SquadronEntry chosenEntry,
        out string reason)
    {
        chosenAirbase = null;
        chosenEntry = null;

        if (mission == null)
        {
            reason = "No mission";
            return false;
        }
        if (!mission.NeedsRelief(out reason))
            return false;

        string lastDeny = "No matching ready or hangar airframe";
        // Pass 1: prefer SpottedReady airframe on an open deck
        foreach (var ab in mission.AssignedAirbases)
        {
            if (ab == null || !IsInstanceValid(ab)) continue;
            foreach (var e in ab.Roster)
            {
                if (!mission.MatchesEntry(e) || IsAssignedToMission(mission, e)) continue;
                if (e.State != AirframeState.SpottedReady) continue;

                var chk = ab.CanLaunch(e);
                if (chk.Allowed)
                {
                    chosenAirbase = ab;
                    chosenEntry = e;
                    reason = "Relief cleared from SpottedReady";
                    return true;
                }
                lastDeny = chk.Reason;
            }
        }

        // Pass 2: spot a matching InHangar airframe if deck is not damaged/foul
        foreach (var ab in mission.AssignedAirbases)
        {
            if (ab == null || !IsInstanceValid(ab)) continue;
            if (ab.DeckState is DeckState.Damaged or DeckState.FoulDeck)
            {
                lastDeny = $"Deck {ab.DeckState}";
                continue;
            }
            foreach (var e in ab.Roster)
            {
                if (!mission.MatchesEntry(e) || IsAssignedToMission(mission, e)) continue;
                if (e.State != AirframeState.InHangar) continue;
                if (ab.CanSpot(e, out string spotReason))
                {
                    chosenAirbase = ab;
                    chosenEntry = e;
                    reason = "Spotting relief from hangar";
                    return true;
                }
                lastDeny = spotReason;
            }
        }

        reason = lastDeny;
        return false;
    }

    /// <summary>
    /// Alert-5 Scramble: immediately launches pre-spotted Alert-5 CAP fighters from <paramref name="airbase"/>
    /// toward <paramref name="threatPos"/> with minimal deck delay.
    /// </summary>
    public List<SquadronEntry> ScrambleAlert(
        AirbaseController airbase,
        Vector3 threatPos,
        out string reason,
        int maxAircraft = 2)
    {
        var launched = new List<SquadronEntry>();
        if (airbase == null || !IsInstanceValid(airbase))
        {
            reason = "No airbase";
            return launched;
        }

        // Prefer Alert5-flagged SpottedReady entries, falling back to any SpottedReady CAP entry
        var candidates = new List<SquadronEntry>();
        foreach (var e in airbase.Roster)
        {
            if (e.State == AirframeState.SpottedReady && e.Alert5)
                candidates.Add(e);
        }
        if (candidates.Count == 0)
        {
            foreach (var e in airbase.Roster)
            {
                if (e.State == AirframeState.SpottedReady
                    && ((e.RoleTag ?? "").Contains("CAP", StringComparison.OrdinalIgnoreCase)
                        || e.Loadout?.Role == Loadouts.AirMissionRole.Barcap))
                    candidates.Add(e);
            }
        }

        if (candidates.Count == 0)
        {
            reason = "No Alert-5 or spotted CAP aircraft ready";
            return launched;
        }

        var flight = candidates.Take(Mathf.Max(maxAircraft, 1)).ToList();
        var bvrAi = new BvrFlightAi
        {
            Name = $"Alert5_Bvr_{AlertScramblesExecuted + 1}",
            Side = airbase.Side,
            FlightCallsign = $"ALERT5-{AlertScramblesExecuted + 1}",
            Roe = RoeState.WeaponsFree,
            AamSettingsPath = AamSettings.Pl15Path,
            World = World ?? airbase.World ?? GetParent(),
        };

        bool ok = airbase.LaunchFlight(flight, out reason, onSpawned: ac =>
        {
            if (ac == null || !IsInstanceValid(ac)) return;
            ac.OrderMoveTo(threatPos);
            ac.AfterburnerOrdered = true;
            if (!bvrAi.IsInsideTree())
                (World ?? airbase.World ?? GetParent())?.AddChild(bvrAi);
            bvrAi.AddMember(ac, 4);
        });

        if (!ok)
        {
            bvrAi.QueueFree();
            return launched;
        }

        AlertScramblesExecuted++;
        launched.AddRange(flight);
        foreach (var e in flight)
            AlertScrambled?.Invoke(airbase, e);
        return launched;
    }

    // -------------------------------------------------------------------------
    // Simulation Tick
    // -------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        SimClockSec += dt;
        TotScheduler?.Tick(dt, World ?? GetParent());

        for (int i = 0; i < Missions.Count; i++)
            StepMission(Missions[i]);

        for (int i = 0; i < Packages.Count; i++)
            StepPackage(Packages[i]);
    }

    private void StepMission(AtoMission m)
    {
        if (m == null || !m.Active) return;

        // 1. Check ActiveEntries for loss or Joker/Bingo transition -> OutgoingEntries
        for (int i = m.ActiveEntries.Count - 1; i >= 0; i--)
        {
            var e = m.ActiveEntries[i];
            if (e == null || !e.IsAlive || e.State != AirframeState.Airborne || e.LiveAircraft == null || !IsInstanceValid(e.LiveAircraft))
            {
                m.ActiveEntries.RemoveAt(i);
                continue;
            }
            var ac = e.LiveAircraft;
            if (ac.Fuel != null && (ac.Fuel.JokerReachedFlag || ac.Fuel.BingoReachedFlag))
            {
                m.ActiveEntries.RemoveAt(i);
                if (!m.OutgoingEntries.Contains(e))
                    m.OutgoingEntries.Add(e);
                if (ac.Fuel.BingoReachedFlag)
                    e.LiveAircraft.HomeAirbase?.OrderRecover(e);
            }
        }

        // 2. Advance ReliefEntries (launch once elevated, promote once airborne)
        for (int i = m.ReliefEntries.Count - 1; i >= 0; i--)
        {
            var e = m.ReliefEntries[i];
            if (e == null || !e.IsAlive)
            {
                m.ReliefEntries.RemoveAt(i);
                continue;
            }

            if (e.State == AirframeState.SpottedReady)
            {
                var ab = FindAirbaseOwning(m, e);
                if (ab != null && ab.CanLaunch(e).Allowed)
                {
                    if (ab.Launch(e, out _, onSpawned: ac => ConfigureMissionAircraft(m, ac)))
                    {
                        m.ReliefLaunchesTriggered++;
                        ReliefLaunched?.Invoke(m, e);
                    }
                }
            }
            else if (e.State == AirframeState.Airborne && e.LiveAircraft != null && IsInstanceValid(e.LiveAircraft))
            {
                m.ReliefEntries.RemoveAt(i);
                if (!m.ActiveEntries.Contains(e))
                    m.ActiveEntries.Add(e);

                // Relieved! Order outgoing Joker aircraft back to base to recover & turn around
                foreach (var outgoing in m.OutgoingEntries)
                {
                    if (outgoing.State == AirframeState.Airborne && !outgoing.InboundToRecover)
                        outgoing.LiveAircraft?.HomeAirbase?.OrderRecover(outgoing);
                }
            }
        }

        // 3. Prune recovered/lost OutgoingEntries
        for (int i = m.OutgoingEntries.Count - 1; i >= 0; i--)
        {
            var e = m.OutgoingEntries[i];
            if (e == null || e.State != AirframeState.Airborne)
                m.OutgoingEntries.RemoveAt(i);
        }

        // 4. Trigger new relief if needed
        if (m.NeedsRelief(out _))
        {
            if (EvaluateMissionRelief(m, out var ab, out var entry, out string reason))
            {
                m.LastBlockReason = "";
                if (entry.State == AirframeState.InHangar)
                {
                    if (ab.SpotAircraft(entry))
                        m.ReliefEntries.Add(entry);
                }
                else if (entry.State == AirframeState.SpottedReady)
                {
                    if (ab.Launch(entry, out _, onSpawned: ac => ConfigureMissionAircraft(m, ac)))
                    {
                        m.ReliefEntries.Add(entry);
                        m.ReliefLaunchesTriggered++;
                        ReliefLaunched?.Invoke(m, entry);
                    }
                }
            }
            else
            {
                m.LastBlockReason = reason;
                ReliefBlocked?.Invoke(m, reason);
            }
        }

        // 5. Coverage umbrella tracking
        bool nowCovered = m.ActiveEntries.Count > 0 || m.OutgoingEntries.Count > 0;
        if (m.CoverageActive && !nowCovered)
            m.CoverageGapsObserved++;
        m.CoverageActive = nowCovered;
    }

    private void ConfigureMissionAircraft(AtoMission m, Aircraft ac)
    {
        if (ac == null || !IsInstanceValid(ac)) return;
        ac.AltitudeOverrideM = m.OrbitAltitudeM;
        ac.OrderMoveTo(m.OrbitAnchorA);
        if (m.OrbitAnchorA.DistanceTo(m.OrbitAnchorB) > 500f)
            ac.AppendMoveWaypoint(m.OrbitAnchorB);

        if (m.Kind == AtoMissionKind.TankerTrack && ac.GetNodeOrNull<TankerController>("TankerController") == null)
        {
            var tc = new TankerController
            {
                Name = "TankerController",
                TankerAircraft = ac,
                OffloadFuelKg = ac.Loadout?.OffloadFuelKg > 0f ? ac.Loadout.OffloadFuelKg : 7000f,
                MaxOffloadFuelKg = ac.Loadout?.OffloadFuelKg > 0f ? ac.Loadout.OffloadFuelKg : 7000f,
            };
            ac.AddChild(tc);
            tc.SetRacetrack(m.OrbitAnchorA, m.OrbitAnchorB);
        }
        else if (m.Kind == AtoMissionKind.BarcapStation)
        {
            var ai = new BvrFlightAi
            {
                Name = $"AtoBarcap_{m.Id}_{ac.Name}",
                Side = ac.Side,
                Roe = m.Roe,
                World = World ?? ac.World ?? GetParent(),
            };
            (World ?? ac.World ?? GetParent())?.AddChild(ai);
            ai.AddMember(ac, 4);
        }
    }

    private void StepPackage(AtoPackage pkg)
    {
        if (pkg == null || pkg.State is AtoPackageState.Staged or AtoPackageState.Completed or AtoPackageState.Aborted)
            return;

        // 1. Launch due package elements at their staggered ScheduledLaunchTime
        bool allLaunched = true;
        foreach (var el in pkg.Elements)
        {
            if (el.Launched) continue;
            allLaunched = false;
            if (SimClockSec + 1e-3 < el.ScheduledLaunchTime) continue;
            if (el.Airbase == null || !IsInstanceValid(el.Airbase)) continue;

            // Ensure entries are spotted
            bool allSpotted = true;
            foreach (var e in el.Entries)
            {
                if (e.State == AirframeState.InHangar)
                {
                    el.Airbase.SpotAircraft(e);
                    allSpotted = false;
                }
                else if (e.State != AirframeState.SpottedReady)
                {
                    allSpotted = false;
                }
            }
            if (!allSpotted) continue;

            var capturedEl = el;
            if (el.Airbase.LaunchFlight(el.Entries, out _, onSpawned: ac => ConfigurePackageAircraft(pkg, capturedEl, ac)))
                el.Launched = true;
        }

        if (allLaunched && pkg.State == AtoPackageState.Launching)
            pkg.State = AtoPackageState.Ingress;

        // 2. When airborne strikers reach standoff release range, trigger shared TotStrikePackage salvo
        if (!pkg.TotReleased && pkg.State is AtoPackageState.Launching or AtoPackageState.Ingress)
        {
            var airborneStrikers = new List<Aircraft>();
            int expectedStrikers = 0;
            Vector3 targetPos = pkg.EffectiveTargetPos with { Y = 0f };
            bool anyInReleaseRange = false;

            foreach (var el in pkg.Elements)
            {
                if (el.Role != AtoPackageRole.Strikers) continue;
                foreach (var e in el.Entries)
                {
                    if (e == null || !e.IsAlive) continue;
                    expectedStrikers++;
                    if (e.State == AirframeState.Airborne && e.LiveAircraft != null && IsInstanceValid(e.LiveAircraft))
                    {
                        airborneStrikers.Add(e.LiveAircraft);
                        float d = (e.LiveAircraft.GlobalPosition with { Y = 0f }).DistanceTo(targetPos);
                        if (d <= pkg.StrikeReleaseRangeM)
                            anyInReleaseRange = true;
                    }
                }
            }

            if (airborneStrikers.Count > 0 && airborneStrikers.Count >= expectedStrikers && anyInReleaseRange)
            {
                var tot = TotScheduler.CreateStagedPackage(pkg.TargetTrack, StrikeCoordinationMode.TimeOnTarget, bufferSec: 0.5f);
                tot.FallbackTargetPoint = pkg.EffectiveTargetPos;

                foreach (var striker in airborneStrikers)
                {
                    tot.AddOrder(new ShooterOrder
                    {
                        Aircraft = striker,
                        TargetTrack = pkg.TargetTrack,
                        FallbackTargetPoint = pkg.EffectiveTargetPos,
                        WeaponSettings = NsmSettings.Harpoon,
                        SalvoCount = Mathf.Max(pkg.RoundsPerStriker, 1),
                    });
                }

                if (TotScheduler.ExecutePackage(tot))
                {
                    pkg.TotPackage = tot;
                    pkg.TotReleased = true;
                    pkg.State = AtoPackageState.WeaponRelease;
                    PackageTotReleased?.Invoke(pkg, tot);
                }
            }
        }

        if (pkg.TotReleased && pkg.TotPackage != null && pkg.TotPackage.State == StrikePackageState.Completed)
            pkg.State = AtoPackageState.Completed;
    }

    private void ConfigurePackageAircraft(AtoPackage pkg, AtoPackageElement el, Aircraft ac)
    {
        if (ac == null || !IsInstanceValid(ac)) return;
        Vector3 target = pkg.EffectiveTargetPos;

        if (el.IngressWaypoints.Count > 0)
        {
            ac.OrderMoveTo(el.IngressWaypoints[0]);
            for (int i = 1; i < el.IngressWaypoints.Count; i++)
                ac.AppendMoveWaypoint(el.IngressWaypoints[i]);
            ac.AppendMoveWaypoint(target);
        }
        else
        {
            ac.OrderMoveTo(target);
        }

        switch (el.Role)
        {
            case AtoPackageRole.SweepEscort:
            {
                var ai = new BvrFlightAi
                {
                    Name = $"PkgSweep_{pkg.Id}_{ac.Name}",
                    Side = ac.Side,
                    Roe = RoeState.WeaponsFree,
                    World = World ?? ac.World ?? GetParent(),
                };
                (World ?? ac.World ?? GetParent())?.AddChild(ai);
                ai.AddMember(ac, 4);
                break;
            }
            case AtoPackageRole.EwEscort:
            {
                var pod = StandoffEwPod.AttachTo(ac, beamHalfWidthDeg: 22f, jamStrength: 6.0f);
                pod.TargetPosition = target;
                break;
            }
            case AtoPackageRole.Strikers:
            {
                if (ac.GetNodeOrNull<P8Launcher>("P8Launcher") == null)
                {
                    var launcher = new P8Launcher
                    {
                        Name = "P8Launcher",
                        Aircraft = ac,
                        World = World ?? ac.World ?? GetParent(),
                        WeaponSettings = NsmSettings.Harpoon,
                    };
                    ac.AddChild(launcher);
                }
                break;
            }
            case AtoPackageRole.SupportTanker:
            {
                Vector3 mid = (ac.GlobalPosition + target) * 0.5f;
                var tc = new TankerController
                {
                    Name = "TankerController",
                    TankerAircraft = ac,
                    OffloadFuelKg = ac.Loadout?.OffloadFuelKg > 0f ? ac.Loadout.OffloadFuelKg : 7000f,
                    MaxOffloadFuelKg = ac.Loadout?.OffloadFuelKg > 0f ? ac.Loadout.OffloadFuelKg : 7000f,
                };
                ac.AddChild(tc);
                tc.SetRacetrack(mid + new Vector3(-3000f, 0f, 0f), mid + new Vector3(3000f, 0f, 0f));
                break;
            }
        }
    }

    private static bool IsAssignedToMission(AtoMission m, SquadronEntry e) =>
        m.ActiveEntries.Contains(e) || m.ReliefEntries.Contains(e) || m.OutgoingEntries.Contains(e);

    private static AirbaseController FindAirbaseOwning(AtoMission m, SquadronEntry e)
    {
        foreach (var ab in m.AssignedAirbases)
            if (ab != null && IsInstanceValid(ab) && ab.Roster.Contains(e)) return ab;
        return null;
    }
}
