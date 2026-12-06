using System;
using Godot;
using NavalWargame.Ships.Logistics;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Vehicles.Eabo;

public enum EaboScootState
{
    Idle,
    Packing,
    MovingToReload,
    Reloading,
    RelocatingToPad,
}

/// <summary>
/// EABO Shoot-and-Scoot survival loop for <see cref="NmesisVehicle"/> and <see cref="ShahedLauncherVehicle"/>:
///   - Spikes <see cref="CounterBatteryExposure01"/> to 1.0 on firing (plume/acoustic/ESM cueing)
///   - When auto-scoot is active, automatically stows and packs up (<see cref="EaboRules.PackTimeSec"/>),
///     routes via <see cref="RoadNavigator"/> to either an alternate missile pad (if canisters remain)
///     or the island's Depot/Pier to reload from <see cref="TheaterSite.VlsStocks"/>,
///     then moves to an alternate missile pad
///   - Clears exposure to 0.0 once more than <see cref="EaboRules.ScootSafeDistanceM"/> from the launch point.
/// </summary>
public partial class EaboShootAndScoot : Node
{
    public NmesisVehicle Nmesis { get; set; }
    public ShahedLauncherVehicle ShahedLauncher { get; set; }
    public RoadNavigator Navigator { get; private set; }

    private GroundVehicleBase PlatformVehicle => (GroundVehicleBase)Nmesis ?? ShahedLauncher;
    private int ReadyRounds => Nmesis?.ReadyCount ?? ShahedLauncher?.ReadyCount ?? 0;
    private int ExpendedRounds => Nmesis?.ExpendedCount ?? ShahedLauncher?.ExpendedCount ?? 0;
    private bool IsPlatformElevated => (Nmesis != null && Nmesis.Elev01 > 0.05f) || (ShahedLauncher != null && ShahedLauncher.Elev01 > 0.05f);
    private void OrderStowPlatform() { Nmesis?.OrderStowLauncher(); ShahedLauncher?.OrderStowLauncher(); }
    private bool CanReloadAtSite(TheaterSite site) =>
        site != null && site.IsOperational && (Nmesis == null || site.VlsStocks.Nsm > 0);
    private bool ReloadOneUnit(TheaterSite site)
    {
        if (Nmesis != null)
        {
            if (site.VlsStocks.Nsm <= 0 || !Nmesis.ReloadOneCanister()) return false;
            site.VlsStocks.Nsm--;
            return true;
        }
        return ShahedLauncher != null && ShahedLauncher.ReloadOneDrone();
    }

    /// <summary>Optional per-unit override for <see cref="EaboRules.AutoScootAfterSalvo"/>.</summary>
    public bool? AutoScootOverride { get; set; }
    public bool EffectiveAutoScoot => AutoScootOverride ?? EaboRules.Load().AutoScootAfterSalvo;

    public float CounterBatteryExposure01 { get; private set; }
    public Vector3 LastLaunchPos { get; private set; }
    public bool HasActiveExposure { get; private set; }
    public EaboScootState State { get; private set; } = EaboScootState.Idle;
    public TheaterSite CurrentTargetSite { get; private set; }
    public TheaterSite LastReloadSite { get; private set; }
    public int CanistersReloaded { get; private set; }
    public int ScootsCompleted { get; private set; }

    public event Action<EaboShootAndScoot> ExposureSpiked;
    public event Action<EaboShootAndScoot> ExposureCleared;
    public event Action<TheaterSite> CanisterReloaded;
    public event Action<TheaterSite> RelocationArrived;

    private float _packTimer;
    private float _reloadTimer;
    private bool _hooked;

    public static EaboShootAndScoot Find(GroundVehicleBase gv)
    {
        if (gv == null || !IsInstanceValid(gv)) return null;
        int n = gv.GetChildCount();
        for (int i = 0; i < n; i++)
            if (gv.GetChild(i) is EaboShootAndScoot s) return s;
        return null;
    }

