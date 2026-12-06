using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Vehicles;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Ai.Opfor;

/// <summary>Honest post-strike Battle Damage Assessment (BDA) classification inferred strictly from Red sensors.</summary>
public enum BdaAssessment
{
    Pending = 0,
    Intact = 1,
    Crippled = 2,
    SunkAssumed = 3,
}

/// <summary>Tracked post-strike BDA state for a single targeted <see cref="OpforContact"/>.</summary>
public sealed class BdaRecord
{
    public ulong ContactKey;
    public string TrackLabel = "";
    public double StrikeArrivalTimeSec;
    public float PreStrikeSpeedMps;
    public bool PreStrikeHadEmitter;
    public BdaAssessment Assessment = BdaAssessment.Pending;
    public double? AssessedAtSec;
    public string Reason = "Awaiting TOT";
}

/// <summary>
/// Red Honest BDA, Force Preservation &amp; Logistics Controller (Slice 4 Phase 4):
/// <list type="bullet">
///   <item>Tracks <see cref="BdaRecord.StrikeArrivalTimeSec"/> per targeted <see cref="OpforContact"/> and classifies
///   post-strike behavior strictly from observed track speed drops, emitter silence, or track disappearance under
///   continuous Red sensor coverage (never reads Blue <see cref="Ships.Hulls.HullState"/>).</item>
///   <item>Disengages Winchester (&lt; <see cref="OpforRules.WinchesterAmmoShare"/>) or heavily damaged
///   (&lt; <see cref="OpforRules.RetreatHullFraction"/>) Red ships to the nearest intact Red Pier/Shipyard to reload/repair.</item>
///   <item>Automatically enables <see cref="EaboShootAndScoot"/> along Red island roads for Red coastal TEL launchers.</item>
/// </list>
/// </summary>
public partial class OpforBdaAndLogistics : Node
{
    public static OpforBdaAndLogistics Current { get; private set; }

    private readonly Dictionary<ulong, BdaRecord> _records = new();
    private readonly HashSet<ulong> _crippledKeys = new();
    private readonly HashSet<ulong> _sunkAssumedKeys = new();
    private readonly Dictionary<ulong, TheaterSite> _retreatingShips = new();

    public IReadOnlyDictionary<ulong, BdaRecord> Records => _records;
    public IReadOnlyCollection<ulong> CrippledKeys => _crippledKeys;
    public IReadOnlyCollection<ulong> SunkAssumedKeys => _sunkAssumedKeys;
    public IReadOnlyDictionary<ulong, TheaterSite> RetreatingShips => _retreatingShips;

    public event Action<BdaRecord> BdaAssessed;
    public event Action<Ship, TheaterSite, string> ShipDisengagedToDock;

    private float _evalTimer;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public bool IsSunkAssumed(ulong contactKey) => _sunkAssumedKeys.Contains(contactKey);
    public bool IsCrippled(ulong contactKey) => _crippledKeys.Contains(contactKey);

    public BdaRecord GetRecord(ulong contactKey) =>
        _records.TryGetValue(contactKey, out var rec) ? rec : null;

    /// <summary>
    /// Registers an expected or completed Red strike arrival time against <paramref name="contact"/>
    /// so post-strike BDA can compare pre-strike vs. post-strike observed track behavior.
    /// </summary>
    public BdaRecord RegisterStrikeArrival(OpforContact contact, double strikeArrivalTimeSec)
    {
        if (contact == null) return null;
        var rec = new BdaRecord
        {
            ContactKey = contact.ContactKey,
            TrackLabel = contact.TrackLabel,
            StrikeArrivalTimeSec = strikeArrivalTimeSec,
            PreStrikeSpeedMps = Mathf.Max(contact.PreStrikeSpeedMps, Mathf.Max(contact.EstimatedSpeedMps, contact.PeakObservedSpeedMps)),
            PreStrikeHadEmitter = contact.PreStrikeHadEmitter || contact.HadMilitaryEmitter || contact.IsEmittingNow,
            Assessment = BdaAssessment.Pending,
            Reason = $"Monitoring BDA after TOT {strikeArrivalTimeSec:0.#} s",
        };
        _records[contact.ContactKey] = rec;
        return rec;
    }

