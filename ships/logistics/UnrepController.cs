using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships.Hulls;
using NavalWargame.Ships.Mobility;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ciws;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Nulka;
using NavalWargame.Weapons.Sm6;
using NavalWargame.Weapons.Torpedo;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Ships.Logistics;

public enum UnrepState
{
    Idle,
    Approaching,
    Connected,
    Broken,
    Completed,
}

public readonly struct UnrepCheck
{
    public readonly bool Eligible;
    public readonly string Reason;
    public readonly float DistanceM;
    public readonly float HeadingDiffDeg;

    public UnrepCheck(bool eligible, string reason, float distanceM, float headingDiffDeg)
    {
        Eligible = eligible;
        Reason = reason;
        DistanceM = distanceM;
        HeadingDiffDeg = headingDiffDeg;
    }
}

/// <summary>
/// Per-ship replenishment controller handling both:
///   1) Underway Replenishment (UNREP) alongside a <see cref="ClfShip"/> (T-AO / T-AKE): station-keeping,
///      envelope gating, fuel &amp; non-VLS store transfer, combined acoustic/radar signature increase,
///      and immediate emergency breakaway on hard maneuvers or excessive sea state.
///   2) Pier / Shipyard VLS reload &amp; hull repair when moored within <see cref="LogisticsRules.PierDockRadiusM"/>
///      of an intact friendly <see cref="TheaterSite"/>.
/// </summary>
public partial class UnrepController : Node
{
    public Ship Ship { get; set; }
    public ClfShip TargetClf { get; private set; }
    public UnrepState State { get; private set; } = UnrepState.Idle;
    public bool AutoStation { get; private set; } = true;
    public bool AutoDisconnectOnComplete { get; set; } = true;
    public string LastBreakReason { get; private set; } = "";

    public TheaterSite DockTargetSite { get; set; }
    public TheaterSite DockedSite { get; private set; }
    public bool IsStationKeeping => TargetClf != null && AutoStation && State is UnrepState.Approaching or UnrepState.Connected;
    public bool RigConnected => State == UnrepState.Connected;
    public bool IsReloadingVls { get; private set; }
    public bool IsRepairingAtShipyard { get; private set; }
    public float VlsReloadProgress01 { get; private set; }

    public float FuelTransferredTons { get; private set; }
    public int StoresReloaded { get; private set; }
    public int VlsCellsReloaded { get; private set; }
    public float ShipyardHpRepaired { get; private set; }

    public event Action<ClfShip> UnrepConnected;
    public event Action<string> RigBroken;
    public event Action UnrepCompleted;
    public event Action<TheaterSite, string> VlsCellReloaded;

    private int _sideSign = 1;
    private float _storesTimer;
    private float _vlsTimer;
    private float _lastHeadingDeg;
    private bool _haveLastHeading;
    private float _measuredTurnRateDegPerSec;
    private ClfShip _lastClfRef;
    private float _clfLastHeadingDeg;
    private bool _clfHaveLastHeading;
    private float _clfMeasuredTurnRateDegPerSec;
    private TheaterSite _activeShipyardSlot;

    public string StatusSummary
    {
        get
        {
            if (State == UnrepState.Connected && TargetClf?.Ship != null)
                return $"UNREP CONNECTED ({TargetClf.Ship.Name})";
            if (State == UnrepState.Approaching && TargetClf?.Ship != null)
                return $"UNREP APPROACH ({TargetClf.Ship.Name})";
            if (DockedSite != null)
            {
                if (IsRepairingAtShipyard && IsReloadingVls) return $"DOCKED {DockedSite.Name} (REPAIR + VLS)";
                if (IsRepairingAtShipyard) return $"DOCKED {DockedSite.Name} (REPAIR)";
                if (IsReloadingVls) return $"DOCKED {DockedSite.Name} (VLS RELOAD)";
                return $"MOORED ({DockedSite.Name})";
            }
            if (State == UnrepState.Broken) return $"UNREP BROKEN ({LastBreakReason})";
            return "";
        }
    }

