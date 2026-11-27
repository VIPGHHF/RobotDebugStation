using System;
using System.Collections.Generic;
using System.Linq;

namespace RobotDebugStation
{
    internal static class Analysis
    {
        public static List<MetricSummary> Summarize(DataSet data, IEnumerable<string> keys, double t0, double t1)
        {
            List<MetricSummary> result = new List<MetricSummary>();
            if (data == null)
                return result;

            foreach (string key in keys.Distinct())
            {
                double[] values = data.GetChannel(key);
                if (values == null)
                    continue;

                List<double> selected = new List<double>();
                int count = Math.Min(data.Time.Length, values.Length);
                for (int i = 0; i < count; i++)
                {
                    if (data.Time[i] >= t0 && data.Time[i] <= t1 && !double.IsNaN(values[i]))
                        selected.Add(values[i]);
                }
                if (selected.Count == 0)
                    continue;

                FieldSpec spec = FieldRegistry.Get(key);
                double mean = selected.Average();
                double variance = selected.Count > 1
                    ? selected.Sum(x => (x - mean) * (x - mean)) / selected.Count
                    : 0.0;
                result.Add(new MetricSummary
                {
                    Key = key,
                    DisplayName = spec.DisplayName,
                    Unit = spec.Unit,
                    Count = selected.Count,
                    Mean = mean,
                    Sigma = Math.Sqrt(Math.Max(0.0, variance)),
                    Minimum = selected.Min(),
                    Maximum = selected.Max()
                });
            }
            return result;
        }

        public static SpectrumResult ComputeSpectrum(
            DataSet data,
            string key,
            double t0,
            double t1,
            bool removeTrend = true)
        {
            SpectrumResult empty = new SpectrumResult { Key = key };
            if (data == null)
                return empty;
            double[] values = data.GetChannel(key);
            if (values == null)
                return empty;

            List<double> time = new List<double>();
            List<double> selected = new List<double>();
            int count = Math.Min(data.Time.Length, values.Length);
            for (int i = 0; i < count; i++)
            {
                if (data.Time[i] < t0 || data.Time[i] > t1 || double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    continue;
                time.Add(data.Time[i]);
                selected.Add(values[i]);
            }
            if (selected.Count < 32)
                return empty;

            List<double> deltas = new List<double>();
            for (int i = 1; i < time.Count; i++)
            {
                double dt = time[i] - time[i - 1];
                if (dt > 0 && !double.IsInfinity(dt))
                    deltas.Add(dt);
            }
            if (deltas.Count == 0)
                return empty;
            deltas.Sort();
            double medianDt = deltas[deltas.Count / 2];
            double fs = 1.0 / medianDt;

            int n = selected.Count;
            double mean = selected.Average();
            double[] x = selected.Select(v => v - mean).ToArray();

            if (removeTrend && n > 2)
            {
                double mid = (n - 1) / 2.0;
                double sxy = 0.0;
                double sxx = 0.0;
                for (int i = 0; i < n; i++)
                {
                    sxy += (i - mid) * x[i];
                    sxx += (i - mid) * (i - mid);
                }
                if (sxx > 0)
                {
                    double slope = sxy / sxx;
                    for (int i = 0; i < n; i++)
                        x[i] -= slope * (i - mid);
                }
            }

            double[] window = new double[n];
            double sumWindowSquared = 0.0;
            if (n > 1)
            {
                for (int i = 0; i < n; i++)
                {
                    window[i] = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (n - 1));
                    sumWindowSquared += window[i] * window[i];
                }
            }
            else
            {
                window[0] = 1.0;
                sumWindowSquared = 1.0;
            }

            int fftSize = NextPowerOfTwo(n);
            Complex[] buffer = new Complex[fftSize];
            for (int i = 0; i < n; i++)
                buffer[i] = new Complex(x[i] * window[i], 0.0);
            Fft(buffer);

            int half = fftSize / 2;
            double norm = fs * sumWindowSquared;
            if (norm <= 0.0)
                return empty;

            double[] frequencies = new double[half];
            double[] power = new double[half];
            double df = fs / fftSize;
            for (int i = 0; i < half; i++)
            {
                frequencies[i] = i * df;
                double re = buffer[i].Real;
                double im = buffer[i].Imaginary;
                power[i] = (re * re + im * im) / norm;
            }

            SpectrumResult result = new SpectrumResult
            {
                Key = key,
                Frequencies = frequencies,
                Power = power,
                SampleRateHz = fs,
                SampleCount = n
            };
            result.Peaks = FindPeaks(frequencies, power, 5, 0.08);
            result.Bands = BandPower(frequencies, power);
            return result;
        }

