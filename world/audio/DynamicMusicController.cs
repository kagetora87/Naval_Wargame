using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Aam;
using NavalWargame.Weapons.Sm6;
using NavalWargame.Weapons.Torpedo;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Audio;

public enum MusicState
{
    None,
    MainMenu,
    Calm,
    PatrolTense,
    ContactSkirmish,
    Battle,
    MajorVictory,
    MinorVictory,
    MinorDefeat,
    MajorDefeat,
}

public enum MusicAppContext
{
    MainMenu,
    Editor,
    Gameplay,
}

/// <summary>
/// Manages adaptive naval soundtrack playback across Main Menu, Calm Watch, Tense Patrol,
/// Initial Contact / Small Skirmish, Full Battle, and one-shot Victory/Defeat debrief cues.
/// Uses a dual-deck A/B equal-power crossfader, per-tier non-repeating shuffle queues,
/// combat hysteresis so intensity never ping-pongs, and safely no-ops in headless runs.
/// </summary>
public partial class DynamicMusicController : Node
{
    public static DynamicMusicController Current { get; private set; }

    public MusicState ActiveState { get; private set; } = MusicState.None;
    public string ActiveTrackPath { get; private set; } = "";

    private AudioStreamPlayer _deckA;
    private AudioStreamPlayer _deckB;
    private bool _activeIsA = true;

    private float _fadeProgress = 1f;
    private float _fadeDuration = 3.5f;
    private float _userVolume = 0.70f;
    private bool _volumesDirty = true;
    private int _loadGeneration = 0;
    private float _ambientGapTimer = 0f;
    private bool _waitingForNextTrack = false;
    private bool _oneShotFinished = false;

    private MusicAppContext _appContext = MusicAppContext.MainMenu;
    private MusicState? _forcedOutcome;
    private bool _outcomeLatched = false;

    private float _evalTimer = 0f;
    private float _battleHoldTimer = 0f;
    private float _contactHoldTimer = 0f;
    private float _simElapsed = 0f;

    // Rolling 12-second event timestamps for launches and blasts
    private readonly Queue<float> _recentLaunches = new();
    private readonly Queue<float> _recentBlasts = new();
    private const float EventWindowSec = 12f;

    // Non-repeating shuffle state per tier
    private readonly Dictionary<MusicState, List<string>> _shuffleBags = new();
    private readonly Dictionary<MusicState, string> _lastTrackByState = new();
    private readonly Dictionary<string, AudioStream> _streamCache = new();
    private readonly Random _rng = new();

    public override void _EnterTree()
    {
        Current = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
        Missile.AnyLaunched -= OnMissileLaunched;
        Blasts.Occurred -= OnBlastOccurred;
    }

    public override void _Ready()
    {
        if (IsHeadless()) return;

        _deckA = CreateDeck("MusicDeckA");
        _deckB = CreateDeck("MusicDeckB");
        _deckA.Finished += () => OnDeckFinished(isA: true);
        _deckB.Finished += () => OnDeckFinished(isA: false);

        Missile.AnyLaunched += OnMissileLaunched;
        Blasts.Occurred += OnBlastOccurred;

        TransitionToState(_appContext == MusicAppContext.MainMenu ? MusicState.MainMenu : MusicState.Calm, immediateFade: 1.5f);
    }

    private AudioStreamPlayer CreateDeck(string name)
    {
        var p = new AudioStreamPlayer
        {
            Name = name,
            VolumeDb = -80f,
            Bus = "Master",
            ProcessMode = ProcessModeEnum.Always,
        };
        AddChild(p);
        return p;
    }

    /// <summary>Updates the high-level app context (MainMenu, Editor, or Gameplay).</summary>
    public void SetAppContext(MusicAppContext context)
    {
        bool changed = _appContext != context;
        _appContext = context;
        if (!changed) return;

        // Leaving gameplay clears any latched outcome or combat hold timers
        _forcedOutcome = null;
        _outcomeLatched = false;
        _battleHoldTimer = 0f;
        _contactHoldTimer = 0f;
        _recentLaunches.Clear();
        _recentBlasts.Clear();

        if (IsHeadless() || _deckA == null) return;

        switch (context)
        {
            case MusicAppContext.MainMenu:
                TransitionToState(MusicState.MainMenu);
                break;
            case MusicAppContext.Editor:
                TransitionToState(MusicState.Calm);
                break;
            case MusicAppContext.Gameplay:
                EvaluateGameplayState(forceImmediate: true);
                break;
        }
    }