    public static UnrepController Find(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        int n = ship.GetChildCount();
        for (int i = 0; i < n; i++)
            if (ship.GetChild(i) is UnrepController u) return u;
        return null;
    }

    public static UnrepController For(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        if (Find(ship) is { } existing) return existing;
        var ctrl = new UnrepController { Name = "UnrepController", Ship = ship };
        ship.AddChild(ctrl);
        return ctrl;
    }

    public override void _Ready()
    {
        Ship ??= GetParent() as Ship;
        if (Ship != null)
        {
            _lastHeadingDeg = Ship.CurrentHeadingDeg;
            _haveLastHeading = true;
        }
    }

    public override void _ExitTree()
    {
        ClearSignatures();
        if (_lastClfRef != null && IsInstanceValid(_lastClfRef))
            _lastClfRef.UnregisterReceiver(this);
        _lastClfRef = null;
        if (_activeShipyardSlot != null)
        {
            TheaterSiteRegistry.Current?.ReleaseRepairSlot(Ship);
            _activeShipyardSlot = null;
        }
    }

    /// <summary>
    /// Pure-C# UNREP geometry, speed, sea-state, and maneuver envelope evaluation.
    /// Shared by Part A pure-math verification and live ship rig monitoring.
    /// </summary>
    public static UnrepCheck EvaluateConditions(
        float distanceM,
        float receiverHeadingDeg,
        float clfHeadingDeg,
        float receiverSpeedKn,
        float clfSpeedKn,
        int seaState,
        float receiverTurnRateDegPerSec = 0f,
        float clfTurnRateDegPerSec = 0f,
        bool sameSide = true,
        bool bothAlive = true,
        LogisticsRules rules = null)
    {
        rules ??= LogisticsRules.Load();
        float headingDiff = Mathf.Abs(Mathf.Wrap(receiverHeadingDeg - clfHeadingDeg, -180f, 180f));

        if (!bothAlive)
            return new UnrepCheck(false, "ship sunk or foundering", distanceM, headingDiff);
        if (!sameSide)
            return new UnrepCheck(false, "side mismatch", distanceM, headingDiff);
        if (seaState > rules.UnrepMaxSeaState)
            return new UnrepCheck(false, $"sea state {seaState} exceeds UNREP limit ({rules.UnrepMaxSeaState})", distanceM, headingDiff);
        if (distanceM > rules.UnrepMaxDistanceM)
            return new UnrepCheck(false, $"separation {distanceM:0} m exceeds {rules.UnrepMaxDistanceM:0} m", distanceM, headingDiff);
        if (headingDiff > rules.UnrepMaxHeadingDiffDeg)
            return new UnrepCheck(false, $"heading mismatch {headingDiff:0.0}° exceeds ±{rules.UnrepMaxHeadingDiffDeg:0}°", distanceM, headingDiff);
        if (receiverSpeedKn < rules.UnrepMinSpeedKn || receiverSpeedKn > rules.UnrepMaxSpeedKn)
            return new UnrepCheck(false, $"receiver speed {receiverSpeedKn:0.0} kn outside {rules.UnrepMinSpeedKn:0}–{rules.UnrepMaxSpeedKn:0} kn", distanceM, headingDiff);
        if (clfSpeedKn < rules.UnrepMinSpeedKn || clfSpeedKn > rules.UnrepMaxSpeedKn)
            return new UnrepCheck(false, $"CLF speed {clfSpeedKn:0.0} kn outside {rules.UnrepMinSpeedKn:0}–{rules.UnrepMaxSpeedKn:0} kn", distanceM, headingDiff);
        if (Mathf.Abs(receiverTurnRateDegPerSec) > rules.UnrepBreakTurnRateDegPerSec
            || Mathf.Abs(clfTurnRateDegPerSec) > rules.UnrepBreakTurnRateDegPerSec)
            return new UnrepCheck(false, "hard maneuver exceeded UNREP turn rate limit", distanceM, headingDiff);

        return new UnrepCheck(true, "rig clear", distanceM, headingDiff);
    }

