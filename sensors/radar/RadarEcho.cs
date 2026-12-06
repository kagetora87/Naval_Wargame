using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Sensors.Radar;

/// <summary>
/// Makes its parent a radar contact. Ships get one from their radar fit; any other node gets one automatically when its
/// class name matches an echo file's <see cref="RadarEchoSettings.AttachTo"/> (see <see cref="Hook"/>), so weapons and
/// other objects need no radar code.
/// </summary>
public partial class RadarEcho : Node
{
    public RadarEchoSettings Settings;
    /// <summary>The object that reflects (the parent).</summary>
    public Node3D Body;
    /// <summary>The ship, when the contact is one.</summary>
    public Ship Ship;
    /// <summary>Side of the contact (a ship's side); −1 = belongs to no side, every side's radars report it.</summary>
    public int Side { get => Ship != null && IsInstanceValid(Ship) ? Ship.Side : _side; set => _side = value; }
    private int _side = -1;

    internal static readonly List<RadarEcho> All = new();

    /// <summary>Velocity (m/s) measured from the body's movement.</summary>
    public Vector3 Velocity { get; private set; }
    public float Speed => new Vector2(Velocity.X, Velocity.Z).Length();
    /// <summary>Seconds since the contact appeared (game time).</summary>
    public float Age { get; private set; }
    /// <summary>Share of the full echo (0-1): grows over the echo's grow time.</summary>
    public float Growth => Settings.GrowTime > 0.001f ? Mathf.Clamp(Age / Settings.GrowTime, 0f, 1f) : 1f;
    /// <summary>Dynamic cross-section multiplier (1.0 default; boosted while connected in UNREP).</summary>
    public float SignatureMultiplier = 1f;
    /// <summary>Height of the contact's top above the water (m): the echo's height, or the real one for flying contacts.</summary>
    public float TopHeight => Mathf.Max(Settings.Height, Body.GlobalPosition.Y);
    /// <summary>Name for readouts (kept, so it still reads after the contact is gone).</summary>
    public string Label { get; private set; } = "";
    public bool Alive => IsInstanceValid(this) && IsInsideTree() && Body != null && IsInstanceValid(Body) && Body.IsInsideTree() && !(Ship?.Sunk ?? false);
    /// <summary>True when a submerged submarine is below periscope mast depth and invisible to radar.</summary>
    public bool RadarInvisible => Ship is Submarine sub && sub.CurrentDepthMeters > 19f;

    private Vector3 _last;
    private bool _haveLast;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        if (Label == "" && Body != null) Label = Ship != null ? Ship.Name : $"{Settings.ContactName} ({Body.Name})";
    }
    public override void _ExitTree() => All.Remove(this);

    public override void _PhysicsProcess(double delta)
    {
        if (Body == null || !IsInstanceValid(Body)) return;
        float dt = (float)delta;
        Age += dt;
        Vector3 p = Body.GlobalPosition;
        if (_haveLast && dt > 0f) Velocity = Velocity.Lerp((p - _last) / dt, Mathf.Clamp(dt * 4f, 0f, 1f));
        _last = p;
        _haveLast = true;
    }

    /// <summary>Adds an echo to a node.</summary>
    public static RadarEcho Attach(Node3D body, RadarEchoSettings settings, Ship ship = null, int side = -1)
    {
        var e = new RadarEcho { Settings = settings, Body = body, Ship = ship, Side = side, Name = "RadarEcho" };
        body.AddChild(e);
        return e;
    }

    public static RadarEcho For(Node3D body)
    {
        foreach (var e in All)
            if (e.Body == body) return e;
        return null;
    }

    private static SceneTree _hooked;
    private static Dictionary<string, RadarEchoSettings> _byType;

    /// <summary>Watches the scene for nodes of the types named in the echo files and gives each an echo.</summary>
    public static void Hook(SceneTree tree)
    {
        if (tree == null || _hooked == tree) return;
        _hooked = tree;
        tree.NodeAdded += OnNodeAdded;
    }

    /// <summary>Forget the echo-file table (after an echo file's AttachTo changed).</summary>
    public static void Rescan() => _byType = null;

    private static void OnNodeAdded(Node n)
    {
        if (n is not Node3D body || n is Ship) return;
        if (_byType == null)
        {
            _byType = new();
            foreach (var s in RadarEchoSettings.All())
                if (!string.IsNullOrEmpty(s.AttachTo)) _byType[s.AttachTo] = s;
        }
        if (_byType.Count == 0 || !_byType.TryGetValue(n.GetType().Name, out var settings)) return;
        Callable.From(() =>
        {
            if (IsInstanceValid(body) && body.IsInsideTree() && For(body) == null) Attach(body, settings);
        }).CallDeferred();
    }
}