    public override void _Process(double delta)
    {
        var rules = OpforRules.Load();
        if (!rules.Enabled) return;

        _evalTimer += (float)delta;
        float interval = Mathf.Max(rules.UpdateIntervalSec, 0.2f);
        if (_evalTimer < interval) return;
        _evalTimer = 0f;

        var director = OpforDirector.Current;
        EvaluateLive(director, rules);
    }

    /// <summary>Runs one live evaluation pass for post-strike BDA, Red ship disengagement, and Red TEL auto-scoot.</summary>
    public void EvaluateLive(OpforDirector director, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();

        // 1. Honest post-strike BDA against OpforPicture
        if (director != null)
            EvaluateBdaLive(director, rules);

        // 2. Red ship Winchester / hull-damage disengagement to nearest intact Red Pier/Shipyard
        EvaluateRedShipLogistics(rules);

        // 3. Autonomous Red coastal TEL shoot-and-scoot along Red island road network
        if (rules.RedTelAutoScoot)
            EnsureRedTelAutoScoot(rules.RedSide);
    }

    // -------------------------------------------------------------------------
    // Pure-C# Rule Helpers (zero Blue ground-truth access; unit-tested in Part A)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Evaluates honest post-strike BDA for a tracked <see cref="BdaRecord"/> strictly from
    /// observed <paramref name="currentContact"/> speed/emissions or track loss under active Red sensor coverage.
    /// </summary>
    public static BdaAssessment EvaluateBda(
        BdaRecord record,
        OpforContact currentContact,
        double nowSec,
        bool hasActiveRedSensorCoverage,
        OpforRules rules = null)
    {
        if (record == null) return BdaAssessment.Pending;
        rules ??= OpforRules.Load();

        double elapsed = nowSec - record.StrikeArrivalTimeSec;
        if (elapsed < 0.0) return BdaAssessment.Pending;

        if (currentContact != null)
        {
            bool speedDropped = record.PreStrikeSpeedMps >= rules.MinBaselineSpeedMps
                && currentContact.EstimatedSpeedMps <= record.PreStrikeSpeedMps * (1f - rules.ExploitationSpeedDropFraction);

            bool emitterSilenced = record.PreStrikeHadEmitter && !currentContact.IsEmittingNow;

            if (speedDropped || emitterSilenced || currentContact.IsDegraded)
                return BdaAssessment.Crippled;

            if (elapsed >= rules.BdaWindowSec)
                return BdaAssessment.Intact;

            return BdaAssessment.Pending;
        }

        // Firm track dropped: only assume sunk if Red maintains active sensor coverage through the confirmation window
        if (hasActiveRedSensorCoverage && elapsed >= rules.BdaSunkConfirmSec)
            return BdaAssessment.SunkAssumed;

        return BdaAssessment.Pending;
    }

    /// <summary>
    /// Returns true if a Red combatant should disengage for reload/repair:
    /// ammo below <see cref="OpforRules.WinchesterAmmoShare"/> (default 25%) or hull HP below
    /// <see cref="OpforRules.RetreatHullFraction"/> (default 50%).
    /// </summary>
    public static bool ShouldDisengageForLogistics(float ammoShare01, float hullHpFraction01, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        return ammoShare01 < rules.WinchesterAmmoShare || hullHpFraction01 < rules.RetreatHullFraction;
    }

    /// <summary>
    /// Selects the nearest operational friendly <see cref="TheaterSite"/> Pier or Shipyard for <paramref name="redSide"/>,
    /// automatically skipping any destroyed or non-operational sites.
    /// When <paramref name="preferShipyard"/> is true (hull damage), prefers an operational Shipyard if one exists.
    /// </summary>
    public static TheaterSite SelectNearestIntactRedDock(
        Vector3 shipPos,
        int redSide,
        IReadOnlyList<TheaterSite> sites,
        bool preferShipyard = false)
    {
        if (sites == null || sites.Count == 0) return null;

        TheaterSite bestShipyard = null;
        float bestShipyardDistSq = float.MaxValue;
        TheaterSite bestAnyDock = null;
        float bestAnyDistSq = float.MaxValue;

        foreach (var s in sites)
        {
            if (s == null || s.Side != redSide || !s.IsOperational) continue;
            bool isPier = s.Kind == TerrainGenerator.SiteKind.Pier;
            bool isYard = s.Kind == TerrainGenerator.SiteKind.Shipyard;
            if (!isPier && !isYard) continue;

            Vector3 dockPos = s.DockWorldPos;
            float dx = dockPos.X - shipPos.X;
            float dz = dockPos.Z - shipPos.Z;
            float dSq = dx * dx + dz * dz;

            if (dSq < bestAnyDistSq)
            {
                bestAnyDistSq = dSq;
                bestAnyDock = s;
            }
            if (isYard && dSq < bestShipyardDistSq)
            {
                bestShipyardDistSq = dSq;
                bestShipyard = s;
            }
        }

        if (preferShipyard && bestShipyard != null) return bestShipyard;
        return bestAnyDock;
    }

