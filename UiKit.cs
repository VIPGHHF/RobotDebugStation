using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RobotDebugStation
{
    // Reusable WinForms widget factories and embedded illustration access.
    // Input: plain text, dimensions and optional icon key. No robot data types.
    internal static class UiKit
    {
        private static readonly Dictionary<string, Image> IconCache =
            new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        public static Button PrimaryButton(string text, int width, string iconKey)
        {
            CuteButton button = BaseButton(text, width);
            if (!string.IsNullOrEmpty(iconKey))
            {
                button.Image = Icon(iconKey, 19);
            }
            return button;
        }

        public static Button SmallButton(string text)
        {
            CuteButton button = BaseButton(text, 72);
            button.Height = 32;
            button.CornerRadius = 9;
            button.Margin = new Padding(0, 0, 5, 0);
            return button;
        }

        public static Button IconButton(string iconKey, string toolTip, int size)
        {
            CuteButton button = BaseButton("", size);
            button.Image = Icon(iconKey, Math.Max(16, size - 12));
            button.Height = size;
            button.CornerRadius = 10;
            button.Margin = new Padding(0);
            button.AccessibleName = toolTip;
            ToolTip tip = new ToolTip();
            tip.SetToolTip(button, toolTip);
            button.Disposed += delegate { tip.Dispose(); };
            return button;
        }

        private static CuteButton BaseButton(string text, int width)
        {
            return new CuteButton
            {
                Text = text,
                Width = width,
                Height = 38,
                FlatStyle = FlatStyle.Flat,
                BackColor = UiTheme.SurfaceRaised,
                ForeColor = UiTheme.TextPrimary,
                Font = UiTheme.BodySemiboldFont,
                Margin = new Padding(0, 1, 6, 0),
                FlatAppearance = { BorderColor = UiTheme.BorderStrong, BorderSize = 1 }
            };
        }

        public static Label Label(string text, Font font, Color color)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = font,
                ForeColor = color,
                BackColor = Color.Transparent
            };
        }

        public static Label SectionLabel(string text, string iconKey)
        {
            Label label = new Label
            {
                Text = "   " + text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = UiTheme.HeadingFont,
                ForeColor = UiTheme.TextPrimary,
                BackColor = Color.Transparent
            };
            if (!string.IsNullOrEmpty(iconKey))
            {
                label.Image = Icon(iconKey, 19);
                label.ImageAlign = ContentAlignment.MiddleLeft;
                label.Padding = new Padding(8, 0, 0, 0);
                label.TextAlign = ContentAlignment.MiddleLeft;
            }
            return label;
        }

        public static TextBox Input(bool multiline)
        {
            return new TextBox
            {
                BackColor = UiTheme.InputBackground,
                ForeColor = UiTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = UiTheme.BodyFont,
                Multiline = multiline,
                ReadOnly = multiline,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None
            };
        }

        public static ListView DetailsList(Font font)
        {
            return new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                BorderStyle = BorderStyle.None,
                BackColor = UiTheme.SurfaceSoft,
                ForeColor = UiTheme.TextPrimary,
                Font = font,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                ShowItemToolTips = true
            };
        }

        public static PictureBox Picture(string iconKey, int size)
        {
            return new PictureBox
            {
                Image = Icon(iconKey, size),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Width = size,
                Height = size,
                Margin = new Padding(0)
            };
        }

        public static Image Icon(string key, int size)
        {
            string cacheKey = (key ?? "") + "@" + size;
            Image cached;
            if (IconCache.TryGetValue(cacheKey, out cached))
                return cached;

            string resource = "RobotDebugStation.Assets.Icons." + key + ".png";
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (stream == null)
                    return null;
                using (Image source = Image.FromStream(stream))
                {
                    Bitmap bitmap = new Bitmap(size, size);
                    using (Graphics graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.Transparent);
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        graphics.SmoothingMode = SmoothingMode.HighQuality;
                        graphics.DrawImage(source, new Rectangle(0, 0, size, size));
                    }
                    IconCache[cacheKey] = bitmap;
                    return bitmap;
                }
            }
        }
    }

    internal sealed class CuteButton : Button
    {
        private bool _hover;
        private bool _pressed;

        public int CornerRadius { get; set; }

        public CuteButton()
        {
            CornerRadius = 11;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = Enabled ? BackColor : UiTheme.Mix(BackColor, UiTheme.Surface, 0.35);
            if (_hover && Enabled)
                fill = UiTheme.Mix(fill, UiTheme.Accent, 0.78);
            if (_pressed && Enabled)
                fill = UiTheme.Mix(fill, Color.Black, 0.78);

            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            Color borderColor = FlatAppearance.BorderColor.IsEmpty
                ? UiTheme.BorderStrong
                : FlatAppearance.BorderColor;
            using (GraphicsPath path = RoundedRectangle(bounds, CornerRadius))
            using (SolidBrush background = new SolidBrush(fill))
            using (Pen border = new Pen(Focused ? UiTheme.Accent : borderColor, Focused ? 2f : 1f))
            {
                graphics.FillPath(background, path);
                graphics.DrawPath(border, path);
            }

            const TextFormatFlags flags = TextFormatFlags.VerticalCenter |
                                          TextFormatFlags.SingleLine |
                                          TextFormatFlags.EndEllipsis;
            Color textColor = Enabled ? ForeColor : UiTheme.TextDisabled;
            int imageWidth = Image == null ? 0 : 19;
            Size textSize = TextRenderer.MeasureText(Text ?? "", Font,
                new Size(int.MaxValue, Height), TextFormatFlags.SingleLine);
            int gap = imageWidth > 0 && !string.IsNullOrEmpty(Text) ? 7 : 0;
            int totalWidth = imageWidth + gap + textSize.Width;
            if (totalWidth > Width - 8)
            {
                imageWidth = 0;
                gap = 0;
                totalWidth = textSize.Width;
            }
            int startX = Math.Max(4, (Width - totalWidth) / 2);
            if (Image != null)
            {
                int imageY = Math.Max(1, (Height - 19) / 2);
                graphics.DrawImage(Image, new Rectangle(startX, imageY, 19, 19));
                startX += imageWidth + gap;
            }
            if (!string.IsNullOrEmpty(Text))
            {
                Rectangle textRect = new Rectangle(startX, 0, Math.Max(1, Width - startX - 4), Height);
                TextRenderer.DrawText(graphics, Text, Font, textRect, textColor, flags);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            int diameter = Math.Max(2, radius * 2);
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class CuteHeaderPanel : Panel
    {
        public CuteHeaderPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (LinearGradientBrush brush = new LinearGradientBrush(
                ClientRectangle, UiTheme.HeaderGradientStart, UiTheme.HeaderGradientEnd, 0f))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(20, UiTheme.CandyPink)))
                e.Graphics.FillEllipse(glow, Width - 310, -90, 360, 210);
            using (SolidBrush cyan = new SolidBrush(Color.FromArgb(14, UiTheme.Accent)))
                e.Graphics.FillEllipse(cyan, Width - 175, 35, 230, 150);
        }
    }
}
