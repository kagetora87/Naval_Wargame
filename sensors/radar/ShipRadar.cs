using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Sensors.Radar;

/// <summary>
/// A ship's radars at work: each set scans once per its scan period (game time); on every scan each contact in its cover
/// gets a detection roll from its return strength, and detections go into the ship's side's track files. Added by
/// <see cref="Ship"/> when its radar fit has radars. Contacts of the ship's own side are left out (perfect IFF);
/// contacts of no side (missiles, chaff) are reported by every side.
/// </summary>
public partial class ShipRadar : Node
{
    public Ship Ship;
    public RadarFit Fit;

    internal static readonly List<ShipRadar> All = new();

    private class Antenna
    {
        public RadarFit.Mount Mount;
        public float Timer;
        public int Scans;
        public RadarReturn Last;
    }
    private readonly List<Antenna> _antennas = new();

    /// <summary>Scans done by each radar slot (tests).</summary>
    public int ScansOf(int slot) => _antennas.Find(a => a.Mount.Slot == slot)?.Scans ?? 0;

    internal int AntennaCount => _antennas.Count;
    internal RadarFit.Mount AntennaMount(int index) => _antennas[index].Mount;

    public override void _EnterTree() { All.Add(this); EmitterRegistry.Invalidate(); }
    public override void _ExitTree() { All.Remove(this); EmitterRegistry.Invalidate(); }

    public override void _Ready()
    {
        RadarEcho.Hook(GetTree());
        foreach (var m in Fit.Mounts())
            _antennas.Add(new Antenna { Mount = m, Timer = RadarModel.Rng.RandfRange(0f, m.Set.ScanPeriod) });
        EmitterRegistry.Invalidate();
    }

    /// <summary>Is this radar working: ship afloat, mast above water, system not knocked out, and permitted by EMCON?</summary>
    public bool Working(RadarFit.Mount m)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk || (m.System != "" && !DamageSystem.IsUp(Ship, m.System))) return false;
        if (Ship is Submarine ownSub && ownSub.CurrentDepthMeters > 19f) return false;
        var emcon = EmconController.Resolve(Ship);
        if (emcon != null)
            return emcon.AllowsRadar(m.Set);
        var doc = ShipDoctrineController.Find(Ship);
        if (doc != null && doc.DoctrineActive && doc.EmconSilencedNow)
        {
            if (doc.ActiveEmconState == ArhEmconPolicy.FullRadarSilence) return false;
            if (doc.ActiveEmconState == ArhEmconPolicy.SilenceSearchRadars && !EmconRules.IsFireControlRadar(m.Set)) return false;
        }
        return true;
    }

    public override void _Process(double delta)
    {
        TrackFiles.Tick(delta);
        var rules = RadarRules.Load();
        if (!rules.Enabled || Ship == null) return;
        foreach (var a in _antennas)
        {
            a.Timer -= (float)delta;
            if (a.Timer > 0f) continue;
            a.Timer += Mathf.Max(a.Mount.Set.ScanPeriod, 0.2f);
            if (a.Timer < 0f) a.Timer = a.Mount.Set.ScanPeriod;
            if (!Working(a.Mount)) continue;
            a.Scans++;
            Scan(rules, a);
        }
    }

    private void Scan(RadarRules rules, Antenna a)
    {
        if (Ship is Submarine ownSub && ownSub.CurrentDepthMeters > 19f) return;
        float pwrFactor = Ship.RadarPowerFactor;
        if (pwrFactor <= 0.05f) return;
        float pwrDbAdj = pwrFactor < 0.999f ? 40f * Mathf.Log(pwrFactor) / Mathf.Log(10f) : 0f;

        var emcon = EmconController.Resolve(Ship);
        float blankHalf = emcon?.EffectiveSectorBlankHalfWidthDeg ?? 0f;
        if (blankHalf >= 180f) return;

        var set = a.Mount.Set;
        Vector3 at = Ship.GlobalPosition with { Y = a.Mount.Height };
        foreach (var e in RadarEcho.All.ToArray())
        {
            if (!e.Alive || e.RadarInvisible || e.Body == Ship || (e.Side >= 0 && e.Side == Ship.Side)) continue;
            // Grounded/parked aircraft on land do not generate surface radar tracks (only detectable via satellite/ISR)
            if (e.Body is Aircraft.Aircraft groundAc && groundAc.IsOnGround) continue;
            if (blankHalf > 0f && emcon.IsBearingBlanked(EmconRules.BearingDeg(Ship.GlobalPosition, e.Body.GlobalPosition))) continue;
            var ret = RadarModel.Compute(rules, set, at, a.Mount.Height, Ship, e);
            if (!ret.InCover) continue;
            float effDb = ret.Db + pwrDbAdj;
            if (RadarModel.Rng.Randf() >= rules.Chance(effDb)) continue;
            float err = RadarModel.MeasureError(set, ret.Range, effDb);
            TrackFiles.Report(Ship.Side, e, ret, RadarModel.Measure(e.Body.GlobalPosition, err), err, set.ShortName, Ship);
        }
    }
}
