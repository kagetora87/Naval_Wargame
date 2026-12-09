using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Sensors.Sonar;

/// <summary>
/// Sonar receiver/emitter attached to a submarine or ASW surface ship.
/// Tracks towed-array turn stabilization, evaluates dynamic oceanography sonar equations against
/// <see cref="SonarEcho.All"/>, and reports active detections into <see cref="TrackFiles"/> and
/// passive detections into either <see cref="TrackFiles"/> or <see cref="BearingTrackFiles"/>
/// (when <see cref="SonarRules.PassiveSonarBearingOnly"/> is enabled).
/// </summary>
public partial class SonarSensor : Node
{
    public Ship OwnerShip;
    public string SettingsPath = "res://sensors/sonar/sets/virginia_bqq10.tres";
    public bool PassiveEnabled = true;
    public bool ActiveEnabled = false;
    public int Scans { get; private set; }
    public int LastContacts { get; private set; }
    /// <summary>Towed-array alignment quality (0..1); degrades during turns or above TowedArrayMaxSpeedKn and settles over TowedArraySettleSeconds.</summary>
    public float TowedArrayStability01 { get; private set; } = 1f;
    /// <summary>Last measured yaw rate (deg/s) used for towed-array stabilization.</summary>
    public float LastYawRateDegPerSec { get; private set; }
    /// <summary>Last computed local shipping ambient noise penalty (dB).</summary>
    public float LastShippingNoiseDb { get; private set; }

    private SonarSettings _settings;
    private string _loadedPath;
    private float _timer;
    private float _prevHeadingDeg;
    private bool _hasPrevHeading;
    private readonly RandomNumberGenerator _rng = new();

    /// <summary>Optional deterministic RNG seed (used by headless selftests).</summary>
    public void SeedRng(ulong seed) => _rng.Seed = seed;

    public SonarSettings Settings
    {
        get
        {
            if (SettingsPath != _loadedPath || _settings == null)
            {
                _loadedPath = SettingsPath;
                _settings = SonarSettings.Load(SettingsPath);
            }
            return _settings;
        }
    }

    /// <summary>True when active sonar is enabled, fitted, and permitted by standing EMCON.</summary>
    public bool ActiveWorking
    {
        get
        {
            if (!ActiveEnabled || !Settings.HasActive) return false;
            if (OwnerShip == null || !IsInstanceValid(OwnerShip) || OwnerShip.Sunk) return false;
            if (!Ships.Hulls.ShipSystemEffects.IsSonarUp(OwnerShip)) return false;
            var emcon = EmconController.Resolve(OwnerShip);
            return emcon == null || emcon.AllowsActiveSonar();
        }
    }

