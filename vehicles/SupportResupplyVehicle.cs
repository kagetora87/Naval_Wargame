using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Sensors.Radar;
using NavalWargame.Vehicles.Eabo;
using NavalWargame.World;
using NavalWargame.World.Theater;

namespace NavalWargame.Vehicles;

public enum SupportTruckVariant
{
    FuelTanker,
    MunitionsTruck,
}

public enum SupportConvoyState
{
    Idle,
    EnRouteToPickup,
    Loading,
    EnRouteToDelivery,
    Unloading,
}

/// <summary>
/// 6x6 tactical resupply vehicle driving <c>fuel_tanker_6x6.gltf</c> and <c>munitions_truck_6x6.gltf</c>
/// along <see cref="RoadNavigator"/> island routes between depots, piers, airfields, helipads, and EABO fire sites.
/// </summary>
public partial class SupportResupplyVehicle : GroundVehicleBase
{
    public static new readonly List<SupportResupplyVehicle> All = new();

    public const string FuelTankerModelPath = "res://assets/vehicles/support/fuel_tanker_6x6.gltf";
    public const string MunitionsTruckModelPath = "res://assets/vehicles/support/munitions_truck_6x6.gltf";
    public const float SupportWheelRadius = 0.40f;

    public SupportTruckVariant Variant = SupportTruckVariant.FuelTanker;
    public string ModelPathOverride = "";

    public float FuelCapacityTons = 12f;
    public float FuelCargoTons = 12f;
    public int MunitionsCapacity = 8;
    public int MunitionsCargo = 8;
    public float TransferDurationSec = 3.0f;

    public SupportConvoyState ConvoyState { get; private set; } = SupportConvoyState.Idle;
    public TheaterSite SourceDepot { get; private set; }
    public TheaterSite TargetSite { get; private set; }
    public bool LoopRoundTrip { get; private set; }
    public RoadNavigator Navigator { get; private set; }

    public int DeliveriesCompleted { get; private set; }
    public float TotalFuelDeliveredTons { get; private set; }
    public int TotalMunitionsDelivered { get; private set; }

    public event Action<SupportResupplyVehicle, TheaterSite, float, int> ResupplyDelivered;

    public string VariantLabel => Variant == SupportTruckVariant.FuelTanker ? "Fuel Tanker 6x6" : "Munitions Truck 6x6";

    public string MissionStatus => Destroyed ? "DESTROYED"
        : Embarked ? "EMBARKED"
        : ConvoyState switch
        {
            SupportConvoyState.EnRouteToPickup => $"EN ROUTE PICKUP: {SourceDepot?.Name ?? "Depot"}",
            SupportConvoyState.Loading => Variant == SupportTruckVariant.FuelTanker
                ? $"LOADING JP-8 ({_transferTimer:0.0}s)"
                : $"LOADING ORDNANCE ({_transferTimer:0.0}s)",
            SupportConvoyState.EnRouteToDelivery => $"RESUPPLYING {TargetSite?.Name ?? "Site"} ({Speed * 3.6f:0} km/h)",
            SupportConvoyState.Unloading => Variant == SupportTruckVariant.FuelTanker
                ? $"PUMPING FUEL ({_transferTimer:0.0}s)"
                : $"CRANE UNLOAD ({_transferTimer:0.0}s)",
            _ => DriveRoute.Count > RouteIndex
                ? $"{(OnRoadNow ? "ROAD" : "OFF-ROAD")} ({Speed * 3.6f:0} km/h)"
                : Variant == SupportTruckVariant.FuelTanker
                    ? $"STANDBY · {FuelCargoTons:0.0}/{FuelCapacityTons:0.0} t FUEL"
                    : $"STANDBY · {MunitionsCargo}/{MunitionsCapacity} ROUNDS",
        };

    protected override float EffectiveWheelRadius => SupportWheelRadius;
    protected override bool CanDriveNow => !Destroyed && !Embarked
        && ConvoyState != SupportConvoyState.Loading
        && ConvoyState != SupportConvoyState.Unloading;

