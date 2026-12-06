using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Sensors.Emcon;

/// <summary>
/// Per-unit standing EMCON controller attached to ships (and optionally helicopters/aircraft).
/// Governs radar blinking and sector blanking, active sonar, jammers, and Link 16 while merging
/// cleanly with reactive ARH threat silence in <see cref="ShipDoctrineController"/> without ever
/// weakening a stricter player-ordered state when threats clear.
/// </summary>
public partial class EmconController : Node
{
    public static readonly List<EmconController> All = new();

    public Ship Ship { get; set; }
    public Node3D OwnerNode => _owner ??= (Node3D)Ship ?? GetParent() as Node3D;
    private Node3D _owner;

    public EmconState State { get; private set; } = EmconState.Delta;
    private bool _stateSet;

    private float? _blinkOnOverride;
    private float? _blinkOffOverride;
    private float _sectorBlankCenterDeg;
    private float _sectorBlankHalfWidthDeg;

    /// <summary>Seconds a search radar radiates during each EMCON Charlie blink-on window.</summary>
    public float BlinkOnSeconds
    {
        get => _blinkOnOverride ?? EmconRules.Load().DefaultBlinkOnSeconds;
        set { _blinkOnOverride = Mathf.Max(value, 0f); EmitterRegistry.Invalidate(); }
    }

    /// <summary>Seconds a search radar stays silent during each EMCON Charlie blink-off window.</summary>
    public float BlinkOffSeconds
    {
        get => _blinkOffOverride ?? EmconRules.Load().DefaultBlinkOffSeconds;
        set { _blinkOffOverride = Mathf.Max(value, 0f); EmitterRegistry.Invalidate(); }
    }

    /// <summary>Clears per-unit blink overrides so the controller tracks <see cref="EmconRules"/> defaults live.</summary>
    public void ClearBlinkOverrides()
    {
        _blinkOnOverride = null;
        _blinkOffOverride = null;
        EmitterRegistry.Invalidate();
    }

    /// <summary>Center azimuth (deg true, 0..360) of the optional radar sector-blanking wedge.</summary>
    public float SectorBlankCenterDeg
    {
        get => _sectorBlankCenterDeg;
        set { _sectorBlankCenterDeg = Mathf.PosMod(value, 360f); EmitterRegistry.Invalidate(); }
    }

    /// <summary>Half-width (deg, 0..180) of the optional radar sector-blanking wedge (0 = disabled).</summary>
    public float SectorBlankHalfWidthDeg
    {
        get => _sectorBlankHalfWidthDeg;
        set { _sectorBlankHalfWidthDeg = Mathf.Clamp(value, 0f, 180f); EmitterRegistry.Invalidate(); }
    }

    /// <summary>Effective sector-blanking half-width when EMCON rules are enabled.</summary>
    public float EffectiveSectorBlankHalfWidthDeg =>
        EmconRules.Load().Enabled ? _sectorBlankHalfWidthDeg : 0f;

    /// <summary>Elapsed time (s) within the current EMCON Charlie blink cycle.</summary>
    public double BlinkElapsed { get; private set; }

    /// <summary>True while the EMCON Charlie blink cycle is currently in its radiating window.</summary>
    public bool IsBlinkWindowOn => EmconRules.IsBlinkWindowOn(BlinkElapsed, BlinkOnSeconds, BlinkOffSeconds);

    /// <summary>Active reactive ARH EMCON policy from the unit's <see cref="ShipDoctrineController"/> (if any).</summary>
    public ArhEmconPolicy ReactivePolicy
    {
        get
        {
            if (OwnerNode is not Ship sh || !IsInstanceValid(sh)) return ArhEmconPolicy.None;
            var doc = ShipDoctrineController.Find(sh);
            return doc != null && doc.DoctrineActive && doc.EmconSilencedNow
                ? doc.ActiveEmconState
                : ArhEmconPolicy.None;
        }
    }

    /// <summary>Effective EMCON posture (the stricter of standing <see cref="State"/> and <see cref="ReactivePolicy"/>).</summary>
    public EmconState EffectiveState
    {
        get
        {
            var rules = EmconRules.Load();
            return rules.Enabled
                ? EmconRules.MergeState(State, ReactivePolicy)
                : EmconRules.FromReactivePolicy(ReactivePolicy);
        }
    }

