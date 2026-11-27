using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RobotDebugStation
{
    internal static class HealthEvaluator
    {
        public static HealthReport Evaluate(DataSet data, double expectedHz = 90.0)
        {
            HealthReport report = new HealthReport();
            if (data == null || data.Count < 2)
            {
                report.State = HealthState.Warming;
                report.Summary = "样本不足，至少需要 2 帧。";
                return report;
            }

            double[] robotTime = RobotTime(data);
            double duration = robotTime.Length > 1 ? robotTime[robotTime.Length - 1] - robotTime[0] : 0.0;
            double measuredHz = duration > 0.0 ? (data.Count - 1) / duration : 0.0;
            report.SampleRateHz = measuredHz;

            double rateError = expectedHz > 0.0 ? Math.Abs(measuredHz - expectedHz) / expectedHz : 0.0;
            Add(report, "采样帧率", rateError < 0.10, rateError >= 0.25,
                measuredHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz",
                expectedHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz ±10%",
                "检查主循环、WiFi 发送任务和电池状态。");

            int uniqueTimestamps = CountUniqueTimeTicks(robotTime);
            report.UniqueTimestampRatio = (double)uniqueTimestamps / data.Count;
            Add(report, "时间戳唯一率", report.UniqueTimestampRatio > 0.80, report.UniqueTimestampRatio < 0.60,
                (report.UniqueTimestampRatio * 100.0).ToString("F1", CultureInfo.InvariantCulture) + "%",
                "> 80%",
                "主循环可能卡住，或发送任务复用了同一份旧快照。");

            DropEstimate estimate = EstimateDrops(data, robotTime);
            report.EstimatedDropRate = estimate.Rate;
            Add(report, "丢帧率", estimate.Available && estimate.Rate < 0.01, estimate.Available && estimate.Rate > 0.05,
                estimate.Available
                    ? (estimate.Rate * 100.0).ToString("F2", CultureInfo.InvariantCulture) + "%"
                    : "无序号",
                "< 1%",
                estimate.Available ? "检查 WiFi、CAN 队列和接收线程。" : "当前 CSV 没有序号列，只能根据时间间隔粗估。",
                estimate.Available);

            AddFlagCheck(report, data, "up_start", "启动状态", "控制程序处于启动状态。", "检查电池、使能和启动流程。");
            AddFlagCheck(report, data, "gyro_ok", "陀螺仪状态", "陀螺仪读数可信。", "检查 IMU 初始化、零偏标定和接线。");

            int nonzeroErrors = 0;
            bool errorsAvailable = false;
            for (int joint = 1; joint <= 4; joint++)
            {
                double[] errors = data.GetChannel("err" + joint);
                if (errors == null)
                    continue;
                errorsAvailable = true;
                nonzeroErrors += errors.Count(x => !double.IsNaN(x) && Math.Abs(x) > 0.5);
            }
            if (errorsAvailable)
            {
                Add(report, "关节错误位", nonzeroErrors == 0, nonzeroErrors > 0,
                    nonzeroErrors == 0 ? "全部为 0" : nonzeroErrors + " 个非零样本",
                    "全部为 0",
                    "先处理关节错误，再进行控制判据比较。");
            }

            AddCounterDelta(report, data, "rx_missed", "CAN 漏帧增量", "检查 CAN 线束、终端电阻与接收队列。");
            AddQueueCheck(report, data, "rx_fill");
            AddCounterDelta(report, data, "can_tx_fail", "CAN 发送失败增量", "检查 CAN 总线负载和终端电阻。");
            AddLqrChecks(report, data);

            bool blocked = report.Checks.Any(x => x.Available && !x.Passed && x.Critical);
            bool degraded = report.Checks.Any(x => x.Available && !x.Passed && !x.Critical);
            report.State = blocked ? HealthState.Blocked : degraded ? HealthState.Degraded : HealthState.Healthy;
            report.Certified = report.State == HealthState.Healthy;
            report.Score = Score(report.Checks, false);
            List<HealthCheck> lqrChecks = report.Checks.Where(x => x.IsLqr).ToList();
            if (lqrChecks.Count > 0)
                report.LqrScore = Score(lqrChecks, true);
            report.Grade = Grade(report.Score, report.State);
            report.Summary = BuildSummary(report);
            return report;
        }

        private static void AddLqrChecks(HealthReport report, DataSet data)
        {
            LqrTrend trend = LqrAnalysis.Compute(data);
            report.Lqr = trend;
            if (data.GetChannel("lqr_state") == null || trend.StartedSampleCount == 0)
                return;
            if (trend.SampleCount == 0)
            {
                AddLqr(report, "LQR 生效占比", false, true, "0%", "≥ 95%",
                    "整段没有 lqr_active=1。先查 scale_zero、门限拦截和起立交接。");
                return;
            }

            AddLqr(report, "LQR 生效占比", trend.ActiveRatio >= 0.95, true,
                Percent(trend.ActiveRatio), "≥ 95%",
                trend.ActiveRatio >= 0.95
                    ? "LQR 在启动窗口内持续生效。"
                    : "门限反复拦截或 scale 被清零；优先查 gate_block/scale_zero。");
            AddLqr(report, "门限拦截占比", trend.GateBlockRatio <= 0.05, false,
                Percent(trend.GateBlockRatio), "≤ 5%",
                trend.GateBlockRatio <= 0.05
                    ? "交接门限没有持续拦截。"
                    : "摆幅过大或起立交接未完成，先稳住起立过程。");
            if (trend.SteadySampleCount > 0)
            {
                bool positionSafe = trend.SteadyXSatRatio <= 0.10 &&
                                    trend.SteadyMaxAbsXmm <= 20.0;
                AddLqr(report, "稳态位置饱和/越界", positionSafe, true,
                    Percent(trend.SteadyXSatRatio) + " · |x|max " +
                    trend.SteadyMaxAbsXmm.ToString("F1", CultureInfo.InvariantCulture) + " mm",
                    "稳态饱和 ≤ 10% 且 |x| ≤ 20 mm",
                    positionSafe
                        ? "稳态位置未饱和，且没有越过 2 cm 工程判据。"
                        : "稳态位置顶到限幅或越过 2 cm，后续数据不能证明 LQR 能回中。");
            }
            else
            {
                AddLqr(report, "稳态位置饱和/越界", true, false,
                    trend.HasTrim ? "学习期/未收敛" : "无稳态样本",
                    "学习期不评位置；稳态需 |x| ≤ 20 mm",
                    "延长测试，待 trim 收敛后再评价位置。",
                    false);
            }
            AddLqr(report, "LQR 关闭占比", trend.ScaleZeroRatio <= 0.0, true,
                Percent(trend.ScaleZeroRatio), "0%",
                trend.ScaleZeroRatio <= 0.0
                    ? "启动窗口没有混入 PID 段。"
                    : "这段数据含 PID 帧，不能把漂移或稳定归因于 LQR。");

            double signedDisplacementCm = trend.SignedDisplacementMm / 10.0;
            if (trend.WindowSeconds < 60.0)
            {
                bool shortPass = Math.Abs(signedDisplacementCm) <= 2.0;
                AddLqr(report, "短测绝对位移", shortPass, true,
                    signedDisplacementCm.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " cm",
                    "|∫v_ms dt| ≤ 2 cm",
                    shortPass
                        ? "短测有符号位移在 2 cm 内。"
                        : "短测已越过 2 cm；检查偏置符号和 LQR/PID 状态。");
            }
            else
            {
                double driftCmMin = Math.Abs(trend.DisplacementRateCmMin);
                bool driftPassed = driftCmMin <= 0.5;
                AddLqr(report, "位移速率", driftPassed, true,
                    driftCmMin.ToString("F3", CultureInfo.InvariantCulture) + " cm/min · ∫v=" +
                    signedDisplacementCm.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + " cm",
                    "|∫v_ms dt / t| ≤ 0.5 cm/min",
                    driftPassed
                        ? "有符号位移速率没有持续漂移。"
                        : "正在漂移；结合 trim_int 和 v_ms 判断是偏置还是门限问题。");
            }
            AddLqr(report, "Pitch 波动", trend.PitchSigmaDeg <= 0.5, false,
                trend.PitchSigmaDeg.ToString("F3", CultureInfo.InvariantCulture) + "°",
                "σ ≤ 0.5°",
                trend.PitchSigmaDeg <= 0.5
                    ? "俯仰波动在 LQR 小角度窗口内。"
                    : "抖动或慢摆，先查滤波、门限和增益。");

            if (trend.HasTrim)
            {
                bool trimPass = trend.TrimConverged && !trend.TrimSaturated;
                AddLqr(report, "自适应积分收敛", trimPass, false,
                    trend.TrimDeg.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + "° / " +
                    trend.TrimSlopeDegPerSec.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " °/s",
                    "末 10 s |斜率| < 0.02 °/s 且未贴 ±2°",
                    trimPass
                        ? "积分已收敛，可据此判断该地面的稳态偏置。"
                        : trend.TrimSaturated
                            ? "积分已贴限幅，外环权限不够；不要继续加 KI。"
                            : "仍在学习；延长测试窗口，不要据此判 T33 通过。");
            }
        }

        private static void AddLqr(
            HealthReport report,
            string name,
            bool passed,
            bool critical,
            string measured,
            string criterion,
            string advice,
            bool available = true)
        {
            Add(report, name, passed, critical, measured, criterion, advice, available);
            HealthCheck check = report.Checks[report.Checks.Count - 1];
            check.IsLqr = true;
            check.PassedAdvice = passed ? advice : null;
        }

        private static string Percent(double ratio)
        {
            return (ratio * 100.0).ToString("F1", CultureInfo.InvariantCulture) + "%";
        }

        private static int Score(IList<HealthCheck> checks, bool lqrOnly)
        {
            double weight = 0.0;
            double points = 0.0;
            foreach (HealthCheck check in checks)
            {
                if (!check.Available || lqrOnly && !check.IsLqr)
                    continue;
                double itemWeight = check.Critical ? 3.0 : 1.0;
                weight += itemWeight;
                if (check.Passed)
                    points += itemWeight;
            }
            int score = weight <= 0.0 ? 0 : (int)Math.Round(points / weight * 100.0);
            if (checks.Any(x => x.Available && !x.Passed && x.Critical))
                score = Math.Min(score, 59);
            return Math.Max(0, Math.Min(100, score));
        }

        private static string Grade(int score, HealthState state)
        {
            if (state == HealthState.Warming)
                return "—";
            if (score >= 90 && state == HealthState.Healthy)
                return "A";
            if (score >= 80)
                return "B";
            if (score >= 60)
                return "C";
            return "D";
        }

        private static void AddFlagCheck(
            HealthReport report,
            DataSet data,
            string key,
            string label,
            string advicePass,
            string adviceFail)
        {
            double[] values = data.GetChannel(key);
            if (values == null || values.Length == 0)
                return;
            int last = FindFiniteReverse(values);
            bool passed = last >= 0 && values[last] >= 0.5;
            Add(report, label, passed, true,
                passed ? "正常" : "未置位",
                "最近样本为 1",
                passed ? advicePass : adviceFail);
        }

        private static void AddCounterDelta(
            HealthReport report,
            DataSet data,
            string key,
            string label,
            string advice)
        {
            double[] values = data.GetChannel(key);
            if (values == null || values.Length == 0)
                return;
            int first = FindFinite(values);
            int last = FindFiniteReverse(values);
            if (first < 0 || last < first)
                return;
            double delta = values[last] - values[first];
            bool passed = delta <= 0.5;
            Add(report, label, passed, false,
                delta.ToString("F0", CultureInfo.InvariantCulture),
                "增量 = 0",
                passed ? "计数稳定。" : advice);
        }

        private static void AddQueueCheck(HealthReport report, DataSet data, string key)
        {
            double[] values = data.GetChannel(key);
            if (values == null || values.Length == 0)
                return;
            List<double> finite = values.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList();
            if (finite.Count == 0)
                return;
            double median = finite[finite.Count / 2];
            bool passed = median <= 0.5;
            Add(report, "CAN 队列中位数", passed, false,
                median.ToString("F0", CultureInfo.InvariantCulture) + " 帧",
                "中位数 = 0",
                passed ? "接收队列处于空闲状态。" : "接收队列持续积压，检查 CAN 节点速率和读取优先级。");
        }

        private static void Add(
            HealthReport report,
            string name,
            bool passed,
            bool critical,
            string measured,
            string criterion,
            string advice,
            bool available = true)
        {
            report.Checks.Add(new HealthCheck
            {
                Name = name,
                Passed = passed,
                Critical = critical && !passed,
                Available = available,
                Measured = measured,
                Criterion = criterion,
                Advice = advice
            });
        }

        private static DropEstimate EstimateDrops(DataSet data, double[] time)
        {
            DropEstimate output = new DropEstimate();
            if (data.Sequence != null && data.Sequence.Length > 1)
            {
                long expected = 0;
                long missing = 0;
                for (int i = 1; i < data.Sequence.Length; i++)
                {
                    long previous = data.Sequence[i - 1];
                    long current = data.Sequence[i];
                    if (previous < 0 || current < 0)
                        continue;
                    long difference = current - previous;
                    if (difference > 1 && difference < 100000)
                        missing += difference - 1;
                    expected += Math.Max(1, difference);
                }
                output.Available = expected > 0;
                output.Rate = expected > 0 ? (double)missing / expected : 0.0;
                return output;
            }

            List<double> positiveDeltas = new List<double>();
            for (int i = 1; i < time.Length; i++)
            {
                double delta = time[i] - time[i - 1];
                if (delta > 0.0 && !double.IsInfinity(delta))
                    positiveDeltas.Add(delta);
            }
            if (positiveDeltas.Count == 0)
                return output;
            positiveDeltas.Sort();
            double median = positiveDeltas[positiveDeltas.Count / 2];
            int suspicious = positiveDeltas.Count(x => x > median * 1.8);
            output.Available = true;
            output.Rate = (double)suspicious / (positiveDeltas.Count + 1);
            return output;
        }

        private static int CountUniqueTimeTicks(double[] time)
        {
            HashSet<long> unique = new HashSet<long>();
            foreach (double value in time)
            {
                if (!double.IsNaN(value) && !double.IsInfinity(value))
                    unique.Add((long)Math.Round(value * 1000000.0));
            }
            return unique.Count;
        }

        private static double[] RobotTime(DataSet data)
        {
            double[] raw;
            if (!data.Channels.TryGetValue("t_ms", out raw) || raw.Length == 0)
                return data.Time;

            double[] result = new double[raw.Length];
            long wrapOffset = 0;
            long first = 0;
            long previous = 0;
            bool hasPrevious = false;
            for (int i = 0; i < raw.Length; i++)
            {
                if (double.IsNaN(raw[i]) || double.IsInfinity(raw[i]))
                {
                    result[i] = i > 0 ? result[i - 1] : 0.0;
                    continue;
                }
                long current = (long)raw[i];
                if (hasPrevious && current < previous)
                    wrapOffset += 1L << 32;
                long unwrapped = current + wrapOffset;
                if (!hasPrevious)
                {
                    first = unwrapped;
                    hasPrevious = true;
                }
                previous = current;
                result[i] = (unwrapped - first) / 1000.0;
            }
            return result;
        }

        private static int FindFinite(double[] values)
        {
            for (int i = 0; i < values.Length; i++)
                if (!double.IsNaN(values[i]))
                    return i;
            return -1;
        }

        private static int FindFiniteReverse(double[] values)
        {
            for (int i = values.Length - 1; i >= 0; i--)
                if (!double.IsNaN(values[i]))
                    return i;
            return -1;
        }

        private static string BuildSummary(HealthReport report)
        {
            string score = report.Score + "/100";
            if (report.LqrScore.HasValue)
                score += " · LQR " + report.LqrScore.Value + "/100";
            switch (report.State)
            {
                case HealthState.Healthy:
                    return score + " · 数据健康，可用于统计、参数对比和正式导出。";
                case HealthState.Degraded:
                    return score + " · 数据可用但存在告警，正式结论请谨慎。";
                case HealthState.Blocked:
                {
                    HealthCheck first = report.Checks.FirstOrDefault(x => x.Available && !x.Passed && x.Critical);
                    return first == null
                        ? score + " · 数据未通过健康门禁。"
                        : score + " · 未通过门禁：" + first.Name + "。请先排查。";
                }
                default:
                    return "正在体检，数据尚未认证。";
            }
        }

        private sealed class DropEstimate
        {
            public bool Available { get; set; }
            public double Rate { get; set; }
        }
    }
}
