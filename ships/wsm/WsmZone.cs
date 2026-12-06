using Godot;
using NavalWargame.Ships.Orders;

namespace NavalWargame.Ships.Wsm;

/// <summary>
/// Assigned Water Space Management (WSM) operating area for a friendly submarine:
/// patrol box, authorized depth band, standing <see cref="OptaskOrder"/>, and scheduled
/// periscope broadcast cadence.
/// </summary>
public class WsmZone
{
    public string Name = "WSM-ALPHA";
    public Rect2 PatrolBounds;
    public float MinDepthM = 60f;
    public float MaxDepthM = 280f;
    public float PatrolDepthM = 140f;
    public OptaskOrder StandingOrder;
    public float BroadcastIntervalSec;
    public float BroadcastWindowSec;

    public WsmZone()
    {
        var rules = WsmRules.Load();
        PatrolDepthM = rules.PatrolDepthBelowLayerM;
        BroadcastIntervalSec = rules.DefaultBroadcastIntervalSec;
        BroadcastWindowSec = rules.BroadcastWindowSec;
    }

    public bool Contains(Vector3 worldPos) =>
        PatrolBounds.Size.LengthSquared() <= 1f || PatrolBounds.HasPoint(new Vector2(worldPos.X, worldPos.Z));

    public static WsmZone Create(
        string name,
        Rect2 patrolBounds,
        OptaskOrder standingOrder = null,
        float? patrolDepthM = null,
        float? broadcastIntervalSec = null,
        float? broadcastWindowSec = null)
    {
        var rules = WsmRules.Load();
        float depth = patrolDepthM ?? rules.PatrolDepthBelowLayerM;
        return new WsmZone
        {
            Name = string.IsNullOrEmpty(name) ? "WSM-ALPHA" : name,
            PatrolBounds = patrolBounds,
            MinDepthM = Mathf.Min(60f, depth),
            MaxDepthM = Mathf.Max(280f, depth + 40f),
            PatrolDepthM = depth,
            StandingOrder = standingOrder ?? OptaskOrder.AswProsecutionBox(patrolBounds, 8f),
            BroadcastIntervalSec = broadcastIntervalSec ?? rules.DefaultBroadcastIntervalSec,
            BroadcastWindowSec = broadcastWindowSec ?? rules.BroadcastWindowSec,
        };
    }
}
