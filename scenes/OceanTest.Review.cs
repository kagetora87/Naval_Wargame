using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Review;
using NavalWargame.World;

namespace NavalWargame.Scenes;

/// <summary>
/// `--capture-review &lt;class&gt; [tag]`: the standard ship review (ships/review/ShipReview.cs) for any ship class, then quit.
/// Classes with a sandbox flag (--zumwalt, --renhai, ...) are reviewed in their sandbox slot with their full fit; any other
/// class (or a res:// model path) is spawned stopped in open water. The old per-ship modes (`--capture-zumwalt &lt;tag&gt;`,
/// `--capture-lha`, ...) now run this too. Environment: REVIEW_SETS=standard,ref,detail,rig (default all),
/// REVIEW_ONLY=hangar,bow (name filter), REVIEW_PNG=1, REVIEW_SPEED=kn, REVIEW_ISOLATE=0 (keep traffic; by default nearby ships stop and
/// the reviewed ship moves to clear water). Pictures: captures/mcp/review/&lt;class&gt;/&lt;tag&gt;/.
/// Docs: docs/workflows/ship-review.md.
/// </summary>
public partial class OceanTest
{
    private async Task RunShipReview(string cls, string tag = null, bool legacy = false)
    {
        await WaitSeconds(3f);   // let the ocean, foam and wakes settle
        string[] args = OS.GetCmdlineUserArgs();
        if (legacy) tag = args.Length > 1 ? args[^1] : "r1";
        var spec = ReviewClass.Resolve(cls);
        Ship s = ShipReview.Find(cls);
        if (s == null && spec != null)
            s = ShipReview.Spawn(this, spec, _ocean, _islands, _ships.Count > 0 ? _ships[0].GlobalPosition : Vector3.Zero);
        if (s == null)
        {
            GD.PushError($"review: no ship or class '{cls}' (classes: {string.Join(", ", ReviewClass.All())})");
            GameQuit.Request(GetTree(), 1);
            return;
        }
        await WaitFrames(20);
        string env(string k) => System.Environment.GetEnvironmentVariable(k) ?? "";
        var o = new ReviewOptions
        {
            Tag = tag ?? "r1",
            Sets = ReviewOptions.ParseSets(env("REVIEW_SETS")),
            Only = env("REVIEW_ONLY") is { Length: > 0 } only ? only.Split(',', System.StringSplitOptions.RemoveEmptyEntries) : null,
            Png = env("REVIEW_PNG") == "1",
            Isolate = env("REVIEW_ISOLATE") != "0",
            SpeedKn = float.TryParse(env("REVIEW_SPEED"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float kn) ? kn : 0f,
        };
        await ShipReview.Run(this, _rig, s, spec, o);
        GameQuit.Request(GetTree());
    }
}