    public override void _Ready()
    {
        _rng.Randomize();
        _timer = _rng.RandfRange(0.2f, 1.2f);
        TowedArrayStability01 = Settings.HasTowedArray ? 1f : 0f;
        if (OwnerShip != null && IsInstanceValid(OwnerShip))
        {
            _prevHeadingDeg = OwnerShip.CurrentHeadingDeg;
            _hasPrevHeading = true;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (OwnerShip == null || !IsInstanceValid(OwnerShip) || OwnerShip.Sunk) return;
        float dt = (float)delta;
        if (dt <= 1e-5f) return;

        float curHdg = OwnerShip.CurrentHeadingDeg;
        if (_hasPrevHeading)
        {
            float dHdg = Mathf.PosMod(curHdg - _prevHeadingDeg + 180f, 360f) - 180f;
            LastYawRateDegPerSec = Mathf.Abs(dHdg) / dt;
        }
        else
        {
            LastYawRateDegPerSec = 0f;
        }
        _prevHeadingDeg = curHdg;
        _hasPrevHeading = true;

        float ownKn = OwnerShip.Speed / 0.514444f;
        TowedArrayStability01 = Settings.HasTowedArray
            ? SonarModel.StepTowedArrayStability(TowedArrayStability01, LastYawRateDegPerSec, ownKn, dt, SonarRules.Load())
            : 0f;
    }

    public override void _Process(double delta)
    {
        BearingTrackFiles.Tick(delta);
        if (OwnerShip == null || !IsInstanceValid(OwnerShip) || OwnerShip.Sunk) return;

        float dt = (float)delta;
        var s = Settings;

        bool activeNow = ActiveWorking;
        // Propagate active-pinging state onto owner's SonarEcho for realistic counter-detection!
        var ownEcho = OwnerShip.GetNodeOrNull<SonarEcho>("SonarEcho");
        if (ownEcho != null) ownEcho.ActivePinging = activeNow;

        if (!PassiveEnabled && !activeNow) return;
        _timer -= dt;
        if (_timer > 0f) return;

        _timer = Mathf.Max(s.ScanPeriod, 0.5f);
        Scans++;
        ScanOnce(s);
    }

    public void ScanOnce(SonarSettings s = null)
    {
        s ??= Settings;
        if (OwnerShip == null || !IsInstanceValid(OwnerShip) || OwnerShip.Sunk) return;
        if (!Ships.Hulls.ShipSystemEffects.IsSonarUp(OwnerShip)) return;
        bool activeNow = ActiveWorking;
        if (!PassiveEnabled && !activeNow) return;
        var rules = SonarRules.Load();
        float ownDepth = OwnerShip is Submarine ownSub ? ownSub.CurrentDepthMeters : 5f;
        float ownKn = OwnerShip.Speed / 0.514444f;
        Vector3 ownPos = OwnerShip.GlobalPosition;
        Vector3 ownFwd = OwnerShip.Forward;
        int seaState = Conditions.SeaState;
        float baseAmb = rules.AmbientNoiseDb + seaState * rules.SeaStateNoiseDbPerStep;
        float shippingDb = SonarModel.ShippingNoisePenaltyDb(ownPos, OwnerShip, baseAmb, rules);
        LastShippingNoiseDb = shippingDb;
        float waterDepthM = SonarModel.WaterDepthAt(ownPos);
        int hits = 0;

        foreach (var echo in SonarEcho.All)
        {
            if (echo == null || !IsInstanceValid(echo) || echo.Body == null || !IsInstanceValid(echo.Body)) continue;
            if (echo.Body == OwnerShip || echo.Body.Sunk || echo.Body.Side == OwnerShip.Side) continue;

            var res = SonarModel.Evaluate(
                ownPos, ownDepth, ownFwd, ownKn, activeNow, s,
                echo.Body.GlobalPosition, echo.DepthMeters, echo.Body.Forward,
                echo.RadiatedNoiseDb(rules), echo.BaseTargetStrengthDb, echo.ActivePinging,
                rules, TowedArrayStability01, seaState, shippingDb, waterDepthM);

            if (!res.Detected) continue;
            hits++;

            bool bufferDeepSub = !res.ActiveHit && OwnerShip is Submarine subOwner && Ships.Wsm.SubmarineComms.ShouldBufferOutgoing(subOwner);

            // Opt-in Dark Ocean mode: passive-only detections emit LOB cuts into BearingTrackFiles without leaking range into TrackFiles
            if (rules.PassiveSonarBearingOnly && !res.ActiveHit)
            {
                float trueBrg = EmconRules.BearingDeg(ownPos, echo.Body.GlobalPosition);
                float noisyBrg = Mathf.PosMod(trueBrg + _rng.Randfn(0f, res.BearingErrorDeg), 360f);
                var cut = new LobCut(OwnerShip, ownPos, noisyBrg, res.BearingErrorDeg, BearingTrackFiles.Now, LobSource.PassiveSonar);
                if (bufferDeepSub)
                    ((Submarine)OwnerShip).Comms.BufferContactReport(echo.Body, null, default, echo.Body.GlobalPosition, 0f, s.ShortName, isBearingOnly: true, lobCut: cut, signalExcessDb: res.SignalExcessDb);
                else
                    BearingTrackFiles.ReportCut(OwnerShip.Side, echo.Body, in cut, res.SignalExcessDb, "", EmitterBand.SearchRadar, s.ShortName);
                continue;
            }

            // Report into TrackFiles via the target's RadarEcho node (every Ship & Submarine has one)
            var rEcho = echo.Body.GetNodeOrNull<RadarEcho>("RadarEcho");
            if (rEcho == null) continue;

            // Passive sonar has larger range uncertainty than active ping
            float posErr = res.ActiveHit
                ? Mathf.Clamp(res.RangeMeters * 0.015f, 15f, 220f)
                : Mathf.Clamp(res.RangeMeters * Mathf.DegToRad(res.BearingErrorDeg) * 0.65f, 40f, 1400f);
            float ang = _rng.Randf() * Mathf.Tau;
            Vector3 reportedPos = echo.Body.GlobalPosition + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (posErr * 0.35f);

            var ret = new RadarReturn
            {
                Db = Mathf.Clamp(res.SignalExcessDb + 8f, 4f, 40f),
                Range = res.RangeMeters,
                CrossSection = echo.IsSubmarine ? 180f : 600f,
                Blocked = "",
            };
            string tag = res.ActiveHit ? $"{s.ShortName} ACT" : res.CounterDetected ? $"{s.ShortName} INT" : $"{s.ShortName} PAS";
            if (bufferDeepSub)
                ((Submarine)OwnerShip).Comms.BufferContactReport(echo.Body, rEcho, ret, reportedPos, posErr, tag);
            else
                TrackFiles.Report(OwnerShip.Side, rEcho, ret, reportedPos, posErr, tag, OwnerShip);
        }
        LastContacts = hits;
    }
}
