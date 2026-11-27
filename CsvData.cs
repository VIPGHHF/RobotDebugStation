using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace RobotDebugStation
{
    internal sealed class CsvLoadResult
    {
        public DataSet Data { get; set; }
        public List<string> Warnings { get; set; }

        public CsvLoadResult()
        {
            Warnings = new List<string>();
        }
    }

    internal static class CsvData
    {
        public static CsvLoadResult Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("CSV path is empty.", "path");
            if (!File.Exists(path))
                throw new FileNotFoundException("CSV file not found.", path);

            FileInfo info = new FileInfo(path);
            using (StreamReader reader = new StreamReader(path, Encoding.UTF8, true))
            {
                CsvLoadResult result = Load(reader, Path.GetFileName(path), path);
                result.Data.CapturedAt = info.LastWriteTime;
                return result;
            }
        }

        public static CsvLoadResult LoadEmbedded(string resourceName, string displayName)
        {
            using (Stream stream = typeof(CsvData).Assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new FileNotFoundException("Embedded sample was not found: " + resourceName);
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    CsvLoadResult result = Load(reader, displayName, "embedded://" + displayName);
                    result.Data.CapturedAt = new DateTime(2026, 11, 22, 21, 7, 0);
                    result.Data.FirmwareSha = "historical sample";
                    return result;
                }
            }
        }

        private static CsvLoadResult Load(TextReader reader, string sourceName, string sourcePath)
        {
            CsvLoadResult result = new CsvLoadResult();
            string headerLine = reader.ReadLine();
            if (string.IsNullOrWhiteSpace(headerLine))
                throw new InvalidDataException("CSV has no header.");

            List<string> headers = ParseLine(headerLine)
                .Select(FieldRegistry.NormalizeHeader)
                .ToList();
            Dictionary<string, List<double>> columns = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
            foreach (string header in headers)
            {
                if (!columns.ContainsKey(header))
                    columns[header] = new List<double>();
            }

            int lineNumber = 1;
            int skipped = 0;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                List<string> cells = ParseLine(line);
                if (cells.Count < headers.Count)
                {
                    skipped++;
                    if (result.Warnings.Count < 8)
                        result.Warnings.Add("第 " + lineNumber + " 行字段数不足，已跳过。");
                    continue;
                }

                Dictionary<string, double> row = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                bool numericRow = true;
                for (int i = 0; i < headers.Count; i++)
                {
                    double value;
                    if (double.TryParse(cells[i], NumberStyles.Float | NumberStyles.AllowThousands,
                        CultureInfo.InvariantCulture, out value))
                    {
                        row[headers[i]] = value;
                    }
                    else
                    {
                        numericRow = false;
                    }
                }

                if (!numericRow)
                {
                    skipped++;
                    continue;
                }

                foreach (KeyValuePair<string, List<double>> column in columns)
                {
                    double value;
                    column.Value.Add(row.TryGetValue(column.Key, out value) ? value : double.NaN);
                }
            }

            int count = columns.Count == 0 ? 0 : columns.Values.Max(x => x.Count);
            if (count == 0)
                throw new InvalidDataException("CSV contains no numeric samples.");
            if (skipped > 0)
                result.Warnings.Add("共跳过 " + skipped + " 行无效数据。");

            DataSet data = new DataSet
            {
                SourceName = sourceName,
                SourcePath = sourcePath,
                CapturedAt = DateTime.Now
            };
            data.Time = BuildTime(columns, count);

            foreach (KeyValuePair<string, List<double>> column in columns)
            {
                double[] values = column.Value.ToArray();
                if (values.Length > 0 && column.Key != "t_s")
                    data.Channels[column.Key] = values;
            }

            AddDerivedChannels(data);
            if (data.Channels.ContainsKey("seq"))
            {
                data.Sequence = data.Channels["seq"].Select(x => double.IsNaN(x) ? -1L : Convert.ToInt64(x)).ToArray();
            }

            LoadSidecarMetadata(data, sourcePath);
            result.Data = data;
            return result;
        }

        private static double[] BuildTime(Dictionary<string, List<double>> columns, int count)
        {
            List<double> timeColumn;
            if (columns.TryGetValue("t_s", out timeColumn))
                return timeColumn.ToArray();

            if (columns.TryGetValue("t_ms", out timeColumn))
            {
                double[] time = new double[Math.Min(count, timeColumn.Count)];
                for (int i = 0; i < time.Length; i++)
                    time[i] = timeColumn[i] / 1000.0;
                if (time.Length > 1)
                {
                    double origin = time[0];
                    for (int i = 0; i < time.Length; i++)
                        time[i] -= origin;
                }
                return time;
            }

            double[] fallback = new double[count];
            for (int i = 0; i < fallback.Length; i++)
                fallback[i] = i * 0.01;
            return fallback;
        }

        private static void AddDerivedChannels(DataSet data)
        {
            AddScaled(data, "tmos1_c", "tmos1", 100.0 / 255.0, 0.0);
            AddScaled(data, "tmos2_c", "tmos2", 100.0 / 255.0, 0.0);
            AddScaled(data, "tmos3_c", "tmos3", 100.0 / 255.0, 0.0);
            AddScaled(data, "tmos4_c", "tmos4", 100.0 / 255.0, 0.0);
            AddScaled(data, "tmot1_c", "tmot1", 100.0 / 255.0, 0.0);
            AddScaled(data, "tmot2_c", "tmot2", 100.0 / 255.0, 0.0);
            AddScaled(data, "tmot3_c", "tmot3", 100.0 / 255.0, 0.0);
            AddScaled(data, "tmot4_c", "tmot4", 100.0 / 255.0, 0.0);
            AddScaled(data, "vel1_out", "vel1", -1.0 / 5.7, 0.0);
            AddScaled(data, "vel2_out", "vel2", -1.0 / 5.7, 0.0);
            AddBodyVelocity(data);
            NormalizeAdaptiveTrim(data);
            AddLqrBits(data);
            if (data.Channels.ContainsKey("rx_fill"))
            {
                int frameLength = data.Channels.ContainsKey("trim_int")
                    ? 157
                    : data.Channels.ContainsKey("lqr_state") ? 155 : 152;
                data.Channels["frame_len"] = Enumerable.Repeat((double)frameLength, data.Count).ToArray();
            }
        }

        private static void AddScaled(DataSet data, string key, string sourceKey, double scale, double offset)
        {
            double[] source;
            if (!data.Channels.TryGetValue(sourceKey, out source))
                return;
            double[] derived = new double[source.Length];
            for (int i = 0; i < source.Length; i++)
                derived[i] = double.IsNaN(source[i]) ? double.NaN : source[i] * scale + offset;
            data.Channels[key] = derived;
        }

        private static void AddBodyVelocity(DataSet data)
        {
            double[] vel1;
            double[] vel2;
            if (!data.Channels.TryGetValue("vel1", out vel1) ||
                !data.Channels.TryGetValue("vel2", out vel2))
                return;
            int count = Math.Min(vel1.Length, vel2.Length);
            double[] derived = new double[count];
            for (int i = 0; i < count; i++)
                derived[i] = double.IsNaN(vel1[i]) || double.IsNaN(vel2[i])
                    ? double.NaN
                    : -((vel1[i] + vel2[i]) / 2.0) / 5.7 * 0.069;
            data.Channels["v_ms"] = derived;
        }

        private static void NormalizeAdaptiveTrim(DataSet data)
        {
            double[] trim;
            if (!data.Channels.TryGetValue("trim_int", out trim) || trim.Length == 0)
                return;
            double[] finite = trim.Where(x => !double.IsNaN(x) && !double.IsInfinity(x)).ToArray();
            if (finite.Length == 0 || finite.Max(x => Math.Abs(x)) <= 2.5)
                return;

            double[] raw = trim.ToArray();
            double[] degrees = raw.Select(x => double.IsNaN(x) ? double.NaN : x / 100.0).ToArray();
            data.Channels["trim_int_raw"] = raw;
            data.Channels["trim_int"] = degrees;
        }

        private static void AddLqrBits(DataSet data)
        {
            double[] state;
            if (!data.Channels.TryGetValue("lqr_state", out state))
                return;
            data.Channels["lqr_active"] = state.Select(x =>
                double.IsNaN(x) ? double.NaN : (((int)x & 0x01) != 0 ? 1.0 : 0.0)).ToArray();
            data.Channels["gate_block"] = state.Select(x =>
                double.IsNaN(x) ? double.NaN : (((int)x & 0x02) != 0 ? 1.0 : 0.0)).ToArray();
            data.Channels["x_sat"] = state.Select(x =>
                double.IsNaN(x) ? double.NaN : (((int)x & 0x04) != 0 ? 1.0 : 0.0)).ToArray();
            data.Channels["scale_zero"] = state.Select(x =>
                double.IsNaN(x) ? double.NaN : (((int)x & 0x08) != 0 ? 1.0 : 0.0)).ToArray();
        }

        private static void LoadSidecarMetadata(DataSet data, string csvPath)
        {
            if (string.IsNullOrEmpty(csvPath) || !File.Exists(csvPath))
                return;

            string directory = Path.GetDirectoryName(csvPath);
            string manifest = Path.Combine(directory ?? "", "manifest.json");
            if (!File.Exists(manifest))
                return;

            try
            {
                string text = File.ReadAllText(manifest, Encoding.UTF8);
                System.Web.Script.Serialization.JavaScriptSerializer serializer =
                    new System.Web.Script.Serialization.JavaScriptSerializer();
                Dictionary<string, object> root =
                    serializer.Deserialize<Dictionary<string, object>>(text);
                object firmware;
                if (root.TryGetValue("firmware_sha", out firmware) && firmware != null)
                    data.FirmwareSha = Convert.ToString(firmware, CultureInfo.InvariantCulture);
                foreach (KeyValuePair<string, object> pair in root)
                {
                    if (pair.Value == null || pair.Value is Dictionary<string, object> || pair.Value is object[])
                        continue;
                    data.Metadata[pair.Key] = Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                }
            }
            catch
            {
                // Sidecar metadata is useful but never a reason to reject samples.
            }
        }

        private static List<string> ParseLine(string line)
        {
            List<string> result = new List<string>();
            StringBuilder cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = !quoted;
                    }
                }
                else if (c == ',' && !quoted)
                {
                    result.Add(cell.ToString().Trim());
                    cell.Length = 0;
                }
                else
                {
                    cell.Append(c);
                }
            }
            result.Add(cell.ToString().Trim());
            return result;
        }
    }
}
