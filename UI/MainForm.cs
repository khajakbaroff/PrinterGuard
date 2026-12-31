using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using PrinterGuard.Models;
using PrinterGuard.Services;

namespace PrinterGuard.UI
{
    public class MainForm : Form
    {
        private readonly StorageService _storage;
        private readonly PrinterMonitorService _monitor;
        private readonly PrinterFixService _fixer;
        private readonly EpsonCleaningService _cleaner;

        private readonly Timer _pollTimer;
        private bool _isPolling;
        private bool _allowExit;
        private bool _startMinimized;
        private bool _shownTrayHint;

        private MonitorSnapshot _lastSnapshot;
        private string _selectedPrinterName;
        private HealthSeverity _lastNotifiedSeverity = HealthSeverity.Ok;
        private string _lastNotifiedSummary = "";
        private DateTime _lastAutoFixAttemptUtc = DateTime.MinValue;

        // Tray & Icons
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private Icon _iconOk;
        private Icon _iconWarn;
        private Icon _iconError;

        // Shell Layout
        private Panel _sidebar;
        private Panel _contentHost;
        private Label _lblPageTitle;
        private ComboBox _cmbPrinters;
        private ModernButton _btnRefreshTop;
        private Label _lblAdminBadge;
        private Label _lblSidebarSpooler;
        private Label _lblStatusBanner;
        private Panel _statusBannerPanel;

        private NavButton _navDashboard;
        private NavButton _navQueue;
        private NavButton _navCleaning;
        private NavButton _navDiagnostics;
        private NavButton _navSettings;

        // Pages
        private Panel _pageDashboard;
        private Panel _pageQueue;
        private Panel _pageCleaning;
        private Panel _pageDiagnostics;
        private Panel _pageSettings;

        // Dashboard controls
        private Panel _heroDot;
        private Label _lblHeroPrinter;
        private Label _lblHeroStatus;
        private Label _lblHeroDetail;
        private Label _lblHeroAdvice;
        private Label _lblHeroMeta;
        private ModernButton _btnHeroSmartFix;
        private Label _lblKpiSpooler;
        private Label _lblKpiJobs;
        private Label _lblKpiLastActivity;
        private Label _lblKpiAntiClog;

        // Queue controls
        private DataGridView _gridQueue;
        private Label _lblQueueSummary;

        // Cleaning controls
        private Label _lblCleanPrinterHint;
        private Label _lblCleanScheduleStatus;

        // Diagnostics & Log controls
        private TextBox _txtDiagnostics;
        private DataGridView _gridLogs;

        // Settings controls
        private CheckBox _chkAutoFixOffline;
        private CheckBox _chkAutoFixSpooler;
        private CheckBox _chkAutoFixStuck;
        private NumericUpDown _numStuckMinutes;
        private CheckBox _chkAntiClogEnable;
        private NumericUpDown _numAntiClogDays;
        private CheckBox _chkAntiClogAutoPrint;
        private NumericUpDown _numPollSeconds;
        private CheckBox _chkNotifications;
        private CheckBox _chkMinimizeOnClose;
        private Label _lblTaskSchedulerStatus;
        private ModernButton _btnToggleAutoStart;

        public MainForm(StorageService storage, bool startMinimized)
        {
            _storage = storage;
            _startMinimized = startMinimized;
            _monitor = new PrinterMonitorService(_storage);
            _fixer = new PrinterFixService(_storage);
            _cleaner = new EpsonCleaningService(_storage);

            _selectedPrinterName = _storage.Settings.PrimaryPrinterName;

            Text = "PrinterGuard — Printer Nazorati va Chistka";
            Size = new Size(1020, 680);
            MinimumSize = new Size(880, 600);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = DarkTheme.BgWindow;
            ForeColor = DarkTheme.TextPrimary;
            Font = DarkTheme.FontBody;
            DoubleBuffered = true;

            _iconOk = DarkTheme.CreateStatusPrinterIcon(HealthSeverity.Ok);
            _iconWarn = DarkTheme.CreateStatusPrinterIcon(HealthSeverity.Warning);
            _iconError = DarkTheme.CreateStatusPrinterIcon(HealthSeverity.Error);
            Icon = _iconOk;

            BuildTrayIcon();
            BuildShell();
            BuildDashboardPage();
            BuildQueuePage();
            BuildCleaningPage();
            BuildDiagnosticsPage();
            BuildSettingsPage();

            SwitchPage(_pageDashboard, _navDashboard, "Holat paneli");

            _storage.LogAdded += OnLogAdded;

            _pollTimer = new Timer();
            _pollTimer.Interval = Math.Max(2000, _storage.Settings.PollIntervalSeconds * 1000);
            _pollTimer.Tick += (s, e) => TriggerPollAsync(false);

            Load += (s, e) =>
            {
                DarkTheme.ApplyDarkTitleBar(this);
                RefreshSettingsUI();
                RefreshLogsGrid();
                _storage.AddLog(LogLevel.Info, "Ilova", "-", "PrinterGuard ishga tushdi (" + (WinSpoolInterop.IsAdministrator() ? "Admin rejimi" : "Standart rejim") + ").");
                TriggerPollAsync(false);
                _pollTimer.Start();

                if (_startMinimized)
                {
                    BeginInvoke(new Action(() =>
                    {
                        Hide();
                        ShowInTaskbar = false;
                    }));
                }
            };

            FormClosing += OnFormClosing;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        private void BuildTrayIcon()
        {
            _trayMenu = new ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                BackColor = DarkTheme.BgCard,
                ForeColor = DarkTheme.TextPrimary
            };

            var itemOpen = new ToolStripMenuItem("Oynani ochish", null, (s, e) => RestoreFromTray());
            itemOpen.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            var itemFix = new ToolStripMenuItem("Tezkor Tuzatish (Smart Fix)", null, (s, e) => RunSmartFixAsync());
            var itemClean = new ToolStripMenuItem("Epson Golovka Chistkasi", null, (s, e) => RunHeadCleaningAsync(false));
            var itemNozzle = new ToolStripMenuItem("Dyuza Tekshirish (Test)", null, (s, e) => RunPrintPageAsync(CleaningPageMode.NozzleCheck));
            var itemCmyk = new ToolStripMenuItem("Yengil CMYK Profilaktika", null, (s, e) => RunPrintPageAsync(CleaningPageMode.LightAntiClog));
            var itemSpooler = new ToolStripMenuItem("Spoolerni qayta ishga tushirish", null, (s, e) => RunHardResetSpoolerAsync());
            var itemExit = new ToolStripMenuItem("To'liq chiqish", null, (s, e) => ExitApplication());

            _trayMenu.Items.Add(itemOpen);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(itemFix);
            _trayMenu.Items.Add(itemClean);
            _trayMenu.Items.Add(itemNozzle);
            _trayMenu.Items.Add(itemCmyk);
            _trayMenu.Items.Add(itemSpooler);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(itemExit);

            _trayIcon = new NotifyIcon
            {
                Icon = _iconOk,
                Text = "PrinterGuard — Nazorat faol",
                ContextMenuStrip = _trayMenu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
            _trayIcon.BalloonTipClicked += (s, e) => RestoreFromTray();
        }

        private void BuildShell()
        {
            // Left Sidebar
            _sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 220,
                BackColor = DarkTheme.BgSidebar,
                Padding = new Padding(0, 0, 1, 0)
            };
            _sidebar.Paint += (s, e) =>
            {
                using (var pen = new Pen(DarkTheme.BorderSubtle, 1))
                    e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
            };

            // Brand header
            var brandPanel = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = DarkTheme.BgSidebar, Padding = new Padding(18, 16, 12, 8) };
            var lblBrand = new Label
            {
                Text = "PrinterGuard",
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(16, 14),
                AutoSize = true
            };
            var lblSub = new Label
            {
                Text = "Epson & Universal Nazorat",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(17, 42),
                AutoSize = true
            };
            bool isAdmin = WinSpoolInterop.IsAdministrator();
            _lblAdminBadge = new Label
            {
                Text = isAdmin ? "ADMIN REJIM" : "STANDART REJIM",
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = isAdmin ? DarkTheme.Success : DarkTheme.Warning,
                Location = new Point(17, 62),
                AutoSize = true
            };
            brandPanel.Controls.AddRange(new Control[] { lblBrand, lblSub, _lblAdminBadge });

