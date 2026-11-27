using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RobotDebugStation
{
    // Lightweight user preferences persisted as JSON in the app data directory.
    // Invalid or incomplete values always fall back to safe defaults.
    internal sealed class UiSettings
    {
        public string AccentColor { get; set; }
        public string[] DefaultChannels { get; set; }
        public string Host { get; set; }
        public string PlaybackSpeed { get; set; }
        public bool AutoLoadSample { get; set; }

        public UiSettings()
        {
            AccentColor = UiTheme.DefaultAccent;
            DefaultChannels = new[] { "pitch", "gyroY", "w1t", "vel1_out" };
            Host = "192.168.4.1";
            PlaybackSpeed = "1x";
            AutoLoadSample = true;
        }

        public static UiSettings Load(string path)
        {
            UiSettings settings = new UiSettings();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return settings;
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> root =
                    serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
                if (root == null)
                    return settings;

                string accent = GetString(root, "accentColor");
                System.Drawing.Color ignored;
                if (UiTheme.TryParseColor(accent, out ignored))
                    settings.AccentColor = accent.StartsWith("#", StringComparison.Ordinal) ? accent : "#" + accent;

                object channels;
                if (root.TryGetValue("defaultChannels", out channels))
                {
                    object[] array = channels as object[];
                    if (array != null)
                    {
                        string[] parsed = array
                            .Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture))
                            .Where(x => !string.IsNullOrWhiteSpace(x))
                            .ToArray();
                        if (parsed.Length > 0)
                            settings.DefaultChannels = parsed;
                    }
                }

                string host = GetString(root, "host");
                if (!string.IsNullOrWhiteSpace(host))
                    settings.Host = host.Trim();

                string speed = GetString(root, "playbackSpeed");
                if (speed == "1x" || speed == "5x" || speed == "20x")
                    settings.PlaybackSpeed = speed;

                object auto;
                if (root.TryGetValue("autoLoadSample", out auto) && auto != null)
                {
                    bool parsed;
                    if (bool.TryParse(Convert.ToString(auto), out parsed))
                        settings.AutoLoadSample = parsed;
                }
            }
            catch
            {
                return new UiSettings();
            }
            return settings;
        }

        public void Save(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            Dictionary<string, object> root = new Dictionary<string, object>
            {
                { "accentColor", AccentColor },
                { "defaultChannels", DefaultChannels ?? new string[0] },
                { "host", Host },
                { "playbackSpeed", PlaybackSpeed },
                { "autoLoadSample", AutoLoadSample }
            };
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            string temp = path + ".tmp";
            File.WriteAllText(temp, serializer.Serialize(root), new UTF8Encoding(false));
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temp, path);
        }

        private static string GetString(Dictionary<string, object> root, string key)
        {
            object value;
            return root.TryGetValue(key, out value) && value != null
                ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
                : "";
        }
    }
}