    // -------------------------------------------------------------------------
    // Live Evaluation Internals
    // -------------------------------------------------------------------------

    private void EvaluateBdaLive(OpforDirector director, OpforRules rules)
    {
        double now = director.SimClockSec;
        var pic = director.Picture;

        // Auto-register any contact marked StrikeCommitted in OpforPicture that doesn't have a BdaRecord yet
        foreach (var c in pic.Contacts)
        {
            if (c.StrikeCommitted && !_records.ContainsKey(c.ContactKey))
                RegisterStrikeArrival(c, c.StrikeTimeSec ?? now);
        }

        bool hasCoverage = HasActiveRedSensorCoverage(rules.RedSide);

        foreach (var rec in _records.Values)
        {
            if (rec.Assessment is BdaAssessment.Crippled or BdaAssessment.SunkAssumed) continue;

            var contact = pic.Find(rec.ContactKey);
            var assessed = EvaluateBda(rec, contact, now, hasCoverage, rules);
            if (assessed == BdaAssessment.Pending) continue;

            rec.Assessment = assessed;
            rec.AssessedAtSec = now;

            if (assessed == BdaAssessment.Crippled)
            {
                _crippledKeys.Add(rec.ContactKey);
                if (contact != null)
                {
                    if (rec.PreStrikeSpeedMps >= rules.MinBaselineSpeedMps
                        && contact.EstimatedSpeedMps <= rec.PreStrikeSpeedMps * (1f - rules.ExploitationSpeedDropFraction))
                        contact.ObservedSpeedDrop = true;
                    if (rec.PreStrikeHadEmitter && !contact.IsEmittingNow)
                        contact.ObservedEmitterSilentAfterStrike = true;
                }
                rec.Reason = "Observed speed drop or emitter silence after TOT";
            }
            else if (assessed == BdaAssessment.SunkAssumed)
            {
                _sunkAssumedKeys.Add(rec.ContactKey);
                rec.Reason = "Firm track lost and absent under Red sensor coverage";
            }
            else if (assessed == BdaAssessment.Intact)
            {
                rec.Reason = "Speed and emissions unchanged through BDA window";
            }

            BdaAssessed?.Invoke(rec);
        }
    }

    private void EvaluateRedShipLogistics(OpforRules rules)
    {
        var reg = TheaterSiteRegistry.Current;
        if (reg == null || reg.Sites.Count == 0) return;

        foreach (var ship in Ship.All)
        {
            if (ship == null || !GodotObject.IsInstanceValid(ship) || ship.Sunk || !ship.IsInsideTree()) continue;
            if (ship.Side != rules.RedSide) continue;

            ulong id = ship.GetInstanceId();
            ComputeRedShipAmmoAndHull(ship, out float ammoShare, out float hullFrac, out bool hasWeapons);

            bool needsDock = (hasWeapons && ammoShare < rules.WinchesterAmmoShare)
                || hullFrac < rules.RetreatHullFraction;

            if (needsDock)
            {
                bool alreadyHeadingToValidDock = _retreatingShips.TryGetValue(id, out var existingSite)
                    && existingSite != null && existingSite.IsOperational;

                if (!alreadyHeadingToValidDock)
                {
                    bool preferShipyard = hullFrac < rules.RetreatHullFraction;
                    var site = SelectNearestIntactRedDock(ship.GlobalPosition, rules.RedSide, reg.Sites, preferShipyard);
                    if (site != null)
                    {
                        ship.OrderDockAt(site);
                        _retreatingShips[id] = site;
                        string reason = hullFrac < rules.RetreatHullFraction
                            ? $"Hull {hullFrac * 100f:0}% < {rules.RetreatHullFraction * 100f:0}%"
                            : $"Winchester {ammoShare * 100f:0}% < {rules.WinchesterAmmoShare * 100f:0}%";
                        ShipDisengagedToDock?.Invoke(ship, site, reason);
                    }
                }
            }
            else if (_retreatingShips.ContainsKey(id))
            {
                // Ship has reloaded and repaired sufficiently to return to operations
                if ((!hasWeapons || ammoShare >= 0.85f) && hullFrac >= 0.80f)
                    _retreatingShips.Remove(id);
            }
        }
    }

