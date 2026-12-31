using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PrinterGuard.UI
{
    public class DarkCardPanel : Panel
    {
        public int CornerRadius { get; set; }
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }

        public DarkCardPanel()
        {
            CornerRadius = 10;
            FillColor = DarkTheme.BgCard;
            BorderColor = DarkTheme.BorderSubtle;
            DoubleBuffered = true;
            BackColor = Color.Transparent;
            Padding = new Padding(14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = DarkTheme.RoundedRect(rect, CornerRadius))
            using (var brush = new SolidBrush(FillColor))
            using (var pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    public class ModernButton : Button
    {
        public Color NormalColor { get; set; }
        public Color HoverColor { get; set; }
        public Color BorderColor { get; set; }
        public int CornerRadius { get; set; }

        private bool _hovered;

        public ModernButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            NormalColor = DarkTheme.Accent;
            HoverColor = DarkTheme.AccentHover;
            BorderColor = Color.Transparent;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            CornerRadius = 7;
            Height = 36;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color parentBg = Parent != null ? Parent.BackColor : DarkTheme.BgWindow;
            if (parentBg == Color.Transparent) parentBg = DarkTheme.BgCard;
            using (var clearBrush = new SolidBrush(parentBg))
                g.FillRectangle(clearBrush, ClientRectangle);

            Color fill = !Enabled ? Color.FromArgb(40, 52, 70) : (_hovered ? HoverColor : NormalColor);
            Color fg = !Enabled ? DarkTheme.TextMuted : ForeColor;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = DarkTheme.RoundedRect(rect, CornerRadius))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (BorderColor != Color.Transparent)
                {
                    using (var pen = new Pen(BorderColor, 1f))
                        g.DrawPath(pen, path);
                }
            }

            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    public class NavButton : Button
    {
        public bool IsActive { get; set; }
        private bool _hovered;

        public NavButton(string text)
        {
            Text = text;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Height = 42;
            Dock = DockStyle.Top;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(DarkTheme.BgSidebar);

            var rect = new Rectangle(8, 2, Width - 16, Height - 4);
            if (IsActive || _hovered)
            {
                Color bg = IsActive ? DarkTheme.AccentSoft : DarkTheme.BgCardHover;
                using (var path = DarkTheme.RoundedRect(rect, 7))
                using (var brush = new SolidBrush(bg))
                    g.FillPath(brush, path);
            }

            if (IsActive)
            {
                using (var bar = new SolidBrush(DarkTheme.Accent))
                    g.FillRectangle(bar, 8, 9, 4, Height - 18);
            }

            Color fg = IsActive ? DarkTheme.AccentHover : (_hovered ? DarkTheme.TextPrimary : DarkTheme.TextSecondary);
            var textRect = new Rectangle(24, 0, Width - 32, Height);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textRect,
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    public class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? DarkTheme.TextPrimary : DarkTheme.TextMuted;
            base.OnRenderItemText(e);
        }
    }

    public class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return DarkTheme.BgCard; } }
        public override Color MenuBorder { get { return DarkTheme.BorderStrong; } }
        public override Color MenuItemBorder { get { return DarkTheme.Accent; } }
        public override Color MenuItemSelected { get { return DarkTheme.AccentSoft; } }
        public override Color ImageMarginGradientBegin { get { return DarkTheme.BgSidebar; } }
        public override Color ImageMarginGradientMiddle { get { return DarkTheme.BgSidebar; } }
        public override Color ImageMarginGradientEnd { get { return DarkTheme.BgSidebar; } }
        public override Color SeparatorDark { get { return DarkTheme.BorderSubtle; } }
        public override Color SeparatorLight { get { return DarkTheme.BorderSubtle; } }
    }
}
