using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Weapons.Gun;
using NavalWargame.Weapons.Mg;
using NavalWargame.Weapons.Parts;
using NavalWargame.World;

namespace NavalWargame.Dev.Parts;

/// <summary>
/// Headless check of the phase 1 rules: `godot --headless --path . -- --parts-selftest`. Part A checks the part files
/// (the two guns' parts give the numbers the guns had before, range tables, magazine). Part B flies rounds at boxes of
/// the reference target sizes and compares the share that hits with the readout's chance per round. Part C checks
/// that a rough sea widens the spread. Part D fires the real 57 mm gun and the machine guns in a scene (spread as
/// flown, older boat counters off under the damage rules and still on without them), with game time sped up (never
/// frozen). Prints the readouts. Quits with exit code 1 on any failure.
/// `-- --parts-fill` instead writes every field into the part and gun settings files (run once after adding fields).
/// </summary>
public static class PartsSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://weapons/parts/") || f.Path.StartsWith("res://weapons/gun/") || f.Path.StartsWith("res://weapons/mg/"))
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        try
        {
            PartA();
            PartB();
            PartC();
            await PartD(tree);
            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[Hit rules]\n{HitRules.Load().Readout()}");
            var gun = NavalGunSettings.Load(); var mg = MachineGunSettings.Load();
            GD.Print($"\n[{gun.Projectile.DisplayName}]\n{gun.Projectile.Readout()}");
            GD.Print($"\n[{gun.MountPart.DisplayName}]\n{gun.MountPart.Readout()}");
            GD.Print($"\n[{gun.MagazinePart.DisplayName}]\n{gun.MagazinePart.Readout()}");
            GD.Print($"\n[{gun.DisplayName}]\n{gun.Readout()}");
            GD.Print($"\n[{mg.Projectile.DisplayName}]\n{mg.Projectile.Readout()}");
            GD.Print($"\n[{mg.DisplayName}]\n{mg.Readout()}");
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        Engine.TimeScale = 1.0;
        GD.Print(_fails == 0 ? "PARTS SELFTEST PASS" : $"PARTS SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // ---------------------------------------------------------------- A: part files
    private static void PartA()
    {
        GD.Print("--- A: part files ---");
        var gun = NavalGunSettings.Load(); var mg = MachineGunSettings.Load();
        var p = gun.Projectile; var m = gun.MountPart; var mag = gun.MagazinePart;
        Check(ResourceLoader.Exists(gun.ProjectileFile) && ResourceLoader.Exists(gun.MountFile) && ResourceLoader.Exists(gun.MagazineFile), "57 mm gun: its three part files exist");
        Check(ResourceLoader.Exists(mg.ProjectileFile) && ResourceLoader.Exists(mg.MountFile) && ResourceLoader.Exists(mg.MagazineFile), "machine gun: its three part files exist");
        // the numbers both guns had before the parts
        Check(Mathf.Abs(p.DragK - 0.000125f) < 2e-7f && p.MuzzleVelocity == 1035f && p.SelfDestructTime == 25f, $"57 mm round flies as before (drag factor {p.DragK:0.0000000}, 1035 m/s)");
        Check(m.RateOfFire == 220f && Mathf.IsEqualApprox(m.TotalSpreadMrad, Mathf.Sqrt(0.4f * 0.4f + 1.2f * 1.2f)) && m.TrainSpeed == 57f && m.ElevSpeed == 44f && m.LimitsFromModel, $"Mk 110 mount as before (220 rounds/min, spread {m.TotalSpreadMrad:0.00} mrad)");
        Check(mag.Capacity == 120 && mag.ReloadTime == 60f, "57 mm ready rounds as before (120, 60 s)");
        var q = mg.Projectile; var mm = mg.MountPart; var mb = mg.MagazinePart;
        Check(Mathf.Abs(q.DragK - 0.0006f) < 2e-6f && q.MuzzleVelocity == 890f && q.SelfDestructTime == 6f && q.SpentSpeed == 120f, $"machine-gun round flies as before (drag factor {q.DragK:0.000000})");
        Check(mm.RateOfFire == 500f && mm.TotalSpreadMrad == 4f && mm.TrainArc(1f) == (-20f, 150f) && mm.TrainArc(-1f) == (-150f, 20f) && mm.RestTrain == 90f, "machine-gun mount as before (500 rounds/min, 4 mrad, arcs mirrored to port)");
        Check(mb.Capacity == 100 && mb.ReloadTime == 8f, "machine-gun box as before (100, 8 s)");
        Check(gun.Warhead != null && mg.Warhead != null, "both rounds carry a warhead file for the damage rules");
        Check(ReferenceEquals(gun.Projectile, PartFiles.Load<ProjectileSettings>(gun.ProjectileFile)), "every user of a part file gets the same live copy");

        var (max, el, _) = p.MaxRange();
        Check(max > 8500f && el > 5f, $"57 mm round reaches {max / 1000f:0.0} km at {el:0.#} deg before self-destruct");
        var (e2, t2) = p.Solve(4000f, 0f);
        var tr = p.Trajectory(e2, 4000f);
        Check(tr.reached && Mathf.Abs(tr.h) < 0.5f && t2 > 4000f / 1035f, $"firing solution to 4 km: {Mathf.RadToDeg(e2):0.00} deg, {t2:0.00} s, lands within {Mathf.Abs(tr.h):0.00} m");
        float heavy = new ProjectileSettings { Mass = p.Mass * 2f, Calibre = p.Calibre, FormFactor = p.FormFactor, MuzzleVelocity = p.MuzzleVelocity }.Trajectory(e2, 4000f).v;
        Check(heavy > tr.v, $"a heavier round of the same calibre keeps its speed better ({tr.v:0} vs {heavy:0} m/s at 4 km)");

        // magazine
        var set = new MagazineSettings { Capacity = 3, ReloadTime = 2f, Reserve = 4 };
        var mz = new Magazine(set);
        bool started = false;
        for (int i = 0; i < 3; i++) started = mz.Take();
        Check(started && mz.Empty && mz.Reloading, "magazine: last ready round starts the refill");
        mz.Tick(1f, canReload: false);
        Check(mz.ReloadLeft == 2f, "magazine: no refill while nobody can reload");
        bool done = mz.Tick(2.1f);
        Check(done && mz.Rounds == 3 && mz.Reserve == 1, "magazine: refilled from the reserve (3 ready, 1 left below)");
        for (int i = 0; i < 3; i++) mz.Take();
        mz.Tick(3f);
        Check(mz.Rounds == 1 && mz.Reserve == 0, "magazine: a part refill when the reserve runs short");
        mz.Take();
        Check(mz.OutOfAmmo && !mz.Reloading, "magazine: out of ammunition when the reserve is gone");
        var endless = new Magazine(new MagazineSettings { Capacity = 2, ReloadTime = 1f, Reserve = 0 });
        endless.Take(); endless.Take(); endless.Tick(1.5f);
        Check(endless.Rounds == 2 && !endless.OutOfAmmo, "magazine: reserve 0 means unlimited refills");
    }

    // ---------------------------------------------------------------- B: flown rounds against the chance table
    /// <summary>Share of n rounds, flown with the projectile's own flight and a normal error of spread mrad, that
    /// pass through a box of the target's size at this range, seen from random bearings.</summary>
    private static float Flown(ProjectileSettings p, float spreadMrad, float range, float len, float beam, float height, int n, RandomNumberGenerator rng)
    {
        float sigma = spreadMrad * 0.001f;
        float mid = height * 0.5f;
        var (el, _) = p.Solve(range, mid);
        float k = p.DragK;
        int hits = 0;
        for (int i = 0; i < n; i++)
        {
            float bearing = rng.Randf() * Mathf.Tau;
            Vector3 fwd = new(Mathf.Sin(bearing), 0f, Mathf.Cos(bearing)), side = new(fwd.Z, 0f, -fwd.X);
            Vector3 aim = new(0f, Mathf.Sin(el), -Mathf.Cos(el));
            Vector3 right = aim.Cross(Vector3.Up).Normalized(), up = right.Cross(aim).Normalized();
            Vector3 dir = (aim + right * Gauss(rng) * sigma + up * Gauss(rng) * sigma).Normalized();
            Vector3 pos = Vector3.Zero, vel = dir * p.MuzzleVelocity, c = new(0f, 0f, -range);
            float reach = len * 0.5f + beam + 5f;
            // coarse steps to the target's neighbourhood, fine steps through it
            for (int s = 0; s < 200000; s++)
            {
                bool near = pos.Z < -range + reach + 30f;
                Vector3 p0 = pos;
                p.Step(ref pos, ref vel, near ? 0.0005f : 0.01f, k);
                if (near)
                {
                    Vector3 d = pos - c;
                    if (Mathf.Abs(d.Dot(fwd)) <= len * 0.5f && Mathf.Abs(d.Dot(side)) <= beam * 0.5f && pos.Y >= 0f && pos.Y <= height) { hits++; break; }
                }
                if (pos.Y < -1f || pos.Z < -range - reach) break;
            }
        }
        return (float)hits / n;
    }

    private static float Gauss(RandomNumberGenerator r) => Mathf.Sqrt(-2f * Mathf.Log(Mathf.Max(r.Randf(), 1e-6f))) * Mathf.Cos(Mathf.Tau * r.Randf());

    private static void PartB()
    {
        GD.Print("--- B: flown rounds against the chance per round ---");
        var gun = NavalGunSettings.Load(); var mg = MachineGunSettings.Load();
        var rng = new RandomNumberGenerator { Seed = 12345 };
        var targets = TargetSizeSettings.All();
        Check(targets.Count >= 3, $"{targets.Count} reference targets");
        var boat = targets.First(t => t.Length < 25f);
        var ship = targets.Last();
        var cases = new (string name, ProjectileSettings p, float spread, float range, TargetSizeSettings t)[]
        {
            ("57 mm", gun.Projectile, gun.MountPart.TotalSpreadMrad, 2000f, boat),
            ("57 mm", gun.Projectile, gun.MountPart.TotalSpreadMrad, 8000f, boat),
            ("57 mm", gun.Projectile, gun.MountPart.TotalSpreadMrad, 8000f, ship),
            ("57 mm, 6 mrad", gun.Projectile, 6f, 8000f, ship),
            ("machine gun", mg.Projectile, mg.MountPart.TotalSpreadMrad, 500f, boat),
            ("machine gun", mg.Projectile, mg.MountPart.TotalSpreadMrad, 1000f, boat),
        };
        foreach (var c in cases)
        {
            var (el, _) = c.p.Solve(c.range, 0f);
            float fall = c.p.Trajectory(el, c.range).fall;
            float table = HitRules.GunChance(c.spread, c.range, c.t.Length, c.t.Beam, c.t.Height, fall);
            float flown = Flown(c.p, c.spread, c.range, c.t.Length, c.t.Beam, c.t.Height, 1500, rng);
            Check(Mathf.Abs(table - flown) < 0.05f + 0.1f * table, $"{c.name} at {c.range / 1000f:0.#} km vs {c.t.DisplayName}: table {table * 100f:0.0}%, flown {flown * 100f:0.0}% of 1500 rounds");
        }
        float near = HitRules.GunChance(1.26f, 2000f, 9f, 2.6f, 1.5f, 0.02f), far = HitRules.GunChance(1.26f, 6000f, 9f, 2.6f, 1.5f, 0.02f);
        float big = HitRules.GunChance(1.26f, 6000f, 127f, 22f, 12f, 0.02f), wide = HitRules.GunChance(4f, 6000f, 127f, 22f, 12f, 0.02f);
        float prox = HitRules.GunChance(1.26f, 6000f, 9f, 2.6f, 1.5f, 0.02f, 5f);
        Check(near > far && big > far && big > wide && prox > far, $"chance falls with range ({near:0.00} > {far:0.00}), rises with target size ({big:0.00}), falls with spread ({wide:0.00}), rises with a proximity fuze ({prox:0.00})");
        Check(Mathf.IsEqualApprox(HitRules.BurstChance(0.2f, 5), 1f - Mathf.Pow(0.8f, 5)), $"a burst of 5 at 20% per round scores {HitRules.BurstChance(0.2f, 5) * 100f:0}% of the time");
    }

    // ---------------------------------------------------------------- C: sea state
    private static void PartC()
    {
        GD.Print("--- C: sea state widens the spread ---");
        var s = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        var m = NavalGunSettings.Load().MountPart;
        Conditions.Use(s);
        try
        {
            s.SeaStateFromWind = false; s.SeaState = s.CalmSeaState;
            float calm = HitRules.SpreadNow(m);
            Check(Mathf.IsEqualApprox(calm, m.TotalSpreadMrad), $"calm sea: spread {calm:0.00} mrad, the mount's own");
            s.SeaState = 7; s.GunSpreadPerSeaState = 0.25f;
            float rough = HitRules.SpreadNow(m);
            Check(Mathf.IsEqualApprox(rough, m.TotalSpreadMrad * Conditions.GunSpreadFactor) && rough > calm, $"sea state 7: spread {rough:0.00} mrad (x{Conditions.GunSpreadFactor:0.00})");
            string table = NavalGunSettings.Load().Readout();
            Check(table.Contains("sea state 7"), "the gun's readout says the sea state is counted");
        }
        finally { Conditions.Use(null); }
    }

    // ---------------------------------------------------------------- D: the real guns in a scene
    private static async Task Frames(SceneTree tree, Func<bool> until, int maxMs)
    {
        ulong t0 = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - t0 < (ulong)maxMs && !until())
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task PartD(SceneTree tree)
    {
        GD.Print("--- D: the real guns in a scene ---");
        var world = new Node3D { Name = "PartsWorld" };
        tree.Root.AddChild(world);
        var shooter = new Ship { Name = "Shooter", ModelPath = "res://assets/ships/lcs2/lcs2.gltf", Length = 127.4f, Beam = 22f, Draft = 4.5f, Speed = 0f };
        world.AddChild(shooter);
        System.Environment.SetEnvironmentVariable("DAMAGE_BOATS", "1");
        var ruled = Testing.TestBoat.Spawn(world, new Vector3(200f, 0f, -1200f), 90f, 0f, null, null);
        System.Environment.SetEnvironmentVariable("DAMAGE_BOATS", null);
        var plain = Testing.TestBoat.Spawn(world, new Vector3(-200f, 0f, -1200f), 270f, 0f, null, null);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Check(DamageSystem.Governs(ruled) && !DamageSystem.Governs(plain), "one boat under the damage rules, one without a hull class");

        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false; cond.SeaState = cond.CalmSeaState;
        Conditions.Use(cond);
        try
        {
            var gun = new NavalGun { Ship = shooter, World = world, Name = "NavalGun" };
            world.AddChild(gun);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var mount = gun.Settings.MountPart;

            // spread as flown: angle between each round's launch direction and the firing solution
            var off = new List<float>();
            Ship aimed = plain;
            gun.Fired += (sh, tg) => off.Add(sh.Vel.Normalized().AngleTo(gun.FiringSolution(aimed, out _)) * 1000f);
            int plainHits = 0, plainDisabled = 0, ruledDisabled = 0; float ruledShare = 0f; int ruledHits = 0;
            gun.Hit += (sh, tg, at, dmg) => { if (tg == plain) plainHits++; else if (tg == ruled) { ruledHits++; ruledShare += dmg; } };
            gun.BoatDisabled += b => { if (b == plain) plainDisabled++; else if (b == ruled) ruledDisabled++; };
            Engine.TimeScale = 4.0;

            int before = gun.Rounds;
            bool ordered = gun.Engage(plain, 40);
            await Frames(tree, () => off.Count >= 40, 30000);
            await Frames(tree, () => gun.Shells.Count == 0, 8000);
            // each axis is normal with sigma = spread, so the mean square of the angle is 2 sigma^2
            float calm = Mathf.Sqrt(off.Sum(a => a * a) / Mathf.Max(off.Count, 1) / 2f);
            Check(ordered && off.Count == 40 && gun.Rounds == before - 40, $"57 mm gun fired 40 rounds from the magazine part ({gun.Rounds} of {gun.Magazine.S.Capacity} left)");
            Check(Mathf.Abs(calm - mount.TotalSpreadMrad) < mount.TotalSpreadMrad * 0.3f, $"calm sea: rounds leave with {calm:0.00} mrad of spread (mount {mount.TotalSpreadMrad:0.00})");
            Check(plainHits >= gun.Settings.BurstsToDisableBoat && plainDisabled == 1, $"boat without a hull class: the older counter still disables it ({plainHits} bursts in reach, disabled {plainDisabled}x)");

            cond.SeaState = 7; cond.GunSpreadPerSeaState = 0.5f;
            off.Clear(); aimed = ruled;
            float hp0 = ruled.Damage.State.Sections[0].Hp;
            gun.Engage(ruled, 40);
            await Frames(tree, () => off.Count >= 40 || DamageSystem.Finished(ruled), 30000);
            await Frames(tree, () => gun.Shells.Count == 0, 8000);
            float rough = Mathf.Sqrt(off.Sum(a => a * a) / Mathf.Max(off.Count, 1) / 2f);
            float want = HitRules.SpreadNow(mount);
            Check(off.Count >= 8 && Mathf.Abs(rough - want) < want * 0.4f && rough > calm * 1.5f, $"sea state 7 (x{Conditions.GunSpreadFactor:0.0}): rounds leave with {rough:0.00} mrad of spread (rule {want:0.00}), {off.Count} rounds");
            var st = ruled.Damage.State;
            Check(st.Sections[0].Hp < hp0, $"boat under the rules: damaged through the rules ({st.Sections[0].Hp:0}/{hp0:0} HP, {ruledHits} bursts in reach)");
            Check(ruledShare == 0f && ruledDisabled == (DamageSystem.Finished(ruled) ? 1 : 0), $"boat under the rules: the older burst counter stays out of it (finished: {DamageSystem.Finished(ruled)}, disabled events {ruledDisabled})");
            cond.SeaState = cond.CalmSeaState;

            // machine guns: a gun with a gunner at the grips, firing at a boat under the rules
            System.Environment.SetEnvironmentVariable("DAMAGE_BOATS", "1");
            var boatM = Testing.TestBoat.Spawn(world, new Vector3(250f, 0f, -150f), 0f, 0f, null, null);
            System.Environment.SetEnvironmentVariable("DAMAGE_BOATS", null);
            var crew = new Crew.ShipCrew { Ship = shooter, World = world, Name = "Crew" };
            world.AddChild(crew);
            var mgun = new MachineGun
            {
                Ship = shooter, World = world, Side = 1f, Name = "MG_S",
                Mount = new Transform3D(Basis.Identity, new Vector3(4f, 7f, -26f)),
            };
            world.AddChild(mgun);
            crew.ManGun(mgun);
            int mgFired = 0, mgHits = 0;
            mgun.Fired += () => mgFired++;
            mgun.Hit += (t, at) => mgHits++;
            await Frames(tree, () => mgun.Manned, 20000);
            Check(mgun.Manned, "machine gun manned");
            float mhp0 = boatM.Damage.State.Sections[0].Hp;
            int box = mgun.Rounds;
            bool mgOrdered = mgun.Engage(boatM, 60);
            await Frames(tree, () => mgFired >= 60, 30000);
            await Frames(tree, () => false, 1500);
            var ms = boatM.Damage.State;
            Check(mgOrdered && mgFired == 60 && mgun.Rounds == box - 60, $"machine gun fired 60 rounds from its box part ({mgun.Rounds} of {mgun.Magazine.S.Capacity} left)");
            Check(mgHits > 0 && ms.Sections[0].Hp < mhp0, $"machine gun at 300 m: {mgHits} of 60 rounds hit; boat {ms.Sections[0].Hp:0}/{mhp0:0} HP through the rules");
            float per = HitRules.GunChance(HitRules.SpreadNow(mgun.Settings.MountPart), 300f, 9f, 2.8f, 1.5f, 0.01f);
            GD.Print($"       (table for a small boat at 300 m: {per * 100f:0}% per round; this boat was beam-on)");
            mgun.Engage(boatM, 100);
            await Frames(tree, () => mgun.Reloading, 30000);
            Check(mgun.Reloading && mgun.Queued == 0, "machine gun: empty box starts the reload and ends the burst");
        }
        finally
        {
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }
        world.QueueFree();
    }
}