    private static void EnsureRedTelAutoScoot(int redSide)
    {
        foreach (var v in NmesisVehicle.All)
        {
            if (v == null || !GodotObject.IsInstanceValid(v) || v.Destroyed || !v.IsInsideTree()) continue;
            if (v.Side != redSide) continue;

            var scoot = EaboShootAndScoot.For(v);
            if (scoot != null && scoot.AutoScootOverride != true)
                scoot.AutoScootOverride = true;
        }

        foreach (var slv in ShahedLauncherVehicle.All)
        {
            if (slv == null || !GodotObject.IsInstanceValid(slv) || slv.Destroyed || !slv.IsInsideTree()) continue;
            if (slv.Side != redSide) continue;

            var scoot = EaboShootAndScoot.For(slv);
            if (scoot != null && scoot.AutoScootOverride != true)
                scoot.AutoScootOverride = true;
        }
    }

    private static bool HasActiveRedSensorCoverage(int redSide)
    {
        foreach (var s in Ship.All)
        {
            if (s == null || !GodotObject.IsInstanceValid(s) || s.Sunk || !s.IsInsideTree()) continue;
            if (s.Side == redSide && s.GetChildren().OfType<ShipRadar>().Any()) return true;
        }
        foreach (var a in Aircraft.Aircraft.All)
        {
            if (a == null || !GodotObject.IsInstanceValid(a) || !a.IsInsideTree()) continue;
            if (a.Side == redSide) return true;
        }
        foreach (var site in FixedRadarSite.All)
        {
            if (site == null || !GodotObject.IsInstanceValid(site)) continue;
            if (site.Side == redSide && site.IsOperational) return true;
        }
        return false;
    }

    /// <summary>Reads strictly Red's own ship launcher stocks and hull section HP.</summary>
    public static void ComputeRedShipAmmoAndHull(Ship ship, out float ammoShare01, out float hullHpFrac01, out bool hasWeapons)
    {
        int ready = 0, max = 0;
        foreach (Node ch in ship.GetChildren())
        {
            if (ch is NsmLauncher nsm && nsm.Cells.Count > 0)
            {
                ready += nsm.ReadyCount;
                max += nsm.Cells.Count;
            }
            else if (ch is Sm6VlsLauncher vls && vls.MaxCells > 0)
            {
                ready += vls.Ready;
                max += vls.MaxCells;
            }
        }
        hasWeapons = max > 0;
        ammoShare01 = max > 0 ? Mathf.Clamp((float)ready / max, 0f, 1f) : 1f;

        var hull = ship.GetChildren().OfType<ShipDamage>().FirstOrDefault()?.State;
        if (hull != null && hull.Sections.Count > 0)
        {
            float hp = 0f, maxHp = 0f;
            foreach (var sec in hull.Sections)
            {
                hp += Mathf.Max(sec.Hp, 0f);
                maxHp += Mathf.Max(sec.MaxHp, 0f);
            }
            hullHpFrac01 = maxHp > 0f ? Mathf.Clamp(hp / maxHp, 0f, 1f) : 1f;
        }
        else
        {
            hullHpFrac01 = 1f;
        }
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"OpforBdaAndLogistics: {_records.Count} BDA track(s) ({_crippledKeys.Count} Crippled, {_sunkAssumedKeys.Count} SunkAssumed) · {_retreatingShips.Count} Red ship(s) disengaging to dock.");
        return sb.ToString();
    }
}