        private static List<PeakResult> FindPeaks(double[] freqs, double[] power, int top, double relative)
        {
            List<PeakResult> candidates = new List<PeakResult>();
            if (power.Length < 3)
                return candidates;
            double maximum = power.Max();
            if (maximum <= 0.0)
                return candidates;

            for (int i = 1; i < power.Length - 1; i++)
            {
                if (power[i] > power[i - 1] && power[i] >= power[i + 1] &&
                    power[i] >= relative * maximum)
                {
                    double a = power[i - 1];
                    double b = power[i];
                    double c = power[i + 1];
                    double denominator = a - 2.0 * b + c;
                    double delta = Math.Abs(denominator) > 1e-20
                        ? 0.5 * (a - c) / denominator
                        : 0.0;
                    double frequency = freqs[i] + delta * (freqs[1] - freqs[0]);
                    candidates.Add(new PeakResult { FrequencyHz = frequency, Power = b });
                }
            }
            return candidates.OrderByDescending(x => x.Power).Take(top).ToList();
        }

        private static List<BandResult> BandPower(double[] freqs, double[] power)
        {
            double[][] ranges =
            {
                new[] { 0.05, 1.0 },
                new[] { 1.0, 10.0 },
                new[] { 10.0, 30.0 },
                new[] { 30.0, 1e9 }
            };
            List<BandResult> bands = new List<BandResult>();
            double total = 0.0;
            foreach (double[] range in ranges)
            {
                double energy = 0.0;
                for (int i = 0; i < freqs.Length; i++)
                {
                    if (freqs[i] >= range[0] && freqs[i] < range[1])
                        energy += power[i];
                }
                total += energy;
                bands.Add(new BandResult { LowHz = range[0], HighHz = range[1], Energy = energy });
            }
            foreach (BandResult band in bands)
                band.Percent = total <= 0.0 ? 0.0 : band.Energy / total * 100.0;
            return bands;
        }

        public static MetricSummary Summary(DataSet data, string key, double t0, double t1)
        {
            return Summarize(data, new[] { key }, t0, t1).FirstOrDefault();
        }

        private static int NextPowerOfTwo(int value)
        {
            int power = 1;
            while (power < value)
                power <<= 1;
            return power;
        }

        private static void Fft(Complex[] data)
        {
            int n = data.Length;
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                while ((j & bit) != 0)
                {
                    j ^= bit;
                    bit >>= 1;
                }
                j |= bit;
                if (i < j)
                {
                    Complex swap = data[i];
                    data[i] = data[j];
                    data[j] = swap;
                }
            }

            for (int length = 2; length <= n; length <<= 1)
            {
                double angle = -2.0 * Math.PI / length;
                Complex wLength = new Complex(Math.Cos(angle), Math.Sin(angle));
                for (int i = 0; i < n; i += length)
                {
                    Complex w = new Complex(1.0, 0.0);
                    int half = length >> 1;
                    for (int k = 0; k < half; k++)
                    {
                        Complex u = data[i + k];
                        Complex v = data[i + k + half] * w;
                        data[i + k] = u + v;
                        data[i + k + half] = u - v;
                        w *= wLength;
                    }
                }
            }
        }

        private struct Complex
        {
            public readonly double Real;
            public readonly double Imaginary;

            public Complex(double real, double imaginary)
            {
                Real = real;
                Imaginary = imaginary;
            }

            public static Complex operator +(Complex a, Complex b)
            {
                return new Complex(a.Real + b.Real, a.Imaginary + b.Imaginary);
            }

            public static Complex operator -(Complex a, Complex b)
            {
                return new Complex(a.Real - b.Real, a.Imaginary - b.Imaginary);
            }

            public static Complex operator *(Complex a, Complex b)
            {
                return new Complex(
                    a.Real * b.Real - a.Imaginary * b.Imaginary,
                    a.Real * b.Imaginary + a.Imaginary * b.Real);
            }
        }
    }
}
