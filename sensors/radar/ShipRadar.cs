using System.Collections.Generic;
using Godot;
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

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public override void _Ready()
    {
        RadarEcho.Hook(GetTree());
        foreach (var m in Fit.Mounts())
            _antennas.Add(new Antenna { Mount = m, Timer = RadarModel.Rng.RandfRange(0f, m.Set.ScanPeriod) });
    }

    /// <summary>Is this radar working: ship afloat, its system not knocked out, and not silenced by ARH EMCON?</summary>
    public bool Working(RadarFit.Mount m)
    {
        if (Ship == null || Ship.Sunk || (m.System != "" && !DamageSystem.IsUp(Ship, m.System))) return false;
        var doc = Ship.GetNodeOrNull<ShipDoctrineController>("UnitDoctrine");
        if (doc != null && doc.DoctrineActive && doc.EmconSilencedNow)
        {
            if (doc.ActiveEmconState == ArhEmconPolicy.FullRadarSilence) return false;
            if (doc.ActiveEmconState == ArhEmconPolicy.SilenceSearchRadars)
            {
                string sn = (m.Set?.ShortName ?? "").ToLowerInvariant();
                if (!sn.Contains("fc") && !sn.Contains("spg")) return false;
            }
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
        var set = a.Mount.Set;
        Vector3 at = Ship.GlobalPosition with { Y = a.Mount.Height };
        foreach (var e in RadarEcho.All.ToArray())
        {
            if (!e.Alive || e.RadarInvisible || e.Body == Ship || (e.Side >= 0 && e.Side == Ship.Side)) continue;
            var ret = RadarModel.Compute(rules, set, at, a.Mount.Height, Ship, e);
            if (!ret.InCover) continue;
            if (RadarModel.Rng.Randf() >= rules.Chance(ret.Db)) continue;
            float err = RadarModel.MeasureError(set, ret.Range, ret.Db);
            TrackFiles.Report(Ship.Side, e, ret, RadarModel.Measure(e.Body.GlobalPosition, err), err, set.ShortName, Ship);
        }
    }
}