    /// <summary>Sets the user's Music Volume slider value (0..1 linear).</summary>
    public void SetUserVolume(float linear01)
    {
        float clamped = Mathf.Clamp(linear01, 0f, 1f);
        if (Mathf.IsEqualApprox(_userVolume, clamped)) return;
        _userVolume = clamped;
        _volumesDirty = true;
        UpdateDeckVolumes();
    }

    /// <summary>Explicitly triggers a one-shot Victory/Defeat debrief cue.</summary>
    public void PlayOutcome(MusicState outcomeState)
    {
        if (!IsOutcomeState(outcomeState)) return;
        _forcedOutcome = outcomeState;
        _outcomeLatched = true;
        if (IsHeadless() || _deckA == null) return;
        TransitionToState(outcomeState, immediateFade: 2.0f);
    }

    /// <summary>Clears any latched outcome cue (e.g., when starting a fresh scenario).</summary>
    public void ResetScenarioState()
    {
        _forcedOutcome = null;
        _outcomeLatched = false;
        _battleHoldTimer = 0f;
        _contactHoldTimer = 0f;
        _recentLaunches.Clear();
        _recentBlasts.Clear();
        if (!IsHeadless() && _deckA != null && _appContext == MusicAppContext.Gameplay)
            EvaluateGameplayState(forceImmediate: true);
    }

    private void OnMissileLaunched(Missile m)
    {
        _recentLaunches.Enqueue(_simElapsed);
    }

    private void OnBlastOccurred(Blasts.Blast b)
    {
        _recentBlasts.Enqueue(_simElapsed);
    }

    public override void _Process(double delta)
    {
        if (IsHeadless() || _deckA == null) return;

        float dt = (float)delta;
        _simElapsed += dt;

        // Prune rolling combat event window
        while (_recentLaunches.Count > 0 && _simElapsed - _recentLaunches.Peek() > EventWindowSec)
            _recentLaunches.Dequeue();
        while (_recentBlasts.Count > 0 && _simElapsed - _recentBlasts.Peek() > EventWindowSec)
            _recentBlasts.Dequeue();

        if (_battleHoldTimer > 0f) _battleHoldTimer = Mathf.Max(0f, _battleHoldTimer - dt);
        if (_contactHoldTimer > 0f) _contactHoldTimer = Mathf.Max(0f, _contactHoldTimer - dt);

        // Advance active A/B crossfade (only touch AudioServer when fading or volume changed)
        if (_fadeProgress < 1f)
        {
            _fadeProgress = Mathf.Min(1f, _fadeProgress + dt / Mathf.Max(_fadeDuration, 0.05f));
            _volumesDirty = true;
            UpdateDeckVolumes();
            if (_fadeProgress >= 1f)
            {
                var inactive = _activeIsA ? _deckB : _deckA;
                if (inactive.Playing) inactive.Stop();
            }
        }
        else if (_volumesDirty)
        {
            UpdateDeckVolumes();
        }

        // Advance quiet ambient breath gap between consecutive Calm / Patrol tracks
        if (_waitingForNextTrack && !_oneShotFinished)
        {
            _ambientGapTimer -= dt;
            if (_ambientGapTimer <= 0f)
            {
                _waitingForNextTrack = false;
                PlayNextTrackForState(ActiveState, MusicSettings.Load().CrossfadeSec);
            }
        }

        // Periodically evaluate gameplay tactical state
        if (_appContext == MusicAppContext.Gameplay)
        {
            _evalTimer -= dt;
            if (_evalTimer <= 0f)
            {
                _evalTimer = 0.35f;
                EvaluateGameplayState(forceImmediate: false);
            }
        }
    }