    public bool BeginUnrep(ClfShip clf, bool autoStation = true)
    {
        if (clf?.Ship == null || Ship == null || !IsInstanceValid(clf) || !IsInstanceValid(clf.Ship) || clf.Ship == Ship)
            return false;
        if (Ship.Sunk || clf.Ship.Sunk || Ship.Side != clf.Ship.Side)
            return false;

        if (_lastClfRef != null && _lastClfRef != clf && IsInstanceValid(_lastClfRef))
            _lastClfRef.UnregisterReceiver(this);

        TargetClf = clf;
        DockTargetSite = null;
        AutoStation = autoStation;
        LastBreakReason = "";
        _storesTimer = 0f;

        if (autoStation)
        {
            Ship.LeaveFormation();
            Ship.ClearIndividualMoveOrders();
            Vector3 rel = (Ship.GlobalPosition - clf.Ship.GlobalPosition) with { Y = 0f };
            Vector3 clfRight = clf.Ship.Forward.Cross(Vector3.Up).Normalized();
            _sideSign = rel.Dot(clfRight) >= 0f ? 1 : -1;
        }

        State = UnrepState.Approaching;
        return true;
    }

    public void EndUnrep(string reason = "complete")
    {
        bool wasConnected = State == UnrepState.Connected;
        ClearSignatures();
        if (_lastClfRef != null && IsInstanceValid(_lastClfRef))
            _lastClfRef.UnregisterReceiver(this);
        _lastClfRef = null;
        TargetClf = null;
        AutoStation = false;
        State = reason == "complete" ? UnrepState.Completed : UnrepState.Idle;
        if (wasConnected && reason == "complete")
            UnrepCompleted?.Invoke();
    }

    /// <summary>Cancels auto-stationing and immediately breaks any active UNREP rig on manual override.</summary>
    public void CancelAutoStation(string reason = "manual maneuver")
    {
        AutoStation = false;
        if (State == UnrepState.Connected)
            BreakRig(reason);
        else if (State == UnrepState.Approaching)
        {
            TargetClf = null;
            State = UnrepState.Idle;
        }
    }

