using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using NavalWargame.Ai.Opfor;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Mobility;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;
using NavalWargame.World.Missions;
using NavalWargame.World.Theater;

namespace NavalWargame.Dev.Analysis;

/// <summary>Discrete operational timeline markers captured by <see cref="AarRecorder"/>.</summary>
public enum AarEventKind
{
    FirstDetected,
    WeaponLaunched,
    WeaponHit,
    ShipSunk,
    SiteDamaged,
    UnrepComplete,
    SubWindowSync,
    MineDetonated,
    MineSwept,
    OpforPostureChanged,
    OpforStrikePlanned,
    OpforCounterBattery,
    OpforBdaAssessed,
    MissionEventFired,
    FlashTraffic,
}

/// <summary>
/// After-Action Review (AAR) dual-view replay snapshot containing both complete Ground Truth
/// (God View) and Blue CIC View (<see cref="TrackFiles"/> + <see cref="BearingTrackFiles"/>)
/// plus discrete operational timeline events.
/// </summary>
public sealed class AarReplayData
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        IncludeFields = true,
        WriteIndented = false, // compact JSON for fast replay export/load
        Converters = { new JsonStringEnumConverter() },
    };

    public string ScenarioName = "TheaterSortie";
    public string RecordedUtc = DateTime.UtcNow.ToString("O");
    public float SampleIntervalSec = 2f;
    public List<AarFrame> Frames = new();
    public List<AarEvent> Events = new();

    public sealed class UnitTruth
    {
        public string Name = "";
        public int Side;
        public string Type = "";
        public float X;
        public float Z;
        public float HeadingDeg;
        public float SpeedKn;
        public float DepthM;
        public bool Sunk;
        public float FuelTons;
    }

    public sealed class CicRadarTrack
    {
        public string Name = "";
        public float X;
        public float Z;
        public float ErrorM;
        public int Tq;
        public string State = "";
        public string LastRadar = "";
    }

    public sealed class CicBearingTrack
    {
        public int Number;
        public float BearingDeg;
        public string State = "";
        public string EmitterId = "";
        public float FixX;
        public float FixZ;
    }

    public sealed class AarFrame
    {
        public double TimeSec;
        public List<UnitTruth> GroundTruth = new();
        public List<CicRadarTrack> BlueCicTracks = new();
        public List<CicBearingTrack> BlueCicBearings = new();
    }

    public sealed class AarEvent
    {
        public double TimeSec;
        public AarEventKind Kind;
        public string Summary = "";
        public float X;
        public float Z;
        public int Side;
        /// <summary>True when visible in Blue CIC View; false for Red AI decision markers (God View only).</summary>
        public bool VisibleInCic = true;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static AarReplayData FromJson(string json) =>
        string.IsNullOrWhiteSpace(json) ? new AarReplayData() : JsonSerializer.Deserialize<AarReplayData>(json, JsonOpts) ?? new AarReplayData();
}

/// <summary>
/// Lightweight ring/stream After-Action Review recorder sampling Ground Truth vs. Blue CIC View
/// every <see cref="SampleIntervalSec"/> (default 2 s) and capturing discrete operational events.
/// Exports compact JSON to <c>user://aar_&lt;timestamp&gt;.json</c>.
/// </summary>
public partial class AarRecorder : Node
{
    public static AarRecorder Current { get; private set; }

    public string ScenarioName = "TheaterSortie";
    public float SampleIntervalSec = 2.0f;
    public int MaxFrames = 1800; // 1 hour at 2 s interval
    public bool Recording = true;
    public double SimClockSec { get; private set; }

    public readonly AarReplayData Data = new();

    private float _accum;
    private readonly HashSet<Ship> _sunkReported = new();
    private bool _hooked;
    private OpforDirector _hookedDirector;
    private OpforStrikeCommander _hookedStrike;
    private OpforBdaAndLogistics _hookedBda;
    private MissionDirector _hookedMissionDirector;

