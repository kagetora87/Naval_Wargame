using Godot;

namespace NavalWargame.Weapons;

public enum InterceptorKinematicsClass
{
    /// <summary>Unguided ballistic gun lead-prediction (CIWS / naval guns) — most vulnerable to lateral target weaves.</summary>
    GunfireCiws,
    /// <summary>High-agility short-range point-defense missiles (RAM, SeaRAM, HHQ-10, AIM-9X/PL-10).</summary>
    PointDefenseMissile,
    /// <summary>Medium/long-range area SAMs and BVR AAMs (SM-6, SM-2MR, ESSM, HHQ-9B, HHQ-16B, AIM-120D, PL-15).</summary>
    AreaSamOrBvrAam,
}

/// <summary>
/// Unified physics-driven target-maneuver, crossing-shot, and Doppler-notch accuracy model.
/// Evaluates how live target lateral G-load (terminal weaves, MaRV jinks, fighter break-turns),
/// line-of-sight crossing geometry, and pulse-Doppler beaming degrade defensive <c>Pk</c> across
/// CIWS, RAM/HHQ-10, SAMs, and AAMs.
/// </summary>
public static class TargetManeuverModel
{
    /// <summary>
    /// Computes the multiplicative <c>Pk</c> factor in [0.20, 1.00] for a defensive weapon engaging a moving/maneuvering target.
    /// </summary>
    /// <param name="shooterPos">Shooter or interceptor world position.</param>
    /// <param name="targetPos">Target world position.</param>
    /// <param name="targetVel">Target world velocity (m/s).</param>
    /// <param name="targetLateralG">Target live lateral acceleration (g) from weaves, jinks, or break-turns.</param>
    /// <param name="weaponClass">Kinematics class of the engaging weapon (GunfireCiws, PointDefenseMissile, AreaSamOrBvrAam).</param>
    /// <param name="radarGuided">True for pulse-Doppler radar seekers/FC (affected by Doppler notch); false for IR/EO/FLIR (immune to Doppler notch).</param>
    public static float EvaluatePkMultiplier(
        Vector3 shooterPos,
        Vector3 targetPos,
        Vector3 targetVel,
        float targetLateralG,
        InterceptorKinematicsClass weaponClass,
        bool radarGuided)
    {
        float mult = 1.0f;

        // 1. Live Target Lateral G-Load (NSM terminal weave, YJ-20 MaRV jink, fighter break-turn)
        float g = Mathf.Max(targetLateralG, 0f);
        if (g > 0.5f)
        {
            float gFrac = Mathf.Clamp((g - 0.5f) / 11.5f, 0f, 1f); // saturates around 12 G
            float maxGPenalty = weaponClass switch
            {
                InterceptorKinematicsClass.GunfireCiws => 0.45f,         // unguided shells can't turn mid-flight!
                InterceptorKinematicsClass.PointDefenseMissile => 0.22f, // agile RAM / HHQ-10 / SRAAM
                _ => 0.28f,                                              // SM-6 / SM-2MR / ESSM / HHQ-9B / BVR AAM
            };
            mult -= gFrac * maxGPenalty;
        }

        // 2. Crossing-Shot Geometry & Pulse-Doppler Notch (beaming near 75°–105° aspect)
        Vector3 rel = targetPos - shooterPos;
        float dist = rel.Length();
        float spd = targetVel.Length();
        if (dist > 10f && spd > 25f)
        {
            Vector3 losDir = rel / dist;
            Vector3 velDir = targetVel / spd;
            float cosAspect = Mathf.Abs(losDir.Dot(velDir)); // 1.0 = head-on/tail-chase, 0.0 = pure 90° beam crossing
            float sinAspect = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAspect * cosAspect));
            float radialSpeed = Mathf.Abs(targetVel.Dot(losDir));

            // Crossing-shot lead & endgame geometry degradation (strongest for high-aspect gunfire & fast crossers)
            if (sinAspect > 0.55f)
            {
                float crossFrac = Mathf.Clamp((sinAspect - 0.55f) / 0.45f, 0f, 1f);
                float maxCrossPenalty = weaponClass switch
                {
                    InterceptorKinematicsClass.GunfireCiws => 0.22f,
                    InterceptorKinematicsClass.PointDefenseMissile => 0.10f,
                    _ => 0.14f,
                };
                mult -= crossFrac * maxCrossPenalty;
            }

            // Pulse-Doppler Notch / Beaming (ONLY affects radar-guided weapons; IR/EO/FLIR are immune!)
            if (radarGuided && sinAspect > 0.88f && radialSpeed < 55f)
            {
                float notchFrac = Mathf.Clamp(1f - radialSpeed / 55f, 0f, 1f);
                float maxNotchPenalty = weaponClass == InterceptorKinematicsClass.GunfireCiws ? 0.20f : 0.25f;
                mult -= notchFrac * maxNotchPenalty;
            }
        }

        return Mathf.Clamp(mult, 0.20f, 1.0f);
    }

    /// <summary>Computes live lateral G-load from two consecutive velocity vectors separated by <paramref name="dt"/> seconds.</summary>
    public static float ComputeLateralG(Vector3 prevVel, Vector3 curVel, float dt)
    {
        if (dt <= 1e-4f) return 0f;
        float spd = curVel.Length();
        if (spd < 5f || prevVel.LengthSquared() < 25f) return 0f;
        float dAng = prevVel.Normalized().AngleTo(curVel / spd);
        return (dAng / dt) * spd / 9.81f;
    }
}
