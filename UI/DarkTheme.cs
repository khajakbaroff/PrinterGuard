using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PrinterGuard.Models;

namespace PrinterGuard.UI
{
    public static class DarkTheme
    {
        public static bool IsLight { get; private set; }

        public static Color BgWindow { get; private set; }
        public static Color BgSidebar { get; private set; }
        public static Color BgCard { get; private set; }
        public static Color BgCardAlt { get; private set; }
        public static Color BgCardHover { get; private set; }
        public static Color BgInput { get; private set; }
        public static Color BorderSubtle { get; private set; }
        public static Color BorderStrong { get; private set; }

        public static Color TextPrimary { get; private set; }
        public static Color TextSecondary { get; private set; }
        public static Color TextMuted { get; private set; }

        public static Color Accent { get; private set; }
        public static Color AccentHover { get; private set; }
        public static Color AccentSoft { get; private set; }
        public static Color AccentText { get; private set; }

        public static Color Success { get; private set; }
        public static Color SuccessDark { get; private set; }
        public static Color Warning { get; private set; }
        public static Color WarningDark { get; private set; }
        public static Color Danger { get; private set; }
        public static Color DangerDark { get; private set; }

        public static readonly Font FontTitle = new Font("Segoe UI", 14.5f, FontStyle.Bold);
        public static readonly Font FontHeading = new Font("Segoe UI", 11.5f, FontStyle.Bold);
        public static readonly Font FontSubheading = new Font("Segoe UI", 10f, FontStyle.Bold);
        public static readonly Font FontBody = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        public static readonly Font FontSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        public static readonly Font FontMono = new Font("Consolas", 9f, FontStyle.Regular);

        static DarkTheme()
        {
            SetLightMode(false);
        }

        public static void SetLightMode(bool light)
        {
            IsLight = light;
            if (!light)
            {
                BgWindow = Color.FromArgb(11, 17, 32);       // #0B1120
                BgSidebar = Color.FromArgb(15, 23, 42);      // #0F172A
                BgCard = Color.FromArgb(22, 32, 50);         // #162032
                BgCardAlt = Color.FromArgb(19, 28, 45);
                BgCardHover = Color.FromArgb(30, 41, 59);    // #1E293B
                BgInput = Color.FromArgb(15, 23, 42);
                BorderSubtle = Color.FromArgb(38, 53, 77);
                BorderStrong = Color.FromArgb(51, 65, 85);

                TextPrimary = Color.FromArgb(241, 245, 249);
                TextSecondary = Color.FromArgb(148, 163, 184);
                TextMuted = Color.FromArgb(100, 116, 139);

                Accent = Color.FromArgb(14, 165, 233);
                AccentHover = Color.FromArgb(56, 189, 248);
                AccentSoft = Color.FromArgb(20, 56, 86);
                AccentText = Color.FromArgb(56, 189, 248);

                Success = Color.FromArgb(16, 185, 129);
                SuccessDark = Color.FromArgb(6, 78, 59);
                Warning = Color.FromArgb(245, 158, 11);
                WarningDark = Color.FromArgb(120, 53, 15);
                Danger = Color.FromArgb(239, 68, 68);
                DangerDark = Color.FromArgb(127, 29, 29);
            }
            else
            {
                BgWindow = Color.FromArgb(241, 245, 249);    // #F1F5F9
                BgSidebar = Color.FromArgb(255, 255, 255);   // #FFFFFF
                BgCard = Color.FromArgb(255, 255, 255);      // #FFFFFF
                BgCardAlt = Color.FromArgb(248, 250, 252);
                BgCardHover = Color.FromArgb(226, 232, 240);
                BgInput = Color.FromArgb(248, 250, 252);
                BorderSubtle = Color.FromArgb(226, 232, 240);
                BorderStrong = Color.FromArgb(203, 213, 225);

                TextPrimary = Color.FromArgb(15, 23, 42);
                TextSecondary = Color.FromArgb(71, 85, 105);
                TextMuted = Color.FromArgb(100, 116, 139);

                Accent = Color.FromArgb(2, 132, 199);
                AccentHover = Color.FromArgb(14, 165, 233);
                AccentSoft = Color.FromArgb(224, 242, 254);
                AccentText = Color.FromArgb(3, 105, 161);

                Success = Color.FromArgb(5, 150, 105);
                SuccessDark = Color.FromArgb(5, 150, 105);
                Warning = Color.FromArgb(217, 119, 6);
                WarningDark = Color.FromArgb(217, 119, 6);
                Danger = Color.FromArgb(220, 38, 38);
                DangerDark = Color.FromArgb(220, 38, 38);
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static void ApplyDarkTitleBar(Form form)
        {
            try
            {
                int useImmersiveDarkMode = IsLight ? 0 : 1;
                if (DwmSetWindowAttribute(form.Handle, 20, ref useImmersiveDarkMode, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(form.Handle, 19, ref useImmersiveDarkMode, sizeof(int));
                }
            }
            catch
            {
            }
        }

        public static Color SeverityColor(HealthSeverity severity)
        {
            switch (severity)
            {
                case HealthSeverity.Ok: return Success;
                case HealthSeverity.Warning: return Warning;
                default: return Danger;
            }
        }

        public static Icon CreateStatusPrinterIcon(HealthSeverity severity)
        {
            Color badge = SeverityColor(severity);
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var br = new SolidBrush(Color.FromArgb(226, 232, 240)))
                    g.FillRectangle(br, 8, 3, 16, 8);

                using (var bodyPath = RoundedRect(new Rectangle(3, 10, 26, 13), 4))
                using (var br = new SolidBrush(Color.FromArgb(51, 65, 85)))
                using (var pen = new Pen(Color.FromArgb(148, 163, 184), 1.4f))
                {
                    g.FillPath(br, bodyPath);
                    g.DrawPath(pen, bodyPath);
                }

                using (var br = new SolidBrush(Color.FromArgb(241, 245, 249)))
                    g.FillRectangle(br, 8, 20, 16, 8);
                using (var pen = new Pen(Color.FromArgb(100, 116, 139), 1.2f))
                {
                    g.DrawLine(pen, 11, 23, 21, 23);
                    g.DrawLine(pen, 11, 26, 18, 26);
                }

                using (var outline = new SolidBrush(Color.FromArgb(11, 17, 32)))
                    g.FillEllipse(outline, 19, 18, 13, 13);
                using (var dot = new SolidBrush(badge))
                    g.FillEllipse(dot, 21, 20, 9, 9);

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void StyleDataGrid(DataGridView grid)
        {
            grid.BackgroundColor = BgCard;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = BorderSubtle;
            grid.EnableHeadersVisualStyles = false;
            grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.ReadOnly = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.RowTemplate.Height = 31;

            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeight = 33;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersDefaultCellStyle.BackColor = BgSidebar;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = BgSidebar;

            grid.DefaultCellStyle.BackColor = BgCard;
            grid.DefaultCellStyle.ForeColor = TextPrimary;
            grid.DefaultCellStyle.Font = FontBody;
            grid.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            grid.DefaultCellStyle.SelectionBackColor = AccentSoft;
            grid.DefaultCellStyle.SelectionForeColor = IsLight ? TextPrimary : Color.White;

            grid.AlternatingRowsDefaultCellStyle.BackColor = BgCardAlt;
        }
    }
}
