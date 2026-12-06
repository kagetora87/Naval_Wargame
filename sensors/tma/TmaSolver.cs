using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Sensors.Tma;

/// <summary>Convergence state of a single-observer Bearing-Only Target Motion Analysis (TMA) solution.</summary>
public enum TmaState
{
    BearingOnly,
    RoughSolution,
    FireControlSolution,
}

/// <summary>One timestamped observer position, heading, and bearing cut buffered for TMA.</summary>
public readonly record struct TmaSample(
    Vector3 ObserverPos,
    float ObserverHeadingDeg,
    float BearingDeg,
    float BearingErrorDeg,
    double Timestamp);

/// <summary>Result of a Bearing-Only TMA evaluation on a single observer's LOB time series.</summary>
public readonly record struct TmaSolution(
    TmaState State,
    Vector3 Position,
    Vector3 Velocity,
    float BearingRateDegPerSec,
    float SemiMajorM,
    float SemiMinorM,
    float EllipseAngleDeg,
    float SolutionQuality01,
    float RmsResidualDeg,
    bool TargetManeuverDetected,
    int SamplesUsed);

/// <summary>
/// Pure Bearing-Only Target Motion Analysis (TMA) solver:
/// enforces the real-world own-ship leg-maneuver observability gate, then runs multi-start
/// Levenberg-Marquardt damped Gauss-Newton least-squares for constant-velocity target motion
/// (x_r, z_r, v_x, v_z) with 1-sigma covariance ellipse and target-maneuver residual guard.
/// </summary>
public static class TmaSolver
{
    private static readonly double[] InitialRangeHypothesesM = { 2500.0, 7000.0, 16000.0, 35000.0 };

