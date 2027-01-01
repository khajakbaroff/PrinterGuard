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
        private readonly NetworkAndSnmpService _network;
        private readonly UpdateAndPromoService _promoAndUpdate;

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
        private PromoBannerData _activePromo = new PromoBannerData();
        private string _latestUpdateReleaseUrl = UpdateAndPromoService.ReleasesPageUrl;

        // Tray & Icons
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private Icon _iconOk;
        private Icon _iconWarn;
        private Icon _iconError;

        // Shell Layout
        private Panel _sidebar;
        private Panel _brandPanel;
        private Panel _navPanel;
        private Panel _sideFooter;
        private Panel _rightShell;
        private Panel _topBar;
        private Panel _contentHost;
        private Label _lblBrand;
        private Label _lblBrandSub;
        private Label _lblPageTitle;
        private Label _lblSelPrinter;
        private ComboBox _cmbPrinters;
        private ModernButton _btnRefreshTop;
        private Label _lblAdminBadge;
        private Label _lblSidebarSpooler;
        private Label _lblTrayHintFooter;
        private Label _lblStatusBanner;
        private Panel _statusBannerPanel;

        // Bottom Promo / Ad Banner
        private Panel _promoHost;
        private DarkCardPanel _promoCard;
        private Label _lblPromoBadge;
        private Label _lblPromoTitle;
        private Label _lblPromoSub;
        private ModernButton _btnPromoOpen;

        private NavButton _navDashboard;
        private NavButton _navQueue;
        private NavButton _navCleaning;
        private NavButton _navNetworkErrors;
        private NavButton _navStatsHistory;
        private NavButton _navSettings;

        // Pages
        private Panel _pageDashboard;
        private Panel _pageQueue;
        private Panel _pageCleaning;
        private Panel _pageNetworkErrors;
        private Panel _pageStatsHistory;
        private Panel _pageSettings;

        // Dashboard controls
        private DarkCardPanel _welcomeCard;
        private Panel _heroDot;
        private Label _lblHeroPrinter;
        private Label _lblHeroBrandBadge;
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

        // Network & Error KB controls
        private TextBox _txtNetworkIp;
        private Label _lblNetworkSummary;
        private DataGridView _gridSnmpSupplies;
        private ComboBox _cmbBrandFilter;
        private TextBox _txtErrorSearch;
        private DataGridView _gridErrorGuides;
        private TextBox _txtErrorSolution;
        private ModernButton _btnGuideQuickFix;
        private string _selectedGuideActionKey = "";

        // Stats, Diagnostics & Log controls
        private DataGridView _gridStats;
        private TextBox _txtDiagnostics;
        private DataGridView _gridLogs;

        // Settings controls
        private CheckBox _chkLightTheme;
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
        private Label _lblUpdateStatus;
        private ModernButton _btnOpenUpdateUrl;

        public MainForm(StorageService storage, bool startMinimized)
        {
            _storage = storage;
            _startMinimized = startMinimized;

            DarkTheme.SetLightMode(_storage.Settings.UseLightTheme);

            _monitor = new PrinterMonitorService(_storage);
            _fixer = new PrinterFixService(_storage);
            _cleaner = new EpsonCleaningService(_storage);
            _network = new NetworkAndSnmpService(_storage);
            _promoAndUpdate = new UpdateAndPromoService(_storage);

            _selectedPrinterName = _storage.Settings.PrimaryPrinterName;

            Text = "PrinterGuard v" + UpdateAndPromoService.CurrentVersion + " — Universal Printer Nazorati va Chistka";
            Size = new Size(1060, 735);
            MinimumSize = new Size(920, 640);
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
            BuildNetworkErrorsPage();
            BuildStatsHistoryPage();
            BuildSettingsPage();

            SwitchPage(_pageDashboard, _navDashboard, "Holat paneli");

            _storage.LogAdded += OnLogAdded;

            _pollTimer = new Timer();
            _pollTimer.Interval = Math.Max(2000, _storage.Settings.PollIntervalSeconds * 1000);
            _pollTimer.Tick += (s, e) => TriggerPollAsync(false);

            Load += (s, e) =>
            {
                ApplyThemeToAll();
                RefreshSettingsUI();
                RefreshErrorGuidesGrid();
                RefreshStatsGrid();
                RefreshLogsGrid();
                _storage.AddLog(LogLevel.Info, "Ilova", "-", "PrinterGuard v" + UpdateAndPromoService.CurrentVersion + " ishga tushdi.");
                TriggerPollAsync(false);
                LoadRemotePromoAsync();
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
            var itemNozzle = new ToolStripMenuItem("Dyuza Testi (Rangli)", null, (s, e) => RunPrintPageAsync(CleaningPageMode.NozzleCheck));
            var itemLaser = new ToolStripMenuItem("Lazer Testi (Oq-Qora)", null, (s, e) => RunPrintPageAsync(CleaningPageMode.LaserMonoTest));
            var itemCmyk = new ToolStripMenuItem("Yengil CMYK Profilaktika", null, (s, e) => RunPrintPageAsync(CleaningPageMode.LightAntiClog));
            var itemSpooler = new ToolStripMenuItem("Spoolerni qayta ishga tushirish", null, (s, e) => RunHardResetSpoolerAsync());
            var itemExit = new ToolStripMenuItem("To'liq chiqish", null, (s, e) => ExitApplication());

            _trayMenu.Items.AddRange(new ToolStripItem[]
            {
                itemOpen, new ToolStripSeparator(),
                itemFix, itemClean, itemNozzle, itemLaser, itemCmyk, itemSpooler,
                new ToolStripSeparator(), itemExit
            });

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
            _sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 224,
                BackColor = DarkTheme.BgSidebar,
                Padding = new Padding(0, 0, 1, 0)
            };
            _sidebar.Paint += (s, e) =>
            {
                using (var pen = new Pen(DarkTheme.BorderSubtle, 1))
                    e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
            };

            _brandPanel = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = DarkTheme.BgSidebar, Padding = new Padding(18, 16, 12, 8) };
            _lblBrand = new Label
            {
                Text = "PrinterGuard",
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(16, 12),
                AutoSize = true
            };
            _lblBrandSub = new Label
            {
                Text = "Universal Nazorat v" + UpdateAndPromoService.CurrentVersion,
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(17, 40),
                AutoSize = true
            };
            bool isAdmin = WinSpoolInterop.IsAdministrator();
            _lblAdminBadge = new Label
            {
                Text = isAdmin ? "ADMIN REJIM" : "STANDART REJIM",
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = isAdmin ? DarkTheme.Success : DarkTheme.Warning,
                Location = new Point(17, 60),
                AutoSize = true
            };
            _brandPanel.Controls.AddRange(new Control[] { _lblBrand, _lblBrandSub, _lblAdminBadge });

            _navPanel = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgSidebar, Padding = new Padding(0, 8, 0, 8) };
            _navSettings = new NavButton("Sozlamalar");
            _navStatsHistory = new NavButton("Statistika va Tarix");
            _navNetworkErrors = new NavButton("Tarmoq va Xatolar");
            _navCleaning = new NavButton("Chistka va Testlar");
            _navQueue = new NavButton("Navbat (Queue)");
            _navDashboard = new NavButton("Holat paneli");

            _navDashboard.Click += (s, e) => SwitchPage(_pageDashboard, _navDashboard, "Holat paneli");
            _navQueue.Click += (s, e) => SwitchPage(_pageQueue, _navQueue, "Navbat boshqaruvi");
            _navCleaning.Click += (s, e) => SwitchPage(_pageCleaning, _navCleaning, "Chistka va Testlar");
            _navNetworkErrors.Click += (s, e) => { SwitchPage(_pageNetworkErrors, _navNetworkErrors, "Tarmoq va Xatolar Yechimi"); PrepopulateNetworkIp(); };
            _navStatsHistory.Click += (s, e) => { SwitchPage(_pageStatsHistory, _navStatsHistory, "Statistika, Diagnostika va Tarix"); RefreshStatsGrid(); RefreshLogsGrid(); };
            _navSettings.Click += (s, e) => { SwitchPage(_pageSettings, _navSettings, "Sozlamalar"); RefreshSettingsUI(); };

            _navPanel.Controls.Add(_navSettings);
            _navPanel.Controls.Add(_navStatsHistory);
            _navPanel.Controls.Add(_navNetworkErrors);
            _navPanel.Controls.Add(_navCleaning);
            _navPanel.Controls.Add(_navQueue);
            _navPanel.Controls.Add(_navDashboard);

            _sideFooter = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = DarkTheme.BgSidebar, Padding = new Padding(16, 8, 12, 8) };
            _lblSidebarSpooler = new Label
            {
                Text = "Spooler: tekshirilmoqda...",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(16, 8),
                AutoSize = true
            };
            _lblTrayHintFooter = new Label
            {
                Text = "Fonda doimiy nazorat faol",
                Font = new Font("Segoe UI", 8f),
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(16, 28),
                AutoSize = true
            };
            _sideFooter.Controls.AddRange(new Control[] { _lblSidebarSpooler, _lblTrayHintFooter });

            _sidebar.Controls.Add(_navPanel);
            _sidebar.Controls.Add(_brandPanel);
            _sidebar.Controls.Add(_sideFooter);

            _rightShell = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };

            _topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(22, 12, 22, 10)
            };
            _topBar.Paint += (s, e) =>
            {
                using (var pen = new Pen(DarkTheme.BorderSubtle, 1))
                    e.Graphics.DrawLine(pen, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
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

            _lblSelPrinter = new Label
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
                Width = 250,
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
                    PrepopulateNetworkIp();
                }
            };

            _btnRefreshTop = new ModernButton
            {
                Text = "Yangilash",
                Width = 96,
                Height = 32,
                Role = ButtonRole.Secondary,
                Margin = new Padding(0, 2, 0, 0)
            };
            _btnRefreshTop.Click += (s, e) => TriggerPollAsync(true);

            topRight.Controls.AddRange(new Control[] { _lblSelPrinter, _cmbPrinters, _btnRefreshTop });
            _topBar.Controls.Add(topRight);
            _topBar.Controls.Add(_lblPageTitle);

            // Bottom Promo / Ad Slot (Remote JSON controlled + local fallback)
            _promoHost = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(20, 4, 20, 6)
            };
            _promoCard = new DarkCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 8,
                Padding = new Padding(12, 6, 12, 6)
            };
            _lblPromoBadge = new Label
            {
                Text = "HAMKOR",
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = DarkTheme.Accent,
                TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(68, 22),
                Location = new Point(12, 16)
            };
            _lblPromoTitle = new Label
            {
                Text = _activePromo.Title,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(92, 7),
                Size = new Size(560, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            _lblPromoSub = new Label
            {
                Text = _activePromo.Subtitle,
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(92, 27),
                Size = new Size(560, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            _btnPromoOpen = new ModernButton
            {
                Text = "Ko'rish",
                Role = ButtonRole.Primary,
                Size = new Size(105, 30),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(_promoCard.Width - 118, 12)
            };
            EventHandler openPromoHandler = (s, e) =>
            {
                if (_activePromo != null && UpdateAndPromoService.IsSafeWebUrl(_activePromo.Url))
                    UpdateAndPromoService.OpenSafeUrl(_activePromo.Url);
            };
            _btnPromoOpen.Click += openPromoHandler;
            _lblPromoTitle.Click += openPromoHandler;
            _lblPromoSub.Click += openPromoHandler;

            _promoCard.Controls.AddRange(new Control[] { _lblPromoBadge, _lblPromoTitle, _lblPromoSub, _btnPromoOpen });
            _promoHost.Controls.Add(_promoCard);

            // Bottom status banner
            _statusBannerPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 32,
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
                Text = "Tayyor. Barcha printerlar holati kuzatilmoqda...",
                ForeColor = DarkTheme.TextSecondary,
                Font = DarkTheme.FontSmall,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _statusBannerPanel.Controls.Add(_lblStatusBanner);

            _contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = DarkTheme.BgWindow,
                Padding = new Padding(20, 14, 20, 10)
            };

            _rightShell.Controls.Add(_contentHost);
            _rightShell.Controls.Add(_topBar);
            _rightShell.Controls.Add(_promoHost);
            _rightShell.Controls.Add(_statusBannerPanel);

            Controls.Add(_rightShell);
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
                Padding = new Padding(0, 0, 4, 12)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // 0. First-run quick onboarding banner
            _welcomeCard = new DarkCardPanel
            {
                Size = new Size(760, 74),
                Dock = DockStyle.Top,
                Margin = new Padding(0, 0, 0, 12),
                Visible = !_storage.Settings.OnboardingCompleted
            };
            var lblWelcomeTitle = new Label
            {
                Text = "PrinterGuard'ga xush kelibsiz! Doimiy himoya uchun tezkor sozlash:",
                Font = DarkTheme.FontSubheading,
                ForeColor = DarkTheme.AccentText,
                Location = new Point(16, 12),
                AutoSize = true
            };
            var lblWelcomeSub = new Label
            {
                Text = "Windows bilan Admin rejimda avtomatik yonish va Ish stoliga yorliq yaratishni 1 tugmada yoqing.",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(16, 38),
                AutoSize = true
            };
            var btnQuickSetup = new ModernButton
            {
                Text = "Tez Sozlash",
                Role = ButtonRole.Success,
                Size = new Size(125, 32),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(_welcomeCard.Width - 220, 20)
            };
            btnQuickSetup.Click += (s, e) => RunFirstTimeQuickSetup();

            var btnDismissWelcome = new ModernButton
            {
                Text = "Yopish",
                Role = ButtonRole.Secondary,
                Size = new Size(78, 32),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(_welcomeCard.Width - 90, 20)
            };
            btnDismissWelcome.Click += (s, e) =>
            {
                _storage.Settings.OnboardingCompleted = true;
                _storage.SaveSettings();
                _welcomeCard.Visible = false;
            };
            _welcomeCard.Controls.AddRange(new Control[] { lblWelcomeTitle, lblWelcomeSub, btnQuickSetup, btnDismissWelcome });

            // 1. Hero Status Card
            var heroCard = new DarkCardPanel { Size = new Size(760, 188), Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 12) };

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
                Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(44, 17),
                AutoSize = true
            };

            _lblHeroBrandBadge = new Label
            {
                Text = "UNIVERSAL",
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = DarkTheme.Accent,
                Location = new Point(44, 48),
                AutoSize = true,
                Padding = new Padding(5, 2, 5, 2)
            };

            _lblHeroStatus = new Label
            {
                Text = "Tekshirilmoqda...",
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = DarkTheme.Success,
                Location = new Point(155, 47),
                AutoSize = true
            };

            _lblHeroDetail = new Label
            {
                Text = "",
                Font = DarkTheme.FontBody,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(20, 82),
                Size = new Size(520, 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _lblHeroAdvice = new Label
            {
                Text = "",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.AccentText,
                Location = new Point(20, 124),
                Size = new Size(700, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _lblHeroMeta = new Label
            {
                Text = "Ulanish: -  |  Drayver: -",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(20, 154),
                Size = new Size(700, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _btnHeroSmartFix = new ModernButton
            {
                Text = "1 Tugmada Tuzatish",
                Role = ButtonRole.Primary,
                Size = new Size(185, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(heroCard.Width - 205, 22)
            };
            _btnHeroSmartFix.Click += (s, e) => RunSmartFixAsync();

            heroCard.Controls.AddRange(new Control[]
            {
                _heroDot, _lblHeroPrinter, _lblHeroBrandBadge, _lblHeroStatus, _lblHeroDetail, _lblHeroAdvice, _lblHeroMeta, _btnHeroSmartFix
            });

            // 2. KPI Metrics Row
            var kpiGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 92,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 12),
                BackColor = Color.Transparent
            };
            for (int i = 0; i < 4; i++) kpiGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            kpiGrid.Controls.Add(CreateKpiCard("Print Spooler", out _lblKpiSpooler, new Padding(0, 0, 10, 0)), 0, 0);
            kpiGrid.Controls.Add(CreateKpiCard("Navbatdagi hujjatlar", out _lblKpiJobs, new Padding(0, 0, 10, 0)), 1, 0);
            kpiGrid.Controls.Add(CreateKpiCard("Oxirgi faollik", out _lblKpiLastActivity, new Padding(0, 0, 10, 0)), 2, 0);
            kpiGrid.Controls.Add(CreateKpiCard("Siyoh profilaktikasi", out _lblKpiAntiClog, new Padding(0)), 3, 0);

            // 3. Quick Actions Card
            var quickCard = new DarkCardPanel { Size = new Size(760, 152), Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 10) };
            var lblQuickTitle = new Label
            {
                Text = "Tezkor Amallar (Barcha printerlar uchun)",
                Font = DarkTheme.FontHeading,
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(18, 12),
                AutoSize = true
            };
            var lblQuickSub = new Label
            {
                Text = "Rangli inkjet, oq-qora lazer, tarmoq va chek printerlar uchun tezkor vositalar",
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextMuted,
                Location = new Point(18, 36),
                AutoSize = true
            };

            var flowQuick = new FlowLayoutPanel
            {
                Location = new Point(18, 64),
                Size = new Size(720, 76),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                WrapContents = true
            };

            var bClean = MakeCustomButton("Epson Chistka", Color.FromArgb(14, 165, 233), Color.FromArgb(56, 189, 248), 140);
            bClean.Click += (s, e) => RunHeadCleaningAsync(false);

            var bNozzle = MakeCustomButton("Rangli Test", Color.FromArgb(15, 118, 110), Color.FromArgb(20, 184, 166), 125);
            bNozzle.Click += (s, e) => RunPrintPageAsync(CleaningPageMode.NozzleCheck);

            var bLaser = MakeCustomButton("Lazer Test (Oq-Qora)", Color.FromArgb(71, 85, 105), Color.FromArgb(100, 116, 139), 160);
            bLaser.Click += (s, e) => RunPrintPageAsync(CleaningPageMode.LaserMonoTest);

            var bPurge = new ModernButton { Text = "Navbatni Tozalash", Role = ButtonRole.Secondary, Width = 145, Height = 34, Margin = new Padding(0, 0, 8, 8) };
            bPurge.Click += (s, e) => RunPurgeQueueAsync();

            var bSpooler = new ModernButton { Text = "Spooler Restart", Role = ButtonRole.Danger, Width = 132, Height = 34, Margin = new Padding(0, 0, 8, 8) };
            bSpooler.Click += (s, e) => RunHardResetSpoolerAsync();

            flowQuick.Controls.AddRange(new Control[] { bClean, bNozzle, bLaser, bPurge, bSpooler });
            quickCard.Controls.AddRange(new Control[] { lblQuickTitle, lblQuickSub, flowQuick });

            root.Controls.Add(_welcomeCard, 0, 0);
            root.Controls.Add(heroCard, 0, 1);
            root.Controls.Add(kpiGrid, 0, 2);
            root.Controls.Add(quickCard, 0, 3);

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
                Location = new Point(14, 12),
                AutoSize = true
            };
            valueLabel = new Label
            {
                Text = "-",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(14, 38),
                Size = new Size(160, 40),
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
                Height = 46,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, 8)
            };

            var btnRef = new ModernButton { Text = "Yangilash", Role = ButtonRole.Secondary, Width = 105, Height = 34, Margin = new Padding(0, 0, 8, 0) };
            btnRef.Click += (s, e) => TriggerPollAsync(true);

            var btnCancelSel = new ModernButton { Text = "Tanlanganni o'chirish", Role = ButtonRole.Warning, Width = 165, Height = 34, Margin = new Padding(0, 0, 8, 0) };
            btnCancelSel.Click += (s, e) => RunCancelSelectedJobAsync();

            var btnPurgeAll = new ModernButton { Text = "Barchasini tozalash", Role = ButtonRole.Secondary, Width = 155, Height = 34, Margin = new Padding(0, 0, 8, 0) };
            btnPurgeAll.Click += (s, e) => RunPurgeQueueAsync();

            var btnHardReset = new ModernButton { Text = "Majburiy Tozalash (Spooler)", Role = ButtonRole.Danger, Width = 210, Height = 34, Margin = new Padding(0) };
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

            var headerCard = new DarkCardPanel { Dock = DockStyle.Top, Height = 76, Margin = new Padding(0, 0, 0, 10) };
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
                RowCount = 5,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 10, 0, 10)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            grid.Controls.Add(CreateCleanCard(
                "Epson Standart Golovka Chistkasi",
                "Epson ESC/P2 apparat buyrug'ini USB/RAW orqali yuboradi. Ranglarda oq chiziqlar paydo bo'lganda ishlating.",
                "Standart Chistka", ButtonRole.Primary,
                () => RunHeadCleaningAsync(false), new Padding(0, 0, 10, 10)), 0, 0);

            grid.Controls.Add(CreateCleanCard(
                "Epson Kuchli Chistka (Power Clean)",
                "Uzoq vaqt ishlamagan va dyuzalari qattiq qotib qolgan Epson golovkasi uchun kuchaytirilgan sikl.",
                "Kuchli Chistka", ButtonRole.Warning,
                () => RunHeadCleaningAsync(true), new Padding(0, 0, 0, 10)), 1, 0);

            grid.Controls.Add(CreateCleanCard(
                "Epson Apparat Dyuza Testi",
                "Epson printerining ichki dyuza tekshirish naqshini USB/RAW orqali ishga tushiradi.",
                "Apparat Dyuza Testi", Color.FromArgb(15, 118, 110), Color.FromArgb(20, 184, 166),
                () => RunHardwareNozzleCheckAsync(), new Padding(0, 0, 10, 10)), 0, 1);

            grid.Controls.Add(CreateCleanCard(
                "Universal Rangli Dyuza Testi",
                "Barcha rangli printerlar (Epson, Canon, HP) uchun aniq C/M/Y/K chiziqli test sahifasi.",
                "Rangli Dyuza Testi", Color.FromArgb(15, 118, 110), Color.FromArgb(20, 184, 166),
                () => RunPrintPageAsync(CleaningPageMode.NozzleCheck), new Padding(0, 0, 0, 10)), 1, 1);

            grid.Controls.Add(CreateCleanCard(
                "Lazer / Oq-Qora Test Sahifasi",
                "HP, Canon, Brother, Kyocera lazer printerlari uchun kulrang shkalasi (10-100%), shrift aniqligi va drum testi.",
                "Lazer Test Chop Etish", Color.FromArgb(71, 85, 105), Color.FromArgb(100, 116, 139),
                () => RunPrintPageAsync(CleaningPageMode.LaserMonoTest), new Padding(0, 0, 10, 10)), 0, 2);

            grid.Controls.Add(CreateCleanCard(
                "Chek / POS Termal Testi",
                "58mm / 80mm chek printerlari (Xprinter va b.) uchun qisqa matn, o'zbekcha harflar va shtrix-kod testi.",
                "Chek Testi Chop Etish", Color.FromArgb(14, 116, 144), Color.FromArgb(6, 182, 212),
                () => RunPrintPageAsync(CleaningPageMode.ThermalReceiptTest), new Padding(0, 0, 0, 10)), 1, 2);

            grid.Controls.Add(CreateCleanCard(
                "Yengil CMYK Profilaktika",
                "Kam siyoh sarflab barcha 4 rang kanalini ochiq saqlaydi. Siyoh qurimasligi uchun haftasiga 1 marta tavsiya etiladi.",
                "Yengil Profilaktika", Color.FromArgb(79, 70, 229), Color.FromArgb(99, 102, 241),
                () => RunPrintPageAsync(CleaningPageMode.LightAntiClog), new Padding(0, 0, 10, 10)), 0, 3);

            grid.Controls.Add(CreateCleanCard(
                "Chuqur CMYK Tozalash Sahifasi",
                "To'liq to'yingan CMYK rang bloklarini chop etib, qotib qolgan siyoh yo'llarini haydab ochishga yordam beradi.",
                "Chuqur CMYK Sahifa", Color.FromArgb(126, 34, 206), Color.FromArgb(168, 85, 247),
                () => RunPrintPageAsync(CleaningPageMode.DeepCmykPurge), new Padding(0, 0, 0, 10)), 1, 3);

            grid.Controls.Add(CreateCleanCard(
                "Drayver Sozlamalari (Service / Maintenance)",
                "HP, Canon, Brother yoki Epson rasmiy drayverining xizmat oynasini ochadi.",
                "Drayver Sozlamalari", ButtonRole.Secondary,
                () => RunOpenPreferences(), new Padding(0, 0, 10, 0)), 0, 4);

            grid.Controls.Add(CreateCleanCard(
                "Printer Xususiyatlari (Properties)",
                "Portlar, drayver versiyasi, ulashish (Sharing) va Windows test sahifasi bo'limini ochadi.",
                "Xususiyatlarni Ochish", ButtonRole.Secondary,
                () => RunOpenProperties(), new Padding(0)), 1, 4);

            _pageCleaning.Controls.Add(grid);
            _pageCleaning.Controls.Add(headerCard);
        }

        private DarkCardPanel CreateCleanCard(string title, string desc, string btnText, ButtonRole role, Action onClick, Padding margin)
        {
            var card = new DarkCardPanel { Size = new Size(360, 138), Dock = DockStyle.Fill, Margin = margin };
            var lblT = new Label { Text = title, Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 12), AutoSize = true };
            var lblD = new Label { Text = desc, Font = DarkTheme.FontSmall, ForeColor = DarkTheme.TextSecondary, Location = new Point(16, 36), Size = new Size(320, 46), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var btn = new ModernButton { Text = btnText, Role = role, Size = new Size(195, 32), Location = new Point(16, 92) };
            btn.Click += (s, e) => onClick();
            card.Controls.AddRange(new Control[] { lblT, lblD, btn });
            return card;
        }

        private DarkCardPanel CreateCleanCard(string title, string desc, string btnText, Color normal, Color hover, Action onClick, Padding margin)
        {
            var card = new DarkCardPanel { Size = new Size(360, 138), Dock = DockStyle.Fill, Margin = margin };
            var lblT = new Label { Text = title, Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 12), AutoSize = true };
            var lblD = new Label { Text = desc, Font = DarkTheme.FontSmall, ForeColor = DarkTheme.TextSecondary, Location = new Point(16, 36), Size = new Size(320, 46), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var btn = new ModernButton { Text = btnText, NormalColor = normal, HoverColor = hover, Size = new Size(195, 32), Location = new Point(16, 92) };
            btn.Click += (s, e) => onClick();
            card.Controls.AddRange(new Control[] { lblT, lblD, btn });
            return card;
        }

        private void BuildNetworkErrorsPage()
        {
            _pageNetworkErrors = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.Transparent
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 215));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Top: Wi-Fi / LAN & SNMP + Shared Network Error Fixer
            var netCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };

            var netTopBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, BackColor = Color.Transparent, WrapContents = false };
            netTopBar.Controls.Add(new Label { Text = "Wi-Fi / LAN IP:", ForeColor = DarkTheme.TextSecondary, AutoSize = true, Margin = new Padding(0, 8, 6, 0) });

            _txtNetworkIp = new TextBox
            {
                Width = 175,
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = DarkTheme.FontBody,
                Margin = new Padding(0, 5, 8, 0)
            };

            var btnPingSnmp = new ModernButton { Text = "Ping / Port / SNMP Tekshirish", Role = ButtonRole.Primary, Width = 215, Height = 32, Margin = new Padding(0, 2, 8, 0) };
            btnPingSnmp.Click += (s, e) => RunNetworkSnmpCheckAsync();

            var btnNetFix = new ModernButton { Text = "0x0000011b / 0x00000709 Tuzatish", Role = ButtonRole.Danger, Width = 235, Height = 32, Margin = new Padding(0, 2, 0, 0) };
            btnNetFix.Click += (s, e) => RunFixSharedNetworkAsync();

            netTopBar.Controls.AddRange(new Control[] { _txtNetworkIp, btnPingSnmp, btnNetFix });

            _lblNetworkSummary = new Label
            {
                Dock = DockStyle.Top,
                Height = 36,
                Text = "Wi-Fi/Tarmoq printerining IP manzilini kiriting (yoki tanlang) va Ping/SNMP tekshiring.",
                ForeColor = DarkTheme.TextSecondary,
                Font = DarkTheme.FontSmall
            };

            _gridSnmpSupplies = new DataGridView { Dock = DockStyle.Fill };
            DarkTheme.StyleDataGrid(_gridSnmpSupplies);
            _gridSnmpSupplies.Columns.Add("Name", "Siyoh / Toner / Qism");
            _gridSnmpSupplies.Columns.Add("Level", "Qolgan daraja");
            _gridSnmpSupplies.Columns.Add("Note", "Izoh");
            _gridSnmpSupplies.Columns["Name"].FillWeight = 200;
            _gridSnmpSupplies.Columns["Level"].FillWeight = 90;
            _gridSnmpSupplies.Columns["Note"].FillWeight = 130;

            netCard.Controls.Add(_gridSnmpSupplies);
            netCard.Controls.Add(_lblNetworkSummary);
            netCard.Controls.Add(netTopBar);

            // Bottom: Brand Error Code Knowledge Base
            var kbCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            var kbFilterBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, BackColor = Color.Transparent, WrapContents = false };
            kbFilterBar.Controls.Add(new Label { Text = "Brend:", ForeColor = DarkTheme.TextSecondary, AutoSize = true, Margin = new Padding(0, 8, 6, 0) });

            _cmbBrandFilter = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 155,
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 4, 12, 0)
            };
            foreach (var bf in BrandDiagnosticsService.GetBrandFilters()) _cmbBrandFilter.Items.Add(bf);
            _cmbBrandFilter.SelectedIndex = 0;
            _cmbBrandFilter.SelectedIndexChanged += (s, e) => RefreshErrorGuidesGrid();

            kbFilterBar.Controls.Add(new Label { Text = "Xato kodi / belgi qidirish:", ForeColor = DarkTheme.TextSecondary, AutoSize = true, Margin = new Padding(0, 8, 6, 0) });
            _txtErrorSearch = new TextBox
            {
                Width = 230,
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 5, 8, 0)
            };
            _txtErrorSearch.TextChanged += (s, e) => RefreshErrorGuidesGrid();
            kbFilterBar.Controls.AddRange(new Control[] { _cmbBrandFilter, _txtErrorSearch });

            _gridErrorGuides = new DataGridView { Dock = DockStyle.Fill };
            DarkTheme.StyleDataGrid(_gridErrorGuides);
            _gridErrorGuides.Columns.Add("Brand", "Brend");
            _gridErrorGuides.Columns.Add("Symptom", "Xato kodi yoki belgisi");
            _gridErrorGuides.Columns.Add("Cause", "Sababi");
            _gridErrorGuides.Columns["Brand"].FillWeight = 85;
            _gridErrorGuides.Columns["Symptom"].FillWeight = 180;
            _gridErrorGuides.Columns["Cause"].FillWeight = 180;
            _gridErrorGuides.SelectionChanged += (s, e) => OnErrorGuideSelected();

            var solPanel = new Panel { Dock = DockStyle.Bottom, Height = 72, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
            _txtErrorSolution = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = DarkTheme.FontBody
            };
            _btnGuideQuickFix = new ModernButton
            {
                Text = "Amalni Bajarish",
                Role = ButtonRole.Primary,
                Dock = DockStyle.Right,
                Width = 165,
                Visible = false
            };
            _btnGuideQuickFix.Click += (s, e) => RunSelectedGuideQuickAction();
            solPanel.Controls.Add(_txtErrorSolution);
            solPanel.Controls.Add(_btnGuideQuickFix);

            kbCard.Controls.Add(_gridErrorGuides);
            kbCard.Controls.Add(solPanel);
            kbCard.Controls.Add(kbFilterBar);

            layout.Controls.Add(netCard, 0, 0);
            layout.Controls.Add(kbCard, 0, 1);
            _pageNetworkErrors.Controls.Add(layout);
        }

        private void BuildStatsHistoryPage()
        {
            _pageStatsHistory = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.Transparent
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 54));

            var topGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = new Padding(0) };
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            // Left: Usage Statistics
            var statsCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 6) };
            var statsHeader = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Transparent };
            statsHeader.Controls.Add(new Label { Text = "Chop Etish va Chistka Statistikasi", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(0, 6), AutoSize = true });
            _gridStats = new DataGridView { Dock = DockStyle.Fill };
            DarkTheme.StyleDataGrid(_gridStats);
            _gridStats.Columns.Add("Printer", "Printer");
            _gridStats.Columns.Add("Jobs", "Hujjatlar");
            _gridStats.Columns.Add("Pages", "Sahifalar (~)");
            _gridStats.Columns.Add("Cleans", "Chistkalar");
            _gridStats.Columns["Printer"].FillWeight = 150;
            _gridStats.Columns["Jobs"].FillWeight = 65;
            _gridStats.Columns["Pages"].FillWeight = 75;
            _gridStats.Columns["Cleans"].FillWeight = 70;
            statsCard.Controls.Add(_gridStats);
            statsCard.Controls.Add(statsHeader);

            // Right: System Diagnostics
            var diagCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
            var diagHeader = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.Transparent };
            diagHeader.Controls.Add(new Label { Text = "Tizim va USB Diagnostikasi", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(0, 7), AutoSize = true });
            var btnRunDiag = new ModernButton { Text = "Diagnostika Qilish", Role = ButtonRole.Primary, Size = new Size(145, 28), Dock = DockStyle.Right };
            btnRunDiag.Click += (s, e) => RunDiagnosticsReport();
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
                Text = "'Diagnostika Qilish' tugmasini bosing — Print Spooler, USB portlar va drayver holati tekshiriladi."
            };
            diagCard.Controls.Add(_txtDiagnostics);
            diagCard.Controls.Add(diagHeader);

            topGrid.Controls.Add(statsCard, 0, 0);
            topGrid.Controls.Add(diagCard, 1, 0);

            // Bottom: Logs & CSV Export
            var logCard = new DarkCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0) };
            var logHeader = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.Transparent };
            logHeader.Controls.Add(new Label { Text = "Hodisalar, Xatoliklar va Chistkalar Tarixi", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(0, 7), AutoSize = true });

            var logBtns = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.Transparent };
            var btnClearLogs = new ModernButton { Text = "Tozalash", Role = ButtonRole.Danger, Size = new Size(92, 28), Margin = new Padding(6, 2, 0, 0) };
            btnClearLogs.Click += (s, e) => { _storage.ClearLogs(); RefreshLogsGrid(); ShowBanner("Tarix tozalandi.", false); };

            var btnExportCsv = new ModernButton { Text = "CSV Eksport", Role = ButtonRole.Secondary, Size = new Size(108, 28), Margin = new Padding(0, 2, 0, 0) };
            btnExportCsv.Click += (s, e) => RunExportLogsCsv();
            logBtns.Controls.AddRange(new Control[] { btnClearLogs, btnExportCsv });
            logHeader.Controls.Add(logBtns);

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

            layout.Controls.Add(topGrid, 0, 0);
            layout.Controls.Add(logCard, 0, 1);
            _pageStatsHistory.Controls.Add(layout);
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
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, 16)
            };

            // Card 1: Auto-fix
            var cardAutoFix = new DarkCardPanel { Size = new Size(745, 172), Margin = new Padding(0, 0, 0, 12) };
            cardAutoFix.Controls.Add(new Label { Text = "Avto-tuzatish (Gibrid boshqaruv)", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 12), AutoSize = true });
            _chkAutoFixOffline = MakeCheck("Printer 'Offline' yoki 'Paused' holatga tushsa avtomatik tiklash", 18, 42);
            _chkAutoFixSpooler = MakeCheck("Print Spooler xizmati to'xtab qolsa avtomatik qayta ishga tushirish (Admin)", 18, 72);
            _chkAutoFixStuck = MakeCheck("Navbatda qotib qolgan / xatoli hujjatlarni avtomatik tozalash", 18, 102);
            cardAutoFix.Controls.Add(new Label { Text = "Qotib qolish chegarasi (daqiqa):", ForeColor = DarkTheme.TextSecondary, Location = new Point(38, 134), AutoSize = true });
            _numStuckMinutes = MakeNumeric(1, 60, 5, 245, 131);
            cardAutoFix.Controls.AddRange(new Control[] { _chkAutoFixOffline, _chkAutoFixSpooler, _chkAutoFixStuck, _numStuckMinutes });

            // Card 2: Anti-clog
            var cardAntiClog = new DarkCardPanel { Size = new Size(745, 146), Margin = new Padding(0, 0, 0, 12) };
            cardAntiClog.Controls.Add(new Label { Text = "Siyoh Qurishiga Qarshi Profilaktika Jadvali (Inkjet / Epson / Canon)", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 12), AutoSize = true });
            _chkAntiClogEnable = MakeCheck("Oxirgi chop etish sanasini kuzatish va muddat o'tsa eslatma chiqarish", 18, 42);
            cardAntiClog.Controls.Add(new Label { Text = "Profilaktika oralig'i (kun):", ForeColor = DarkTheme.TextSecondary, Location = new Point(38, 76), AutoSize = true });
            _numAntiClogDays = MakeNumeric(1, 30, 5, 210, 73);
            _chkAntiClogAutoPrint = MakeCheck("Muddat o'tganda printer tayyor bo'lgan zahoti avtomatik 'Yengil CMYK Profilaktika' chop etish", 18, 106);
            cardAntiClog.Controls.AddRange(new Control[] { _chkAntiClogEnable, _numAntiClogDays, _chkAntiClogAutoPrint });

            // Card 3: General, Theme, AutoStart, Updates
            var cardSystem = new DarkCardPanel { Size = new Size(745, 286), Margin = new Padding(0, 0, 0, 12) };
            cardSystem.Controls.Add(new Label { Text = "Interfeys, Avto-zapusk va Yangilanishlar", Font = DarkTheme.FontSubheading, ForeColor = DarkTheme.TextPrimary, Location = new Point(16, 12), AutoSize = true });

            _chkLightTheme = MakeCheck("Yorug' mavzu (Light Mode) — o'chirilganda Qorong'i (Dark Mode) ishlaydi", 18, 42);
            _chkLightTheme.CheckedChanged += (s, e) =>
            {
                if (_storage.Settings.UseLightTheme != _chkLightTheme.Checked)
                {
                    _storage.Settings.UseLightTheme = _chkLightTheme.Checked;
                    _storage.SaveSettings();
                    DarkTheme.SetLightMode(_chkLightTheme.Checked);
                    ApplyThemeToAll();
                }
            };

            cardSystem.Controls.Add(new Label { Text = "Tekshirish oralig'i (soniya):", ForeColor = DarkTheme.TextSecondary, Location = new Point(18, 74), AutoSize = true });
            _numPollSeconds = MakeNumeric(2, 60, 5, 195, 71);
            _chkNotifications = MakeCheck("Windows bildirishnomalarini (notifications) ko'rsatish", 18, 104);
            _chkMinimizeOnClose = MakeCheck("Oyna yopilganda (X) dasturni o'chirmasdan soat yoniga (Tray) yashirish", 18, 132);

            _lblTaskSchedulerStatus = new Label
            {
                Text = "Task Scheduler (Admin avto-zapusk): tekshirilmoqda...",
                Font = DarkTheme.FontSubheading,
                ForeColor = DarkTheme.AccentText,
                Location = new Point(18, 166),
                AutoSize = true
            };

            _btnToggleAutoStart = new ModernButton { Text = "Admin Avto-zapuskni Yoqish", Role = ButtonRole.Success, Size = new Size(225, 34), Location = new Point(18, 196) };
            _btnToggleAutoStart.Click += (s, e) => ToggleTaskSchedulerAutoStart();

            var btnShortcut = new ModernButton { Text = "Ish Stoliga Yorliq (Desktop)", Role = ButtonRole.Secondary, Size = new Size(205, 34), Location = new Point(255, 196) };
            btnShortcut.Click += (s, e) =>
            {
                var res = TaskSchedulerService.CreateDesktopShortcut();
                ShowBanner(res.Message, !res.Success);
                _storage.AddLog(res.Success ? LogLevel.Success : LogLevel.Error, "Sozlamalar", "-", res.Message);
            };

            var btnSave = new ModernButton { Text = "Sozlamalarni Saqlash", Role = ButtonRole.Primary, Size = new Size(185, 34), Location = new Point(540, 196) };
            btnSave.Click += (s, e) => SaveSettingsFromUI();

            _lblUpdateStatus = new Label
            {
                Text = "Joriy versiya: v" + UpdateAndPromoService.CurrentVersion,
                Font = DarkTheme.FontSmall,
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(18, 246),
                AutoSize = true
            };

            var btnCheckUpdate = new ModernButton { Text = "Yangilanishni Tekshirish", Role = ButtonRole.Secondary, Size = new Size(185, 30), Location = new Point(365, 240) };
            btnCheckUpdate.Click += (s, e) => CheckForUpdatesAsync();

            _btnOpenUpdateUrl = new ModernButton { Text = "Yuklab Olish (GitHub)", Role = ButtonRole.Primary, Size = new Size(165, 30), Location = new Point(560, 240), Visible = false };
            _btnOpenUpdateUrl.Click += (s, e) => UpdateAndPromoService.OpenSafeUrl(_latestUpdateReleaseUrl);

            cardSystem.Controls.AddRange(new Control[]
            {
                _chkLightTheme, _numPollSeconds, _chkNotifications, _chkMinimizeOnClose,
                _lblTaskSchedulerStatus, _btnToggleAutoStart, btnShortcut, btnSave,
                _lblUpdateStatus, btnCheckUpdate, _btnOpenUpdateUrl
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

        private ModernButton MakeCustomButton(string text, Color normal, Color hover, int width)
        {
            return new ModernButton
            {
                Text = text,
                NormalColor = normal,
                HoverColor = hover,
                Width = width,
                Height = 34,
                Margin = new Padding(0, 0, 8, 8)
            };
        }

        private void ApplyThemeToAll()
        {
            DarkTheme.ApplyDarkTitleBar(this);
            BackColor = DarkTheme.BgWindow;
            ForeColor = DarkTheme.TextPrimary;

            _sidebar.BackColor = DarkTheme.BgSidebar;
            _brandPanel.BackColor = DarkTheme.BgSidebar;
            _navPanel.BackColor = DarkTheme.BgSidebar;
            _sideFooter.BackColor = DarkTheme.BgSidebar;

            _lblBrand.ForeColor = DarkTheme.TextPrimary;
            _lblBrandSub.ForeColor = DarkTheme.TextMuted;
            _lblTrayHintFooter.ForeColor = DarkTheme.TextMuted;

            _rightShell.BackColor = DarkTheme.BgWindow;
            _topBar.BackColor = DarkTheme.BgWindow;
            _contentHost.BackColor = DarkTheme.BgWindow;
            _promoHost.BackColor = DarkTheme.BgWindow;
            _statusBannerPanel.BackColor = DarkTheme.BgSidebar;

            _lblPageTitle.ForeColor = DarkTheme.TextPrimary;
            _lblSelPrinter.ForeColor = DarkTheme.TextSecondary;
            _cmbPrinters.BackColor = DarkTheme.BgCard;
            _cmbPrinters.ForeColor = DarkTheme.TextPrimary;

            _lblPromoBadge.BackColor = DarkTheme.Accent;
            _lblPromoTitle.ForeColor = DarkTheme.TextPrimary;
            _lblPromoSub.ForeColor = DarkTheme.TextSecondary;

            _trayMenu.BackColor = DarkTheme.BgCard;
            _trayMenu.ForeColor = DarkTheme.TextPrimary;
            _trayMenu.Renderer = new DarkMenuRenderer();

            foreach (var page in new[] { _pageDashboard, _pageQueue, _pageCleaning, _pageNetworkErrors, _pageStatsHistory, _pageSettings })
            {
                if (page != null) ApplyThemeToControlTree(page);
            }

            foreach (var grid in new[] { _gridQueue, _gridSnmpSupplies, _gridErrorGuides, _gridStats, _gridLogs })
            {
                if (grid != null) DarkTheme.StyleDataGrid(grid);
            }

            RenderSnapshotToUI();
            RefreshLogsGrid();
            Invalidate(true);
        }

        private void ApplyThemeToControlTree(Control root)
        {
            if (root is Panel && !(root is DarkCardPanel) && root != _heroDot)
            {
                root.BackColor = root.Parent is DarkCardPanel ? Color.Transparent : DarkTheme.BgWindow;
            }
            else if (root is TableLayoutPanel || root is FlowLayoutPanel)
            {
                root.BackColor = Color.Transparent;
            }
            else if (root is CheckBox)
            {
                root.ForeColor = DarkTheme.TextPrimary;
            }
            else if (root is TextBox || root is ComboBox || root is NumericUpDown)
            {
                root.BackColor = DarkTheme.BgInput;
                root.ForeColor = DarkTheme.TextPrimary;
            }
            else if (root is Label && root != _lblHeroBrandBadge && root != _lblHeroStatus && root != _lblKpiSpooler && root != _lblKpiJobs && root != _lblKpiAntiClog && root != _lblTaskSchedulerStatus && root != _lblAdminBadge && root != _lblSidebarSpooler)
            {
                if (root.Font != null && (root.Font.Bold || root.Font.Size >= 10f))
                    root.ForeColor = DarkTheme.TextPrimary;
                else
                    root.ForeColor = DarkTheme.TextSecondary;
            }

            foreach (Control child in root.Controls)
                ApplyThemeToControlTree(child);
        }

        private void SwitchPage(Panel target, NavButton navBtn, string title)
        {
            _contentHost.Controls.Clear();
            _contentHost.Controls.Add(target);
            _lblPageTitle.Text = title;

            foreach (var b in new[] { _navDashboard, _navQueue, _navCleaning, _navNetworkErrors, _navStatsHistory, _navSettings })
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

            _trayIcon.Icon = effectiveSeverity == HealthSeverity.Ok ? _iconOk : (effectiveSeverity == HealthSeverity.Warning ? _iconWarn : _iconError);
            string trayText = p != null
                ? ("PrinterGuard: " + p.Name + " — " + p.StatusSummary)
                : ("PrinterGuard: Spooler " + _lastSnapshot.SpoolerStatusText);
            _trayIcon.Text = trayText.Length > 63 ? trayText.Substring(0, 60) + "..." : trayText;

            _lblSidebarSpooler.Text = "Spooler: " + (_lastSnapshot.SpoolerRunning ? "Ishlamoqda" : "TO'XTAGAN!");
            _lblSidebarSpooler.ForeColor = _lastSnapshot.SpoolerRunning ? DarkTheme.Success : DarkTheme.Danger;

            Color sevColor = DarkTheme.SeverityColor(effectiveSeverity);
            _heroDot.Tag = sevColor;
            _heroDot.Invalidate();

            if (!_lastSnapshot.SpoolerRunning)
            {
                _lblHeroPrinter.Text = "Print Spooler xizmati to'xtagan!";
                _lblHeroBrandBadge.Text = "TIZIM";
                _lblHeroBrandBadge.BackColor = DarkTheme.Danger;
                _lblHeroStatus.Text = "XATOLIK — Printerlar bilan aloqa yo'q";
                _lblHeroStatus.ForeColor = DarkTheme.Danger;
                _lblHeroDetail.Text = "Windows Print Spooler xizmati ishlamayapti, shu sababli chop etish mumkin emas.";
                _lblHeroAdvice.Text = "Tavsiya: '1 Tugmada Tuzatish' tugmasini bosing.";
                _lblHeroMeta.Text = "Xizmat: Spooler = " + _lastSnapshot.SpoolerStatusText;
            }
            else if (p != null)
            {
                _lblHeroPrinter.Text = p.Name;
                _lblHeroBrandBadge.Text = p.BrandLabel + "  •  " + p.ConnectionLabel;
                _lblHeroBrandBadge.BackColor = DarkTheme.Accent;
                _lblHeroStatus.Location = new Point(_lblHeroBrandBadge.Right + 10, 47);
                _lblHeroStatus.Text = p.StatusSummary;
                _lblHeroStatus.ForeColor = sevColor;
                _lblHeroDetail.Text = p.DiagnosticDetails;
                _lblHeroAdvice.Text = "Tavsiya: " + p.RecommendedAction;
                _lblHeroMeta.Text = "Port: " + p.PortName + "   |   Drayver: " + p.DriverName;
            }
            else
            {
                _lblHeroPrinter.Text = "Printer topilmadi";
                _lblHeroBrandBadge.Text = "YO'Q";
                _lblHeroStatus.Text = "O'rnatilgan printer yo'q";
                _lblHeroStatus.ForeColor = DarkTheme.Warning;
                _lblHeroDetail.Text = "Windows tizimida faol printer aniqlanmadi.";
                _lblHeroAdvice.Text = "Printer kabeli / Wi-Fi va drayverini tekshiring.";
                _lblHeroMeta.Text = "";
            }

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

            if (p != null)
            {
                _lblCleanPrinterHint.Text = "Tanlangan printer: " + p.Name + "  [" + p.BrandLabel + " | " + p.ConnectionLabel + "]";
            }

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
                _lblKpiAntiClog.ForeColor = DarkTheme.AccentText;
                _lblCleanScheduleStatus.Text = "Avto-profilaktika faol: har " + interval + " kunda eslatadi.";
                return;
            }

            double daysPassed = (DateTime.Now - lastAct.Value).TotalDays;
            if (daysPassed >= interval)
            {
                _lblKpiAntiClog.Text = "Profilaktika kerak!";
                _lblKpiAntiClog.ForeColor = DarkTheme.Warning;
                _lblCleanScheduleStatus.Text = string.Format("Diqqat! Oxirgi chop etilganiga {0:0} kun bo'ldi (chegara: {1} kun). 'Yengil CMYK Profilaktika' chop eting.", daysPassed, interval);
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

            if (p != null && !p.IsVirtual && settings.EnableAntiClogMonitor)
            {
                DateTime? lastAct = _storage.GetLastPrinterActivityLocal(p.Name);
                if (!lastAct.HasValue)
                {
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

        // === Network, SNMP & Error Knowledge Base ===

        private void PrepopulateNetworkIp()
        {
            var p = GetSelectedPrinter();
            if (p != null && string.IsNullOrWhiteSpace(_txtNetworkIp.Text))
            {
                string ip = _network.ResolvePrinterIp(p);
                if (!string.IsNullOrWhiteSpace(ip)) _txtNetworkIp.Text = ip;
            }
        }

        private void RunNetworkSnmpCheckAsync()
        {
            var p = GetSelectedPrinter();
            string manualIp = _txtNetworkIp.Text;
            _lblNetworkSummary.Text = "Tarmoq aloqasi, portlar va SNMP siyoh/toner darajasi tekshirilmoqda...";

            Task.Run(() => _network.CheckNetworkPrinter(p, manualIp)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    var res = t.Result;
                    if (!string.IsNullOrWhiteSpace(res.TargetIp)) _txtNetworkIp.Text = res.TargetIp;
                    _lblNetworkSummary.Text = res.Summary;

                    _gridSnmpSupplies.Rows.Clear();
                    if (res.HardwarePageCount >= 0)
                    {
                        _gridSnmpSupplies.Rows.Add("Printer umumiy hisoblagichi (Hardware Counter)", res.HardwarePageCount.ToString("N0") + " sahifa", "SNMP Printer-MIB");
                    }
                    foreach (var s in res.Supplies)
                    {
                        string lvl = s.Percent >= 0 ? (s.Percent + "%") : "Noma'lum";
                        string note = s.Percent >= 0 && s.Percent <= 15 ? "Kam qolgan!" : "Normal";
                        int rIdx = _gridSnmpSupplies.Rows.Add(s.Name, lvl, note);
                        if (s.Percent >= 0 && s.Percent <= 15)
                            _gridSnmpSupplies.Rows[rIdx].DefaultCellStyle.ForeColor = DarkTheme.Warning;
                    }
                    if (_gridSnmpSupplies.Rows.Count == 0)
                    {
                        _gridSnmpSupplies.Rows.Add("SNMP ma'lumoti topilmadi", "-", res.PingSuccess ? "Printer SNMPv1 ni qo'llab-quvvatlamasligi mumkin" : "Tarmoq ulanishi yo'q");
                    }
                }));
            });
        }

        private void RunFixSharedNetworkAsync()
        {
            ShowBanner("Tarmoq printeri xatoliklari (0x0000011b / 0x00000709) tuzatilmoqda...", false);
            Task.Run(() => _network.FixSharedNetworkPrinterErrors()).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    ShowBanner(t.Result.Message, !t.Result.Success);
                    ShowTrayNotification("Tarmoq Tuzatish", t.Result.Message, t.Result.Success ? ToolTipIcon.Info : ToolTipIcon.Error);
                    TriggerPollAsync(false);
                }));
            });
        }

        private void RefreshErrorGuidesGrid()
        {
            if (_gridErrorGuides == null) return;
            string brand = _cmbBrandFilter.SelectedItem != null ? _cmbBrandFilter.SelectedItem.ToString() : "Barchasi";
            string query = _txtErrorSearch != null ? _txtErrorSearch.Text : "";
            var items = BrandDiagnosticsService.Search(brand, query);

            _gridErrorGuides.Rows.Clear();
            foreach (var item in items)
            {
                int idx = _gridErrorGuides.Rows.Add(item.Brand, item.CodeOrSymptom, item.Cause);
                _gridErrorGuides.Rows[idx].Tag = item;
            }
            if (_gridErrorGuides.Rows.Count > 0)
            {
                _gridErrorGuides.Rows[0].Selected = true;
                OnErrorGuideSelected();
            }
            else
            {
                _txtErrorSolution.Text = "Qidiruv bo'yicha xatolik topilmadi.";
                _btnGuideQuickFix.Visible = false;
            }
        }

        private void OnErrorGuideSelected()
        {
            if (_gridErrorGuides.SelectedRows.Count == 0) return;
            var item = _gridErrorGuides.SelectedRows[0].Tag as ErrorGuideItem;
            if (item == null) return;

            _txtErrorSolution.Text = "YECHIM (" + item.Brand + "): " + item.Solution;
            _selectedGuideActionKey = item.QuickActionKey ?? "";

            switch (_selectedGuideActionKey)
            {
                case "smart_fix":
                    _btnGuideQuickFix.Text = "1 Tugmada Tuzatish";
                    _btnGuideQuickFix.Visible = true;
                    break;
                case "hard_spooler":
                    _btnGuideQuickFix.Text = "Spooler Restart";
                    _btnGuideQuickFix.Visible = true;
                    break;
                case "net_fix":
                    _btnGuideQuickFix.Text = "Tarmoq Tuzatish";
                    _btnGuideQuickFix.Visible = true;
                    break;
                case "head_clean":
                    _btnGuideQuickFix.Text = "Golovka Chistkasi";
                    _btnGuideQuickFix.Visible = true;
                    break;
                case "nozzle":
                    _btnGuideQuickFix.Text = "Test Sahifa Chop Etish";
                    _btnGuideQuickFix.Visible = true;
                    break;
                default:
                    _btnGuideQuickFix.Visible = false;
                    break;
            }
        }

        private void RunSelectedGuideQuickAction()
        {
            switch (_selectedGuideActionKey)
            {
                case "smart_fix": RunSmartFixAsync(); break;
                case "hard_spooler": RunHardResetSpoolerAsync(); break;
                case "net_fix": RunFixSharedNetworkAsync(); break;
                case "head_clean": RunHeadCleaningAsync(false); break;
                case "nozzle": RunPrintPageAsync(CleaningPageMode.LaserMonoTest); break;
            }
        }

        // === Promo & Auto-Update ===

        private void LoadRemotePromoAsync()
        {
            _promoAndUpdate.FetchPromoAsync().ContinueWith(t =>
            {
                if (IsDisposed || t.Exception != null) return;
                var promo = t.Result;
                if (promo == null) return;

                BeginInvoke(new Action(() =>
                {
                    _activePromo = promo;
                    _promoHost.Visible = promo.Enabled;
                    _lblPromoBadge.Text = string.IsNullOrWhiteSpace(promo.Badge) ? "HAMKOR" : promo.Badge;
                    _lblPromoTitle.Text = promo.Title ?? "";
                    _lblPromoSub.Text = promo.Subtitle ?? "";
                    _btnPromoOpen.Text = string.IsNullOrWhiteSpace(promo.ButtonText) ? "Ochish" : promo.ButtonText;
                }));
            });
        }

        private void CheckForUpdatesAsync()
        {
            _lblUpdateStatus.Text = "GitHub orqali yangi versiya tekshirilmoqda...";
            _btnOpenUpdateUrl.Visible = false;

            _promoAndUpdate.CheckForUpdatesAsync().ContinueWith(t =>
            {
                if (IsDisposed) return;
                var res = t.Result;
                BeginInvoke(new Action(() =>
                {
                    _lblUpdateStatus.Text = res.Message;
                    _lblUpdateStatus.ForeColor = res.UpdateAvailable ? DarkTheme.Success : (res.Success ? DarkTheme.TextSecondary : DarkTheme.Warning);
                    if (res.UpdateAvailable && !string.IsNullOrWhiteSpace(res.ReleaseUrl))
                    {
                        _latestUpdateReleaseUrl = res.ReleaseUrl;
                        _btnOpenUpdateUrl.Visible = true;
                    }
                    ShowBanner(res.Message, !res.Success);
                }));
            });
        }

        private void RunFirstTimeQuickSetup()
        {
            _storage.Settings.OnboardingCompleted = true;
            _storage.SaveSettings();
            _welcomeCard.Visible = false;

            var shortcutRes = TaskSchedulerService.CreateDesktopShortcut();
            ToggleTaskSchedulerAutoStart();
            ShowBanner("Tezkor sozlash bajarildi: " + shortcutRes.Message, !shortcutRes.Success);
        }

        // === Standard Printer Actions ===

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
                    ShowBanner(t.Result.Message, !t.Result.Success);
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
                    ShowBanner(t.Result.Message, !t.Result.Success);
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

        private void RefreshStatsGrid()
        {
            if (_gridStats == null) return;
            var list = _storage.GetUsageStatsSnapshot();
            _gridStats.Rows.Clear();
            foreach (var st in list)
            {
                _gridStats.Rows.Add(st.PrinterName, st.TotalJobsCompleted, st.TotalPagesEstimated, st.TotalCleanings);
            }
            if (_gridStats.Rows.Count == 0)
            {
                _gridStats.Rows.Add("Hali statistika yig'ilmagan", "-", "-", "-");
            }
        }

        private void RunExportLogsCsv()
        {
            using (var sfd = new SaveFileDialog())
            {
                sfd.Filter = "CSV fayl (*.csv)|*.csv";
                sfd.FileName = "PrinterGuard_Tarix_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    _storage.ExportHistoryCsv(sfd.FileName);
                    ShowBanner("Tarix eksport qilindi: " + sfd.FileName, false);
                }
            }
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
                    if (_pageStatsHistory.Parent == _contentHost)
                    {
                        RefreshLogsGrid();
                        RefreshStatsGrid();
                    }
                }));
            }
            catch { }
        }

        private void RefreshSettingsUI()
        {
            var s = _storage.Settings;
            _chkLightTheme.Checked = s.UseLightTheme;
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
            _btnToggleAutoStart.Role = enabled ? ButtonRole.Danger : ButtonRole.Success;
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
            s.UseLightTheme = _chkLightTheme.Checked;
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
            _lblStatusBanner.ForeColor = isError ? DarkTheme.Danger : DarkTheme.AccentText;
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
