using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;

namespace NavalWargame.Scenes;

/// <summary>
/// Fog of war look and frame-rate runs: `-- --capture-fog [tag]` (run with `--fixed-fps 30` for pictures).
/// FOG_RUN=look (default): the second LCS 2 becomes side 1; pictures of it seen, fading out at three stages, hidden,
/// fading back in, and from RTS height. FOG_RUN=fps: frame times with that ship drawn, held mid-fade and hidden.
/// Vision is cut for the run by a land hook that blocks every line of sight (the ships stay where the camera can
/// watch them); game time is never frozen. Everything is put back before the run quits.
/// </summary>
public partial class OceanTest
{
    private async Task RunFogCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "f1";
        string run = System.Environment.GetEnvironmentVariable("FOG_RUN") ?? "look";
        await WaitFrames(20);
        GetTree().ProcessFrame += () => _gameT += (float)GetProcessDeltaTime();
        Ship e = _nsmTarget;
        e.Side = 1;
        var ev = ShipVision.For(e);
        var rules = VisionRules.Load();
        float fadeOut0 = rules.FadeOutTime, fadeIn0 = rules.FadeInTime, check0 = rules.CheckInterval;
        rules.CheckInterval = 0.1f;
        Vector3 f = e.Forward, r = f.Cross(Vector3.Up).Normalized();
        float yaw = YawTo(-f * 0.55f + r * 0.85f);
        void Cut(bool cut) => Sight.LandHeight = cut ? _ => 10000f : null;
        void View(float dist, float pitch) => _rig.SetView(e.GlobalPosition + Vector3.Up * 6f, yaw, dist, pitch);
        async Task Hold(float dist, float pitch, int frames) { for (int i = 0; i < frames; i++) { View(dist, pitch); await WaitFrames(1); } }
        async Task Until(float dist, float pitch, System.Func<bool> done, float maxSeconds = 20f)
        {
            float t0 = _gameT;
            while (!done() && _gameT < t0 + maxSeconds) { View(dist, pitch); await WaitFrames(1); }
        }
        void Say(string name) => GD.Print($"fog {name}: seen {ev.SeenNow} by {Sight.Word(ev.SeenBy)}, drawn {ev.Shown:0.00}, visible {e.Visible}");

        try
        {
            await Until(150f, -14f, () => ev.SeenNow && ev.Shown >= 1f, 6f);
            if (run == "look")
            {
                await Hold(150f, -14f, 10); Say("a"); Grab(tag, "a_seen_150");
                await Hold(600f, -35f, 8); Grab(tag, "b_seen_rts600");
                Cut(true);
                await Until(150f, -14f, () => ev.Shown <= 0.75f); Say("c"); Grab(tag, "c_fadeout_0.75_150");
                await Until(150f, -14f, () => ev.Shown <= 0.5f); Say("d"); Grab(tag, "d_fadeout_0.50_150");
                await Until(150f, -14f, () => ev.Shown <= 0.25f); Say("e"); Grab(tag, "e_fadeout_0.25_150");
                await Until(150f, -14f, () => ev.Shown <= 0f); await Hold(150f, -14f, 30); Say("f"); Grab(tag, "f_hidden_150");
                await Hold(600f, -35f, 8); Grab(tag, "g_hidden_rts600");
                Cut(false);
                await Until(600f, -35f, () => ev.Shown >= 0.5f); Say("h"); Grab(tag, "h_fadein_0.50_rts600");
                await Until(150f, -14f, () => ev.Shown >= 1f); await Hold(150f, -14f, 30); Say("i"); Grab(tag, "i_seen_again_150");
                // close on the superstructure mid-fade: the worst case for see-through parts
                Cut(true);
                await Until(60f, -10f, () => ev.Shown <= 0.5f); Say("j"); Grab(tag, "j_fadeout_0.50_60");
                Cut(false);
                await Until(60f, -10f, () => ev.Shown >= 1f);
            }
            else if (run == "fps")
            {
                async Task Measure(string name, float dist, float pitch, float secs)
                {
                    float sum = 0f; int n = 0; float t0 = _gameT;
                    while (_gameT < t0 + secs) { View(dist, pitch); await WaitFrames(1); sum += (float)GetProcessDeltaTime(); n++; }
                    GD.Print($"fog-fps {name} {sum / Mathf.Max(n, 1) * 1000f:0.00} ms (drawn {ev.Shown:0.00})");
                }
                foreach (var (name, dist, pitch) in new[] { ("close", 150f, -14f), ("rts", 600f, -35f) })
                {
                    await Hold(dist, pitch, 45);
                    await Measure($"{name}-shown", dist, pitch, 3f);
                    Cut(true);
                    await Until(dist, pitch, () => ev.Shown <= 0.5f);
                    rules.FadeOutTime = 100000f; rules.FadeInTime = 100000f;      // hold the fade about half-way for the measurement
                    await Measure($"{name}-midfade", dist, pitch, 3f);
                    rules.FadeOutTime = fadeOut0; rules.FadeInTime = fadeIn0;
                    await Until(dist, pitch, () => ev.Shown <= 0f);
                    await Measure($"{name}-hidden", dist, pitch, 3f);
                    Cut(false);
                    await Until(dist, pitch, () => ev.Shown >= 1f);
                    await Measure($"{name}-shown2", dist, pitch, 3f);
                }
            }
        }
        finally
        {
            Cut(false);
            rules.FadeOutTime = fadeOut0; rules.FadeInTime = fadeIn0; rules.CheckInterval = check0;
        }
        NavalWargame.World.GameQuit.Request(GetTree());
    }
}
