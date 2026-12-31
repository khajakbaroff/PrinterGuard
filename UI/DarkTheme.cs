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
        public static readonly Color BgWindow = Color.FromArgb(11, 17, 32);       // #0B1120
        public static readonly Color BgSidebar = Color.FromArgb(15, 23, 42);      // #0F172A
        public static readonly Color BgCard = Color.FromArgb(22, 32, 50);         // #162032
        public static readonly Color BgCardHover = Color.FromArgb(30, 41, 59);    // #1E293B
        public static readonly Color BgInput = Color.FromArgb(15, 23, 42);        // #0F172A
        public static readonly Color BorderSubtle = Color.FromArgb(38, 53, 77);   // #26354D
        public static readonly Color BorderStrong = Color.FromArgb(51, 65, 85);   // #334155

        public static readonly Color TextPrimary = Color.FromArgb(241, 245, 249); // #F1F5F9
        public static readonly Color TextSecondary = Color.FromArgb(148, 163, 184); // #94A3B8
        public static readonly Color TextMuted = Color.FromArgb(100, 116, 139);   // #64748B

        public static readonly Color Accent = Color.FromArgb(14, 165, 233);       // #0EA5E9
        public static readonly Color AccentHover = Color.FromArgb(56, 189, 248);  // #38BDF8
        public static readonly Color AccentSoft = Color.FromArgb(20, 56, 86);

        public static readonly Color Success = Color.FromArgb(16, 185, 129);      // #10B981
        public static readonly Color SuccessDark = Color.FromArgb(6, 78, 59);
        public static readonly Color Warning = Color.FromArgb(245, 158, 11);      // #F59E0B
        public static readonly Color WarningDark = Color.FromArgb(120, 53, 15);
        public static readonly Color Danger = Color.FromArgb(239, 68, 68);        // #EF4444
        public static readonly Color DangerDark = Color.FromArgb(127, 29, 29);

        public static readonly Font FontTitle = new Font("Segoe UI", 15f, FontStyle.Bold);
        public static readonly Font FontHeading = new Font("Segoe UI", 11.5f, FontStyle.Bold);
        public static readonly Font FontSubheading = new Font("Segoe UI", 10f, FontStyle.Bold);
        public static readonly Font FontBody = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        public static readonly Font FontSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        public static readonly Font FontMono = new Font("Consolas", 9f, FontStyle.Regular);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static void ApplyDarkTitleBar(Form form)
        {
            try
            {
                int useImmersiveDarkMode = 1;
                // Attribute 20 works on Windows 10 20H1+ and Windows 11; 19 on older Win10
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

                // Paper top
                using (var br = new SolidBrush(Color.FromArgb(226, 232, 240)))
                    g.FillRectangle(br, 8, 3, 16, 8);

                // Printer body
                using (var bodyPath = RoundedRect(new Rectangle(3, 10, 26, 13), 4))
                using (var br = new SolidBrush(Color.FromArgb(51, 65, 85)))
                using (var pen = new Pen(Color.FromArgb(148, 163, 184), 1.4f))
                {
                    g.FillPath(br, bodyPath);
                    g.DrawPath(pen, bodyPath);
                }

                // Output paper bottom
                using (var br = new SolidBrush(Color.FromArgb(241, 245, 249)))
                    g.FillRectangle(br, 8, 20, 16, 8);
                using (var pen = new Pen(Color.FromArgb(100, 116, 139), 1.2f))
                {
                    g.DrawLine(pen, 11, 23, 21, 23);
                    g.DrawLine(pen, 11, 26, 18, 26);
                }

                // Status dot bottom-right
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
            grid.RowTemplate.Height = 32;

            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeight = 34;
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
            grid.DefaultCellStyle.SelectionForeColor = Color.White;

            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(19, 28, 45);
        }
    }
}
