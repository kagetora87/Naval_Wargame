using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.CameraRig;
using NavalWargame.Ships;
using NavalWargame.Water;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Fx;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Sm6;
using F = NavalWargame.Weapons.Fx.Fx;
using S = NavalWargame.Ui.Tactical.TacticalStyle;

namespace NavalWargame.Ui.Menu;

/// <summary>
/// Live, in-engine 45-second looping cinematic montage director for the Main Menu background.
/// Cycles through 6 close-up naval combat vignettes (7.5 s each) over the live 3D ocean with smooth
/// fade-to-black cuts underneath <see cref="MainMenuOverlay"/> (Layer 35 vs Layer 40), and tears
/// down every actor cleanly the instant the player leaves the Main Menu.
/// </summary>
public partial class MainMenuMontageDirector : Node
{
    public const int VignetteCount = 6;
    public const float VignetteDurationSec = 7.5f;
    public const float FadeDurationSec = 0.45f;

    /// <summary>Open-ocean staging origin clear of procedural island chains.</summary>
    private static readonly Vector3 ArenaOrigin = new(14000f, 0f, -14000f);

    public bool IsRunning { get; private set; }
    public int ActiveVignetteIndex { get; private set; } = -1;

    private Node3D _world;
    private Ocean _ocean;
    private WakeSystem _wakes;
    private RtsCamera _rig;

    private CanvasLayer _overlayLayer;
    private ColorRect _fadeRect;
    private Label _captionLbl;

    private Node3D _vignetteRoot;
    private float _vignetteTime;

    // Active vignette actors (all children of _vignetteRoot for guaranteed zero-leak teardown)
    private Ship _heroShip;
    private Ship _targetShip;
    private NsmLauncher _vlsLauncher;
    private Sm6VlsLauncher _samLauncher;
    private NavalGun _navalGun;
    private F35bAircraft _f35;
    private Missile _incomingMissile;
    private int _salvoCount;
    private bool _eventFiredA;
    private bool _eventFiredB;
    private Vector3 _interceptPoint;
    private float _f35BounceTimer;

    private static readonly string[] VignetteCaptions =
    {
        "LIVE FEED · 01/06 · VLS RIPPLE SALVO — USS ARLEIGH BURKE (DDG-51)",
        "LIVE FEED · 02/06 · 130 MM NAVAL GUNFIRE — PLAN NANCHANG (DDG-101)",
        "LIVE FEED · 03/06 · F-35B STO TAKEOFF — USS AMERICA (LHA-6)",
        "LIVE FEED · 04/06 · AIR DEFENSE INTERCEPT — SEA-SKIMMER ENGAGEMENT",
        "LIVE FEED · 05/06 · ANTI-SHIP MISSILE IMPACT — BATTLE DAMAGE",
        "LIVE FEED · 06/06 · F-35B VERTICAL RECOVERY — USS AMERICA (LHA-6)",
    };

    public void Initialize(Node3D world, Ocean ocean, WakeSystem wakes, RtsCamera rig)
    {
        _world = world;
        _ocean = ocean;
        _wakes = wakes;
        _rig = rig;
        EnsureOverlayUi();
    }