    /// <summary>Called by <see cref="Ship.StepOrders"/> prior to <see cref="ShipHandling.Step"/>.</summary>
    internal void StepOrders(float dt)
    {
        if (!IsStationKeeping || Ship == null || Ship.Sunk || TargetClf?.Ship == null || !IsInstanceValid(TargetClf.Ship))
            return;

        var rules = LogisticsRules.Load();
        if (rules.EnforceFuelAndAmmo && Ship.Fuel != null && Ship.Fuel.IsEmpty)
            return;

        Ship clfShip = TargetClf.Ship;
        Vector3 clfPos = clfShip.GlobalPosition with { Y = 0f };
        Vector3 clfFwd = clfShip.Forward;
        Vector3 clfRight = clfFwd.Cross(Vector3.Up).Normalized();
        float lateralM = Mathf.Clamp((Ship.Beam + clfShip.Beam) * 0.5f + 42f, 55f, rules.UnrepMaxDistanceM * 0.62f);

        Vector3 station = clfPos + clfRight * (_sideSign * lateralM);
        Vector3 myPos = Ship.GlobalPosition with { Y = 0f };
        Vector3 toStation = station - myPos;
        float dist = toStation.Length();

        float along = toStation.Dot(clfFwd);
        float cross = toStation.Dot(clfRight);
        float hdgDiff = Mathf.Abs(Mathf.Wrap(Ship.CurrentHeadingDeg - clfShip.CurrentHeadingDeg, -180f, 180f));
        float clfSpeedKn = clfShip.Speed / MobilitySettings.Knot;
        float unrepSpeedKn = Mathf.Clamp(clfSpeedKn, rules.UnrepMinSpeedKn, rules.UnrepMaxSpeedKn);

        float desiredHeadingDeg;
        float desiredSpeedKn;

        if (dist > 95f || hdgDiff > 10f)
        {
            float leadM = Mathf.Clamp(dist * 0.45f, 25f, 260f);
            Vector3 aim = (station + clfFwd * leadM) - myPos;
            desiredHeadingDeg = aim.LengthSquared() > 1f
                ? Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(aim.X, -aim.Z)), 360f)
                : clfShip.CurrentHeadingDeg;
            float farBlend = Mathf.Clamp((dist - 70f) / 280f, 0f, 1f);
            float catchUp = Mathf.Min(Ship.MaxSpeedKnots, Mathf.Max(unrepSpeedKn + 8f, 22f));
            desiredSpeedKn = Mathf.Lerp(unrepSpeedKn + Mathf.Clamp(along * 0.05f, -3f, 4f), catchUp, farBlend);
            desiredSpeedKn = Mathf.Clamp(desiredSpeedKn, 4f, Ship.MaxSpeedKnots);
        }
        else
        {
            float latCorrectionDeg = Mathf.Clamp(cross * 0.10f, -1.8f, 1.8f);
            desiredHeadingDeg = Mathf.PosMod(clfShip.CurrentHeadingDeg + latCorrectionDeg, 360f);
            desiredSpeedKn = Mathf.Clamp(unrepSpeedKn + along * 0.06f, rules.UnrepMinSpeedKn, rules.UnrepMaxSpeedKn);
        }

        Ship.OrderSpeedKnots(desiredSpeedKn);
        if (Ship.Handling != null)
            Ship.OrderHeading(desiredHeadingDeg);
        else
        {
            float err = Mathf.PosMod(desiredHeadingDeg - Ship.CurrentHeadingDeg + 180f, 360f) - 180f;
            float turn = Orders.RtsOrderRules.Load().FallbackTurnRate * dt;
            Ship.Rotation = new Vector3(0f, -Mathf.DegToRad(Ship.CurrentHeadingDeg + Mathf.Clamp(err, -turn, turn)), 0f);
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f || Ship == null || !IsInstanceValid(Ship)) return;

        UpdateTurnRates(dt);

        if (Ship.Sunk || (Ship.Damage?.State?.Foundering ?? false))
        {
            if (State == UnrepState.Connected) BreakRig("ship sunk");
            ReleaseActiveShipyardSlot();
            DockedSite = null;
            return;
        }

        var rules = LogisticsRules.Load();
        if (TargetClf != null)
        {
            StepUnrep(dt, rules);
            if (State == UnrepState.Connected)
            {
                DockedSite = null;
                IsReloadingVls = false;
                IsRepairingAtShipyard = false;
                VlsReloadProgress01 = 0f;
                ReleaseActiveShipyardSlot();
                return;
            }
        }

        StepPierAndShipyard(dt, rules);
    }

    private void UpdateTurnRates(float dt)
    {
        float curHdg = Ship.CurrentHeadingDeg;
        if (_haveLastHeading)
        {
            float dHdg = Mathf.Abs(Mathf.Wrap(curHdg - _lastHeadingDeg, -180f, 180f));
            _measuredTurnRateDegPerSec = Mathf.Max(Mathf.Abs(Ship.Handling?.TurnRateDeg ?? 0f), dHdg / dt);
        }
        _lastHeadingDeg = curHdg;
        _haveLastHeading = true;

        if (TargetClf?.Ship != null && IsInstanceValid(TargetClf.Ship))
        {
            if (_lastClfRef != TargetClf)
            {
                _clfHaveLastHeading = false;
                _clfMeasuredTurnRateDegPerSec = 0f;
            }
            float clfHdg = TargetClf.Ship.CurrentHeadingDeg;
            if (_clfHaveLastHeading)
            {
                float dClf = Mathf.Abs(Mathf.Wrap(clfHdg - _clfLastHeadingDeg, -180f, 180f));
                _clfMeasuredTurnRateDegPerSec = Mathf.Max(Mathf.Abs(TargetClf.Ship.Handling?.TurnRateDeg ?? 0f), dClf / dt);
            }
            _clfLastHeadingDeg = clfHdg;
            _clfHaveLastHeading = true;
        }
    }

    private void StepUnrep(float dt, LogisticsRules rules)
    {
        if (TargetClf == null || !IsInstanceValid(TargetClf) || TargetClf.Ship == null || !IsInstanceValid(TargetClf.Ship))
        {
            if (State == UnrepState.Connected) BreakRig("CLF lost");
            else { TargetClf = null; State = UnrepState.Idle; }
            return;
        }

        Ship clfShip = TargetClf.Ship;
        float distM = (Ship.GlobalPosition with { Y = 0f }).DistanceTo(clfShip.GlobalPosition with { Y = 0f });
        float rxKn = Ship.Speed / MobilitySettings.Knot;
        float clfKn = clfShip.Speed / MobilitySettings.Knot;
        bool bothAlive = !Ship.Sunk && !clfShip.Sunk
            && !(Ship.Damage?.State?.Foundering ?? false)
            && !(clfShip.Damage?.State?.Foundering ?? false);

        var check = EvaluateConditions(
            distM,
            Ship.CurrentHeadingDeg,
            clfShip.CurrentHeadingDeg,
            rxKn,
            clfKn,
            Conditions.SeaState,
            _measuredTurnRateDegPerSec,
            _clfMeasuredTurnRateDegPerSec,
            Ship.Side == clfShip.Side,
            bothAlive,
            rules);

        if (State == UnrepState.Approaching)
        {
            // Require slight turn-rate settling margin before connecting so the rig doesn't trip on the next frame.
            bool settledTurn = Mathf.Abs(_measuredTurnRateDegPerSec) <= rules.UnrepBreakTurnRateDegPerSec * 0.9f
                && Mathf.Abs(_clfMeasuredTurnRateDegPerSec) <= rules.UnrepBreakTurnRateDegPerSec * 0.9f;
            bool stationAvailable = TargetClf.ActiveReceivers.Contains(this)
                || TargetClf.ActiveReceivers.Count < Mathf.Max(TargetClf.RigStations, 1);

            if (check.Eligible && settledTurn && stationAvailable)
            {
                State = UnrepState.Connected;
                _lastClfRef = TargetClf;
                TargetClf.RegisterReceiver(this);
                ApplySignatures(rules);
                UnrepConnected?.Invoke(TargetClf);
            }
            return;
        }

        if (State != UnrepState.Connected) return;

        if (!check.Eligible)
        {
            BreakRig(check.Reason);
            return;
        }

        ApplySignatures(rules);

        float scale = Mathf.Max(rules.LogisticsTimeScale, 0.001f);
        // 1. Fuel transfer (t/min scaled by LogisticsTimeScale)
        if (Ship.Fuel != null && !Ship.Fuel.IsNuclear && Ship.Fuel.FuelSpaceTons > 0f && TargetClf.CargoFuelTons > 0f)
        {
            float maxRateTonsPerSec = (rules.FuelTransferTonsPerMin / 60f) / scale;
            float want = Mathf.Min(Ship.Fuel.FuelSpaceTons, maxRateTonsPerSec * dt);
            float drawn = TargetClf.DispenseFuel(want);
            float added = Ship.Fuel.Refuel(drawn);
            FuelTransferredTons += added;
        }

        // 2. Non-VLS stores/chaff/gun rounds transfer
        float storeInterval = Mathf.Max(rules.StoresReloadIntervalSec * scale, 0.05f);
        _storesTimer += dt;
        while (_storesTimer >= storeInterval)
        {
            _storesTimer -= storeInterval;
            if (!TransferOneNonVlsStoreBatch(TargetClf))
            {
                _storesTimer = 0f;
                break;
            }
        }

        if (AutoDisconnectOnComplete && !NeedsUnderwayReplenishment(TargetClf))
            EndUnrep("complete");
    }

    private void BreakRig(string reason)
    {
        LastBreakReason = reason;
        ClearSignatures();
        if (_lastClfRef != null && IsInstanceValid(_lastClfRef))
            _lastClfRef.UnregisterReceiver(this);
        _lastClfRef = null;
        TargetClf = null;
        AutoStation = false;
        State = UnrepState.Broken;
        RigBroken?.Invoke(reason);
    }

    private void ApplySignatures(LogisticsRules rules)
    {
        if (RadarEcho.For(Ship) is { } radarEcho)
            radarEcho.SignatureMultiplier = rules.UnrepRadarRcsMultiplier;
        if (Ship.GetNodeOrNull<SonarEcho>("SonarEcho") is { } sonarEcho)
            sonarEcho.ExtraNoiseDb = rules.UnrepAcousticNoiseDbBonus;
        TargetClf?.UpdateCombinedSignature();
    }

    private void ClearSignatures()
    {
        if (Ship == null || !IsInstanceValid(Ship)) return;
        if (RadarEcho.For(Ship) is { } radarEcho)
            radarEcho.SignatureMultiplier = 1f;
        if (Ship.GetNodeOrNull<SonarEcho>("SonarEcho") is { } sonarEcho)
            sonarEcho.ExtraNoiseDb = 0f;
    }

    private bool NeedsUnderwayReplenishment(ClfShip clf)
    {
        bool needsFuel = Ship.Fuel != null && !Ship.Fuel.IsNuclear && Ship.Fuel.FuelSpaceTons > 0.5f && clf.CargoFuelTons > 0f;
        if (needsFuel) return true;
        return HasNonVlsDemand(clf);
    }

    private bool HasNonVlsDemand(ClfShip clf)
    {
        foreach (Node ch in Ship.GetChildren())
        {
            if (ch is ChaffLauncher chaff && chaff.ExpendedCount > 0 && (clf == null || clf.CargoChaffRounds > 0))
                return true;
            if (ch is NulkaLauncher nulka && nulka.ExpendedCount > 0 && (clf == null || clf.CargoNulkaRounds > 0))
                return true;
            if (ch is NavalGun gun && (gun.Magazine?.MissingRounds ?? 0) > 0 && (clf == null || clf.CargoGunRounds > 0))
                return true;
            if (ch is CiwsMount ciws && ciws.MissingRounds > 0 && (clf == null || clf.CargoGunRounds > 0))
                return true;
        }
        return false;
    }

    private bool TransferOneNonVlsStoreBatch(ClfShip clf)
    {
        foreach (Node ch in Ship.GetChildren())
        {
            if (ch is ChaffLauncher chaff && chaff.ExpendedCount > 0 && (clf == null || clf.CargoChaffRounds > 0))
            {
                if (chaff.ReloadOneRound())
                {
                    if (clf != null) clf.CargoChaffRounds--;
                    StoresReloaded++;
                    return true;
                }
            }
            if (ch is NulkaLauncher nulka && nulka.ExpendedCount > 0 && (clf == null || clf.CargoNulkaRounds > 0))
            {
                if (nulka.ReloadOneRound())
                {
                    if (clf != null) clf.CargoNulkaRounds--;
                    StoresReloaded++;
                    return true;
                }
            }
            if (ch is NavalGun gun && gun.Magazine != null && gun.Magazine.MissingRounds > 0 && (clf == null || clf.CargoGunRounds > 0))
            {
                int batch = clf != null ? Mathf.Min(20, clf.CargoGunRounds) : 20;
                int added = gun.Magazine.RefillRounds(batch);
                if (added > 0)
                {
                    if (clf != null) clf.CargoGunRounds -= added;
                    StoresReloaded += added;
                    return true;
                }
            }
            if (ch is CiwsMount ciws && ciws.MissingRounds > 0 && (clf == null || clf.CargoGunRounds > 0))
            {
                int batch = clf != null ? Mathf.Min(100, clf.CargoGunRounds) : 100;
                int added = ciws.ReloadRounds(batch);
                if (added > 0)
                {
                    if (clf != null) clf.CargoGunRounds -= added;
                    StoresReloaded += added;
                    return true;
                }
            }
        }
        return false;
    }

    private void StepPierAndShipyard(float dt, LogisticsRules rules)
    {
        var reg = TheaterSiteRegistry.Current;
        if (reg == null)
        {
            DockedSite = null;
            IsReloadingVls = false;
            IsRepairingAtShipyard = false;
            VlsReloadProgress01 = 0f;
            ReleaseActiveShipyardSlot();
            return;
        }

        float speedKn = Ship.Speed / MobilitySettings.Knot;
        TheaterSite site = speedKn <= rules.PierMaxDockSpeedKn
            ? reg.NearestDock(Ship.GlobalPosition, Ship.Side, rules.PierDockRadiusM)
            : null;

        if (site == null || !site.IsOperational)
        {
            DockedSite = null;
            IsReloadingVls = false;
            IsRepairingAtShipyard = false;
            VlsReloadProgress01 = 0f;
            _vlsTimer = 0f;
            ReleaseActiveShipyardSlot();
            return;
        }

        DockedSite = site;
        float throughput = reg.ReloadThroughputFor(site, rules);
        if (throughput <= 0f)
        {
            IsReloadingVls = false;
            IsRepairingAtShipyard = false;
            VlsReloadProgress01 = 0f;
            ReleaseActiveShipyardSlot();
            return;
        }

        float scale = Mathf.Max(rules.LogisticsTimeScale, 0.001f);

        // 1. VLS cell reload (SM-6, NSM, Tomahawk, Torpedo) at Pier or Shipyard
        if (HasVlsReloadDemand(site))
        {
            IsReloadingVls = true;
            float cellInterval = Mathf.Max((rules.VlsReloadSecondsPerCell * scale) / throughput, 0.02f);
            _vlsTimer += dt;
            while (_vlsTimer >= cellInterval)
            {
                if (!ReloadOneVlsCellFromSite(site))
                {
                    _vlsTimer = 0f;
                    break;
                }
                _vlsTimer -= cellInterval;
                if (!HasVlsReloadDemand(site))
                {
                    _vlsTimer = 0f;
                    break;
                }
            }
            VlsReloadProgress01 = IsReloadingVls && HasVlsReloadDemand(site)
                ? Mathf.Clamp(_vlsTimer / cellInterval, 0f, 1f)
                : 0f;
            IsReloadingVls = HasVlsReloadDemand(site);
        }
        else
        {
            IsReloadingVls = false;
            VlsReloadProgress01 = 0f;
            _vlsTimer = 0f;
        }

        // 2. Fuel & non-VLS top-off at Pier or Shipyard
        if (Ship.Fuel != null && !Ship.Fuel.IsNuclear && Ship.Fuel.FuelSpaceTons > 0f && site.FuelTons > 0f)
        {
            float maxAdd = (rules.FuelTransferTonsPerMin / 60f) / scale * throughput * dt;
            float drawn = Mathf.Min(site.FuelTons, Mathf.Min(Ship.Fuel.FuelSpaceTons, maxAdd));
            if (drawn > 0f)
            {
                site.FuelTons -= drawn;
                FuelTransferredTons += Ship.Fuel.Refuel(drawn);
            }
        }

        if (HasNonVlsDemand(null))
        {
            float storeInterval = Mathf.Max((rules.StoresReloadIntervalSec * scale) / throughput, 0.05f);
            _storesTimer += dt;
            while (_storesTimer >= storeInterval)
            {
                _storesTimer -= storeInterval;
                if (!TransferOneNonVlsStoreBatch(null))
                {
                    _storesTimer = 0f;
                    break;
                }
            }
        }

        // 3. Shipyard permanent & temporary HullState repair
        var hullState = Ship.Damage?.State;
        if (site.Kind == TerrainGenerator.SiteKind.Shipyard && hullState != null && hullState.NeedsShipyardRepair)
        {
            if (reg.TryClaimRepairSlot(site, Ship))
            {
                _activeShipyardSlot = site;
                IsRepairingAtShipyard = true;
                float hpPerSec = (rules.ShipyardRepairHpPerSec / scale) * throughput;
                float repaired = hullState.StepShipyardRepair(dt, hpPerSec);
                ShipyardHpRepaired += repaired;
                Ship.DamageSettle = hullState.Settle(Ship.Draft);
                Ship.DamageTrimDeg = hullState.TrimDeg;
                Ship.SpeedFactor = hullState.SpeedFactor;
            }
            else
            {
                IsRepairingAtShipyard = false;
            }
        }
        else
        {
            IsRepairingAtShipyard = false;
            ReleaseActiveShipyardSlot();
        }
    }

    private void ReleaseActiveShipyardSlot()
    {
        if (_activeShipyardSlot == null) return;
        TheaterSiteRegistry.Current?.ReleaseRepairSlot(Ship);
        _activeShipyardSlot = null;
    }

    private bool HasVlsReloadDemand(TheaterSite site)
    {
        if (site == null || !site.IsOperational) return false;
        foreach (Node ch in Ship.GetChildren())
        {
            if (ch is Sm6VlsLauncher sm6 && sm6.ExpendedCount > 0 && site.VlsStocks.Sm6 > 0)
                return true;
            if (ch is NsmLauncher nsm && nsm.ExpendedCount > 0)
            {
                int avail = nsm.IsTomahawk ? site.VlsStocks.Tomahawk : site.VlsStocks.Nsm;
                if (avail > 0) return true;
            }
            if (ch is TorpedoLauncher torp && torp.MissingRounds > 0 && site.VlsStocks.Torpedo > 0)
                return true;
        }
        return false;
    }

    private bool ReloadOneVlsCellFromSite(TheaterSite site)
    {
        foreach (Node ch in Ship.GetChildren())
        {
            if (ch is Sm6VlsLauncher sm6 && sm6.ExpendedCount > 0 && site.VlsStocks.Sm6 > 0)
            {
                if (sm6.ReloadOneCell())
                {
                    site.VlsStocks.Sm6--;
                    VlsCellsReloaded++;
                    VlsCellReloaded?.Invoke(site, "SM-6");
                    return true;
                }
            }
            if (ch is NsmLauncher nsm && nsm.ExpendedCount > 0)
            {
                if (nsm.IsTomahawk && site.VlsStocks.Tomahawk > 0 && nsm.ReloadOneCell())
                {
                    site.VlsStocks.Tomahawk--;
                    VlsCellsReloaded++;
                    VlsCellReloaded?.Invoke(site, "Tomahawk");
                    return true;
                }
                if (!nsm.IsTomahawk && site.VlsStocks.Nsm > 0 && nsm.ReloadOneCell())
                {
                    site.VlsStocks.Nsm--;
                    VlsCellsReloaded++;
                    VlsCellReloaded?.Invoke(site, "NSM");
                    return true;
                }
            }
            if (ch is TorpedoLauncher torp && torp.MissingRounds > 0 && site.VlsStocks.Torpedo > 0)
            {
                if (torp.ReloadOneTorpedo())
                {
                    site.VlsStocks.Torpedo--;
                    VlsCellsReloaded++;
                    VlsCellReloaded?.Invoke(site, "Mk 48");
                    return true;
                }
            }
        }
        return false;
    }
}