    private void EvaluateGameplayState(bool forceImmediate)
    {
        var s = MusicSettings.Load();

        // 1. Outcome debrief takes top priority once a mission concludes
        if (_forcedOutcome.HasValue)
        {
            if (ActiveState != _forcedOutcome.Value)
                TransitionToState(_forcedOutcome.Value, immediateFade: 2.0f);
            return;
        }

        var runtime = ScenarioRuntime.Current;
        if (runtime != null && IsInstanceValid(runtime) && runtime.Objectives != null)
        {
            var res = runtime.Objectives.Result;
            if (res != MissionResult.Pending)
            {
                if (!_outcomeLatched)
                {
                    _outcomeLatched = true;
                    MusicState outcome = ClassifyOutcome(runtime, res);
                    TransitionToState(outcome, immediateFade: 2.0f);
                }
                return;
            }
        }

        // 2. Count active weapons in flight and recent launches/blasts
        int activeWeapons =
            ThreatPicture.InFlight.Count
            + AamMissile.All.Count
            + Sm6Missile.All.Count
            + Torpedo.All.Count;
        int recentLaunches = _recentLaunches.Count;
        int recentBlasts = _recentBlasts.Count;

        bool isHeavyBattle =
            activeWeapons >= s.BattleActiveWeaponsThreshold
            || recentLaunches >= s.BattleRecentLaunchesThreshold
            || recentBlasts >= s.BattleRecentBlastsThreshold;

        if (isHeavyBattle)
        {
            _battleHoldTimer = s.BattleHoldSec;
            _contactHoldTimer = s.ContactHoldSec;
        }

        // 3. Check firm radar contacts & small-unit skirmish shots
        int playerSide = VisionRules.Load().PlayerSide;
        bool hasFirmHostileContact = false;
        bool hasTentativeContact = false;
        var tracks = TrackFiles.Of(playerSide);
        for (int i = 0; i < tracks.Count; i++)
        {
            var t = tracks[i];
            if (t == null) continue;
            // Ignore tracks on friendly or neutral civilian ships
            if (t.Echo?.Ship != null && (t.Echo.Ship.Side == playerSide || t.Echo.Ship.Side == VisionRules.NeutralSide)) continue;
            if (t.Live) hasFirmHostileContact = true;
            else hasTentativeContact = true;
        }

        bool isContactOrSkirmish =
            hasFirmHostileContact
            || activeWeapons >= 1
            || recentLaunches >= 1
            || recentBlasts >= 1;

        if (isContactOrSkirmish)
            _contactHoldTimer = s.ContactHoldSec;

        // 4. Determine target tier with hysteresis
        MusicState desired;
        if (_battleHoldTimer > 0f)
        {
            desired = MusicState.Battle;
        }
        else if (_contactHoldTimer > 0f)
        {
            desired = MusicState.ContactSkirmish;
        }
        else if (hasTentativeContact || HasEsmOrProximityTension(playerSide, s.TenseProximityRangeM))
        {
            desired = MusicState.PatrolTense;
        }
        else
        {
            desired = MusicState.Calm;
        }

        if (desired != ActiveState || (forceImmediate && ActiveState == MusicState.None))
        {
            bool escalating = IntensityRank(desired) > IntensityRank(ActiveState);
            float xfade = escalating ? s.EscalationCrossfadeSec : s.CrossfadeSec;
            TransitionToState(desired, immediateFade: xfade);
        }
    }

    private static bool HasEsmOrProximityTension(int playerSide, float rangeM)
    {
        if (BearingTrackFiles.Of(playerSide).Count > 0) return true;

        float rangeSq = rangeM * rangeM;
        var ships = Ship.All;
        for (int i = 0; i < ships.Count; i++)
        {
            var friendly = ships[i];
            if (friendly == null || !IsInstanceValid(friendly) || friendly.Side != playerSide) continue;
            Vector3 fp = friendly.GlobalPosition;
            for (int j = 0; j < ships.Count; j++)
            {
                var other = ships[j];
                if (other == null || !IsInstanceValid(other) || other.Side == playerSide || other.Side == VisionRules.NeutralSide) continue;
                if (fp.DistanceSquaredTo(other.GlobalPosition) <= rangeSq)
                    return true;
            }
        }
        return false;
    }

