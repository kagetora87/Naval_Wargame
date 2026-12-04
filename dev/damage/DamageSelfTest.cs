using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World;

namespace NavalWargame.Dev.Damage;

/// <summary>
/// Headless check of the damage rules: `godot --headless --path . -- --damage-selftest`. Part A runs the rules on
/// their own (seeded): radii, armour, section destruction, knock-out odds, fire, flooding, damage control, sinking,
/// speed. Part B puts real Ship nodes (LCS 2 model, placeholder warship, small boat) in a scene and feeds them the same
/// events the weapons send (Blasts.Report, DamageSystem.Kinetic), then lets game time run (sped up, never frozen) to
/// watch them settle, slow and sink, and checks that a knocked-out gun refuses to fire. Prints the readouts. Quits.
/// `-- --damage-fill` instead writes every field into the damage settings files (run once after adding fields).
/// </summary>
public static class DamageSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string Lcs2 = "res://ships/hulls/lcs2/lcs2_hull.tres";
    private const string Warship = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string Boat = "res://ships/hulls/small_boat/small_boat_hull.tres";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://ships/hulls/") || f.Path.StartsWith("res://weapons/warheads/") || f.Path.EndsWith("damage_rules.tres"))
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        try
        {
            PartA();
            await PartB(tree);
            await PartC(tree);
            GD.Print("\n--- Readouts ---");
            GD.Print(DamageRules.Load().Readout());
            foreach (var w in WarheadSettings.All()) GD.Print($"\n[{w.DisplayName}]\n{w.Readout()}");
            foreach (var h in HullClassSettings.All()) GD.Print($"\n[{h.DisplayName}]\n{h.Readout()}");
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        GD.Print(_fails == 0 ? "DAMAGE SELFTEST PASS" : $"DAMAGE SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // ---------------------------------------------------------------- A: rules alone
    private static void PartA()
    {
        var r = DamageRules.Load();
        var nsm = WarheadSettings.Load("res://weapons/warheads/nsm_warhead.tres");
        var lm = WarheadSettings.Load("res://weapons/warheads/light_missile_warhead.tres");
        var mg = WarheadSettings.Load("res://weapons/warheads/mg_762_ball.tres");
        var lcs = HullClassSettings.Load(Lcs2);
        var ws = HullClassSettings.Load(Warship);
        GD.Print("--- A: rules ---");
        Check(nsm != null && lm != null && mg != null && lcs != null && ws != null, "settings files load");
        Check(lcs.SectionList.Count == 5, $"LCS 2 has 5 sections ({lcs.SectionList.Count})");
        Check(Mathf.IsEqualApprox(r.BlastRadius(8f), 2f * r.BlastRadius(1f)), $"blast radius grows with the cube root ({r.BlastRadius(1f)} m -> {r.BlastRadius(8f)} m at 8 units)");
        float none = r.ExplosionDamage(nsm, 0f, ArmourClass.None, false), heavy = r.ExplosionDamage(nsm, 0f, ArmourClass.Heavy, false);
        Check(heavy < none, $"heavy armour takes less ({heavy:0} vs {none:0} HP)");
        float half = r.ExplosionDamage(nsm, r.BlastRadius(1f) * 0.5f, ArmourClass.None, false);
        Check(half < none && half > 0f, $"damage falls off with distance ({half:0} HP at half the blast radius)");
        Check(r.ExplosionDamage(nsm, r.FragmentRadius(1f) + 1f, ArmourClass.None, false) == 0f, "nothing beyond the fragment radius");

        // NSM direct hit in the bow: the section goes and takes every system in it down
        var st = new HullState(lcs, r, 7);
        st.DirectHit(0, nsm, belowBreachHeight: false);
        Check(st.Sections[0].Destroyed, $"NSM destroys the LCS 2 bow section ({st.Sections[0].Hp:0} HP left)");
        Check(!st.IsUp("Mk110") && !st.IsUp("MG_P") && !st.IsUp("MG_S") && st.Systems["Mk110"].Permanent, "destroyed bow takes the 57 mm gun and both machine guns down for good");
        Check(st.Sections[0].Breach > 0f, "a destroyed section floods");
        Check(st.IsUp("SeaRAM"), "systems in other sections still up");

        // knock-outs while the section survives: rate matches the rule
        int trials = 2000, ko = 0;
        float expect = r.KnockoutChance(r.ExplosionDamage(lm, 0f, ArmourClass.None, true), lcs.SectionList[2].HitPoints);
        for (int i = 0; i < trials; i++)
        {
            var t = new HullState(lcs, r, (ulong)(1000 + i));
            t.DirectHit(2, lm, false);
            if (!t.Sections[2].Destroyed && !t.IsUp("SeaGiraffe")) ko++;
        }
        float rate = ko / (float)trials;
        Check(Mathf.Abs(rate - expect) < 0.03f, $"light-missile knock-out rate {rate:0.000} vs rule {expect:0.000} (section survives)");

        // a hit above the waterline does not flood; one on it does, and pumps and damage control win against one small hole
        var dry = new HullState(lcs, r, 3);
        dry.DirectHit(3, lm, belowBreachHeight: false);
        Check(dry.Sections[3].Breach == 0f, "hit above the waterline: no breach");
        var wet = new HullState(lcs, r, 3);
        wet.DirectHit(3, lm, belowBreachHeight: true);
        float b0 = wet.Sections[3].Breach;
        float peak = 0f;
        for (int i = 0; i < 600; i++) { wet.Step(1f); peak = Mathf.Max(peak, wet.Water); }
        Check(b0 > 0f && peak > 0f && wet.Water < 0.5f && !wet.Foundering, $"waterline light-missile hit: breach {b0:0.00} t/s, peak {peak:0.0} t, pumped dry, afloat");

        // flooding over time sinks the placeholder warship after two waterline NSM hits
        var sink = new HullState(ws, r, 11);
        sink.DirectHit(3, nsm, true);
        sink.DirectHit(4, nsm, true);
        float tFounder = -1f, tSunk = -1f, trimAt = 0f;
        for (float t = 0f; t < 900f; t += 1f)
        {
            sink.Step(1f);
            if (t % 10f == 0f) GD.Print($"    flood t={t + 1:0} s water={sink.Water:0} t settle={sink.Settle(5f):0.00} m trim={sink.TrimDeg:0.0} deg speed x{sink.SpeedFactor:0.00}");
            if (tFounder < 0f && sink.Foundering) { tFounder = t; trimAt = sink.TrimDeg; }
            if (sink.Sunk) { tSunk = t; break; }
            if (t == 10f) Check(sink.Water > 0f && !sink.Foundering, $"10 s after: {sink.Water:0} t of water, still afloat, settled {sink.Settle(5f):0.00} m");
        }
        Check(tFounder > 10f && tSunk > tFounder, $"two waterline NSM hits aft: founders at {tFounder:0} s, gone under at {tSunk:0} s");
        Check(trimAt > 0f, $"stern-heavy flooding trims stern down (pitch {trimAt:0.0} deg, bow up is positive)");
        Check(sink.SpeedFactor == 0f, "a sinking ship makes no speed");

        // propulsion loss slows the ship
        var slow = new HullState(lcs, r, 5);
        slow.DirectHit(4, nsm, false);
        Check(slow.SpeedFactor < 1f && slow.SpeedFactor > 0f, $"stern destroyed (waterjets lost): speed x{slow.SpeedFactor:0.00}");

        // fire: starts, burns the section, damage control puts it out
        var fire = new HullState(lcs, r, 21);
        int started = 0;
        for (int i = 0; i < 200 && started == 0; i++)
        {
            fire = new HullState(lcs, r, (ulong)(21 + i));
            fire.DirectHit(1, lm, false);
            if (fire.Sections[1].Fire > 0f) started = i + 1;
        }
        Check(started > 0, $"light missile starts a fire (first seed that does: try {started}; chance {r.FireChance(lm, 0f):0.00})");
        float hp0 = fire.Sections[1].Hp;
        int fireOut = -1;
        for (int i = 0; i < 600; i++) { fire.Step(1f); if (fire.Sections[1].Fire <= 0f) { fireOut = i; break; } }
        Check(fire.Sections[1].Hp < hp0 && fireOut > 0, $"fire burned {hp0 - fire.Sections[1].Hp:0} HP and was put out after {fireOut} s");

        // with nobody fighting it, a fire grows and spreads
        int teams = lcs.DamageControlTeams;
        lcs.DamageControlTeams = 0;
        var spread = new HullState(lcs, r, 99);
        spread.DirectHit(2, WarheadSettings.Plain(0.01f), false);
        typeof(HullState).GetMethod("StartFire", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(spread, new object[] { spread.Sections[2] });
        for (int i = 0; i < 590; i++) spread.Step(1f);
        int burning = spread.Sections.Count(s => s.Fire > 0f);
        lcs.DamageControlTeams = teams;
        Check(spread.Sections[2].Fire > 0.9f && burning > 1, $"unfought fire grows to {spread.Sections[2].Fire:0.00} and spreads ({burning} sections burning after 590 s)");

        // damage control repairs a knocked-out system in a surviving section
        var rep = new HullState(lcs, r, 1);
        for (ulong seed = 1; seed < 500; seed++)
        {
            rep = new HullState(lcs, r, seed);
            rep.DirectHit(2, lm, false);
            if (!rep.IsUp("SeaGiraffe") && !rep.Sections[2].Destroyed) break;
        }
        bool down = !rep.IsUp("SeaGiraffe");
        for (int i = 0; i < 900 && !rep.IsUp("SeaGiraffe"); i++) rep.Step(1f);
        Check(down && rep.IsUp("SeaGiraffe"), $"knocked-out radar repaired by damage control (t={rep.Time:0} s)");

        // machine-gun rounds: kinetic only
        var k = new HullState(HullClassSettings.Load(Boat), r, 2);
        for (int i = 0; i < 30; i++) k.Kinetic(0, mg, false);
        Check(Mathf.IsEqualApprox(k.Sections[0].Hp, 100f - 30f * mg.KineticDamage), $"30 machine-gun rounds on a boat: {k.Sections[0].Hp:0}/100 HP");
    }

    // ---------------------------------------------------------------- B: ships in a scene
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: ships in a scene ---");
        var world = new Node3D { Name = "DamageWorld" };
        tree.Root.AddChild(world);
        var lcs = new Ship { Name = "Lcs2", ModelPath = "res://assets/ships/lcs2/lcs2.gltf", HullClassPath = Lcs2, Length = 127.4f, Beam = 22f, Draft = 4.5f, Speed = 12f, Position = new Vector3(0, 0, 0) };
        var ws = new Ship { Name = "Warship", HullClassPath = Warship, Length = 135f, Beam = 17f, Speed = 11f, Position = new Vector3(600, 0, 0) };
        var boat = new Ship { Name = "Boat", HullClassPath = Boat, Length = 9f, Beam = 2.6f, Draft = 0.6f, Speed = 15f, Position = new Vector3(-600, 0, 0) };
        var plain = new Ship { Name = "NoHullClass", Length = 135f, Beam = 17f, Speed = 11f, Position = new Vector3(1200, 0, 0) };
        foreach (var s in new[] { lcs, ws, boat, plain }) world.AddChild(s);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Check(lcs.Damage != null && ws.Damage != null && boat.Damage != null && plain.Damage == null, "ships with a hull class get damage rules, others do not");
        Check(lcs.Rig != null, "LCS 2 model loaded");

        var gun = new Weapons.Gun.NavalGun { Ship = lcs, World = world, Name = "NavalGun" };
        world.AddChild(gun);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Check(gun.Engage(ws), "57 mm gun accepts a fire order while it is up");
        gun.CeaseFire();

        // NSM inside the LCS 2 bow (bow is -Z): the gun goes with the section and refuses orders
        var nsm = Weapons.NsmSettings.Default.Warhead;
        Check(nsm != null && nsm.ExplosionUnits > 0f, "NSM settings point at the NSM warhead file");
        Blasts.Report(world, lcs.GlobalPosition + new Vector3(0, 6, -45), 1f, lcs, nsm);
        Check(lcs.Damage.State.Sections[0].Destroyed && !DamageSystem.IsUp(lcs, "Mk110"), "NSM hit through Blasts.Report destroys the bow and the Mk110");
        Check(!gun.Engage(ws), "knocked-out 57 mm gun refuses the fire order");
        Check(lcs.Damage.State.Sections[4].Hp == lcs.Damage.State.Sections[4].MaxHp, "the stern, 100 m away, is untouched");

        // near miss: a 57 mm burst 6 m off the boat's side reaches it with fragments
        var he = Weapons.Gun.NavalGunSettings.Load().Warhead;
        Blasts.Report(world, boat.GlobalPosition + new Vector3(6f, 2f, 0f), 0.15f, null, he);
        float boatHp = boat.Damage.State.Sections[0].Hp;
        Check(boatHp < 100f, $"57 mm airburst 6 m off the boat: {boatHp:0}/100 HP");
        Blasts.Report(world, boat.GlobalPosition + new Vector3(300f, 2f, 0f), 0.15f, null, he);
        Check(boat.Damage.State.Sections[0].Hp == boatHp, "a burst 300 m away does nothing");
        DamageSystem.Kinetic(boat, boat.GlobalPosition + new Vector3(1.3f, 0.5f, 0f), Weapons.Mg.MachineGunSettings.Load().Warhead);
        Check(boat.Damage.State.Sections[0].Hp < boatHp, "machine-gun strike through DamageSystem.Kinetic");

        // the plain ship without a hull class is ignored
        Blasts.Report(world, plain.GlobalPosition, 1f, plain, nsm);
        Check(DamageSystem.IsUp(plain, "anything"), "ship without hull class: always up");

        // two waterline NSM hits aft on the warship: it settles, trims, slows, founders, goes under (game time sped up)
        float s0 = ws.Speed;
        Blasts.Report(world, ws.ToGlobal(new Vector3(0, 0.3f, 30)), 1f, ws, nsm);
        Blasts.Report(world, ws.ToGlobal(new Vector3(0, 0.3f, 55)), 1f, ws, nsm);
        Engine.TimeScale = 30.0;
        ulong t0 = Time.GetTicksMsec();
        float settleSeen = 0f, trimSeen = 0f, minSpeed = s0;
        while (!ws.Sunk && Time.GetTicksMsec() - t0 < 60000)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            settleSeen = Mathf.Max(settleSeen, ws.DamageSettle);
            trimSeen = Mathf.Max(trimSeen, ws.DamageTrimDeg);
            minSpeed = Mathf.Min(minSpeed, ws.Speed);
        }
        Engine.TimeScale = 1.0;
        GD.Print(ws.Damage.State.Describe());
        Check(ws.Sunk && !ws.Visible, $"warship sank after {ws.Damage.State.Time:0} s of game time");
        Check(settleSeen > ws.Draft && trimSeen > 1f, $"it settled {settleSeen:0.0} m and trimmed stern down {trimSeen:0.0} deg on the way");
        Check(minSpeed < s0 * 0.5f, $"and lost way ({s0:0.0} -> {minSpeed:0.0} m/s)");
        world.QueueFree();
    }

    // ---------------------------------------------------------------- C: real weapons firing
    private static async Task PartC(SceneTree tree)
    {
        GD.Print("--- C: real weapons against small boats under the rules ---");
        var world = new Node3D { Name = "WeaponWorld" };
        tree.Root.AddChild(world);
        var shooter = new Ship { Name = "Shooter", ModelPath = "res://assets/ships/lcs2/lcs2.gltf", HullClassPath = Lcs2, Length = 127.4f, Beam = 22f, Draft = 4.5f, Speed = 0f };
        world.AddChild(shooter);
        System.Environment.SetEnvironmentVariable("DAMAGE_BOATS", "1");
        // ahead of the bow (-Z), slightly to starboard, inside the gun's arcs
        var boatG = Testing.TestBoat.Spawn(world, new Vector3(300f, 0f, -1500f), 90f, 8f, null, null);
        var boatM = Testing.TestBoat.Spawn(world, new Vector3(-400f, 0f, -2500f), 270f, 8f, null, null);
        System.Environment.SetEnvironmentVariable("DAMAGE_BOATS", null);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Check(boatG.Damage != null && boatM.Damage != null, "test boats spawned with DAMAGE_BOATS=1 get the small-boat hull class");

        var gun = new Weapons.Gun.NavalGun { Ship = shooter, World = world, Name = "NavalGun" };
        world.AddChild(gun);
        int gunHits = 0;
        gun.Hit += (sh, tg, at, dmg) => gunHits++;
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Engine.TimeScale = 4.0;
        bool ordered = gun.Engage(boatG, 20);
        ulong t0 = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - t0 < 25000 && (gun.Queued > 0 || Time.GetTicksMsec() - t0 < 4000) && !boatG.Damage.State.Sections[0].Destroyed)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        // let shells in flight arrive
        ulong t1 = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - t1 < 3000) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        var sg = boatG.Damage.State;
        GD.Print($"57 mm vs boat: {gunHits} gun hit events; {sg.Describe()}");
        Check(ordered && sg.Sections[0].Hp < sg.Sections[0].MaxHp, $"57 mm gun firing for real damages the boat through the rules ({sg.Sections[0].Hp:0}/100 HP, {gunHits} gun hit events)");

        var lm = new Weapons.LightMissileLauncher { Ship = shooter, World = world, Name = "LightMissileLauncher" };
        world.AddChild(lm);
        int lmHits = 0;
        lm.Hit += (m, tg, at) => lmHits++;
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        var task = lm.Engage(boatM);
        t0 = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - t0 < 30000 && lmHits == 0)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        t1 = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - t1 < 1500) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        var sm = boatM.Damage.State;
        GD.Print($"light missile vs boat: {lmHits} hit events; {sm.Describe()}");
        Check(lmHits == 0 || sm.Sections[0].Hp < sm.Sections[0].MaxHp, $"light missile hit goes through the rules ({lmHits} hits, boat {sm.Sections[0].Hp:0}/100 HP)");
        Check(lmHits > 0, "light missile reached the boat in the headless run");
        Engine.TimeScale = 1.0;
        world.QueueFree();
    }
}
