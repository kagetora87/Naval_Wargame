using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Water;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;
using NavalWargame.Weapons.Mg;

namespace NavalWargame.Crew;

/// <summary>
/// The crew of one ship: figures at deck stations (children of the ship's model, so they heave and roll with it),
/// the gunners of its machine guns, and their reactions to blasts announced through <see cref="Blasts"/>:
///   close to a blast (SplatRadius x size)   killed: removed, red mist, a splat on the nearest bulkhead or the deck
///   nearer than KnockRadius x size          thrown away from the blast; overboard if it clears the deck, else down
/// Structure between blast and figure shrinks both radii (ShelteredFactor). An unmanned machine gun is manned
/// again after RemanDelay by the nearest deck crew member on the same deck, who walks over.
/// Stations are given in ship-model space (x, z, approximate deck y); the deck height is found by a ray at start.
/// </summary>
public partial class ShipCrew : Node
{
    public Ship Ship;
    public Ocean Ocean;
    public Node World;
    public CrewSettings Settings;

    public struct Station
    {
        public Vector3 At;       // ship-model space, Y = approximate deck height
        public float Yaw;        // deg, 0 = facing forward, + = turned to starboard
        public Vector3? WalkTo;  // optional second point the figure paces to and from
        public Station(float x, float y, float z, float yaw = 0f, Vector3? walkTo = null) { At = new Vector3(x, y, z); Yaw = yaw; WalkTo = walkTo; }
    }

    public readonly List<CrewFigure> Figures = new();
    public readonly List<MachineGun> Guns = new();
    private readonly Dictionary<MachineGun, float> _unmanned = new();
    private readonly RandomNumberGenerator _rng = new();
    private readonly Dictionary<CrewFigure, (Vector3 a, Vector3 b, float wait)> _pacers = new();
    private int _faceSeed;

    /// <summary>LCS 2 deck crew (besides the gunners): foredeck by the windlass, bridge wings, flight deck.</summary>
    public static readonly Station[] Lcs2Deck =
    {
        new(1.2f, 7.0f, -47.5f, 200f, new Vector3(-1.0f, 7.0f, -44.0f)),
        new(-1.6f, 7.0f, -50.5f, 160f),
        new(11.6f, 13.0f, 7.0f, 90f),
        new(-11.6f, 13.0f, 8.0f, -100f),
        new(-6.0f, 9.0f, 52.0f, 180f, new Vector3(5.0f, 9.0f, 52.0f)),
        new(7.5f, 9.0f, 38.0f, -150f),
        new(8.3f, 9.0f, 38.6f, -120f),
    };

    public override void _Ready()
    {
        Settings ??= CrewSettings.Load();
        _rng.Randomize();
        _faceSeed = _rng.RandiRange(0, 7);
        Blasts.Occurred += OnBlast;
    }

    public override void _ExitTree() => Blasts.Occurred -= OnBlast;

    private Node3D Model => (Node3D)Ship.Rig?.Model ?? Ship;

    private List<MeshInstance3D> _standOn;

    /// <summary>Deck point under a ship-model-space position, in ship-model space: a ray down against everything a
    /// figure can stand on (plating and fixed fittings such as the bridge-wing decks, not moving mounts or crew).</summary>
    public Vector3 Deck(Vector3 local)
    {
        Transform3D m = Model.GlobalTransform;
        Vector3 from = m * (local + Vector3.Up * 1.5f), dir = -m.Basis.Y.Normalized();
        _standOn ??= Model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(StandOn).ToList();
        float best = 4f; Vector3 hitP = Vector3.Zero; bool ok = false;
        foreach (var mi in _standOn)
        {
            var h = HullProbe.Ray(Ship, from, dir, best, mi);
            if (h.Ok && (h.Point - from).Length() < best && h.Normal.Dot(-dir) > 0.7f) { best = (h.Point - from).Length(); hitP = h.Point; ok = true; }
        }
        return ok ? m.AffineInverse() * hitP : local;
    }

