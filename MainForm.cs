using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RobotDebugStation
{
    internal sealed partial class MainForm : Form
    {
        private readonly TelemetryReceiver _receiver = new TelemetryReceiver();
        private readonly Timer _liveTimer = new Timer();
        private readonly Timer _playbackTimer = new Timer();
        private readonly Timer _analysisTimer = new Timer();
        private readonly HashSet<string> _selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string _settingsPath = Path.Combine(SessionStore.AppDataRoot, "ui-settings.json");
        private UiSettings _settings;
        private DataSet _data;
        private HealthReport _health;
        private LqrTrend _lqrTrend;
        private List<MetricSummary> _stats = new List<MetricSummary>();
        private string _lastExport = "";
        private string _connection = "offline";
        private bool _suppressChannelEvents;
        private bool _playing;
        private double _playCursor;
        private DateTime _playStarted;
        private double _playBase;
        private DateTime _lastStateWrite = DateTime.MinValue;
        private DateTime _lastLiveHealth = DateTime.MinValue;

        private CheckedListBox _channels;
        private TextBox _channelFilter;
        private Label _channelInfo;
        private PlotControl _wavePlot;
        private PlotControl _spectrumPlot;
        private Label _healthBanner;
        private Label _healthSummary;
        private Label _lqrSummary;
        private ListView _healthList;
        private ListView _statsList;
        private TextBox _spectrumText;
        private Button _connectButton;
        private Button _exportButton;
        private Button _exportPngButton;
        private Button _playButton;
        private Button _settingsButton;
        private ComboBox _speedBox;
        private ContextMenuStrip _settingsMenu;
        private DarkTabControl _rightTabs;
        private DarkTabControl _centerTabs;
        private TabPage _healthPage;
        private TabPage _statsPage;
        private Panel _emptyState;
        private ToolStripStatusLabel _statusSource;
        private ToolStripStatusLabel _statusPoints;
        private ToolStripStatusLabel _statusRate;
        private ToolStripStatusLabel _statusLqr;
        private ToolStripStatusLabel _statusMcp;
        private Label _waveTimeLabel;

        public MainForm()
        {
            SessionStore.EnsureFolders();
            _settings = UiSettings.Load(_settingsPath);
            UiTheme.SetAccent(_settings.AccentColor);
            Text = "Robot Debug Station · 机器人控制实验工作台";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1440, 900);
            WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(1120, 700);
            BackColor = UiTheme.WindowBackground;
            ForeColor = UiTheme.TextPrimary;
            Font = UiTheme.BodyFont;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;
            KeyPreview = true;

            BuildInterface();
            WireEvents();
            ApplyAccent();
            KeyDown += MainForm_KeyDown;
            Shown += delegate
            {
                if (_settings.AutoLoadSample)
                    LoadEmbeddedSample();
                else
                    ShowEmptyState();
            };
            FormClosing += delegate
            {
                _receiver.Stop();
                SaveSettings();
                PersistState();
                if (_settingsMenu != null && !_settingsMenu.IsDisposed)
                    _settingsMenu.Dispose();
            };
        }

        private void LoadEmbeddedSample()
        {
            try
            {
                CsvLoadResult loaded = CsvData.LoadEmbedded(
                    "RobotDebugStation.Samples.baseline_now.csv",
                    "内置样本 baseline_now.csv");
                ApplyLoadedData(loaded, false);
            }
            catch (Exception ex)
            {
                ShowError("内置示例加载失败", ex);
            }
        }

        private void OpenCsv_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "Telemetry CSV (*.csv)|*.csv|All files (*.*)|*.*";
                dialog.Title = "打开机器人遥测 CSV";
                string initialDirectory = null;
                if (_data != null && !string.IsNullOrWhiteSpace(_data.SourcePath) &&
                    File.Exists(_data.SourcePath))
                    initialDirectory = Path.GetDirectoryName(_data.SourcePath);
                if (string.IsNullOrWhiteSpace(initialDirectory))
                    initialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (Directory.Exists(initialDirectory))
                    dialog.InitialDirectory = initialDirectory;
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                StopLive();
                PausePlayback();
                Cursor = Cursors.WaitCursor;
                try
                {
                    CsvLoadResult loaded = CsvData.Load(dialog.FileName);
                    ApplyLoadedData(loaded, false);
                }
                catch (Exception ex)
                {
                    ShowError("CSV 加载失败", ex);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        private void ApplyLoadedData(CsvLoadResult loaded, bool live)
        {
            _data = loaded.Data;
            _data.IsLive = live;
            _health = HealthEvaluator.Evaluate(_data);
            _lqrTrend = _health.Lqr;
            _playCursor = _data.StartTime;
            _playing = false;
            _playbackTimer.Stop();
            _playButton.Text = "播放";
            _connection = live ? "UDP live" : "CSV replay";

            _wavePlot.Data = _data;
            _spectrumPlot.Data = _data;
            _wavePlot.SetViewport(_data.StartTime, _data.EndTime, false);
            HideEmptyState();
            RebuildChannelList();
            ApplyDefaultChannels();
            UpdateHealthPanel();
            UpdateViewLabel();
            UpdateStatus();
            UpdateAnalysis();
            PersistState();

            if (loaded.Warnings.Count > 0)
                _statusSource.ToolTipText = string.Join("\r\n", loaded.Warnings);
        }

        private void RebuildChannelList()
        {
            if (_channels == null)
                return;
            _suppressChannelEvents = true;
            try
            {
                int selectedIndex = _channels.SelectedIndex;
                _channels.Items.Clear();
                if (_data == null)
                    return;
                string filter = (_channelFilter == null ? "" : _channelFilter.Text).Trim();
                if (filter == "筛选通道、单位或分组…")
                    filter = "";
                foreach (FieldSpec spec in FieldRegistry.AvailableFor(_data))
                {
                    string haystack = spec.Group + " " + spec.DisplayName + " " + spec.Key + " " + spec.Unit + " " + spec.Role;
                    if (filter.Length > 0 && haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    int index = _channels.Items.Add(spec);
                    _channels.SetItemChecked(index, _selected.Contains(spec.Key));
                }
                if (selectedIndex >= 0 && selectedIndex < _channels.Items.Count)
                    _channels.SelectedIndex = selectedIndex;
            }
            finally
            {
                _suppressChannelEvents = false;
            }
        }

        private void ApplyDefaultChannels()
        {
            if (_data == null)
                return;
            _selected.Clear();
            string[] defaults = _settings.DefaultChannels != null && _settings.DefaultChannels.Length > 0
                ? _settings.DefaultChannels
                : new[] { "pitch", "gyroY", "w1t", "vel1_out" };
            foreach (string key in defaults
                .Where(x => _data.Channels.ContainsKey(x))
                .Take(8))
                _selected.Add(key);
            if (_selected.Count == 0)
                _selected.UnionWith(_data.Channels.Keys.Take(4));
            _suppressChannelEvents = true;
            try
            {
                for (int i = 0; i < _channels.Items.Count; i++)
                {
                    FieldSpec spec = _channels.Items[i] as FieldSpec;
                    if (spec != null)
                        _channels.SetItemChecked(i, _selected.Contains(spec.Key));
                }
            }
            finally
            {
                _suppressChannelEvents = false;
            }
            ApplyChannelSelection();
        }

        private void ClearChannels()
        {
            _selected.Clear();
            _suppressChannelEvents = true;
            try
            {
                for (int i = 0; i < _channels.Items.Count; i++)
                    _channels.SetItemChecked(i, false);
            }
            finally
            {
                _suppressChannelEvents = false;
            }
            ApplyChannelSelection();
        }

        private void ApplyChannelSelection()
        {
            List<string> ordered = _selected
                .Where(x => _data != null && _data.Channels.ContainsKey(x))
                .OrderBy(x => GroupOrder(FieldRegistry.Get(x).Group))
                .ThenBy(x => FieldRegistry.Get(x).DisplayName)
                .ToList();
            _wavePlot.Channels = ordered;
            _spectrumPlot.Channels = ordered;
            QueueAnalysis();
        }

        private void ShowChannelInfo()
        {
            FieldSpec spec = _channels.SelectedItem as FieldSpec;
            if (spec == null)
                return;
            _channelInfo.Text = spec.Description + "\r\n角色：" + spec.Role +
                                (string.IsNullOrEmpty(spec.Unit) ? "" : "  ·  单位：" + spec.Unit);
        }

        private void Channels_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _channels.Items.Count)
                return;
            FieldSpec spec = _channels.Items[e.Index] as FieldSpec;
            if (spec == null)
                return;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool focused = (e.State & DrawItemState.Focus) == DrawItemState.Focus;
            Color back = selected ? UiTheme.AccentSoft : UiTheme.SurfaceSoft;
            using (SolidBrush fill = new SolidBrush(back))
                e.Graphics.FillRectangle(fill, e.Bounds);
            if (focused)
                using (Pen focus = new Pen(UiTheme.BorderStrong))
                    e.Graphics.DrawRectangle(focus, e.Bounds.Left, e.Bounds.Top, e.Bounds.Width - 1, e.Bounds.Height - 1);

            Rectangle check = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top + 7, 13, 13);
            using (Pen border = new Pen(UiTheme.TextMuted))
                e.Graphics.DrawRectangle(border, check);
            if (_channels.GetItemChecked(e.Index))
            {
                using (Pen tick = new Pen(UiTheme.ParseColor(spec.Color), 2f))
                {
                    e.Graphics.DrawLine(tick, check.Left + 2, check.Top + 7, check.Left + 6, check.Bottom - 2);
                    e.Graphics.DrawLine(tick, check.Left + 6, check.Bottom - 2, check.Right - 1, check.Top + 2);
                }
            }

            using (SolidBrush role = new SolidBrush(UiTheme.ParseColor(spec.Color)))
                e.Graphics.FillRectangle(role, e.Bounds.Left + 27, e.Bounds.Top + 7, 3, 13);
            string roleLabel = spec.Role == SignalRole.Command ? "CMD" :
                               spec.Role == SignalRole.Feedback ? "FB" :
                               spec.Role == SignalRole.Derived ? "D" : "";
            string textValue = spec.DisplayName + (string.IsNullOrEmpty(spec.Unit) ? "" : "  " + spec.Unit);
            TextRenderer.DrawText(e.Graphics, textValue, e.Font,
                new Rectangle(e.Bounds.Left + 36, e.Bounds.Top + 4, e.Bounds.Width - 70, e.Bounds.Height - 4),
                UiTheme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (roleLabel.Length > 0)
                TextRenderer.DrawText(e.Graphics, roleLabel, UiTheme.RoleFont,
                    new Rectangle(e.Bounds.Right - 34, e.Bounds.Top + 6, 30, e.Bounds.Height - 6),
                    UiTheme.ParseColor(spec.Color), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        private void Connect_Click(object sender, EventArgs e)
        {
            if (_receiver.IsRunning)
            {
                StopLive();
                return;
            }
            using (ConnectDialog dialog = new ConnectDialog(_settings.Host))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                _settings.Host = dialog.Host;
                SaveSettings();
            }
            try
            {
                PausePlayback();
                _receiver.Start(_settings.Host, TelemetryReceiver.DefaultPort);
                _connection = "UDP listening on " + TelemetryReceiver.DefaultPort;
                _connectButton.Text = "断开 UDP";
                _liveTimer.Start();
                UpdateStatus();
                PersistState();
            }
            catch (Exception ex)
            {
                ShowError("UDP 监听启动失败", ex);
            }
        }

        private void StopLive()
        {
            _liveTimer.Stop();
            _receiver.Stop();
            _connectButton.Text = "连接 UDP";
            if (_data != null && _data.IsLive)
                _connection = "UDP stopped";
            UpdateStatus();
        }

        private void LiveTimer_Tick(object sender, EventArgs e)
        {
            if (!_receiver.IsRunning)
                return;
            DataSet snapshot = _receiver.Snapshot(120.0);
            _statusPoints.Text = "ROWS: " + snapshot.Count.ToString("N0", CultureInfo.InvariantCulture);
            _statusRate.Text = "RATE: " + _receiver.CurrentRateHz(2.0).ToString("F1", CultureInfo.InvariantCulture) + " Hz";
            if (snapshot.Count < 2)
            {
                string detail = string.IsNullOrWhiteSpace(_receiver.LastError)
                    ? "UDP 已监听，等待机器人遥测"
                    : _receiver.LastError;
                _healthBanner.Text = "  WARMING · " + detail;
                return;
            }

            bool firstLive = _data == null || !_data.IsLive;
            _data = snapshot;
            _data.IsLive = true;
            _connection = "UDP live";
            _wavePlot.Data = _data;
            _spectrumPlot.Data = _data;
            if (firstLive)
            {
                RebuildChannelList();
                ApplyDefaultChannels();
            }
            else
            {
                _wavePlot.Channels = _selected.ToList();
            }
            double end = _data.EndTime;
            double start = Math.Max(_data.StartTime, end - 10.0);
            _wavePlot.SetViewport(start, end, false);
            UpdateViewLabel();

            DateTime now = DateTime.UtcNow;
            if ((now - _lastLiveHealth).TotalSeconds >= 1.0)
            {
                _health = HealthEvaluator.Evaluate(_data);
                _lqrTrend = _health.Lqr;
                _lastLiveHealth = now;
                UpdateHealthPanel();
                QueueAnalysis();
            }
            UpdateStatus();
            if ((now - _lastStateWrite).TotalSeconds >= 2.0)
                PersistState();
        }

        private void PlayPause_Click(object sender, EventArgs e)
        {
            if (_data == null || _data.Count == 0 || _data.IsLive)
                return;
            if (_playing)
            {
                PausePlayback();
                return;
            }
            if (_playCursor >= _data.EndTime - 1e-9)
                _playCursor = _data.StartTime;
            _playBase = _playCursor;
            _playStarted = DateTime.UtcNow;
            _playing = true;
            _playbackTimer.Start();
            _playButton.Text = "暂停";
        }

        private void PausePlayback()
        {
            if (_playing)
                _playCursor = CurrentPlayCursor();
            _playing = false;
            _playbackTimer.Stop();
            if (_playButton != null)
                _playButton.Text = "播放";
        }

        private void PlaybackTimer_Tick(object sender, EventArgs e)
        {
            if (!_playing || _data == null)
                return;
            double cursor = CurrentPlayCursor();
            if (cursor >= _data.EndTime)
            {
                cursor = _data.EndTime;
                PausePlayback();
            }
            double span = Math.Min(10.0, Math.Max(1.0, _data.EndTime - _data.StartTime));
            _wavePlot.SetViewport(Math.Max(_data.StartTime, cursor - span), cursor, false);
            UpdateViewLabel();
            QueueAnalysis();
        }

        private double CurrentPlayCursor()
        {
            double speed = _speedBox.SelectedIndex == 2 ? 20.0 : _speedBox.SelectedIndex == 1 ? 5.0 : 1.0;
            return Math.Min(_data.EndTime, _playBase + (DateTime.UtcNow - _playStarted).TotalSeconds * speed);
        }

        private void QueueAnalysis()
        {
            if (!IsHandleCreated)
                return;
            _analysisTimer.Stop();
            _analysisTimer.Start();
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.O)
            {
                OpenCsv_Click(sender, EventArgs.Empty);
                e.Handled = true;
                return;
            }
            if (e.Control && e.KeyCode == Keys.E)
            {
                if (e.Shift)
                    ExportPng_Click(sender, EventArgs.Empty);
                else
                    Export_Click(sender, EventArgs.Empty);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.F5)
            {
                Connect_Click(sender, EventArgs.Empty);
                e.Handled = true;
                return;
            }
            if (!e.Control)
                return;
            if (e.KeyCode == Keys.D1)
                _centerTabs.SelectedIndex = 0;
            else if (e.KeyCode == Keys.D2)
                _centerTabs.SelectedIndex = 1;
            else if (e.KeyCode == Keys.D3)
                _rightTabs.SelectedTab = _healthPage;
            else if (e.KeyCode == Keys.D4)
                _rightTabs.SelectedTab = _statsPage;
            else if (e.KeyCode == Keys.Oemcomma && _settingsButton != null)
                ShowSettingsMenu(_settingsButton);
            else
                return;
            e.Handled = true;
        }

        private void UpdateAnalysis()
        {
            if (_data == null || _wavePlot == null)
                return;
            double t0 = _wavePlot.ViewStart;
            double t1 = _wavePlot.ViewEnd;
            _stats = Analysis.Summarize(_data, _selected, t0, t1);
            FillStats();

            List<SpectrumResult> spectra = new List<SpectrumResult>();
            foreach (string key in _selected.Take(6))
            {
                SpectrumResult spectrum = Analysis.ComputeSpectrum(_data, key, t0, t1);
                if (spectrum.SampleCount > 0)
                    spectra.Add(spectrum);
            }
            _spectrumPlot.SetSpectra(spectra);
            FillSpectrumText(spectra);
            UpdateViewLabel();
            if ((DateTime.UtcNow - _lastStateWrite).TotalSeconds >= 0.7)
                PersistState();
        }

        private void FillStats()
        {
            _statsList.BeginUpdate();
            try
            {
                _statsList.Items.Clear();
                foreach (MetricSummary stat in _stats)
                {
                    ListViewItem item = new ListViewItem(CompactStatName(stat));
                    item.SubItems.Add(FormatNumber(stat.Mean));
                    item.SubItems.Add(FormatNumber(stat.Sigma));
                    item.SubItems.Add(FormatNumber(stat.PeakToPeak));
                    item.SubItems.Add(stat.Unit);
                    item.ToolTipText = stat.DisplayName + "\r\n" +
                        "mean=" + stat.Mean.ToString("G8", CultureInfo.InvariantCulture) +
                        " sigma=" + stat.Sigma.ToString("G8", CultureInfo.InvariantCulture) +
                        " p2p=" + stat.PeakToPeak.ToString("G8", CultureInfo.InvariantCulture) +
                        (string.IsNullOrEmpty(stat.Unit) ? "" : " " + stat.Unit);
                    _statsList.Items.Add(item);
                }
            }
            finally
            {
                _statsList.EndUpdate();
            }
        }

        private void FillSpectrumText(List<SpectrumResult> spectra)
        {
            if (spectra.Count == 0)
            {
                _spectrumText.Text = "有效样本不足。FFT 至少需要 32 个样本，建议使用 2 秒以上时间窗。";
                return;
            }
            StringBuilder text = new StringBuilder();
            foreach (SpectrumResult spectrum in spectra)
            {
                FieldSpec spec = FieldRegistry.Get(spectrum.Key);
                text.Append(spec.DisplayName);
                text.Append("  fs=").Append(spectrum.SampleRateHz.ToString("F1", CultureInfo.InvariantCulture));
                text.Append(" Hz  N=").Append(spectrum.SampleCount);
                text.Append("  主峰 ");
                if (spectrum.Peaks.Count > 0)
                    text.Append(spectrum.Peaks[0].FrequencyHz.ToString("F3", CultureInfo.InvariantCulture)).Append(" Hz");
                else
                    text.Append("—");
                text.AppendLine();
                text.Append("  分带：");
                foreach (BandResult band in spectrum.Bands)
                {
                    string name = band.HighHz >= 1e8 ? ">30" : band.LowHz < 1 ? "<1" : band.LowHz + "–" + band.HighHz;
                    text.Append(name).Append("Hz ").Append(band.Percent.ToString("F1", CultureInfo.InvariantCulture)).Append("%  ");
                }
                if (spectrum.Peaks.Count > 1)
                {
                    text.Append("  其他峰：");
                    text.Append(string.Join(", ", spectrum.Peaks.Skip(1).Take(3)
                        .Select(x => x.FrequencyHz.ToString("F2", CultureInfo.InvariantCulture) + " Hz")));
                }
                text.AppendLine();
                text.AppendLine();
            }
            text.AppendLine("算法：去均值 + 线性去趋势 + Hann 窗 + radix-2 FFT。主峰使用抛物线插值。");
            _spectrumText.Text = text.ToString();
        }

        private void UpdateHealthPanel()
        {
            if (_health == null)
                return;
            Color bannerBack;
            Color bannerFore;
            string label;
            switch (_health.State)
            {
                case HealthState.Healthy:
                    bannerBack = UiTheme.HealthyBackground;
                    bannerFore = UiTheme.HealthyForeground;
                    label = "HEALTHY";
                    break;
                case HealthState.Degraded:
                    bannerBack = UiTheme.DegradedBackground;
                    bannerFore = UiTheme.DegradedForeground;
                    label = "DEGRADED";
                    break;
                case HealthState.Blocked:
                    bannerBack = UiTheme.BlockedBackground;
                    bannerFore = UiTheme.BlockedForeground;
                    label = "BLOCKED";
                    break;
                default:
                    bannerBack = UiTheme.WarmingBackground;
                    bannerFore = UiTheme.WarmingForeground;
                    label = "WARMING";
                    break;
            }
            _healthBanner.Parent.BackColor = bannerBack;
            _healthBanner.Text = "  " + label + " · " + _health.Summary +
                                 "  |  " + _health.SampleRateHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
            _healthBanner.ForeColor = bannerFore;

            _healthSummary.Text = _health.State + " · " + _health.Score + "/100 · 等级 " + _health.Grade +
                                  (_health.LqrScore.HasValue ? " · LQR " + _health.LqrScore.Value + "/100" : "") + "\r\n" +
                                  _health.SampleRateHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz" + " · " +
                                  "时间戳 " + (_health.UniqueTimestampRatio * 100.0).ToString("F1", CultureInfo.InvariantCulture) +
                                  "% · 丢帧 " + (_health.EstimatedDropRate * 100.0).ToString("F2", CultureInfo.InvariantCulture) + "%";
            _healthSummary.BackColor = bannerBack;
            _healthSummary.ForeColor = bannerFore;
            if (_lqrSummary != null)
            {
                LqrTrend trend = _health.Lqr ?? _lqrTrend;
                _lqrSummary.Text = trend == null
                    ? "LQR：无 lqr_state"
                    : "LQR " + trend.Status + " · " + trend.Prediction + "\r\n" + trend.Summary;
                _lqrSummary.ForeColor = trend != null && trend.Diverging
                    ? UiTheme.Danger
                    : trend != null && trend.Available
                        ? UiTheme.TextSecondary
                        : UiTheme.TextMuted;
            }

            _healthList.BeginUpdate();
            try
            {
                _healthList.Items.Clear();
                foreach (HealthCheck check in _health.Checks)
                {
                    string result = !check.Available ? "N/A" : check.Passed ? "PASS" : check.Critical ? "FAIL" : "WARN";
                    ListViewItem item = new ListViewItem(result);
                    item.ForeColor = !check.Available ? UiTheme.TextDisabled :
                                     check.Passed ? UiTheme.Success :
                                     check.Critical ? UiTheme.Danger : UiTheme.Warning;
                    item.SubItems.Add(check.Name);
                    item.SubItems.Add(check.Measured);
                    item.SubItems.Add(check.Criterion);
                    string advice = !check.Available ? "字段不可用。" :
                        check.Passed
                            ? (string.IsNullOrWhiteSpace(check.PassedAdvice) ? "已通过，无需处理。" : check.PassedAdvice)
                            : check.Advice;
                    item.SubItems.Add(advice);
                    item.ToolTipText = advice;
                    _healthList.Items.Add(item);
                }
            }
            finally
            {
                _healthList.EndUpdate();
            }
            UpdateLqrStatus();
        }

        private void UpdateViewLabel()
        {
            if (_waveTimeLabel == null || _wavePlot == null)
                return;
            if (_wavePlot.Width < 560)
                _waveTimeLabel.Text = "VIEW  " + _wavePlot.ViewStart.ToString("F2", CultureInfo.InvariantCulture) +
                                      "–" + _wavePlot.ViewEnd.ToString("F2", CultureInfo.InvariantCulture) + "s";
            else
                _waveTimeLabel.Text = "VIEW  " + _wavePlot.ViewStart.ToString("F3", CultureInfo.InvariantCulture) +
                                      " s  →  " + _wavePlot.ViewEnd.ToString("F3", CultureInfo.InvariantCulture) +
                                      " s   Δ" + (_wavePlot.ViewEnd - _wavePlot.ViewStart).ToString("F2", CultureInfo.InvariantCulture) + " s";
        }

        private void UpdateStatus()
        {
            _statusSource.Text = "SOURCE: " + (_data == null ? "—" : _data.SourceName);
            _statusPoints.Text = "ROWS: " + (_data == null ? "0" : _data.Count.ToString("N0", CultureInfo.InvariantCulture));
            if (_receiver.IsRunning)
                _statusRate.Text = "RATE: " + _receiver.CurrentRateHz(2.0).ToString("F1", CultureInfo.InvariantCulture) + " Hz";
            else if (_health != null)
                _statusRate.Text = "RATE: " + _health.SampleRateHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
            _statusMcp.Text = "● MCP";
            _statusMcp.ForeColor = UiTheme.Success;
            string mcp = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "",
                "RobotDebugStation.Mcp.exe");
            _statusMcp.ToolTipText = _connection + "\r\nMCP: " + mcp + " --mcp-stdio";
            if (_receiver.RejectedCount > 0)
                _statusSource.ToolTipText = "已拒绝 " + _receiver.RejectedCount + " 帧。\r\n" + _receiver.LastError;
            UpdateLqrStatus();
        }

        private void UpdateLqrStatus()
        {
            if (_statusLqr == null)
                return;
            LqrTrend trend = _health == null ? _lqrTrend : (_health.Lqr ?? _lqrTrend);
            if (trend == null || _data == null)
            {
                _statusLqr.Text = "LQR: —";
                _statusLqr.ForeColor = UiTheme.TextMuted;
                _statusLqr.ToolTipText = "当前数据没有 LQR 状态字段。";
                return;
            }

            string compact = trend.Status;
            if (trend.Available && !double.IsNaN(trend.PredictedLimitSeconds))
                compact += " · " + trend.Prediction;
            else if (trend.Available)
                compact += " · " + trend.Prediction;
            _statusLqr.Text = compact;
            _statusLqr.ForeColor = trend.Diverging
                ? UiTheme.Danger
                : trend.Available
                    ? UiTheme.Success
                    : UiTheme.TextMuted;
            _statusLqr.ToolTipText = trend.Summary + "\r\n" + trend.TrimStatus;
        }

        private void Export_Click(object sender, EventArgs e)
        {
            if (_data == null || _data.Count == 0)
            {
                MessageBox.Show(this, "没有可导出的数据。", "导出会话", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                PausePlayback();
                Dictionary<string, object> extra = new Dictionary<string, object>
                {
                    { "application", "Robot Debug Station" },
                    { "semantic_registry_version", 1 },
                    { "learning_point_deg", -2.0 },
                    { "selected_channels", _selected.ToArray() },
                    { "visible_stats", _stats.Select(x => new Dictionary<string, object>
                        {
                            { "key", x.Key }, { "mean", x.Mean }, { "sigma", x.Sigma },
                            { "min", x.Minimum }, { "max", x.Maximum }, { "count", x.Count }
                        }).ToArray() }
                };
                _lastExport = SessionStore.ExportSession(
                    _data, _selected, _wavePlot.ViewStart, _wavePlot.ViewEnd, _health, extra);
                PersistState();
                MessageBox.Show(this,
                    "会话已导出：\r\n" + _lastExport +
                    "\r\n\r\n健康状态：" + _health.State +
                    (_health.Certified ? "（认证数据）" : "（仅诊断数据）"),
                    "导出完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowError("会话导出失败", ex);
            }
        }

        private void ExportPng_Click(object sender, EventArgs e)
        {
            if (_data == null || _data.Count == 0 || _wavePlot == null)
            {
                MessageBox.Show(this, "没有可导出的波形数据。", "导出 PNG",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SessionStore.EnsureFolders();
            string mode = _centerTabs != null && _centerTabs.SelectedIndex == 1 ? "spectrum" : "waveform";
            string source = string.IsNullOrWhiteSpace(_data.SourceName) ? "capture" : _data.SourceName;
            string safe = new string(source.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            safe = Path.GetFileNameWithoutExtension(safe);
            string defaultName = "plot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) +
                                 "_" + mode + "_" + safe + ".png";
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "导出当前视口 PNG";
                dialog.Filter = "PNG image (*.png)|*.png";
                dialog.InitialDirectory = SessionStore.PlotsRoot;
                dialog.FileName = defaultName;
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                try
                {
                    SaveCurrentPlotPng(dialog.FileName);
                    MessageBox.Show(this, "PNG 已导出：\r\n" + dialog.FileName,
                        "导出完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    ShowError("PNG 导出失败", ex);
                }
            }
        }

        private void SaveCurrentPlotPng(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("PNG 路径为空。", "path");
            PlotControl plot = _centerTabs != null && _centerTabs.SelectedIndex == 1
                ? _spectrumPlot
                : _wavePlot;
            if (plot == null)
                throw new InvalidOperationException("当前没有可绘制的视图。");

            PausePlayback();
            string mode = plot.Mode == PlotMode.Spectrum ? "频谱" : "多通道波形";
            string title = "Robot Debug Station 0.3.0 · " + mode + " · " + _data.SourceName;
            StringBuilder channels = new StringBuilder();
            foreach (string key in _selected.Take(6))
            {
                if (channels.Length > 0)
                    channels.Append(" / ");
                channels.Append(FieldRegistry.Get(key).DisplayName);
            }
            if (channels.Length == 0)
                channels.Append("无选中通道");

            string sha = string.IsNullOrWhiteSpace(_data.FirmwareSha) ? "未提供" : _data.FirmwareSha;
            StringBuilder metrics = new StringBuilder();
            foreach (MetricSummary stat in _stats.Take(3))
            {
                if (metrics.Length > 0)
                    metrics.Append(" | ");
                metrics.Append(stat.DisplayName)
                    .Append(" max=").Append(FormatNumber(stat.Maximum))
                    .Append(" min=").Append(FormatNumber(stat.Minimum))
                    .Append(" σ=").Append(FormatNumber(stat.Sigma))
                    .Append(stat.Unit);
            }
            string subtitle = "固件 SHA: " + sha + "\r\n" +
                              "时间窗: " + plot.ViewStart.ToString("F3", CultureInfo.InvariantCulture) + "–" +
                              plot.ViewEnd.ToString("F3", CultureInfo.InvariantCulture) + " s  ·  " + channels + "\r\n" +
                              (metrics.Length == 0 ? "无语流统计" : metrics.ToString());
            using (Bitmap image = plot.RenderImage(title, subtitle))
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private void PersistState()
        {
            try
            {
                SessionStore.WriteState(_data, _health, _selected, _stats,
                    _wavePlot == null ? 0 : _wavePlot.ViewStart,
                    _wavePlot == null ? 0 : _wavePlot.ViewEnd,
                    _lastExport, _connection);
                _lastStateWrite = DateTime.UtcNow;
            }
            catch
            {
                // State snapshots and exports are separated so a stale read cannot corrupt data.
            }
        }

        private void OpenSessionsFolder()
        {
            SessionStore.EnsureFolders();
            Process.Start("explorer.exe", "\"" + SessionStore.SessionsRoot + "\"");
        }

        private void CopyMcpCommand(object sender, EventArgs e)
        {
            string exe = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "",
                "RobotDebugStation.Mcp.exe");
            Clipboard.SetText("\"" + exe + "\" --mcp-stdio");
            MessageBox.Show(this, "MCP stdio 启动命令已复制到剪贴板。\r\n\r\n" + exe + " --mcp-stdio",
                "MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowError(string title, Exception ex)
        {
            MessageBox.Show(this, title + "\r\n\r\n" + ex.Message, "Robot Debug Station",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private static int GroupOrder(string group)
        {
            switch (group)
            {
                case "Controller": return 0;
                case "IMU": return 1;
                case "Kinematics": return 2;
                case "Wheels": return 3;
                case "Joints": return 4;
                case "CAN": return 5;
                case "LQR": return 6;
                case "Faults": return 7;
                case "Thermal": return 8;
                case "Status": return 9;
                default: return 10;
            }
        }

        private static string FormatNumber(double value)
        {
            double absolute = Math.Abs(value);
            if (absolute >= 10000 || (absolute > 0 && absolute < 0.001))
                return value.ToString("0.000E+0", CultureInfo.InvariantCulture);
            return value.ToString(absolute >= 1.0 ? "F2" : "F3", CultureInfo.InvariantCulture);
        }

        private static string CompactStatName(MetricSummary stat)
        {
            switch (stat.Key)
            {
                case "pitch": return "Pitch";
                case "roll": return "Roll";
                case "gyroY": return "Gyro Y";
                case "w1t": return "W1 Target";
                case "w2t": return "W2 Target";
                case "vel1": return "W1 Motor";
                case "vel2": return "W2 Motor";
                case "vel1_out": return "W1 Out";
                case "vel2_out": return "W2 Out";
                case "v_ms": return "Body v";
                case "x_pos_mm": return "X Pos";
                case "trim_int": return "Trim Int";
                case "lqr_active": return "LQR Active";
                case "gate_block": return "Gate Block";
                case "x_sat": return "X Sat";
                case "scale_zero": return "Scale Zero";
                case "q1_cmd": return "J1 Cmd";
                case "q2_cmd": return "J2 Cmd";
                case "q3_cmd": return "J3 Cmd";
                case "q4_cmd": return "J4 Cmd";
                case "q1_fb": return "J1 FB";
                case "q2_fb": return "J2 FB";
                case "q3_fb": return "J3 FB";
                case "q4_fb": return "J4 FB";
                default: return stat.DisplayName;
            }
        }

    }
}
