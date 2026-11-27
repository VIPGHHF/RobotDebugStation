using System;
using System.Drawing;

namespace RobotDebugStation
{
    // Central UI palette, typography and spacing.
    // Copy this file into another WinForms project and change DefaultAccent there.
    internal static class UiTheme
    {
        public const string DefaultAccent = "#72D6FF";

        private static Color _accent = ParseColor(DefaultAccent);

        public static Color WindowBackground { get { return Color.FromArgb(8, 12, 18); } }
        public static Color HeaderBackground { get { return Color.FromArgb(12, 17, 25); } }
        public static Color HeaderGradientStart { get { return Color.FromArgb(13, 20, 34); } }
        public static Color HeaderGradientEnd { get { return Color.FromArgb(35, 22, 47); } }
        public static Color Surface { get { return Color.FromArgb(16, 22, 32); } }
        public static Color SurfaceRaised { get { return Color.FromArgb(22, 30, 43); } }
        public static Color SurfaceSoft { get { return Color.FromArgb(14, 19, 29); } }
        public static Color InputBackground { get { return Color.FromArgb(24, 32, 45); } }
        public static Color Border { get { return Color.FromArgb(41, 54, 74); } }
        public static Color BorderStrong { get { return Color.FromArgb(61, 81, 111); } }
        public static Color TextPrimary { get { return Color.FromArgb(231, 238, 249); } }
        public static Color TextSecondary { get { return Color.FromArgb(170, 185, 207); } }
        public static Color TextMuted { get { return Color.FromArgb(119, 134, 157); } }
        public static Color TextDisabled { get { return Color.FromArgb(91, 104, 124); } }
        public static Color Success { get { return Color.FromArgb(99, 220, 162); } }
        public static Color Warning { get { return Color.FromArgb(255, 203, 94); } }
        public static Color Danger { get { return Color.FromArgb(255, 108, 124); } }
        public static Color CandyPink { get { return Color.FromArgb(255, 142, 199); } }
        public static Color SoftLilac { get { return Color.FromArgb(198, 168, 255); } }
        public static Color StickerGlow { get { return Color.FromArgb(255, 232, 125); } }
        public static Color HealthyBackground { get { return Color.FromArgb(20, 58, 44); } }
        public static Color HealthyForeground { get { return Color.FromArgb(118, 226, 171); } }
        public static Color DegradedBackground { get { return Color.FromArgb(66, 54, 24); } }
        public static Color DegradedForeground { get { return Color.FromArgb(255, 209, 105); } }
        public static Color BlockedBackground { get { return Color.FromArgb(68, 28, 38); } }
        public static Color BlockedForeground { get { return Color.FromArgb(255, 128, 143); } }
        public static Color WarmingBackground { get { return Color.FromArgb(26, 44, 69); } }
        public static Color WarmingForeground { get { return Color.FromArgb(143, 183, 255); } }
        public static Color ChartBackground { get { return Color.FromArgb(10, 15, 23); } }
        public static Color ChartSurface { get { return Color.FromArgb(14, 19, 29); } }
        public static Color ChartGrid { get { return Color.FromArgb(29, 40, 58); } }
        public static Color ChartGridSoft { get { return Color.FromArgb(22, 31, 46); } }
        public static Color ChartDivider { get { return Color.FromArgb(38, 51, 72); } }
        public static Color ChartBorder { get { return Color.FromArgb(44, 59, 82); } }
        public static Color ChartAlternate { get { return Color.FromArgb(8, 255, 255, 255); } }
        public static Color ChartCursor { get { return Color.FromArgb(180, 213, 255); } }
        public static Color ChartLabel { get { return Color.FromArgb(132, 146, 170); } }
        public static Color OverlayBackground { get { return Color.FromArgb(232, 22, 29, 42); } }
        public static Color OverlayBorder { get { return Color.FromArgb(84, 111, 148); } }
        public static Color OverlayText { get { return Color.FromArgb(233, 239, 248); } }

        public static Color Accent { get { return _accent; } }
        public static Color AccentSoft
        {
            get { return Color.FromArgb(62, _accent.R, _accent.G, _accent.B); }
        }
        public static Color AccentDark
        {
            get
            {
                return Color.FromArgb(
                    Math.Max(0, _accent.R - 35),
                    Math.Max(0, _accent.G - 35),
                    Math.Max(0, _accent.B - 25));
            }
        }

        public static Font TitleFont { get { return new Font("Microsoft YaHei UI", 15.5f, FontStyle.Bold); } }
        public static Font HeadingFont { get { return new Font("Microsoft YaHei UI", 9.4f, FontStyle.Bold); } }
        public static Font BodyFont { get { return new Font("Microsoft YaHei UI", 9f); } }
        public static Font BodySemiboldFont { get { return new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold); } }
        public static Font SmallFont { get { return new Font("Microsoft YaHei UI", 8.3f); } }
        public static Font SmallSemiboldFont { get { return new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold); } }
        public static Font MonoFont { get { return new Font("Consolas", 8.6f); } }
        public static Font MonoSmallFont { get { return new Font("Consolas", 7.8f); } }
        public static Font MonoStatsFont { get { return new Font("Consolas", 7.6f); } }
        public static Font CursorFont { get { return new Font("Consolas", 8.2f); } }
        public static Font TinyFont { get { return new Font("Consolas", 7.5f); } }
        public static Font ChartTitleFont { get { return new Font("Segoe UI Semibold", 9f); } }
        public static Font SpectrumTitleFont { get { return new Font("Segoe UI Semibold", 10f); } }
        public static Font PeakFont { get { return new Font("Segoe UI", 8.3f); } }
        public static Font ChartAxisFont { get { return new Font("Consolas", 7.7f); } }
        public static Font RoleFont { get { return new Font("Consolas", 7f, FontStyle.Bold); } }
        public static Font SparkleFont { get { return new Font("Segoe UI Symbol", 12f); } }
        public static Font EmptyStateFont { get { return new Font("Segoe UI", 11f); } }
        public static Font EmptyTitleFont { get { return new Font("Segoe UI Semibold", 16f); } }

        public const int SpaceXs = 4;
        public const int SpaceSm = 8;
        public const int SpaceMd = 12;
        public const int SpaceLg = 18;
        public const int RadiusSm = 5;
        public const int HeaderHeight = 126;
        public const int HeaderHealthHeight = 30;

        public static bool SetAccent(string color)
        {
            Color parsed;
            if (!TryParseColor(color, out parsed))
                return false;
            Color old = _accent;
            _accent = parsed;
            return old != parsed;
        }

        public static Color ParseColor(string value)
        {
            Color parsed;
            return TryParseColor(value, out parsed) ? parsed : ParseColor(DefaultAccent);
        }

        public static bool TryParseColor(string value, out Color color)
        {
            color = Color.Empty;
            if (string.IsNullOrWhiteSpace(value))
                return false;
            string text = value.Trim();
            if (!text.StartsWith("#", StringComparison.Ordinal))
                text = "#" + text;
            if (text.Length != 7)
                return false;
            try
            {
                color = ColorTranslator.FromHtml(text);
                return color.A == 255;
            }
            catch
            {
                return false;
            }
        }

        public static Color Mix(Color first, Color second, double firstWeight)
        {
            double weight = Math.Max(0.0, Math.Min(1.0, firstWeight));
            return Color.FromArgb(
                (int)Math.Round(first.R * weight + second.R * (1.0 - weight)),
                (int)Math.Round(first.G * weight + second.G * (1.0 - weight)),
                (int)Math.Round(first.B * weight + second.B * (1.0 - weight)));
        }
    }
}
