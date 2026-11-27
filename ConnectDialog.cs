using System;
using System.Drawing;
using System.Windows.Forms;

namespace RobotDebugStation
{
    // Small modal used to collect the telemetry host without crowding the header.
    // It has no protocol knowledge beyond the default host supplied by the caller.
    internal sealed class ConnectDialog : Form
    {
        private readonly TextBox _host;

        public string Host
        {
            get { return _host.Text.Trim(); }
        }

        public ConnectDialog(string defaultHost)
        {
            Text = "连接实时数据";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(430, 228);
            BackColor = UiTheme.WindowBackground;
            ForeColor = UiTheme.TextPrimary;
            Font = UiTheme.BodyFont;

            PictureBox icon = UiKit.Picture("satellite", 48);
            icon.Location = new Point(24, 22);
            Controls.Add(icon);

            Label title = UiKit.Label("连接机器人遥测", UiTheme.HeadingFont, UiTheme.TextPrimary);
            title.Location = new Point(84, 24);
            Controls.Add(title);

            Label subtitle = UiKit.Label("UDP 遥测 · 端口 8888", UiTheme.SmallFont, UiTheme.TextMuted);
            subtitle.Location = new Point(84, 49);
            Controls.Add(subtitle);

            Label hostLabel = UiKit.Label("机器人 IP / Host", UiTheme.SmallSemiboldFont, UiTheme.TextSecondary);
            hostLabel.Location = new Point(26, 92);
            Controls.Add(hostLabel);

            _host = UiKit.Input(false);
            _host.Location = new Point(26, 115);
            _host.Width = 378;
            _host.Height = 30;
            _host.Text = string.IsNullOrWhiteSpace(defaultHost) ? "192.168.4.1" : defaultHost;
            _host.Font = UiTheme.MonoFont;
            Controls.Add(_host);

            Label hint = UiKit.Label("将向主机和广播地址发送 HELLO。",
                UiTheme.SmallFont, UiTheme.TextMuted);
            hint.Location = new Point(26, 153);
            Controls.Add(hint);

            Button cancel = UiKit.PrimaryButton("取消", 88, null);
            cancel.Location = new Point(204, 184);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            Button connect = UiKit.PrimaryButton("连接", 112, "plug");
            connect.Location = new Point(298, 184);
            connect.DialogResult = DialogResult.OK;
            connect.BackColor = UiTheme.AccentDark;
            connect.FlatAppearance.BorderColor = UiTheme.Accent;
            Controls.Add(connect);

            AcceptButton = connect;
            CancelButton = cancel;
            Shown += delegate { _host.Focus(); _host.SelectAll(); };
        }
    }
}