    /// <summary>Read-only lookup for an <see cref="EmconController"/> attached directly to <paramref name="owner"/>.</summary>
    public static EmconController Find(Node3D owner)
    {
        if (owner == null || !IsInstanceValid(owner)) return null;
        int count = owner.GetChildCount();
        for (int i = 0; i < count; i++)
            if (owner.GetChild(i) is EmconController ec) return ec;
        return null;
    }

    /// <summary>
    /// Resolves the governing <see cref="EmconController"/> for <paramref name="unit"/>:
    /// checks the unit itself first, then falls back to an embarked helicopter's live <see cref="Helicopter.HostShip"/>.
    /// </summary>
    public static EmconController Resolve(Node3D unit)
    {
        if (unit == null || !IsInstanceValid(unit)) return null;
        if (Find(unit) is { } own) return own;
        if (unit is Helicopter helo && helo.HostShip != null && IsInstanceValid(helo.HostShip) && !helo.HostShip.Sunk)
            return Find(helo.HostShip);
        return null;
    }

    /// <summary>Returns <paramref name="owner"/>'s <see cref="EmconController"/>, attaching one if absent.</summary>
    public static EmconController For(Node3D owner)
    {
        if (owner == null || !IsInstanceValid(owner)) return null;
        if (Find(owner) is { } existing) return existing;
        var created = new EmconController { Ship = owner as Ship, _owner = owner, Name = "EmconController" };
        owner.AddChild(created);
        return created;
    }

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        EmitterRegistry.Invalidate();
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        EmitterRegistry.Invalidate();
    }

    public override void _Ready()
    {
        if (Ship == null) Ship = GetParent() as Ship;
        if (_owner == null) _owner = (Node3D)Ship ?? GetParent() as Node3D;
        if (!_stateSet)
            State = EmconRules.Load().DefaultState;
        EmitterRegistry.Invalidate();
    }

    public override void _Process(double delta)
    {
        if (delta <= 0.0) return;
        if (EffectiveState == EmconState.Charlie)
        {
            bool wasOn = IsBlinkWindowOn;
            BlinkElapsed += delta;
            if (IsBlinkWindowOn != wasOn)
                EmitterRegistry.Invalidate();
        }
    }

    /// <summary>Orders a new standing EMCON state without touching reactive ARH doctrine rules.</summary>
    public void SetState(EmconState state)
    {
        bool enteringCharlie = state == EmconState.Charlie && State != EmconState.Charlie;
        State = state;
        _stateSet = true;
        if (enteringCharlie)
            BlinkElapsed = 0.0;
        EmitterRegistry.Invalidate();
    }

    /// <summary>Configures radar sector blanking around <paramref name="centerDeg"/> ± <paramref name="halfWidthDeg"/> (0 disables).</summary>
    public void SetSectorBlanking(float centerDeg, float halfWidthDeg)
    {
        _sectorBlankCenterDeg = Mathf.PosMod(centerDeg, 360f);
        _sectorBlankHalfWidthDeg = Mathf.Clamp(halfWidthDeg, 0f, 180f);
        EmitterRegistry.Invalidate();
    }

    public bool AllowsRadar(RadarSettings set) =>
        EmconRules.Load().AllowsRadar(State, ReactivePolicy, EmconRules.IsFireControlRadar(set), IsBlinkWindowOn);

    public bool AllowsActiveSonar() =>
        EmconRules.Load().AllowsActiveSonar(State);

    public bool AllowsJammer(bool reactiveDoctrineOverride) =>
        EmconRules.Load().AllowsJammer(State, reactiveDoctrineOverride);

    public bool AllowsLink16() =>
        EmconRules.Load().AllowsLink16(State);

    public bool IsBearingBlanked(float bearingDeg) =>
        EffectiveSectorBlankHalfWidthDeg > 0f && EmconRules.IsBearingInSector(bearingDeg, _sectorBlankCenterDeg, _sectorBlankHalfWidthDeg);
}