            // Nav container
            var navPanel = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgSidebar, Padding = new Padding(0, 10, 0, 10) };
            _navSettings = new NavButton("Sozlamalar");
            _navDiagnostics = new NavButton("Diagnostika & Tarix");
            _navCleaning = new NavButton("Chistka va Profilaktika");
            _navQueue = new NavButton("Navbat (Queue)");
            _navDashboard = new NavButton("Holat paneli");

            _navDashboard.Click += (s, e) => SwitchPage(_pageDashboard, _navDashboard, "Holat paneli");
            _navQueue.Click += (s, e) => SwitchPage(_pageQueue, _navQueue, "Navbat boshqaruvi");
            _navCleaning.Click += (s, e) => SwitchPage(_pageCleaning, _navCleaning, "Chistka va Profilaktika");
            _navDiagnostics.Click += (s, e) => { SwitchPage(_pageDiagnostics, _navDiagnostics, "Diagnostika va Tarix"); RefreshLogsGrid(); };
            _navSettings.Click += (s, e) => { SwitchPage(_pageSettings, _navSettings, "Sozlamalar"); RefreshSettingsUI(); };

            // DockStyle.Top adds in reverse order
            navPanel.Controls.Add(_navSettings);
            navPanel.Controls.Add(_navDiagnostics);
            navPanel.Controls.Add(_navCleaning);
            navPanel.Controls.Add(_navQueue);
            navPanel.Controls.Add(_navDashboard);