    public override void _EnterTree()
    {
        Current = this;
        Data.ScenarioName = ScenarioName;
        Data.SampleIntervalSec = SampleIntervalSec;
        if (!_hooked)
        {
            TrackFiles.Opened += OnTrackOpened;
            Blasts.Occurred += OnBlastOccurred;
            _hooked = true;
        }
        RefreshOpforHooks();
        RefreshMissionHooks();
    }

    public override void _ExitTree()
    {
        if (_hooked)
        {
            TrackFiles.Opened -= OnTrackOpened;
            Blasts.Occurred -= OnBlastOccurred;
            _hooked = false;
        }
        UnhookOpfor();
        UnhookMission();
        if (Current == this) Current = null;
    }

    public static bool IsOpforGodViewOnly(AarEventKind kind) => kind is
        AarEventKind.OpforPostureChanged or
        AarEventKind.OpforStrikePlanned or
        AarEventKind.OpforCounterBattery or
        AarEventKind.OpforBdaAssessed;

    public void RecordEvent(AarEventKind kind, string summary, Vector3 worldPos, int side = 0, bool? visibleInCic = null)
    {
        if (!Recording) return;
        Data.Events.Add(new AarReplayData.AarEvent
        {
            TimeSec = Math.Round(SimClockSec, 2),
            Kind = kind,
            Summary = summary ?? kind.ToString(),
            X = worldPos.X,
            Z = worldPos.Z,
            Side = side,
            VisibleInCic = visibleInCic ?? !IsOpforGodViewOnly(kind),
        });
    }

    /// <summary>Subscribes to live OpFor AI nodes so major Red decisions log as God-View-only AAR markers.</summary>
    public void RefreshOpforHooks()
    {
        var dir = OpforDirector.Current;
        if (_hookedDirector != dir)
        {
            if (_hookedDirector != null && IsInstanceValid(_hookedDirector))
                _hookedDirector.PostureChanged -= OnOpforPostureChanged;
            _hookedDirector = dir;
            if (_hookedDirector != null)
                _hookedDirector.PostureChanged += OnOpforPostureChanged;
        }

        var strike = OpforStrikeCommander.Current;
        if (_hookedStrike != strike)
        {
            if (_hookedStrike != null && IsInstanceValid(_hookedStrike))
            {
                _hookedStrike.StrikePackageScheduled -= OnOpforStrikePlanned;
                _hookedStrike.CounterBatteryScheduled -= OnOpforCounterBattery;
            }
            _hookedStrike = strike;
            if (_hookedStrike != null)
            {
                _hookedStrike.StrikePackageScheduled += OnOpforStrikePlanned;
                _hookedStrike.CounterBatteryScheduled += OnOpforCounterBattery;
            }
        }

        var bda = OpforBdaAndLogistics.Current;
        if (_hookedBda != bda)
        {
            if (_hookedBda != null && IsInstanceValid(_hookedBda))
                _hookedBda.BdaAssessed -= OnOpforBdaAssessed;
            _hookedBda = bda;
            if (_hookedBda != null)
                _hookedBda.BdaAssessed += OnOpforBdaAssessed;
        }
    }

    private void UnhookOpfor()
    {
        if (_hookedDirector != null && IsInstanceValid(_hookedDirector))
            _hookedDirector.PostureChanged -= OnOpforPostureChanged;
        if (_hookedStrike != null && IsInstanceValid(_hookedStrike))
        {
            _hookedStrike.StrikePackageScheduled -= OnOpforStrikePlanned;
            _hookedStrike.CounterBatteryScheduled -= OnOpforCounterBattery;
        }
        if (_hookedBda != null && IsInstanceValid(_hookedBda))
            _hookedBda.BdaAssessed -= OnOpforBdaAssessed;
        _hookedDirector = null;
        _hookedStrike = null;
        _hookedBda = null;
    }

