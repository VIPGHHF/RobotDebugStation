using System;
using System.Drawing;
using System.Windows.Forms;

namespace RobotDebugStation
{
    internal sealed class DarkTabControl : TabControl
    {
        public DarkTabControl()
        {
            DrawMode = TabDrawMode.OwnerDrawFixed;
            ItemSize = new Size(108, 30);
            SizeMode = TabSizeMode.Fixed;
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            Rectangle tab = GetTabRect(e.Index);
            bool selected = SelectedIndex == e.Index;
            Color back = selected ? UiTheme.SurfaceRaised : UiTheme.HeaderBackground;
            Color text = selected ? UiTheme.TextPrimary : UiTheme.TextMuted;
            using (SolidBrush fill = new SolidBrush(back))
                e.Graphics.FillRectangle(fill, tab);
            if (selected)
            {
                using (SolidBrush accent = new SolidBrush(UiTheme.Accent))
                    e.Graphics.FillRectangle(accent, tab.Left + 10, tab.Bottom - 3, tab.Width - 20, 2);
            }
            string iconKey = TabPages[e.Index].Tag as string;
            Rectangle textRect = tab;
            if (!string.IsNullOrWhiteSpace(iconKey))
            {
                Image icon = UiKit.Icon(iconKey, 18);
                if (icon != null)
                {
                    Rectangle iconRect = new Rectangle(tab.Left + 20, tab.Top + (tab.Height - 18) / 2, 18, 18);
                    e.Graphics.DrawImage(icon, iconRect);
                    textRect = new Rectangle(tab.Left + 43, tab.Top, tab.Width - 49, tab.Height);
                }
            }
            using (Font font = UiTheme.BodySemiboldFont)
                TextRenderer.DrawText(e.Graphics, TabPages[e.Index].Text, font,
                    textRect, text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