    private bool StandOn(MeshInstance3D mi)
    {
        if (mi.Mesh == null) return false;
        for (Node n = mi; n != null && n != Model; n = n.GetParent())
        {
            string nm = n.Name;
            if (nm.StartsWith("Crew") || nm.StartsWith("MG_Mount") || nm.StartsWith("Hole") || nm.EndsWith("_Train") || nm.EndsWith("_Elev")
                || nm.EndsWith("_Rot") || nm.EndsWith("_Far") || nm.Contains("Rail") || nm.Contains("Net")) return false;
        }
        return true;
    }

    public CrewFigure Add(Vector3 local, float yawDeg, bool snap = true)
    {
        var f = new CrewFigure { Ship = Ship, Ocean = Ocean, Settings = Settings, FaceIndex = (_faceSeed + Figures.Count * 3) % 8, Name = $"Crew_{Figures.Count + 1}" };
        Model.AddChild(f);
        f.Position = snap ? Deck(local) : local;
        f.Rotation = new Vector3(0f, -Mathf.DegToRad(yawDeg), 0f);
        f.Lost += OnLost;
        Figures.Add(f);
        return f;
    }

    public void AddStations(IEnumerable<Station> stations)
    {
        foreach (var s in stations)
        {
            var f = Add(s.At, s.Yaw);
            if (s.WalkTo is Vector3 w) _pacers[f] = (f.Position, Deck(w), _rng.RandfRange(2f, 8f));
        }
    }

    /// <summary>Puts a gunner on a machine gun: a figure standing at the gun's MG_Gunner spot, turning with the gun.</summary>
    public CrewFigure ManGun(MachineGun g, CrewFigure f = null)
    {
        if (g.GunnerSpot == null) return null;
        if (f == null)
        {
            f = new CrewFigure { Ship = Ship, Ocean = Ocean, Settings = Settings, FaceIndex = (_faceSeed + Figures.Count * 3) % 8, Name = $"Crew_{Figures.Count + 1}" };
            f.Lost += OnLost;
            Figures.Add(f);
            g.GunnerSpot.AddChild(f);
        }
        else f.Reparent(g.GunnerSpot, false);
        f.Transform = new Transform3D(Basis.Identity, new Vector3(0f, 0f, -0.08f));     // a step in from the spot: hands reach the grips
        f.Gun = g;
        f.SetGunner(true);
        g.Gunner = f;
        if (!Guns.Contains(g)) Guns.Add(g);
        _unmanned.Remove(g);
        _pacers.Remove(f);
        return f;
    }

    private void OnLost(CrewFigure f)
    {
        foreach (var g in Guns)
        {
            if (g.Gunner == f) { g.Gunner = null; _unmanned[g] = 0f; }
            else if (f.Gun == g && _unmanned.TryGetValue(g, out float v) && v < 0f) _unmanned[g] = 0f;     // lost on the way over
        }
        _pacers.Remove(f);
    }

    /// <summary>The main gun fired along dir from muzzle: crew near its line of fire duck.</summary>
    public void MainGunFired(Vector3 muzzle, Vector3 dir)
    {
        foreach (var f in Figures)
        {
            if (!IsInstanceValid(f) || !f.OnDeck) continue;
            Vector3 head = f.GlobalPosition + Vector3.Up * 1.6f;
            Vector3 to = head - muzzle;
            float along = to.Dot(dir);
            if (to.Length() < 18f && (along < 0f ? to.Length() < 6f : Mathf.RadToDeg(to.AngleTo(dir)) < 30f))
                f.Duck(Settings.DuckTime);
        }
    }