    /// <summary>Subscribes to the live <see cref="MissionDirector"/> so fired ECA rules and CIC Flash Traffic log to AAR.</summary>
    public void RefreshMissionHooks()
    {
        var md = MissionDirector.Current;
        if (_hookedMissionDirector != md)
        {
            UnhookMission();
            _hookedMissionDirector = md;
            if (_hookedMissionDirector != null && IsInstanceValid(_hookedMissionDirector))
            {
                _hookedMissionDirector.EventTriggeredAt += OnMissionEventTriggered;
                _hookedMissionDirector.FlashTrafficReceived += OnFlashTrafficReceived;
            }
        }
    }

    private void UnhookMission()
    {
        if (_hookedMissionDirector != null && IsInstanceValid(_hookedMissionDirector))
        {
            _hookedMissionDirector.EventTriggeredAt -= OnMissionEventTriggered;
            _hookedMissionDirector.FlashTrafficReceived -= OnFlashTrafficReceived;
        }
        _hookedMissionDirector = null;
    }

    private void OnMissionEventTriggered(MissionEvent ev, Vector3 pos)
    {
        string label = !string.IsNullOrWhiteSpace(ev?.Name) ? ev.Name : (ev?.Id ?? "MissionEvent");
        RecordEvent(
            AarEventKind.MissionEventFired,
            $"Mission event '{label}' ({ev?.Trigger?.Kind})",
            pos,
            side: -1,
            visibleInCic: false);
    }

    private void OnFlashTrafficReceived(MissionDirector.FlashTrafficMessage msg)
    {
        if (msg == null) return;
        string sev = msg.Severity.ToString().ToUpperInvariant();
        RecordEvent(
            AarEventKind.FlashTraffic,
            $"{sev} // {msg.Headline}: {msg.Body}",
            msg.WorldPosition,
            side: 0,
            visibleInCic: true);
    }

    private void OnOpforPostureChanged(OpforPosture from, OpforPosture to, string reason)
    {
        var pos = _hookedDirector?.PriorityTarget?.EstimatedPosition ?? Vector3.Zero;
        RecordEvent(AarEventKind.OpforPostureChanged, $"Red posture {from} -> {to}: {reason}", pos, OpforRules.Load().RedSide, visibleInCic: false);
    }

    private void OnOpforStrikePlanned(Weapons.Strike.TotStrikePackage pkg, OpforContact target)
    {
        var pos = target?.EstimatedPosition ?? pkg?.FallbackTargetPoint ?? Vector3.Zero;
        RecordEvent(AarEventKind.OpforStrikePlanned,
            $"Red planned {pkg?.MissionLabel} ({pkg?.Orders.Count ?? 0} orders) vs {target?.TrackLabel}/{target?.EstimatedClass}",
            pos, OpforRules.Load().RedSide, visibleInCic: false);
    }

    private void OnOpforCounterBattery(Weapons.Strike.TotStrikePackage pkg, OpforContact contact, Vector3 padCoords)
    {
        RecordEvent(AarEventKind.OpforCounterBattery,
            $"Red counter-battery {pkg?.MissionLabel} on pad ({padCoords.X:0}, {padCoords.Z:0}) from {contact?.TrackLabel}",
            padCoords, OpforRules.Load().RedSide, visibleInCic: false);
    }

    private void OnOpforBdaAssessed(BdaRecord rec)
    {
        RecordEvent(AarEventKind.OpforBdaAssessed,
            $"Red BDA {rec?.TrackLabel}: {rec?.Assessment} ({rec?.Reason})",
            Vector3.Zero, OpforRules.Load().RedSide, visibleInCic: false);
    }

