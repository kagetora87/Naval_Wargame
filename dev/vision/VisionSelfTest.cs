using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Dev.Vision;

/// <summary>
/// Headless check of the fog of war: `godot --headless --path . -- --vision-selftest`. Part A checks the ranges alone
/// (horizon, sizes, weather, night, sea state, jamming). Part B puts real Ship nodes of two sides in a scene and checks
/// who sees whom (range, land, a knocked-out radar, a jammer, a sunk observer). Part C checks the fading: an enemy ship
/// starts hidden, fades in when seen, holds and fades out when lost, with game time sped up (never frozen). Prints the
/// readouts. Quits with exit code 1 on any failure.
/// `-- --vision-fill` instead writes every field into the vision settings files (run once after adding fields).
/// </summary>
public static class VisionSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string Lcs2 = "res://ships/vision/classes/lcs2_vision.tres";
    private const string Warship = "res://ships/vision/classes/placeholder_warship_vision.tres";
    private const string Boat = "res://ships/vision/classes/small_boat_vision.tres";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://ships/vision/"))
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        var file = ConditionsSettings.Load();
        var cond = (ConditionsSettings)file.Duplicate();
        cond.SeaStateFromWind = false; cond.SeaState = 3; cond.TimeOfDay = 12f; cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);
        var rules = VisionRules.Load();
        var saved = (VisionRules)rules.Duplicate();
        try
        {
            PartA(rules, cond);
            await PartB(tree, rules);
            await PartC(tree, rules);
            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{rules.DisplayName}]\n{rules.Readout()}");
            foreach (var v in VisionSettings.All()) GD.Print($"\n[{v.DisplayName}]\n{v.Readout()}");
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        finally
        {
            Restore(rules, saved);
            Sight.LandHeight = null;
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }
        GD.Print(_fails == 0 ? "VISION SELFTEST PASS" : $"VISION SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static void Restore(VisionRules r, VisionRules from)
    {
        r.Enabled = from.Enabled; r.PlayerSide = from.PlayerSide; r.RevealAll = from.RevealAll; r.CheckInterval = from.CheckInterval;
        r.FadeInTime = from.FadeInTime; r.HoldTime = from.HoldTime; r.FadeOutTime = from.FadeOutTime;
        r.UseHorizon = from.UseHorizon; r.VisualHorizonFactor = from.VisualHorizonFactor; r.RadarHorizonFactor = from.RadarHorizonFactor;
        r.LandBlocks = from.LandBlocks; r.LandCheckSpacing = from.LandCheckSpacing;
    }

    private static bool Near(float a, float b, float tol = 1f) => Mathf.Abs(a - b) <= tol;

    // ---------------------------------------------------------------- A: ranges alone
    private static void PartA(VisionRules rules, ConditionsSettings cond)
    {
        GD.Print("--- A: ranges ---");
        var lcs = VisionSettings.Load(Lcs2);
        var ws = VisionSettings.Load(Warship);
        var boat = VisionSettings.Load(Boat);
        Check(rules.ResourcePath == VisionRules.Path, "fog of war rules file loads");
        Check(lcs != null && ws != null && boat != null, "vision files load for the LCS 2, the placeholder warship and the small boat");

        float hz = rules.Horizon(15f, 25f, SightBy.Lookout);
        Check(Near(hz, 3570f * rules.VisualHorizonFactor * (Mathf.Sqrt(15f) + 5f)), $"horizon from 15 m to a 25 m target: {hz / 1000f:0.0} km by eye, {rules.Horizon(15f, 25f, SightBy.Radar) / 1000f:0.0} km by radar");
        Check(rules.Horizon(30f, 25f, SightBy.Lookout) > hz && rules.Horizon(15f, 2f, SightBy.Lookout) < hz, "a higher observer sees farther; a lower target is hidden sooner");

        float look = Sight.Range(rules, ws, ws, SightBy.Lookout), radar = Sight.Range(rules, ws, ws, SightBy.Radar);
        float open = Sight.OpenRange(ws, ws, SightBy.Radar);
        Check(Near(look, Mathf.Min(ws.LookoutRange * 1000f, hz)), $"warship sees warship by lookouts at {look / 1000f:0.#} km (clear noon)");
        Check(Near(radar, Mathf.Min(open, rules.Horizon(ws.RadarHeight, ws.Height, SightBy.Radar))), $"and by radar at {radar / 1000f:0.#} km");
        float best = Sight.BestRange(rules, ws, ws, out SightBy way);
        Check(best == Mathf.Max(look, radar) && way != SightBy.None, $"best way: {Sight.Word(way)}, {best / 1000f:0.#} km");
        Check(Sight.Range(rules, ws, ws, SightBy.Infrared) == 0f || ws.InfraredRange > 0f, "a class with no infrared camera sees nothing by infrared");

        foreach (SightBy by in new[] { SightBy.Lookout, SightBy.Radar })
            Check(Sight.Range(rules, ws, boat, by) < Sight.Range(rules, ws, ws, by), $"a small boat is seen at shorter range by {Sight.Word(by)}: {Sight.Range(rules, ws, boat, by) / 1000f:0.#} km");
        Check(Sight.Range(rules, boat, ws, SightBy.Radar) == 0f || boat.RadarRange > 0f, "a boat without radar sees nothing by radar");
        Check(Sight.BestRange(rules, boat, ws, out way) > 0f && way == SightBy.Lookout, $"the boat's lookouts see the warship at {Sight.BestRange(rules, boat, ws, out _) / 1000f:0.#} km");

        // horizon cut
        var tall = (VisionSettings)ws.Duplicate();
        tall.RadarRange = 500f;
        float cut = Sight.Range(rules, tall, ws, SightBy.Radar);
        Check(Near(cut, rules.Horizon(tall.RadarHeight, ws.Height, SightBy.Radar)), $"a 500 km radar is cut to the horizon: {cut / 1000f:0.#} km");
        rules.UseHorizon = false;
        Check(Near(Sight.Range(rules, tall, ws, SightBy.Radar), 500000f * ws.RadarSize, 50f), "horizon switched off: the full 500 km");
        rules.UseHorizon = true;

        // environment (phase 4 values)
        cond.WeatherFile = "res://world/conditions/weather/fog.tres";
        float fogLook = Sight.Range(rules, ws, ws, SightBy.Lookout), fogRadar = Sight.Range(rules, ws, ws, SightBy.Radar);
        Check(fogLook <= cond.Weather.Visibility * 1000f + 1f && fogLook < look, $"fog: lookouts see {fogLook / 1000f:0.#} km");
        Check(Near(fogRadar, radar * cond.Weather.RadarRangeShare, 50f), $"fog: radar still {fogRadar / 1000f:0.#} km");
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        cond.TimeOfDay = 0f;
        float nightLook = Sight.Range(rules, ws, ws, SightBy.Lookout);
        Check(Near(nightLook, Mathf.Min(ws.LookoutRange * 1000f * cond.NightVisualShare, hz), 5f), $"night: lookouts see {nightLook / 1000f:0.#} km");
        Check(Near(Sight.Range(rules, ws, ws, SightBy.Radar), radar), "night: radar unchanged");
        float irNight = Sight.Range(rules, lcs, ws, SightBy.Infrared);
        Check(lcs.InfraredRange <= 0f || irNight > 0f, $"night: the LCS 2's infrared camera sees {irNight / 1000f:0.#} km");
        cond.TimeOfDay = 12f;
        float boatRadar = Sight.Range(rules, ws, boat, SightBy.Radar), boatLook = Sight.Range(rules, ws, boat, SightBy.Lookout);
        cond.SeaState = 7;
        Check(Sight.Range(rules, ws, boat, SightBy.Radar) < boatRadar && Near(Sight.Range(rules, ws, ws, SightBy.Radar), radar),
            $"sea state 7: sea clutter cuts radar on the boat to {Sight.Range(rules, ws, boat, SightBy.Radar) / 1000f:0.#} km (was {boatRadar / 1000f:0.#}), not on the warship");
        Check(Sight.Range(rules, ws, boat, SightBy.Lookout) < boatLook, $"sea state 7: waves hide the boat from lookouts ({Sight.Range(rules, ws, boat, SightBy.Lookout) / 1000f:0.#} km, was {boatLook / 1000f:0.#})");
        cond.SeaState = 3;
        Check(Near(Sight.OpenRange(ws, ws, SightBy.Radar, 0.5f), open * 0.5f), "jamming that leaves half the range halves the radar range");
    }

    // ---------------------------------------------------------------- B: who sees whom, ships in a scene
    private static Ship _p, _e, _own, _plain;
    private static Node3D _world;

    private static async Task Build(SceneTree tree)
    {
        _world = new Node3D { Name = "VisionWorld" };
        tree.Root.AddChild(_world);
        _p = new Ship { Name = "Player", Side = 0, VisionPath = Warship, HullClassPath = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres", Length = 135f, Beam = 17f, Speed = 0f, Position = Vector3.Zero };
        _e = new Ship { Name = "Enemy", Side = 1, VisionPath = Warship, Length = 135f, Beam = 17f, Speed = 0f, Position = new Vector3(60000f, 0f, 0f) };
        _own = new Ship { Name = "OwnFar", Side = 0, VisionPath = Boat, Length = 9f, Beam = 2.6f, Speed = 0f, Position = new Vector3(-150000f, 0f, 0f) };
        _plain = new Ship { Name = "EnemyNoVisionFile", Side = 1, Length = 135f, Beam = 17f, Speed = 0f, Position = new Vector3(0f, 0f, 200000f) };
        foreach (var s in new[] { _p, _e, _own, _plain }) _world.AddChild(s);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static SightBy PlayerSees() => Sight.SideSees(0, ShipVision.For(_e), out _);
    private static void EnemyAt(float km) => _e.GlobalPosition = new Vector3(km * 1000f, 0f, 0f);

    private static async Task PartB(SceneTree tree, VisionRules rules)
    {
        GD.Print("--- B: who sees whom ---");
        await Build(tree);
        var ws = VisionSettings.Load(Warship);
        Check(ShipVision.For(_p) != null && ShipVision.For(_e) != null && ShipVision.For(_plain) == null, "ships with a vision file take part; a ship without one does not");
        float radar = Sight.Range(rules, ws, ws, SightBy.Radar), look = Sight.Range(rules, ws, ws, SightBy.Lookout);
        EnemyAt(radar / 1000f + 5f);
        Check(PlayerSees() == SightBy.None, $"enemy at {radar / 1000f + 5f:0.#} km, beyond every range: not seen");
        float mid = (radar + look) * 0.5f / 1000f;
        EnemyAt(mid);
        Check(radar > look ? PlayerSees() == SightBy.Radar : PlayerSees() != SightBy.None, $"enemy at {mid:0.#} km: seen by {Sight.Word(PlayerSees())}");
        EnemyAt(look / 1000f * 0.5f);
        Check(PlayerSees() == SightBy.Lookout, $"enemy at {look / 2000f:0.#} km: seen by lookouts");
        Check(Sight.Sees(ShipVision.For(_e), ShipVision.For(_p)) != SightBy.None, "and the enemy sees the player's ship too");
        Check(Sight.Sees(ShipVision.For(_p), ShipVision.For(_p)) == SightBy.None, "a ship does not sight itself");

        // land in between
        EnemyAt(mid);
        float ridgeAt = mid * 500f;
        Sight.LandHeight = w => Mathf.Abs(w.X - ridgeAt) < 600f ? 200f : -50f;
        Check(PlayerSees() == SightBy.None, "a 200 m ridge between the ships hides the enemy");
        rules.LandBlocks = false;
        Check(PlayerSees() != SightBy.None, "land blocking switched off: seen again");
        rules.LandBlocks = true;
        Sight.LandHeight = w => Mathf.Abs(w.X - ridgeAt) < 600f ? 5f : -50f;
        Check(PlayerSees() != SightBy.None, "a 5 m sandbar does not hide a 25 m ship");
        Sight.LandHeight = null;

        // knocked-out radar (damage rules)
        var radarState = _p.Damage?.State?.Systems.GetValueOrDefault(ws.RadarSystem);
        if (ws.RadarSystem != "" && radarState != null && radar > look)
        {
            radarState.Down = true;
            Check(PlayerSees() == SightBy.None, $"the player's \"{ws.RadarSystem}\" knocked out: the enemy at {mid:0.#} km is no longer seen");
            EnemyAt(look / 1000f * 0.5f);
            Check(PlayerSees() == SightBy.Lookout, "but lookouts still see it up close");
            radarState.Down = false;
            EnemyAt(mid);
            Check(PlayerSees() == SightBy.Radar, "radar repaired: seen again");
        }
        else Check(false, "radar knock-out check needs the warship's radar system in its hull class");

        // jamming (phase 4)
        var jam = new Jammer { Name = "Jammer" };
        _e.AddChild(jam);
        float resist0 = ws.RadarJamResistance;
        ws.RadarJamResistance = 0.5f;         // for the check only: leaves the jammed radar range between lookout and full radar range
        float share = Ew.RangeShare(_p.GlobalPosition, EwBand.SearchRadar, ws.RadarJamResistance, _p);
        float jammed = Sight.Range(rules, ws, ws, SightBy.Radar, share);
        if (share < 1f && jammed > look + 2000f && jammed < radar - 2000f)
        {
            EnemyAt((jammed + radar) * 0.5f / 1000f);
            Check(PlayerSees() == SightBy.None, $"enemy jammer on (radar x{share:0.00}): not seen at {(jammed + radar) * 0.0005f:0.#} km");
            jam.Active = false;
            Check(PlayerSees() == SightBy.Radar, "jammer off: seen at the same range");
            jam.Active = true;
            EnemyAt((jammed + look) * 0.5f / 1000f);
            Check(PlayerSees() == SightBy.Radar, $"jammer on, enemy closer ({(jammed + look) * 0.0005f:0.#} km): the radar sees it through the jamming");
        }
        else Check(false, $"jammer check does not fit these numbers (share x{share:0.00}, jammed {jammed / 1000f:0.#} km, lookouts {look / 1000f:0.#} km)");
        ws.RadarJamResistance = resist0;
        _e.RemoveChild(jam);
        jam.QueueFree();

        EnemyAt(look / 1000f * 0.5f);
        _p.Sunk = true;
        Check(PlayerSees() == SightBy.None, "a sunk ship sees nothing");
        _p.Sunk = false;
        _own.GlobalPosition = _e.GlobalPosition + new Vector3(2000f, 0f, 0f);
        _p.GlobalPosition = new Vector3(-300000f, 0f, 0f);
        Check(Sight.SideSees(0, ShipVision.For(_e), out Ship from) != SightBy.None && from == _own, "vision is shared by the side: another own ship close by sees it instead");
        _p.GlobalPosition = Vector3.Zero;
        _own.GlobalPosition = new Vector3(-150000f, 0f, 0f);
        _world.QueueFree();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    // ---------------------------------------------------------------- C: fading
    private static async Task Wait(SceneTree tree, float gameSeconds)
    {
        float until = _p.Time + gameSeconds;
        ulong t0 = Time.GetTicksMsec();
        while (_p.Time < until && Time.GetTicksMsec() - t0 < 20000)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static GeometryInstance3D FirstPart(Node n)
    {
        if (n is GeometryInstance3D g) return g;
        foreach (Node c in n.GetChildren())
            if (FirstPart(c) is { } f) return f;
        return null;
    }

    private static async Task PartC(SceneTree tree, VisionRules rules)
    {
        GD.Print("--- C: fading ---");
        rules.CheckInterval = 0.25f; rules.FadeInTime = 2f; rules.HoldTime = 2f; rules.FadeOutTime = 4f;
        await Build(tree);
        var ws = VisionSettings.Load(Warship);
        float far = Sight.BestRange(rules, ws, ws, out _) / 1000f + 10f, near = Sight.BestRange(rules, ws, ws, out _) / 2000f;
        EnemyAt(far);
        int sighted = 0, lost = 0;
        Action<Ship, SightBy> onSight = (s, by) => { if (s == _e) sighted++; };
        Action<Ship> onLost = s => { if (s == _e) lost++; };
        ShipVision.Sighted += onSight;
        ShipVision.Lost += onLost;
        var ev = ShipVision.For(_e);
        var part = FirstPart(_e);
        Material partMaterial = part?.MaterialOverride;
        Engine.TimeScale = 4.0;
        try
        {
            await Wait(tree, 1f);
            Check(!_e.Visible && ev.Shown == 0f && _e.Shown == 0f && !ev.SeenNow, "an enemy out of sight starts hidden (not drawn, no wake)");
            Check(_p.Visible && _p.Shown == 1f && _own.Visible, "the player's own ships are always drawn");
            Check(_plain.Visible && _plain.Shown == 1f, "a ship without a vision file is drawn as before");

            EnemyAt(near);
            await Wait(tree, 1f);
            Check(ev.SeenNow && _e.Visible && ev.Shown > 0.2f && ev.Shown < 0.8f, $"1 s after coming into sight: fading in ({ev.Shown:0.00})");
            var fading = part?.MaterialOverride as BaseMaterial3D;
            Check(fading != null && fading != partMaterial && fading.Transparency == BaseMaterial3D.TransparencyEnum.Alpha && Mathf.Abs(fading.AlbedoColor.A - ev.Shown) < 0.1f,
                $"its parts are see-through to match ({fading?.AlbedoColor.A:0.00}), through their own copy of the material");
            Check(part.GetNodeOrNull("FogMask") is MeshInstance3D, "and a depth mask so the inside of the hull does not show through");
            await Wait(tree, 1.6f);
            Check(ev.Shown == 1f && part.MaterialOverride == partMaterial && part.Transparency == 0f && _e.Shown == 1f, "after the fade-in time: fully drawn, with its own material back");
            await Wait(tree, 0.1f);
            Check(part.GetNodeOrNull("FogMask") == null, "and the depth mask is gone");
            Check(sighted == 1 && lost == 0, "one \"sighted\" event");

            EnemyAt(far);
            await Wait(tree, 1.2f);
            Check(!ev.SeenNow && ev.Shown == 1f, "1 s after vision is lost: still fully drawn (hold time)");
            Check(lost == 1, "one \"lost\" event");
            await Wait(tree, 3f);
            Check(ev.Shown > 0.2f && ev.Shown < 0.8f && _e.Visible, $"then fading out ({ev.Shown:0.00})");
            await Wait(tree, 3f);
            Check(ev.Shown == 0f && !_e.Visible, "after the hold and fade-out times: hidden again");

            // seen again mid fade-out: fades back in from where it was
            EnemyAt(near);
            await Wait(tree, 2.5f);
            EnemyAt(far);
            await Wait(tree, 4.2f);
            float midFade = ev.Shown;
            EnemyAt(near);
            await Wait(tree, 0.6f);
            Check(midFade > 0.1f && midFade < 0.9f && ev.Shown > midFade, $"seen again while fading out: fades back in from where it was ({midFade:0.00} to {ev.Shown:0.00})");
            await Wait(tree, 2.2f);

            EnemyAt(far);
            await Wait(tree, 7f);
            rules.RevealAll = true;
            await Wait(tree, 0.2f);
            Check(_e.Visible && _e.Shown == 1f && part.MaterialOverride == partMaterial && !ev.SeenNow, "reveal all: drawn although not seen");
            rules.RevealAll = false;
            await Wait(tree, 0.2f);
            Check(!_e.Visible, "reveal all off: hidden again");
            rules.Enabled = false;
            await Wait(tree, 0.2f);
            Check(_e.Visible && _e.Shown == 1f, "fog of war switched off: every ship drawn");
            rules.Enabled = true;
            await Wait(tree, 0.5f);
            Check(!_e.Visible, "switched back on: hidden again, with no fade");

            rules.PlayerSide = 1;
            await Wait(tree, 0.5f);
            Check(_e.Visible && _e.Shown == 1f && !_p.Visible && !_own.Visible, "playing the other side: its ship is drawn, the former own ships are hidden");
            rules.PlayerSide = 0;
            await Wait(tree, 0.5f);
            Check(_p.Visible && _p.Shown == 1f && !_e.Visible, "back on side 0");

            var ev2 = ev;
            _e.RemoveChild(ev2);
            Check(_e.Visible && _e.Shown == 1f && part.MaterialOverride == partMaterial, "taking a ship out of the fog of war draws it again");
            ev2.QueueFree();
        }
        finally
        {
            Engine.TimeScale = 1.0;
            ShipVision.Sighted -= onSight;
            ShipVision.Lost -= onLost;
        }
        _world.QueueFree();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
