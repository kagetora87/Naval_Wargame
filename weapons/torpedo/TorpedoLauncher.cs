using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Torpedo;

/// <summary>
/// 4x 533 mm forward torpedo tube launcher for submarines (Virginia-class Block V: 4 tubes, 26 Mk 48 ADCAP total).
/// </summary>
public partial class TorpedoLauncher : Node
{
    public Ship OwnerShip;
    public string SettingsPath = TorpedoSettings.DefaultPath;
    public int TotalRounds = 26;
    public int TubeCount = 4;

    public int RemainingRounds { get; private set; }
    private float[] _tubeReload;
    private readonly List<Node3D> _tubes = new();
    private TorpedoSettings _settings;

    public TorpedoSettings Settings => _settings ??= TorpedoSettings.Load(SettingsPath);
    public int ReadyTubes => _tubeReload == null ? 0 : Mathf.Min(_tubeReload.Count(t => t <= 0f), RemainingRounds);
    public int MissingRounds => Mathf.Max(0, TotalRounds - RemainingRounds);

    public bool ReloadOneTorpedo()
    {
        if (RemainingRounds >= TotalRounds) return false;
        RemainingRounds++;
        return true;
    }

    /// <summary>Marks up to <paramref name="count"/> rounds as expended (for scenario AmmoShare setup).</summary>
    public int ExpendTorpedoes(int count)
    {
        int n = Mathf.Clamp(count, 0, RemainingRounds);
        RemainingRounds -= n;
        return n;
    }

    public override void _Ready()
    {
        RemainingRounds = TotalRounds;
        _tubeReload = new float[Mathf.Max(TubeCount, 1)];
        var model = OwnerShip?.Rig?.Model;
        if (model != null)
        {
            for (int i = 1; i <= TubeCount; i++)
            {
                if (model.FindChild($"Torp_Tube_{i}", true, false) is Node3D t)
                    _tubes.Add(t);
            }
            // Surface-ship side triple 324 mm torpedo tubes (e.g. Type 054B Torpedo_P_Muzzle_1..3, Torpedo_S_Muzzle_1..3)
            if (_tubes.Count == 0)
            {
                foreach (string side in new[] { "Torpedo_S", "Torpedo_P" })
                    for (int i = 1; i <= 3; i++)
                        if (model.FindChild($"{side}_Muzzle_{i}", true, false) is Node3D t)
                            _tubes.Add(t);
            }
        }
    }

    public override void _Process(double delta)
    {
        if (_tubeReload == null) return;
        float dt = (float)delta;
        for (int i = 0; i < _tubeReload.Length; i++)
            if (_tubeReload[i] > 0f) _tubeReload[i] = Mathf.Max(0f, _tubeReload[i] - dt);
    }

    public Torpedo FireAt(RadarTrack track)
    {
        if (OwnerShip == null || !IsInstanceValid(OwnerShip) || OwnerShip.Sunk || track == null) return null;
        if (!Doctrine.RoeEvaluator.CanEngage(OwnerShip, track, out string roeReason))
        {
            GD.Print($"TorpedoLauncher: launch on {track.Name} denied ({roeReason})");
            return null;
        }
        if (RemainingRounds <= 0) return null;

        int tubeIdx = -1;
        for (int i = 0; i < _tubeReload.Length; i++)
            if (_tubeReload[i] <= 0f) { tubeIdx = i; break; }
        if (tubeIdx < 0) return null;

        RemainingRounds--;
        _tubeReload[tubeIdx] = Settings.TubeReloadSeconds;

        Vector3 spawnPos = tubeIdx < _tubes.Count && IsInstanceValid(_tubes[tubeIdx])
            ? _tubes[tubeIdx].GlobalPosition
            : OwnerShip.GlobalPosition + OwnerShip.Forward * (OwnerShip.Length * 0.35f);
        float depth = OwnerShip is Submarine sub ? Mathf.Max(sub.CurrentDepthMeters + 3f, 8f) : 8f;
        float hdg = OwnerShip.CurrentHeadingDeg + (tubeIdx % 2 == 0 ? -7f : 7f);

        var torp = new Torpedo { Name = $"Mk48_{OwnerShip.Name}_{TotalRounds - RemainingRounds}" };
        Node world = OwnerShip.GetParent();
        world?.AddChild(torp);
        torp.Initialize(spawnPos, hdg, depth, track, OwnerShip, OwnerShip.Side, Settings);
        return torp;
    }
}