    public void CaptureFrameNow()
    {
        var frame = new AarReplayData.AarFrame { TimeSec = Math.Round(SimClockSec, 2) };

        // 1. Ground Truth (God View): all ships, submarines, and fixed radar sites
        foreach (var ship in Ship.All)
        {
            if (ship == null || !IsInstanceValid(ship)) continue;
            if (ship.Sunk && _sunkReported.Add(ship))
                RecordEvent(AarEventKind.ShipSunk, $"{ship.Name} sunk", ship.GlobalPosition, ship.Side);

            frame.GroundTruth.Add(new AarReplayData.UnitTruth
            {
                Name = ship.Name,
                Side = ship.Side,
                Type = ship.GetType().Name,
                X = ship.GlobalPosition.X,
                Z = ship.GlobalPosition.Z,
                HeadingDeg = ship.CurrentHeadingDeg,
                SpeedKn = ship.Speed / MobilitySettings.Knot,
                DepthM = ship is Submarine sub ? sub.CurrentDepthMeters : 0f,
                Sunk = ship.Sunk,
                FuelTons = ship.Fuel?.FuelTons ?? 0f,
            });
        }

        foreach (var fr in FixedRadarSite.All)
        {
            if (fr == null || !IsInstanceValid(fr) || fr.Site == null) continue;
            frame.GroundTruth.Add(new AarReplayData.UnitTruth
            {
                Name = fr.Site.Name,
                Side = fr.Side,
                Type = "FixedRadarSite",
                X = fr.Site.Pos.X,
                Z = fr.Site.Pos.Y,
                Sunk = !fr.IsOperational,
            });
        }

        // 2. Blue CIC View: TrackFiles (Side 0) + BearingTrackFiles (Side 0)
        foreach (var tr in TrackFiles.Of(0))
        {
            if (tr == null) continue;
            frame.BlueCicTracks.Add(new AarReplayData.CicRadarTrack
            {
                Name = tr.Name,
                X = tr.Position.X,
                Z = tr.Position.Z,
                ErrorM = tr.Error,
                Tq = tr.TrackQuality,
                State = tr.State.ToString(),
                LastRadar = tr.LastRadar ?? "",
            });
        }

        foreach (var bt in BearingTrackFiles.Of(0))
        {
            if (bt == null) continue;
            frame.BlueCicBearings.Add(new AarReplayData.CicBearingTrack
            {
                Number = bt.Number,
                BearingDeg = bt.LatestBearingDeg,
                State = bt.State.ToString(),
                EmitterId = bt.EmitterId ?? "",
                FixX = bt.HasFix ? bt.FixPosition.X : 0f,
                FixZ = bt.HasFix ? bt.FixPosition.Z : 0f,
            });
        }

        Data.Frames.Add(frame);
        if (MaxFrames > 0 && Data.Frames.Count > MaxFrames)
            Data.Frames.RemoveAt(0);
    }

    public override void _Process(double delta)
    {
        if (!Recording || delta <= 0.0) return;
        RefreshOpforHooks();
        RefreshMissionHooks();
        SimClockSec += delta;
        _accum += (float)delta;
        if (_accum >= Mathf.Max(SampleIntervalSec, 0.25f))
        {
            _accum -= Mathf.Max(SampleIntervalSec, 0.25f);
            CaptureFrameNow();
        }
    }

    /// <summary>Exports compact AAR JSON to <paramref name="userPath"/> (defaults to <c>user://aar_&lt;timestamp&gt;.json</c>).</summary>
    public string ExportToFile(string userPath = null)
    {
        string path = string.IsNullOrEmpty(userPath)
            ? $"user://aar_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json"
            : userPath;
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (f == null) return "";
        f.StoreString(Data.ToJson());
        return path;
    }

    private void OnTrackOpened(RadarTrack tr)
    {
        if (tr != null && tr.Side == 0)
            RecordEvent(AarEventKind.FirstDetected, $"Blue detected {tr.Name} ({tr.LastRadar})", tr.Position, 0);
    }

    private void OnBlastOccurred(Blasts.Blast b)
    {
        float units = b.Warhead != null ? b.Warhead.ExplosionUnits : b.Size;
        RecordEvent(AarEventKind.WeaponHit, $"Detonation ({units:0.0} blast units)", b.At, -1);
    }
}
