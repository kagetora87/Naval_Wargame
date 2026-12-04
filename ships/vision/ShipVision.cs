using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Vision;

/// <summary>
/// One ship's place in the fog of war (added by <see cref="Ship"/> when it has a vision file). It gives its side vision,
/// and for ships that are not the player's it works out every <see cref="VisionRules.CheckInterval"/> whether the
/// player's side sees it, then fades the whole ship in or out: every drawn part under the ship follows
/// <see cref="Shown"/>, the ship is not drawn at all at 0, and its wake goes with it (<see cref="Ship.Shown"/>).
/// Terrain is never touched.
/// </summary>
public partial class ShipVision : Node
{
    public Ship Ship;
    public VisionSettings Settings;

    internal static readonly List<ShipVision> All = new();

    /// <summary>The player's side sees this ship right now, by which way and from which ship.</summary>
    public bool SeenNow { get; private set; }
    public SightBy SeenBy { get; private set; }
    public Ship SeenFrom { get; private set; }
    /// <summary>How much of the ship is drawn (0 hidden to 1 fully drawn).</summary>
    public float Shown { get; private set; } = 1f;

    /// <summary>A ship of another side came into the player's vision (ship, way) or dropped out of it.</summary>
    public static event Action<Ship, SightBy> Sighted;
    public static event Action<Ship> Lost;

    private float _sinceCheck = float.MaxValue, _sinceSeen = float.MaxValue, _applied = 1f;
    private bool _first = true;

    public static ShipVision For(Ship s)
    {
        if (s == null) return null;
        foreach (var v in All)
            if (v.Ship == s) return v;
        return null;
    }

    public override void _EnterTree() => All.Add(this);

    public override void _ExitTree()
    {
        All.Remove(this);
        if (Ship != null && IsInstanceValid(Ship)) Apply(1f);
    }

    public override void _Process(double delta)
    {
        if (Ship == null || Settings == null) return;
        float dt = (float)delta;
        var rules = VisionRules.Load();
        bool own = Ship.Side == rules.PlayerSide;
        if (!rules.Enabled || own)
        {
            if (SeenNow) { SeenNow = false; SeenBy = SightBy.None; SeenFrom = null; }
            _first = true;
            Shown = 1f;
            Apply(1f);
            return;
        }

        _sinceCheck += dt;
        if (_sinceCheck >= rules.CheckInterval)
        {
            _sinceCheck = 0f;
            SightBy by = Sight.SideSees(rules.PlayerSide, this, out Ship from);
            bool seen = by != SightBy.None;
            bool was = SeenNow;
            SeenNow = seen;
            SeenBy = by;
            SeenFrom = from;
            if (seen && !was) Sighted?.Invoke(Ship, by);
            if (!seen && was) Lost?.Invoke(Ship);
        }
        if (SeenNow) _sinceSeen = 0f;
        else if (_sinceSeen < float.MaxValue * 0.5f) _sinceSeen += dt;

        if (_first)
        {
            // a ship that starts out of sight starts hidden: no fade-out at the first frame
            _first = false;
            Shown = SeenNow ? 1f : 0f;
        }
        else if (SeenNow)
            Shown = rules.FadeInTime > 0.001f ? Mathf.MoveToward(Shown, 1f, dt / rules.FadeInTime) : 1f;
        else if (_sinceSeen >= rules.HoldTime)
            Shown = rules.FadeOutTime > 0.001f ? Mathf.MoveToward(Shown, 0f, dt / rules.FadeOutTime) : 0f;
        Apply(rules.RevealAll ? 1f : Shown);
    }

    /// <summary>Draws the ship this much (0-1): hidden at 0, see-through in between, untouched at 1.</summary>
    private void Apply(float shown)
    {
        Ship.Shown = shown;
        bool visible = shown > 0.004f;
        if (Ship.Visible != visible) Ship.Visible = visible;
        // while fading, parts added since the last frame (effects, holes) must follow too: walk the ship every frame then
        if (Mathf.IsEqualApprox(shown, _applied) && (shown >= 1f || !visible)) return;
        _applied = shown;
        if (visible) SetTransparency(Ship, 1f - shown);
    }

    private static void SetTransparency(Node n, float transparency)
    {
        if (n is GeometryInstance3D g) g.Transparency = transparency;
        foreach (Node c in n.GetChildren()) SetTransparency(c, transparency);
    }
}
