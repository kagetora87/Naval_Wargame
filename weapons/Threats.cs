using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons;

/// <summary>
/// Anything in flight that a ship's defences may react to (missiles now; rockets, shells, drones later).
/// Implement it, then call <see cref="ThreatPicture.Register"/> on launch and <see cref="ThreatPicture.Unregister"/>
/// when the projectile is gone. Every defence (interceptors, chaff, guns) reads the same list.
/// </summary>
public interface IThreat
{
    Vector3 ThreatPosition { get; }
    Vector3 ThreatVelocity { get; }
    /// <summary>The ship it is flying at, or null if unknown (then closest approach decides who is threatened).</summary>
    Ship ThreatTarget { get; }
    /// <summary>Ship that launched this projectile (if known); its own defences ignore its outgoing shots.</summary>
    Ship ThreatLauncher => null;
    /// <summary>Side that launched this projectile (-1 = unknown).</summary>
    int ThreatSide => -1;
    /// <summary>Free-text seeker type (the seeker-type hook). Decoys compare it with their list of types they fool,
    /// e.g. <see cref="ChaffSettings.AffectedSeekerTypes"/>. Entered by the designer in each weapon's settings.</summary>
    string SeekerType { get; }
    /// <summary>Unified seeker family for <see cref="Ew.CountermeasureRules"/> (PassiveIir, ActiveRf, SemiActiveRf, DualRfIir, AntiRadiation).</summary>
    Ew.SeekerType SeekerFamily => Ew.CountermeasureRules.ParseSeekerType(SeekerType);
    /// <summary>Seeker electronic counter-countermeasures grade (0-1); degrades static chaff Doppler-gated seduction and AECM.</summary>
    float EccmGrade => 0.25f;
    /// <summary>True when an active RF seeker is configured to Home-On-Jam against shipboard AECM.</summary>
    bool HomeOnJamEnabled => false;
    /// <summary>The seeker is switched on (searching). Before that the missile flies to its expected target point
    /// blind, and decoys cannot lure it.</summary>
    bool SeekerActive { get; }
    /// <summary>The seeker is on and the point lies inside its cone and range.</summary>
    bool SeekerSees(Vector3 point);
    /// <summary>True for plunging ballistic / hypersonic anti-ship missiles (ASBMs); only dedicated BMD SAMs can engage.</summary>
    bool IsBallisticThreat => false;
    /// <summary>Live lateral maneuver acceleration (g) from terminal weaves, MaRV jinks, or break-turns.</summary>
    float CurrentLateralG => 0f;
    bool ThreatAlive { get; }
    /// <summary>Destroyed in the air by a defence. Returns false if it was already gone.</summary>
    bool Destroy(Vector3 at);
    /// <summary>Already lured onto a decoy (it no longer homes on its ship).</summary>
    bool Seduced { get; }
    /// <summary>Lure the seeker onto a decoy. Returns false if it cannot be lured now (already seduced, gone).</summary>
    bool Seduce(IDecoy decoy);
}

/// <summary>Something a seeker can be lured onto (a chaff cloud). A seduced missile steers at
/// <see cref="DecoyPosition"/>, flies through it and tells the decoy with <see cref="Passed"/>.</summary>
public interface IDecoy
{
    Vector3 DecoyPosition { get; }
    float DecoyRadius { get; }
    bool DecoyAlive { get; }
    /// <summary>A seduced projectile has just flown through (point, flight direction, speed).</summary>
    void Passed(Vector3 at, Vector3 dir, float speed);
}

/// <summary>One incoming projectile as a ship sees it. Refreshed every frame by the ship's <see cref="ThreatPicture"/>;
/// the bookkeeping fields are shared by all of that ship's defences so they do not double up.</summary>
public sealed class Track
{
    public IThreat Threat;
    public Vector3 Position, Velocity;
    /// <summary>Slant range to the ship (m), closing speed (m/s, positive = approaching), seconds to arrival.</summary>
    public float Range, ClosingSpeed, TimeToGo, Speed;
    /// <summary>Game seconds since this ship first held the track.</summary>
    public float Age;
    public bool Fast => Speed >= ThreatPicture.FastSpeed;
    public string SeekerType => Threat.SeekerType;
    public bool Alive => Threat != null && Threat.ThreatAlive;

    // ---- engagement bookkeeping (any defence)
    /// <summary>Hard-kill rounds ordered at this track and not yet resolved (in the tube or in flight).</summary>
    public int Committed;
    /// <summary>Hard-kill rounds resolved against this track so far (hits + misses).</summary>
    public int Resolved;
    /// <summary>Free notes per defence, e.g. "chaff" -> game time of the last puff. Keyed by <see cref="IDefence.DefenceName"/>.</summary>
    public readonly Dictionary<string, float> LastResponse = new();
}

/// <summary>A defensive system that a doctrine hook can order to respond to a track.</summary>
public interface IDefence
{
    string DefenceName { get; }
    Ship Ship { get; }
    /// <summary>Rounds (or puffs) still available.</summary>
    int Ready { get; }
    float MinRange { get; }
    float MaxRange { get; }
    /// <summary>Single-round chance of defeating this track (0-1).</summary>
    float Pk(Track t);
    /// <summary>Can the system physically respond to this track right now (firing arcs, seeker type)?</summary>
    bool CanEngage(Track t);
}