    private static MusicState ClassifyOutcome(ScenarioRuntime runtime, MissionResult res)
    {
        int playerSide = VisionRules.Load().PlayerSide;
        int totalFriendly = 0;
        int lostFriendly = 0;
        var units = runtime.TrackedUnits;
        for (int i = 0; i < units.Count; i++)
        {
            var u = units[i];
            if (u == null || u.Side != playerSide) continue;
            totalFriendly++;
            if (!u.IsAlive) lostFriendly++;
        }
        float lossRatio = totalFriendly > 0 ? (float)lostFriendly / totalFriendly : 0f;

        if (res == MissionResult.Victory)
            return lossRatio >= 0.35f ? MusicState.MinorVictory : MusicState.MajorVictory;

        if (res == MissionResult.Partial)
            return MusicState.MinorVictory;

        // Defeat: major if zero objectives completed or heavy friendly losses
        int completed = 0;
        if (runtime.Objectives?.States != null)
        {
            foreach (var st in runtime.Objectives.States)
                if (st.Status == ObjectiveStatus.Completed) completed++;
        }
        return (completed == 0 || lossRatio >= 0.50f) ? MusicState.MajorDefeat : MusicState.MinorDefeat;
    }

    private void TransitionToState(MusicState next, float? immediateFade = null)
    {
        if (next == MusicState.None) return;
        var s = MusicSettings.Load();
        ActiveState = next;
        _waitingForNextTrack = false;
        _oneShotFinished = false;
        PlayNextTrackForState(next, immediateFade ?? s.CrossfadeSec);
    }

    private void PlayNextTrackForState(MusicState state, float fadeSec)
    {
        string path = PickTrack(state);
        if (string.IsNullOrEmpty(path)) return;

        // Fast path: already cached in memory
        if (_streamCache.TryGetValue(path, out var cached) && cached != null)
        {
            StartStreamOnNextDeck(path, cached, fadeSec);
            return;
        }

        // Load MP3 bytes off the main thread so disk I/O never stalls audio or frame rendering
        int gen = ++_loadGeneration;
        if (!ResourceLoader.Exists(path) && path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) && Godot.FileAccess.FileExists(path))
        {
            string globalPath = ProjectSettings.GlobalizePath(path);
            _ = Task.Run(() =>
            {
                try
                {
                    byte[] bytes = System.IO.File.ReadAllBytes(globalPath);
                    if (bytes == null || bytes.Length == 0) return;
                    var stream = new AudioStreamMP3 { Data = bytes, Loop = false };
                    Callable.From(() =>
                    {
                        if (!IsInstanceValid(this) || gen != _loadGeneration) return;
                        _streamCache[path] = stream;
                        StartStreamOnNextDeck(path, stream, fadeSec);
                    }).CallDeferred();
                }
                catch (Exception ex)
                {
                    Callable.From(() => GD.PushWarning($"[DynamicMusic] Failed async load {path}: {ex.Message}")).CallDeferred();
                }
            });
            return;
        }

