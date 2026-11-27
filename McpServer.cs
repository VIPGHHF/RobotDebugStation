using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RobotDebugStation
{
    internal sealed class McpServer
    {
        private const string ProtocolVersion = "2024-11-05";
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public McpServer()
        {
            _json.MaxJsonLength = int.MaxValue;
        }

        public void RunStdio()
        {
            SessionStore.EnsureFolders();
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                try
                {
                    Dictionary<string, object> request =
                        _json.Deserialize<Dictionary<string, object>>(line);
                    object response = Handle(request);
                    if (response != null)
                    {
                        Console.WriteLine(_json.Serialize(response));
                        Console.Out.Flush();
                    }
                }
                catch (Exception ex)
                {
                    Dictionary<string, object> error = ErrorResponse(null, -32603, ex.Message);
                    Console.WriteLine(_json.Serialize(error));
                    Console.Out.Flush();
                    Console.Error.WriteLine(ex.ToString());
                }
            }
        }

        private object Handle(Dictionary<string, object> request)
        {
            object idValue;
            request.TryGetValue("id", out idValue);
            string method = GetString(request, "method");
            if (string.Equals(method, "notifications/initialized", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(method, "notifications/cancelled", StringComparison.OrdinalIgnoreCase))
                return null;

            try
            {
                if (method == "initialize")
                    return Success(idValue, new Dictionary<string, object>
                    {
                        { "protocolVersion", ProtocolVersion },
                        { "capabilities", new Dictionary<string, object>
                            {
                                { "tools", new Dictionary<string, object>() },
                                { "resources", new Dictionary<string, object> { { "subscribe", false }, { "listChanged", false } } }
                            }
                        },
                        { "serverInfo", new Dictionary<string, object>
                            {
                                { "name", "robot-debug-station" },
                                { "version", "0.3.0" },
                                { "instructions", "Read-only local access to Robot Debug Station data, explainable health scores, LQR trends, spectra, and exported sessions. All analysis runs locally." }
                            }
                        }
                    });

                if (method == "ping")
                    return Success(idValue, new Dictionary<string, object> { { "ok", true } });

                if (method == "tools/list")
                    return Success(idValue, new Dictionary<string, object> { { "tools", ToolDefinitions() } });

                if (method == "tools/call")
                    return CallTool(idValue, request);

                if (method == "resources/list")
                    return Success(idValue, new Dictionary<string, object> { { "resources", ResourceDefinitions() } });

                if (method == "resources/read")
                    return ReadResource(idValue, request);

                return ErrorResponse(idValue, -32601, "Method not found: " + method);
            }
            catch (Exception ex)
            {
                return ErrorResponse(idValue, -32603, ex.Message);
            }
        }

        private object CallTool(object idValue, Dictionary<string, object> request)
        {
            Dictionary<string, object> parameters = GetMap(request, "params");
            string name = GetString(parameters, "name");
            Dictionary<string, object> arguments = GetMap(parameters, "arguments");
            object result;
            try
            {
                switch (name)
                {
                    case "get_app_status":
                        result = SessionStore.ReadState() ?? new Dictionary<string, object>
                        {
                            { "ok", false },
                            { "message", "Robot Debug Station GUI has not written state yet." }
                        };
                        break;
                    case "list_channels":
                        result = SessionStore.ChannelSchemaObject();
                        break;
                    case "analyze_csv":
                        result = AnalyzeCsv(arguments);
                        break;
                    case "health_check":
                        result = HealthCheck(arguments);
                        break;
                    case "list_sessions":
                        result = new Dictionary<string, object>
                        {
                            { "sessions_root", SessionStore.SessionsRoot },
                            { "sessions", SessionStore.ListSessions(GetInt(arguments, "limit", 20)).Select(SessionToObject).ToArray() }
                        };
                        break;
                    case "read_session_manifest":
                        result = SessionStore.ReadManifest(GetString(arguments, "path"));
                        break;
                    default:
                        throw new ArgumentException("Unknown tool: " + name);
                }
            }
            catch (Exception ex)
            {
                return Success(idValue, new Dictionary<string, object>
                {
                    { "isError", true },
                    { "content", new[] { new Dictionary<string, object>
                        {
                            { "type", "text" },
                            { "text", ex.Message }
                        }
                    } }
                });
            }

            return Success(idValue, new Dictionary<string, object>
            {
                { "content", new[] { new Dictionary<string, object>
                    {
                        { "type", "text" },
                        { "text", _json.Serialize(result) }
                    }
                } },
                { "structuredContent", result },
                { "isError", false }
            });
        }

        private Dictionary<string, object> AnalyzeCsv(Dictionary<string, object> arguments)
        {
            string path = GetString(arguments, "path");
            CsvLoadResult loaded = CsvData.Load(path);
            DataSet data = loaded.Data;
            double t0 = GetDouble(arguments, "start_s", data.StartTime);
            double t1 = GetDouble(arguments, "end_s", data.EndTime);
            List<string> channels = GetStringList(arguments, "channels");
            if (channels.Count == 0)
                channels = new List<string> { "pitch", "gyroY", "w1t", "vel1_out" };
            channels = channels.Where(x => data.Channels.ContainsKey(x)).ToList();

            HealthReport health = HealthEvaluator.Evaluate(data);
            List<MetricSummary> stats = Analysis.Summarize(data, channels, t0, t1);
            Dictionary<string, object> result = new Dictionary<string, object>
            {
                { "source", data.SourceName },
                { "path", data.SourcePath },
                { "rows_total", data.Count },
                { "time_start_s", data.StartTime },
                { "time_end_s", data.EndTime },
                { "analysis_window", new Dictionary<string, object> { { "start_s", t0 }, { "end_s", t1 } } },
                { "health", SessionStore.HealthToObject(health) },
                { "lqr_trend", SessionStore.LqrTrendToObject(health.Lqr) },
                { "stats", stats.Select(StatToObject).ToArray() },
                { "warnings", loaded.Warnings.ToArray() }
            };

            List<Dictionary<string, object>> spectra = new List<Dictionary<string, object>>();
            foreach (string channel in channels.Take(4))
            {
                SpectrumResult spectrum = Analysis.ComputeSpectrum(data, channel, t0, t1);
                if (spectrum.SampleCount == 0)
                    continue;
                spectra.Add(new Dictionary<string, object>
                {
                    { "key", spectrum.Key },
                    { "sample_rate_hz", spectrum.SampleRateHz },
                    { "sample_count", spectrum.SampleCount },
                    { "peaks", spectrum.Peaks.Select(x => new Dictionary<string, object>
                        {
                            { "frequency_hz", x.FrequencyHz },
                            { "power", x.Power }
                        }).ToArray() },
                    { "bands", spectrum.Bands.Select(x => new Dictionary<string, object>
                        {
                            { "low_hz", x.LowHz },
                            { "high_hz", x.HighHz },
                            { "energy", x.Energy },
                            { "percent", x.Percent }
                        }).ToArray() }
                });
            }
            result["spectra"] = spectra.ToArray();
            result["units"] = channels.Select(key =>
            {
                FieldSpec spec = FieldRegistry.Get(key);
                return new Dictionary<string, object>
                {
                    { "key", key },
                    { "unit", spec.Unit },
                    { "role", spec.Role.ToString().ToLowerInvariant() },
                    { "description", spec.Description }
                };
            }).ToArray();
            return result;
        }

        private Dictionary<string, object> HealthCheck(Dictionary<string, object> arguments)
        {
            string path = GetString(arguments, "path");
            CsvLoadResult loaded = CsvData.Load(path);
            HealthReport health = HealthEvaluator.Evaluate(loaded.Data);
            return new Dictionary<string, object>
            {
                { "source", loaded.Data.SourceName },
                { "rows", loaded.Data.Count },
                { "health", SessionStore.HealthToObject(health) },
                { "lqr_trend", SessionStore.LqrTrendToObject(health.Lqr) },
                { "warnings", loaded.Warnings.ToArray() }
            };
        }

        private object ReadResource(object idValue, Dictionary<string, object> request)
        {
            Dictionary<string, object> parameters = GetMap(request, "params");
            string uri = GetString(parameters, "uri");
            string text;
            string mimeType = "application/json";
            if (uri == "robotdebug://state")
                text = _json.Serialize(SessionStore.ReadState() ?? new Dictionary<string, object> { { "ok", false } });
            else if (uri == "robotdebug://channels")
                text = _json.Serialize(SessionStore.ChannelSchemaObject());
            else if (uri == "robotdebug://sessions")
                text = _json.Serialize(SessionStore.ListSessions(50).Select(SessionToObject).ToArray());
            else
                return ErrorResponse(idValue, -32602, "Unknown resource URI: " + uri);

            return Success(idValue, new Dictionary<string, object>
            {
                { "contents", new[] { new Dictionary<string, object>
                    {
                        { "uri", uri },
                        { "mimeType", mimeType },
                        { "text", text }
                    }
                } }
            });
        }

        private object[] ToolDefinitions()
        {
            return new object[]
            {
                Tool("get_app_status",
                    "Read the current GUI state, selected channels, health report, and latest session export status.",
                    EmptySchema()),
                Tool("list_channels",
                    "List the canonical field registry with units, command/feedback role, scale, and warnings.",
                    EmptySchema()),
                Tool("analyze_csv",
                    "Load a local telemetry CSV, run the health gate, compute statistics and FFT peaks/band energy. Analysis is entirely local.",
                    new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            {
                                { "path", new Dictionary<string, object> { { "type", "string" }, { "description", "Absolute CSV path." } } },
                                { "channels", new Dictionary<string, object> { { "type", "array" }, { "items", new Dictionary<string, object> { { "type", "string" } } } } },
                                { "start_s", new Dictionary<string, object> { { "type", "number" } } },
                                { "end_s", new Dictionary<string, object> { { "type", "number" } } }
                            }
                        },
                        { "required", new[] { "path" } }
                    }),
                Tool("health_check",
                    "Run only the data health gate on a local CSV.",
                    new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            { { "path", new Dictionary<string, object> { { "type", "string" } } } }
                        },
                        { "required", new[] { "path" } }
                    }),
                Tool("list_sessions",
                    "List exported Robot Debug Station session directories.",
                    new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            { { "limit", new Dictionary<string, object> { { "type", "integer" }, { "minimum", 1 }, { "maximum", 100 } } } }
                        }
                    }),
                Tool("read_session_manifest",
                    "Read manifest.json from an exported session.",
                    new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            { { "path", new Dictionary<string, object> { { "type", "string" } } } }
                        },
                        { "required", new[] { "path" } }
                    })
            };
        }

        private object[] ResourceDefinitions()
        {
            return new object[]
            {
                Resource("robotdebug://state", "Robot Debug Station live state snapshot", "Current GUI state written to the local state file."),
                Resource("robotdebug://channels", "Canonical channel registry", "Units, semantics, command/feedback role and conversion notes."),
                Resource("robotdebug://sessions", "Exported sessions", "Recent local sessions and manifest locations.")
            };
        }

        private static Dictionary<string, object> Tool(string name, string description, Dictionary<string, object> schema)
        {
            return new Dictionary<string, object>
            {
                { "name", name },
                { "description", description },
                { "inputSchema", schema }
            };
        }

        private static Dictionary<string, object> Resource(string uri, string name, string description)
        {
            return new Dictionary<string, object>
            {
                { "uri", uri },
                { "name", name },
                { "description", description },
                { "mimeType", "application/json" }
            };
        }

        private static Dictionary<string, object> EmptySchema()
        {
            return new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", new Dictionary<string, object>() }
            };
        }

        private static Dictionary<string, object> SessionToObject(SessionInfo session)
        {
            return new Dictionary<string, object>
            {
                { "name", session.Name },
                { "path", session.Path },
                { "created_at", session.CreatedAt.ToString("O", CultureInfo.InvariantCulture) },
                { "source", session.Source },
                { "rows", session.Rows },
                { "health", session.Health },
                { "certified", session.Certified }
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

        private static Dictionary<string, object> Success(object idValue, object result)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", idValue },
                { "result", result }
            };
        }

        private static Dictionary<string, object> ErrorResponse(object idValue, int code, string message)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", idValue },
                { "error", new Dictionary<string, object> { { "code", code }, { "message", message } } }
            };
        }

        private static Dictionary<string, object> GetMap(Dictionary<string, object> source, string key)
        {
            object value;
            if (source != null && source.TryGetValue(key, out value))
                return value as Dictionary<string, object> ?? new Dictionary<string, object>();
            return new Dictionary<string, object>();
        }

        private static string GetString(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) && value != null
                ? Convert.ToString(value, CultureInfo.InvariantCulture)
                : "";
        }

        private static int GetInt(Dictionary<string, object> source, string key, int fallback)
        {
            object value;
            int result;
            return source != null && source.TryGetValue(key, out value) && value != null &&
                   int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out result)
                ? result
                : fallback;
        }

        private static double GetDouble(Dictionary<string, object> source, string key, double fallback)
        {
            object value;
            double result;
            return source != null && source.TryGetValue(key, out value) && value != null &&
                   double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                       NumberStyles.Float, CultureInfo.InvariantCulture, out result)
                ? result
                : fallback;
        }

        private static List<string> GetStringList(Dictionary<string, object> source, string key)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null)
                return new List<string>();
            object[] values = value as object[];
            if (values != null)
                return values.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            string scalar = value as string;
            if (scalar != null)
                return scalar.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            return new List<string>();
        }
    }
}