    // ---------------------------------------------------------------- blasts
    private void OnBlast(Blasts.Blast b)
    {
        if (!IsInstanceValid(Ship)) return;
        float splatR = Settings.SplatRadius * b.Size, knockR = Settings.KnockRadius * b.Size;
        if ((b.At - Ship.GlobalPosition).Length() > Ship.Length * 0.6f + knockR) return;
        foreach (var f in Figures.ToArray())
        {
            if (!IsInstanceValid(f) || !f.OnDeck) continue;
            Vector3 chest = f.GlobalPosition + f.GlobalBasis.Y * 1.0f;
            float d = (chest - b.At).Length();
            if (d > knockR) continue;
            // structure between the blast and the figure shelters it (the blast point may sit just inside the plating)
            // (the blast point usually sits a little inside the plating, so the ray starts from just above it: a ray
            // from below the deck would always "hit" the deck and shelter everyone)
            Vector3 from = b.At + Ship.GlobalBasis.Y.Normalized() * 0.8f, ray = chest - from;
            var block = HullProbe.Ray(Ship, from + ray.Normalized() * 0.3f, ray, Mathf.Max(ray.Length() - 0.9f, 0.01f));
            float k = block.Ok ? Settings.ShelteredFactor : 1f;
            if (d < splatR * k)
            {
                CrewFx.Splat(World, Ship, f.GlobalPosition, b.At, Settings);
                GD.Print($"crew-event SPLAT {f.Name} d={d:0.0} m size={b.Size:0.00}");
                f.Remove();
                Figures.Remove(f);
            }
            else if (d < knockR * k)
            {
                float s = Mathf.Lerp(Settings.ThrowSpeedMax, Settings.ThrowSpeedMin, Mathf.Clamp((d - splatR * k) / Mathf.Max(knockR * k - splatR * k, 0.1f), 0f, 1f));
                Vector3 away = (chest - b.At) with { Y = 0f };
                if (away.LengthSquared() < 0.01f) away = Vector3.Right;
                Vector3 v = (away.Normalized() * 0.8f + Vector3.Up * 0.6f).Normalized() * s;
                GD.Print($"crew-event THROWN {f.Name} d={d:0.0} m speed={s:0.0} size={b.Size:0.00}");
                f.Reparent(World, true);
                f.Throw(v);
            }
        }
    }

    // ---------------------------------------------------------------- loop
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Figures.RemoveAll(f => !IsInstanceValid(f));
        // pacing crew walk between their two points now and then
        foreach (var f in _pacers.Keys.ToArray())
        {
            if (!IsInstanceValid(f) || !f.OnDeck) { _pacers.Remove(f); continue; }
            var p = _pacers[f];
            if (f.Mode != CrewFigure.State.Idle) continue;
            p.wait -= dt;
            if (p.wait <= 0f)
            {
                Vector3 target = (f.Position - p.a).Length() < 0.5f ? p.b : p.a;
                f.WalkTo(target);
                p.wait = _rng.RandfRange(4f, 12f);
            }
            _pacers[f] = p;
        }
        // unmanned guns: the nearest deck crew member on the same deck walks over and takes the grips
        if (Settings.RemanDelay <= 0f) return;
        foreach (var g in _unmanned.Keys.ToArray())
        {
            float t = _unmanned[g] + dt;
            _unmanned[g] = t;
            if (t < Settings.RemanDelay || g.GunnerSpot == null || t < 0f) continue;
            Vector3 spot = Model.GlobalTransform.AffineInverse() * g.GunnerSpot.GlobalPosition;
            var f = Figures.Where(x => IsInstanceValid(x) && x.Gun == null && x.OnDeck && x.GetParent() == Model && Mathf.Abs(x.Position.Y - spot.Y) < 0.6f)
                           .OrderBy(x => (x.Position - spot).Length()).FirstOrDefault();
            if (f == null) continue;
            _unmanned[g] = -1e9f;          // claimed: wait for the walk
            _pacers.Remove(f);
            f.Gun = g;
            f.WalkTo(spot, () => { if (IsInstanceValid(f) && f.OnDeck) ManGun(g, f); });
            GD.Print($"crew-event REMAN {g.Model?.Name} by {f.Name}");
        }
    }
}