/// <summary>What a doctrine hook answers: how many rounds to commit now. 0 = hold.</summary>
public readonly record struct DefenceOrder(int Rounds, string Reason = "")
{
    public static readonly DefenceOrder Hold = new(0, "hold");
}

/// <summary>
/// The doctrine hook. Called for every live track each time the defence is free to respond. Replace a system's
/// hook to change when and how hard it reacts (hold fire, tighter range, shoot-shoot-look, save rounds...).
/// </summary>
public delegate DefenceOrder DoctrineHook(Track track, IDefence system);

/// <summary>
/// Per-ship list of incoming projectiles, nearest arrival first. Add one to a ship; its defences read
/// <see cref="Tracks"/>. A projectile is "incoming" when it is aimed at this ship, or when its straight-line
/// closest approach passes within <see cref="DangerRadius"/>.
/// </summary>
public partial class ThreatPicture : Node
{
    /// <summary>At or above this speed (m/s) a projectile counts as fast (supersonic).</summary>
    public const float FastSpeed = 340f;

    // ---- global registry of projectiles in flight
    private static readonly List<IThreat> All = new();
    public static IReadOnlyList<IThreat> InFlight => All;
    public static void Register(IThreat t) { if (t != null && !All.Contains(t)) All.Add(t); }
    public static void Unregister(IThreat t) => All.Remove(t);

    public Ship Ship;
    /// <summary>Tracks are held inside this range (m).</summary>
    public float DetectRange = 20000f;
    public float DangerRadius = 400f;
    public readonly List<Track> Tracks = new();
    public event Action<Track> TrackGained;
    /// <summary>Track dropped; the flag says whether the projectile was destroyed in the air or simply ended (hit, splash).</summary>
    public event Action<Track> TrackLost;

    private readonly Dictionary<IThreat, Track> _byThreat = new();

    public static ThreatPicture For(Ship ship)
    {
        foreach (Node c in ship.GetChildren())
            if (c is ThreatPicture p) return p;
        var np = new ThreatPicture { Ship = ship, Name = "ThreatPicture" };
        ship.AddChild(np);
        return np;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Vector3 own = Ship.GlobalPosition + Vector3.Up * 8f;
        Vector3 ownVel = Ship.Forward * Ship.Speed;
        for (int i = All.Count - 1; i >= 0; i--)
            if (All[i] == null || !All[i].ThreatAlive) All.RemoveAt(i);
        foreach (IThreat th in All)
        {
            // Never treat a ship's own outgoing projectile as an incoming threat (unless it locked back onto us)
            if (th.ThreatLauncher == Ship && th.ThreatTarget != Ship)
            {
                if (_byThreat.TryGetValue(th, out Track ownT)) Drop(ownT);
                continue;
            }
            // Ignore friendly outgoing projectiles during boost/turn-out unless they are actually locked onto this ship
            if (th.ThreatSide >= 0 && th.ThreatSide == Ship.Side && th.ThreatTarget != Ship && th is Missile fm && fm.T < 15f)
            {
                if (_byThreat.TryGetValue(th, out Track frT)) Drop(frT);
                continue;
            }
            Vector3 rel = th.ThreatPosition - own;
            float range = rel.Length();
            Vector3 relVel = th.ThreatVelocity - ownVel;
            float closing = range > 0.1f ? -relVel.Dot(rel) / range : 0f;
            bool inbound;
            if (th.ThreatTarget != null) inbound = th.ThreatTarget == Ship;
            else
            {
                // closest point of approach on the current straight line
                float v2 = relVel.LengthSquared();
                float tca = v2 > 1f ? -rel.Dot(relVel) / v2 : 0f;
                inbound = tca > 0f && (rel + relVel * tca).Length() < DangerRadius;
            }
            bool held = _byThreat.TryGetValue(th, out Track t);
            if (!inbound || range > DetectRange)
            {
                if (held) Drop(t);
                continue;
            }
            if (!held)
            {
                t = new Track { Threat = th };
                _byThreat[th] = t;
                Tracks.Add(t);
            }
            t.Position = th.ThreatPosition;
            t.Velocity = th.ThreatVelocity;
            t.Speed = t.Velocity.Length();
            t.Range = range;
            t.ClosingSpeed = closing;
            t.TimeToGo = closing > 1f ? range / closing : float.MaxValue;
            t.Age += dt;
            if (!held) TrackGained?.Invoke(t);
        }
        for (int i = Tracks.Count - 1; i >= 0; i--)
            if (!Tracks[i].Alive) Drop(Tracks[i]);
        Tracks.Sort((a, b) => a.TimeToGo.CompareTo(b.TimeToGo));
    }

    private void Drop(Track t)
    {
        Tracks.Remove(t);
        _byThreat.Remove(t.Threat);
        TrackLost?.Invoke(t);
    }
}
