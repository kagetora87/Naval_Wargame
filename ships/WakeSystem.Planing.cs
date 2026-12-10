using Godot;
using NavalWargame.Ships.Planing;

namespace NavalWargame.Ships;

/// <summary>
/// Fine wake of a small planing craft (docs/specs/irgcn_jetski_design_spec.md section 4), drawn into the fine wake
/// texture (layer <see cref="FineWakeLayer"/>, a few cm per texel near the camera) with the same channels as the main
/// one: R foam, G churn (aerated white; low G = calm slick), B surface height / <see cref="FineHumpScale"/>.
///   slick   white ribbon from the transom, 1 B wide spreading to ~2.25 B over 10 L, opaque ~2 s, streaky to ~8 s
///   V wake  two thin ridges at the high-Froude half-angle 0.2 / Fr (Kelvin's 19.5 deg only when slow), a thin foam
///           edge for a few seconds and the swell line for ~15 s
///   jet     the jet's water hump 1-2 L astern when planing (stretching and flattening with speed), a boiling mound on
///           the hump, and the spray's foam stamps (turn crescents, re-entry patches)
/// Everything follows the recorded track, so the ribbon bends with a carve.
/// </summary>
public partial class WakeSystem
{
    /// <summary>Metres of surface height per unit of the fine texture's B channel (ocean shader fine_hump_scale).</summary>
    public const float FineHumpScale = 1.5f;

