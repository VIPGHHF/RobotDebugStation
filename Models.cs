using System;
using System.Collections.Generic;
using System.Linq;

namespace RobotDebugStation
{
    internal enum SignalRole
    {
        Command,
        Feedback,
        State,
        Diagnostic,
        Derived
    }

    internal enum HealthState
    {
        Warming,
        Healthy,
        Degraded,
        Blocked
    }

    internal sealed class FieldSpec
    {
        public string Key { get; set; }
        public string RawName { get; set; }
        public string DisplayName { get; set; }
        public string Group { get; set; }
        public string Unit { get; set; }
        public double Scale { get; set; }
        public double Offset { get; set; }
        public SignalRole Role { get; set; }
        public string Description { get; set; }
        public string Color { get; set; }
        public bool IsBoolean { get; set; }
        public bool IsDerived { get; set; }

        public FieldSpec()
        {
            Scale = 1.0;
            Offset = 0.0;
            Unit = "";
            Color = "#4EC9B0";
        }

        public override string ToString()
        {
            string suffix = string.IsNullOrEmpty(Unit) ? "" : " [" + Unit + "]";
            return DisplayName + suffix;
        }
    }

    internal sealed class DataSet
    {
        public string SourceName { get; set; }
        public string SourcePath { get; set; }
        public string FirmwareSha { get; set; }
        public DateTime CapturedAt { get; set; }
        public double[] Time { get; set; }
        public Dictionary<string, double[]> Channels { get; set; }
        public long[] Sequence { get; set; }
        public Dictionary<string, string> Metadata { get; set; }
        public bool IsLive { get; set; }

        public DataSet()
        {
            Channels = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            Metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Time = new double[0];
            Sequence = new long[0];
            FirmwareSha = "";
            SourceName = "";
            SourcePath = "";
            CapturedAt = DateTime.Now;
        }

        public int Count
        {
            get { return Time == null ? 0 : Time.Length; }
        }

        public double StartTime
        {
            get { return Count == 0 ? 0.0 : Time[0]; }
        }

        public double EndTime
        {
            get { return Count == 0 ? 0.0 : Time[Count - 1]; }
        }

        public double[] GetChannel(string key)
        {
            double[] values;
            return Channels.TryGetValue(key, out values) ? values : null;
        }

        public IList<string> AvailableKeys
        {
            get
            {
                return Channels.Keys
                    .OrderBy(k => FieldRegistry.Get(k).Group)
                    .ThenBy(k => FieldRegistry.Get(k).DisplayName)
                    .ToList();
            }
        }
    }

    internal sealed class MetricSummary
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string Unit { get; set; }
        public int Count { get; set; }
        public double Mean { get; set; }
        public double Sigma { get; set; }
        public double Minimum { get; set; }
        public double Maximum { get; set; }
        public double PeakToPeak { get { return Maximum - Minimum; } }
    }

    internal sealed class HealthCheck
    {
        public string Name { get; set; }
        public bool Passed { get; set; }
        public bool Available { get; set; }
        public bool Critical { get; set; }
        public bool IsLqr { get; set; }
        public string Measured { get; set; }
        public string Criterion { get; set; }
        public string Advice { get; set; }
        public string PassedAdvice { get; set; }

        public HealthCheck()
        {
            Available = true;
        }
    }

    internal sealed class HealthReport
    {
        public HealthState State { get; set; }
        public bool Certified { get; set; }
        public int Score { get; set; }
        public int? LqrScore { get; set; }
        public string Grade { get; set; }
        public string Summary { get; set; }
        public List<HealthCheck> Checks { get; set; }
        public double SampleRateHz { get; set; }
        public double UniqueTimestampRatio { get; set; }
        public double EstimatedDropRate { get; set; }
        public LqrTrend Lqr { get; set; }

        public HealthReport()
        {
            Checks = new List<HealthCheck>();
            State = HealthState.Warming;
            Summary = "正在等待数据";
            Grade = "—";
        }
    }

    internal sealed class LqrTrend
    {
        public bool Available { get; set; }
        public bool HasTrim { get; set; }
        public string Status { get; set; }
        public string Prediction { get; set; }
        public string TrimStatus { get; set; }
        public string Summary { get; set; }
        public double WindowSeconds { get; set; }
        public int SampleCount { get; set; }
        public int StartedSampleCount { get; set; }
        public double CurrentXmm { get; set; }
        public double XSpanMm { get; set; }
        public double XMaxAbsMm { get; set; }
        public double SignedDisplacementMm { get; set; }
        public double PathLengthMm { get; set; }
        public double DisplacementRateCmMin { get; set; }
        public double XSlopeMmPerSec { get; set; }
        public double SteadyStartSeconds { get; set; }
        public double SteadyWindowSeconds { get; set; }
        public int SteadySampleCount { get; set; }
        public double SteadyMaxAbsXmm { get; set; }
        public double SteadyXSatRatio { get; set; }
        public double PredictedLimitSeconds { get; set; }
        public bool Diverging { get; set; }
        public double ActiveRatio { get; set; }
        public double GateBlockRatio { get; set; }
        public double XSatRatio { get; set; }
        public double ScaleZeroRatio { get; set; }
        public double PitchSigmaDeg { get; set; }
        public double TrimDeg { get; set; }
        public double TrimSlopeDegPerSec { get; set; }
        public bool TrimConverged { get; set; }
        public bool TrimSaturated { get; set; }
        public double VmsMedian { get; set; }
        public double VmsMax { get; set; }

        public LqrTrend()
        {
            Status = "无 LQR 数据";
            Prediction = "—";
            TrimStatus = "—";
            Summary = "当前数据没有 lqr_state，按旧版通用遥测处理。";
            PredictedLimitSeconds = double.NaN;
        }
    }

    internal sealed class SpectrumResult
    {
        public string Key { get; set; }
        public double[] Frequencies { get; set; }
        public double[] Power { get; set; }
        public List<PeakResult> Peaks { get; set; }
        public List<BandResult> Bands { get; set; }
        public double SampleRateHz { get; set; }
        public int SampleCount { get; set; }

        public SpectrumResult()
        {
            Frequencies = new double[0];
            Power = new double[0];
            Peaks = new List<PeakResult>();
            Bands = new List<BandResult>();
        }
    }

    internal sealed class PeakResult
    {
        public double FrequencyHz { get; set; }
        public double Power { get; set; }
    }

    internal sealed class BandResult
    {
        public double LowHz { get; set; }
        public double HighHz { get; set; }
        public double Energy { get; set; }
        public double Percent { get; set; }
    }

    internal sealed class SessionInfo
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public DateTime CreatedAt { get; set; }
        public string Source { get; set; }
        public int Rows { get; set; }
        public string Health { get; set; }
        public bool Certified { get; set; }

        public SessionInfo()
        {
            Path = "";
            Name = "";
            Source = "";
            Health = "";
        }
    }
}
