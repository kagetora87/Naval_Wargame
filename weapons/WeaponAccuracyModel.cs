using Godot;
using NavalWargame.Ships;
using NavalWargame.World;

namespace NavalWargame.Weapons;

/// <summary>
/// Universal terminal hit-probability (<c>P_hit</c>), physical miss-offset, in-flight mechanical reliability,
/// and warhead-dud model shared by all anti-ship missiles (cruise missiles, quasi-ballistic, and hypersonic ASBMs).
/// </summary>
public static class WeaponAccuracyModel
{
    public const float DefaultBasePhit = 0.85f;
    public const float DefaultReliability = 0.97f;
    public const float DefaultWarheadDudChance = 0.02f;

    /// <summary>
    /// Computes effective terminal <c>P_hit</c> in [0.15, 0.96] from weapon baseline accuracy and tactical conditions:
    /// target hull length, target speed, sea-state radar clutter, and electronic jamming.
    /// </summary>
    public static float EvaluateTerminalPhit(
        float basePhit,
        Ship target,
        bool isRadarSeeker,
        bool isBallistic,
        float jamming01 = 0f)
    {
        float p = Mathf.Clamp(basePhit, 0.10f, 0.98f);

        if (target != null && GodotObject.IsInstanceValid(target))
        {
            // Target size: small FAC/corvettes are harder to hit; large capital ships (LHA/CVN/CG) are easier
            float len = Mathf.Max(target.Length, 15f);
            if (len < 80f)
                p -= Mathf.Lerp(0.14f, 0.0f, Mathf.Clamp((len - 20f) / 60f, 0f, 1f));
            else if (len > 150f)
                p += Mathf.Lerp(0.0f, 0.06f, Mathf.Clamp((len - 150f) / 120f, 0f, 1f));

            // High target speed & active evasive turning degrade terminal endgame geometry (stronger effect on hypersonic MaRVs)
            float spdKn = target.Speed * 1.9438445f;
            if (spdKn > 20f)
            {
                float spdFrac = Mathf.Clamp((spdKn - 20f) / 20f, 0f, 1f);
                p -= spdFrac * (isBallistic ? 0.10f : 0.06f);
            }
            if (target.CurrentTurnRateDegPerSec > 1.0f)
            {
                float turnFrac = Mathf.Clamp((target.CurrentTurnRateDegPerSec - 1.0f) / 4.0f, 0f, 1f);
                p -= turnFrac * (isBallistic ? 0.09f : 0.07f);
            }
        }

        // High sea state / spray clutter degrades low-altitude active radar sea-skimmers more than IIR or plunging MaRVs
        if (isRadarSeeker && !isBallistic)
        {
            float windKn = Wind.Speed * 1.9438445f;
            if (windKn > 18f)
                p -= Mathf.Clamp((windKn - 18f) / 30f, 0f, 1f) * 0.08f;
        }

        // Shipboard ECM / jamming degrades terminal accuracy even when not breaking lock outright
        if (jamming01 > 0f)
            p -= Mathf.Clamp(jamming01, 0f, 1f) * 0.18f;

        return Mathf.Clamp(p, 0.15f, 0.96f);
    }

    /// <summary>
    /// Generates a physically realistic miss offset in target-ship local space just outside the hull
    /// (wide port/starboard or over/short past bow/stern) so missed missiles visibly streak past into the sea.
    /// </summary>
    public static Vector3 RollTerminalMissOffsetLocal(Ship target, RandomNumberGenerator rng, bool isBallistic)
    {
        float halfBeam = (target != null && GodotObject.IsInstanceValid(target) ? target.Beam : 18f) * 0.5f;
        float halfLen = (target != null && GodotObject.IsInstanceValid(target) ? target.Length : 140f) * 0.5f;
        rng ??= new RandomNumberGenerator();

        // 70% wide abeam (port/starboard), 30% long/short past bow or stern
        if (rng.Randf() < 0.70f)
        {
            float side = rng.Randf() < 0.5f ? -1f : 1f;
            float margin = isBallistic ? rng.RandfRange(18f, 48f) : rng.RandfRange(12f, 34f);
            float along = rng.RandfRange(-halfLen * 0.85f, halfLen * 0.85f);
            return new Vector3(side * (halfBeam + margin), 1.0f, along);
        }
        else
        {
            float end = rng.Randf() < 0.5f ? -1f : 1f;
            float margin = isBallistic ? rng.RandfRange(20f, 55f) : rng.RandfRange(14f, 38f);
            float lat = rng.RandfRange(-halfBeam * 0.9f, halfBeam * 0.9f);
            return new Vector3(lat, 1.0f, end * (halfLen + margin));
        }
    }

    /// <summary>Rolls in-flight mechanical / guidance reliability (true = healthy, false = rare in-flight failure).</summary>
    public static bool RollInFlightReliability(float reliability, RandomNumberGenerator rng)
    {
        if (reliability >= 0.999f) return true;
        return (rng?.Randf() ?? GD.Randf()) < Mathf.Clamp(reliability, 0.50f, 1.0f);
    }

    /// <summary>Rolls warhead fuze dud chance on impact (true = dud, kinetic impact only with no blast).</summary>
    public static bool RollWarheadDud(float dudChance, RandomNumberGenerator rng)
    {
        if (dudChance <= 0.0001f) return false;
        return (rng?.Randf() ?? GD.Randf()) < Mathf.Clamp(dudChance, 0f, 0.50f);
    }
}