    private void RebuildPlaning(PlaningCraft c, WakeGeo im)
    {
        if (c.Shown <= 0f || c.Trail.Count < 1) return;
        PlaningSettings s = c.P;
        float now = c.Time, L = c.Length, B = c.Beam;
        Vector3 fwd = c.Forward;
        Vector3 side = fwd.Cross(Vector3.Up).Normalized();
        _pts.Clear();
        _pts.Add(new TrailPoint((c.GlobalPosition - fwd * L * 0.5f) with { Y = 0f }, side, now, c.Odometer));
        _pts.AddRange(c.Trail);
        float seed = c.GetInstanceId() % 997 * 0.37f;
        float opaque = Mathf.Max(s.SlickOpaqueTime, 0.1f), streak = Mathf.Max(s.SlickStreakTime, opaque + 0.1f);
        float life = Mathf.Max(s.SlickLifetime, streak + 0.1f);
        float spread = Mathf.Max(s.SlickSpreadLengths * L, 1f);

        // per-point speed when the point was dropped (distance over time to the next older point)
        float SpeedAt(int i)
        {
            if (i == 0) return c.Speed;
            int j = Mathf.Min(i + 1, _pts.Count - 1);
            if (j == i) j = i - 1;
            float dt = Mathf.Abs(_pts[i].T - _pts[j].T);
            return dt > 1e-3f ? Mathf.Abs(_pts[i].D - _pts[j].D) / dt : c.Speed;
        }

        float vPrev = SpeedAt(0);
        for (int i = 0; i < _pts.Count - 1; i++)
        {
            TrailPoint a = _pts[i], b = _pts[i + 1];
            float ageA = now - a.T, ageB = now - b.T;
            if (ageA > Mathf.Max(life, s.RidgeLifetime)) break;
            float va = vPrev, vb = SpeedAt(i + 1);
            vPrev = vb;
            float knA = va / PlaningSettings.Knot, knB = vb / PlaningSettings.Knot;
            float dA = c.Odometer - a.D, dB = c.Odometer - b.D;      // distance astern along the track

            // --- slick: white, aerated, streaky as it ages
            float onA = Mathf.SmoothStep(3f, 16f, knA), onB = Mathf.SmoothStep(3f, 16f, knB);
            float wA = B * 0.5f * Mathf.Lerp(s.SlickWidthStern, s.SlickWidthSpread, Mathf.SmoothStep(0f, spread, dA)) + 0.03f * ageA;
            float wB = B * 0.5f * Mathf.Lerp(s.SlickWidthStern, s.SlickWidthSpread, Mathf.SmoothStep(0f, spread, dB)) + 0.03f * ageB;
            float nA = Noise(a.D / 2.3f + seed), nB = Noise(b.D / 2.3f + seed);
            Color SlickCol(float age, float on, float n)
            {
                float r = age < opaque ? 0.7f : age < streak ? Mathf.Lerp(0.7f, 0.2f, (age - opaque) / (streak - opaque))
                    : 0.2f * Mathf.Max(0f, 1f - (age - streak) / (life - streak));
                r *= on * (0.45f + 0.75f * n);                    // along-track breakup from the start
                float g = 0.75f * on * Mathf.Exp(-age / (opaque * 0.6f)) * (0.6f + 0.5f * n);
                return new Color(Mathf.Min(r, 1f), g, 0f);
            }
            if (ageA < life)
            {
                StripFlat(im, a.P, a.Side, 0f, wA, SlickCol(ageA, onA, nA), b.P, b.Side, 0f, wB, SlickCol(ageB, onB, nB));
                // calm slick (low G) a little wider than the white
                float cA = wA * 1.8f + 0.4f, cB = wB * 1.8f + 0.4f;
                Strip(im, a.P, a.Side, 0f, cA, new Color(0f, SlickG * onA * Mathf.Exp(-ageA / life), 0f),
                    b.P, b.Side, 0f, cB, new Color(0f, SlickG * onB * Mathf.Exp(-ageB / life), 0f));
            }

            // --- V wake ridges at the speed-dependent half-angle, as height (B) with a thin early foam edge
            if (ageA < s.RidgeLifetime)
            {
                float thA = s.WakeHalfAngle(va, L), thB = s.WakeHalfAngle(vb, L);
                // the diverging lines leave from the slick's edge, so at speed (half-angle ~2 deg) they stay outside the white
                float oA = wA + 0.3f + dA * Mathf.Tan(thA), oB = wB + 0.3f + dB * Mathf.Tan(thB);
                float growA = Mathf.SmoothStep(0f, 2f * L, dA), growB = Mathf.SmoothStep(0f, 2f * L, dB);
                float hA = s.RidgeHeight * Mathf.Exp(-ageA / (s.RidgeLifetime * 0.4f)) * Mathf.SmoothStep(2f, 8f, knA) * growA;
                float hB = s.RidgeHeight * Mathf.Exp(-ageB / (s.RidgeLifetime * 0.4f)) * Mathf.SmoothStep(2f, 8f, knB) * growB;
                float fA = 0.3f * Mathf.Exp(-ageA / Mathf.Max(s.RidgeFoamTime, 0.1f)) * Mathf.SmoothStep(4f, 12f, knA) * growA;
                float fB = 0.3f * Mathf.Exp(-ageB / Mathf.Max(s.RidgeFoamTime, 0.1f)) * Mathf.SmoothStep(4f, 12f, knB) * growB;
                float rwA = 0.35f + 0.008f * dA, rwB = 0.35f + 0.008f * dB;   // thin lines, not bands
                for (float sgn = -1f; sgn <= 1f; sgn += 2f)   // no array allocation per segment
                {
                    float jA = 0.7f + 0.6f * Noise(a.D / 4.1f + sgn * 13f + seed), jB = 0.7f + 0.6f * Noise(b.D / 4.1f + sgn * 13f + seed);
                    Strip(im, a.P, a.Side, sgn * oA, rwA, new Color(fA * jA, 0f, hA / FineHumpScale),
                        b.P, b.Side, sgn * oB, rwB, new Color(fB * jB, 0f, hB / FineHumpScale));
                }
            }
        }

        // --- jet hump astern when planing (longer and lower with speed), boiling mound on the hump
        float kn = c.Speed / PlaningSettings.Knot;
        float plane = s.PlaningShare(c.Speed), hump = s.HumpShare(c.Speed);
        Vector3 stern = (c.GlobalPosition - fwd * L * 0.5f) with { Y = 0f };
        if (plane > 0.01f && !c.Airborne)
        {
            float fast = Mathf.SmoothStep(20f, s.TopSpeedKn, kn);
            float h = s.JetHumpHeight * plane * Mathf.Lerp(1f, 0.6f, fast);
            float len = L * Mathf.Lerp(0.6f, 1.6f, fast);
            Vector3 cpos = stern - fwd * L * s.JetHumpAft * Mathf.Lerp(0.8f, 1.4f, fast);
            Blob(im, cpos, fwd * len, side * (B * 0.4f), new Color(0.55f * plane, 0.5f * plane, h / FineHumpScale));
        }
        if (hump > 0.02f)
            Blob(im, stern - fwd * L * 0.55f, fwd * (L * 0.7f), side * (B * 0.6f),
                new Color(0.8f * hump, 0.85f * hump, s.HumpMoundHeight * hump / FineHumpScale));
        if (c.PSpray != null)
        {
            foreach (FoamStamp st in c.PSpray.Stamps)
            {
                float age = now - st.T;
                float k = st.Strength * Mathf.Exp(-age / 2.5f) * Mathf.SmoothStep(0f, 0.25f, age);
                Vector3 sSide = st.Forward.Cross(Vector3.Up).Normalized();
                Blob(im, st.P, st.Forward * (st.Length * 0.5f), sSide * (st.Width * 0.5f * (1f + age * 0.08f)), new Color(k, k * 0.3f, 0f));
            }
        }
    }

