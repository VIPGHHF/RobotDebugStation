using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace RobotDebugStation
{
    internal sealed partial class MainForm
    {
        private void BuildInterface()
        {
            SuspendLayout();
            Controls.Add(BuildShell());
            Controls.Add(BuildStatusBar());
            Controls.Add(BuildHeader());
            ResumeLayout(true);

            _liveTimer.Interval = 100;
            _liveTimer.Tick += LiveTimer_Tick;
            _playbackTimer.Interval = 40;
            _playbackTimer.Tick += PlaybackTimer_Tick;
            _analysisTimer.Interval = 160;
            _analysisTimer.Tick += delegate { _analysisTimer.Stop(); UpdateAnalysis(); };
        }

        private Control BuildHeader()
        {
            Panel header = new CuteHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = UiTheme.HeaderHeight,
                BackColor = UiTheme.HeaderBackground
            };
            PictureBox robot = UiKit.Picture("robot", 46);
            robot.Location = new Point(14, 10);
            header.Controls.Add(robot);
            Label title = UiKit.Label("Robot Debug Station", UiTheme.TitleFont, UiTheme.TextPrimary);
            title.AutoSize = false;
            title.Width = 500;
            title.Height = 38;
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Location = new Point(70, 8);
            header.Controls.Add(title);
            Label starA = UiKit.Label("✦", UiTheme.SparkleFont, UiTheme.CandyPink);
            starA.Location = new Point(505, 6);
            header.Controls.Add(starA);
            Label starB = UiKit.Label("✦", UiTheme.SmallSemiboldFont, UiTheme.StickerGlow);
            starB.Location = new Point(527, 26);
            header.Controls.Add(starB);
            Label subtitle = UiKit.Label("✦ 可爱但严谨的本地控制实验室 ✦", UiTheme.SmallFont, UiTheme.SoftLilac);
            subtitle.AutoSize = false;
            subtitle.Width = 420;
            subtitle.Height = 27;
            subtitle.TextAlign = ContentAlignment.MiddleLeft;
            subtitle.Location = new Point(72, 47);
            header.Controls.Add(subtitle);
            _settingsButton = UiKit.IconButton("gear", "界面与 MCP 设置", 34);
            _settingsButton.Location = new Point(900, 12);
            _settingsButton.Click += delegate { ShowSettingsMenu(_settingsButton); };
            header.Controls.Add(_settingsButton);

            FlowLayoutPanel actions = new FlowLayoutPanel
            {
                Location = new Point(14, 80),
                Height = 40,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent
            };
            header.Controls.Add(actions);
            Button open = UiKit.PrimaryButton("打开 CSV", 188, "folder_open");
            open.Click += OpenCsv_Click;
            actions.Controls.Add(open);
            _connectButton = UiKit.PrimaryButton("连接 UDP", 196, "plug");
            _connectButton.Click += Connect_Click;
            actions.Controls.Add(_connectButton);
            _exportButton = UiKit.PrimaryButton("导出", 112, "package");
            _exportButton.Click += Export_Click;
            actions.Controls.Add(_exportButton);
            _exportPngButton = UiKit.PrimaryButton("波形 PNG", 128, "chart");
            _exportPngButton.Click += ExportPng_Click;
            actions.Controls.Add(_exportPngButton);

            Panel health = new Panel
            {
                Height = 34,
                Width = 420,
                BackColor = UiTheme.WarmingBackground,
                Cursor = Cursors.Hand
            };
            health.Location = new Point(620, 82);
            health.Click += delegate { ShowHealthDetails(); };
            header.Controls.Add(health);
            _healthBanner = new Label
            {
                Dock = DockStyle.Fill,
                Text = "  WARMING · 正在等待数据",
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UiTheme.WarmingForeground,
                Font = UiTheme.BodySemiboldFont,
                Cursor = Cursors.Hand,
                AutoEllipsis = true
            };
            _healthBanner.Click += delegate { ShowHealthDetails(); };
            health.Controls.Add(_healthBanner);
            header.Resize += delegate
            {
                _settingsButton.Left = Math.Max(580, header.ClientSize.Width - 54);
                health.Left = Math.Max(680, header.ClientSize.Width - health.Width - 18);
            };
            return header;
        }

        private Control BuildStatusBar()
        {
            StatusStrip status = new StatusStrip
            {
                BackColor = UiTheme.SurfaceSoft,
                ForeColor = UiTheme.TextMuted,
                SizingGrip = false,
                Height = 26
            };
            _statusSource = new ToolStripStatusLabel("SOURCE: —");
            _statusPoints = new ToolStripStatusLabel("ROWS: 0");
            _statusRate = new ToolStripStatusLabel("RATE: —");
            _statusLqr = new ToolStripStatusLabel("LQR: —")
            {
                ForeColor = UiTheme.TextMuted,
                ToolTipText = "LQR 生效状态与位移趋势预测"
            };
            _statusMcp = new ToolStripStatusLabel("● MCP")
            {
                ForeColor = UiTheme.Success,
                ToolTipText = "MCP stdio · 使用顶部齿轮查看启动命令"
            };
            status.Items.AddRange(new ToolStripItem[]
            {
                _statusSource, new ToolStripStatusLabel("  |  "), _statusPoints,
                new ToolStripStatusLabel("  |  "), _statusRate,
                new ToolStripStatusLabel("  |  "), _statusLqr,
                new ToolStripStatusLabel { Spring = true }, _statusMcp
            });
            return status;
        }

        private Control BuildShell()
        {
            TableLayoutPanel shell = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.Border,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(1),
                Margin = new Padding(0)
            };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 254));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Panel channels = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 1, 0) };
            shell.Controls.Add(channels, 0, 0);
            BuildChannelPanel(channels);

            TableLayoutPanel work = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.Border,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(1, 0, 0, 0),
                Margin = new Padding(0)
            };
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 470));
            work.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            shell.Controls.Add(work, 1, 0);
            Panel center = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 1, 0) };
            Panel right = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            work.Controls.Add(center, 0, 0);
            work.Controls.Add(right, 1, 0);
            BuildCenterPanel(center);
            BuildRightPanel(right);
            return shell;
        }

        private void BuildChannelPanel(Control parent)
        {
            parent.BackColor = UiTheme.Surface;
            Panel heading = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = UiTheme.Surface };
            heading.Controls.Add(UiKit.SectionLabel("SIGNAL CHANNELS", "chart"));
            parent.Controls.Add(heading);

            _channelFilter = UiKit.Input(false);
            _channelFilter.Dock = DockStyle.Fill;
            Panel filter = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(9, 4, 9, 5),
                BackColor = UiTheme.Surface
            };
            filter.Controls.Add(_channelFilter);
            parent.Controls.Add(filter);

            Panel bottom = new Panel { Dock = DockStyle.Bottom, Height = 88, BackColor = UiTheme.SurfaceRaised };
            TableLayoutPanel bottomLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                Padding = new Padding(7, 4, 5, 3)
            };
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            bottom.Controls.Add(bottomLayout);
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            bottomLayout.Controls.Add(actions, 0, 0);
            Button clear = UiKit.SmallButton("清空");
            clear.Click += delegate { ClearChannels(); };
            actions.Controls.Add(clear);
            Button defaults = UiKit.SmallButton("常用");
            defaults.Click += delegate { ApplyDefaultChannels(); };
            actions.Controls.Add(defaults);
            _channelInfo = new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(4, 2, 2, 0),
                ForeColor = UiTheme.TextMuted,
                Font = UiTheme.SmallFont,
                Text = "勾选 1–8 个信号。CMD / FB 使用颜色和标签区分。"
            };
            bottomLayout.Controls.Add(_channelInfo, 0, 1);
            parent.Controls.Add(bottom);

            _channels = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.SurfaceSoft,
                ForeColor = UiTheme.TextPrimary,
                BorderStyle = BorderStyle.None,
                CheckOnClick = true,
                IntegralHeight = false,
                ItemHeight = 26,
                DrawMode = DrawMode.OwnerDrawFixed
            };
            _channels.DrawItem += Channels_DrawItem;
            parent.Controls.Add(_channels);
            _channels.BringToFront();
        }

        private void BuildCenterPanel(Control parent)
        {
            parent.BackColor = UiTheme.Surface;
            _centerTabs = new DarkTabControl { Dock = DockStyle.Fill };
            parent.Controls.Add(_centerTabs);
            TabPage wave = new TabPage("波形") { BackColor = UiTheme.ChartBackground, Tag = "chart" };
            TabPage spectrum = new TabPage("频谱") { BackColor = UiTheme.ChartBackground, Tag = "search" };
            _centerTabs.TabPages.Add(wave);
            _centerTabs.TabPages.Add(spectrum);
            BuildWavePage(wave);
            BuildSpectrumPage(spectrum);
            _emptyState = BuildEmptyState();
            parent.Controls.Add(_emptyState);
            _emptyState.BringToFront();
        }

        private void BuildWavePage(TabPage page)
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                BackColor = UiTheme.ChartBackground
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            page.Controls.Add(layout);
            TableLayoutPanel playBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.HeaderBackground,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(5, 4, 6, 3)
            };
            playBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26));
            playBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            playBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
            playBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            PictureBox stopwatch = UiKit.Picture("stopwatch", 22);
            stopwatch.Anchor = AnchorStyles.Left;
            playBar.Controls.Add(stopwatch, 0, 0);
            _playButton = UiKit.PrimaryButton("播放", 76, null);
            _playButton.Height = 28;
            _playButton.Margin = new Padding(0, 2, 4, 0);
            _playButton.Click += PlayPause_Click;
            playBar.Controls.Add(_playButton, 1, 0);
            _speedBox = new ComboBox
            {
                Width = 66,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = UiTheme.InputBackground,
                ForeColor = UiTheme.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 3, 6, 0),
                Anchor = AnchorStyles.Left
            };
            _speedBox.Items.AddRange(new object[] { "1×", "5×", "20×" });
            _speedBox.SelectedIndex = SpeedIndex(_settings.PlaybackSpeed);
            playBar.Controls.Add(_speedBox, 2, 0);
            _waveTimeLabel = new Label
            {
                Text = "VIEW · —",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UiTheme.TextMuted,
                Font = UiTheme.MonoFont,
                AutoEllipsis = true
            };
            playBar.Controls.Add(_waveTimeLabel, 3, 0);
            layout.Controls.Add(playBar, 0, 0);
            _wavePlot = new PlotControl { Dock = DockStyle.Fill };
            layout.Controls.Add(_wavePlot, 0, 1);
        }

        private void BuildSpectrumPage(TabPage page)
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                BackColor = UiTheme.ChartBackground
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 136));
            page.Controls.Add(layout);
            _spectrumPlot = new PlotControl { Dock = DockStyle.Fill, Mode = PlotMode.Spectrum };
            layout.Controls.Add(_spectrumPlot, 0, 0);
            Panel bottom = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.HeaderBackground };
            _spectrumText = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.None,
                BackColor = UiTheme.HeaderBackground,
                ForeColor = UiTheme.TextSecondary,
                Font = UiTheme.MonoSmallFont,
                Padding = new Padding(10),
                Text = "选择通道并让时间窗口包含足够数据，FFT 结果会显示在这里。"
            };
            bottom.Controls.Add(_spectrumText);
            layout.Controls.Add(bottom, 0, 1);
        }

        private Panel BuildEmptyState()
        {
            Panel panel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.ChartBackground };
            TableLayoutPanel center = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 3,
                Anchor = AnchorStyles.None
            };
            Panel iconWrap = new Panel { Width = 74, Height = 74, Margin = new Padding(0, 0, 0, 8) };
            PictureBox icon = UiKit.Picture("robot", 74);
            iconWrap.Controls.Add(icon);
            Label sparkleA = UiKit.Label("✦", UiTheme.SparkleFont, UiTheme.CandyPink);
            sparkleA.Location = new Point(-16, -2);
            iconWrap.Controls.Add(sparkleA);
            Label sparkleB = UiKit.Label("✦", UiTheme.BodySemiboldFont, UiTheme.StickerGlow);
            sparkleB.Location = new Point(68, 52);
            iconWrap.Controls.Add(sparkleB);
            center.Controls.Add(iconWrap);
            Label title = UiKit.Label("把数据接进来看个明白", UiTheme.EmptyTitleFont, UiTheme.TextPrimary);
            title.Margin = new Padding(0, 0, 0, 10);
            center.Controls.Add(title);
            FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            Button open = UiKit.PrimaryButton("打开 CSV", 160, "folder_open");
            open.Click += OpenCsv_Click;
            buttons.Controls.Add(open);
            Button connect = UiKit.PrimaryButton("连接 UDP", 160, "plug");
            connect.Click += Connect_Click;
            buttons.Controls.Add(connect);
            Button sample = UiKit.PrimaryButton("载入示例", 160, "microscope");
            sample.Click += delegate { LoadEmbeddedSample(); };
            buttons.Controls.Add(sample);
            center.Controls.Add(buttons);
            panel.Controls.Add(center);
            panel.Resize += delegate
            {
                center.Location = new Point(
                    Math.Max(0, (panel.ClientSize.Width - center.Width) / 2),
                    Math.Max(0, (panel.ClientSize.Height - center.Height) / 2));
            };
            return panel;
        }

        private void BuildRightPanel(Control parent)
        {
            parent.BackColor = UiTheme.Surface;
            _rightTabs = new DarkTabControl { Dock = DockStyle.Fill, Font = UiTheme.SmallFont };
            parent.Controls.Add(_rightTabs);
            _healthPage = new TabPage("健康") { BackColor = UiTheme.SurfaceSoft, Tag = "wrench" };
            _statsPage = new TabPage("统计") { BackColor = UiTheme.SurfaceSoft, Tag = "chart" };
            _rightTabs.TabPages.Add(_healthPage);
            _rightTabs.TabPages.Add(_statsPage);
            BuildHealthPage(_healthPage);
            BuildStatsPage(_statsPage);
        }

        private void BuildHealthPage(TabPage page)
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 3,
                ColumnCount = 1,
                BackColor = UiTheme.SurfaceSoft
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            page.Controls.Add(layout);
            _healthSummary = new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 8, 10, 6),
                ForeColor = UiTheme.TextPrimary,
                BackColor = UiTheme.SurfaceRaised,
                Font = UiTheme.SmallSemiboldFont,
                Text = "等待数据…"
            };
            layout.Controls.Add(_healthSummary, 0, 0);
            _lqrSummary = new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 5, 10, 4),
                ForeColor = UiTheme.TextSecondary,
                BackColor = UiTheme.SurfaceRaised,
                Font = UiTheme.MonoSmallFont,
                Text = "LQR：等待 lqr_state…"
            };
            layout.Controls.Add(_lqrSummary, 0, 1);
            _healthList = UiKit.DetailsList(UiTheme.SmallFont);
            _healthList.Columns.Add("结果", 48);
            _healthList.Columns.Add("检查项", 88);
            _healthList.Columns.Add("实测", 78);
            _healthList.Columns.Add("判据", 74);
            _healthList.Columns.Add("建议", 154);
            layout.Controls.Add(_healthList, 0, 2);
        }

        private void BuildStatsPage(TabPage page)
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                BackColor = UiTheme.SurfaceSoft
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            page.Controls.Add(layout);
            Label heading = new Label
            {
                Dock = DockStyle.Fill,
                Text = "当前可见时间窗统计",
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                ForeColor = UiTheme.TextSecondary,
                BackColor = UiTheme.SurfaceRaised,
                Font = UiTheme.SmallSemiboldFont
            };
            layout.Controls.Add(heading, 0, 0);
            _statsList = UiKit.DetailsList(UiTheme.MonoStatsFont);
            _statsList.Columns.Add("通道", 84);
            _statsList.Columns.Add("均值", 74);
            _statsList.Columns.Add("σ", 62);
            _statsList.Columns.Add("峰峰值", 74);
            _statsList.Columns.Add("单位", 66);
            layout.Controls.Add(_statsList, 0, 1);
        }

        private void WireEvents()
        {
            _channels.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                if (_suppressChannelEvents)
                    return;
                FieldSpec spec = _channels.Items[e.Index] as FieldSpec;
                if (spec == null)
                    return;
                if (e.NewValue == CheckState.Checked && _selected.Count >= 8 && !_selected.Contains(spec.Key))
                {
                    e.NewValue = CheckState.Unchecked;
                    _channelInfo.Text = "最多同时显示 8 个通道。请先取消一个已选通道。";
                    return;
                }
                if (e.NewValue == CheckState.Checked)
                    _selected.Add(spec.Key);
                else
                    _selected.Remove(spec.Key);
                BeginInvoke(new Action(delegate { ApplyChannelSelection(); QueueAnalysis(); }));
            };
            _channels.SelectedIndexChanged += delegate { ShowChannelInfo(); };
            _channelFilter.TextChanged += delegate { RebuildChannelList(); };
            _wavePlot.ViewportChanged += delegate { UpdateViewLabel(); QueueAnalysis(); };
            _wavePlot.Resize += delegate { UpdateViewLabel(); };
            _speedBox.SelectedIndexChanged += delegate
            {
                _settings.PlaybackSpeed = new[] { "1x", "5x", "20x" }[_speedBox.SelectedIndex];
                SaveSettings();
            };
        }

        private void ShowEmptyState()
        {
            if (_emptyState == null)
                return;
            _emptyState.Visible = true;
            _emptyState.BringToFront();
        }

        private void HideEmptyState()
        {
            if (_emptyState != null)
                _emptyState.Visible = false;
        }

        private void ShowHealthDetails()
        {
            if (_rightTabs != null && _healthPage != null)
                _rightTabs.SelectedTab = _healthPage;
        }

        private int SpeedIndex(string value)
        {
            if (value == "5x") return 1;
            if (value == "20x") return 2;
            return 0;
        }

        private void SaveSettings()
        {
            try
            {
                if (_speedBox != null && _speedBox.SelectedIndex >= 0)
                    _settings.PlaybackSpeed = new[] { "1x", "5x", "20x" }[_speedBox.SelectedIndex];
                _settings.Save(_settingsPath);
            }
            catch
            {
                // User preferences never block data capture or analysis.
            }
        }

        private void ShowSettingsMenu(Control anchor)
        {
            ContextMenuStrip menu = new ContextMenuStrip
            {
                BackColor = UiTheme.SurfaceRaised,
                ForeColor = UiTheme.TextPrimary,
                Font = UiTheme.BodyFont,
                ShowImageMargin = true,
                ImageScalingSize = new Size(18, 18),
                MinimumSize = new Size(290, 0)
            };
            if (_settingsMenu != null && !_settingsMenu.IsDisposed)
                _settingsMenu.Dispose();
            _settingsMenu = menu;
            ToolStripMenuItem accent = new ToolStripMenuItem("主题强调色");
            accent.DropDownDirection = ToolStripDropDownDirection.Left;
            accent.Image = UiKit.Icon("gear", 18);
            string[][] colors =
            {
                new[] { "电光蓝", "#66A7FF" }, new[] { "薄荷绿", "#58D6B0" },
                new[] { "珊瑚橙", "#FF9F66" }, new[] { "霓虹粉", "#F47CC3" },
                new[] { "薰衣草", "#AD8BFF" }
            };
            foreach (string[] choice in colors)
            {
                ToolStripMenuItem item = new ToolStripMenuItem(choice[0] + "   " + choice[1]);
                item.ForeColor = UiTheme.ParseColor(choice[1]);
                string selectedColor = choice[1];
                item.Click += delegate
                {
                    _settings.AccentColor = selectedColor;
                    UiTheme.SetAccent(selectedColor);
                    ApplyAccent();
                    SaveSettings();
                    PersistState();
                };
                accent.DropDownItems.Add(item);
            }
            menu.Items.Add(accent);
            ToolStripMenuItem auto = new ToolStripMenuItem("启动时自动载入示例")
            {
                Checked = _settings.AutoLoadSample,
                CheckOnClick = true,
                Image = UiKit.Icon("robot", 18)
            };
            auto.Click += delegate
            {
                _settings.AutoLoadSample = auto.Checked;
                SaveSettings();
            };
            menu.Items.Add(auto);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem saveChannels = new ToolStripMenuItem("保存当前通道为默认")
            {
                Image = UiKit.Icon("check", 18)
            };
            saveChannels.Click += delegate
            {
                _settings.DefaultChannels = _selected.ToArray();
                SaveSettings();
            };
            menu.Items.Add(saveChannels);
            ToolStripMenuItem sample = new ToolStripMenuItem("载入内置示例") { Image = UiKit.Icon("microscope", 18) };
            sample.Click += delegate { LoadEmbeddedSample(); };
            menu.Items.Add(sample);
            ToolStripMenuItem sessions = new ToolStripMenuItem("打开会话目录") { Image = UiKit.Icon("folder", 18) };
            sessions.Click += delegate { OpenSessionsFolder(); };
            menu.Items.Add(sessions);
            ToolStripMenuItem mcp = new ToolStripMenuItem("复制 MCP 启动命令") { Image = UiKit.Icon("satellite", 18) };
            mcp.Click += CopyMcpCommand;
            menu.Items.Add(mcp);
            ToolStripMenuItem config = new ToolStripMenuItem("打开界面配置文件") { Image = UiKit.Icon("gear", 18) };
            config.Click += delegate
            {
                if (File.Exists(_settingsPath))
                    System.Diagnostics.Process.Start("notepad.exe", "\"" + _settingsPath + "\"");
            };
            menu.Items.Add(config);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem about = new ToolStripMenuItem("关于 / 图标来源");
            about.Click += delegate
            {
                MessageBox.Show(this,
                    "Robot Debug Station 0.2.1\r\n\r\n" +
                    "本地机器人控制实验工作台。\r\n" +
                    "界面图标：Microsoft Fluent Emoji（MIT License）。\r\n" +
                    "完整许可证：FLUENTUI_EMOJI_LICENSE.txt（安装目录）。",
                    "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            menu.Items.Add(about);
            menu.Closed += delegate
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (ReferenceEquals(_settingsMenu, menu))
                            _settingsMenu = null;
                        if (!menu.IsDisposed)
                            menu.Dispose();
                    }));
                }
            };
            menu.Show(anchor, new Point(anchor.Width - 294, anchor.Height + 4));
        }

        private void ApplyAccent()
        {
            _connectButton.BackColor = UiTheme.AccentDark;
            _connectButton.FlatAppearance.BorderColor = UiTheme.Accent;
            _playButton.BackColor = UiTheme.AccentDark;
            _playButton.FlatAppearance.BorderColor = UiTheme.Accent;
            _settingsButton.BackColor = UiTheme.AccentSoft;
            _settingsButton.FlatAppearance.BorderColor = UiTheme.Accent;
            _centerTabs.Invalidate();
            _rightTabs.Invalidate();
            Invalidate(true);
        }
    }
}