    private void EnsureOverlayUi()
    {
        if (_overlayLayer != null && IsInstanceValid(_overlayLayer)) return;
        // Layer 35 sits directly UNDER MainMenuOverlay (Layer 40) so menu title & buttons never fade
        _overlayLayer = new CanvasLayer { Name = "MainMenuMontageFadeLayer", Layer = 35 };
        AddChild(_overlayLayer);

        _fadeRect = new ColorRect
        {
            Name = "MontageFadeRect",
            Color = new Color(0.015f, 0.025f, 0.040f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _fadeRect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlayLayer.AddChild(_fadeRect);

        _captionLbl = S.MakeMonoLabel("", 10, new Color(S.TextMuted.R, S.TextMuted.G, S.TextMuted.B, 0.78f), medium: true);
        _captionLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
        _captionLbl.HorizontalAlignment = HorizontalAlignment.Right;
        _captionLbl.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _captionLbl.OffsetLeft = -520f;
        _captionLbl.OffsetRight = -22f;
        _captionLbl.OffsetTop = -34f;
        _captionLbl.OffsetBottom = -14f;
        _captionLbl.Visible = false;
        _overlayLayer.AddChild(_captionLbl);
    }

    public void Start()
    {
        if (_world == null || !IsInstanceValid(_world)) return;
        EnsureOverlayUi();
        if (IsRunning && _vignetteRoot != null && IsInstanceValid(_vignetteRoot)) return;
        IsRunning = true;
        if (_fadeRect != null) _fadeRect.Visible = true;
        if (_captionLbl != null) _captionLbl.Visible = true;
        StartVignette(0);
    }

    public void StopAndClear()
    {
        IsRunning = false;
        ActiveVignetteIndex = -1;
        _vignetteTime = 0f;
        ClearActiveVignette();
        if (_fadeRect != null && IsInstanceValid(_fadeRect))
        {
            _fadeRect.Color = new Color(0.015f, 0.025f, 0.040f, 0f);
            _fadeRect.Visible = false;
        }
        if (_captionLbl != null && IsInstanceValid(_captionLbl))
            _captionLbl.Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!IsRunning || _rig == null || _world == null || !IsInstanceValid(_world)) return;
        float dt = (float)delta;
        if (dt <= 0f || dt > 0.25f) dt = 0.016f;

        _vignetteTime += dt;
        if (_vignetteTime >= VignetteDurationSec)
        {
            int next = (ActiveVignetteIndex + 1) % VignetteCount;
            StartVignette(next);
            return;
        }

        // Smooth fade-in at start and fade-out at end of each 7.5 s cut
        float fadeAlpha = 0f;
        if (_vignetteTime < FadeDurationSec)
            fadeAlpha = 1f - Mathf.Clamp(_vignetteTime / FadeDurationSec, 0f, 1f);
        else if (_vignetteTime > VignetteDurationSec - FadeDurationSec)
            fadeAlpha = Mathf.Clamp((_vignetteTime - (VignetteDurationSec - FadeDurationSec)) / FadeDurationSec, 0f, 1f);
        if (_fadeRect != null && IsInstanceValid(_fadeRect))
            _fadeRect.Color = new Color(0.015f, 0.025f, 0.040f, fadeAlpha * 0.94f);

        StepActiveVignette(dt);
    }

    private void ClearActiveVignette()
    {
        _heroShip = null;
        _targetShip = null;
        _vlsLauncher = null;
        _samLauncher = null;
        _navalGun = null;
        _f35 = null;
        _incomingMissile = null;
        _salvoCount = 0;
        _eventFiredA = false;
        _eventFiredB = false;
        _f35BounceTimer = 0f;

        if (_vignetteRoot != null && IsInstanceValid(_vignetteRoot))
        {
            _vignetteRoot.QueueFree();
            _vignetteRoot = null;
        }
    }

    private void StartVignette(int index)
    {
        ClearActiveVignette();
        ActiveVignetteIndex = index;
        _vignetteTime = 0f;

        _vignetteRoot = new Node3D { Name = $"MenuMontageVignette_{index}" };
        _world.AddChild(_vignetteRoot);

        if (_captionLbl != null && IsInstanceValid(_captionLbl))
            _captionLbl.Text = VignetteCaptions[Mathf.Clamp(index, 0, VignetteCaptions.Length - 1)];

        try
        {
            switch (index)
            {
                case 0: SetupVlsRippleVignette(); break;
                case 1: SetupNavalGunfireVignette(); break;
                case 2: SetupF35StoTakeoffVignette(); break;
                case 3: SetupMissileInterceptVignette(); break;
                case 4: SetupMissileImpactVignette(); break;
                case 5: SetupF35VerticalLandingVignette(); break;
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"MainMenuMontageDirector vignette {index} setup warning: {ex.Message}");
        }
    }

    // ── Vignette 0: DDG-51 VLS Ripple Salvo ───────────────────────────────────────────────────────
    private void SetupVlsRippleVignette()
    {
        _heroShip = SpawnMontageShip("Montage_DDG51", "res://assets/ships/arleigh_burke/arleigh_burke.gltf",
            "res://ships/mobility/ddg51_mobility.tres", "res://ships/hulls/ddg51/ddg51_hull.tres",
            side: 0, ArenaOrigin, headingDeg: 28f, speedKn: 18f);

        var tlSettings = ResourceLoader.Exists("res://weapons/tomahawk_mst_settings.tres")
            ? GD.Load<NsmSettings>("res://weapons/tomahawk_mst_settings.tres")
            : NsmSettings.Default;
        _vlsLauncher = new NsmLauncher
        {
            Name = "MontageVls",
            World = _vignetteRoot,
            WeaponSettings = tlSettings,
            VlsCellPrefix = "VLS_Fwd_Cell_",
            VlsCellCount = 16,
        };
        _heroShip.AddChild(_vlsLauncher);
        UpdateVlsRippleVignette(0f);
    }

    private void UpdateVlsRippleVignette(float dt)
    {
        if (_heroShip == null || !IsInstanceValid(_heroShip)) return;
        if (!_eventFiredA && _vignetteTime >= 0.7f && _vlsLauncher != null && IsInstanceValid(_vlsLauncher))
        {
            _eventFiredA = true;
            Vector3 aimPoint = _heroShip.GlobalPosition + _heroShip.Forward * 18000f;
            _vlsLauncher.FireFixedSalvo(aimPoint, null, count: 4);
        }

        float t = _vignetteTime / VignetteDurationSec;
        Vector3 vlsFocus = _heroShip.GlobalPosition + _heroShip.Forward * 36f + Vector3.Up * 11f;
        float yaw = _heroShip.CurrentHeadingDeg + Mathf.Lerp(128f, 162f, t);
        float dist = Mathf.Lerp(92f, 138f, t);
        float pitch = Mathf.Lerp(-12f, -3f, t);
        SetFramedView(vlsFocus, yaw, dist, pitch, rightShiftFraction: 0.16f);
    }

    // ── Vignette 1: Type 055 Renhai 130 mm Naval Gunfire ──────────────────────────────────────────
    private void SetupNavalGunfireVignette()
    {
        _heroShip = SpawnMontageShip("Montage_Renhai", "res://assets/ships/renhai/renhai.gltf",
            "res://ships/mobility/renhai_mobility.tres", "res://ships/hulls/renhai/renhai_hull.tres",
            side: 1, ArenaOrigin, headingDeg: 35f, speedKn: 20f);

        _targetShip = SpawnMontageShip("Montage_GunTarget", "res://assets/ships/type054b/type054b.gltf",
            "res://ships/mobility/type054b_mobility.tres", "res://ships/hulls/type054b/type054b_hull.tres",
            side: 0, ArenaOrigin + new Vector3(4200f, 0f, -2600f), headingDeg: 215f, speedKn: 14f);

        var gunSettings = ResourceLoader.Exists("res://weapons/gun/gun_130mm_settings.tres")
            ? GD.Load<NavalGunSettings>("res://weapons/gun/gun_130mm_settings.tres")
            : NavalGunSettings.Load();
        _navalGun = new NavalGun
        {
            Name = "MontageHpj38",
            Ship = _heroShip,
            World = _vignetteRoot,
            Mount = "Gun",
            Settings = gunSettings,
        };
        _heroShip.AddChild(_navalGun);
        UpdateNavalGunfireVignette(0f);
    }

    private void UpdateNavalGunfireVignette(float dt)
    {
        if (_heroShip == null || !IsInstanceValid(_heroShip)) return;
        if (!_eventFiredA && _vignetteTime >= 0.6f && _navalGun != null && IsInstanceValid(_navalGun) && _targetShip != null && IsInstanceValid(_targetShip))
        {
            _eventFiredA = true;
            _navalGun.Engage(_targetShip, rounds: 4);
        }

        float t = _vignetteTime / VignetteDurationSec;
        Vector3 gunFocus = _heroShip.GlobalPosition + _heroShip.Forward * 52f + Vector3.Up * 11f;
        float yaw = _heroShip.CurrentHeadingDeg + Mathf.Lerp(118f, 152f, t);
        float dist = Mathf.Lerp(74f, 108f, t);
        float pitch = Mathf.Lerp(-10f, -6f, t);
        SetFramedView(gunFocus, yaw, dist, pitch, rightShiftFraction: 0.16f);
    }

    // ── Vignette 2: USS America (LHA-6) — F-35B STO Rolling Takeoff ───────────────────────────────
    private void SetupF35StoTakeoffVignette()
    {
        _heroShip = SpawnMontageShip("Montage_LHA6_STO", "res://assets/ships/lha/lha.gltf",
            "res://ships/mobility/lha_mobility.tres", "res://ships/hulls/lha/lha_hull.tres",
            side: 0, ArenaOrigin, headingDeg: 20f, speedKn: 18f);

        _f35 = new F35bAircraft
        {
            Name = "Montage_F35B_STO",
            Side = 0,
            DeckControlled = true,
            World = _vignetteRoot,
        };
        _vignetteRoot.AddChild(_f35);
        _f35.SetDeckStovlPose(_heroShip, new Vector3(-9.5f, 20.0f + LhaFlightDeckController.F35bWheelDeckOffsetY, 45f), 0f, stovlDoors01: 1f, nozzleDeg: 50f, thrust01: 0.9f, gearDown: true);
        UpdateF35StoTakeoffVignette(0f);
    }

    private void UpdateF35StoTakeoffVignette(float dt)
    {
        if (_heroShip == null || !IsInstanceValid(_heroShip) || _f35 == null || !IsInstanceValid(_f35)) return;
        var fs = _f35.FighterSettings ?? F35bSettings.Load();

        if (_vignetteTime < 4.1f)
        {
            // Accelerating STO roll down LHA-6 port tram line
            float rollT = Mathf.Clamp(_vignetteTime / 4.1f, 0f, 1f);
            float z = Mathf.Lerp(45f, -128.5f, rollT * rollT);
            float y = 20.0f + LhaFlightDeckController.F35bWheelDeckOffsetY;
            _f35.SetDeckStovlPose(_heroShip, new Vector3(-9.5f, y, z), 0f, stovlDoors01: 1f, nozzleDeg: fs.StoNozzleDeg, thrust01: 0.95f, gearDown: true);
        }
        else if (!_eventFiredA)
        {
            _eventFiredA = true;
            _f35.ReleaseFromStoLiftoff(_heroShip.CurrentHeadingDeg, fs.StoLiftoffSpeed + 12f, _heroShip.GlobalPosition + _heroShip.Forward * 2200f);
            _f35.AfterburnerOrdered = true;
        }

        float t = _vignetteTime / VignetteDurationSec;
        Vector3 focus = _f35.GlobalPosition + Vector3.Up * 2f;
        float yaw = _heroShip.CurrentHeadingDeg + Mathf.Lerp(135f, 175f, t);
        float dist = Mathf.Lerp(62f, 128f, t);
        float pitch = Mathf.Lerp(-8f, 3f, t);
        SetFramedView(focus, yaw, dist, pitch, rightShiftFraction: 0.14f);
    }

    // ── Vignette 3: Mid-Air Sea-Skimmer Missile Intercept ─────────────────────────────────────────
    private void SetupMissileInterceptVignette()
    {
        _heroShip = SpawnMontageShip("Montage_DDG51_AAW", "res://assets/ships/arleigh_burke/arleigh_burke.gltf",
            "res://ships/mobility/ddg51_mobility.tres", "res://ships/hulls/ddg51/ddg51_hull.tres",
            side: 0, ArenaOrigin, headingDeg: 10f, speedKn: 16f);

        _samLauncher = new Sm6VlsLauncher
        {
            Name = "MontageAawVls",
            Ship = _heroShip,
            World = _vignetteRoot,
            CellStartIndex = 1,
            CellCount = 16,
            CellPrefix = "VLS_Fwd_Cell_",
            SettingsPath = "res://weapons/sm6/sm6.tres",
            TargetMode = Sm6TargetMode.AutoAllAir,
        };
        _heroShip.AddChild(_samLauncher);

        // Spawn live sea-skimming anti-ship missile streaking in from starboard bow
        Vector3 dirFrom = new Vector3(0.82f, 0f, -0.57f).Normalized();
        Vector3 startPos = ArenaOrigin + dirFrom * 1650f + Vector3.Up * 18f;
        _incomingMissile = Missile.CreateAirDropped(startPos, -dirFrom, 235f, 0.05f);
        _incomingMissile.Name = "MontageInboundAsm";
        _incomingMissile.ApplySettings(NsmSettings.Default);
        _incomingMissile.LaunchSide = 1;
        _vignetteRoot.AddChild(_incomingMissile);

        _interceptPoint = ArenaOrigin + dirFrom * 620f + Vector3.Up * 24f;
        UpdateMissileInterceptVignette(0f);
    }

    private void UpdateMissileInterceptVignette(float dt)
    {
        if (_heroShip == null || !IsInstanceValid(_heroShip)) return;

        // Guaranteed dramatic mid-air intercept explosion at t = 4.1 s if live SAM hasn't already hit it
        if (!_eventFiredB && _vignetteTime >= 4.1f)
        {
            _eventFiredB = true;
            Vector3 boomAt = (_incomingMissile != null && IsInstanceValid(_incomingMissile))
                ? _incomingMissile.GlobalPosition
                : _interceptPoint;
            _interceptPoint = boomAt;
            SpawnMidAirInterceptFx(boomAt);
            if (_incomingMissile != null && IsInstanceValid(_incomingMissile))
            {
                _incomingMissile.QueueFree();
                _incomingMissile = null;
            }
        }

        float t = _vignetteTime / VignetteDurationSec;
        Vector3 focus = (_incomingMissile != null && IsInstanceValid(_incomingMissile))
            ? _incomingMissile.GlobalPosition.Lerp(_heroShip.GlobalPosition + Vector3.Up * 14f, 0.25f)
            : _interceptPoint;
        float yaw = _heroShip.CurrentHeadingDeg + Mathf.Lerp(78f, 118f, t);
        float dist = Mathf.Lerp(115f, 165f, t);
        float pitch = Mathf.Lerp(-8f, -12f, t);
        SetFramedView(focus, yaw, dist, pitch, rightShiftFraction: 0.14f);
    }

    // ── Vignette 4: Warship Anti-Ship Missile Impact & BDA ────────────────────────────────────────
    private void SetupMissileImpactVignette()
    {
        _targetShip = SpawnMontageShip("Montage_TargetFFG", "res://assets/ships/type054b/type054b.gltf",
            "res://ships/mobility/type054b_mobility.tres", "res://ships/hulls/type054b/type054b_hull.tres",
            side: 1, ArenaOrigin, headingDeg: 22f, speedKn: 14f);

        Vector3 beamDir = new Vector3(0.92f, 0f, 0.39f).Normalized();
        Vector3 startPos = ArenaOrigin + beamDir * 1150f + Vector3.Up * 14f;
        _incomingMissile = Missile.CreateAirDropped(startPos, -beamDir, 265f, 0.05f);
        _incomingMissile.Name = "MontageImpactNsm";
        _incomingMissile.ApplySettings(NsmSettings.Default);
        _incomingMissile.LaunchSide = 0;
        _vignetteRoot.AddChild(_incomingMissile);
        UpdateMissileImpactVignette(0f);
    }

    private void UpdateMissileImpactVignette(float dt)
    {
        if (_targetShip == null || !IsInstanceValid(_targetShip)) return;

        if (!_eventFiredA && _incomingMissile != null && IsInstanceValid(_incomingMissile))
        {
            Vector3 targetMid = _targetShip.GlobalPosition + Vector3.Up * 7f;
            float d = _incomingMissile.GlobalPosition.DistanceTo(targetMid);
            if (d <= 32f || _vignetteTime >= 4.2f)
            {
                _eventFiredA = true;
                Vector3 hitPos = targetMid + _targetShip.GlobalBasis.X * 6f;
                SpawnShipImpactFx(hitPos);
                _incomingMissile.QueueFree();
                _incomingMissile = null;
            }
        }

        float t = _vignetteTime / VignetteDurationSec;
        Vector3 focus = _targetShip.GlobalPosition + Vector3.Up * 12f;
        float yaw = _targetShip.CurrentHeadingDeg + Mathf.Lerp(102f, 138f, t);
        float dist = Mathf.Lerp(125f, 175f, t);
        float pitch = Mathf.Lerp(-9f, -14f, t);
        SetFramedView(focus, yaw, dist, pitch, rightShiftFraction: 0.15f);
    }

    // ── Vignette 5: USS America (LHA-6) — F-35B Sideways Vertical Landing ─────────────────────────
    private void SetupF35VerticalLandingVignette()
    {
        _heroShip = SpawnMontageShip("Montage_LHA6_VL", "res://assets/ships/lha/lha.gltf",
            "res://ships/mobility/lha_mobility.tres", "res://ships/hulls/lha/lha_hull.tres",
            side: 0, ArenaOrigin, headingDeg: 18f, speedKn: 16f);

        _f35 = new F35bAircraft
        {
            Name = "Montage_F35B_VL",
            Side = 0,
            DeckControlled = true,
            World = _vignetteRoot,
        };
        _vignetteRoot.AddChild(_f35);
        _f35.SetDeckStovlPose(_heroShip, new Vector3(-28f, 34f + LhaFlightDeckController.F35bWheelDeckOffsetY, 82f), 0f, stovlDoors01: 1f, nozzleDeg: 90f, thrust01: 0.85f, gearDown: true);
        UpdateF35VerticalLandingVignette(0f);
    }

    private void UpdateF35VerticalLandingVignette(float dt)
    {
        if (_heroShip == null || !IsInstanceValid(_heroShip) || _f35 == null || !IsInstanceValid(_f35)) return;

        float spotX = -9.5f;
        float spotZ = 82f;
        float deckY = 20.0f + LhaFlightDeckController.F35bWheelDeckOffsetY;
        float hoverY = 34.0f + LhaFlightDeckController.F35bWheelDeckOffsetY;

        float x, y, noz = 90f, doors = 1f, thrust = 0.85f;
        if (_vignetteTime < 3.1f)
        {
            // Sideways port-to-starboard slide over Spot 9
            float u = Mathf.SmoothStep(0f, 1f, _vignetteTime / 3.1f);
            x = Mathf.Lerp(-28f, spotX, u);
            y = hoverY;
        }
        else if (_vignetteTime < 5.2f)
        {
            // Vertical descent onto Spot 9
            float u = Mathf.SmoothStep(0f, 1f, (_vignetteTime - 3.1f) / 2.1f);
            x = spotX;
            y = Mathf.Lerp(hoverY, deckY, u);
        }
        else
        {
            if (!_eventFiredA)
            {
                _eventFiredA = true;
                _f35BounceTimer = 0.40f;
            }
            if (_f35BounceTimer > 0f) _f35BounceTimer = Mathf.Max(0f, _f35BounceTimer - dt);
            float bounceElapsed = 0.40f - _f35BounceTimer;
            float bounceY = _f35BounceTimer > 0f
                ? -Mathf.Sin(bounceElapsed / 0.40f * Mathf.Pi * 2f) * Mathf.Exp(-bounceElapsed * 6.5f) * 0.30f
                : 0f;
            float settleT = Mathf.Clamp((_vignetteTime - 5.2f) / 2.0f, 0f, 1f);
            x = spotX;
            y = deckY + bounceY;
            noz = Mathf.Lerp(90f, 0f, settleT);
            doors = Mathf.Lerp(1f, 0f, settleT);
            thrust = 0.35f;
        }

        _f35.SetDeckStovlPose(_heroShip, new Vector3(x, y, spotZ), 0f, stovlDoors01: doors, nozzleDeg: noz, thrust01: thrust, gearDown: true);

        float t = _vignetteTime / VignetteDurationSec;
        Vector3 focus = _f35.GlobalPosition + Vector3.Up * 1.5f;
        float yaw = _heroShip.CurrentHeadingDeg + Mathf.Lerp(212f, 248f, t);
        float dist = Mathf.Lerp(64f, 88f, t);
        float pitch = Mathf.Lerp(-9f, -13f, t);
        SetFramedView(focus, yaw, dist, pitch, rightShiftFraction: 0.14f);
    }

    private void StepActiveVignette(float dt)
    {
        switch (ActiveVignetteIndex)
        {
            case 0: UpdateVlsRippleVignette(dt); break;
            case 1: UpdateNavalGunfireVignette(dt); break;
            case 2: UpdateF35StoTakeoffVignette(dt); break;
            case 3: UpdateMissileInterceptVignette(dt); break;
            case 4: UpdateMissileImpactVignette(dt); break;
            case 5: UpdateF35VerticalLandingVignette(dt); break;
        }
    }

    private Ship SpawnMontageShip(string name, string modelPath, string mobilityPath, string hullPath, int side, Vector3 pos, float headingDeg, float speedKn)
    {
        var sh = new Ship
        {
            Name = name,
            Side = side,
            ModelPath = modelPath,
            MobilityPath = mobilityPath,
            HullClassPath = hullPath,
            Ocean = _ocean,
            Position = pos,
            HeadingDeg = headingDeg,
            Speed = speedKn * 0.514444f,
        };
        _vignetteRoot.AddChild(sh);
        sh.Prewarm(10f);
        _wakes?.AddShip(sh);
        return sh;
    }

    /// <summary>Offsets camera focus slightly left so the hero action sits cleanly to the right of the left-aligned Main Menu.</summary>
    private void SetFramedView(Vector3 subjectFocus, float yawDeg, float distance, float pitchDeg, float rightShiftFraction)
    {
        float yawRad = Mathf.DegToRad(yawDeg);
        Vector3 camRight = new(Mathf.Cos(yawRad), 0f, -Mathf.Sin(yawRad));
        Vector3 framedFocus = subjectFocus - camRight * (distance * rightShiftFraction);
        _rig.SetView(framedFocus, yawDeg, distance, pitchDeg);
    }

    private void SpawnMidAirInterceptFx(Vector3 at)
    {
        if (DisplayServer.GetName() == "headless" || _vignetteRoot == null || !IsInstanceValid(_vignetteRoot)) return;
        F.Burst(_vignetteRoot, new F.Spec
        {
            Amount = 26, LifeMin = 1.1f, LifeMax = 1.8f, SpeedMin = 18f, SpeedMax = 42f, Spread = 180f, Gravity = new Vector3(0f, -4f, 0f),
            SizeStart = 5.5f, SizeEnd = 16f,
            ColorStart = new Color(1.0f, 0.72f, 0.25f, 0.95f),
            ColorEnd = new Color(0.22f, 0.22f, 0.24f, 0f),
            Draw = F.Draw.Fireball,
        }, at, Basis.Identity, "MontageInterceptFire");

        F.Burst(_vignetteRoot, new F.Spec
        {
            Amount = 20, LifeMin = 2.4f, LifeMax = 3.5f, SpeedMin = 8f, SpeedMax = 20f, Spread = 180f, Gravity = new Vector3(0f, -1.5f, 0f),
            SizeStart = 6f, SizeEnd = 18f,
            ColorStart = new Color(0.18f, 0.18f, 0.20f, 0.82f),
            ColorEnd = new Color(0.12f, 0.12f, 0.14f, 0f),
            Draw = F.Draw.Smoke,
        }, at, Basis.Identity, "MontageInterceptSmoke");

        F.Light(_vignetteRoot, at, new Color(1.0f, 0.75f, 0.35f), 260f, 18f, 0.04f, 0.45f);
    }

    private void SpawnShipImpactFx(Vector3 at)
    {
        if (DisplayServer.GetName() == "headless" || _vignetteRoot == null || !IsInstanceValid(_vignetteRoot)) return;
        F.Burst(_vignetteRoot, new F.Spec
        {
            Amount = 34, LifeMin = 1.5f, LifeMax = 2.4f, SpeedMin = 14f, SpeedMax = 34f, Spread = 120f, Gravity = new Vector3(0f, -6f, 0f),
            SizeStart = 6f, SizeEnd = 18f,
            ColorStart = new Color(1.0f, 0.62f, 0.18f, 0.96f),
            ColorEnd = new Color(0.15f, 0.12f, 0.10f, 0f),
            Draw = F.Draw.Fireball,
        }, at, Basis.Identity, "MontageImpactFire");

        F.Burst(_vignetteRoot, new F.Spec
        {
            Amount = 28, LifeMin = 3.2f, LifeMax = 4.8f, SpeedMin = 8f, SpeedMax = 18f, Spread = 65f, Gravity = new Vector3(0f, 3.5f, 0f),
            SizeStart = 7f, SizeEnd = 22f,
            ColorStart = new Color(0.12f, 0.12f, 0.14f, 0.88f),
            ColorEnd = new Color(0.08f, 0.08f, 0.10f, 0f),
            Draw = F.Draw.Smoke,
        }, at + Vector3.Up * 3f, Basis.Identity, "MontageImpactSmoke");

        F.Burst(_vignetteRoot, new F.Spec
        {
            Amount = 24, LifeMin = 1.8f, LifeMax = 2.8f, SpeedMin = 14f, SpeedMax = 30f, Spread = 40f, Gravity = new Vector3(0f, -14f, 0f),
            SizeStart = 5f, SizeEnd = 15f,
            ColorStart = new Color(0.88f, 0.94f, 0.98f, 0.78f),
            ColorEnd = new Color(0.85f, 0.92f, 0.96f, 0f),
            Draw = F.Draw.Smoke,
        }, at with { Y = 1.5f }, Basis.Identity, "MontageImpactSplash");

        F.Light(_vignetteRoot, at + Vector3.Up * 4f, new Color(1.0f, 0.65f, 0.25f), 320f, 24f, 0.05f, 0.65f);
    }
}