    private Node3D _craneTrain;
    private Vector3 _craneRestRot;
    private RadarEcho _echo;
    private RadarEchoSettings _echoSettings;
    private float _transferTimer;
    private float _craneAnimPhase;
    private Roads _activeRoads;
    private bool _loopActive;

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        base._ExitTree();
    }

    public override void _Ready()
    {
        // Support 6x6 meshes are authored with cab at +Z; rotate 180 deg so cab faces -Z forward.
        WheelSpinSign = 1f;

        string modelPath = !string.IsNullOrEmpty(ModelPathOverride)
            ? ModelPathOverride
            : (Variant == SupportTruckVariant.FuelTanker ? FuelTankerModelPath : MunitionsTruckModelPath);

        if (ResourceLoader.Exists(modelPath) && GD.Load<PackedScene>(modelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            model.Name = Variant == SupportTruckVariant.FuelTanker ? "FuelTankerModel" : "MunitionsTruckModel";
            model.RotationDegrees = new Vector3(0f, 180f, 0f);
            AddChild(model);
            BindChassisNodes(model);

            _craneTrain = model.FindChild("Crane_Train", true, false) as Node3D;
            if (_craneTrain != null)
                _craneRestRot = _craneTrain.Rotation;
        }

        RadarEcho.Hook(GetTree());
        _echoSettings = new RadarEchoSettings
        {
            DisplayName = $"{VariantLabel} · Echo",
            ContactName = VariantLabel,
            CrossSection = 12.0f,
            BowOnFactor = 0.7f,
            Height = 3.2f,
            TypicalSpeed = MaxRoadSpeedMs,
            GrowTime = 0f,
        };
        _echo = RadarEcho.Attach(this, _echoSettings, null, Side);

        Navigator = RoadNavigator.For(this);
        AlignToTerrain();
        ApplyHeadlights();
    }

    public bool OrderDriveToSite(TheaterSite site, Roads roads = null)
    {
        if (Destroyed || Embarked || site == null) return false;
        _activeRoads = roads ?? TerrainWorld.Current?.Roads;
        Navigator ??= RoadNavigator.For(this);
        if (Navigator == null) return false;
        TargetSite = site;
        ConvoyState = SupportConvoyState.EnRouteToDelivery;
        if (Navigator.RouteToSite(site, roads: _activeRoads))
            return true;
        ConvoyState = SupportConvoyState.Idle;
        return false;
    }

    /// <summary>
    /// Dispatches a full support convoy cycle from <paramref name="sourceDepot"/> to <paramref name="destSite"/>
    /// (loading cargo if needed, driving road routes, and unloading fuel/munitions into site reserves and vehicles).
    /// </summary>
    public bool OrderResupplyRun(TheaterSite sourceDepot, TheaterSite destSite, bool loopRoundTrip = false, Roads roads = null)
    {
        if (Destroyed || Embarked || destSite == null) return false;
        SourceDepot = sourceDepot;
        TargetSite = destSite;
        LoopRoundTrip = loopRoundTrip;
        _loopActive = loopRoundTrip;
        _activeRoads = roads ?? TerrainWorld.Current?.Roads;
        Navigator ??= RoadNavigator.For(this);
        if (Navigator == null) return false;

        bool needsPickup = Variant == SupportTruckVariant.FuelTanker
            ? FuelCargoTons < FuelCapacityTons * 0.25f
            : MunitionsCargo < Math.Max(1, MunitionsCapacity / 4);

        if (needsPickup && sourceDepot != null)
        {
            if (sourceDepot.DistanceToSite(GlobalPosition) <= 180f)
            {
                BeginLoading();
                return true;
            }
            if (Navigator.RouteToSite(sourceDepot, roads: _activeRoads))
            {
                ConvoyState = SupportConvoyState.EnRouteToPickup;
                LastAlert = $"{VariantLabel} heading to {sourceDepot.Name} for load.";
                return true;
            }
        }

        if (destSite.DistanceToSite(GlobalPosition) <= 180f)
        {
            BeginUnloading();
            return true;
        }

        if (Navigator.RouteToSite(destSite, roads: _activeRoads))
        {
            ConvoyState = SupportConvoyState.EnRouteToDelivery;
            LastAlert = $"{VariantLabel} en route to resupply {destSite.Name}.";
            return true;
        }

        ConvoyState = SupportConvoyState.Idle;
        return false;
    }

    /// <summary>Routes resupply convoy to a procedural site owning <paramref name="pad"/>.</summary>
    public bool OrderResupplyToHelipad(
        SiteAssetHooks.HelipadHook pad,
        TheaterSite sourceDepot = null,
        bool loopRoundTrip = false,
        Roads roads = null)
    {
        if (pad == null || pad.Site == null) return false;
        return OrderResupplyRun(sourceDepot, pad.Site, loopRoundTrip, roads);
    }

    public void CancelConvoyMission()
    {
        _loopActive = false;
        ConvoyState = SupportConvoyState.Idle;
        DriveRoute.Clear();
        RouteIndex = 0;
        Speed = 0f;
    }

    public void MarkDestroyed()
    {
        if (Destroyed) return;
        Destroyed = true;
        _loopActive = false;
        DriveRoute.Clear();
        RouteIndex = 0;
        Speed = 0f;
        LastAlert = $"{VariantLabel} DESTROYED.";
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        if (_echo != null && IsInstanceValid(_echo))
            _echo.Side = Side;

        StepConvoyMission(dt);
        StepCraneAnimation(dt);
        StepGroundDriving(dt);
    }

    private void StepConvoyMission(float dt)
    {
        if (Destroyed || Embarked) return;

        switch (ConvoyState)
        {
            case SupportConvoyState.EnRouteToPickup:
                if (SourceDepot == null) { ConvoyState = SupportConvoyState.Idle; break; }
                bool pickupArrived = (Navigator != null && !Navigator.IsNavigating && Speed <= 0.35f)
                    || SourceDepot.DistanceToSite(GlobalPosition) <= EaboRules.Load().SiteArrivalRadiusM;
                if (pickupArrived)
                    BeginLoading();
                break;

            case SupportConvoyState.Loading:
                _transferTimer -= dt;
                if (_transferTimer <= 0f)
                {
                    RefillFromDepot(SourceDepot);
                    if (TargetSite != null)
                    {
                        if (TargetSite.DistanceToSite(GlobalPosition) <= 180f)
                            BeginUnloading();
                        else if (Navigator != null && Navigator.RouteToSite(TargetSite, roads: _activeRoads))
                        {
                            ConvoyState = SupportConvoyState.EnRouteToDelivery;
                            LastAlert = $"{VariantLabel} loaded; rolling to {TargetSite.Name}.";
                        }
                        else
                        {
                            ConvoyState = SupportConvoyState.Idle;
                        }
                    }
                    else
                    {
                        ConvoyState = SupportConvoyState.Idle;
                    }
                }
                break;

            case SupportConvoyState.EnRouteToDelivery:
                if (TargetSite == null) { ConvoyState = SupportConvoyState.Idle; break; }
                bool deliveryArrived = (Navigator != null && !Navigator.IsNavigating && Speed <= 0.35f)
                    || TargetSite.DistanceToSite(GlobalPosition) <= EaboRules.Load().SiteArrivalRadiusM;
                if (deliveryArrived)
                    BeginUnloading();
                break;

            case SupportConvoyState.Unloading:
                _transferTimer -= dt;
                if (_transferTimer <= 0f)
                {
                    DeliverToSite(TargetSite);
                    if (_loopActive && SourceDepot != null && TargetSite != null)
                    {
                        if (Navigator != null && Navigator.RouteToSite(SourceDepot, roads: _activeRoads))
                        {
                            ConvoyState = SupportConvoyState.EnRouteToPickup;
                            LastAlert = $"{VariantLabel} returning to {SourceDepot.Name} for reload.";
                        }
                        else
                        {
                            ConvoyState = SupportConvoyState.Idle;
                        }
                    }
                    else
                    {
                        ConvoyState = SupportConvoyState.Idle;
                    }
                }
                break;
        }
    }

    private void BeginLoading()
    {
        ConvoyState = SupportConvoyState.Loading;
        _transferTimer = Mathf.Max(0.2f, TransferDurationSec);
        DriveRoute.Clear();
        RouteIndex = 0;
        Speed = 0f;
    }

    private void BeginUnloading()
    {
        ConvoyState = SupportConvoyState.Unloading;
        _transferTimer = Mathf.Max(0.2f, TransferDurationSec);
        DriveRoute.Clear();
        RouteIndex = 0;
        Speed = 0f;
    }

    private void RefillFromDepot(TheaterSite depot)
    {
        if (Variant == SupportTruckVariant.FuelTanker)
        {
            float needed = Mathf.Max(0f, FuelCapacityTons - FuelCargoTons);
            if (depot != null && depot.FuelTons > 0f)
            {
                float draw = Mathf.Min(needed, depot.FuelTons);
                depot.FuelTons -= draw;
                FuelCargoTons += draw;
            }
            else if (depot == null || depot.IsOperational)
            {
                FuelCargoTons = FuelCapacityTons;
            }
        }
        else
        {
            int needed = Math.Max(0, MunitionsCapacity - MunitionsCargo);
            if (depot != null && depot.VlsStocks.Nsm > 0)
            {
                int draw = Math.Min(needed, depot.VlsStocks.Nsm);
                depot.VlsStocks.Nsm -= draw;
                MunitionsCargo += draw;
            }
            else if (depot == null || depot.IsOperational)
            {
                MunitionsCargo = MunitionsCapacity;
            }
        }
    }

    private void DeliverToSite(TheaterSite site)
    {
        if (site == null) return;

        float fuelSent = 0f;
        int munSent = 0;

        if (Variant == SupportTruckVariant.FuelTanker)
        {
            if (FuelCargoTons <= 0.01f)
                FuelCargoTons = FuelCapacityTons;
            float headroom = site.MaxFuelTons > 0f
                ? Mathf.Max(0f, site.MaxFuelTons - site.FuelTons)
                : FuelCargoTons;
            fuelSent = headroom > 0.01f ? Mathf.Min(FuelCargoTons, headroom) : FuelCargoTons;
            site.FuelTons += fuelSent;
            if (site.MaxFuelTons > 0f)
                site.FuelTons = Mathf.Min(site.FuelTons, site.MaxFuelTons);
            else
                site.MaxFuelTons = site.FuelTons;
            FuelCargoTons = Mathf.Max(0f, FuelCargoTons - fuelSent);
            TotalFuelDeliveredTons += fuelSent;

            if (AirbaseController.For(site) is { } ab && ab.HostSite == null)
                ab.AviationFuelTons += fuelSent;

            LastAlert = $"Delivered {fuelSent:0.0}t fuel to {site.Name}.";
        }
        else
        {
            if (MunitionsCargo <= 0)
                MunitionsCargo = MunitionsCapacity;

            // Reload nearby friendly launchers first, then stockpile surplus NSM rounds at the site.
            foreach (var nmesis in NmesisVehicle.All)
            {
                if (MunitionsCargo <= 0) break;
                if (!IsInstanceValid(nmesis) || nmesis.Destroyed || nmesis.Side != Side) continue;
                if (nmesis.GlobalPosition.DistanceTo(site.WorldPos) > 350f) continue;
                while (MunitionsCargo > 0 && nmesis.ReloadOneCanister())
                {
                    MunitionsCargo--;
                    munSent++;
                }
            }

            foreach (var shahed in ShahedLauncherVehicle.All)
            {
                if (MunitionsCargo <= 0) break;
                if (!IsInstanceValid(shahed) || shahed.Destroyed || shahed.Side != Side) continue;
                if (shahed.GlobalPosition.DistanceTo(site.WorldPos) > 350f) continue;
                while (MunitionsCargo > 0 && shahed.ReloadOneDrone())
                {
                    MunitionsCargo--;
                    munSent++;
                }
            }

            if (MunitionsCargo > 0)
            {
                int stock = MunitionsCargo;
                site.VlsStocks.Nsm += stock;
                munSent += stock;
                MunitionsCargo = 0;
                if (AirbaseController.For(site) is { } ab && ab.HostSite == null)
                    ab.AviationOrdnance += stock;
            }

            TotalMunitionsDelivered += munSent;
            LastAlert = $"Delivered {munSent} munitions units to {site.Name}.";
        }

        DeliveriesCompleted++;
        ResupplyDelivered?.Invoke(this, site, fuelSent, munSent);
    }

    private void StepCraneAnimation(float dt)
    {
        if (_craneTrain == null || !IsInstanceValid(_craneTrain)) return;
        bool working = Variant == SupportTruckVariant.MunitionsTruck
            && (ConvoyState == SupportConvoyState.Loading || ConvoyState == SupportConvoyState.Unloading);
        if (working)
        {
            _craneAnimPhase += dt * 1.4f;
            float yaw = Mathf.DegToRad(35f * Mathf.Sin(_craneAnimPhase));
            _craneTrain.Rotation = new Vector3(_craneRestRot.X, _craneRestRot.Y + yaw, _craneRestRot.Z);
        }
        else
        {
            _craneTrain.Rotation = _craneTrain.Rotation.Lerp(_craneRestRot, Mathf.Clamp(dt * 4f, 0f, 1f));
        }
    }
}
