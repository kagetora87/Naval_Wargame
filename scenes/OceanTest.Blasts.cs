using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons;

namespace NavalWargame.Scenes;

/// <summary>
/// Explosion family review run (graphics only, nothing is reported to the damage rules):
/// `NSM_RUN=blast BLAST_PART=<part> -- --capture-nsm <tag>` with `--fixed-fps 30` so shot times are game seconds.
/// Parts: ship (S1-S5 one after another on the stopped Type 054B, timed shots), ladder (S1-S5 at once along the
/// hull, RTS view), uw (U2 under the keel, then U1, U3 and a missile bursting on the water in open sea),
/// splash (W1/W2/W3 salvos side by side and a missile skimming into the sea; foam afterwards).
/// </summary>
public partial class OceanTest
{
    private async Task RunBlastCapture(string tag, Func<string, bool> want)
    {
        string part = System.Environment.GetEnvironmentVariable("BLAST_PART") ?? "ship";
        var tg = _nsmTarget;
        tg.TargetSpeed = 0f;
        tg.Speed = 0f;
        await WaitFrames(5);
        Vector3 f = tg.Forward;
        Vector3 side = f.Cross(Vector3.Up).Normalized();     // starboard
        Vector3 c = tg.GlobalPosition;
        Vector3 into = (-side + f * 0.15f).Normalized();

        if (part == "ship")
        {
            var tiers = new[] { ShipBlastTier.Light, ShipBlastTier.Medium, ShipBlastTier.Heavy, ShipBlastTier.VeryHeavy, ShipBlastTier.Massive };
            float[] fw = { 52f, 30f, 6f, -20f, -38f };
            for (int i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                string name = tier.ToString();
                Vector3 hit = c + f * fw[i] + side * 20f + Vector3.Up * 4.5f;
                Explosion.Visual(this, hit, into, tg, tier, secondary: false);
                GD.Print($"blast {name} at fw {fw[i]}");
                float t0 = _gameT;
                float z = BlastFx.SizeOf(tier);
                Vector3 focus = c + f * fw[i] + side * 6f + Vector3.Up * (12f + 22f * z);
                float dist = 90f + 130f * z;
                float yaw = YawTo(side + f * 0.35f);
                float[] times = tier == ShipBlastTier.Massive ? new[] { 0.1f, 0.45f, 1.0f, 2.0f, 4f, 10f } : new[] { 0.25f, 1.2f, 4f };
                foreach (float st in times)
                {
                    await UntilGame(t0 + st);
                    if (want(name)) await NsmShot($"{tag}_ship_{i + 1}{name}_T{st:0.00}", focus, yaw, dist, -8f);
                }
                if (tier == ShipBlastTier.Massive)
                {
                    await Wait(t0 + 14f, 3f);
                    await NsmShot($"{tag}_ship_5Massive_T14_rts", c, YawTo(side + f * 0.6f), 520f, -32f);
                }
                else await Wait(t0 + 12f, 6f);
            }
        }
        else if (part == "flicker")
        {
            // smoke-over-smoke flicker: two big blasts, then a slow orbit with every frame saved (A/B with FX_OLD_SORT=1)
            _rig.SetView(c + Vector3.Up * 50f, YawTo(side + f * 0.2f), 420f, -12f);
            await WaitFrames(2);
            Explosion.Visual(this, c + f * 10f + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.Massive, secondary: false);
            Explosion.Visual(this, c - f * 35f + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.VeryHeavy, secondary: false);
            float t0 = _gameT;
            await UntilGame(t0 + 6f);
            string mode = Weapons.Fx.Fx.OldSort ? "old" : "new";
            float yaw0 = YawTo(side + f * 0.2f);
            for (int k = 0; k < 40; k++)
            {
                _rig.SetView(c + Vector3.Up * 50f, yaw0 + k * 0.35f, 420f, -12f);
                await WaitFrames(1);
                GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_flicker_{mode}_{k:00}.png");
            }
        }
        else if (part == "offscreen")
        {
            // does a blast that goes off out of view play while unseen? Camera faces away at detonation, turns after 3 s.
            // A/B: FX_BURST_CULL=1 (tight visibility boxes) vs default (bursts always process)
            string mode = Weapons.Fx.Fx.BurstCull ? "cull" : "always";
            _rig.SetView(c - side * 600f, YawTo(-side), 300f, -10f);
            await WaitFrames(2);
            Explosion.Visual(this, c + side * 20f + Vector3.Up * 4.5f, into, tg, ShipBlastTier.Heavy, secondary: false);
            float t0 = _gameT;
            await UntilGame(t0 + 3f);
            await NsmShot($"{tag}_offscreen_{mode}_T3", c + Vector3.Up * 20f, YawTo(side + f * 0.3f), 260f, -8f);
            await WaitFrames(15);
            await NsmShot($"{tag}_offscreen_{mode}_T3.5", c + Vector3.Up * 20f, YawTo(side + f * 0.3f), 260f, -8f);
        }
        else if (part == "ladder")
        {
            var tiers = new[] { ShipBlastTier.Light, ShipBlastTier.Medium, ShipBlastTier.Heavy, ShipBlastTier.VeryHeavy, ShipBlastTier.Massive };
            float[] fw = { 52f, 30f, 6f, -20f, -42f };
            for (int i = 0; i < tiers.Length; i++)
                Explosion.Visual(this, c + f * fw[i] + side * 20f + Vector3.Up * 4.5f, into, tg, tiers[i], secondary: false);
            float t0 = _gameT;
            foreach (float st in new[] { 0.5f, 1.5f, 5f })
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_ladder_T{st:0.0}", c + Vector3.Up * 30f, YawTo(side + f * 0.1f), 470f, -14f);
            }
        }
        else if (part == "uw")
        {
            // U2 under the keel amidships
            BlastFx.Underwater(this, c + side * 3f, UnderwaterBlastKind.Shallow);
            Sfx.Play(this, Sfx.TorpedoDetonation, c with { Y = 0.5f });
            float t0 = _gameT;
            foreach (float st in new[] { 0.1f, 0.5f, 1.2f, 2.2f, 3.5f, 6f, 12f })
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_uw_U2_T{st:0.0}", c + Vector3.Up * 40f, YawTo(side + f * 0.3f), 380f, -9f);
                if (Math.Abs(st - 2.2f) < 0.01f) await NsmShot($"{tag}_uw_U2_T2.2_rts", c, YawTo(side - f * 0.4f), 650f, -35f);
            }
            await Wait(t0 + 30f, 6f);
            await NsmShot($"{tag}_uw_U2_T30_foam", c, YawTo(side), 420f, -45f);
            // U1, U3 and a missile bursting on the sea, side by side in open water off the starboard beam
            Vector3 o = c + side * 700f;
            Vector3 a = o - f * 160f, b = o, d = o + f * 160f;
            BlastFx.Underwater(this, a, UnderwaterBlastKind.NearMiss);
            BlastFx.Underwater(this, b, UnderwaterBlastKind.Deep);
            var water = new Explosion { OnShip = false, Size = 1f, TopLevel = true, Position = d + Vector3.Up * 1f, Dir = -side };
            AddChild(water);
            float t1 = _gameT;
            foreach (float st in new[] { 0.3f, 1.0f, 2.0f, 3.5f, 6f })
            {
                await UntilGame(t1 + st);
                await NsmShot($"{tag}_uw_U1-U3-burst_T{st:0.0}", o + Vector3.Up * 20f, YawTo(-side), 520f, -8f);
            }
            await Wait(t1 + 20f, 6f);
            await NsmShot($"{tag}_uw_U1-U3-burst_T20_foam", o, YawTo(-side), 520f, -40f);
        }
        else if (part == "splash")
        {
            // three salvos side by side 450 m off the starboard beam: 57 mm (6), 127 mm (4), 155 mm+ (3)
            Vector3 o = c + side * 450f;
            var rng = new RandomNumberGenerator { Seed = 11 };
            Vector3 shotDir = (-side + Vector3.Down * 0.3f).Normalized();
            void Salvo(Vector3 at, SplashTier t, int n, float spread)
            {
                for (int k = 0; k < n; k++)
                {
                    Vector3 p = at + f * rng.RandfRange(-spread, spread) + side * rng.RandfRange(-spread, spread) * 0.5f;
                    BlastFx.Splash(this, p, t, rng.Randf(), shotDir);
                }
            }
            Salvo(o - f * 120f, SplashTier.Small, 6, 14f);
            Salvo(o, SplashTier.Medium, 4, 26f);
            Salvo(o + f * 130f, SplashTier.Heavy, 3, 35f);
            // a missile without warhead skimming into the sea at speed (raking sheet)
            Vector3 m = o + f * 260f;
            Splash.Water(this, m, 0.45f, f);
            BlastFx.Sheet(this, m, f, 45f, 9f);
            float t0 = _gameT;
            foreach (float st in new[] { 0.3f, 0.8f, 1.6f, 3.0f, 6f })
            {
                await UntilGame(t0 + st);
                await NsmShot($"{tag}_splash_T{st:0.0}", o + f * 70f + Vector3.Up * 12f, YawTo(-side - f * 0.15f), 330f, -7f);
                if (Math.Abs(st - 0.8f) < 0.01f)
                    await NsmShot($"{tag}_splash_W1_close_T0.8", o - f * 120f + Vector3.Up * 2f, YawTo(-side), 45f, -5f);
                if (Math.Abs(st - 1.6f) < 0.01f)
                    await NsmShot($"{tag}_splash_W3_close_T1.6", o + f * 130f + Vector3.Up * 15f, YawTo(-side), 150f, -5f);
            }
            await Wait(t0 + 15f, 6f);
            await NsmShot($"{tag}_splash_T15_foam", o + f * 70f, YawTo(-side - f * 0.15f), 380f, -40f);
        }
    }
}
