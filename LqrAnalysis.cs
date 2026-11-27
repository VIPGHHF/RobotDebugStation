using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RobotDebugStation
{
    internal static class LqrAnalysis
    {
        public static LqrTrend Compute(DataSet data, double recentSeconds = 10.0)
        {
            LqrTrend trend = new LqrTrend();
            if (data == null || data.Count < 2 || data.GetChannel("lqr_state") == null)
                return trend;

            double[] state = data.GetChannel("lqr_state");
            double[] started = data.GetChannel("up_start");
            List<int> startedIndices = new List<int>();
            for (int i = 0; i < data.Count && i < state.Length; i++)
            {
                if (double.IsNaN(state[i]))
                    continue;
                if (started != null && i < started.Length && started[i] < 0.5)
                    continue;
                startedIndices.Add(i);
            }
            if (startedIndices.Count == 0)
            {
                trend.Status = "无启动窗口";
                trend.Summary = "up_start 未置位，不把 PID/静态数据当作 LQR 结论。";
                return trend;
            }
            trend.StartedSampleCount = startedIndices.Count;

            trend.ScaleZeroRatio = Ratio(startedIndices, i => ((int)state[i] & 0x08) != 0);
            List<int> active = startedIndices
                .Where(i => ((int)state[i] & 0x08) == 0 && ((int)state[i] & 0x01) != 0)
                .ToList();
            trend.ActiveRatio = (double)active.Count / startedIndices.Count;
            trend.GateBlockRatio = Ratio(startedIndices, i => ((int)state[i] & 0x02) != 0);
            trend.XSatRatio = Ratio(startedIndices, i => ((int)state[i] & 0x04) != 0);
            trend.SampleCount = active.Count;
            if (active.Count < 2)
            {
                trend.Status = "LQR 未生效";
                trend.Prediction = "无可用 LQR 窗口";
                trend.Summary = "这段数据主要是 PID；LQR 健康项不成立。";
                return trend;
            }

            trend.Available = true;
            trend.WindowSeconds = data.Time[active.Last()] - data.Time[active.First()];
            trend.Status = "LQR 生效 " + (trend.ActiveRatio * 100.0).ToString("F1", CultureInfo.InvariantCulture) + "%";

            double[] x = data.GetChannel("x_pos_mm");
            if (x != null)
            {
                List<int> xIndices = active.Where(i => i < x.Length && !double.IsNaN(x[i])).ToList();
                if (xIndices.Count >= 2)
                {
                    trend.CurrentXmm = x[xIndices.Last()];
                    trend.XSpanMm = x[xIndices.Max()] - x[xIndices.Min()];
                    trend.XMaxAbsMm = xIndices.Select(i => Math.Abs(x[i])).Max();
                    trend.XSlopeMmPerSec = Slope(data.Time, x, xIndices);
                    BuildPrediction(trend, data.Time, x, xIndices, recentSeconds);
                }
            }

            double[] pitch = data.GetChannel("pitch");
            if (pitch != null)
                trend.PitchSigmaDeg = Sigma(active, pitch);

            double[] trim = data.GetChannel("trim_int");
            if (trim != null)
            {
                List<int> trimIndices = active.Where(i => i < trim.Length && !double.IsNaN(trim[i])).ToList();
                if (trimIndices.Count >= 2)
                {
                    trend.HasTrim = true;
                    trend.TrimDeg = trim[trimIndices.Last()];
                    int cutoff = LowerBoundTime(data.Time, data.Time[trimIndices.Last()] - recentSeconds,
                        trimIndices.First(), trimIndices.Last());
                    List<int> recentTrim = trimIndices.Where(i => i >= cutoff).ToList();
                    trend.TrimSlopeDegPerSec = Slope(data.Time, trim, recentTrim);
                    trend.TrimSaturated = Math.Abs(trend.TrimDeg) >= 1.98;
                    trend.TrimConverged = Math.Abs(trend.TrimSlopeDegPerSec) < 0.02 &&
                                          !trend.TrimSaturated;
                    trend.TrimStatus = trend.TrimConverged
                        ? "已收敛（" + trend.TrimSlopeDegPerSec.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " °/s）"
                        : "仍在学习（" + trend.TrimSlopeDegPerSec.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " °/s）";
                    if (trend.TrimSaturated)
                        trend.TrimStatus += "，已贴近 ±2°";
                }
            }
            else
            {
                trend.TrimStatus = "旧 152/155 帧无 trim_int";
            }

            double[] vms = data.GetChannel("v_ms");
            if (vms != null)
            {
                IntegrateDisplacement(trend, data.Time, vms, active);
                List<double> values = active
                    .Where(i => i < vms.Length && !double.IsNaN(vms[i]))
                    .Select(i => Math.Abs(vms[i]))
                    .OrderBy(xv => xv)
                    .ToList();
                if (values.Count > 0)
                {
                    trend.VmsMedian = values[values.Count / 2];
                    trend.VmsMax = values.Max();
                }
            }

            BuildSteadyWindow(trend, data, active);
            trend.Summary = BuildSummary(trend);
            return trend;
        }

        private static void IntegrateDisplacement(
            LqrTrend trend,
            double[] time,
            double[] vms,
            IList<int> indices)
        {
            double displacementMm = 0.0;
            double pathLengthMm = 0.0;
            for (int position = 1; position < indices.Count; position++)
            {
                int previous = indices[position - 1];
                int current = indices[position];
                if (previous >= vms.Length || current >= vms.Length)
                    continue;
                if (double.IsNaN(vms[previous]) || double.IsNaN(vms[current]))
                    continue;
                double dt = time[current] - time[previous];
                if (dt <= 0.0 || dt > 0.2)
                    continue;
                double distanceMm = (vms[previous] + vms[current]) * 0.5 * dt * 1000.0;
                displacementMm += distanceMm;
                pathLengthMm += Math.Abs(distanceMm);
            }
            trend.SignedDisplacementMm = displacementMm;
            trend.PathLengthMm = pathLengthMm;
            if (trend.WindowSeconds > 0.0)
                trend.DisplacementRateCmMin =
                    displacementMm / 10.0 / (trend.WindowSeconds / 60.0);
        }

        private static void BuildSteadyWindow(LqrTrend trend, DataSet data, IList<int> active)
        {
            if (active.Count < 2)
                return;
            double steadyStart = data.Time[active.First()];
            if (trend.HasTrim)
            {
                // T33 starts learning from zero. Position is not scored during
                // the learning window, and stays unscored until trim converges.
                steadyStart += 30.0;
                if (!trend.TrimConverged || trend.TrimSaturated)
                    return;
            }
            List<int> steady = active.Where(i => data.Time[i] >= steadyStart).ToList();
            double[] x = data.GetChannel("x_pos_mm");
            if (steady.Count < 2 || x == null)
                return;
            trend.SteadyStartSeconds = steadyStart;
            trend.SteadyWindowSeconds = data.Time[steady.Last()] - data.Time[steady.First()];
            trend.SteadySampleCount = steady.Count;
            double[] state = data.GetChannel("lqr_state");
            if (state != null)
                trend.SteadyXSatRatio = Ratio(
                    steady.Where(i => i < state.Length && !double.IsNaN(state[i])).ToList(),
                    i => ((int)state[i] & 0x04) != 0);
            trend.SteadyMaxAbsXmm = steady
                .Where(i => i < x.Length && !double.IsNaN(x[i]))
                .Select(i => Math.Abs(x[i]))
                .DefaultIfEmpty(0.0)
                .Max();
        }

        private static void BuildPrediction(
            LqrTrend trend,
            double[] time,
            double[] x,
            List<int> indices,
            double recentSeconds)
        {
            int lastIndex = indices.Last();
            int cutoff = LowerBoundTime(time, time[lastIndex] - recentSeconds, indices.First(), lastIndex);
            List<int> recent = indices.Where(i => i >= cutoff).ToList();
            double slope = Slope(time, x, recent);
            trend.XSlopeMmPerSec = slope;
            double current = x[lastIndex];
            double direction = current >= 0 ? 1.0 : -1.0;
            double target = 20.0 * direction;
            double distance = target - current;

            if (Math.Abs(current) >= 20.0)
            {
                trend.PredictedLimitSeconds = 0.0;
                trend.Prediction = "已越过 2 cm 工程边界（x=" +
                                   current.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " mm）";
            }
            else if (Math.Abs(slope) < 0.01 || Math.Sign(slope) != Math.Sign(distance))
            {
                trend.Prediction = Math.Abs(slope) < 0.01 ? "位置基本稳定" : "正向平衡点回收";
            }
            else
            {
                double seconds = Math.Max(0.0, distance / slope);
                trend.PredictedLimitSeconds = seconds;
                trend.Prediction = "预计 " + seconds.ToString("F1", CultureInfo.InvariantCulture) + " s 后触及 2 cm";
            }

            trend.Diverging = trend.XMaxAbsMm > 20.0 ||
                              HasSustainedDivergence(time, x, indices, recentSeconds);
            if (trend.Diverging)
                trend.Prediction = "曾出现持续 20 s 发散 · " + trend.Prediction;
        }

        private static bool HasSustainedDivergence(
            double[] time,
            double[] x,
            IList<int> indices,
            double recentSeconds)
        {
            int first = indices.First();
            int last = indices.Last();
            int stride = Math.Max(1, indices.Count / 600);
            for (int position = stride; position < indices.Count; position += stride)
            {
                int end = indices[position];
                if (time[end] - time[first] < recentSeconds * 2.0)
                    continue;
                int cutoff = LowerBoundTime(time, time[end] - recentSeconds, first, end);
                int priorCutoff = LowerBoundTime(time, time[end] - recentSeconds * 2.0, first, cutoff);
                List<int> recent = indices.Where(i => i >= cutoff && i <= end).ToList();
                List<int> prior = indices.Where(i => i >= priorCutoff && i < cutoff).ToList();
                if (recent.Count < 2 || prior.Count < 2)
                    continue;
                double recentSlope = Slope(time, x, recent);
                double priorSlope = Slope(time, x, prior);
                if (Math.Abs(recentSlope) > 0.05 &&
                    Math.Sign(recentSlope) == Math.Sign(priorSlope) &&
                    Math.Abs(priorSlope) > 0.02 &&
                    time[end] >= time[last] - Math.Max(30.0, recentSeconds * 3.0))
                    return true;
            }
            return false;
        }

        private static string BuildSummary(LqrTrend trend)
        {
            string x = "x=" + trend.CurrentXmm.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) +
                       " mm，∫v=" + (trend.SignedDisplacementMm / 10.0).ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) +
                       " cm，速率 " + trend.DisplacementRateCmMin.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " cm/min";
            string trim = trend.HasTrim
                ? "trim=" + trend.TrimDeg.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + "° · " + trend.TrimStatus
                : trend.TrimStatus;
            return x + "\r\n" + trim + "\r\n" + trend.Prediction;
        }

        private static double Slope(double[] time, double[] values, IList<int> indices)
        {
            if (indices == null || indices.Count < 2)
                return 0.0;
            double meanT = indices.Average(i => time[i]);
            double meanV = indices.Average(i => values[i]);
            double sxx = 0.0;
            double sxy = 0.0;
            foreach (int i in indices)
            {
                double dt = time[i] - meanT;
                sxx += dt * dt;
                sxy += dt * (values[i] - meanV);
            }
            return sxx > 1e-12 ? sxy / sxx : 0.0;
        }

        private static double Sigma(IList<int> indices, double[] values)
        {
            List<double> finite = indices
                .Where(i => i < values.Length && !double.IsNaN(values[i]))
                .Select(i => values[i])
                .ToList();
            if (finite.Count < 2)
                return 0.0;
            double mean = finite.Average();
            return Math.Sqrt(finite.Sum(v => (v - mean) * (v - mean)) / finite.Count);
        }

        private static double Ratio(IList<int> indices, Func<int, bool> predicate)
        {
            if (indices == null || indices.Count == 0)
                return 0.0;
            return (double)indices.Count(predicate) / indices.Count;
        }

        private static int LowerBoundTime(double[] values, double target, int start, int end)
        {
            int lo = start;
            int hi = end + 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (values[mid] < target)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return Math.Min(end, lo);
        }
    }
}