        var loaded = LoadAudioStreamSync(path);
        if (loaded == null)
        {
            GD.PushWarning($"[DynamicMusic] Could not load audio stream: {path}");
            return;
        }
        StartStreamOnNextDeck(path, loaded, fadeSec);
    }

    private void StartStreamOnNextDeck(string path, AudioStream stream, float fadeSec)
    {
        if (stream == null || _deckA == null || _deckB == null) return;

        // Disable stream-level auto-loop so Finished fires cleanly and we can rotate tracks (or stop one-shots)
        if (stream is AudioStreamMP3 mp3) mp3.Loop = false;
        else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = false;

        _activeIsA = !_activeIsA;
        var nextDeck = _activeIsA ? _deckA : _deckB;
        nextDeck.Stream = stream;
        nextDeck.VolumeDb = -80f;
        nextDeck.Play();

        ActiveTrackPath = path;
        _fadeDuration = Mathf.Max(fadeSec, 0.1f);
        _fadeProgress = 0f;
        _volumesDirty = true;
        UpdateDeckVolumes();
    }

    private AudioStream LoadAudioStreamSync(string path)
    {
        if (_streamCache.TryGetValue(path, out var cached) && cached != null)
            return cached;

        AudioStream stream = null;
        if (ResourceLoader.Exists(path))
            stream = ResourceLoader.Load<AudioStream>(path);

        if (stream == null && path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) && Godot.FileAccess.FileExists(path))
        {
            byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
            if (bytes != null && bytes.Length > 0)
                stream = new AudioStreamMP3 { Data = bytes, Loop = false };
        }

        if (stream != null)
            _streamCache[path] = stream;
        return stream;
    }

    private void OnDeckFinished(bool isA)
    {
        if (isA != _activeIsA) return; // Ignore old faded-out deck

        if (IsOutcomeState(ActiveState))
        {
            _oneShotFinished = true;
            return;
        }

        var s = MusicSettings.Load();
        if (ActiveState == MusicState.Calm || ActiveState == MusicState.PatrolTense)
        {
            float minGap = Mathf.Max(0f, s.AmbientGapMinSec);
            float maxGap = Mathf.Max(minGap, s.AmbientGapMaxSec);
            _ambientGapTimer = minGap + (float)_rng.NextDouble() * (maxGap - minGap);
            _waitingForNextTrack = true;
        }
        else
        {
            PlayNextTrackForState(ActiveState, s.CrossfadeSec);
        }
    }

    private string PickTrack(MusicState state)
    {
        var s = MusicSettings.Load();
        switch (state)
        {
            case MusicState.MajorVictory: return s.MajorVictoryTrack;
            case MusicState.MinorVictory: return s.MinorVictoryTrack;
            case MusicState.MinorDefeat: return s.MinorDefeatTrack;
            case MusicState.MajorDefeat: return s.MajorDefeatTrack;
        }

        string[] pool = state switch
        {
            MusicState.MainMenu => s.MainMenuTracks,
            MusicState.Calm => s.CalmTracks,
            MusicState.PatrolTense => s.PatrolTenseTracks,
            MusicState.ContactSkirmish => s.ContactSkirmishTracks,
            MusicState.Battle => s.BattleTracks,
            _ => Array.Empty<string>(),
        };

        if (pool == null || pool.Length == 0) return "";
        if (pool.Length == 1) return pool[0];

        if (!_shuffleBags.TryGetValue(state, out var bag) || bag.Count == 0)
        {
            bag = new List<string>(pool);
            // Fisher-Yates shuffle
            for (int i = bag.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (bag[i], bag[j]) = (bag[j], bag[i]);
            }
            // Avoid playing the exact same track back-to-back across bag refills
            if (_lastTrackByState.TryGetValue(state, out string last) && bag.Count > 1 && bag[bag.Count - 1] == last)
            {
                (bag[0], bag[bag.Count - 1]) = (bag[bag.Count - 1], bag[0]);
            }
            _shuffleBags[state] = bag;
        }

        string pick = bag[bag.Count - 1];
        bag.RemoveAt(bag.Count - 1);
        _lastTrackByState[state] = pick;
        return pick;
    }

    private void UpdateDeckVolumes()
    {
        if (_deckA == null || _deckB == null) return;
        _volumesDirty = false;
        var s = MusicSettings.Load();

        float effectiveMaster = (!s.Enabled || _userVolume <= 0.005f) ? 0f : _userVolume;
        float t = Mathf.Clamp(_fadeProgress, 0f, 1f);
        // Equal-power crossfade curve
        float gainActive = Mathf.Sin(t * Mathf.Pi * 0.5f) * effectiveMaster;
        float gainInactive = Mathf.Cos(t * Mathf.Pi * 0.5f) * effectiveMaster;

        var active = _activeIsA ? _deckA : _deckB;
        var inactive = _activeIsA ? _deckB : _deckA;

        ApplyGain(active, gainActive, s.MusicPeakDb);
        ApplyGain(inactive, gainInactive, s.MusicPeakDb);
    }

    private static void ApplyGain(AudioStreamPlayer deck, float linearGain, float peakDb)
    {
        if (deck == null || !IsInstanceValid(deck)) return;
        if (linearGain <= 0.001f)
        {
            deck.VolumeDb = -80f;
            return;
        }
        deck.VolumeDb = peakDb + Mathf.LinearToDb(linearGain);
    }

    private static bool IsOutcomeState(MusicState s) =>
        s == MusicState.MajorVictory
        || s == MusicState.MinorVictory
        || s == MusicState.MinorDefeat
        || s == MusicState.MajorDefeat;

    private static int IntensityRank(MusicState s) => s switch
    {
        MusicState.Calm => 1,
        MusicState.PatrolTense => 2,
        MusicState.ContactSkirmish => 3,
        MusicState.Battle => 4,
        _ => 0,
    };

    private static bool IsHeadless() =>
        string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);
}
