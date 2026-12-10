using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Ballistic;

/// <summary>
/// Shipboard VLS launcher for ballistic / quasi-ballistic anti-ship missiles (e.g., YJ-20 on Type 055 Renhai
/// and Type 052D Luyang III, or SM-6 ASuW on DDG-51). Enforces minimum and maximum ballistic range envelopes,
/// opens hinged VLS covers, and launches <see cref="BallisticMissile"/> rounds.
/// </summary>
public partial class BallisticVlsLauncher : Node
{
    public static readonly List<BallisticVlsLauncher> All = new();

    public Ship Ship { get; set; }
    public Node World { get; set; }
    public string SettingsPath { get; set; } = BallisticMissileSettings.Yj20AsbmPath;
    public BallisticMissileSettings SettingsOverride { get; set; }
    public string CellPrefix { get; set; } = "VLS_A_Cell_";
    public string LidPrefix { get; set; } = "VLS_A_Lid_";
    public int CellStartIndex { get; set; } = 1;
    public int CellCount { get; set; } = 16;

    public BallisticMissileSettings Settings => SettingsOverride ?? (_settings ??= BallisticMissileSettings.Load(SettingsPath));
    private BallisticMissileSettings _settings;

    public int ReadyCount { get; private set; }
    public int TotalCapacity => CellCount;
    public void DestroyAllCells() => ReadyCount = 0;
    public string LastAlert { get; private set; } = "";

    private readonly List<Node3D> _cells = new();
    private readonly List<string> _lidNames = new();
    private int _nextCell;

    public override void _EnterTree() { if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() { All.Remove(this); }

    public override void _Ready()
    {
        ReadyCount = CellCount;
        Ship ??= GetParent() as Ship;
        World ??= Ship?.GetParent();
        DiscoverCells();
    }

    private void DiscoverCells()
    {
        _cells.Clear();
        _lidNames.Clear();
        var model = Ship?.Rig?.Model as Node3D;
        if (model == null) return;
        for (int i = 0; i < CellCount; i++)
        {
            int idx = CellStartIndex + i;
            string cellName = $"{CellPrefix}{idx:00}";
            var cell = model.FindChild(cellName, true, false) as Node3D;
            if (cell != null)
            {
                _cells.Add(cell);
                _lidNames.Add($"{LidPrefix}{idx:00}");
            }
        }
    }

    public bool IsInRange(Vector3 targetWorld, out float rangeM, out string reason)
    {
        Vector3 origin = Ship != null && IsInstanceValid(Ship) ? Ship.GlobalPosition : Vector3.Zero;
        rangeM = new Vector2(targetWorld.X - origin.X, targetWorld.Z - origin.Z).Length();
        var s = Settings;
        if (rangeM < s.MinRangeM)
        {
            reason = $"{s.ShortName} target too close ({rangeM / 1000f:0.1} km < {s.MinRangeM / 1000f:0.0} km min ballistic range)";
            return false;
        }
        if (rangeM > s.MaxRangeM)
        {
            reason = $"{s.ShortName} target out of range ({rangeM / 1000f:0.1} km > {s.MaxRangeM / 1000f:0.0} km max range)";
            return false;
        }
        reason = "";
        return true;
    }

    public BallisticMissile FireAtTrack(RadarTrack track)
    {
        if (track == null || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return null;
        Vector3 est = TrackFiles.EstimateNow(track);
        return FireInternal(est, track.Echo?.Body as Ship, track);
    }

    public BallisticMissile FireAtShip(Ship target)
    {
        if (target == null || !IsInstanceValid(target) || target.Sunk || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return null;
        return FireInternal(target.GlobalPosition, target, null);
    }

    private BallisticMissile FireInternal(Vector3 targetWorld, Ship targetShip, RadarTrack track)
    {
        if (!Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, CellPrefix) || !Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, Name))
        {
            LastAlert = $"{Settings.ShortName} VLS bank offline (battle damage).";
            return null;
        }
        if (ReadyCount <= 0)
        {
            LastAlert = $"{Settings.ShortName} Winchester (0 cells remaining).";
            return null;
        }
        if (!IsInRange(targetWorld, out _, out string reason))
        {
            LastAlert = reason;
            return null;
        }

        ReadyCount--;
        Vector3 spawnPos = Ship.GlobalPosition + Vector3.Up * 8.5f;
        if (_cells.Count > 0)
        {
            int idx = _nextCell % _cells.Count;
            _nextCell++;
            if (IsInstanceValid(_cells[idx]))
                spawnPos = _cells[idx].GlobalPosition + Vector3.Up * 1.2f;
            if (idx < _lidNames.Count && Ship.Rig != null)
                Ship.Rig.SetCover(_lidNames[idx], 1f);
        }

        var m = new BallisticMissile
        {
            Name = $"{Settings.ShortName}_{Ship.Name}_{TotalCapacity - ReadyCount}",
            Settings = Settings,
            LauncherShip = Ship,
            TargetShip = targetShip,
            CuedTrack = track,
            LaunchSide = Ship.Side,
            Position = spawnPos,
        };
        Node parent = World ?? Ship.GetParent() ?? GetTree()?.CurrentScene;
        parent?.AddChild(m);
        LastAlert = $"Launched {Settings.ShortName} ({ReadyCount}/{TotalCapacity} left).";
        return m;
    }

    public static BallisticVlsLauncher FindOn(Ship ship, string shortNameFilter = null)
    {
        if (ship == null || !IsInstanceValid(ship)) return null;
        foreach (Node ch in ship.GetChildren())
        {
            if (ch is BallisticVlsLauncher bl)
            {
                if (string.IsNullOrEmpty(shortNameFilter) || bl.Settings.ShortName.Contains(shortNameFilter, StringComparison.OrdinalIgnoreCase))
                    return bl;
            }
        }
        return null;
    }
}