    /// <summary>
    /// Draws narrow, aerated bubble-slick torpedo wakes directly into the ocean's high-resolution
    /// <see cref="FineWakeLayer"/> texture for every shallow-running <see cref="Weapons.Torpedo"/>.
    /// Depth-attenuated (strong at 4–10 m attack depth, fading smoothly out by 18 m).
    /// </summary>
    private void RebuildTorpedoWakes(WakeGeo im)
    {
        const float opaqueSec = 2.5f;
        const float streakSec = 9.0f;
        const float lifeSec = 18.0f;

        foreach (var torp in Weapons.Torpedo.Torpedo.All)
        {
            if (torp == null || !IsInstanceValid(torp) || torp.Detonated) continue;
            float depthVis = Mathf.SmoothStep(18f, 4f, torp.DepthMeters);
            if (depthVis <= 0.02f || torp.FineWakeTrail.Count < 1) continue;

            float now = torp.FineWakeTime;
            Vector3 fwd = torp.Forward;
            Vector3 side = fwd.Cross(Vector3.Up);
            if (side.LengthSquared() < 1e-4f) side = Vector3.Right;
            side = side.Normalized();

            _pts.Clear();
            _pts.Add(new TrailPoint(torp.GlobalPosition with { Y = 0f }, side, now, torp.FineWakeOdometer));
            _pts.AddRange(torp.FineWakeTrail);
            float seed = torp.GetInstanceId() % 997 * 0.41f;

            for (int i = 0; i < _pts.Count - 1; i++)
            {
                TrailPoint a = _pts[i], b = _pts[i + 1];
                float ageA = now - a.T, ageB = now - b.T;
                if (ageA > lifeSec) break;
                float dA = torp.FineWakeOdometer - a.D, dB = torp.FineWakeOdometer - b.D;

                // Narrow high-speed torpedo bubble ribbon (~0.85 m expanding gently to ~2.8 m over 160 m)
                float wA = Mathf.Lerp(0.85f, 2.8f, Mathf.SmoothStep(0f, 160f, dA)) + 0.02f * ageA;
                float wB = Mathf.Lerp(0.85f, 2.8f, Mathf.SmoothStep(0f, 160f, dB)) + 0.02f * ageB;
                float nA = Noise(a.D / 2.6f + seed), nB = Noise(b.D / 2.6f + seed);

                Color TorpCol(float age, float n)
                {
                    float r = age < opaqueSec ? 0.78f
                        : age < streakSec ? Mathf.Lerp(0.78f, 0.24f, (age - opaqueSec) / (streakSec - opaqueSec))
                        : 0.24f * Mathf.Max(0f, 1f - (age - streakSec) / (lifeSec - streakSec));
                    r *= depthVis * (0.50f + 0.65f * n);
                    float g = 0.72f * depthVis * Mathf.Exp(-age / (opaqueSec * 0.8f)) * (0.65f + 0.45f * n);
                    return new Color(Mathf.Min(r, 1f), g, 0f);
                }

                StripFlat(im, a.P, a.Side, 0f, wA, TorpCol(ageA, nA), b.P, b.Side, 0f, wB, TorpCol(ageB, nB));
                // Subtle calm slick border on either side of the bubble line
                float cA = wA * 1.65f + 0.35f, cB = wB * 1.65f + 0.35f;
                Strip(im, a.P, a.Side, 0f, cA, new Color(0f, SlickG * depthVis * Mathf.Exp(-ageA / lifeSec), 0f),
                    b.P, b.Side, 0f, cB, new Color(0f, SlickG * depthVis * Mathf.Exp(-ageB / lifeSec), 0f));
            }
        }
    }
}
