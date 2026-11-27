using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace RobotDebugStation
{
    internal static class SessionStore
    {
        private static readonly object FileLock = new object();

        public static string AppDataRoot
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(local, "RobotDebugStation");
            }
        }

        public static string StatePath
        {
            get { return Path.Combine(AppDataRoot, "state.json"); }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(AppDataRoot, "config.json"); }
        }

        public static string SchemaPath
        {
            get { return Path.Combine(AppDataRoot, "field_registry.json"); }
        }

        public static string SessionsRoot
        {
            get
            {
                string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return Path.Combine(documents, "RobotDebugStation", "Sessions");
            }
        }

        public static string PlotsRoot
        {
            get
            {
                string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return Path.Combine(documents, "RobotDebugStation", "Plots");
            }
        }

        public static string McpExecutablePath
        {
            get
            {
                string directory = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);
                return Path.Combine(directory ?? "", "RobotDebugStation.Mcp.exe");
            }
        }

        public static void EnsureFolders()
        {
            Directory.CreateDirectory(AppDataRoot);
            Directory.CreateDirectory(SessionsRoot);
            Directory.CreateDirectory(PlotsRoot);
            WriteSchemaSnapshot();
        }

        public static string ExportSession(
            DataSet data,
            IEnumerable<string> selectedChannels,
            double viewStart,
            double viewEnd,
            HealthReport health,
            IDictionary<string, object> extraMetadata)
        {
            if (data == null || data.Count == 0)
                throw new InvalidOperationException("没有可导出的数据。");
            EnsureFolders();

            string safeSource = MakeSafeName(string.IsNullOrEmpty(data.SourceName) ? "capture" : data.SourceName);
            string name = "session_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + safeSource;
            string directory = Path.Combine(SessionsRoot, name);
            Directory.CreateDirectory(directory);

            string samplesPath = Path.Combine(directory, "samples.csv");
            WriteSamples(samplesPath, data);

            Dictionary<string, object> manifest = new Dictionary<string, object>();
            manifest["format"] = "RobotDebugStation.Session";
            manifest["version"] = 1;
            manifest["created_at"] = DateTime.Now.ToString("O", CultureInfo.InvariantCulture);
            manifest["app_version"] = "0.3.1";
            manifest["source_name"] = data.SourceName;
            manifest["source_path"] = data.SourcePath;
            manifest["captured_at"] = data.CapturedAt.ToString("O", CultureInfo.InvariantCulture);
            manifest["firmware_sha"] = data.FirmwareSha ?? "";
            manifest["rows"] = data.Count;
            manifest["time_start_s"] = data.StartTime;
            manifest["time_end_s"] = data.EndTime;
            manifest["viewport"] = new Dictionary<string, object>
            {
                { "start_s", viewStart },
                { "end_s", viewEnd }
            };
            manifest["selected_channels"] = selectedChannels.ToArray();
            manifest["health"] = HealthToObject(health);
            manifest["lqr_trend"] = LqrTrendToObject(health == null ? null : health.Lqr);
            manifest["dataset_metadata"] = data.Metadata;
            manifest["extra_metadata"] = extraMetadata ?? new Dictionary<string, object>();
            manifest["channels"] = data.Channels.Keys
                .Select(FieldRegistry.Get)
                .Select(FieldToObject)
                .ToArray();
            manifest["certified"] = health != null && health.Certified;
            manifest["validity_note"] = health != null && health.Certified
                ? "Data passed the current health gate."
                : "Diagnostic export only. This export must not be treated as a certified control result.";

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            File.WriteAllText(Path.Combine(directory, "manifest.json"),
                serializer.Serialize(manifest), new UTF8Encoding(false));

            string[] events =
            {
                "{\"type\":\"session_start\",\"at\":\"" + DateTime.Now.ToString("O", CultureInfo.InvariantCulture) + "\",\"source\":\"" + EscapeJson(data.SourceName) + "\"}",
                "{\"type\":\"health_evaluated\",\"state\":\"" + health.State + "\",\"certified\":" + (health.Certified ? "true" : "false") + "}",
                "{\"type\":\"session_export\",\"samples\":\"samples.csv\",\"manifest\":\"manifest.json\"}"
            };
            File.WriteAllLines(Path.Combine(directory, "events.jsonl"), events, new UTF8Encoding(false));
            return directory;
        }

        private static void WriteSamples(string path, DataSet data)
        {
            List<string> keys = data.Channels.Keys
                .OrderBy(k => FieldRegistry.Get(k).Group)
                .ThenBy(k => k)
                .ToList();
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.Write("t_s");
                foreach (string key in keys)
                    writer.Write("," + key);
                writer.WriteLine();

                for (int row = 0; row < data.Count; row++)
                {
                    writer.Write(data.Time[row].ToString("R", CultureInfo.InvariantCulture));
                    foreach (string key in keys)
                    {
                        double[] values = data.GetChannel(key);
                        double value = row < values.Length ? values[row] : double.NaN;
                        writer.Write(",");
                        writer.Write(double.IsNaN(value) ? "" : value.ToString("R", CultureInfo.InvariantCulture));
                    }
                    writer.WriteLine();
                }
            }
        }

        public static void WriteState(
            DataSet data,
            HealthReport health,
            IEnumerable<string> selected,
            List<MetricSummary> stats,
            double viewStart,
            double viewEnd,
            string lastExport,
            string connection)
        {
            EnsureFolders();
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["format"] = "RobotDebugStation.State";
            root["version"] = 1;
            root["app_version"] = "0.3.1";
            root["updated_at"] = DateTime.Now.ToString("O", CultureInfo.InvariantCulture);
            root["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id;
            root["connection"] = connection ?? "";
            root["has_data"] = data != null && data.Count > 0;
            root["last_export"] = lastExport ?? "";
            root["mcp_executable"] = McpExecutablePath;
            root["mcp_command"] = "\"" + McpExecutablePath + "\" --mcp-stdio";
            if (data != null)
            {
                root["source"] = data.SourceName;
                root["source_path"] = data.SourcePath;
                root["firmware_sha"] = data.FirmwareSha ?? "";
                root["rows"] = data.Count;
                root["time_start_s"] = data.StartTime;
                root["time_end_s"] = data.EndTime;
                root["is_live"] = data.IsLive;
            }
            if (health != null)
                root["health"] = HealthToObject(health);
            root["lqr_trend"] = LqrTrendToObject(health == null ? null : health.Lqr);
            root["selected_channels"] = (selected ?? Enumerable.Empty<string>()).ToArray();
            root["viewport"] = new Dictionary<string, object>
            {
                { "start_s", viewStart },
                { "end_s", viewEnd }
            };
            root["stats"] = (stats ?? new List<MetricSummary>()).Select(StatToObject).ToArray();

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            WriteAtomic(StatePath, serializer.Serialize(root));
        }

        public static Dictionary<string, object> ReadState()
        {
            if (!File.Exists(StatePath))
                return null;
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                return serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(StatePath, Encoding.UTF8));
            }
            catch
            {
                return null;
            }
        }

        public static List<SessionInfo> ListSessions(int limit)
        {
            EnsureFolders();
            List<SessionInfo> result = new List<SessionInfo>();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            foreach (string manifest in Directory.GetFiles(SessionsRoot, "manifest.json", SearchOption.AllDirectories)
                         .OrderByDescending(File.GetLastWriteTimeUtc)
                         .Take(Math.Max(1, limit)))
            {
                try
                {
                    Dictionary<string, object> root =
                        serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifest, Encoding.UTF8));
                    SessionInfo info = new SessionInfo
                    {
                        Path = Path.GetDirectoryName(manifest),
                        Name = Path.GetFileName(Path.GetDirectoryName(manifest)),
                        CreatedAt = File.GetLastWriteTime(manifest),
                        Source = GetString(root, "source_name"),
                        Rows = GetInt(root, "rows"),
                        Certified = GetBool(root, "certified")
                    };
                    object health;
                    if (root.TryGetValue("health", out health))
                    {
                        Dictionary<string, object> healthMap = health as Dictionary<string, object>;
                        if (healthMap != null)
                            info.Health = GetString(healthMap, "state");
                    }
                    result.Add(info);
                }
                catch
                {
                }
            }
            return result;
        }

        public static Dictionary<string, object> ReadManifest(string sessionPath)
        {
            if (string.IsNullOrWhiteSpace(sessionPath))
                throw new ArgumentException("Session path is empty.", "sessionPath");
            string manifest = Directory.Exists(sessionPath)
                ? Path.Combine(sessionPath, "manifest.json")
                : sessionPath;
            if (!File.Exists(manifest))
                throw new FileNotFoundException("manifest.json not found.", manifest);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifest, Encoding.UTF8));
        }

        public static Dictionary<string, object> ChannelSchemaObject()
        {
            return new Dictionary<string, object>
            {
                { "format", "RobotDebugStation.FieldRegistry" },
                { "version", 1 },
                { "fields", FieldRegistry.All.Select(FieldToObject).ToArray() },
                { "notes", new[]
                    {
                        "q1..q4 are normalized to q1_cmd..q4_cmd because they are commands, not feedback.",
                        "vel1/vel2 are motor-side rad/s. Derived vel1_out/vel2_out are output-side rad/s with sign reversed and ratio 5.7.",
                        "v_ms is derived as -((vel1+vel2)/2)/5.7*0.069 and is positive forward.",
                        "trim_int is displayed in degrees; trim_int_raw preserves the int16 0.01-degree wire value when available.",
                        "lqr_active/gate_block/x_sat/scale_zero are bits 0..3 of lqr_state.",
                        "Thermal raw bytes convert to Celsius by raw * 100 / 255."
                    }
                }
            };
        }

        public static Dictionary<string, object> HealthToObject(HealthReport health)
        {
            if (health == null)
                return null;
            return new Dictionary<string, object>
            {
                { "state", health.State.ToString() },
                { "certified", health.Certified },
                { "score", health.Score },
                { "grade", health.Grade },
                { "lqr_score", health.LqrScore },
                { "summary", health.Summary },
                { "sample_rate_hz", health.SampleRateHz },
                { "unique_timestamp_ratio", health.UniqueTimestampRatio },
                { "estimated_drop_rate", health.EstimatedDropRate },
                { "checks", health.Checks.Select(x => new Dictionary<string, object>
                    {
                        { "name", x.Name },
                        { "passed", x.Passed },
                        { "available", x.Available },
                        { "critical", x.Critical },
                        { "is_lqr", x.IsLqr },
                        { "measured", x.Measured },
                        { "criterion", x.Criterion },
                        { "advice", x.Available
                            ? (x.Passed
                                ? (string.IsNullOrWhiteSpace(x.PassedAdvice) ? "已通过，无需处理。" : x.PassedAdvice)
                                : x.Advice)
                            : "字段不可用。" }
                    }).ToArray() }
            };
        }

        public static Dictionary<string, object> LqrTrendToObject(LqrTrend trend)
        {
            if (trend == null)
                return null;
            return new Dictionary<string, object>
            {
                { "available", trend.Available },
                { "status", trend.Status },
                { "summary", trend.Summary },
                { "prediction", trend.Prediction },
                { "diverging", trend.Diverging },
                { "window_seconds", trend.WindowSeconds },
                { "sample_count", trend.SampleCount },
                { "started_sample_count", trend.StartedSampleCount },
                { "active_ratio", trend.ActiveRatio },
                { "gate_block_ratio", trend.GateBlockRatio },
                { "x_sat_ratio", trend.XSatRatio },
                { "scale_zero_ratio", trend.ScaleZeroRatio },
                { "x_current_mm", trend.CurrentXmm },
                { "x_span_mm", trend.XSpanMm },
                { "x_max_abs_mm", trend.XMaxAbsMm },
                { "signed_displacement_mm", trend.SignedDisplacementMm },
                { "path_length_mm", trend.PathLengthMm },
                { "displacement_rate_cm_min", trend.DisplacementRateCmMin },
                { "x_slope_mm_s", trend.XSlopeMmPerSec },
                { "steady_start_s", trend.SteadyStartSeconds },
                { "steady_window_s", trend.SteadyWindowSeconds },
                { "steady_sample_count", trend.SteadySampleCount },
                { "steady_x_max_abs_mm", trend.SteadyMaxAbsXmm },
                { "steady_x_sat_ratio", trend.SteadyXSatRatio },
                { "predicted_limit_s", double.IsNaN(trend.PredictedLimitSeconds) ? (object)null : trend.PredictedLimitSeconds },
                { "pitch_sigma_deg", trend.PitchSigmaDeg },
                { "v_ms_median", trend.VmsMedian },
                { "v_ms_max", trend.VmsMax },
                { "has_trim", trend.HasTrim },
                { "trim_deg", trend.TrimDeg },
                { "trim_slope_deg_s", trend.TrimSlopeDegPerSec },
                { "trim_converged", trend.TrimConverged },
                { "trim_saturated", trend.TrimSaturated },
                { "trim_status", trend.TrimStatus }
            };
        }

        private static Dictionary<string, object> FieldToObject(FieldSpec field)
        {
            return new Dictionary<string, object>
            {
                { "key", field.Key },
                { "raw_name", field.RawName },
                { "display_name", field.DisplayName },
                { "group", field.Group },
                { "unit", field.Unit },
                { "scale", field.Scale },
                { "offset", field.Offset },
                { "role", field.Role.ToString().ToLowerInvariant() },
                { "description", field.Description },
                { "color", field.Color },
                { "is_boolean", field.IsBoolean },
                { "is_derived", field.IsDerived }
            };
        }

        private static Dictionary<string, object> StatToObject(MetricSummary stat)
        {
            return new Dictionary<string, object>
            {
                { "key", stat.Key },
                { "display_name", stat.DisplayName },
                { "unit", stat.Unit },
                { "count", stat.Count },
                { "mean", stat.Mean },
                { "sigma", stat.Sigma },
                { "min", stat.Minimum },
                { "max", stat.Maximum },
                { "peak_to_peak", stat.PeakToPeak }
            };
        }

        private static void WriteSchemaSnapshot()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            WriteAtomic(SchemaPath, serializer.Serialize(ChannelSchemaObject()));
        }

        private static void WriteAtomic(string path, string content)
        {
            lock (FileLock)
            {
                string temp = path + ".tmp";
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(temp, path);
            }
        }

        private static string MakeSafeName(string value)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string safe = new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            safe = Path.GetFileNameWithoutExtension(safe);
            return string.IsNullOrWhiteSpace(safe) ? "capture" : safe;
        }

        private static string EscapeJson(string value)
        {
            return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            object value;
            return map.TryGetValue(key, out value) && value != null
                ? Convert.ToString(value, CultureInfo.InvariantCulture)
                : "";
        }

        private static int GetInt(Dictionary<string, object> map, string key)
        {
            object value;
            int result;
            return map.TryGetValue(key, out value) && value != null &&
                   int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out result)
                ? result
                : 0;
        }

        private static bool GetBool(Dictionary<string, object> map, string key)
        {
            object value;
            bool result;
            return map.TryGetValue(key, out value) && value != null &&
                   bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out result) && result;
        }
    }
}
