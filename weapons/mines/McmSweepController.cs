using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Mobility;

namespace NavalWargame.Weapons.Mines;

/// <summary>
/// Mine Countermeasures (MCM) Q-route sweep controller for LCS-2 and minesweeper hulls.
/// When <see cref="SweepActive"/> is enabled and the vessel steams within the valid sweep speed
/// envelope (6–10 kn), detects and neutralizes mines across <see cref="CorridorWidthM"/> inside
/// every <see cref="MineField"/>, marking cleared Q-route corridors for friendly CLF/amphibious traffic.
/// </summary>
public partial class McmSweepController : Node
{
    public Ship Ship { get; set; }
    public bool SweepActive { get; private set; }
    public float CorridorWidthM = 280f;
    public int MinesNeutralized { get; private set; }
    public bool IsSweepingNow => SweepActive && Ship != null && IsInstanceValid(Ship) && !Ship.Sunk && IsSpeedInSweepEnvelope(Ship.Speed / MobilitySettings.Knot);

    private Vector3 _lastSweepPos;
    private bool _hasLastPos;
    private readonly RandomNumberGenerator _rng = new();

    public static McmSweepController Find(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        int n = ship.GetChildCount();
        for (int i = 0; i < n; i++)
            if (ship.GetChild(i) is McmSweepController m) return m;
        return null;
    }

    public static McmSweepController For(Ship ship)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        if (Find(ship) is { } existing) return existing;
        var m = new McmSweepController { Name = "McmSweepController", Ship = ship };
        ship.AddChild(m);
        return m;
    }

    public override void _Ready()
    {
        Ship ??= GetParent() as Ship;
        _rng.Randomize();
    }

    public static bool IsSpeedInSweepEnvelope(float speedKn, MineSettings settings = null)
    {
        settings ??= MineSettings.LoadInfluence();
        return speedKn >= settings.SweepMinSpeedKn - 0.5f && speedKn <= settings.SweepMaxSpeedKn + 0.5f;
    }

    public void StartSweep(float? corridorWidthM = null)
    {
        if (corridorWidthM.HasValue) CorridorWidthM = Mathf.Max(corridorWidthM.Value, 40f);
        else CorridorWidthM = MineSettings.LoadInfluence().SweepCorridorWidthM;
        SweepActive = true;
        _hasLastPos = false;
    }

    public void StopSweep()
    {
        SweepActive = false;
        _hasLastPos = false;
    }

    public override void _Process(double delta)
    {
        if (!SweepActive || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        float speedKn = Ship.Speed / MobilitySettings.Knot;
        if (!IsSpeedInSweepEnvelope(speedKn)) return;

        Vector3 cur = Ship.GlobalPosition with { Y = 0f };
        if (!_hasLastPos)
        {
            _lastSweepPos = cur;
            _hasLastPos = true;
            // Sweep immediate radius around start point
            SweepSegment(cur, cur + Ship.Forward * 20f);
            return;
        }

        if (_lastSweepPos.DistanceSquaredTo(cur) >= 400f) // every 20 m of travel
        {
            // Project 120 m ahead of bow (towed/UUV forward sweep ahead of hull)
            Vector3 ahead = cur + Ship.Forward * 120f;
            SweepSegment(_lastSweepPos, ahead);
            _lastSweepPos = cur;
        }
    }

    private void SweepSegment(Vector3 a, Vector3 b)
    {
        float halfW = CorridorWidthM * 0.5f;
        foreach (var field in MineField.All)
        {
            if (field == null || !IsInstanceValid(field)) continue;
            MinesNeutralized += field.NeutralizeInSwath(a, b, halfW, Ship.Name, _rng);
        }
    }
}