    public static EaboShootAndScoot For(NmesisVehicle nm)
    {
        if (nm == null || !IsInstanceValid(nm)) return null;
        if (Find(nm) is { } existing) return existing;
        var ctrl = new EaboShootAndScoot { Name = "EaboShootAndScoot", Nmesis = nm };
        nm.AddChild(ctrl);
        return ctrl;
    }

    public static EaboShootAndScoot For(ShahedLauncherVehicle slv)
    {
        if (slv == null || !IsInstanceValid(slv)) return null;
        if (Find(slv) is { } existing) return existing;
        var ctrl = new EaboShootAndScoot { Name = "EaboShootAndScoot", ShahedLauncher = slv };
        slv.AddChild(ctrl);
        return ctrl;
    }

    public override void _Ready()
    {
        Nmesis ??= GetParent() as NmesisVehicle;
        ShahedLauncher ??= GetParent() as ShahedLauncherVehicle;
        var pv = PlatformVehicle;
        if (pv != null)
        {
            Navigator = RoadNavigator.For(pv);
            if (!_hooked)
            {
                if (Nmesis != null) Nmesis.SalvoCompleted += OnNmesisSalvoCompleted;
                if (ShahedLauncher != null) ShahedLauncher.SalvoCompleted += OnShahedWaveCompleted;
                _hooked = true;
            }
        }
    }

    public override void _ExitTree()
    {
        if (_hooked)
        {
            if (Nmesis != null && IsInstanceValid(Nmesis))
                Nmesis.SalvoCompleted -= OnNmesisSalvoCompleted;
            if (ShahedLauncher != null && IsInstanceValid(ShahedLauncher))
                ShahedLauncher.SalvoCompleted -= OnShahedWaveCompleted;
        }
        _hooked = false;
    }

    /// <summary>Pure-C# helper: returns 0 once horizontal distance from <paramref name="launchPos"/> exceeds <see cref="EaboRules.ScootSafeDistanceM"/>.</summary>
    public static float EvaluateExposure(Vector3 currentPos, Vector3 launchPos, float currentExposure01, EaboRules rules = null)
    {
        if (currentExposure01 <= 0f) return 0f;
        rules ??= EaboRules.Load();
        float dist = new Vector2(currentPos.X - launchPos.X, currentPos.Z - launchPos.Z).Length();
        return dist > rules.ScootSafeDistanceM ? 0f : Mathf.Clamp(currentExposure01, 0f, 1f);
    }

    private void OnNmesisSalvoCompleted(NmesisVehicle _) => NotifySalvoFired();
    private void OnShahedWaveCompleted(ShahedLauncherVehicle _) => NotifySalvoFired();

