using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.World;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Damage;

namespace NavalWargame.Scenes;

/// <summary>
/// Impact hole review run: `NSM_RUN=hole -- --capture-nsm <tag>` (with --fixed-fps 30). A heavy-missile hit on the
/// target ship's side (full explosion), then close orbits for parallax, RTS views, the fire spread, and a size line-up
/// (HOLE_SIZES=1: heavy, light and a 57 mm cluster). HOLE_METAL=steel makes the target steel. Waits run at 6x time.
/// Shot letters for SHOTS: a-k.
/// </summary>
public partial class OceanTest
{
    private async Task Wait(float until, float scale = 6f)
    {
        Engine.TimeScale = scale;
        await UntilGame(until);
        Engine.TimeScale = 1.0;
    }

    private async Task RunHoleCapture(string tag, Func<string, bool> want)
    {
        var tg = _nsmTarget;
        tg.TargetSpeed = 0f;
        tg.Speed = 0f;
        await WaitFrames(5);
        Vector3 f = tg.Forward;
        Vector3 side = f.Cross(Vector3.Up).Normalized();       // starboard
        if (System.Environment.GetEnvironmentVariable("HOLE_PROBE") == "1")
        {
            for (float fw = -50f; fw <= 50f; fw += 10f)
                for (float h = 1f; h <= 13f; h += 1.5f)
                {
                    var e = HullProbe.Entry(tg, tg.GlobalPosition + side * 20f + f * fw + Vector3.Up * h, -side);
                    if (!e.Ok) { GD.Print($"probe fw={fw} h={h}: miss"); continue; }
                    Vector3 l = e.Point - tg.GlobalPosition;
                    GD.Print($"probe fw={fw} h={h}: lat={l.Dot(side):0.0} y={e.Point.Y:0.0} n.side={e.Normal.Dot(side):0.00} n.y={e.Normal.Y:0.00} mesh={e.Mesh.Name}");
                }
            return;
        }
        Vector3 dir = (-side + f * 0.25f).Normalized();
        float hFw = float.Parse(System.Environment.GetEnvironmentVariable("HOLE_FW") ?? "-8"), hH = float.Parse(System.Environment.GetEnvironmentVariable("HOLE_H") ?? "3.5");
        Vector3 near = tg.GlobalPosition + side * 20f + f * hFw + Vector3.Up * hH;
        Explosion.At(this, near, dir, tg);
        var hole = HoleDamage.Last;
        if (hole == null) { GD.Print("hole run: no hull hit"); return; }
        float t0 = _gameT;
        Vector3 n = hole.GlobalBasis.Z;
        Vector3 Hp() => hole.GlobalPosition;
        if (System.Environment.GetEnvironmentVariable("HOLE_SIZES") == "1")
        {
            Vector3 b = tg.GlobalPosition + side * 20f + Vector3.Up * 3.2f;
            var e1 = HullProbe.Entry(tg, b + f * 14f, -side);
            if (e1.Ok) HoleDamage.Apply(tg, e1, -side, HoleSpec.LightMissile());
            var rng = new RandomNumberGenerator { Seed = 5 };
            for (int i = 0; i < 9; i++)
            {
                var e2 = HullProbe.Entry(tg, b + f * (24f + rng.RandfRange(-1.5f, 1.5f)) + Vector3.Up * rng.RandfRange(-1f, 1.2f), -side);
                if (e2.Ok) HoleDamage.Apply(tg, e2, -side, HoleSpec.Gun());
            }
        }
        float yawFront = YawTo(n + f * 0.6f), yawAft = YawTo(n - f * 0.6f), yawN = YawTo(n);
        await Wait(t0 + 0.4f, 1f);
        if (want("a")) await NsmShot($"{tag}_a_I0.4_300m", Hp(), YawTo(n * 0.8f + f * 0.5f), 300f, -35f);
        await Wait(t0 + 4f);
        if (want("b")) await NsmShot($"{tag}_b_I4_close_fwd", Hp(), yawFront, 22f, -12f);
        if (want("c")) await NsmShot($"{tag}_c_I4_close_aft", Hp(), yawAft, 22f, -12f);
        if (!"defghijklmn".Any(c => want(c.ToString()))) return;
        await Wait(t0 + 12f);
        if (want("d")) await NsmShot($"{tag}_d_I12_300m", Hp(), YawTo(n * 0.8f + f * 0.5f), 300f, -35f);
        if (want("e")) await NsmShot($"{tag}_e_I12_45m", Hp(), yawN, 45f, -18f);
        if (!"fghijklmn".Any(c => want(c.ToString()))) return;
        await Wait(t0 + 30f);
        if (want("f")) await NsmShot($"{tag}_f_I30_close_low", Hp(), YawTo(n + f * 0.3f), 18f, 5f);
        if (want("g")) await NsmShot($"{tag}_g_I30_close_high", Hp(), YawTo(n - f * 0.2f), 18f, -40f);
        if (!"hijklmn".Any(c => want(c.ToString()))) return;
        await Wait(t0 + 70f);
        if (want("h")) await NsmShot($"{tag}_h_I70_120m", Hp() + Vector3.Up * 4f, yawN, 120f, -20f);
        if (want("i")) await NsmShot($"{tag}_i_I70_45m", Hp() + Vector3.Up * 3f, yawFront, 50f, -15f);
        if (want("j")) await NsmShot($"{tag}_j_I70_800m", Hp(), YawTo(n * 0.8f + f * 0.5f), 800f, -35f);
        if (want("k")) await NsmShot($"{tag}_k_I70_top", Hp(), yawN, 60f, -75f);
        if (System.Environment.GetEnvironmentVariable("HOLE_SIZES") == "1" && want("l"))
            await NsmShot($"{tag}_l_I70_sizes", tg.GlobalPosition + side * 15f + f * 8f + Vector3.Up * 4f, YawTo(side + f * 0.15f), 34f, -8f);
        // across the wind, low: shows the column's lean, widening and meander
        Vector3 wv = NavalWargame.Weapons.Fx.Fx.WindVelocity(1f) - tg.Forward * tg.Speed;
        Vector3 cross = new Vector3(-wv.Z, 0f, wv.X).Normalized();
        if (want("m")) await NsmShot($"{tag}_m_I70_crosswind_400m", Hp() + Vector3.Up * 40f, YawTo(cross), 400f, -6f);
        if (want("n")) { await Wait(t0 + 74f); await NsmShot($"{tag}_n_I74_crosswind_400m", Hp() + Vector3.Up * 40f, YawTo(cross), 400f, -6f); }
    }
}
