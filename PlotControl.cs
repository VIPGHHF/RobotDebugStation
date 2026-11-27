using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace RobotDebugStation
{
    internal enum PlotMode
    {
        TimeSeries,
        Spectrum
    }

    internal sealed class PlotControl : Control
    {
        private DataSet _data;
        private List<string> _channels = new List<string>();
        private double _viewStart;
        private double _viewEnd;
        private PlotMode _mode;
        private Dictionary<string, SpectrumResult> _spectra =
            new Dictionary<string, SpectrumResult>(StringComparer.OrdinalIgnoreCase);
        private bool _dragging;
        private int _dragX;
        private double _dragStart;
        private double _dragEnd;
        private int _cursorX = -1;
        private bool _cursorInside;

        public event EventHandler ViewportChanged;

        public PlotControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint, true);
            BackColor = UiTheme.ChartBackground;
            ForeColor = UiTheme.TextPrimary;
            Font = UiTheme.BodyFont;
            TabStop = true;
        }

        public DataSet Data
        {
            get { return _data; }
            set
            {
                _data = value;
                if (_data != null && _data.Count > 1)
                {
                    _viewStart = _data.StartTime;
                    _viewEnd = _data.EndTime;
                }
                Invalidate();
            }
        }

        public IList<string> Channels
        {
            get { return _channels; }
            set
            {
                _channels = value == null ? new List<string>() : value.ToList();
                Invalidate();
            }
        }

        public double ViewStart
        {
            get { return _viewStart; }
            set
            {
                _viewStart = value;
                Invalidate();
            }
        }

        public double ViewEnd
        {
            get { return _viewEnd; }
            set
            {
                _viewEnd = value;
                Invalidate();
            }
        }

        public PlotMode Mode
        {
            get { return _mode; }
            set
            {
                _mode = value;
                Invalidate();
            }
        }

        public void SetSpectra(IEnumerable<SpectrumResult> spectra)
        {
            _spectra = (spectra ?? Enumerable.Empty<SpectrumResult>())
                .Where(x => x != null)
                .ToDictionary(x => x.Key, x => x, StringComparer.OrdinalIgnoreCase);
            Invalidate();
        }

        public void ResetView()
        {
            if (_data == null || _data.Count == 0)
                return;
            _viewStart = _data.StartTime;
            _viewEnd = _data.EndTime;
            RaiseViewportChanged();
            Invalidate();
        }

        public void SetViewport(double start, double end, bool notify = true)
        {
            if (end <= start)
                return;
            _viewStart = start;
            _viewEnd = end;
            Invalidate();
            if (notify)
                RaiseViewportChanged();
        }

        public Bitmap RenderImage(string title, string subtitle)
        {
            int width = Math.Max(1200, Width);
            int plotHeight = Math.Max(620, Height);
            const int headerHeight = 92;
            Bitmap output = new Bitmap(width, plotHeight + headerHeight);

            using (Graphics graphics = Graphics.FromImage(output))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                using (SolidBrush background = new SolidBrush(UiTheme.ChartBackground))
                    graphics.FillRectangle(background, 0, 0, output.Width, output.Height);
                using (LinearGradientBrush header = new LinearGradientBrush(
                    new Rectangle(0, 0, output.Width, headerHeight),
                    UiTheme.HeaderGradientStart, UiTheme.HeaderGradientEnd, 0f))
                    graphics.FillRectangle(header, 0, 0, output.Width, headerHeight);
                using (SolidBrush accent = new SolidBrush(UiTheme.Accent))
                    graphics.FillRectangle(accent, 0, headerHeight - 3, output.Width, 3);

                using (Font titleFont = new Font("Segoe UI Semibold", 15f, FontStyle.Bold, GraphicsUnit.Point))
                using (SolidBrush titleBrush = new SolidBrush(UiTheme.TextPrimary))
                    graphics.DrawString(title ?? "Robot Debug Station", titleFont, titleBrush, 20, 12);
                using (Font subtitleFont = new Font("Consolas", 9.2f, FontStyle.Regular, GraphicsUnit.Point))
                using (SolidBrush subtitleBrush = new SolidBrush(UiTheme.TextSecondary))
                {
                    RectangleF area = new RectangleF(21, 44, output.Width - 42, headerHeight - 48);
                    graphics.DrawString(subtitle ?? "", subtitleFont, subtitleBrush, area);
                }

                PlotControl renderer = new PlotControl
                {
                    Width = output.Width,
                    Height = plotHeight,
                    Data = _data,
                    Mode = _mode
                };
                renderer.Channels = _channels;
                renderer.SetSpectra(_spectra.Values);
                if (_data != null && _viewEnd > _viewStart)
                    renderer.SetViewport(_viewStart, _viewEnd, false);
                using (Bitmap plot = new Bitmap(renderer.Width, renderer.Height))
                {
                    renderer.DrawToBitmap(plot, new Rectangle(0, 0, plot.Width, plot.Height));
                    graphics.DrawImageUnscaled(plot, 0, headerHeight);
                }
                renderer.Dispose();
            }
            return output;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (SolidBrush background = new SolidBrush(UiTheme.ChartBackground))
                g.FillRectangle(background, ClientRectangle);

            if (_mode == PlotMode.Spectrum)
                DrawSpectrum(g);
            else
                DrawTimeSeries(g);
        }

        private void DrawTimeSeries(Graphics g)
        {
            Rectangle plot = new Rectangle(74, 20, Math.Max(10, Width - 94), Math.Max(10, Height - 56));
            DrawFrame(g, plot);
            if (_data == null || _data.Count == 0 || _channels.Count == 0)
            {
                DrawEmpty(g, "打开 CSV 或连接 UDP 后选择通道");
                return;
            }

            List<string> available = _channels.Where(x => _data.Channels.ContainsKey(x)).ToList();
            if (available.Count == 0)
            {
                DrawEmpty(g, "当前数据没有所选通道");
                return;
            }

            double start = Math.Max(_viewStart, _data.StartTime);
            double end = Math.Min(_viewEnd, _data.EndTime);
            if (end <= start)
            {
                start = _data.StartTime;
                end = _data.EndTime;
            }

            DrawTimeGrid(g, plot, start, end);
            int laneHeight = plot.Height / available.Count;
            for (int lane = 0; lane < available.Count; lane++)
            {
                int top = plot.Top + lane * laneHeight;
                int height = lane == available.Count - 1 ? plot.Bottom - top : laneHeight;
                Rectangle laneRect = new Rectangle(plot.Left, top, plot.Width, Math.Max(2, height));
                if (lane % 2 == 1)
                {
                    using (SolidBrush alternate = new SolidBrush(UiTheme.ChartAlternate))
                        g.FillRectangle(alternate, laneRect);
                }
                DrawLane(g, laneRect, available[lane], start, end);
                if (lane > 0)
                {
                    using (Pen divider = new Pen(UiTheme.ChartDivider))
                        g.DrawLine(divider, plot.Left, top, plot.Right, top);
                }
            }

            DrawCursor(g, plot, start, end, available);
            DrawHint(g, plot);
        }

        private void DrawLane(Graphics g, Rectangle lane, string key, double start, double end)
        {
            FieldSpec spec = FieldRegistry.Get(key);
            double[] values = _data.GetChannel(key);
            double[] time = _data.Time;
            int first = LowerBound(time, start);
            int last = UpperBound(time, end);
            if (first >= last || first >= values.Length)
                return;

            double min = double.MaxValue;
            double max = double.MinValue;
            int finite = 0;
            for (int i = first; i < last && i < values.Length; i++)
            {
                double value = values[i];
                if (double.IsNaN(value) || double.IsInfinity(value))
                    continue;
                min = Math.Min(min, value);
                max = Math.Max(max, value);
                finite++;
            }
            if (finite == 0)
                return;

            if (Math.Abs(max - min) < 1e-12)
            {
                double padding = Math.Max(1e-6, Math.Abs(max) * 0.02);
                min -= padding;
                max += padding;
            }
            else
            {
                double padding = (max - min) * 0.08;
                min -= padding;
                max += padding;
            }

            Rectangle chart = new Rectangle(lane.Left + 3, lane.Top + 22, lane.Width - 8, Math.Max(8, lane.Height - 30));
            DrawValueGrid(g, chart, min, max);

            int maxPoints = Math.Max(200, chart.Width * 2);
            int step = Math.Max(1, (last - first) / maxPoints);
            List<PointF> points = new List<PointF>();
            for (int i = first; i < last && i < values.Length; i += step)
            {
                double value = values[i];
                if (double.IsNaN(value) || double.IsInfinity(value))
                    continue;
                float x = chart.Left + (float)((time[i] - start) / (end - start) * chart.Width);
                float y = chart.Bottom - (float)((value - min) / (max - min) * chart.Height);
                points.Add(new PointF(x, y));
            }
            if (points.Count > 1)
            {
                using (Pen pen = new Pen(UiTheme.ParseColor(spec.Color), 1.7f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, points.ToArray());
                }
            }

            using (Font titleFont = UiTheme.ChartTitleFont)
            using (SolidBrush titleBrush = new SolidBrush(UiTheme.ParseColor(spec.Color)))
            {
                string role = lane.Width >= 560
                    ? spec.Role == SignalRole.Command ? "  CMD" :
                      spec.Role == SignalRole.Feedback ? "  FB" :
                      spec.Role == SignalRole.Derived ? "  DERIVED" : ""
                    : "";
                g.DrawString(spec.DisplayName + role + (string.IsNullOrEmpty(spec.Unit) ? "" : "  [" + spec.Unit + "]"),
                    titleFont, titleBrush, lane.Left + 8, lane.Top + 3);
            }
            using (Font axisFont = UiTheme.ChartAxisFont)
            using (SolidBrush axisBrush = new SolidBrush(UiTheme.ChartLabel))
            {
                g.DrawString(FormatAxis(max), axisFont, axisBrush, 7, chart.Top - 6);
                g.DrawString(FormatAxis(min), axisFont, axisBrush, 7, chart.Bottom - 11);
            }
        }

        private void DrawSpectrum(Graphics g)
        {
            Rectangle plot = new Rectangle(74, 36, Math.Max(10, Width - 94), Math.Max(10, Height - 78));
            DrawFrame(g, plot);
            if (_data == null || _spectra.Count == 0)
            {
                DrawEmpty(g, "选择通道后计算 FFT");
                return;
            }

            SpectrumResult selected = null;
            foreach (string key in _channels)
            {
                if (_spectra.TryGetValue(key, out selected))
                    break;
            }
            if (selected == null)
                selected = _spectra.Values.First();
            if (selected.Frequencies.Length < 2)
            {
                DrawEmpty(g, "窗口太短，至少需要 32 个有效样本");
                return;
            }

            FieldSpec spec = FieldRegistry.Get(selected.Key);
            double fmax = Math.Min(30.0, selected.SampleRateHz / 2.0);
            int maxIndex = Math.Max(2, (int)(fmax / selected.Frequencies[1]));
            maxIndex = Math.Min(maxIndex, selected.Power.Length - 1);
            double pmax = 0.0;
            for (int i = 1; i <= maxIndex; i++)
                pmax = Math.Max(pmax, selected.Power[i]);
            if (pmax <= 0)
                pmax = 1.0;

            using (Font titleFont = UiTheme.SpectrumTitleFont)
            using (SolidBrush titleBrush = new SolidBrush(UiTheme.ParseColor(spec.Color)))
                g.DrawString("FFT · " + spec.DisplayName + " · " +
                             selected.SampleRateHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz",
                    titleFont, titleBrush, plot.Left, 8);

            using (Pen grid = new Pen(UiTheme.ChartGrid))
            {
                for (int i = 0; i <= 6; i++)
                {
                    int x = plot.Left + plot.Width * i / 6;
                    g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
                    double frequency = fmax * i / 6.0;
                    DrawSmallText(g, frequency.ToString(fmax < 10 ? "0.0" : "0") + " Hz", x - 12, plot.Bottom + 7);
                }
                for (int i = 0; i <= 4; i++)
                {
                    int y = plot.Top + plot.Height * i / 4;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    DrawSmallText(g, FormatAxis(pmax * (4 - i) / 4.0), 7, y - 6);
                }
            }

            List<PointF> points = new List<PointF>();
            int stride = Math.Max(1, maxIndex / Math.Max(100, plot.Width * 2));
            for (int i = 0; i <= maxIndex; i += stride)
            {
                float x = plot.Left + (float)(selected.Frequencies[i] / fmax * plot.Width);
                float y = plot.Bottom - (float)(selected.Power[i] / pmax * plot.Height);
                points.Add(new PointF(x, y));
            }
            if (points.Count > 1)
            {
                using (Pen pen = new Pen(UiTheme.ParseColor(spec.Color), 1.4f))
                    g.DrawLines(pen, points.ToArray());
            }

            using (Font peakFont = UiTheme.PeakFont)
            using (SolidBrush peakBrush = new SolidBrush(UiTheme.TextPrimary))
            using (Pen marker = new Pen(UiTheme.Accent, 1f))
            {
                marker.DashStyle = DashStyle.Dot;
                int shown = 0;
                foreach (PeakResult peak in selected.Peaks.Take(3))
                {
                    if (peak.FrequencyHz > fmax || peak.FrequencyHz < 0.05)
                        continue;
                    float x = plot.Left + (float)(peak.FrequencyHz / fmax * plot.Width);
                    g.DrawLine(marker, x, plot.Top, x, plot.Bottom);
                    string label = peak.FrequencyHz.ToString("F2", CultureInfo.InvariantCulture) + " Hz";
                    float labelX = Math.Min(x + 4, plot.Right - 58);
                    g.DrawString(label, peakFont, peakBrush, labelX, plot.Top + 6 + shown * 15);
                    shown++;
                }
            }
        }

        private void DrawTimeGrid(Graphics g, Rectangle plot, double start, double end)
        {
            using (Pen grid = new Pen(UiTheme.ChartGrid))
            {
                int ticks = plot.Width >= 720 ? 8 : plot.Width >= 520 ? 6 : 3;
                for (int i = 0; i <= ticks; i++)
                {
                    int x = plot.Left + plot.Width * i / ticks;
                    g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
                    double value = start + (end - start) * i / ticks;
                    string label = value.ToString("F2", CultureInfo.InvariantCulture) + " s";
                    float labelX = Math.Max(plot.Left, Math.Min(plot.Right - 48, x - 18));
                    DrawSmallText(g, label, labelX, plot.Bottom + 7);
                }
            }
        }

        private void DrawValueGrid(Graphics g, Rectangle chart, double min, double max)
        {
            using (Pen grid = new Pen(UiTheme.ChartGridSoft))
            {
                for (int i = 1; i < 4; i++)
                {
                    int y = chart.Top + chart.Height * i / 4;
                    g.DrawLine(grid, chart.Left, y, chart.Right, y);
                }
            }
        }

        private void DrawCursor(Graphics g, Rectangle plot, double start, double end, List<string> channels)
        {
            if (!_cursorInside || _cursorX < plot.Left || _cursorX > plot.Right)
                return;
            using (Pen cursorPen = new Pen(UiTheme.ChartCursor, 1f))
            {
                cursorPen.DashStyle = DashStyle.Dash;
                g.DrawLine(cursorPen, _cursorX, plot.Top, _cursorX, plot.Bottom);
            }

            double timePoint = start + (_cursorX - plot.Left) / (double)plot.Width * (end - start);
            int index = NearestIndex(_data.Time, timePoint);
            List<string> lines = new List<string>();
            lines.Add("t = " + _data.Time[index].ToString("F3", CultureInfo.InvariantCulture) + " s");
            foreach (string key in channels.Take(8))
            {
                double[] values = _data.GetChannel(key);
                if (values == null || index >= values.Length)
                    continue;
                FieldSpec spec = FieldRegistry.Get(key);
                lines.Add(spec.DisplayName + " = " + values[index].ToString("F4", CultureInfo.InvariantCulture) +
                          (string.IsNullOrEmpty(spec.Unit) ? "" : " " + spec.Unit));
            }

            using (Font boxFont = UiTheme.CursorFont)
            {
                SizeF measured = TextRenderer.MeasureText(string.Join("\n", lines), boxFont);
                int boxWidth = Math.Min(310, Math.Max(180, (int)measured.Width + 20));
                int boxHeight = Math.Min(plot.Height - 10, lines.Count * 16 + 12);
                int boxX = _cursorX + 12;
                if (boxX + boxWidth > plot.Right)
                    boxX = _cursorX - boxWidth - 12;
                int boxY = plot.Top + 10;
                Rectangle box = new Rectangle(boxX, boxY, boxWidth, boxHeight);
                using (SolidBrush fill = new SolidBrush(UiTheme.OverlayBackground))
                using (Pen border = new Pen(UiTheme.OverlayBorder))
                {
                    g.FillRectangle(fill, box);
                    g.DrawRectangle(border, box);
                }
                using (SolidBrush text = new SolidBrush(UiTheme.OverlayText))
                    g.DrawString(string.Join("\n", lines), boxFont, text, box.Left + 8, box.Top + 6);
            }
        }

        private void DrawFrame(Graphics g, Rectangle plot)
        {
            using (SolidBrush fill = new SolidBrush(UiTheme.ChartSurface))
                g.FillRectangle(fill, plot);
            using (Pen border = new Pen(UiTheme.ChartBorder))
                g.DrawRectangle(border, plot);
        }

        private void DrawEmpty(Graphics g, string text)
        {
            using (Font emptyFont = UiTheme.EmptyStateFont)
            using (SolidBrush brush = new SolidBrush(UiTheme.TextMuted))
            {
                SizeF size = g.MeasureString(text, emptyFont);
                g.DrawString(text, emptyFont, brush,
                    (Width - size.Width) / 2f, (Height - size.Height) / 2f);
            }
        }

        private void DrawHint(Graphics g, Rectangle plot)
        {
            DrawSmallText(g, "滚轮缩放 · 左键拖动 · 双击复位", plot.Right - 190, 5);
        }

        private void DrawSmallText(Graphics g, string text, float x, float y)
        {
            using (Font font = UiTheme.TinyFont)
            using (SolidBrush brush = new SolidBrush(UiTheme.TextMuted))
                g.DrawString(text, font, brush, x, y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _cursorX = e.X;
            _cursorInside = e.X >= 74;
            if (_dragging && _mode == PlotMode.TimeSeries)
            {
                Rectangle plot = new Rectangle(74, 20, Math.Max(10, Width - 94), Math.Max(10, Height - 56));
                double span = _dragEnd - _dragStart;
                double shift = -(e.X - _dragX) / (double)Math.Max(1, plot.Width) * span;
                if (_data != null)
                {
                    double newStart = _dragStart + shift;
                    double newEnd = _dragEnd + shift;
                    if (newStart < _data.StartTime)
                    {
                        newEnd += _data.StartTime - newStart;
                        newStart = _data.StartTime;
                    }
                    if (newEnd > _data.EndTime)
                    {
                        newStart -= newEnd - _data.EndTime;
                        newEnd = _data.EndTime;
                    }
                    if (newStart >= _data.StartTime && newEnd <= _data.EndTime && newEnd > newStart)
                    {
                        _viewStart = newStart;
                        _viewEnd = newEnd;
                    }
                }
            }
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _cursorInside = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && _mode == PlotMode.TimeSeries)
            {
                _dragging = true;
                _dragX = e.X;
                _dragStart = _viewStart;
                _dragEnd = _viewEnd;
                Cursor = Cursors.Hand;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Cursor = Cursors.Default;
                RaiseViewportChanged();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (_mode == PlotMode.TimeSeries)
                ResetView();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_mode != PlotMode.TimeSeries || _data == null || _data.Count == 0)
                return;

            Rectangle plot = new Rectangle(74, 20, Math.Max(10, Width - 94), Math.Max(10, Height - 56));
            if (e.X < plot.Left || e.X > plot.Right)
                return;
            double cursorTime = _viewStart + (e.X - plot.Left) / (double)plot.Width * (_viewEnd - _viewStart);
            double factor = e.Delta > 0 ? 0.80 : 1.25;
            double newSpan = Math.Max(0.25, (_viewEnd - _viewStart) * factor);
            newSpan = Math.Min(newSpan, Math.Max(0.25, _data.EndTime - _data.StartTime));
            double leftRatio = (_viewEnd - _viewStart) <= 0 ? 0.5 : (cursorTime - _viewStart) / (_viewEnd - _viewStart);
            double newStart = cursorTime - newSpan * leftRatio;
            double newEnd = newStart + newSpan;
            if (newStart < _data.StartTime)
            {
                newEnd += _data.StartTime - newStart;
                newStart = _data.StartTime;
            }
            if (newEnd > _data.EndTime)
            {
                newStart -= newEnd - _data.EndTime;
                newEnd = _data.EndTime;
            }
            newStart = Math.Max(_data.StartTime, newStart);
            SetViewport(newStart, newEnd);
        }

        private void RaiseViewportChanged()
        {
            EventHandler handler = ViewportChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private static int LowerBound(double[] values, double target)
        {
            int lo = 0;
            int hi = values.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (values[mid] < target)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return lo;
        }

        private static int UpperBound(double[] values, double target)
        {
            int lo = 0;
            int hi = values.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (values[mid] <= target)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return lo;
        }

        private static int NearestIndex(double[] values, double target)
        {
            int index = LowerBound(values, target);
            if (index <= 0)
                return 0;
            if (index >= values.Length)
                return values.Length - 1;
            return target - values[index - 1] <= values[index] - target ? index - 1 : index;
        }

        private static string FormatAxis(double value)
        {
            double absolute = Math.Abs(value);
            if (absolute >= 10000 || (absolute > 0 && absolute < 0.001))
                return value.ToString("0.0E+0", CultureInfo.InvariantCulture);
            if (absolute >= 100)
                return value.ToString("F0", CultureInfo.InvariantCulture);
            if (absolute >= 10)
                return value.ToString("F1", CultureInfo.InvariantCulture);
            return value.ToString("F3", CultureInfo.InvariantCulture);
        }

    }
}