    /// <summary>Records a salvo launch: spikes exposure to 1.0 and begins pack-up if auto-scoot is enabled.</summary>
    public void NotifySalvoFired(Vector3? launchPosOverride = null)
    {
        var rules = EaboRules.Load();
        var logScale = Mathf.Max(LogisticsRules.Load().LogisticsTimeScale, 0.001f);
        var pv = PlatformVehicle;
        LastLaunchPos = launchPosOverride ?? (pv != null ? pv.GlobalPosition : Vector3.Zero);
        CounterBatteryExposure01 = 1.0f;
        HasActiveExposure = true;
        ExposureSpiked?.Invoke(this);

        if (EffectiveAutoScoot && pv != null && IsInstanceValid(pv) && !pv.Destroyed)
        {
            OrderStowPlatform();
            _packTimer = rules.PackTimeSec * logScale;
            State = EaboScootState.Packing;
            CurrentTargetSite = null;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var pv = PlatformVehicle;
        if (dt <= 0f || pv == null || !IsInstanceValid(pv) || pv.Destroyed || pv.Embarked)
            return;

        var rules = EaboRules.Load();

        // 1. Update counter-battery exposure
        if (HasActiveExposure)
        {
            float afterMove = EvaluateExposure(pv.GlobalPosition, LastLaunchPos, CounterBatteryExposure01, rules);
            if (afterMove <= 0f)
            {
                CounterBatteryExposure01 = 0f;
                HasActiveExposure = false;
                ExposureCleared?.Invoke(this);
            }
            else if (rules.ExposureDecayPerSec > 0f)
            {
                CounterBatteryExposure01 = Mathf.Max(0f, afterMove - rules.ExposureDecayPerSec * dt);
                if (CounterBatteryExposure01 <= 0f)
                {
                    HasActiveExposure = false;
                    ExposureCleared?.Invoke(this);
                }
            }
        }

        // 2. Shoot-and-scoot state machine
        switch (State)
        {
            case EaboScootState.Packing:
                StepPacking(dt, rules);
                break;
            case EaboScootState.MovingToReload:
                StepMovingToReload(rules);
                break;
            case EaboScootState.Reloading:
                StepReloading(dt, rules);
                break;
            case EaboScootState.RelocatingToPad:
                StepRelocatingToPad(rules);
                break;
        }
    }

    private void StepPacking(float dt, EaboRules rules)
    {
        if (_packTimer > 0f) _packTimer = Mathf.Max(0f, _packTimer - dt);
        if (_packTimer > 0f || IsPlatformElevated) return;

        int landmass = CurrentLandmass();
        if (ReadyRounds > 0)
        {
            var altPad = PickAlternateMissileSite(landmass, rules);
            if (altPad != null && RouteTo(altPad))
            {
                State = EaboScootState.RelocatingToPad;
                return;
            }
        }
        else
        {
            var reloadSite = PickReloadSite(landmass);
            if (reloadSite != null && RouteTo(reloadSite))
            {
                State = EaboScootState.MovingToReload;
                return;
            }
        }

        // Fallback: if no reload site available, still scoot to an alternate pad if one exists
        var fallbackPad = PickAlternateMissileSite(landmass, rules);
        if (fallbackPad != null && RouteTo(fallbackPad))
            State = EaboScootState.RelocatingToPad;
        else
            State = EaboScootState.Idle;
    }

    private void StepMovingToReload(EaboRules rules)
    {
        var pv = PlatformVehicle;
        if (CurrentTargetSite == null || pv == null) { State = EaboScootState.Idle; return; }
        bool arrived = Navigator.HasArrivedAt(CurrentTargetSite, rules.SiteArrivalRadiusM)
            || (!Navigator.IsNavigating && CurrentTargetSite.DistanceToSite(pv.GlobalPosition) <= rules.SiteArrivalRadiusM * 2.5f);
        if (!arrived) return;

        pv.DriveRoute.Clear();
        _reloadTimer = 0f;
        LastReloadSite = CurrentTargetSite;
        State = EaboScootState.Reloading;
    }

    private void StepReloading(float dt, EaboRules rules)
    {
        var site = CurrentTargetSite;
        if (!CanReloadAtSite(site) || ExpendedRounds <= 0)
        {
            FinishReloadAndRelocate(rules);
            return;
        }

        float throughput = TheaterSiteRegistry.ThroughputFor(site);
        if (throughput <= 0f)
        {
            FinishReloadAndRelocate(rules);
            return;
        }

        float scale = Mathf.Max(LogisticsRules.Load().LogisticsTimeScale, 0.001f);
        float interval = Mathf.Max((rules.CanisterReloadSec * scale) / throughput, 0.05f);
        _reloadTimer += dt;
        while (_reloadTimer >= interval && ExpendedRounds > 0 && CanReloadAtSite(site))
        {
            _reloadTimer -= interval;
            if (ReloadOneUnit(site))
            {
                CanistersReloaded++;
                CanisterReloaded?.Invoke(site);
            }
            else break;
        }

        if (ExpendedRounds <= 0 || !CanReloadAtSite(site))
            FinishReloadAndRelocate(rules);
    }

    private void FinishReloadAndRelocate(EaboRules rules)
    {
        _reloadTimer = 0f;
        int landmass = CurrentLandmass();
        if (ReadyRounds > 0)
        {
            var altPad = PickAlternateMissileSite(landmass, rules);
            if (altPad != null && RouteTo(altPad))
            {
                State = EaboScootState.RelocatingToPad;
                return;
            }
        }
        State = EaboScootState.Idle;
    }

    private void StepRelocatingToPad(EaboRules rules)
    {
        var pv = PlatformVehicle;
        if (CurrentTargetSite == null || pv == null) { State = EaboScootState.Idle; return; }
        bool arrived = Navigator.HasArrivedAt(CurrentTargetSite, rules.SiteArrivalRadiusM)
            || (!Navigator.IsNavigating && CurrentTargetSite.DistanceToSite(pv.GlobalPosition) <= rules.SiteArrivalRadiusM * 2.5f);
        if (!arrived) return;

        pv.DriveRoute.Clear();
        ScootsCompleted++;
        var arrivedSite = CurrentTargetSite;
        State = EaboScootState.Idle;
        RelocationArrived?.Invoke(arrivedSite);
    }

    private bool RouteTo(TheaterSite site)
    {
        var pv = PlatformVehicle;
        Navigator ??= RoadNavigator.For(pv);
        if (Navigator == null || site == null) return false;
        if (!Navigator.RouteToSite(site)) return false;
        CurrentTargetSite = site;
        return true;
    }

    private int CurrentLandmass()
    {
        var reg = TheaterSiteRegistry.Current;
        var pv = PlatformVehicle;
        if (reg == null || reg.Sites.Count == 0 || pv == null) return -1;
        TheaterSite nearest = null;
        float best = float.MaxValue;
        foreach (var s in reg.Sites)
        {
            float d = s.DistanceToSite(pv.GlobalPosition);
            if (d < best) { best = d; nearest = s; }
        }
        return nearest?.Landmass ?? -1;
    }

    private TheaterSite PickReloadSite(int landmass)
    {
        var reg = TheaterSiteRegistry.Current;
        var pv = PlatformVehicle;
        if (reg == null || landmass < 0 || pv == null) return null;

        TheaterSite bestDepot = null;
        float bestDepotDist = float.MaxValue;
        TheaterSite bestPier = null;
        float bestPierDist = float.MaxValue;

        foreach (var s in reg.Sites)
        {
            if (s.Landmass != landmass || !s.IsOperational) continue;
            if (Nmesis != null && s.VlsStocks.Nsm <= 0) continue;
            if (s.Side >= 0 && s.Side != pv.Side) continue;
            float d = s.DistanceToSite(pv.GlobalPosition);
            if (s.Kind == TerrainGenerator.SiteKind.Depot && d < bestDepotDist)
            {
                bestDepotDist = d;
                bestDepot = s;
            }
            else if ((s.Kind is TerrainGenerator.SiteKind.Pier or TerrainGenerator.SiteKind.Shipyard) && d < bestPierDist)
            {
                bestPierDist = d;
                bestPier = s;
            }
        }
        return bestDepot ?? bestPier;
    }

    private TheaterSite PickAlternateMissileSite(int landmass, EaboRules rules)
    {
        var reg = TheaterSiteRegistry.Current;
        var pv = PlatformVehicle;
        if (reg == null || landmass < 0 || pv == null) return null;

        TheaterSite bestSafe = null;
        float bestSafeDist = -1f;
        TheaterSite fallback = null;
        float fallbackDist = -1f;

        foreach (var s in reg.Sites)
        {
            if (s.Landmass != landmass || s.Kind != TerrainGenerator.SiteKind.Missile || !s.IsOperational) continue;
            if (s.Side >= 0 && s.Side != pv.Side) continue;
            float fromLaunch = new Vector2(s.Pos.X - LastLaunchPos.X, s.Pos.Y - LastLaunchPos.Z).Length();
            if (fromLaunch > rules.ScootSafeDistanceM)
            {
                if (fromLaunch > bestSafeDist) { bestSafeDist = fromLaunch; bestSafe = s; }
            }
            else if (fromLaunch > 200f && fromLaunch > fallbackDist)
            {
                fallbackDist = fromLaunch;
                fallback = s;
            }
        }
        return bestSafe ?? fallback;
    }
}
