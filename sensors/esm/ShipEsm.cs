using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;

namespace NavalWargame.Sensors.Esm;

/// <summary>
/// Passive Electronic Support Measures (ESM) receiver attached to a ship (or aircraft/helicopter).
/// Reads strictly from <see cref="EmitterRegistry.Active"/> on each sweep, computes one-way intercept
/// probability and bearing accuracy via <see cref="EsmModel"/>, and reports LOB cuts into
/// <see cref="BearingTrackFiles"/>. Passive: operates in all EMCON states including Alpha.
/// </summary>
public partial class ShipEsm : Node
{
    public static readonly List<ShipEsm> All = new();

    public Ship Ship;
    public Node3D OwnerNode => _owner ??= (Node3D)Ship ?? GetParent() as Node3D;
    private Node3D _owner;

    public string SettingsPath = EsmSettings.Slq32Path;
    /// <summary>Optional hull system name override for damage knockout (empty = use EsmSettings.SystemName).</summary>
    public string SystemNameOverride = "";
    public bool Enabled = true;
    public int Scans { get; private set; }

    private EsmSettings _settings;
    private string _loadedPath;
    private float _timer;

    public EsmSettings Settings
    {
        get
        {
            if (SettingsPath != _loadedPath)
            {
                _loadedPath = SettingsPath;
                _settings = EsmSettings.Load(SettingsPath);
            }
            return _settings;
        }
    }

    public int OwnerSide =>
        Ship != null && IsInstanceValid(Ship) ? Ship.Side
        : OwnerNode is Helicopter h ? h.Side
        : OwnerNode is Aircraft.Aircraft ac ? ac.Side
        : 0;

    /// <summary>True when this passive ESM suite is operational (ship afloat, mast above water, undamaged).</summary>
    public bool Working
    {
        get
        {
            var s = Settings;
            if (!Enabled || s == null) return false;
            var owner = OwnerNode;
            if (owner == null || !IsInstanceValid(owner) || !owner.IsInsideTree()) return false;
            if (Ship != null)
            {
                if (Ship.Sunk) return false;
                if (Ship is Submarine sub && sub.CurrentDepthMeters > 19f) return false;
                string sys = !string.IsNullOrEmpty(SystemNameOverride) ? SystemNameOverride : s.SystemName;
                if (!string.IsNullOrEmpty(sys) && !DamageSystem.IsUp(Ship, sys)) return false;
            }
            else if (owner is Helicopter h && (h.Crashed || !h.IsAirborne))
            {
                return false;
            }
            return true;
        }
    }

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() => All.Remove(this);

    public override void _Ready()
    {
        if (Ship == null) Ship = GetParent() as Ship;
        if (_owner == null) _owner = (Node3D)Ship ?? GetParent() as Node3D;
        var s = Settings;
        _timer = EsmModel.Rng.RandfRange(0f, s != null ? Mathf.Max(s.ScanPeriod, 0.2f) : 2f);
    }

    public override void _Process(double delta)
    {
        BearingTrackFiles.Tick(delta);
        var rules = EsmRules.Load();
        if (!rules.Enabled || !Working) return;

        var s = Settings;
        _timer -= (float)delta;
        if (_timer > 0f) return;
        float period = Mathf.Max(s.ScanPeriod, 0.2f);
        _timer += period;
        if (_timer < 0f) _timer = period;

        Scans++;
        ScanOnce(rules, s);
    }

    public void ScanOnce(EsmRules rules = null, EsmSettings esm = null)
    {
        rules ??= EsmRules.Load();
        esm ??= Settings;
        if (!rules.Enabled || esm == null || !Working) return;

        var owner = OwnerNode;
        int ownSide = OwnerSide;
        float heightM = esm.AntennaHeightM > 0f ? esm.AntennaHeightM : Mathf.Max(owner.GlobalPosition.Y, 1f);
        Vector3 rxPos = owner.GlobalPosition with { Y = heightM };

        var emitters = EmitterRegistry.Active();
        for (int i = 0; i < emitters.Count; i++)
        {
            var em = emitters[i];
            if (em.Owner == null || !IsInstanceValid(em.Owner) || em.Owner == owner) continue;
            if (em.Side >= 0 && em.Side == ownSide) continue;

            var intercept = EsmModel.Compute(rules, esm, rxPos, heightM, Ship, in em);
            if (!intercept.InCover) continue;
            if (EsmModel.Rng.Randf() >= rules.Chance(intercept.SignalExcessDb)) continue;

            float measuredBearing = EsmModel.MeasureBearing(intercept.TrueBearingDeg, intercept.BearingErrorDeg);
            var cut = new LobCut(owner, rxPos, measuredBearing, intercept.BearingErrorDeg, BearingTrackFiles.Now, LobSource.Esm);
            BearingTrackFiles.ReportCut(ownSide, em.Owner, in cut, intercept.SignalExcessDb, em.EmitterId, em.Band, esm.ShortName);
        }
    }
}