    /// <summary>
    /// Solves constant-velocity target state at <paramref name="now"/> from a chronological single-observer
    /// series of bearing cuts. Returns <see cref="TmaState.BearingOnly"/> until own-ship completes a
    /// leg maneuver satisfying <see cref="TmaRules.MinLegCourseChangeDeg"/> and <see cref="TmaRules.MinSecondLegSeconds"/>.
    /// </summary>
    public static TmaSolution Solve(IReadOnlyList<TmaSample> history, double now, TmaRules rules = null)
    {
        rules ??= TmaRules.Load();
        if (history == null || history.Count == 0)
            return BearingOnly(0f, 0, false, 0f);

        int n = history.Count;
        float bearingRate = EstimateBearingRateDegPerSec(history);
        if (n < Math.Max(rules.MinHistoryPoints, 5))
            return BearingOnly(bearingRate, n, false, 0f);

        // 1. Observability Gate: require an own-ship course change >= MinLegCourseChangeDeg
        //    and at least MinSecondLegSeconds on the second leg.
        if (!HasObservableLegManeuver(history, rules))
            return BearingOnly(bearingRate, n, false, 0f);

        // 2. Reference time at latest sample (extrapolate forward to `now` at the end if needed)
        double tRef = history[n - 1].Timestamp;
        var last = history[n - 1];
        double lastBrgRad = Mathf.DegToRad(last.BearingDeg);
        double uxLast = Math.Sin(lastBrgRad);
        double uzLast = -Math.Cos(lastBrgRad);

        // Precompute arrays in double precision; normalize dt by tSpan so all 4 LM parameters are in meters
        double tSpan = Math.Max(tRef - history[0].Timestamp, 1.0);
        double[] ox = new double[n];
        double[] oz = new double[n];
        double[] dt = new double[n];
        double[] dtNorm = new double[n];
        double[] brgRad = new double[n];
        double[] invSig = new double[n];
        double sumSigmaDeg = 0.0;

        for (int i = 0; i < n; i++)
        {
            var s = history[i];
            ox[i] = s.ObserverPos.X;
            oz[i] = s.ObserverPos.Z;
            dt[i] = s.Timestamp - tRef;
            dtNorm[i] = dt[i] / tSpan;
            brgRad[i] = Mathf.DegToRad(s.BearingDeg);
            float sigDeg = Math.Max(s.BearingErrorDeg, 0.15f);
            sumSigmaDeg += sigDeg;
            invSig[i] = 1.0 / Mathf.DegToRad(sigDeg);
        }
        double avgSigmaDeg = sumSigmaDeg / n;

        // 3. Multi-start Levenberg-Marquardt damped Gauss-Newton (in well-conditioned scaled coordinates)
        double bestCost = double.PositiveInfinity;
        double[] bestTheta = null;
        double bestAnyCost = double.PositiveInfinity;
        double[] bestAnyTheta = null;
        double maxRangeM = Math.Max(rules.MaxSolutionRangeKm * 1000.0, 5000.0);
        double maxSpeedMs = Math.Max(rules.MaxTargetSpeedKn * 0.514444, 5.0);

        for (int h = 0; h < InitialRangeHypothesesM.Length; h++)
        {
            double r0 = Math.Min(InitialRangeHypothesesM[h], maxRangeM * 0.75);
            double[] theta =
            {
                ox[n - 1] + uxLast * r0,
                oz[n - 1] + uzLast * r0,
                0.0,
                0.0,
            };

            if (RunLevenbergMarquardt(n, ox, oz, dtNorm, brgRad, invSig, theta, out double cost))
            {
                double[] unscaled = { theta[0], theta[1], theta[2] / tSpan, theta[3] / tSpan };
                if (cost < bestAnyCost)
                {
                    bestAnyCost = cost;
                    bestAnyTheta = unscaled;
                }
                double dxEnd = unscaled[0] - ox[n - 1];
                double dzEnd = unscaled[1] - oz[n - 1];
                double rEnd = Math.Sqrt(dxEnd * dxEnd + dzEnd * dzEnd);
                double spd = Math.Sqrt(unscaled[2] * unscaled[2] + unscaled[3] * unscaled[3]);
                // Check target lies in front of the latest bearing ray and within physical range/speed bounds (reject collapsed r < 200 m singularity)
                double fwdDot = dxEnd * uxLast + dzEnd * uzLast;
                if (fwdDot > 200.0 && rEnd >= 200.0 && rEnd <= maxRangeM && spd <= maxSpeedMs * 1.25 && cost < bestCost)
                {
                    bestCost = cost;
                    bestTheta = unscaled;
                }
            }
        }

        bool boundsExceeded = false;
        if (bestTheta == null)
        {
            if (bestAnyTheta == null)
                return BearingOnly(bearingRate, n, false, 0f);
            bestTheta = bestAnyTheta;
            boundsExceeded = true;
        }

        // 4. Compute final Fisher information matrix J^T W J, residuals, and maneuver check
        double[,] hMat = new double[4, 4];
        double sumSqDegAll = 0.0;
        double sumSqDegTail = 0.0;
        int tailStart = Math.Max(n - Math.Max(n / 4, 3), 0);
        int tailCount = n - tailStart;
        double chi2 = 0.0;

        for (int i = 0; i < n; i++)
        {
            double tx = bestTheta[0] + bestTheta[2] * dt[i];
            double tz = bestTheta[1] + bestTheta[3] * dt[i];
            double dx = tx - ox[i];
            double dz = tz - oz[i];
            double r2 = Math.Max(dx * dx + dz * dz, 100.0);

            double pred = Math.Atan2(dx, -dz);
            double resRad = WrapAngleRad(brgRad[i] - pred);
            double wRes = resRad * invSig[i];
            chi2 += wRes * wRes;

            double resDeg = resRad * (180.0 / Math.PI);
            sumSqDegAll += resDeg * resDeg;
            if (i >= tailStart) sumSqDegTail += resDeg * resDeg;

            double j0 = (-dz / r2) * invSig[i];
            double j1 = (dx / r2) * invSig[i];
            double j2 = j0 * dt[i];
            double j3 = j1 * dt[i];

            double[] jv = { j0, j1, j2, j3 };
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    hMat[r, c] += jv[r] * jv[c];
        }

        float rmsDeg = (float)Math.Sqrt(sumSqDegAll / n);
        float tailRmsDeg = (float)Math.Sqrt(sumSqDegTail / Math.Max(tailCount, 1));
        int dof = Math.Max(n - 4, 1);
        double redChi2 = chi2 / dof;

        // Detect target maneuver: residual spikes above both MaxResidualDeg and ManeuverSpikeFactor * avgSigma (or constant-velocity fit blew physical bounds)
        double spikeThresholdDeg = Math.Max(rules.MaxResidualDeg, rules.ManeuverSpikeFactor * avgSigmaDeg);
        bool maneuverDetected = boundsExceeded
            || rmsDeg > spikeThresholdDeg
            || tailRmsDeg > spikeThresholdDeg
            || (redChi2 > rules.ManeuverSpikeFactor * rules.ManeuverSpikeFactor && rmsDeg > avgSigmaDeg * 1.6);

        if (boundsExceeded)
            return BearingOnly(bearingRate, n, true, rmsDeg);

        // 5. Invert 4x4 Fisher matrix -> 2x2 position covariance
        if (!Invert4x4(hMat, out double[,] cov))
            return BearingOnly(bearingRate, n, maneuverDetected, rmsDeg);

        // Scale covariance conservatively by reduced chi-squared when residuals exceed nominal noise
        double covScale = Math.Max(1.0, redChi2);
        if (maneuverDetected) covScale *= 4.0;

        double cxx = Math.Max(cov[0, 0] * covScale, 1.0);
        double cxz = cov[0, 1] * covScale;
        double czz = Math.Max(cov[1, 1] * covScale, 1.0);

        double tr = cxx + czz;
        double diff = cxx - czz;
        double disc = Math.Sqrt(Math.Max(diff * diff + 4.0 * cxz * cxz, 0.0));
        double lam1 = Math.Max(0.5 * (tr + disc), 1.0);
        double lam2 = Math.Max(0.5 * (tr - disc), 1.0);

        float semiMajor = (float)Math.Sqrt(lam1);
        float semiMinor = (float)Math.Sqrt(lam2);
        double eigRad = 0.5 * Math.Atan2(2.0 * cxz, cxx - czz);
        float angleDeg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2((float)Math.Cos(eigRad), -(float)Math.Sin(eigRad))), 180f);

        // Extrapolate position from tRef to `now` (capped to avoid runaway coasting)
        double coastDt = Math.Clamp(now - tRef, 0.0, 30.0);
        var pos = new Vector3((float)(bestTheta[0] + bestTheta[2] * coastDt), 0f, (float)(bestTheta[1] + bestTheta[3] * coastDt));
        var vel = new Vector3((float)bestTheta[2], 0f, (float)bestTheta[3]);

        // 6. Classify solution quality and TMA state
        float estRangeM = (pos - history[n - 1].ObserverPos with { Y = 0f }).Length();
        float errRatio = semiMajor / Math.Max(rules.RoughSolutionMaxErrorM, 1f);
        float quality = Mathf.Clamp(1f - 0.5f * errRatio, 0f, 1f);
        if (semiMajor <= rules.FireControlMaxErrorM && semiMajor <= estRangeM * 0.45f)
            quality = Mathf.Clamp(0.85f + 0.15f * (1f - semiMajor / Math.Max(rules.FireControlMaxErrorM, 1f)), 0.85f, 1f);
        if (maneuverDetected)
            quality *= 0.25f;

        TmaState state;
        if (maneuverDetected)
        {
            state = semiMajor <= rules.RoughSolutionMaxErrorM * 1.5f ? TmaState.RoughSolution : TmaState.BearingOnly;
        }
        else if (semiMajor <= rules.FireControlMaxErrorM && semiMajor <= estRangeM * 0.45f && redChi2 <= 4.5)
        {
            state = TmaState.FireControlSolution;
        }
        else if (semiMajor <= rules.RoughSolutionMaxErrorM && semiMajor <= estRangeM * 0.75f)
        {
            state = TmaState.RoughSolution;
        }
        else
        {
            state = TmaState.BearingOnly;
        }

        return new TmaSolution(
            state,
            pos,
            vel,
            bearingRate,
            semiMajor,
            semiMinor,
            angleDeg,
            quality,
            rmsDeg,
            maneuverDetected,
            n);
    }

    /// <summary>
    /// True when the observer's heading history includes a course change &gt;= <see cref="TmaRules.MinLegCourseChangeDeg"/>
    /// followed by at least <see cref="TmaRules.MinSecondLegSeconds"/> on the new leg.
    /// </summary>
    public static bool HasObservableLegManeuver(IReadOnlyList<TmaSample> history, TmaRules rules)
    {
        int n = history.Count;
        if (n < 5) return false;

        float leg1Hdg = history[0].ObserverHeadingDeg;
        int leg2StartIdx = -1;
        for (int i = 1; i < n; i++)
        {
            float dHdg = Math.Abs(WrapAngleDeg(history[i].ObserverHeadingDeg - leg1Hdg));
            if (dHdg >= rules.MinLegCourseChangeDeg)
            {
                leg2StartIdx = i;
                break;
            }
        }
        if (leg2StartIdx < 2 || n - leg2StartIdx < 3) return false;

        double leg2Duration = history[n - 1].Timestamp - history[leg2StartIdx].Timestamp;
        return leg2Duration >= rules.MinSecondLegSeconds;
    }

    private static float EstimateBearingRateDegPerSec(IReadOnlyList<TmaSample> history)
    {
        int n = history.Count;
        if (n < 2) return 0f;
        int i0 = Math.Max(0, n - Math.Min(n, 5));
        double dt = history[n - 1].Timestamp - history[i0].Timestamp;
        if (dt <= 0.1) return 0f;
        float dBrg = WrapAngleDeg(history[n - 1].BearingDeg - history[i0].BearingDeg);
        return (float)(dBrg / dt);
    }

    private static bool RunLevenbergMarquardt(
        int n,
        double[] ox, double[] oz, double[] dt, double[] brgRad, double[] invSig,
        double[] theta,
        out double finalCost)
    {
        double lambda = 1e-2;
        finalCost = EvaluateCost(n, ox, oz, dt, brgRad, invSig, theta);
        double[,] a = new double[4, 4];
        double[] g = new double[4];
        double[] candidate = new double[4];

        for (int iter = 0; iter < 50; iter++)
        {
            Array.Clear(a, 0, a.Length);
            Array.Clear(g, 0, g.Length);

            for (int i = 0; i < n; i++)
            {
                double tx = theta[0] + theta[2] * dt[i];
                double tz = theta[1] + theta[3] * dt[i];
                double dx = tx - ox[i];
                double dz = tz - oz[i];
                double r2 = Math.Max(dx * dx + dz * dz, 100.0);

                double pred = Math.Atan2(dx, -dz);
                double res = WrapAngleRad(brgRad[i] - pred) * invSig[i];

                double j0 = (-dz / r2) * invSig[i];
                double j1 = (dx / r2) * invSig[i];
                double j2 = j0 * dt[i];
                double j3 = j1 * dt[i];
                double[] jv = { j0, j1, j2, j3 };

                for (int r = 0; r < 4; r++)
                {
                    g[r] += jv[r] * res;
                    for (int c = 0; c < 4; c++)
                        a[r, c] += jv[r] * jv[c];
                }
            }

            // Apply Levenberg-Marquardt damping
            for (int r = 0; r < 4; r++)
                a[r, r] += lambda * Math.Max(a[r, r], 1e-6);

            if (!SolveLinear4x4(a, g, out double[] step))
            {
                lambda *= 10.0;
                if (lambda > 1e10) return false;
                continue;
            }

            for (int k = 0; k < 4; k++) candidate[k] = theta[k] + step[k];
            double candCost = EvaluateCost(n, ox, oz, dt, brgRad, invSig, candidate);

            if (candCost < finalCost)
            {
                double improvement = finalCost - candCost;
                Array.Copy(candidate, theta, 4);
                finalCost = candCost;
                lambda = Math.Max(lambda * 0.3, 1e-7);
                if (improvement < 1e-8 && (Math.Abs(step[0]) + Math.Abs(step[1])) < 0.5)
                    break;
            }
            else
            {
                lambda *= 5.0;
                if (lambda > 1e10) break;
            }
        }
        return !double.IsNaN(finalCost) && !double.IsInfinity(finalCost);
    }

    private static double EvaluateCost(
        int n, double[] ox, double[] oz, double[] dt, double[] brgRad, double[] invSig, double[] theta)
    {
        double cost = 0.0;
        for (int i = 0; i < n; i++)
        {
            double tx = theta[0] + theta[2] * dt[i];
            double tz = theta[1] + theta[3] * dt[i];
            double dx = tx - ox[i];
            double dz = tz - oz[i];
            double pred = Math.Atan2(dx, -dz);
            double r = WrapAngleRad(brgRad[i] - pred) * invSig[i];
            cost += 0.5 * r * r;
        }
        return cost;
    }

    private static bool SolveLinear4x4(double[,] mat, double[] rhs, out double[] x)
    {
        x = new double[4];
        double[,] m = new double[4, 5];
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++) m[r, c] = mat[r, c];
            m[r, 4] = rhs[r];
        }

        for (int col = 0; col < 4; col++)
        {
            int pivot = col;
            double best = Math.Abs(m[col, col]);
            for (int r = col + 1; r < 4; r++)
            {
                double v = Math.Abs(m[r, col]);
                if (v > best) { best = v; pivot = r; }
            }
            if (best < 1e-18) return false;
            if (pivot != col)
            {
                for (int c = col; c < 5; c++)
                    (m[col, c], m[pivot, c]) = (m[pivot, c], m[col, c]);
            }

            double diag = m[col, col];
            for (int r = col + 1; r < 4; r++)
            {
                double f = m[r, col] / diag;
                for (int c = col; c < 5; c++) m[r, c] -= f * m[col, c];
            }
        }

        for (int r = 3; r >= 0; r--)
        {
            double sum = m[r, 4];
            for (int c = r + 1; c < 4; c++) sum -= m[r, c] * x[c];
            x[r] = sum / m[r, r];
            if (double.IsNaN(x[r]) || double.IsInfinity(x[r])) return false;
        }
        return true;
    }

    private static bool Invert4x4(double[,] mat, out double[,] inv)
    {
        inv = new double[4, 4];
        double[,] aug = new double[4, 8];
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++) aug[r, c] = mat[r, c];
            aug[r, r + 4] = 1.0;
        }

        for (int col = 0; col < 4; col++)
        {
            int pivot = col;
            double best = Math.Abs(aug[col, col]);
            for (int r = col + 1; r < 4; r++)
            {
                double v = Math.Abs(aug[r, col]);
                if (v > best) { best = v; pivot = r; }
            }
            if (best < 1e-18) return false;
            if (pivot != col)
            {
                for (int c = 0; c < 8; c++)
                    (aug[col, c], aug[pivot, c]) = (aug[pivot, c], aug[col, c]);
            }

            double diag = aug[col, col];
            for (int c = 0; c < 8; c++) aug[col, c] /= diag;
            for (int r = 0; r < 4; r++)
            {
                if (r == col) continue;
                double f = aug[r, col];
                for (int c = 0; c < 8; c++) aug[r, c] -= f * aug[col, c];
            }
        }

        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 4; c++)
            {
                inv[r, c] = aug[r, c + 4];
                if (double.IsNaN(inv[r, c]) || double.IsInfinity(inv[r, c])) return false;
            }
        return true;
    }

    private static TmaSolution BearingOnly(float bearingRate, int count, bool maneuver, float rmsDeg) =>
        new(TmaState.BearingOnly, Vector3.Zero, Vector3.Zero, bearingRate,
            float.PositiveInfinity, float.PositiveInfinity, 0f, 0f, rmsDeg, maneuver, count);

    private static double WrapAngleRad(double a)
    {
        while (a > Math.PI) a -= 2.0 * Math.PI;
        while (a < -Math.PI) a += 2.0 * Math.PI;
        return a;
    }

    private static float WrapAngleDeg(float a) => Mathf.PosMod(a + 180f, 360f) - 180f;
}