            // Bottom sidebar info
            var sideFooter = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = DarkTheme.BgSidebar, Padding = new Padding(16, 8, 12, 8) };
            _lblSidebarSpooler = new Label
            {
                Text = "Spooler: tekshirilmoqda...",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(16, 10),
                AutoSize = true
            };
            var lblTrayHint = new Label
            {
                Text = "Fonda doimiy nazorat faol",
                Font = new Font("Segoe UI", 8f),
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(16, 30),
                AutoSize = true
            };
            sideFooter.Controls.AddRange(new Control[] { _lblSidebarSpooler, lblTrayHint });

            _sidebar.Controls.Add(navPanel);
            _sidebar.Controls.Add(brandPanel);
            _sidebar.Controls.Add(sideFooter);

            // Right Container
            var rightShell = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };

            // Top Bar
            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(22, 12, 22, 10)
            };
            topBar.Paint += (s, e) =>
            {
                using (var pen = new Pen(DarkTheme.BorderSubtle, 1))
                    e.Graphics.DrawLine(pen, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            _lblPageTitle = new Label
            {
                Text = "Holat paneli",
                Font = DarkTheme.FontTitle,
                ForeColor = DarkTheme.TextPrimary,
                Dock = DockStyle.Left,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var topRight = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 2, 0, 0)
            };

            var lblSel = new Label
            {
                Text = "Printer:",
                ForeColor = DarkTheme.TextSecondary,
                Font = DarkTheme.FontBody,
                AutoSize = true,
                Margin = new Padding(0, 8, 6, 0)
            };

            _cmbPrinters = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 240,
                BackColor = DarkTheme.BgCard,
                ForeColor = DarkTheme.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Font = DarkTheme.FontBody,
                Margin = new Padding(0, 4, 10, 0)
            };
            _cmbPrinters.SelectedIndexChanged += (s, e) =>
            {
                if (_cmbPrinters.SelectedItem != null)
                {
                    _selectedPrinterName = _cmbPrinters.SelectedItem.ToString();
                    _storage.Settings.PrimaryPrinterName = _selectedPrinterName;
                    _storage.SaveSettings();
                    RenderSnapshotToUI();
                }
            };

            _btnRefreshTop = new ModernButton
            {
                Text = "Yangilash",
                Width = 96,
                Height = 32,
                NormalColor = DarkTheme.BgCard,
                HoverColor = DarkTheme.BgCardHover,
                BorderColor = DarkTheme.BorderStrong,
                ForeColor = DarkTheme.TextPrimary,
                Margin = new Padding(0, 2, 0, 0)
            };
            _btnRefreshTop.Click += (s, e) => TriggerPollAsync(true);

            topRight.Controls.AddRange(new Control[] { lblSel, _cmbPrinters, _btnRefreshTop });
            topBar.Controls.Add(topRight);
            topBar.Controls.Add(_lblPageTitle);

            // Bottom status banner
            _statusBannerPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                BackColor = DarkTheme.BgSidebar,
                Padding = new Padding(20, 0, 20, 0)
            };
            _statusBannerPanel.Paint += (s, e) =>
            {
                using (var pen = new Pen(DarkTheme.BorderSubtle, 1))
                    e.Graphics.DrawLine(pen, 0, 0, _statusBannerPanel.Width, 0);
            };
            _lblStatusBanner = new Label
            {
                Text = "Tayyor. Printerlar holati kuzatilmoqda...",
                ForeColor = DarkTheme.TextSecondary,
                Font = DarkTheme.FontSmall,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _statusBannerPanel.Controls.Add(_lblStatusBanner);

            // Content Host
            _contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(20, 16, 20, 16)
            };

            rightShell.Controls.Add(_contentHost);
            rightShell.Controls.Add(topBar);
            rightShell.Controls.Add(_statusBannerPanel);

            Controls.Add(rightShell);
            Controls.Add(_sidebar);
        }

        private void BuildDashboardPage()
        {
            _pageDashboard = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow, AutoScroll = true };

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(0, 0, 4, 16)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // 1. Hero Status Card
            var heroCard = new DarkCardPanel { Size = new Size(750, 188), Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 14) };

            _heroDot = new Panel { Size = new Size(16, 16), Location = new Point(20, 24), BackColor = Color.Transparent };
            _heroDot.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Color c = _heroDot.Tag is Color ? (Color)_heroDot.Tag : DarkTheme.Success;
                using (var br = new SolidBrush(c))
                    e.Graphics.FillEllipse(br, 1, 1, 13, 13);
            };
            _heroDot.Tag = DarkTheme.Success;

            _lblHeroPrinter = new Label
            {
                Text = "Printer izlanmoqda...",
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(44, 17),
                AutoSize = true
            };

            _lblHeroStatus = new Label
            {
                Text = "Tekshirilmoqda...",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = DarkTheme.Success,
                Location = new Point(44, 48),
                AutoSize = true
            };

            _lblHeroDetail = new Label
            {
                Text = "",
                Font = DarkTheme.FontBody,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(20, 80),
                Size = new Size(520, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _lblHeroAdvice = new Label
            {
                Text = "",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.AccentHover,
                Location = new Point(20, 124),
                Size = new Size(700, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _lblHeroMeta = new Label
            {
                Text = "Port: -  |  Drayver: -",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(20, 154),
                Size = new Size(700, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _btnHeroSmartFix = new ModernButton
            {
                Text = "1 Tugmada Tuzatish",
                Size = new Size(185, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(heroCard.Width - 205, 22),
                NormalColor = DarkTheme.Accent,
                HoverColor = DarkTheme.AccentHover
            };
            _btnHeroSmartFix.Click += (s, e) => RunSmartFixAsync();

            heroCard.Controls.AddRange(new Control[]
            {
                _heroDot, _lblHeroPrinter, _lblHeroStatus, _lblHeroDetail, _lblHeroAdvice, _lblHeroMeta, _btnHeroSmartFix
            });

            // 2. KPI Metrics Row (4 cards)
            var kpiGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 96,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 14),
                BackColor = DarkTheme.BgWindow
            };
            for (int i = 0; i < 4; i++) kpiGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            kpiGrid.Controls.Add(CreateKpiCard("Print Spooler", out _lblKpiSpooler, new Padding(0, 0, 10, 0)), 0, 0);
            kpiGrid.Controls.Add(CreateKpiCard("Navbatdagi hujjatlar", out _lblKpiJobs, new Padding(0, 0, 10, 0)), 1, 0);
            kpiGrid.Controls.Add(CreateKpiCard("Oxirgi chop / chistka", out _lblKpiLastActivity, new Padding(0, 0, 10, 0)), 2, 0);
            kpiGrid.Controls.Add(CreateKpiCard("Siyoh profilaktikasi", out _lblKpiAntiClog, new Padding(0)), 3, 0);

            // 3. Quick Actions Card
            var quickCard = new DarkCardPanel { Size = new Size(750, 158), Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 14) };
            var lblQuickTitle = new Label
            {
                Text = "Tezkor Amallar",
                Font = DarkTheme.FontHeading,
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(18, 14),
                AutoSize = true
            };
            var lblQuickSub = new Label
            {
                Text = "Eng ko'p ishlatiladigan chistka, test va tuzatish tugmalari",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(18, 38),
                AutoSize = true
            };

            var flowQuick = new FlowLayoutPanel
            {
                Location = new Point(18, 68),
                Size = new Size(710, 74),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                WrapContents = true
            };

            var bClean = MakeActionButton("Golovka Chistkasi", DarkTheme.Accent, DarkTheme.AccentHover, 155);
            bClean.Click += (s, e) => RunHeadCleaningAsync(false);

            var bNozzle = MakeActionButton("Dyuza Testi", Color.FromArgb(15, 118, 110), Color.FromArgb(20, 184, 166), 130);
            bNozzle.Click += (s, e) => RunPrintPageAsync(CleaningPageMode.NozzleCheck);

            var bCmyk = MakeActionButton("CMYK Profilaktika", Color.FromArgb(79, 70, 229), Color.FromArgb(99, 102, 241), 155);
            bCmyk.Click += (s, e) => RunPrintPageAsync(CleaningPageMode.LightAntiClog);

            var bPurge = MakeActionButton("Navbatni Tozalash", DarkTheme.BgCardHover, DarkTheme.BorderStrong, 150);
            bPurge.BorderColor = DarkTheme.BorderStrong;
            bPurge.Click += (s, e) => RunPurgeQueueAsync();

            var bSpooler = MakeActionButton("Spooler Restart", DarkTheme.DangerDark, DarkTheme.Danger, 140);
            bSpooler.Click += (s, e) => RunHardResetSpoolerAsync();

            flowQuick.Controls.AddRange(new Control[] { bClean, bNozzle, bCmyk, bPurge, bSpooler });
            quickCard.Controls.AddRange(new Control[] { lblQuickTitle, lblQuickSub, flowQuick });

            root.Controls.Add(heroCard, 0, 0);
            root.Controls.Add(kpiGrid, 0, 1);
            root.Controls.Add(quickCard, 0, 2);

            _pageDashboard.Controls.Add(root);
        }

        private DarkCardPanel CreateKpiCard(string title, out Label valueLabel, Padding margin)
        {
            var card = new DarkCardPanel { Dock = DockStyle.Fill, Margin = margin };
            var lblT = new Label
            {
                Text = title,
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(14, 14),
                AutoSize = true
            };
            valueLabel = new Label
            {
                Text = "-",
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(14, 40),
                Size = new Size(160, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            card.Controls.Add(lblT);
            card.Controls.Add(valueLabel);
            return card;
        }

        private void BuildQueuePage()
        {
            _pageQueue = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 48,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(0, 0, 0, 8)
            };

            var btnRef = MakeActionButton("Yangilash", DarkTheme.BgCard, DarkTheme.BgCardHover, 105);
            btnRef.BorderColor = DarkTheme.BorderStrong;
            btnRef.Click += (s, e) => TriggerPollAsync(true);

            var btnCancelSel = MakeActionButton("Tanlanganni o'chirish", DarkTheme.WarningDark, DarkTheme.Warning, 165);
            btnCancelSel.Click += (s, e) => RunCancelSelectedJobAsync();

            var btnPurgeAll = MakeActionButton("Barchasini tozalash", DarkTheme.BgCard, DarkTheme.BgCardHover, 155);
            btnPurgeAll.BorderColor = DarkTheme.BorderStrong;
            btnPurgeAll.Click += (s, e) => RunPurgeQueueAsync();

            var btnHardReset = MakeActionButton("Majburiy Tozalash (Spooler)", DarkTheme.DangerDark, DarkTheme.Danger, 210);
            btnHardReset.Click += (s, e) => RunHardResetSpoolerAsync();

            toolbar.Controls.AddRange(new Control[] { btnRef, btnCancelSel, btnPurgeAll, btnHardReset });

            _lblQueueSummary = new Label
            {
                Dock = DockStyle.Top,
                Height = 26,
                Text = "Navbatda hujjatlar yo'q.",
                ForeColor = DarkTheme.TextSecondary,
                Font = DarkTheme.FontSmall
            };

            var gridCard = new DarkCardPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            _gridQueue = new DataGridView { Dock = DockStyle.Fill };
            DarkTheme.StyleDataGrid(_gridQueue);
            _gridQueue.Columns.Add("JobId", "ID");
            _gridQueue.Columns.Add("Printer", "Printer");
            _gridQueue.Columns.Add("Document", "Hujjat nomi");
            _gridQueue.Columns.Add("Status", "Holati");
            _gridQueue.Columns.Add("Pages", "Sahifa");
            _gridQueue.Columns.Add("Time", "Yuborilgan vaqt");
            _gridQueue.Columns["JobId"].FillWeight = 45;
            _gridQueue.Columns["Printer"].FillWeight = 120;
            _gridQueue.Columns["Document"].FillWeight = 180;
            _gridQueue.Columns["Status"].FillWeight = 110;
            _gridQueue.Columns["Pages"].FillWeight = 65;
            _gridQueue.Columns["Time"].FillWeight = 95;

            gridCard.Controls.Add(_gridQueue);

            _pageQueue.Controls.Add(gridCard);
            _pageQueue.Controls.Add(_lblQueueSummary);
            _pageQueue.Controls.Add(toolbar);
        }

        private void BuildCleaningPage()
        {
            _pageCleaning = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow, AutoScroll = true };

            var headerCard = new DarkCardPanel { Dock = DockStyle.Top, Height = 78, Margin = new Padding(0, 0, 0, 12) };
            _lblCleanPrinterHint = new Label
            {
                Text = "Tanlangan printer: -",
                Font = DarkTheme.FontSubheading,
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(16, 14),
                AutoSize = true
            };
            _lblCleanScheduleStatus = new Label
            {
                Text = "Avto-profilaktika: tekshirilmoqda...",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(16, 42),
                AutoSize = true
            };
            headerCard.Controls.AddRange(new Control[] { _lblCleanPrinterHint, _lblCleanScheduleStatus });

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 4,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(0, 12, 0, 12)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            grid.Controls.Add(CreateCleanCard(
                "Epson Standart Golovka Chistkasi",
                "Epson ESC/P2 apparat buyrug'ini to'g'ridan-to'g'ri USB orqali yuboradi. Chop etishda oq chiziqlar yoki xiralik bo'lganda ishlating.",
                "Standart Chistka", DarkTheme.Accent, DarkTheme.AccentHover,
                () => RunHeadCleaningAsync(false), new Padding(0, 0, 10, 12)), 0, 0);

            grid.Controls.Add(CreateCleanCard(
                "Epson Kuchli Chistka (Power Clean)",
                "Uzoq vaqt ishlamagan va dyuzalari qattiq qotib qolgan Epson golovkasi uchun kuchaytirilgan chistka sikli. (Siyoh ko'proq sarflaydi)",
                "Kuchli Chistka", DarkTheme.WarningDark, DarkTheme.Warning,
                () => RunHeadCleaningAsync(true), new Padding(0, 0, 0, 12)), 1, 0);

            grid.Controls.Add(CreateCleanCard(
                "Epson Apparat Dyuza Testi",
                "Epson printerining ichki dyuza tekshirish naqshini USB/RAW orqali ishga tushiradi.",
                "Apparat Dyuza Testi", Color.FromArgb(15, 118, 110), Color.FromArgb(20, 184, 166),
                () => RunHardwareNozzleCheckAsync(), new Padding(0, 0, 10, 12)), 0, 1);

            grid.Controls.Add(CreateCleanCard(
                "Universal Dyuza Test Sahifasi",
                "Har qanday Windows printer va V4 drayverda 100% ishlaydigan aniq C/M/Y/K chiziqli dyuza testi.",
                "Test Sahifa Chop Etish", Color.FromArgb(15, 118, 110), Color.FromArgb(20, 184, 166),
                () => RunPrintPageAsync(CleaningPageMode.NozzleCheck), new Padding(0, 0, 0, 12)), 1, 1);

            grid.Controls.Add(CreateCleanCard(
                "Yengil CMYK Profilaktika",
                "Juda kam siyoh sarflab barcha 4 rang kanalini (Qora, Havorang, Pushti, Sariq) harakatga keltiradi. Haftasiga 1 marta tavsiya etiladi.",
                "Yengil Profilaktika", Color.FromArgb(79, 70, 229), Color.FromArgb(99, 102, 241),
                () => RunPrintPageAsync(CleaningPageMode.LightAntiClog), new Padding(0, 0, 10, 12)), 0, 2);

            grid.Controls.Add(CreateCleanCard(
                "Chuqur CMYK Tozalash Sahifasi",
                "To'liq to'yingan CMYK rang bloklarini chop etib, qotib qolgan siyoh yo'llarini haydab ochishga yordam beradi.",
                "Chuqur CMYK Sahifa", Color.FromArgb(126, 34, 206), Color.FromArgb(168, 85, 247),
                () => RunPrintPageAsync(CleaningPageMode.DeepCmykPurge), new Padding(0, 0, 0, 12)), 1, 2);

            grid.Controls.Add(CreateCleanCard(
                "Windows / Epson Drayver Sozlamalari",
                "Printer drayverining Printing Preferences (Service / Maintenance) oynasini darhol ochadi.",
                "Drayver Sozlamalari", DarkTheme.BgCardHover, DarkTheme.BorderStrong,
                () => RunOpenPreferences(), new Padding(0, 0, 10, 0)), 0, 3);

            grid.Controls.Add(CreateCleanCard(
                "Printer Xususiyatlari (Properties)",
                "Portlar, drayver versiyasi va Windows test sahifasi bo'limini ochadi.",
                "Xususiyatlarni Ochish", DarkTheme.BgCardHover, DarkTheme.BorderStrong,
                () => RunOpenProperties(), new Padding(0)), 1, 3);

            _pageCleaning.Controls.Add(grid);
            _pageCleaning.Controls.Add(headerCard);
        }

        private DarkCardPanel CreateCleanCard(string title, string desc, string btnText, Color normal, Color hover, Action onClick, Padding margin)
        {
            var card = new DarkCardPanel { Size = new Size(360, 148), Dock = DockStyle.Fill, Margin = margin };
            var lblT = new Label
            {
                Text = title,
                Font = DarkTheme.FontSubheading,
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(16, 14),
                AutoSize = true
            };
            var lblD = new Label
            {
                Text = desc,
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(16, 38),
                Size = new Size(320, 52),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var btn = new ModernButton
            {
                Text = btnText,
                NormalColor = normal,
                HoverColor = hover,
                BorderColor = normal == DarkTheme.BgCardHover ? DarkTheme.BorderStrong : Color.Transparent,
                Size = new Size(195, 34),
                Location = new Point(16, 98)
            };
            btn.Click += (s, e) => onClick();

            card.Controls.AddRange(new Control[] { lblT, lblD, btn });
            return card;
        }

        private void BuildDiagnosticsPage()
        {
            _pageDiagnostics = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = DarkTheme.BgWindow
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 52));

            // Top: Diagnostics + Epson Guide side by side
            var topGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = DarkTheme.BgWindow, Margin = new Padding(0) };
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

            var diagCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 6) };
            var diagHeader = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Color.Transparent };
            var lblDiag = new Label { Text = "Tizim va USB Diagnostikasi", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(0, 8), AutoSize = true };
            var btnRunDiag = new ModernButton { Text = "Diagnostika Qilish", Size = new Size(145, 30), Dock = DockStyle.Right, NormalColor = DarkTheme.Accent, HoverColor = DarkTheme.AccentHover };
            btnRunDiag.Click += (s, e) => RunDiagnosticsReport();
            diagHeader.Controls.Add(lblDiag);
            diagHeader.Controls.Add(btnRunDiag);

            _txtDiagnostics = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = DarkTheme.FontMono,
                Text = "'Diagnostika Qilish' tugmasini bosing — Print Spooler, USB port va Epson drayver holati tekshiriladi."
            };
            diagCard.Controls.Add(_txtDiagnostics);
            diagCard.Controls.Add(diagHeader);

            var guideCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
            var lblGuideTitle = new Label { Text = "Epson L3200 Tezkor Yo'riqnoma", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.AccentHover, Dock = DockStyle.Top, Height = 28 };
            var txtGuide = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = DarkTheme.BgCard,
                ForeColor = DarkTheme.TextSecondary,
                BorderStyle = BorderStyle.None,
                Font = DarkTheme.FontSmall,
                Text =
                    "• Oq chiziqlar / rang chiqmayapti:\r\n" +
                    "  1) Avval 'Dyuza Testi' chop eting.\r\n" +
                    "  2) 'Standart Golovka Chistkasi' qiling va 5 daqiqa kuting.\r\n" +
                    "  3) Ketma-ket 3 martadan ko'p chistka qilmang!\r\n\r\n" +
                    "• Hujjat qotib qoldi (Deleting...):\r\n" +
                    "  'Majburiy Tozalash (Spooler)' tugmasini bosing.\r\n\r\n" +
                    "• Epson 2 ta qizil chiroq navbatma-navbat yonsa:\r\n" +
                    "  Siyoh yostig'i (pampers / Waste Ink Pad) hisoblagichi to'lgan — servis reset kerak bo'ladi.\r\n\r\n" +
                    "• Siyoh qurishining oldini olish:\r\n" +
                    "  Har 5-7 kunda 'Yengil CMYK Profilaktika' chop eting."
            };
            guideCard.Controls.Add(txtGuide);
            guideCard.Controls.Add(lblGuideTitle);

            topGrid.Controls.Add(diagCard, 0, 0);
            topGrid.Controls.Add(guideCard, 1, 0);
            mainLayout.Controls.Add(topGrid, 0, 0);

            // Bottom: History Logs
            var logCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
            var logHeader = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.Transparent };
            var lblLogs = new Label { Text = "Hodisalar, Xatoliklar va Chistkalar Tarixi", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(0, 7), AutoSize = true };
            var btnClearLogs = new ModernButton { Text = "Tarixni Tozalash", Size = new Size(130, 28), Dock = DockStyle.Right, NormalColor = DarkTheme.BgCardHover, HoverColor = DarkTheme.DangerDark, BorderColor = DarkTheme.BorderStrong };
            btnClearLogs.Click += (s, e) =>
            {
                _storage.ClearLogs();
                RefreshLogsGrid();
                ShowBanner("Tarix tozalandi.", false);
            };
            logHeader.Controls.Add(lblLogs);
            logHeader.Controls.Add(btnClearLogs);

            _gridLogs = new DataGridView { Dock = DockStyle.Fill };
            DarkTheme.StyleDataGrid(_gridLogs);
            _gridLogs.Columns.Add("Time", "Vaqt");
            _gridLogs.Columns.Add("Level", "Daraja");
            _gridLogs.Columns.Add("Category", "Bo'lim");
            _gridLogs.Columns.Add("Printer", "Printer");
            _gridLogs.Columns.Add("Message", "Izoh");
            _gridLogs.Columns["Time"].FillWeight = 95;
            _gridLogs.Columns["Level"].FillWeight = 60;
            _gridLogs.Columns["Category"].FillWeight = 75;
            _gridLogs.Columns["Printer"].FillWeight = 110;
            _gridLogs.Columns["Message"].FillWeight = 240;

            logCard.Controls.Add(_gridLogs);
            logCard.Controls.Add(logHeader);
            mainLayout.Controls.Add(logCard, 0, 1);

            _pageDiagnostics.Controls.Add(mainLayout);
        }

        private void BuildSettingsPage()
        {
            _pageSettings = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow, AutoScroll = true };

            var container = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(0, 0, 0, 20)
            };

            // Card 1: Auto-fix (Hybrid)
            var cardAutoFix = new DarkCardPanel { Size = new Size(730, 178), Margin = new Padding(0, 0, 0, 12) };
            cardAutoFix.Controls.Add(new Label { Text = "Avto-tuzatish (Gibrid boshqaruv)", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 14), AutoSize = true });
            _chkAutoFixOffline = MakeCheck("Printer 'Offline' yoki 'Paused' holatga tushsa avtomatik tiklash", 18, 46);
            _chkAutoFixSpooler = MakeCheck("Print Spooler xizmati to'xtab qolsa avtomatik qayta ishga tushirish (Admin)", 18, 76);
            _chkAutoFixStuck = MakeCheck("Navbatda qotib qolgan / xatoli hujjatlarni avtomatik tozalash", 18, 106);

            var lblStuckMin = new Label { Text = "Qotib qolish chegarasi (daqiqa):", ForeColor = DarkTheme.TextSecondary, Location = new Point(38, 139), AutoSize = true };
            _numStuckMinutes = MakeNumeric(1, 60, 5, 240, 136);
            cardAutoFix.Controls.AddRange(new Control[] { _chkAutoFixOffline, _chkAutoFixSpooler, _chkAutoFixStuck, lblStuckMin, _numStuckMinutes });

            // Card 2: Anti-clog schedule
            var cardAntiClog = new DarkCardPanel { Size = new Size(730, 152), Margin = new Padding(0, 0, 0, 12) };
            cardAntiClog.Controls.Add(new Label { Text = "Siyoh Qurishiga Qarshi Profilaktika Jadvali (Epson)", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 14), AutoSize = true });
            _chkAntiClogEnable = MakeCheck("Oxirgi chop etish sanasini kuzatish va muddat o'tsa eslatma chiqarish", 18, 46);
            var lblDays = new Label { Text = "Profilaktika oralig'i (kun):", ForeColor = DarkTheme.TextSecondary, Location = new Point(38, 80), AutoSize = true };
            _numAntiClogDays = MakeNumeric(1, 30, 5, 210, 77);
            _chkAntiClogAutoPrint = MakeCheck("Muddat o'tganda printer tayyor bo'lgan zahoti avtomatik 'Yengil CMYK Profilaktika' chop etish", 18, 110);
            cardAntiClog.Controls.AddRange(new Control[] { _chkAntiClogEnable, lblDays, _numAntiClogDays, _chkAntiClogAutoPrint });

            // Card 3: General & Windows Task Scheduler (Admin Auto-start)
            var cardSystem = new DarkCardPanel { Size = new Size(730, 224), Margin = new Padding(0, 0, 0, 12) };
            cardSystem.Controls.Add(new Label { Text = "Umumiy Sozlamalar va Windows Avto-zapusk (Admin)", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 14), AutoSize = true });

            var lblPoll = new Label { Text = "Tekshirish oralig'i (soniya):", ForeColor = DarkTheme.TextSecondary, Location = new Point(18, 48), AutoSize = true };
            _numPollSeconds = MakeNumeric(2, 60, 5, 195, 45);
            _chkNotifications = MakeCheck("Windows bildirishnomalarini (notifications) ko'rsatish", 18, 78);
            _chkMinimizeOnClose = MakeCheck("Oyna yopilganda (X) dasturni o'chirmasdan soat yoniga (Tray) yashirish", 18, 106);

            _lblTaskSchedulerStatus = new Label
            {
                Text = "Task Scheduler (Admin avto-zapusk): tekshirilmoqda...",
                Font = DarkTheme.FontSubheading,
                ForeColor = DarkTheme.AccentHover,
                Location = new Point(18, 140),
                AutoSize = true
            };

            _btnToggleAutoStart = new ModernButton
            {
                Text = "Admin Avto-zapuskni Yoqish",
                Size = new Size(230, 34),
                Location = new Point(18, 172),
                NormalColor = DarkTheme.SuccessDark,
                HoverColor = DarkTheme.Success
            };
            _btnToggleAutoStart.Click += (s, e) => ToggleTaskSchedulerAutoStart();

            var btnShortcut = new ModernButton
            {
                Text = "Ish Stoliga Yorliq (Desktop)",
                Size = new Size(210, 34),
                Location = new Point(260, 172),
                NormalColor = DarkTheme.BgCardHover,
                HoverColor = DarkTheme.BorderStrong,
                BorderColor = DarkTheme.BorderStrong
            };
            btnShortcut.Click += (s, e) =>
            {
                var res = TaskSchedulerService.CreateDesktopShortcut();
                ShowBanner(res.Message, !res.Success);
                _storage.AddLog(res.Success ? LogLevel.Success : LogLevel.Error, "Sozlamalar", "-", res.Message);
            };

            var btnSave = new ModernButton
            {
                Text = "Sozlamalarni Saqlash",
                Size = new Size(185, 34),
                Location = new Point(525, 172),
                NormalColor = DarkTheme.Accent,
                HoverColor = DarkTheme.AccentHover
            };
            btnSave.Click += (s, e) => SaveSettingsFromUI();

            cardSystem.Controls.AddRange(new Control[]
            {
                lblPoll, _numPollSeconds, _chkNotifications, _chkMinimizeOnClose,
                _lblTaskSchedulerStatus, _btnToggleAutoStart, btnShortcut, btnSave
            });

            container.Controls.AddRange(new Control[] { cardAutoFix, cardAntiClog, cardSystem });
            _pageSettings.Controls.Add(container);
        }

        private CheckBox MakeCheck(string text, int x, int y)
        {
            return new CheckBox
            {
                Text = text,
                ForeColor = DarkTheme.TextPrimary,
                Font = DarkTheme.FontBody,
                Location = new Point(x, y),
                AutoSize = true,
                BackColor = Color.Transparent
            };
        }

        private NumericUpDown MakeNumeric(int min, int max, int val, int x, int y)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Value = val,
                Location = new Point(x, y),
                Width = 72,
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private ModernButton MakeActionButton(string text, Color normal, Color hover, int width)
        {
            return new ModernButton
            {
                Text = text,
                NormalColor = normal,
                HoverColor = hover,
                Width = width,
                Height = 36,
                Margin = new Padding(0, 0, 10, 8)
            };
        }

        private void SwitchPage(Panel target, NavButton navBtn, string title)
        {
            _contentHost.Controls.Clear();
            _contentHost.Controls.Add(target);
            _lblPageTitle.Text = title;

            foreach (var b in new[] { _navDashboard, _navQueue, _navCleaning, _navDiagnostics, _navSettings })
            {
                b.IsActive = (b == navBtn);
                b.Invalidate();
            }
        }

        private void TriggerPollAsync(bool userTriggered)
        {
            if (_isPolling) return;
            _isPolling = true;
            if (userTriggered) ShowBanner("Printer holati yangilanmoqda...", false);

            Task.Run(() => _monitor.Poll()).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    _isPolling = false;
                    if (t.Exception != null)
                    {
                        ShowBanner("Monitoring xatosi: " + t.Exception.GetBaseException().Message, true);
                        return;
                    }

                    _lastSnapshot = t.Result;
                    SyncPrinterDropdown();
                    RenderSnapshotToUI();
                    EvaluateAlertsAndAutomation();

                    if (userTriggered)
                        ShowBanner("Yangilandi (" + DateTime.Now.ToString("HH:mm:ss") + ").", false);
                }));
            });
        }

        private void SyncPrinterDropdown()
        {
            if (_lastSnapshot == null) return;
            var names = _lastSnapshot.Printers.Select(p => p.Name).ToList();

            bool changed = names.Count != _cmbPrinters.Items.Count;
            if (!changed)
            {
                for (int i = 0; i < names.Count; i++)
                {
                    if (!string.Equals(names[i], _cmbPrinters.Items[i].ToString(), StringComparison.OrdinalIgnoreCase))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (changed)
            {
                _cmbPrinters.BeginUpdate();
                _cmbPrinters.Items.Clear();
                foreach (var n in names) _cmbPrinters.Items.Add(n);
                _cmbPrinters.EndUpdate();
            }

            if (names.Count > 0)
            {
                int idx = names.FindIndex(n => string.Equals(n, _selectedPrinterName, StringComparison.OrdinalIgnoreCase));
                if (idx < 0)
                {
                    // Auto-pick first Epson or first physical printer
                    idx = 0;
                    _selectedPrinterName = names[0];
                }
                if (_cmbPrinters.SelectedIndex != idx)
                    _cmbPrinters.SelectedIndex = idx;
            }
        }

        private PrinterInfo GetSelectedPrinter()
        {
            if (_lastSnapshot == null || _lastSnapshot.Printers.Count == 0) return null;
            var p = _lastSnapshot.Printers.FirstOrDefault(x => string.Equals(x.Name, _selectedPrinterName, StringComparison.OrdinalIgnoreCase));
            return p ?? _lastSnapshot.Printers[0];
        }

        private void RenderSnapshotToUI()
        {
            if (_lastSnapshot == null) return;

            var p = GetSelectedPrinter();
            HealthSeverity effectiveSeverity = !_lastSnapshot.SpoolerRunning
                ? HealthSeverity.Error
                : (p != null ? p.Severity : _lastSnapshot.OverallSeverity);

            // Tray icon & sidebar spooler
            _trayIcon.Icon = effectiveSeverity == HealthSeverity.Ok ? _iconOk : (effectiveSeverity == HealthSeverity.Warning ? _iconWarn : _iconError);
            string trayText = p != null
                ? ("PrinterGuard: " + p.Name + " — " + p.StatusSummary)
                : ("PrinterGuard: Spooler " + _lastSnapshot.SpoolerStatusText);
            _trayIcon.Text = trayText.Length > 63 ? trayText.Substring(0, 60) + "..." : trayText;

            _lblSidebarSpooler.Text = "Spooler: " + (_lastSnapshot.SpoolerRunning ? "Ishlamoqda" : "TO'XTAGAN!");
            _lblSidebarSpooler.ForeColor = _lastSnapshot.SpoolerRunning ? DarkTheme.Success : DarkTheme.Danger;

            // Dashboard Hero
            Color sevColor = DarkTheme.SeverityColor(effectiveSeverity);
            _heroDot.Tag = sevColor;
            _heroDot.Invalidate();

            if (!_lastSnapshot.SpoolerRunning)
            {
                _lblHeroPrinter.Text = "Print Spooler xizmati to'xtagan!";
                _lblHeroStatus.Text = "XATOLIK — Printerlar bilan aloqa yo'q";
                _lblHeroStatus.ForeColor = DarkTheme.Danger;
                _lblHeroDetail.Text = "Windows Print Spooler xizmati ishlamayapti, shu sababli chop etish mumkin emas.";
                _lblHeroAdvice.Text = "Tavsiya: '1 Tugmada Tuzatish' tugmasini bosing.";
                _lblHeroMeta.Text = "Xizmat: Spooler = " + _lastSnapshot.SpoolerStatusText;
            }
            else if (p != null)
            {
                _lblHeroPrinter.Text = p.Name + (p.IsEpson ? "  [EPSON]" : "");
                _lblHeroStatus.Text = p.StatusSummary;
                _lblHeroStatus.ForeColor = sevColor;
                _lblHeroDetail.Text = p.DiagnosticDetails;
                _lblHeroAdvice.Text = "Tavsiya: " + p.RecommendedAction;
                _lblHeroMeta.Text = "Port: " + p.PortName + "   |   Drayver: " + p.DriverName;
            }
            else
            {
                _lblHeroPrinter.Text = "Printer topilmadi";
                _lblHeroStatus.Text = "O'rnatilgan printer yo'q";
                _lblHeroStatus.ForeColor = DarkTheme.Warning;
                _lblHeroDetail.Text = "Windows tizimida faol printer aniqlanmadi.";
                _lblHeroAdvice.Text = "Printer USB kabelini va drayverini tekshiring.";
                _lblHeroMeta.Text = "";
            }

            // KPIs
            _lblKpiSpooler.Text = _lastSnapshot.SpoolerRunning ? "Faol (OK)" : "To'xtagan";
            _lblKpiSpooler.ForeColor = _lastSnapshot.SpoolerRunning ? DarkTheme.Success : DarkTheme.Danger;

            int jobs = p != null ? p.JobCount : _lastSnapshot.Jobs.Count;
            int badJobs = p != null ? (p.StuckJobCount + p.ErrorJobCount) : 0;
            _lblKpiJobs.Text = badJobs > 0 ? (jobs + " ta (" + badJobs + " xato)") : (jobs + " ta");
            _lblKpiJobs.ForeColor = badJobs > 0 ? DarkTheme.Danger : DarkTheme.TextPrimary;

            DateTime? lastAct = p != null ? _storage.GetLastPrinterActivityLocal(p.Name) : null;
            if (lastAct.HasValue)
            {
                int daysAgo = Math.Max(0, (int)(DateTime.Now - lastAct.Value).TotalDays);
                _lblKpiLastActivity.Text = daysAgo == 0 ? "Bugun " + lastAct.Value.ToString("HH:mm") : (daysAgo + " kun oldin");
                _lblKpiLastActivity.ForeColor = DarkTheme.TextPrimary;
            }
            else
            {
                _lblKpiLastActivity.Text = "Hali qayd etilmagan";
                _lblKpiLastActivity.ForeColor = DarkTheme.TextSecondary;
            }

            UpdateAntiClogLabels(p, lastAct);

            // Cleaning page hint
            if (p != null)
            {
                _lblCleanPrinterHint.Text = "Tanlangan printer: " + p.Name + " (" + p.PortName + ")" +
                    (p.IsEpson && p.IsV4ClassDriver ? "  —  USB to'g'ridan-to'g'ri chistka qo'llab-quvvatlanadi" : "");
            }

            // Queue grid
            RenderQueueGrid();
        }

        private void UpdateAntiClogLabels(PrinterInfo p, DateTime? lastAct)
        {
            if (!_storage.Settings.EnableAntiClogMonitor)
            {
                _lblKpiAntiClog.Text = "O'chirilgan";
                _lblKpiAntiClog.ForeColor = DarkTheme.TextMuted;
                _lblCleanScheduleStatus.Text = "Avto-profilaktika kuzatuvi o'chirilgan (Sozlamalardan yoqishingiz mumkin).";
                return;
            }

            int interval = _storage.Settings.AntiClogDaysInterval;
            if (!lastAct.HasValue)
            {
                _lblKpiAntiClog.Text = "Har " + interval + " kunda";
                _lblKpiAntiClog.ForeColor = DarkTheme.AccentHover;
                _lblCleanScheduleStatus.Text = "Avto-profilaktika faol: har " + interval + " kunda eslatadi. Birinchi chop etish/chistka kutilmoqda.";
                return;
            }

            double daysPassed = (DateTime.Now - lastAct.Value).TotalDays;
            if (daysPassed >= interval)
            {
                _lblKpiAntiClog.Text = "Profilaktika kerak!";
                _lblKpiAntiClog.ForeColor = DarkTheme.Warning;
                _lblCleanScheduleStatus.Text = string.Format("Diqqat! Oxirgi chop etilganiga {0:0} kun bo'ldi (chegara: {1} kun). Siyoh qurimasligi uchun 'Yengil CMYK Profilaktika' chop eting.", daysPassed, interval);
            }
            else
            {
                int left = Math.Max(1, (int)Math.Ceiling(interval - daysPassed));
                _lblKpiAntiClog.Text = left + " kun qoldi";
                _lblKpiAntiClog.ForeColor = DarkTheme.Success;
                _lblCleanScheduleStatus.Text = string.Format("Avto-profilaktika faol: keyingi eslatmagacha {0} kun qoldi (Avto-chop: {1}).",
                    left, _storage.Settings.AutoPrintAntiClogSheet ? "Yoqilgan" : "Faqat eslatma");
            }
        }

        private void RenderQueueGrid()
        {
            if (_lastSnapshot == null) return;
            _gridQueue.Rows.Clear();
            foreach (var job in _lastSnapshot.Jobs)
            {
                int rowIdx = _gridQueue.Rows.Add(
                    job.JobId,
                    job.PrinterName,
                    job.DocumentName,
                    job.StatusText + (job.IsStuck ? " [QOTIB QOLGAN]" : ""),
                    job.TotalPages > 0 ? (job.PagesPrinted + "/" + job.TotalPages) : "-",
                    job.SubmittedLocal.HasValue ? job.SubmittedLocal.Value.ToString("HH:mm:ss") : "-");

                if (job.IsError || job.IsStuck)
                    _gridQueue.Rows[rowIdx].DefaultCellStyle.ForeColor = DarkTheme.Danger;
            }

            _lblQueueSummary.Text = _lastSnapshot.Jobs.Count == 0
                ? "Navbat bo'sh — qotib qolgan hujjatlar yo'q."
                : ("Jami navbatdagi hujjatlar: " + _lastSnapshot.Jobs.Count + " ta.");
        }

        private void EvaluateAlertsAndAutomation()
        {
            if (_lastSnapshot == null) return;
            var p = GetSelectedPrinter();
            var settings = _storage.Settings;

            // 1. Desktop Notification on new Warning/Error transitions
            HealthSeverity sev = !_lastSnapshot.SpoolerRunning ? HealthSeverity.Error : (p != null ? p.Severity : HealthSeverity.Ok);
            string summary = !_lastSnapshot.SpoolerRunning ? "Print Spooler to'xtagan" : (p != null ? p.StatusSummary : "Normal");

            if (sev != HealthSeverity.Ok && (sev != _lastNotifiedSeverity || summary != _lastNotifiedSummary))
            {
                string title = (p != null ? p.Name : "PrinterGuard") + " — " + summary;
                string body = p != null ? p.RecommendedAction : "Print Spooler xizmatini qayta ishga tushiring.";
                ShowTrayNotification(title, body, sev == HealthSeverity.Error ? ToolTipIcon.Error : ToolTipIcon.Warning);
                _storage.AddLog(sev == HealthSeverity.Error ? LogLevel.Error : LogLevel.Warning, "Nazorat", p != null ? p.Name : "-", summary + ": " + body);
            }
            _lastNotifiedSeverity = sev;
            _lastNotifiedSummary = summary;

            // 2. Optional Hybrid Auto-Fix (rate-limited to once every 45 seconds to avoid loops)
            if ((DateTime.UtcNow - _lastAutoFixAttemptUtc).TotalSeconds >= 45)
            {
                if (!_lastSnapshot.SpoolerRunning && settings.AutoFixSpooler && WinSpoolInterop.IsAdministrator())
                {
                    _lastAutoFixAttemptUtc = DateTime.UtcNow;
                    Task.Run(() => _fixer.EnsureSpoolerRunning()).ContinueWith(t =>
                    {
                        if (!IsDisposed) BeginInvoke(new Action(() =>
                        {
                            ShowTrayNotification("Avto-tuzatish", t.Result.Message, ToolTipIcon.Info);
                            TriggerPollAsync(false);
                        }));
                    });
                }
                else if (p != null && (p.IsPaused || p.IsOffline) && settings.AutoFixOfflineAndPaused)
                {
                    _lastAutoFixAttemptUtc = DateTime.UtcNow;
                    Task.Run(() => _fixer.ResumeAndSetOnline(p.Name)).ContinueWith(t =>
                    {
                        if (!IsDisposed) BeginInvoke(new Action(() => TriggerPollAsync(false)));
                    });
                }
                else if (p != null && (p.StuckJobCount > 0 || p.ErrorJobCount > 0) && settings.AutoFixStuckJobs)
                {
                    _lastAutoFixAttemptUtc = DateTime.UtcNow;
                    Task.Run(() => _fixer.PurgePrinterQueue(p.Name)).ContinueWith(t =>
                    {
                        if (!IsDisposed) BeginInvoke(new Action(() =>
                        {
                            ShowTrayNotification("Avto-tozalash", p.Name + ": qotib qolgan navbat tozalandi.", ToolTipIcon.Info);
                            TriggerPollAsync(false);
                        }));
                    });
                }
            }

            // 3. Anti-clogging schedule check (only when printer is physical & Ready/Online)
            if (p != null && !p.IsVirtual && settings.EnableAntiClogMonitor)
            {
                DateTime? lastAct = _storage.GetLastPrinterActivityLocal(p.Name);
                if (!lastAct.HasValue)
                {
                    // Initialize baseline on first run so it doesn't fire immediately on day 0
                    _storage.RecordPrinterActivity(p.Name);
                    return;
                }

                double daysIdle = (DateTime.Now - lastAct.Value).TotalDays;
                if (daysIdle >= settings.AntiClogDaysInterval && !p.IsOffline && !p.IsPaused && p.Severity == HealthSeverity.Ok)
                {
                    DateTime? lastNotice = _storage.GetLastAntiClogNoticeLocal(p.Name);
                    if (!lastNotice.HasValue || (DateTime.Now - lastNotice.Value).TotalHours >= 24)
                    {
                        _storage.RecordAntiClogNotice(p.Name);
                        if (settings.AutoPrintAntiClogSheet)
                        {
                            ShowTrayNotification("Avto-profilaktika", p.Name + ": siyoh qurishiga qarshi yengil CMYK sahifa chop etilmoqda.", ToolTipIcon.Info);
                            RunPrintPageAsync(CleaningPageMode.LightAntiClog);
                        }
                        else
                        {
                            ShowTrayNotification(
                                "Profilaktika eslatmasi — " + p.Name,
                                string.Format("Printer {0:0} kundan beri ishlamadi. Siyoh qurib qolmasligi uchun 'Yengil CMYK Profilaktika' chop etish tavsiya etiladi.", daysIdle),
                                ToolTipIcon.Warning);
                            _storage.AddLog(LogLevel.Warning, "Profilaktika", p.Name, "Profilaktika muddati keldi (" + (int)daysIdle + " kun).");
                        }
                    }
                }
            }
        }

        // === Async Actions ===

        private void RunSmartFixAsync()
        {
            var p = GetSelectedPrinter();
            bool spoolerOk = _lastSnapshot != null && _lastSnapshot.SpoolerRunning;
            ShowBanner("Tuzatish bajarilmoqda...", false);

            Task.Run(() => _fixer.SmartFixPrinter(p, spoolerOk)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    var res = t.Result;
                    ShowBanner(res.Message, !res.Success);
                    ShowTrayNotification("Tezkor Tuzatish", res.Message, res.Success ? ToolTipIcon.Info : ToolTipIcon.Warning);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RunHeadCleaningAsync(bool deepClean)
        {
            var p = GetSelectedPrinter();
            if (p == null) { ShowBanner("Avval printer tanlang.", true); return; }

            if (deepClean)
            {
                var confirm = MessageBox.Show(
                    "Kuchli Golovka Chistkasi (Power Clean) ko'proq siyoh sarflaydi va 1-2 daqiqa davom etadi.\nDavom etasizmi?",
                    "Kuchli Chistka Tasdig'i",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (confirm != DialogResult.Yes) return;
            }

            ShowBanner((deepClean ? "Kuchli" : "Standart") + " golovka chistkasi yuborilmoqda...", false);
            Task.Run(() => _cleaner.RunEpsonHeadCleaning(p, deepClean)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    var res = t.Result;
                    ShowBanner(res.Message, !res.Success);
                    ShowTrayNotification("Golovka Chistkasi", res.Message, res.Success ? ToolTipIcon.Info : ToolTipIcon.Error);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RunHardwareNozzleCheckAsync()
        {
            var p = GetSelectedPrinter();
            if (p == null) { ShowBanner("Avval printer tanlang.", true); return; }

            ShowBanner("Epson apparat dyuza testi yuborilmoqda...", false);
            Task.Run(() => _cleaner.RunEpsonHardwareNozzleCheck(p)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    var res = t.Result;
                    ShowBanner(res.Message, !res.Success);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RunPrintPageAsync(CleaningPageMode mode)
        {
            var p = GetSelectedPrinter();
            if (p == null) { ShowBanner("Avval printer tanlang.", true); return; }

            ShowBanner("Test / profilaktika sahifasi chop etishga yuborilmoqda...", false);
            Task.Run(() => _cleaner.PrintMaintenancePage(p.Name, mode)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    var res = t.Result;
                    ShowBanner(res.Message, !res.Success);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RunPurgeQueueAsync()
        {
            var p = GetSelectedPrinter();
            if (p == null) { ShowBanner("Avval printer tanlang.", true); return; }

            ShowBanner("Navbat tozalanmoqda...", false);
            Task.Run(() => _fixer.PurgePrinterQueue(p.Name)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    ShowBanner(t.Result.Message, !t.Result.Success);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RunCancelSelectedJobAsync()
        {
            if (_gridQueue.SelectedRows.Count == 0)
            {
                ShowBanner("O'chirish uchun navbatdan hujjat tanlang.", true);
                return;
            }
            var row = _gridQueue.SelectedRows[0];
            int jobId = Convert.ToInt32(row.Cells["JobId"].Value);
            string printerName = row.Cells["Printer"].Value.ToString();

            ShowBanner("Hujjat #" + jobId + " o'chirilmoqda...", false);
            Task.Run(() => _fixer.CancelPrintJob(printerName, jobId)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    ShowBanner(t.Result.Message, !t.Result.Success);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RunHardResetSpoolerAsync()
        {
            ShowBanner("Print Spooler qayta ishga tushirilmoqda va qotib qolgan fayllar tozalanmoqda...", false);
            Task.Run(() => _fixer.HardResetSpooler()).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    ShowBanner(t.Result.Message, !t.Result.Success);
                    ShowTrayNotification("Print Spooler", t.Result.Message, t.Result.Success ? ToolTipIcon.Info : ToolTipIcon.Error);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RunOpenPreferences()
        {
            var p = GetSelectedPrinter();
            if (p == null) { ShowBanner("Printer tanlanmagan.", true); return; }
            var res = _fixer.OpenPrinterPreferences(p.Name);
            ShowBanner(res.Message, !res.Success);
        }

        private void RunOpenProperties()
        {
            var p = GetSelectedPrinter();
            if (p == null) { ShowBanner("Printer tanlanmagan.", true); return; }
            var res = _fixer.OpenPrinterProperties(p.Name);
            ShowBanner(res.Message, !res.Success);
        }

        private void RunDiagnosticsReport()
        {
            var p = GetSelectedPrinter();
            bool spoolerOk = _lastSnapshot != null && _lastSnapshot.SpoolerRunning;
            _txtDiagnostics.Text = "Tekshirilmoqda...";
            Task.Run(() => _fixer.RunFullDiagnostics(p, spoolerOk)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    _txtDiagnostics.Text = t.Result;
                    ShowBanner("Diagnostika yakunlandi.", false);
                }));
            });
        }

        private void RefreshLogsGrid()
        {
            if (_gridLogs == null) return;
            var logs = _storage.GetLogsSnapshot();
            _gridLogs.Rows.Clear();
            foreach (var entry in logs)
            {
                int idx = _gridLogs.Rows.Add(entry.Timestamp, entry.Level, entry.Category, entry.PrinterName, entry.Message);
                if (entry.Level == "Error") _gridLogs.Rows[idx].DefaultCellStyle.ForeColor = DarkTheme.Danger;
                else if (entry.Level == "Warning") _gridLogs.Rows[idx].DefaultCellStyle.ForeColor = DarkTheme.Warning;
                else if (entry.Level == "Success") _gridLogs.Rows[idx].DefaultCellStyle.ForeColor = DarkTheme.Success;
            }
        }

        private void OnLogAdded(LogEntry entry)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (_pageDiagnostics.Parent == _contentHost)
                        RefreshLogsGrid();
                }));
            }
            catch { }
        }

        private void RefreshSettingsUI()
        {
            var s = _storage.Settings;
            _chkAutoFixOffline.Checked = s.AutoFixOfflineAndPaused;
            _chkAutoFixSpooler.Checked = s.AutoFixSpooler;
            _chkAutoFixStuck.Checked = s.AutoFixStuckJobs;
            _numStuckMinutes.Value = Math.Max(1, Math.Min(60, s.StuckJobThresholdMinutes));

            _chkAntiClogEnable.Checked = s.EnableAntiClogMonitor;
            _numAntiClogDays.Value = Math.Max(1, Math.Min(30, s.AntiClogDaysInterval));
            _chkAntiClogAutoPrint.Checked = s.AutoPrintAntiClogSheet;

            _numPollSeconds.Value = Math.Max(2, Math.Min(60, s.PollIntervalSeconds));
            _chkNotifications.Checked = s.EnableNotifications;
            _chkMinimizeOnClose.Checked = s.MinimizeToTrayOnClose;

            RefreshTaskSchedulerStatus();
        }

        private void RefreshTaskSchedulerStatus()
        {
            bool enabled = TaskSchedulerService.IsAutoStartEnabled();
            _lblTaskSchedulerStatus.Text = enabled
                ? "Task Scheduler (Admin avto-zapusk): YOQILGAN (Windows bilan admin rejimda yonadi)"
                : "Task Scheduler (Admin avto-zapusk): O'CHIRILGAN";
            _lblTaskSchedulerStatus.ForeColor = enabled ? DarkTheme.Success : DarkTheme.Warning;
            _btnToggleAutoStart.Text = enabled ? "Admin Avto-zapuskni O'chirish" : "Admin Avto-zapuskni Yoqish";
            _btnToggleAutoStart.NormalColor = enabled ? DarkTheme.DangerDark : DarkTheme.SuccessDark;
            _btnToggleAutoStart.HoverColor = enabled ? DarkTheme.Danger : DarkTheme.Success;
            _btnToggleAutoStart.Invalidate();
        }

        private void ToggleTaskSchedulerAutoStart()
        {
            bool currentlyEnabled = TaskSchedulerService.IsAutoStartEnabled();
            ShowBanner(currentlyEnabled ? "Avto-zapusk o'chirilmoqda..." : "Task Scheduler sozlanmoqda...", false);

            Task.Run(() => currentlyEnabled
                ? TaskSchedulerService.DisableAutoStartAdmin()
                : TaskSchedulerService.EnableAutoStartAdmin()).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    var res = t.Result;
                    ShowBanner(res.Message, !res.Success);
                    _storage.AddLog(res.Success ? LogLevel.Success : LogLevel.Error, "Avto-zapusk", "-", res.Message);
                    RefreshTaskSchedulerStatus();
                }));
            });
        }

        private void SaveSettingsFromUI()
        {
            var s = _storage.Settings;
            s.AutoFixOfflineAndPaused = _chkAutoFixOffline.Checked;
            s.AutoFixSpooler = _chkAutoFixSpooler.Checked;
            s.AutoFixStuckJobs = _chkAutoFixStuck.Checked;
            s.StuckJobThresholdMinutes = (int)_numStuckMinutes.Value;

            s.EnableAntiClogMonitor = _chkAntiClogEnable.Checked;
            s.AntiClogDaysInterval = (int)_numAntiClogDays.Value;
            s.AutoPrintAntiClogSheet = _chkAntiClogAutoPrint.Checked;

            s.PollIntervalSeconds = (int)_numPollSeconds.Value;
            s.EnableNotifications = _chkNotifications.Checked;
            s.MinimizeToTrayOnClose = _chkMinimizeOnClose.Checked;

            _storage.SaveSettings();
            _pollTimer.Interval = Math.Max(2000, s.PollIntervalSeconds * 1000);
            _storage.AddLog(LogLevel.Success, "Sozlamalar", "-", "Sozlamalar saqlandi.");
            ShowBanner("Sozlamalar muvaffaqiyatli saqlandi.", false);
            RenderSnapshotToUI();
        }

        private void ShowBanner(string message, bool isError)
        {
            _lblStatusBanner.Text = message;
            _lblStatusBanner.ForeColor = isError ? DarkTheme.Danger : DarkTheme.AccentHover;
        }

        private void ShowTrayNotification(string title, string body, ToolTipIcon icon)
        {
            if (!_storage.Settings.EnableNotifications) return;
            try
            {
                _trayIcon.ShowBalloonTip(5000, title, body, icon);
            }
            catch { }
        }

        private void RestoreFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            TriggerPollAsync(false);
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_allowExit && _storage.Settings.MinimizeToTrayOnClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                if (!_shownTrayHint)
                {
                    _shownTrayHint = true;
                    ShowTrayNotification(
                        "PrinterGuard fonda ishlamoqda",
                        "Dastur soat yonidagi ikonkaga yashirildi va printerni kuzatishda davom etadi.",
                        ToolTipIcon.Info);
                }
                return;
            }

            _pollTimer.Stop();
            _storage.LogAdded -= OnLogAdded;
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_iconOk != null) _iconOk.Dispose();
            if (_iconWarn != null) _iconWarn.Dispose();
            if (_iconError != null) _iconError.Dispose();
        }

        private void ExitApplication()
        {
            _allowExit = true;
            Close();
        }
    }
}
