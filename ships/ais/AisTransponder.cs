using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Ships.Ais;

/// <summary>AIS transponder operating mode.</summary>
public enum AisMode
{
    /// <summary>Broadcasts true civilian MMSI, vessel type, position, heading, and speed over VHF.</summary>
    Normal,
    /// <summary>Transponder switched off — no AIS broadcast.</summary>
    Dark,
    /// <summary>Enemy warship broadcasts a fabricated civilian merchant/fishing MMSI and profile.</summary>
    Spoofing,
}

/// <summary>Self-reported AIS vessel category.</summary>
public enum AisVesselType
{
    Merchant,
    Fishing,
    Tanker,
    Warship,
}

/// <summary>
/// Maritime VHF Automatic Identification System (AIS) transponder component attached to neutral shipping
/// (and optionally to enemy warships running <see cref="AisMode.Spoofing"/>).
/// Feeds <see cref="PidLedger"/> with <see cref="PidSource.AisCivilian"/> and flags
/// <see cref="PidSource.AisMismatch"/> when observed speed exceeds <see cref="AisSettings.MaxCivilianSpeedKn"/>
/// or when ESM detects a military emitter on the same contact.
/// </summary>
public partial class AisTransponder : Node
{
    public static readonly List<AisTransponder> All = new();

    public Ship OwnerShip;
    public AisMode Mode = AisMode.Normal;
    public AisVesselType VesselType = AisVesselType.Merchant;
    public string Mmsi = "366000001";
    public string VesselName = "MV PACIFIC TRADER";

    private float _timer;
    private readonly RandomNumberGenerator _rng = new();

    public bool IsCivilianClaim => VesselType is AisVesselType.Merchant or AisVesselType.Fishing or AisVesselType.Tanker;
    public bool IsTransmitting => Mode != AisMode.Dark && OwnerShip != null && IsInstanceValid(OwnerShip) && !OwnerShip.Sunk;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
    }

    public override void _Ready()
    {
        _rng.Randomize();
        OwnerShip ??= GetParent() as Ship;
        _timer = _rng.RandfRange(0.2f, 1.0f);
    }

    public override void _Process(double delta)
    {
        if (!IsTransmitting) return;
        float dt = (float)delta;
        if (dt <= 0f) return;

        _timer -= dt;
        if (_timer > 0f) return;

        var s = AisSettings.Load();
        _timer = Mathf.Max(s.BroadcastPeriodSec, 0.5f);
        BroadcastOnce(s);
    }

    /// <summary>True when <paramref name="receiver"/> can receive this ship's VHF AIS broadcast.</summary>
    public bool CanBeReceivedBy(Ship receiver, AisSettings s = null)
    {
        if (!IsTransmitting || receiver == null || !IsInstanceValid(receiver) || receiver.Sunk || receiver == OwnerShip)
            return false;
        s ??= AisSettings.Load();

        Vector3 a = receiver.GlobalPosition;
        Vector3 b = OwnerShip.GlobalPosition;
        float dist = new Vector2(a.X - b.X, a.Z - b.Z).Length();
        if (dist > s.VhfRangeKm * 1000f) return false;

        var vis = VisionRules.Load();
        float ha = Mathf.Max(receiver.GlobalPosition.Y + s.DefaultAntennaHeightM, s.DefaultAntennaHeightM);
        float hb = Mathf.Max(OwnerShip.GlobalPosition.Y + s.DefaultAntennaHeightM, s.DefaultAntennaHeightM);
        if (s.RespectVhfHorizon && dist > vis.Horizon(ha, hb, SightBy.Radar))
            return false;

        if (vis.LandBlocks && Sight.LandBetween(vis, receiver, a, ha, b, hb))
            return false;

        return true;
    }

    /// <summary>Broadcasts one AIS report to all listening sides within VHF range and updates their <see cref="PidLedger"/>.</summary>
    public void BroadcastOnce(AisSettings s = null)
    {
        if (!IsTransmitting) return;
        s ??= AisSettings.Load();

        // Collect distinct listening sides that have at least one ship within VHF reception range
        var heardSides = new HashSet<int>();
        var ships = Ship.All;
        for (int i = 0; i < ships.Count; i++)
        {
            var rx = ships[i];
            if (rx == null || !IsInstanceValid(rx) || rx.Sunk || rx == OwnerShip) continue;
            if (rx.Side == VisionRules.NeutralSide || rx.Side == OwnerShip.Side) continue;
            if (heardSides.Contains(rx.Side)) continue;
            if (CanBeReceivedBy(rx, s))
                heardSides.Add(rx.Side);
        }

        if (heardSides.Count == 0) return;

        float trueSpeedKn = OwnerShip.Speed / 0.514444f;
        foreach (int side in heardSides)
        {
            var track = TrackFiles.Find(side, OwnerShip);
            PidLedger.SetAisMetadata(side, OwnerShip, Mmsi, VesselName, VesselType);

            if (IsCivilianClaim)
            {
                PidLedger.AddEvidence(side, OwnerShip, PidSource.AisCivilian, track);

                // Speed anomaly check: use stabilized track speed once firm, or actual kinematics (avoids initial noisy 2-hit radar velocity spikes)
                bool stableTrackVel = track != null && track.State == TrackState.Firm && track.Hits >= 8 && track.Velocity.LengthSquared() > 0.25f;
                float obsSpeedKn = stableTrackVel
                    ? new Vector2(track.Velocity.X, track.Velocity.Z).Length() / 0.514444f
                    : trueSpeedKn;
                if (obsSpeedKn > s.MaxCivilianSpeedKn && trueSpeedKn > s.MaxCivilianSpeedKn * 0.85f)
                    PidLedger.AddEvidence(side, OwnerShip, PidSource.AisMismatch, track);

                // Cross-check against ESM: civilian AIS + military emitter = spoofing mismatch!
                var bt = BearingTrackFiles.Find(side, OwnerShip);
                if (bt != null && bt.EmitterClass is EmitterClass.MilitarySearch or EmitterClass.FireControl or EmitterClass.Jammer)
                {
                    PidLedger.AddEvidence(side, OwnerShip, PidSource.EsmMilitaryEmitter | PidSource.AisMismatch, track);
                }
            }
            else if (VesselType == AisVesselType.Warship)
            {
                PidLedger.AddEvidence(side, OwnerShip, PidSource.AcousticWarshipSignature, track);
            }
        }
    }
}
