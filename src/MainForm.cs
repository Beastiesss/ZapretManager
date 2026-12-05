// Zapret Manager — современный переработанный WinForms интерфейс (Dark / Light темы,
// боковая навигация, менеджер версий, автообновление, Smart Auto-Select без разрыва сети,
// редактор списков доменов, профиль и живые индикаторы пинга).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class MainForm : Form
    {
        // ---------- состояние и таймеры ----------
        readonly bool startedInTray;
        readonly bool autoSelectOnStart;
        bool forceClose;
        bool trayHintShown;
        bool busy;
        bool suppressSettingEvents;

        readonly NotifyIcon tray;
        ToolStripMenuItem trayToggle;
        ToolStripMenuItem trayService;
        ToolStripMenuItem trayStrategies;

        readonly System.Windows.Forms.Timer statusTimer;
        readonly System.Windows.Forms.Timer logTimer;
        readonly System.Windows.Forms.Timer probeAutoTimer;
        readonly System.Windows.Forms.Timer livePingTimer;
        bool livePingBusy;

        readonly StringWriter logBuffer = new StringWriter();
        readonly object logLock = new object();

        // ---------- пасхалка с коробочкой и котиком ----------
        CatPawButton btnCatPaw;
        CatBoxControl catBox;
        CatOverlayWindow catOverlay;

        // ---------- каркас интерфейса ----------
        const int SidebarWidth = 64;
        ToolTip sidebarTip;
        ParticleHostPanel sidebarPanel;
        ParticleHostPanel sidebarHeader;
        PictureBox pbBrand;
        ParticleHostPanel sidebarNavPanel;
        System.Windows.Forms.Timer navAnimTimer;
        float navIndicatorY = 14f;
        float navIndicatorTargetY = 14f;
        ParticleHostPanel sidebarFooter;
        AnimatedPowerButton btnSidePower;
        string sideStatusText = "Проверка…";
        string sideDetailText = "";

        ParticleHostPanel headerPanel;
        Label lblPageTitle;
        Label lblPageSubtitle;
        Label lblPillDiscord;
        Label lblPillYouTube;

        ParticleHostPanel contentHost;
        readonly ParticleField particles = new ParticleField();
        ParticleOverlayForm particleOverlay;
        ToastManager toasts;
        StatusStrip statusBar;
        ToolStripStatusLabel statusLeft;
        ToolStripStatusLabel statusRight;

        readonly List<NavEntry> navEntries = new List<NavEntry>();
        int currentPageIndex = 0;

        readonly Stopwatch navAnimClock = new Stopwatch();
        long navAnimLastTicks;
        HelpTooltipPopup probeDetailPopup;
        string probeDetailLastKey;
        readonly Dictionary<ListViewItem, ProbeResult> probeRowResults = new Dictionary<ListViewItem, ProbeResult>();
        Panel pageBypass;
        AnimatedPowerButton btnHeroPower;
        Label lblHeroStatus;
        Label lblHeroDetail;
        Button btnStart, btnStop, btnRestart, btnInstall, btnRemove, btnSmartSelect;
        ListBox listStrategies;
        Label lblStrategyPath;
        ComboBox cmbFakeDiscord, cmbFakeGame;
        Button btnApplyFakes, btnResetFakes;
        CheckBox chkGameAll, chkGameTcp, chkGameUdp;
        TextBox txtTcp, txtUdp;
        Button btnGameApply, btnGameReset;
        ComboBox cmbIpset;
        Button btnIpsetApply, btnIpsetReset, btnIpsetUpdate;
        ComboBox cmbYoutubeWs;
        Button btnYoutubeWsApply, btnYoutubeWsReset;
        Label lblYoutubeWsStatus;
        string savedFakeDiscord = "";
        string savedFakeGame = "";
        string savedGameMode = "disabled";
        string savedGameTcp = "1024-65535";
        string savedGameUdp = "1024-65535";
        int savedIpsetIndex = 1;
        int savedYoutubeWsIndex = 2;

        // ---------- страница 1: Тестирование ----------
        Panel pageProbe;
        ListView lvProbe;
        PingSparklineControl sparkline;
        Button btnProbeRun, btnProbeCancel;
        Label lblProbeSummary;
        ListView lvStrategies;
        Button btnCompareRun, btnCompareCancel, btnCompareApply, btnCompareStability;
        ComboBox cmbCompareVersion;
        List<ZapretVersionInfo> compareVersionItems = new List<ZapretVersionInfo>();
        bool suppressCompareVersionEvent;
        readonly Dictionary<string, List<ProbeResult>> compareRowDetails = new Dictionary<string, List<ProbeResult>>(StringComparer.OrdinalIgnoreCase);
        HelpTooltipPopup compareDetailPopup;
        string compareDetailLastKey;
        CancellationTokenSource probeCts;
        CancellationTokenSource compareCts;
        readonly Dictionary<string, DateTime> trayAlerted = new Dictionary<string, DateTime>();
        long lastProbeOk = -1, lastProbeTotal = -1;
        long lastDiscordMs = -1, lastYouTubeMs = -1;
        bool lastDiscordOk, lastYouTubeOk;
        bool hasPingSnapshot;

        // ---------- страница 2: Списки доменов ----------
        Panel pageLists;
        TextBox txtGeneralUser;
        TextBox txtExcludeUser;
        Button btnSaveGeneralUser, btnSaveExcludeUser;
        Label lblListsHint;

        // ---------- страница 3: Версии Zapret ----------
        Panel pageVersions;
        ListView lvVersions;
        Button btnVerAddArchive, btnVerAddFolder, btnVerAutoUpdate;
        Button btnVerActivate, btnVerOpenDir, btnVerDelete, btnVerRefresh;
        LinkLabel lnkFlowseal;
        ProgressBar pbUpdate;
        Label lblUpdateStatus;
        CancellationTokenSource updateCts;

        // ---------- страница 4: Служба и система ----------
        Panel pageService;
        Label lblServiceDetails;
        Button btnSvcInstall, btnSvcRestart, btnSvcStop, btnSvcRemove, btnSvcRefresh;
        Label lblConflictsStatus;
        FlowLayoutPanel conflictsChipsPanel;
        Button btnConflictsScan, btnConflictsUnloadSelected, btnConflictsUnload, btnConflictsIgnore;
        List<ConflictItem> lastConflicts = new List<ConflictItem>();
        readonly HashSet<string> selectedConflictKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> knownConflictKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool conflictsIgnoredThisSession;
        Button btnSvcDiag, btnSvcTests, btnSvcHosts, btnSvcRestartDiscord, btnSvcCache;
        Button btnProfileExport, btnProfileImport;

        // ---------- страница 5: Настройки ----------
        Panel pageSettings;
        Button btnOpenThemePicker;
        Label lblCurrentThemeName;
        CheckBox chkAutostart, chkSelfAutoUpdate, chkAutoUpdate, chkProbeAuto, chkWatchdog;
        Button btnSelfUpdate, btnOpenAppDir, btnOpenDataDir, btnOpenLogsDir, btnAbout;
        GitHubReleaseInfo pendingSelfUpdate;
        System.Windows.Forms.Timer updateBadgeTimer;
        double updateBadgePhase;
        bool selfUpdateRunning;

        // ---------- умный Watchdog ----------
        int watchdogFailStreak;
        bool watchdogRunning;
        DateTime lastWatchdogNotify = DateTime.MinValue;
        string pendingSuggestedStrategy;

        // ---------- страница 6: Лог ----------
        Panel pageLog;
        RichTextBox txtLog;
        Button btnLogSave, btnLogClear;

        // ---------- страница 7: О программе ----------
        Panel pageAbout;
        readonly List<LinkLabel> allLinks = new List<LinkLabel>();

        // ---------- справочные коллекции для темизации ----------
        readonly List<Label> primaryLabels = new List<Label>();
        readonly List<Label> secondaryLabels = new List<Label>();
        readonly List<Button> allButtons = new List<Button>();
        readonly List<Panel> cardPanels = new List<Panel>();
        readonly List<Control> inputControls = new List<Control>();
        readonly List<CheckBox> allCheckBoxes = new List<CheckBox>();

        sealed class SidebarNavButton : Control
        {
            public string NavTitle = "";
            public Image NavIcon;
            public bool IsActive;
            bool isHovered;

            public SidebarNavButton()
            {
                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.Selectable, true);
                Cursor = Cursors.Hand;
                Font = new Font("Segoe UI Semibold", 9.5f);
                Height = 42;
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                isHovered = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                isHovered = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Color bg = IsActive ? p.BgSelected : (isHovered ? p.BgHover : p.BgSidebar);
                Color fg = IsActive ? p.Accent : p.TextSecondary;

                using (SolidBrush br = new SolidBrush(bg))
                    e.Graphics.FillRectangle(br, ClientRectangle);

                if (IsActive)
                {
                    using (Pen pen = new Pen(p.Accent, 1f))
                        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }

                // Иконка 18x18 всегда на фиксированной оси X=15 (8 + 15 + 9 = 32 px — точный центр панели 64 px)
                if (NavIcon != null)
                {
                    int iconX = 15;
                    int iconY = (Height - NavIcon.Height) / 2;
                    e.Graphics.DrawImage(NavIcon, iconX, iconY, NavIcon.Width, NavIcon.Height);
                }

                base.OnPaint(e);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && NavIcon != null)
                {
                    NavIcon.Dispose();
                    NavIcon = null;
                }
                base.Dispose(disposing);
            }
        }

        sealed class NavEntry
        {
            public string Title;
            public string Subtitle;
            public GlyphKind Icon;
            public SidebarNavButton Button;
            public Panel Page;
        }

        sealed class CompareRow
        {
            public string Name;
            public bool Ok;
            public bool DiscordOk;
            public bool YouTubeOk;
            public int OkCount;
            public long AvgMs = -1;
            public int StabilityPct = -1;
            public long JitterMs = -1;
            public string State;

            public string StabilityText
            {
                get
                {
                    if (StabilityPct < 0) return "—";
                    return JitterMs >= 0
                        ? string.Format("{0}% (±{1} мс)", StabilityPct, JitterMs)
                        : StabilityPct + "%";
                }
            }
        }

        public MainForm(string[] args, bool runAutoSelectOnStart = false)
        {
            startedInTray = Array.IndexOf(args, "--tray") >= 0;
            autoSelectOnStart = runAutoSelectOnStart;

            Text = "Zapret Manager";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1100, 800);
            MinimumSize = new Size(980, 780);
            Font = new Font("Segoe UI", 9.2f);
            DoubleBuffered = true;
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            BuildLayout();
            toasts = new ToastManager(this, bottomOffset: 34);
            BuildPages();
            RegisterNavPages();

            // Системный трей
            tray = new NotifyIcon();
            try { tray.Icon = AppIcons.GetTrayIcon(TrayIconState.Stopped); } catch { tray.Icon = SystemIcons.Application; }
            tray.Text = "Zapret Manager";
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowFromTray(); };
            tray.BalloonTipClicked += delegate
            {
                if (!string.IsNullOrEmpty(pendingSuggestedStrategy))
                {
                    string pick = pendingSuggestedStrategy;
                    pendingSuggestedStrategy = null;
                    ApplyStrategyByName(pick);
                }
            };

            ContextMenuStrip trayMenu = new ContextMenuStrip();
            trayToggle = new ToolStripMenuItem("Запустить обход", null, delegate { TrayToggle(); });
            trayService = new ToolStripMenuItem("Служба: …", null, delegate { TrayService(); });
            trayStrategies = new ToolStripMenuItem("Стратегия");
            trayStrategies.DropDownOpening += delegate { RebuildTrayStrategiesMenu(); };
            trayMenu.Items.Add(new ToolStripMenuItem("Открыть окно", null, delegate { ShowFromTray(); }));
            trayMenu.Items.Add(new ToolStripMenuItem("Статус", null, delegate { tray.ShowBalloonTip(5000, "Zapret Manager", BuildTrayStatusText(), ToolTipIcon.Info); }));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(trayStrategies);
            trayMenu.Items.Add(trayService);
            trayMenu.Items.Add(trayToggle);
            trayMenu.Items.Add(new ToolStripMenuItem("Проверить пинг сервисов", null, delegate { StartProbe(); }));
            trayMenu.Items.Add(new ToolStripMenuItem("Перезапустить Discord", null, delegate { RunTask(ProfileManager.RestartDiscord, "Перезапуск Discord"); }));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(new ToolStripMenuItem("Выход", null, delegate { forceClose = true; Close(); }));
            tray.ContextMenuStrip = trayMenu;

            // Таймеры
            logTimer = new System.Windows.Forms.Timer { Interval = 150 };
            logTimer.Tick += delegate { FlushLog(); };
            logTimer.Start();
            Log.Message += delegate(string t, LogKind k) { AppendLog(t, k); };

            probeAutoTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
            probeAutoTimer.Tick += delegate { if (chkProbeAuto != null && chkProbeAuto.Checked) StartProbe(); };
            probeAutoTimer.Start();

            statusTimer = new System.Windows.Forms.Timer { Interval = 3000 };
            statusTimer.Tick += delegate { RefreshStatus(); };
            statusTimer.Start();

            livePingTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            livePingTimer.Tick += delegate { TickLivePing(); };
            livePingTimer.Start();

            HandleCreated += delegate { Theme.ApplyTitleBar(this, Theme.Current); };
            Load += OnFormLoad;
            FormClosing += OnFormClosing;
            Resize += delegate { if (particleOverlay != null) particleOverlay.SyncVisibility(); };

            ApplyTheme();
            SwitchPage(Zapret.HasActiveVersion ? 0 : 3);
        }

        void OnFormLoad(object sender, EventArgs e)
        {
            Theme.ApplyTitleBar(this, Theme.Current);
            Theme.ApplyNativeScrollbars(this, Theme.Current);
            LoadAllUiState();
            RefreshStatus();
            if (particleOverlay != null) particleOverlay.SyncVisibility();
            Log.Write("Zapret Manager запущен (активная версия: " + Zapret.LocalVersion + ").", LogKind.Info);

            // Автозапуск обхода выполняется ТОЛЬКО если пользователь сам ранее включил обход
            if (Settings.GetBool("BypassDesired", false) && Zapret.HasActiveVersion)
            {
                string savedStrat = Settings.Get("LastStrategy", "");
                if (!string.IsNullOrEmpty(savedStrat))
                {
                    Task.Run(delegate
                    {
                        if (!Zapret.IsWinwsRunning())
                        {
                            Log.Write("Восстановление включённого состояния обхода (" + savedStrat + ")…", LogKind.Info);
                            Zapret.StartBypass(savedStrat);
                            BeginUi(RefreshStatus);
                        }
                    });
                }
            }

            if (!startedInTray)
            {
                // Показ окна «Что нового» один раз при первом запуске новой версии
                System.Windows.Forms.Timer tWhatsNew = new System.Windows.Forms.Timer { Interval = 350 };
                tWhatsNew.Tick += delegate { tWhatsNew.Stop(); tWhatsNew.Dispose(); WhatsNewDialog.ShowIfNeeded(this); };
                tWhatsNew.Start();

                // Тихая проверка сторонних конфликтующих сервисов при старте
                System.Windows.Forms.Timer tc = new System.Windows.Forms.Timer { Interval = 2200 };
                tc.Tick += delegate { tc.Stop(); tc.Dispose(); ScanConflictsAsync(showToast: true); };
                tc.Start();

                if (autoSelectOnStart && Zapret.HasActiveVersion)
                {
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 600 };
                    t.Tick += delegate { t.Stop(); t.Dispose(); StartSmartAutoSelect(fromWizard: true); };
                    t.Start();
                }
                else
                {
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1500 };
                    t.Tick += delegate { t.Stop(); t.Dispose(); StartProbe(); };
                    t.Start();
                }
            }

            // Фоновая проверка обновлений Zapret Manager при запуске (работает и в трее)
            System.Windows.Forms.Timer tUpd = new System.Windows.Forms.Timer { Interval = 3000 };
            tUpd.Tick += delegate { tUpd.Stop(); tUpd.Dispose(); CheckSelfUpdateOnStartupAsync(); };
            tUpd.Start();
        }

        // =================================================================
        // Базовый каркас: Sidebar + Header + Content + StatusStrip
        // =================================================================
        void BuildLayout()
        {
            // Нижняя строка состояния
            statusBar = new StatusStrip { SizingGrip = false };
            statusLeft = new ToolStripStatusLabel("Готово") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            statusRight = new ToolStripStatusLabel("Zapret: " + Zapret.LocalVersion);
            statusBar.Items.Add(statusLeft);
            statusBar.Items.Add(statusRight);

            // Фиксированная компактная боковая панель 64 px (все иконки выровнены строго по оси X = 32 px)
            sidebarTip = new ToolTip { InitialDelay = 250, ReshowDelay = 120, AutoPopDelay = 4000 };
            sidebarPanel = new ParticleHostPanel { Dock = DockStyle.Left, Width = SidebarWidth, Padding = new Padding(0) };
            sidebarPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawLine(pen, sidebarPanel.Width - 1, 0, sidebarPanel.Width - 1, sidebarPanel.Height);
            };

            sidebarHeader = new ParticleHostPanel { Dock = DockStyle.Top, Height = 64, Padding = new Padding(0) };
            pbBrand = new PictureBox
            {
                Location = new Point(14, 14),
                Size = new Size(36, 36),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Image = AppIcons.GetBrandBitmap(36)
            };
            sidebarTip.SetToolTip(pbBrand, "Zapret Manager  v" + SelfUpdater.CurrentVersion);
            sidebarHeader.Controls.Add(pbBrand);

            sidebarFooter = new ParticleHostPanel { Dock = DockStyle.Bottom, Height = 68, Padding = new Padding(0) };
            btnSidePower = new AnimatedPowerButton
            {
                Location = new Point(13, 15),
                Size = new Size(38, 38)
            };
            // Обход переключается строго по нажатию на кнопку питания
            btnSidePower.Click += delegate { ToggleBypassQuick(); };
            sidebarFooter.Controls.Add(btnSidePower);

            sidebarNavPanel = new ParticleHostPanel { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 6), AutoScroll = false };
            sidebarNavPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                if (currentPageIndex < 0 || currentPageIndex >= navEntries.Count) return;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (SolidBrush br = new SolidBrush(Theme.Current.Accent))
                {
                    float y = navIndicatorY;
                    using (System.Drawing.Drawing2D.GraphicsPath gp = new System.Drawing.Drawing2D.GraphicsPath())
                    {
                        float x = 3f, w = 3.2f, h = 24f, r = 1.5f;
                        gp.AddArc(x, y, r * 2f, r * 2f, 180, 90);
                        gp.AddArc(x + w - r * 2f, y, r * 2f, r * 2f, 270, 90);
                        gp.AddArc(x + w - r * 2f, y + h - r * 2f, r * 2f, r * 2f, 0, 90);
                        gp.AddArc(x, y + h - r * 2f, r * 2f, r * 2f, 90, 90);
                        gp.CloseFigure();
                        e.Graphics.FillPath(br, gp);
                    }
                }
            };
            navAnimTimer = new System.Windows.Forms.Timer { Interval = 8 }; // ~120 FPS без MoveWindow
            navAnimTimer.Tick += delegate
            {
                long now = navAnimClock.ElapsedTicks;
                double dt = (double)(now - navAnimLastTicks) / Stopwatch.Frequency;
                navAnimLastTicks = now;
                if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 120.0;

                float diff = navIndicatorTargetY - navIndicatorY;
                if (Math.Abs(diff) < 0.35f)
                {
                    navIndicatorY = navIndicatorTargetY;
                    navAnimTimer.Stop();
                    navAnimClock.Stop();
                }
                else
                {
                    float k = (float)(1.0 - Math.Exp(-24.0 * dt));
                    navIndicatorY += diff * k;
                }
                sidebarNavPanel.Invalidate(new Rectangle(0, 0, 10, sidebarNavPanel.Height));
            };

            sidebarPanel.Controls.Add(sidebarNavPanel);
            sidebarPanel.Controls.Add(sidebarFooter);
            sidebarPanel.Controls.Add(sidebarHeader);

            // Правая часть (Header + Content)
            Panel rightWrap = new Panel { Dock = DockStyle.Fill };

            headerPanel = new ParticleHostPanel { Dock = DockStyle.Top, Height = 68, Padding = new Padding(20, 12, 20, 10) };
            lblPageTitle = RegisterPrimary(new Label
            {
                Text = "Обход",
                Font = new Font("Segoe UI Semibold", 14.5f),
                Location = new Point(22, 10),
                AutoSize = true,
                BackColor = Color.Transparent
            });
            lblPageSubtitle = RegisterSecondary(new Label
            {
                Text = "Управление стратегиями и фильтрами zapret-discord-youtube",
                Font = new Font("Segoe UI", 8.8f),
                Location = new Point(23, 39),
                AutoSize = true,
                BackColor = Color.Transparent
            });

            lblPillYouTube = new Label
            {
                Text = "YouTube: …",
                Font = new Font("Segoe UI Semibold", 8.6f),
                Size = new Size(124, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            lblPillYouTube.Click += delegate { SwitchPage(1); StartProbe(); };

            lblPillDiscord = new Label
            {
                Text = "Discord: …",
                Font = new Font("Segoe UI Semibold", 8.6f),
                Size = new Size(124, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            lblPillDiscord.Click += delegate { SwitchPage(1); StartProbe(); };

            headerPanel.Controls.Add(lblPageTitle);
            headerPanel.Controls.Add(lblPageSubtitle);
            headerPanel.Controls.Add(lblPillDiscord);
            headerPanel.Controls.Add(lblPillYouTube);
            headerPanel.Resize += delegate
            {
                lblPillYouTube.Location = new Point(headerPanel.ClientSize.Width - 144, 20);
                lblPillDiscord.Location = new Point(headerPanel.ClientSize.Width - 276, 20);
            };

            contentHost = new ParticleHostPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 14) };
            particleOverlay = new ParticleOverlayForm(this, particles) { OverlayOpacity = 0.54f };

            rightWrap.Controls.Add(contentHost);
            rightWrap.Controls.Add(headerPanel);

            Controls.Add(rightWrap);
            Controls.Add(sidebarPanel);
            Controls.Add(statusBar);
        }

        void BuildPages()
        {
            pageBypass = BuildBypassPage();
            pageProbe = BuildProbePage();
            pageLists = BuildListsPage();
            pageVersions = BuildVersionsPage();
            pageService = BuildServicePage();
            pageSettings = BuildSettingsPage();
            pageLog = BuildLogPage();
            pageAbout = BuildAboutPage();
        }

        void RegisterNavPages()
        {
            AddNav("Обход", "Управление стратегиями, службой и фильтрами обхода", GlyphKind.Shield, pageBypass);
            AddNav("Тестирование", "Проверка доступности Discord / YouTube", GlyphKind.Pulse, pageProbe);
            AddNav("Списки доменов", "Пользовательские домены для обхода и исключения", GlyphKind.Folder, pageLists);
            AddNav("Версии Zapret", "", GlyphKind.Package, pageVersions);
            AddNav("Служба и система", "", GlyphKind.Service, pageService);
            // Значок предупреждения справа в пункте «Служба и система» при наличии неигнорированных конфликтов
            SidebarNavButton svcNavBtn = navEntries[4].Button;
            svcNavBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                if (lastConflicts.Count > 0 && !conflictsIgnoredThisSession)
                {
                    int sz = 12;
                    using (Bitmap warnIcon = AppIcons.RenderGlyph(GlyphKind.Warning, sz, Theme.Current.Warning))
                    {
                        int x = svcNavBtn.Width - sz - 3;
                        int y = 4;
                        e.Graphics.DrawImage(warnIcon, x, y, sz, sz);
                    }
                }
            };
            AddNav("Настройки", "", GlyphKind.Settings, pageSettings);
            // Прыгающий значок уведомления о новой версии справа в пункте «Настройки» (когда автообновление выключено)
            SidebarNavButton settingsNavBtn = navEntries[5].Button;
            settingsNavBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                if (pendingSelfUpdate != null)
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    int bounce = (int)Math.Round(Math.Abs(Math.Sin(updateBadgePhase)) * 3.0);
                    int size = 12;
                    int x = settingsNavBtn.Width - size - 3;
                    int y = 5 - bounce;
                    using (SolidBrush br = new SolidBrush(Theme.Current.Accent))
                        e.Graphics.FillEllipse(br, x, y, size, size);
                    // Белая стрелка вверх внутри значка уведомления
                    using (Pen pen = new Pen(Color.White, 1.4f)
                    {
                        StartCap = System.Drawing.Drawing2D.LineCap.Round,
                        EndCap = System.Drawing.Drawing2D.LineCap.Round,
                        LineJoin = System.Drawing.Drawing2D.LineJoin.Round
                    })
                    {
                        float cx = x + size / 2f;
                        float topY = y + size * 0.27f;
                        float botY = y + size * 0.72f;
                        float wing = size * 0.2f;
                        e.Graphics.DrawLine(pen, cx, botY, cx, topY);
                        e.Graphics.DrawLines(pen, new[]
                        {
                            new PointF(cx - wing, topY + wing),
                            new PointF(cx, topY),
                            new PointF(cx + wing, topY + wing)
                        });
                    }
                }
            };
            AddNav("Лог", "Подробный журнал операций и ошибок", GlyphKind.Terminal, pageLog);
            AddNav("О программе", "Описание Zapret Manager, обратная связь и вопрос-ответ", GlyphKind.Info, pageAbout);

            catOverlay = new CatOverlayWindow(this, particles, catBox);
            catOverlay.CatBanished += delegate
            {
                if (btnCatPaw != null)
                {
                    btnCatPaw.MarkBanished();
                    if (sidebarTip != null)
                        sidebarTip.SetToolTip(btnCatPaw, "Котик убежал до перезапуска программы");
                }
            };
        }

        void AddNav(string title, string subtitle, GlyphKind icon, Panel page)
        {
            int idx = navEntries.Count;
            SidebarNavButton btn = new SidebarNavButton
            {
                NavTitle = title,
                Tag = "nav",
                Dock = DockStyle.Top,
                Height = 42
            };
            btn.Click += delegate { SwitchPage(idx); };
            if (sidebarTip != null) sidebarTip.SetToolTip(btn, title);

            // В WinForms DockStyle.Top укладывает элементы снизу вверх — добавляем в обратном порядке через BringToFront
            sidebarNavPanel.Controls.Add(btn);
            btn.BringToFront();

            page.Dock = DockStyle.Fill;
            page.Visible = false;
            if (page is ParticleHostPanel php) php.Particles = null;
            contentHost.Controls.Add(page);

            navEntries.Add(new NavEntry
            {
                Title = title,
                Subtitle = subtitle,
                Icon = icon,
                Button = btn,
                Page = page
            });
        }

        void SwitchPage(int index)
        {
            if (index < 0 || index >= navEntries.Count) return;
            currentPageIndex = index;
            for (int i = 0; i < navEntries.Count; i++)
            {
                bool active = i == index;
                navEntries[i].Page.Visible = active;
                if (active)
                {
                    lblPageTitle.Text = navEntries[i].Title;
                    bool hasSub = !string.IsNullOrWhiteSpace(navEntries[i].Subtitle);
                    lblPageSubtitle.Text = navEntries[i].Subtitle;
                    lblPageSubtitle.Visible = hasSub;
                    lblPageTitle.Location = hasSub ? new Point(22, 10) : new Point(22, 18);
                    Theme.ApplyNativeScrollbars(navEntries[i].Page, Theme.Current);
                }
            }
            UpdateNavStyles();
            if (index == 2) LoadUserListsIntoUi();
            if (index == 3) RefreshVersionsList();
            if (index == 4) { RefreshServiceDetails(); ScanConflictsAsync(showToast: false); }
        }

        void UpdateNavStyles()
        {
            ThemePalette p = Theme.Current;
            for (int i = 0; i < navEntries.Count; i++)
            {
                NavEntry e = navEntries[i];
                bool active = i == currentPageIndex;
                e.Button.IsActive = active;
                Image old = e.Button.NavIcon;
                e.Button.NavIcon = AppIcons.RenderGlyph(e.Icon, 18, active ? p.Accent : p.TextSecondary);
                if (old != null) old.Dispose();
                e.Button.Invalidate();
            }
            if (sidebarNavPanel != null && currentPageIndex >= 0 && currentPageIndex < navEntries.Count)
            {
                Control activeBtn = navEntries[currentPageIndex].Button;
                float newTarget = activeBtn.Top + (activeBtn.Height - 24f) / 2f;
                if (navIndicatorY <= 0.01f && navIndicatorTargetY <= 0.01f)
                    navIndicatorY = newTarget;
                navIndicatorTargetY = newTarget;
                if (!navAnimClock.IsRunning)
                {
                    navAnimClock.Restart();
                    navAnimLastTicks = 0;
                }
                if (!navAnimTimer.Enabled) navAnimTimer.Start();
                sidebarNavPanel.Invalidate(new Rectangle(0, 0, 10, sidebarNavPanel.Height));
            }
        }

        void UpdateSidebarPowerTooltip()
        {
            if (sidebarTip == null || btnSidePower == null) return;
            string detail = !string.IsNullOrEmpty(sideDetailText)
                ? " — " + sideDetailText.Replace("\n", " ")
                : "";
            sidebarTip.SetToolTip(btnSidePower, (sideStatusText ?? "Обход") + detail);
        }

        // =================================================================
        // Страница 0: Обход
        // =================================================================
        Panel BuildBypassPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = true, Particles = particles };

            // Карточка быстрого управления и статуса
            Panel heroCard = RegisterCard(Theme.CreateCard(14));
            heroCard.Dock = DockStyle.Top;
            heroCard.Height = 132;

            btnHeroPower = new AnimatedPowerButton
            {
                Location = new Point(14, 16),
                Size = new Size(52, 52)
            };
            btnHeroPower.Click += delegate { ToggleBypassQuick(); };
            lblHeroStatus = RegisterPrimary(new Label
            {
                Text = "Обход выключен",
                Font = new Font("Segoe UI Semibold", 13f),
                Location = new Point(76, 14),
                Size = new Size(340, 26)
            });
            lblHeroDetail = RegisterSecondary(new Label
            {
                Text = "Выберите стратегию или запустите автоподбор.",
                Font = new Font("Segoe UI", 8.8f),
                Location = new Point(76, 42),
                Size = new Size(420, 34)
            });

            btnSmartSelect = RegisterButton(Theme.CreateButton("Автоподбор лучшей стратегии", primary: true));
            btnSmartSelect.Size = new Size(246, 38);
            btnSmartSelect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSmartSelect.Click += delegate { StartSmartAutoSelect(fromWizard: false); };

            FlowLayoutPanel actionRow = new FlowLayoutPanel
            {
                Location = new Point(14, 86),
                Height = 40,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight
            };
            btnStart = RegisterButton(Theme.CreateButton("Запустить", primary: true));
            btnStart.Width = 118;
            btnStart.Click += delegate { StartSelectedStrategy(); };

            btnStop = RegisterButton(Theme.CreateButton("Остановить", customAccent: Color.FromArgb(220, 38, 38)));
            btnStop.Width = 118;
            btnStop.Click += delegate { Settings.SetBool("BypassDesired", false); RunTask(() => { Zapret.StopBypass(); return true; }, "Остановка обхода"); };

            btnRestart = RegisterButton(Theme.CreateButton("Перезапустить"));
            btnRestart.Width = 128;
            btnRestart.Click += delegate { RunTask(Zapret.Restart, "Перезапуск обхода"); };

            btnInstall = RegisterButton(Theme.CreateButton("Установить службу"));
            btnInstall.Width = 150;
            btnInstall.Click += delegate
            {
                if (listStrategies.SelectedItem != null)
                {
                    Settings.SetBool("BypassDesired", true);
                    RunTask(() => Zapret.InstallService((string)listStrategies.SelectedItem), "Установка службы");
                }
            };

            btnRemove = RegisterButton(Theme.CreateButton("Удалить службу"));
            btnRemove.Width = 136;
            btnRemove.Click += delegate
            {
                if (Confirm("Удалить службу zapret и выгрузить WinDivert?"))
                    RunTask(() => { Zapret.RemoveServices(); return true; }, "Удаление службы");
            };

            foreach (Button b in new[] { btnStart, btnStop, btnRestart, btnInstall, btnRemove })
            {
                b.Margin = new Padding(0, 0, 8, 0);
                actionRow.Controls.Add(b);
            }

            heroCard.Controls.Add(btnHeroPower);
            heroCard.Controls.Add(lblHeroStatus);
            heroCard.Controls.Add(lblHeroDetail);
            heroCard.Controls.Add(btnSmartSelect);
            heroCard.Controls.Add(actionRow);
            heroCard.Resize += delegate
            {
                btnSmartSelect.Location = new Point(heroCard.ClientSize.Width - btnSmartSelect.Width - 16, 18);
                actionRow.Width = heroCard.ClientSize.Width - 28;
            };

            // Нижняя сетка: Стратегии слева, фильтры справа
            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 10, 0, 0)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Карточка стратегий
            Panel stratCard = RegisterCard(Theme.CreateCard(14));
            stratCard.Dock = DockStyle.Fill;
            stratCard.Margin = new Padding(0, 0, 10, 0);

            Label lblStratHead = RegisterPrimary(new Label
            {
                Text = "Стратегии обхода (general*.bat)",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 26
            });
            lblStrategyPath = RegisterSecondary(new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.2f),
                Dock = DockStyle.Bottom,
                Height = 24,
                TextAlign = ContentAlignment.BottomLeft
            });
            listStrategies = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                Font = new Font("Segoe UI", 9.5f)
            };
            inputControls.Add(listStrategies);
            listStrategies.SelectedIndexChanged += delegate { UpdateStrategyInfo(); };
            listStrategies.DoubleClick += delegate
            {
                if (listStrategies.SelectedItem != null)
                    StartSelectedStrategy();
            };

            stratCard.Controls.Add(listStrategies);
            stratCard.Controls.Add(lblStratHead);
            stratCard.Controls.Add(lblStrategyPath);

            // Правая колонка с четырьмя карточками: Fake, GameFilter, IPSet, YouTube WS
            TableLayoutPanel rightCol = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Margin = new Padding(0)
            };
            rightCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 118f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 118f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 118f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Карточка Fake-файлов
            Panel fakeCard = RegisterCard(Theme.CreateCard(12));
            fakeCard.Dock = DockStyle.Fill;
            fakeCard.Margin = new Padding(0, 0, 0, 8);
            Label lblFakeTitle = RegisterPrimary(new Label { Text = "Активные fake-пакеты (ACTIVE_*.bin)", Font = new Font("Segoe UI Semibold", 9.8f), Location = new Point(12, 8), AutoSize = true });
            fakeCard.Controls.Add(lblFakeTitle);
            fakeCard.Controls.Add(new HelpBadgeControl(
                "Активные fake-пакеты",
                "Фейковые QUIC/UDP-пакеты, которые отправляются перед реальным трафиком, чтобы сбить DPI провайдера с толку при установке голосового соединения в Discord и онлайн-играх.\n\nЕсли голос в Discord или игры не подключаются — попробуйте выбрать другой пакет и нажать «Применить».")
            {
                Location = new Point(lblFakeTitle.Left + lblFakeTitle.PreferredSize.Width + 8, lblFakeTitle.Top - 1)
            });
            fakeCard.Controls.Add(RegisterSecondary(new Label { Text = "Discord UDP:", Location = new Point(12, 37), AutoSize = true }));
            cmbFakeDiscord = new ComboBox { Location = new Point(108, 34), Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbFakeDiscord.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbFakeDiscord);
            fakeCard.Controls.Add(cmbFakeDiscord);
            fakeCard.Controls.Add(RegisterSecondary(new Label { Text = "Game UDP:", Location = new Point(12, 70), AutoSize = true }));
            cmbFakeGame = new ComboBox { Location = new Point(108, 67), Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbFakeGame.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbFakeGame);
            fakeCard.Controls.Add(cmbFakeGame);
            btnApplyFakes = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnApplyFakes.Location = new Point(310, 34);
            btnApplyFakes.Size = new Size(106, 28);
            btnApplyFakes.Enabled = false;
            btnApplyFakes.Click += delegate { ApplyFakes(); };
            fakeCard.Controls.Add(btnApplyFakes);
            btnResetFakes = RegisterButton(Theme.CreateButton("Сбросить"));
            btnResetFakes.Location = new Point(310, 66);
            btnResetFakes.Size = new Size(106, 28);
            btnResetFakes.Click += delegate { ResetFakes(); };
            fakeCard.Controls.Add(btnResetFakes);
            fakeCard.Resize += delegate
            {
                int btnX = Math.Max(290, fakeCard.ClientSize.Width - btnApplyFakes.Width - 14);
                btnApplyFakes.Location = new Point(btnX, 34);
                btnResetFakes.Location = new Point(btnX, 66);
                int cbW = Math.Max(140, btnX - 108 - 12);
                cmbFakeDiscord.Width = cbW;
                cmbFakeGame.Width = cbW;
            };

            // Карточка игрового фильтра
            Panel gameCard = RegisterCard(Theme.CreateCard(12));
            gameCard.Dock = DockStyle.Fill;
            gameCard.Margin = new Padding(0, 0, 0, 8);
            Label lblGameTitle = RegisterPrimary(new Label { Text = "Игровой фильтр портов", Font = new Font("Segoe UI Semibold", 9.8f), Location = new Point(12, 8), AutoSize = true });
            gameCard.Controls.Add(lblGameTitle);
            gameCard.Controls.Add(new HelpBadgeControl(
                "Игровой фильтр портов",
                "Расширяет обход DPI на дополнительные диапазоны TCP и UDP портов (по умолчанию 1024–65535), используемые в онлайн-играх и лаунчерах.\n\nВключайте фильтр, если не заходит в матч, лобби или голосовой чат игры.")
            {
                Location = new Point(lblGameTitle.Left + lblGameTitle.PreferredSize.Width + 8, lblGameTitle.Top - 1)
            });
            chkGameAll = RegisterCheck(new CheckBox { Text = "TCP + UDP", Location = new Point(12, 34), AutoSize = true });
            chkGameTcp = RegisterCheck(new CheckBox { Text = "TCP", Location = new Point(110, 34), AutoSize = true });
            chkGameUdp = RegisterCheck(new CheckBox { Text = "UDP", Location = new Point(170, 34), AutoSize = true });
            bool syncingGameChecks = false;
            chkGameAll.CheckedChanged += delegate
            {
                if (syncingGameChecks) return;
                syncingGameChecks = true;
                chkGameTcp.Checked = chkGameAll.Checked;
                chkGameUdp.Checked = chkGameAll.Checked;
                syncingGameChecks = false;
                if (!suppressSettingEvents) UpdateFilterApplyButtons();
            };
            chkGameTcp.CheckedChanged += delegate
            {
                if (syncingGameChecks) return;
                syncingGameChecks = true;
                chkGameAll.Checked = chkGameTcp.Checked && chkGameUdp.Checked;
                syncingGameChecks = false;
                if (!suppressSettingEvents) UpdateFilterApplyButtons();
            };
            chkGameUdp.CheckedChanged += delegate
            {
                if (syncingGameChecks) return;
                syncingGameChecks = true;
                chkGameAll.Checked = chkGameTcp.Checked && chkGameUdp.Checked;
                syncingGameChecks = false;
                if (!suppressSettingEvents) UpdateFilterApplyButtons();
            };
            gameCard.Controls.Add(chkGameAll);
            gameCard.Controls.Add(chkGameTcp);
            gameCard.Controls.Add(chkGameUdp);
            gameCard.Controls.Add(RegisterSecondary(new Label { Text = "TCP:", Location = new Point(12, 68), AutoSize = true }));
            txtTcp = new TextBox { Location = new Point(48, 65), Width = 104, Text = "1024-65535", BorderStyle = BorderStyle.FixedSingle };
            txtTcp.TextChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(txtTcp);
            gameCard.Controls.Add(txtTcp);
            gameCard.Controls.Add(RegisterSecondary(new Label { Text = "UDP:", Location = new Point(164, 68), AutoSize = true }));
            txtUdp = new TextBox { Location = new Point(202, 65), Width = 104, Text = "1024-65535", BorderStyle = BorderStyle.FixedSingle };
            txtUdp.TextChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(txtUdp);
            gameCard.Controls.Add(txtUdp);
            btnGameApply = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnGameApply.Location = new Point(314, 34);
            btnGameApply.Size = new Size(106, 28);
            btnGameApply.Enabled = false;
            btnGameApply.Click += delegate { ApplyGameFilter(); };
            gameCard.Controls.Add(btnGameApply);
            btnGameReset = RegisterButton(Theme.CreateButton("Сбросить"));
            btnGameReset.Location = new Point(314, 66);
            btnGameReset.Size = new Size(106, 28);
            btnGameReset.Click += delegate { ResetGameFilter(); };
            gameCard.Controls.Add(btnGameReset);
            gameCard.Resize += delegate
            {
                int btnX = Math.Max(314, gameCard.ClientSize.Width - btnGameApply.Width - 14);
                btnGameApply.Location = new Point(btnX, 34);
                btnGameReset.Location = new Point(btnX, 66);
            };

            // Карточка IPSet
            Panel ipsetCard = RegisterCard(Theme.CreateCard(12));
            ipsetCard.Dock = DockStyle.Fill;
            ipsetCard.Margin = new Padding(0, 0, 0, 8);
            Label lblIpsetTitle = RegisterPrimary(new Label { Text = "IPSet-фильтр", Font = new Font("Segoe UI Semibold", 9.8f), Location = new Point(12, 8), AutoSize = true });
            ipsetCard.Controls.Add(lblIpsetTitle);
            ipsetCard.Controls.Add(new HelpBadgeControl(
                "IPSet-фильтр",
                "Управляет фильтрацией трафика по спискам IP-адресов:\n• loaded — обход применяется только к IP из списка ipset-all.txt;\n• none — фильтрация по IP отключена (работает только по доменам);\n• any — обход применяется ко всем IP-адресам.")
            {
                Location = new Point(lblIpsetTitle.Left + lblIpsetTitle.PreferredSize.Width + 8, lblIpsetTitle.Top - 1)
            });
            cmbIpset = new ComboBox { Location = new Point(12, 34), Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbIpset.Items.AddRange(new object[] { "loaded — только из списка", "none — не фильтровать", "any — фильтровать всё" });
            cmbIpset.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbIpset);
            ipsetCard.Controls.Add(cmbIpset);
            btnIpsetApply = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnIpsetApply.Location = new Point(252, 34);
            btnIpsetApply.Size = new Size(106, 28);
            btnIpsetApply.Enabled = false;
            btnIpsetApply.Click += delegate { ApplyIpset(); };
            ipsetCard.Controls.Add(btnIpsetApply);
            btnIpsetReset = RegisterButton(Theme.CreateButton("Сбросить"));
            btnIpsetReset.Location = new Point(252, 66);
            btnIpsetReset.Size = new Size(106, 28);
            btnIpsetReset.Click += delegate { ResetIpset(); };
            ipsetCard.Controls.Add(btnIpsetReset);
            btnIpsetUpdate = RegisterButton(Theme.CreateButton("Обновить IPSet с GitHub"));
            btnIpsetUpdate.Location = new Point(12, 66);
            btnIpsetUpdate.Size = new Size(200, 28);
            btnIpsetUpdate.Click += delegate { RunTask(Zapret.UpdateIpset, "Обновление IPSet"); };
            ipsetCard.Controls.Add(btnIpsetUpdate);
            ipsetCard.Resize += delegate
            {
                int btnX = Math.Max(252, ipsetCard.ClientSize.Width - btnIpsetApply.Width - 14);
                btnIpsetApply.Location = new Point(btnX, 34);
                btnIpsetReset.Location = new Point(btnX, 66);
                cmbIpset.Width = Math.Max(180, btnX - 12 - 12);
            };

            // Карточка YouTube WS (zapret 2.0+)
            Panel ytWsCard = RegisterCard(Theme.CreateCard(12));
            ytWsCard.Dock = DockStyle.Fill;
            ytWsCard.Margin = new Padding(0);
            Label lblYtWsTitle = RegisterPrimary(new Label { Text = "YouTube WS", Font = new Font("Segoe UI Semibold", 9.8f), Location = new Point(12, 8), AutoSize = true });
            ytWsCard.Controls.Add(lblYtWsTitle);
            ytWsCard.Controls.Add(new HelpBadgeControl(
                "YouTube WS (Window Size для googlevideo.com)",
                "Настройка обхода замедления и блокировки видеопотока YouTube (googlevideo.com) в zapret-discord-youtube 2.0+:\n\n" +
                "• 1. disabled — функция отключена (если YouTube работает стандартно или мешает другому обходу).\n" +
                "• 2. ws-fake — отправляет fake-пакет с нулевым blob и режет TLS ClientHello (multidisorder: pos=1,midsld).\n" +
                "• 3. ws-disorder — режим по умолчанию: уменьшение TCP-окна (wssize=1) + multidisorder (pos=1,midsld-1).\n" +
                "• 4. ws-disorder2 — альтернативное разбиение ClientHello (pos=1,sld+2,midsld+2,endhost-3) без fake.\n\n" +
                "Если видео на YouTube не грузятся на одном режиме — переключите режим, нажмите «Применить» и перезапустите обход.")
            {
                Location = new Point(lblYtWsTitle.Left + lblYtWsTitle.PreferredSize.Width + 8, lblYtWsTitle.Top - 1)
            });
            cmbYoutubeWs = new ComboBox { Location = new Point(12, 34), Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbYoutubeWs.Items.AddRange(new object[]
            {
                "1. disabled — отключён",
                "2. ws-fake — фейки + multidisorder",
                "3. ws-disorder — по умолчанию",
                "4. ws-disorder2 — альтернативный"
            });
            cmbYoutubeWs.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbYoutubeWs);
            ytWsCard.Controls.Add(cmbYoutubeWs);
            lblYoutubeWsStatus = RegisterSecondary(new Label
            {
                Text = "Текущий режим: [ws-disorder]",
                Location = new Point(12, 70),
                Size = new Size(240, 20),
                Font = new Font("Segoe UI", 8.5f)
            });
            ytWsCard.Controls.Add(lblYoutubeWsStatus);
            btnYoutubeWsApply = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnYoutubeWsApply.Location = new Point(252, 34);
            btnYoutubeWsApply.Size = new Size(106, 28);
            btnYoutubeWsApply.Enabled = false;
            btnYoutubeWsApply.Click += delegate { ApplyYoutubeWs(); };
            ytWsCard.Controls.Add(btnYoutubeWsApply);
            btnYoutubeWsReset = RegisterButton(Theme.CreateButton("Сбросить"));
            btnYoutubeWsReset.Location = new Point(252, 66);
            btnYoutubeWsReset.Size = new Size(106, 28);
            btnYoutubeWsReset.Click += delegate { ResetYoutubeWs(); };
            ytWsCard.Controls.Add(btnYoutubeWsReset);
            ytWsCard.Resize += delegate
            {
                int btnX = Math.Max(252, ytWsCard.ClientSize.Width - btnYoutubeWsApply.Width - 14);
                btnYoutubeWsApply.Location = new Point(btnX, 34);
                btnYoutubeWsReset.Location = new Point(btnX, 66);
                int cw = Math.Max(180, btnX - 12 - 12);
                cmbYoutubeWs.Width = cw;
                lblYoutubeWsStatus.Width = cw;
            };

            rightCol.Controls.Add(fakeCard, 0, 0);
            rightCol.Controls.Add(gameCard, 0, 1);
            rightCol.Controls.Add(ipsetCard, 0, 2);
            rightCol.Controls.Add(ytWsCard, 0, 3);

            grid.Controls.Add(stratCard, 0, 0);
            grid.Controls.Add(rightCol, 1, 0);

            page.Controls.Add(grid);
            page.Controls.Add(heroCard);
            return page;
        }

        // =================================================================
        // Страница 1: Тестирование
        // =================================================================
        Panel BuildProbePage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel topBar = RegisterCard(Theme.CreateCard(10));
            topBar.Dock = DockStyle.Top;
            topBar.Height = 64;

            btnProbeRun = RegisterButton(Theme.CreateButton("Проверить сейчас", primary: true));
            btnProbeRun.Location = new Point(12, 14);
            btnProbeRun.Size = new Size(162, 34);
            btnProbeRun.Click += delegate { StartProbe(); };

            btnProbeCancel = RegisterButton(Theme.CreateButton("Отмена"));
            btnProbeCancel.Location = new Point(182, 14);
            btnProbeCancel.Size = new Size(92, 34);
            btnProbeCancel.Enabled = false;
            btnProbeCancel.Click += delegate { StopProbe(); };

            lblProbeSummary = RegisterPrimary(new Label
            {
                Text = "Готово к проверке",
                Font = new Font("Segoe UI Semibold", 9.5f),
                Location = new Point(286, 21),
                AutoSize = true
            });

            topBar.Controls.Add(btnProbeRun);
            topBar.Controls.Add(btnProbeCancel);
            topBar.Controls.Add(lblProbeSummary);

            // Нижняя карточка: сравнение стратегий (лаконично, без лишнего текста)
            Panel compareCard = RegisterCard(Theme.CreateCard(12));
            compareCard.Dock = DockStyle.Bottom;
            compareCard.Height = 224;

            btnCompareRun = RegisterButton(Theme.CreateButton("Протестировать стратегии", primary: true));
            btnCompareRun.Location = new Point(12, 10);
            btnCompareRun.Size = new Size(194, 32);
            btnCompareRun.Click += delegate { StartSmartAutoSelect(fromWizard: false); };

            btnCompareCancel = RegisterButton(Theme.CreateButton("Остановить"));
            btnCompareCancel.Location = new Point(212, 10);
            btnCompareCancel.Size = new Size(96, 32);
            btnCompareCancel.Enabled = false;
            btnCompareCancel.Click += delegate { if (compareCts != null) compareCts.Cancel(); };

            btnCompareApply = RegisterButton(Theme.CreateButton("Применить выбранную", primary: true));
            btnCompareApply.Location = new Point(314, 10);
            btnCompareApply.Size = new Size(164, 32);
            btnCompareApply.Enabled = false;
            btnCompareApply.Click += delegate { ApplySelectedBenchmarkedStrategy(); };

            btnCompareStability = RegisterButton(Theme.CreateButton("Стабильность"));
            btnCompareStability.Location = new Point(484, 10);
            btnCompareStability.Size = new Size(122, 32);
            btnCompareStability.Enabled = false;
            btnCompareStability.Click += delegate { StartSelectedStabilityTest(); };
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnCompareStability, "Проверить стабильность выбранной стратегии (6 раундов подряд)");

            cmbCompareVersion = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Size = new Size(188, 28),
                Font = new Font("Segoe UI", 9.2f),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            cmbCompareVersion.SelectedIndexChanged += OnCompareVersionChanged;
            inputControls.Add(cmbCompareVersion);

            lvStrategies = new ListView
            {
                Location = new Point(12, 52),
                Size = new Size(760, 158),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                BorderStyle = BorderStyle.FixedSingle,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            lvStrategies.Columns.Add("#", 34);
            lvStrategies.Columns.Add("Стратегия", 196);
            lvStrategies.Columns.Add("Discord", 66);
            lvStrategies.Columns.Add("YouTube", 70);
            lvStrategies.Columns.Add("Задержка", 104);
            lvStrategies.Columns.Add("Стабильность", 122);
            lvStrategies.Columns.Add("Состояние", 146);
            lvStrategies.SelectedIndexChanged += delegate
            {
                bool hasSel = lvStrategies.SelectedItems.Count > 0 && !busy;
                btnCompareApply.Enabled = hasSel;
                if (btnCompareStability != null) btnCompareStability.Enabled = hasSel;
            };
            lvStrategies.DoubleClick += delegate { ApplySelectedBenchmarkedStrategy(); };
            lvStrategies.MouseMove += OnCompareListMouseMove;
            lvStrategies.MouseLeave += delegate { CloseCompareDetailPopup(); };
            Theme.ConfigureThemedListView(lvStrategies);
            inputControls.Add(lvStrategies);

            compareCard.Resize += delegate
            {
                cmbCompareVersion.Location = new Point(Math.Max(614, compareCard.ClientSize.Width - cmbCompareVersion.Width - 12), 12);
            };

            compareCard.Controls.Add(btnCompareRun);
            compareCard.Controls.Add(btnCompareCancel);
            compareCard.Controls.Add(btnCompareApply);
            compareCard.Controls.Add(btnCompareStability);
            compareCard.Controls.Add(cmbCompareVersion);
            compareCard.Controls.Add(lvStrategies);

            // Основная таблица сервисов
            Panel probeWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 10), BackColor = Color.Transparent };
            lvProbe = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                ShowGroups = false,
                BorderStyle = BorderStyle.FixedSingle,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            lvProbe.Columns.Add("Сервис", 165);
            lvProbe.Columns.Add("Адрес", 225);
            lvProbe.Columns.Add("IP", 120);
            lvProbe.Columns.Add("Ping", 118);
            lvProbe.Columns.Add("Детали", 180);
            Theme.ConfigureThemedListView(lvProbe);
            lvProbe.MouseMove += OnProbeListMouseMove;
            lvProbe.MouseLeave += delegate { CloseProbeDetailPopup(); };
            inputControls.Add(lvProbe);
            probeWrap.Controls.Add(lvProbe);

            // Два раздельных графика пинга (Discord и YouTube) в стиле Диспетчера задач
            Panel sparkWrap = new Panel { Dock = DockStyle.Top, Height = 124, Padding = new Padding(0, 10, 0, 0), BackColor = Color.Transparent };
            sparkline = new PingSparklineControl { Dock = DockStyle.Fill };
            sparkWrap.Controls.Add(sparkline);

            page.Controls.Add(probeWrap);
            page.Controls.Add(compareCard);
            page.Controls.Add(sparkWrap);
            page.Controls.Add(topBar);
            return page;
        }

        // =================================================================
        // Страница 2: Списки доменов
        // =================================================================
        Panel BuildListsPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            lblListsHint = RegisterSecondary(new Label
            {
                Text = "Вписывайте по одному домену на строку (например: discord.com, youtube.com). При обновлении версии Zapret эти списки автоматически переносятся в новую версию. После сохранения перезапустите обход.",
                Dock = DockStyle.Top,
                Height = 38,
                Font = new Font("Segoe UI", 8.8f)
            });

            TableLayoutPanel split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 6, 0, 0)
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Карточка 1: Сайты для обхода (list-general-user.txt)
            Panel cardGen = RegisterCard(Theme.CreateCard(12));
            cardGen.Dock = DockStyle.Fill;
            cardGen.Margin = new Padding(0, 0, 8, 0);
            Label lblGen = RegisterPrimary(new Label
            {
                Text = "Сайты для обхода (list-general-user.txt)",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 28
            });
            Panel genFoot = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 8, 0, 0) };
            btnSaveGeneralUser = RegisterButton(Theme.CreateButton("Сохранить список", primary: true));
            btnSaveGeneralUser.Location = new Point(0, 8);
            btnSaveGeneralUser.Size = new Size(152, 32);
            btnSaveGeneralUser.Click += delegate
            {
                if (ProfileManager.SaveUserList(ProfileManager.GeneralUserList, txtGeneralUser.Text))
                    SetStatusText("Сохранён list-general-user.txt — перезапустите обход для применения");
            };

            Button btnAddPreset = RegisterButton(Theme.CreateButton("Добавить сервис ▾"));
            btnAddPreset.Location = new Point(160, 8);
            btnAddPreset.Size = new Size(162, 32);
            btnAddPreset.Click += delegate
            {
                ServicePresetPopup popup = new ServicePresetPopup(preset =>
                {
                    int added;
                    txtGeneralUser.Text = ServicePresets.MergeDomains(txtGeneralUser.Text, preset, out added);
                    if (added > 0)
                    {
                        ProfileManager.SaveUserList(ProfileManager.GeneralUserList, txtGeneralUser.Text);
                        SetStatusText("Успешно — перезапустите обход");
                        Notify("Успешно — перезапустите обход", ToastKind.Success);
                    }
                    else
                    {
                        SetStatusText("Успешно — домены уже в списке");
                        Notify("Успешно — домены уже в списке", ToastKind.Success);
                    }
                });
                popup.Show(btnAddPreset, new Point(0, btnAddPreset.Height + 2));
            };

            genFoot.Controls.Add(btnSaveGeneralUser);
            genFoot.Controls.Add(btnAddPreset);

            txtGeneralUser = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.5f),
                BorderStyle = BorderStyle.FixedSingle
            };
            inputControls.Add(txtGeneralUser);
            cardGen.Controls.Add(txtGeneralUser);
            cardGen.Controls.Add(lblGen);
            cardGen.Controls.Add(genFoot);

            // Карточка 2: Исключения из обхода (list-exclude-user.txt)
            Panel cardExc = RegisterCard(Theme.CreateCard(12));
            cardExc.Dock = DockStyle.Fill;
            cardExc.Margin = new Padding(8, 0, 0, 0);
            Label lblExc = RegisterPrimary(new Label
            {
                Text = "Исключения из обхода (list-exclude-user.txt)",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 28
            });
            Panel excFoot = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 8, 0, 0) };
            btnSaveExcludeUser = RegisterButton(Theme.CreateButton("Сохранить исключения", primary: true));
            btnSaveExcludeUser.Size = new Size(180, 32);
            btnSaveExcludeUser.Click += delegate
            {
                if (ProfileManager.SaveUserList(ProfileManager.ExcludeUserList, txtExcludeUser.Text))
                    SetStatusText("Сохранён list-exclude-user.txt — перезапустите обход для применения");
            };
            excFoot.Controls.Add(btnSaveExcludeUser);

            txtExcludeUser = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.5f),
                BorderStyle = BorderStyle.FixedSingle
            };
            inputControls.Add(txtExcludeUser);
            cardExc.Controls.Add(txtExcludeUser);
            cardExc.Controls.Add(lblExc);
            cardExc.Controls.Add(excFoot);

            split.Controls.Add(cardGen, 0, 0);
            split.Controls.Add(cardExc, 1, 0);

            page.Controls.Add(split);
            page.Controls.Add(lblListsHint);
            return page;
        }

        // =================================================================
        // Страница 3: Версии Zapret (независимость + Flowseal + Автообновление)
        // =================================================================
        Panel BuildVersionsPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel topCard = RegisterCard(Theme.CreateCard(14));
            topCard.Dock = DockStyle.Top;
            topCard.Height = 148;

            Label lblFlowsealTitle = RegisterPrimary(new Label
            {
                Text = "Оригинальный zapret-discord-youtube от Flowseal",
                Font = new Font("Segoe UI Semibold", 10.5f),
                Location = new Point(14, 12),
                AutoSize = true
            });
            topCard.Controls.Add(lblFlowsealTitle);

            string flowsealHelpTitle = "Только официальные релизы Flowseal";
            string flowsealHelpBody = "Устанавливайте ТОЛЬКО оригинальные релизы из официального репозитория Flowseal (github.com/Flowseal/zapret-discord-youtube/releases) или через «Автообновление с GitHub».\n\nНе скачивайте архивы со сторонних сайтов и из поисковиков — высок риск установить поддельную сборку с вредоносным кодом.";
            topCard.Controls.Add(new HelpBadgeControl(flowsealHelpTitle, flowsealHelpBody)
            {
                Location = new Point(lblFlowsealTitle.Left + lblFlowsealTitle.PreferredSize.Width + 8, lblFlowsealTitle.Top - 1)
            });

            lnkFlowseal = new LinkLabel
            {
                Text = Zapret.ReleasesUrl,
                Location = new Point(14, 36),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.2f)
            };
            lnkFlowseal.LinkClicked += delegate { OpenUrl(Zapret.ReleasesUrl); };
            topCard.Controls.Add(lnkFlowseal);

            FlowLayoutPanel btnRow = new FlowLayoutPanel
            {
                Location = new Point(14, 66),
                Size = new Size(760, 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = false
            };

            btnVerAutoUpdate = RegisterButton(Theme.CreateButton("Автообновление с GitHub", primary: true));
            btnVerAutoUpdate.Width = 210;
            btnVerAutoUpdate.Margin = new Padding(0, 0, 8, 0);
            btnVerAutoUpdate.Click += delegate { RunGitHubAutoUpdate(); };

            btnVerAddArchive = RegisterButton(Theme.CreateButton("Добавить версию (архив .zip)"));
            btnVerAddArchive.Width = 210;
            btnVerAddArchive.Margin = new Padding(0, 0, 8, 0);
            btnVerAddArchive.Click += delegate { AddVersionFromArchive(); };

            btnVerAddFolder = RegisterButton(Theme.CreateButton("Добавить папку"));
            btnVerAddFolder.Width = 138;
            btnVerAddFolder.Margin = new Padding(0, 0, 8, 0);
            btnVerAddFolder.Click += delegate { AddVersionFromFolder(); };

            btnRow.Controls.Add(btnVerAutoUpdate);
            btnRow.Controls.Add(btnVerAddArchive);
            btnRow.Controls.Add(btnVerAddFolder);
            topCard.Controls.Add(btnRow);

            pbUpdate = new ProgressBar
            {
                Location = new Point(14, 114),
                Size = new Size(240, 14),
                Visible = false
            };
            lblUpdateStatus = RegisterSecondary(new Label
            {
                Text = "",
                Location = new Point(14, 112),
                Size = new Size(740, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Segoe UI", 8.5f)
            });
            topCard.Controls.Add(pbUpdate);
            topCard.Controls.Add(lblUpdateStatus);

            // Список установленных версий
            Panel listWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 0, 10) };
            lvVersions = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                BorderStyle = BorderStyle.FixedSingle,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            lvVersions.Columns.Add("Версия", 210);
            lvVersions.Columns.Add("Стратегий", 85);
            lvVersions.Columns.Add("Статус", 100);
            lvVersions.Columns.Add("Путь", 380);
            lvVersions.DoubleClick += delegate { ActivateSelectedVersion(); };
            Theme.ConfigureThemedListView(lvVersions);
            inputControls.Add(lvVersions);
            listWrap.Controls.Add(lvVersions);

            // Кнопки управления версиями
            FlowLayoutPanel foot = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                Padding = new Padding(0, 4, 0, 0)
            };
            btnVerActivate = RegisterButton(Theme.CreateButton("Сделать активной", primary: true));
            btnVerActivate.Width = 160;
            btnVerActivate.Margin = new Padding(0, 0, 8, 0);
            btnVerActivate.Click += delegate { ActivateSelectedVersion(); };

            btnVerOpenDir = RegisterButton(Theme.CreateButton("Открыть папку"));
            btnVerOpenDir.Width = 135;
            btnVerOpenDir.Margin = new Padding(0, 0, 8, 0);
            btnVerOpenDir.Click += delegate
            {
                ZapretVersionInfo v = SelectedVersionInfo();
                if (v != null) OpenDir(v.Path);
            };

            btnVerDelete = RegisterButton(Theme.CreateButton("Удалить версию"));
            btnVerDelete.Width = 140;
            btnVerDelete.Margin = new Padding(0, 0, 8, 0);
            btnVerDelete.Click += delegate { DeleteSelectedVersion(); };

            btnVerRefresh = RegisterButton(Theme.CreateButton("Обновить список"));
            btnVerRefresh.Width = 140;
            btnVerRefresh.Click += delegate { RefreshVersionsList(); };

            foot.Controls.Add(btnVerActivate);
            foot.Controls.Add(btnVerOpenDir);
            foot.Controls.Add(btnVerDelete);
            foot.Controls.Add(btnVerRefresh);

            page.Controls.Add(listWrap);
            page.Controls.Add(foot);
            page.Controls.Add(topCard);
            return page;
        }

        // =================================================================
        // Страница 4: Служба и система
        // =================================================================
        Panel BuildServicePage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = true, Particles = particles };

            // Карточка 1: Служба zapret (полноценное управление)
            Panel cardSvc = RegisterCard(Theme.CreateCard(14));
            cardSvc.Dock = DockStyle.Top;
            cardSvc.Height = 166;
            cardSvc.Controls.Add(RegisterPrimary(new Label { Text = "Состояние службы Windows (zapret)", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));
            lblServiceDetails = RegisterSecondary(new Label { Location = new Point(14, 40), Size = new Size(740, 72), Font = new Font("Segoe UI", 9.2f) });
            cardSvc.Controls.Add(lblServiceDetails);

            FlowLayoutPanel svcBtns = new FlowLayoutPanel
            {
                Location = new Point(14, 118),
                Size = new Size(760, 38),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = false
            };

            btnSvcInstall = RegisterButton(Theme.CreateButton("Установить службу", primary: true));
            btnSvcInstall.Width = 152;
            btnSvcInstall.Margin = new Padding(0, 0, 8, 0);
            btnSvcInstall.Click += delegate
            {
                string strat = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
                if (string.IsNullOrEmpty(strat)) { Warn("Сначала выберите стратегию на вкладке «Обход»."); return; }
                Settings.SetBool("BypassDesired", true);
                RunTask(() => Zapret.InstallService(strat), "Установка службы (" + strat + ")");
            };

            btnSvcRestart = RegisterButton(Theme.CreateButton("Перезапустить"));
            btnSvcRestart.Width = 128;
            btnSvcRestart.Margin = new Padding(0, 0, 8, 0);
            btnSvcRestart.Click += delegate { RunTask(Zapret.Restart, "Перезапуск службы"); };

            btnSvcStop = RegisterButton(Theme.CreateButton("Остановить"));
            btnSvcStop.Width = 114;
            btnSvcStop.Margin = new Padding(0, 0, 8, 0);
            btnSvcStop.Click += delegate { Settings.SetBool("BypassDesired", false); RunTask(() => { Zapret.StopBypass(); return true; }, "Остановка службы"); };

            btnSvcRemove = RegisterButton(Theme.CreateButton("Удалить службу"));
            btnSvcRemove.Width = 136;
            btnSvcRemove.Margin = new Padding(0, 0, 8, 0);
            btnSvcRemove.Click += delegate
            {
                if (Confirm("Удалить службу zapret и выгрузить WinDivert?"))
                {
                    Settings.SetBool("BypassDesired", false);
                    RunTask(() => { Zapret.RemoveServices(); return true; }, "Удаление службы");
                }
            };

            btnSvcRefresh = RegisterButton(Theme.CreateButton("Обновить статус"));
            btnSvcRefresh.Width = 138;
            btnSvcRefresh.Click += delegate { RefreshServiceDetails(); RefreshStatus(); };

            svcBtns.Controls.Add(btnSvcInstall);
            svcBtns.Controls.Add(btnSvcRestart);
            svcBtns.Controls.Add(btnSvcStop);
            svcBtns.Controls.Add(btnSvcRemove);
            svcBtns.Controls.Add(btnSvcRefresh);
            cardSvc.Controls.Add(svcBtns);

            // Карточка 1.5: Конфликты и сторонние сервисы
            Panel spacerConf = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardConf = RegisterCard(Theme.CreateCard(14));
            cardConf.Dock = DockStyle.Top;
            cardConf.Height = 160;
            cardConf.Controls.Add(RegisterPrimary(new Label { Text = "Конфликты и сторонние сервисы (VPN / GoodbyeDPI / Прокси)", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));
            lblConflictsStatus = RegisterSecondary(new Label
            {
                Text = "Проверка не выполнялась…",
                Location = new Point(14, 38),
                Size = new Size(740, 22),
                Font = new Font("Segoe UI", 9f)
            });
            conflictsChipsPanel = new FlowLayoutPanel
            {
                Location = new Point(14, 62),
                Size = new Size(740, 40),
                BackColor = Color.Transparent,
                WrapContents = true,
                AutoScroll = true,
                Visible = false
            };
            cardConf.Controls.Add(lblConflictsStatus);
            cardConf.Controls.Add(conflictsChipsPanel);
            cardConf.Resize += delegate
            {
                int w = Math.Max(200, cardConf.ClientSize.Width - 28);
                lblConflictsStatus.Width = w;
                conflictsChipsPanel.Width = w;
            };

            btnConflictsScan = RegisterButton(Theme.CreateButton("Проверить конфликты"));
            btnConflictsScan.Location = new Point(14, 112);
            btnConflictsScan.Size = new Size(166, 32);
            btnConflictsScan.Click += delegate { ScanConflictsAsync(showToast: true); };

            btnConflictsUnloadSelected = RegisterButton(Theme.CreateButton("Выгрузить выбранные", primary: true));
            btnConflictsUnloadSelected.Location = new Point(188, 112);
            btnConflictsUnloadSelected.Size = new Size(192, 32);
            btnConflictsUnloadSelected.Enabled = false;
            btnConflictsUnloadSelected.Click += delegate { UnloadSelectedConflictsAsync(); };

            btnConflictsUnload = RegisterButton(Theme.CreateButton("Выгрузить все"));
            btnConflictsUnload.Location = new Point(388, 112);
            btnConflictsUnload.Size = new Size(134, 32);
            btnConflictsUnload.Enabled = false;
            btnConflictsUnload.Click += delegate { UnloadConflictsAsync(); };

            btnConflictsIgnore = RegisterButton(Theme.CreateButton("Игнорировать"));
            btnConflictsIgnore.Location = new Point(530, 112);
            btnConflictsIgnore.Size = new Size(124, 32);
            btnConflictsIgnore.Enabled = false;
            btnConflictsIgnore.Click += delegate
            {
                conflictsIgnoredThisSession = true;
                UpdateConflictsUi();
                Notify("Предупреждение о конфликтах скрыто до следующего запуска программы.", ToastKind.Info);
            };

            cardConf.Controls.Add(btnConflictsScan);
            cardConf.Controls.Add(btnConflictsUnloadSelected);
            cardConf.Controls.Add(btnConflictsUnload);
            cardConf.Controls.Add(btnConflictsIgnore);

            // Карточка 2: Диагностика, hosts и Discord
            Panel spacer1 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardTools = RegisterCard(Theme.CreateCard(14));
            cardTools.Dock = DockStyle.Top;
            cardTools.Height = 102;
            cardTools.Controls.Add(RegisterPrimary(new Label { Text = "Инструменты", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            FlowLayoutPanel toolsFlow = new FlowLayoutPanel { Location = new Point(14, 44), Size = new Size(760, 44), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            btnSvcDiag = RegisterButton(Theme.CreateButton("Диагностика"));
            btnSvcDiag.Width = 124;
            btnSvcDiag.Margin = new Padding(0, 0, 8, 0);
            btnSvcDiag.Click += delegate { RunDiagnostics(); };

            btnSvcTests = RegisterButton(Theme.CreateButton("Тесты (PowerShell)"));
            btnSvcTests.Width = 152;
            btnSvcTests.Margin = new Padding(0, 0, 8, 0);
            btnSvcTests.Click += delegate { RunTask(() => { Zapret.OpenTests(); return true; }, "Тесты"); };

            btnSvcHosts = RegisterButton(Theme.CreateButton("Обновить hosts"));
            btnSvcHosts.Width = 136;
            btnSvcHosts.Margin = new Padding(0, 0, 8, 0);
            btnSvcHosts.Click += delegate { RunTask(() => { Zapret.UpdateHosts(); return true; }, "Обновление hosts"); };

            btnSvcRestartDiscord = RegisterButton(Theme.CreateButton("Перезапустить Discord", primary: true));
            btnSvcRestartDiscord.Width = 178;
            btnSvcRestartDiscord.Margin = new Padding(0, 0, 8, 0);
            btnSvcRestartDiscord.Click += delegate { RunTask(ProfileManager.RestartDiscord, "Перезапуск Discord"); };

            btnSvcCache = RegisterButton(Theme.CreateButton("Очистить кэш Discord"));
            btnSvcCache.Width = 166;
            btnSvcCache.Click += delegate { ClearCache(); };

            toolsFlow.Controls.Add(btnSvcDiag);
            toolsFlow.Controls.Add(btnSvcTests);
            toolsFlow.Controls.Add(btnSvcHosts);
            toolsFlow.Controls.Add(btnSvcRestartDiscord);
            toolsFlow.Controls.Add(btnSvcCache);
            cardTools.Controls.Add(toolsFlow);

            // Карточка 3: Профиль настроек (Экспорт / Импорт)
            Panel spacer2 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardProfile = RegisterCard(Theme.CreateCard(14));
            cardProfile.Dock = DockStyle.Top;
            cardProfile.Height = 96;
            cardProfile.Controls.Add(RegisterPrimary(new Label { Text = "Экспорт и импорт профиля настроек", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            btnProfileExport = RegisterButton(Theme.CreateButton("Экспорт профиля (.json)"));
            btnProfileExport.Location = new Point(14, 44);
            btnProfileExport.Size = new Size(188, 34);
            btnProfileExport.Click += delegate { ExportProfileUi(); };

            btnProfileImport = RegisterButton(Theme.CreateButton("Импорт профиля (.json)"));
            btnProfileImport.Location = new Point(210, 44);
            btnProfileImport.Size = new Size(188, 34);
            btnProfileImport.Click += delegate { ImportProfileUi(); };

            cardProfile.Controls.Add(btnProfileExport);
            cardProfile.Controls.Add(btnProfileImport);

            page.Controls.Add(cardProfile);
            page.Controls.Add(spacer2);
            page.Controls.Add(cardTools);
            page.Controls.Add(spacer1);
            page.Controls.Add(cardConf);
            page.Controls.Add(spacerConf);
            page.Controls.Add(cardSvc);
            return page;
        }

        // =================================================================
        // Страница 5: Настройки (4 темы + Автозапуск + Папки)
        // =================================================================
        Panel BuildSettingsPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = true, Particles = particles };

            // Карточка выбора темы (кнопка «Тема» открывает центральное окно с Blur + предпросмотром)
            Panel cardTheme = RegisterCard(Theme.CreateCard(14));
            cardTheme.Dock = DockStyle.Top;
            cardTheme.Height = 96;
            cardTheme.Controls.Add(RegisterPrimary(new Label { Text = "Тема оформления", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            btnOpenThemePicker = RegisterButton(Theme.CreateButton("Тема", primary: true));
            btnOpenThemePicker.Location = new Point(14, 44);
            btnOpenThemePicker.Size = new Size(140, 36);
            btnOpenThemePicker.Click += delegate
            {
                using (ThemePickerOverlay picker = new ThemePickerOverlay(this, mode => SwitchTheme(mode)))
                    picker.ShowDialog(this);
            };

            lblCurrentThemeName = RegisterSecondary(new Label
            {
                Text = "Текущая: " + ThemeDisplayName(Theme.Current.Mode),
                Location = new Point(168, 53),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.2f)
            });

            cardTheme.Controls.Add(btnOpenThemePicker);
            cardTheme.Controls.Add(lblCurrentThemeName);

            // Карточка поведения
            Panel spacer1 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardBehavior = RegisterCard(Theme.CreateCard(14));
            cardBehavior.Dock = DockStyle.Top;
            cardBehavior.Height = 208;
            cardBehavior.Controls.Add(RegisterPrimary(new Label { Text = "Автозапуск, автообновление и мониторинг", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            chkAutostart = RegisterCheck(new CheckBox
            {
                Text = "Запускать Zapret Manager в трее при входе в Windows",
                Location = new Point(14, 44),
                AutoSize = true
            });
            chkAutostart.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                bool on = chkAutostart.Checked;
                Task.Run(() => Zapret.SetAutostart(on, Application.ExecutablePath));
            };

            chkSelfAutoUpdate = RegisterCheck(new CheckBox
            {
                Text = "Автоматически обновлять Zapret Manager с GitHub при запуске",
                Location = new Point(14, 74),
                AutoSize = true
            });
            chkSelfAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("SelfAutoUpdate", chkSelfAutoUpdate.Checked);
            };

            chkAutoUpdate = RegisterCheck(new CheckBox
            {
                Text = "Проверять обновления zapret-discord-youtube при запуске",
                Location = new Point(14, 104),
                AutoSize = true
            });
            chkAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Zapret.SetAutoUpdate(chkAutoUpdate.Checked);
            };

            chkProbeAuto = RegisterCheck(new CheckBox
            {
                Text = "Автоматически проверять пинг каждые 5 минут в трее",
                Location = new Point(14, 134),
                AutoSize = true
            });
            chkProbeAuto.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("ProbeEvery5Min", chkProbeAuto.Checked);
            };

            chkWatchdog = RegisterCheck(new CheckBox
            {
                Text = "Детектор падений: предлагать рабочую стратегию при сбое обхода",
                Location = new Point(14, 164),
                AutoSize = true
            });
            chkWatchdog.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("SmartWatchdog", chkWatchdog.Checked);
            };

            cardBehavior.Controls.Add(chkAutostart);
            cardBehavior.Controls.Add(chkSelfAutoUpdate);
            cardBehavior.Controls.Add(chkAutoUpdate);
            cardBehavior.Controls.Add(chkProbeAuto);
            cardBehavior.Controls.Add(chkWatchdog);

            // Карточка папок и справки
            Panel spacer2 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardDirs = RegisterCard(Theme.CreateCard(14));
            cardDirs.Dock = DockStyle.Top;
            cardDirs.Height = 148;
            cardDirs.Controls.Add(RegisterPrimary(new Label { Text = "Служебные папки и обновления Zapret Manager (v" + SelfUpdater.CurrentVersion + ")", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            FlowLayoutPanel dirFlow = new FlowLayoutPanel { Location = new Point(14, 46), Size = new Size(760, 86), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, WrapContents = true };
            btnSelfUpdate = RegisterButton(Theme.CreateButton("Обновить Zapret Manager", primary: true));
            btnSelfUpdate.Width = 204;
            btnSelfUpdate.Margin = new Padding(0, 0, 8, 8);
            btnSelfUpdate.Click += delegate { RunSelfUpdate(btnSelfUpdate, skipConfirm: false, preloadedRelease: pendingSelfUpdate); };

            btnOpenAppDir = RegisterButton(Theme.CreateButton("Папка программы"));
            btnOpenAppDir.Width = 142;
            btnOpenAppDir.Margin = new Padding(0, 0, 8, 8);
            btnOpenAppDir.Click += delegate { OpenDir(Zapret.AppBaseDir); };

            btnOpenDataDir = RegisterButton(Theme.CreateButton("Папка версий и данных"));
            btnOpenDataDir.Width = 172;
            btnOpenDataDir.Margin = new Padding(0, 0, 8, 8);
            btnOpenDataDir.Click += delegate { Directory.CreateDirectory(Zapret.ManagerDataDir); OpenDir(Zapret.ManagerDataDir); };

            btnOpenLogsDir = RegisterButton(Theme.CreateButton("Папка логов"));
            btnOpenLogsDir.Width = 116;
            btnOpenLogsDir.Margin = new Padding(0, 0, 8, 8);
            btnOpenLogsDir.Click += delegate { Directory.CreateDirectory(Zapret.LogsDir); OpenDir(Zapret.LogsDir); };

            btnAbout = RegisterButton(Theme.CreateButton("О программе"));
            btnAbout.Width = 118;
            btnAbout.Margin = new Padding(0, 0, 8, 8);
            btnAbout.Click += delegate { ShowAbout(); };

            dirFlow.Controls.Add(btnSelfUpdate);
            dirFlow.Controls.Add(btnOpenAppDir);
            dirFlow.Controls.Add(btnOpenDataDir);
            dirFlow.Controls.Add(btnOpenLogsDir);
            dirFlow.Controls.Add(btnAbout);
            cardDirs.Controls.Add(dirFlow);

            page.Controls.Add(cardDirs);
            page.Controls.Add(spacer2);
            page.Controls.Add(cardBehavior);
            page.Controls.Add(spacer1);
            page.Controls.Add(cardTheme);
            return page;
        }

        // =================================================================
        // Страница 6: Лог
        // =================================================================
        Panel BuildLogPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };
            Panel bar = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 0, 0, 8) };

            btnLogSave = RegisterButton(Theme.CreateButton("Сохранить в файл…"));
            btnLogSave.Location = new Point(0, 0);
            btnLogSave.Size = new Size(156, 32);
            btnLogSave.Click += delegate { SaveLog(); };

            btnLogClear = RegisterButton(Theme.CreateButton("Очистить"));
            btnLogClear.Location = new Point(164, 0);
            btnLogClear.Size = new Size(104, 32);
            btnLogClear.Click += delegate { txtLog.Clear(); };

            bar.Controls.Add(btnLogSave);
            bar.Controls.Add(btnLogClear);

            txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.2f),
                WordWrap = false,
                ScrollBars = RichTextBoxScrollBars.Both,
                DetectUrls = false
            };

            page.Controls.Add(txtLog);
            page.Controls.Add(bar);
            return page;
        }

        // =================================================================
        // Страница 7: О программе и обратная связь
        // =================================================================
        Panel BuildAboutPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = true };

            // Карточка 1: Описание программы
            Panel cardDesc = RegisterCard(Theme.CreateCard(16));
            cardDesc.Dock = DockStyle.Top;
            cardDesc.Height = 200;

            PictureBox logo = new PictureBox
            {
                Location = new Point(16, 16),
                Size = new Size(52, 52),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Image = AppIcons.GetBrandBitmap(52)
            };
            cardDesc.Controls.Add(logo);
            cardDesc.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Zapret Manager  v" + SelfUpdater.CurrentVersion,
                Font = new Font("Segoe UI Semibold", 13.5f),
                Location = new Point(80, 16),
                AutoSize = true
            }));
            cardDesc.Controls.Add(RegisterSecondary(new Label
            {
                Text = "GUI для Flowseal/zapret-discord-youtube",
                Font = new Font("Segoe UI", 9.2f),
                Location = new Point(81, 44),
                AutoSize = true
            }));
            Label lblAboutDesc = RegisterSecondary(new Label
            {
                Text = "Программа упрощает установку и обновление версий Zapret, изолированный подбор лучшей стратегии без разрыва сети, мониторинг пинга Discord / YouTube в реальном времени, редактирование пользовательских списков доменов и работу со службой Windows.",
                Font = new Font("Segoe UI", 9f),
                Location = new Point(16, 82),
                Size = new Size(680, 56)
            });
            cardDesc.Controls.Add(lblAboutDesc);
            cardDesc.Resize += delegate
            {
                lblAboutDesc.Width = Math.Max(200, cardDesc.ClientSize.Width - 32);
            };

            LinkLabel lnkRepo = RegisterLink(new LinkLabel
            {
                Text = "Репозиторий Zapret Manager: " + SelfUpdater.RepoUrl,
                Location = new Point(16, 142),
                AutoSize = true,
                Font = new Font("Segoe UI", 9f)
            });
            lnkRepo.LinkClicked += delegate { OpenUrl(SelfUpdater.RepoUrl); };
            cardDesc.Controls.Add(lnkRepo);

            LinkLabel lnkFlow = RegisterLink(new LinkLabel
            {
                Text = "Оригинальный zapret-discord-youtube (Flowseal): " + Zapret.RepoUrl,
                Location = new Point(16, 166),
                AutoSize = true,
                Font = new Font("Segoe UI", 9f)
            });
            lnkFlow.LinkClicked += delegate { OpenUrl(Zapret.RepoUrl); };
            cardDesc.Controls.Add(lnkFlow);

            // Карточка: Что нового в текущей версии
            Panel spacerWhatsNew = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardWhatsNew = RegisterCard(Theme.CreateCard(16));
            cardWhatsNew.Dock = DockStyle.Top;
            cardWhatsNew.Height = 178;

            cardWhatsNew.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Что нового в v" + SelfUpdater.CurrentVersion,
                Font = new Font("Segoe UI Semibold", 10.8f),
                Location = new Point(16, 14),
                AutoSize = true
            }));

            (string Title, string Desc)[] whatsNewItems = new[]
            {
                ("YouTube WS", "добавлена функция из zapret-discord-youtube"),
                ("Тестирование", "улучшенные графики, выбор версии Zapret в окне тестирования."),
                ("Кастомизация", "настройщик тем в меню настроек"),
                ("Интерфейс и функционал", "переработан интерфейс, добавлены кнопки сброса параметров Zapret к стандартным значениям."),
                ("Раздел помощи", "добавлен раздел помощи и справочные кнопки к большинству функций")
            };

            int wy = 46;
            foreach (var wn in whatsNewItems)
            {
                Label lblWnTitle = RegisterPrimary(new Label
                {
                    Text = "•  " + wn.Title + " —",
                    Font = new Font("Segoe UI Semibold", 9.2f),
                    Location = new Point(16, wy),
                    AutoSize = true
                });
                cardWhatsNew.Controls.Add(lblWnTitle);

                int descX = 20 + TextRenderer.MeasureText(lblWnTitle.Text, lblWnTitle.Font).Width;
                Label lblWnDesc = RegisterSecondary(new Label
                {
                    Text = wn.Desc,
                    Font = new Font("Segoe UI", 9.1f),
                    Location = new Point(descX, wy),
                    AutoSize = true
                });
                cardWhatsNew.Controls.Add(lblWnDesc);
                wy += 25;
            }

            // Карточка 2: Обратная связь и Вопрос-Ответ
            Panel spacer = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardFeedback = RegisterCard(Theme.CreateCard(16));
            cardFeedback.Dock = DockStyle.Top;
            cardFeedback.Height = 206;

            cardFeedback.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Обратная связь и Вопрос-Ответ",
                Font = new Font("Segoe UI Semibold", 10.8f),
                Location = new Point(16, 14),
                AutoSize = true
            }));

            // Telegram
            cardFeedback.Controls.Add(RegisterSecondary(new Label { Text = "Telegram:", Location = new Point(16, 54), Size = new Size(146, 22), Font = new Font("Segoe UI Semibold", 9.2f) }));
            LinkLabel lnkTg = RegisterLink(new LinkLabel { Text = "@yafukuda", Location = new Point(166, 54), AutoSize = true, Font = new Font("Segoe UI", 9.5f) });
            lnkTg.LinkClicked += delegate { OpenUrl("https://t.me/yafukuda"); };
            Button btnCopyTg = RegisterButton(Theme.CreateButton("Скопировать"));
            btnCopyTg.Size = new Size(118, 30);
            btnCopyTg.Click += delegate { CopyTextToClipboard("@yafukuda"); };
            cardFeedback.Controls.Add(lnkTg);
            cardFeedback.Controls.Add(btnCopyTg);

            // Discord
            cardFeedback.Controls.Add(RegisterSecondary(new Label { Text = "Discord:", Location = new Point(16, 94), Size = new Size(146, 22), Font = new Font("Segoe UI Semibold", 9.2f) }));
            cardFeedback.Controls.Add(RegisterPrimary(new Label { Text = "beastieya", Location = new Point(166, 94), AutoSize = true, Font = new Font("Segoe UI", 9.5f) }));
            Button btnCopyDs = RegisterButton(Theme.CreateButton("Скопировать"));
            btnCopyDs.Size = new Size(118, 30);
            btnCopyDs.Click += delegate { CopyTextToClipboard("beastieya"); };
            cardFeedback.Controls.Add(btnCopyDs);

            // GitHub Issues (Вопрос-ответ)
            cardFeedback.Controls.Add(RegisterSecondary(new Label { Text = "Вопрос-ответ / Баги:", Location = new Point(16, 134), Size = new Size(146, 22), Font = new Font("Segoe UI Semibold", 9.2f) }));
            string issuesUrl = SelfUpdater.RepoUrl + "/issues";
            LinkLabel lnkIssues = RegisterLink(new LinkLabel { Text = "Beastiesss/ZapretManager/issues", Location = new Point(166, 134), AutoSize = true, Font = new Font("Segoe UI", 9.2f) });
            lnkIssues.LinkClicked += delegate { OpenUrl(issuesUrl); };
            Button btnOpenIssues = RegisterButton(Theme.CreateButton("Открыть GitHub Issues", primary: true));
            btnOpenIssues.Size = new Size(180, 32);
            btnOpenIssues.Click += delegate { OpenUrl(issuesUrl); };
            cardFeedback.Controls.Add(lnkIssues);
            cardFeedback.Controls.Add(btnOpenIssues);

            Label lblFeedbackNote = RegisterSecondary(new Label
            {
                Text = "Если нашли баг, есть идея по улучшению или вопрос — пишите в Telegram, Discord или создавайте тикет в GitHub Issues.",
                Location = new Point(16, 170),
                Size = new Size(680, 32),
                Font = new Font("Segoe UI", 8.5f)
            });
            cardFeedback.Controls.Add(lblFeedbackNote);

            // Кнопка с лапкой над кнопкой «Скопировать» (открывает коробочку с котиком)
            btnCatPaw = new CatPawButton { Size = new Size(34, 30) };
            if (sidebarTip != null) sidebarTip.SetToolTip(btnCatPaw, "Потыкай лапку");

            catBox = new CatBoxControl { Size = new Size(176, 114), Visible = false };
            btnCatPaw.PawActivated += delegate { if (catBox != null) catBox.RevealBox(); };
            cardFeedback.Controls.Add(btnCatPaw);
            cardFeedback.Controls.Add(catBox);

            cardFeedback.Resize += delegate
            {
                int rightBtnX = Math.Max(420, cardFeedback.ClientSize.Width - 196);
                btnCopyTg.Location = new Point(rightBtnX, 48);
                btnCopyDs.Location = new Point(rightBtnX, 88);
                btnOpenIssues.Location = new Point(rightBtnX, 128);
                btnCatPaw.Location = new Point(rightBtnX + (btnCopyTg.Width - btnCatPaw.Width) / 2, 12);
                int boxX = Math.Max(310, rightBtnX - catBox.Width - 28);
                catBox.Location = new Point(boxX, 42);
                lblFeedbackNote.Width = Math.Max(200, cardFeedback.ClientSize.Width - 32);
            };

            // Карточка 3: FAQ — Частые вопросы
            Panel spacerFaq = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardFaq = RegisterCard(Theme.CreateCard(16));
            cardFaq.Dock = DockStyle.Top;
            cardFaq.AutoSize = true;
            cardFaq.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            cardFaq.Padding = new Padding(16, 14, 16, 14);

            Label lblFaqHead = RegisterPrimary(new Label
            {
                Text = "FAQ — Частые вопросы",
                Font = new Font("Segoe UI Semibold", 10.8f),
                Location = new Point(16, 14),
                AutoSize = true
            });
            cardFaq.Controls.Add(lblFaqHead);

            (string Q, string A)[] faqItems = new[]
            {
                (
                    "Не открывается YouTube или Discord — какую стратегию выбрать?",
                    "Нажмите «Автоподбор лучшей стратегии» на вкладке «Обход» или «Протестировать стратегии» во вкладке «Тестирование». Программа изолированно проверит все general*.bat без разрыва текущей сети и покажет рабочие варианты с пингом по каждому серверу."
                ),
                (
                    "Чем отличается «Установить службу» от обычного «Запустить»?",
                    "«Запустить» включает обход до закрытия/перезагрузки ПК. «Установить службу» регистрирует системную службу Windows (zapret), которая работает в фоне и стартует автоматически вместе с системой."
                ),
                (
                    "Зачем отключать VPN, GoodbyeDPI, Xray или системный прокси?",
                    "Два DPI-обхода или VPN с TUN-драйвером перехватывают один и тот же сетевой трафик и мешают работе WinDivert. В разделе «Служба и система» конфликтующие процессы можно выгрузить в один клик."
                ),
                (
                    "Сохранятся ли мои списки доменов при обновлении версии Zapret?",
                    "Да. При скачивании или импорте новой версии zapret-discord-youtube менеджер автоматически переносит ваши пользовательские списки list-general-user.txt и list-exclude-user.txt."
                ),
                (
                    "Почему антивирус или Windows SmartScreen может предупреждать о файле?",
                    "Исходный код полностью открыт под лицензией MIT и собирается без цифровой подписи Microsoft, а для обхода DPI используется драйвер WinDivert из официальных релизов Flowseal."
                ),
                (
                    "Как настроить цвет интерфейса и частицы фона?",
                    "Откройте «Настройки» → кнопка «Тема». В окне можно выбрать одну из 4 тем, задать любой акцентный цвет через палитру и настроить количество, прозрачность и радиус частиц для тем «Сеть»."
                )
            };

            List<Label> faqAnswerLabels = new List<Label>();
            List<Label> faqQuestionLabels = new List<Label>();
            int fy = 46;
            foreach (var item in faqItems)
            {
                Label lq = RegisterPrimary(new Label
                {
                    Text = "•  " + item.Q,
                    Font = new Font("Segoe UI Semibold", 9.3f),
                    Location = new Point(16, fy),
                    Size = new Size(680, 20),
                    AutoSize = false
                });
                Label la = RegisterSecondary(new Label
                {
                    Text = item.A,
                    Font = new Font("Segoe UI", 8.8f),
                    Location = new Point(28, fy + 22),
                    Size = new Size(668, 38),
                    AutoSize = false
                });
                cardFaq.Controls.Add(lq);
                cardFaq.Controls.Add(la);
                faqQuestionLabels.Add(lq);
                faqAnswerLabels.Add(la);
                fy += 68;
            }
            cardFaq.MinimumSize = new Size(0, fy + 8);
            cardFaq.Resize += delegate
            {
                int availW = Math.Max(260, cardFaq.ClientSize.Width - 36);
                int cy = 46;
                for (int i = 0; i < faqQuestionLabels.Count; i++)
                {
                    Label lq = faqQuestionLabels[i];
                    Label la = faqAnswerLabels[i];
                    lq.Location = new Point(16, cy);
                    lq.Width = availW;
                    Size qSz = TextRenderer.MeasureText(lq.Text, lq.Font, new Size(availW, 0), TextFormatFlags.WordBreak);
                    lq.Height = Math.Max(20, qSz.Height + 2);
                    cy += lq.Height + 2;

                    la.Location = new Point(28, cy);
                    la.Width = Math.Max(220, availW - 12);
                    Size aSz = TextRenderer.MeasureText(la.Text, la.Font, new Size(la.Width, 0), TextFormatFlags.WordBreak);
                    la.Height = Math.Max(20, aSz.Height + 4);
                    cy += la.Height + 10;
                }
                cardFaq.Height = cy + 8;
            };

            page.Controls.Add(cardFaq);
            page.Controls.Add(spacerFaq);
            page.Controls.Add(cardFeedback);
            page.Controls.Add(spacer);
            page.Controls.Add(cardWhatsNew);
            page.Controls.Add(spacerWhatsNew);
            page.Controls.Add(cardDesc);
            return page;
        }

        void CopyTextToClipboard(string text)
        {
            try
            {
                Clipboard.SetText(text);
                Notify("Скопировано в буфер обмена: " + text, ToastKind.Success);
            }
            catch (Exception ex) { Warn("Не удалось скопировать: " + ex.Message); }
        }

        // =================================================================
        // Темизация (Dark / Light)
        // =================================================================
        void SwitchTheme(AppThemeMode mode)
        {
            Theme.SetMode(mode);
            ApplyTheme();
            Log.Write("Тема интерфейса изменена: " + mode, LogKind.Info);
        }

        void ApplyTheme()
        {
            ThemePalette p = Theme.Current;
            Theme.ApplyTitleBar(this, p);
            Theme.ApplyNativeScrollbars(this, p);

            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;

            sidebarPanel.BackColor = p.BgSidebar;
            sidebarPanel.Invalidate();
            sidebarHeader.BackColor = p.BgSidebar;
            sidebarNavPanel.BackColor = p.BgSidebar;
            sidebarFooter.BackColor = p.BgSidebar;

            headerPanel.BackColor = p.BgMain;
            contentHost.BackColor = p.BgMain;

            statusBar.BackColor = p.BgSidebar;
            statusBar.ForeColor = p.TextSecondary;
            statusLeft.ForeColor = p.TextSecondary;
            statusRight.ForeColor = p.TextMuted;

            foreach (NavEntry e in navEntries)
                e.Page.BackColor = p.BgMain;

            foreach (Panel c in cardPanels)
            {
                c.BackColor = p.BgCard;
                c.Invalidate();
            }

            foreach (Label l in primaryLabels) l.ForeColor = p.TextPrimary;
            foreach (Label l in secondaryLabels) l.ForeColor = p.TextSecondary;
            foreach (CheckBox cb in allCheckBoxes) cb.ForeColor = p.TextPrimary;

            foreach (Control inp in inputControls)
            {
                inp.BackColor = p.BgInput;
                inp.ForeColor = p.TextPrimary;
            }

            if (txtLog != null)
            {
                txtLog.BackColor = p.LogBg;
                txtLog.ForeColor = p.TextPrimary;
            }

            if (lnkFlowseal != null)
            {
                lnkFlowseal.LinkColor = p.Accent;
                lnkFlowseal.ActiveLinkColor = p.AccentHover;
                lnkFlowseal.VisitedLinkColor = p.Accent;
            }
            foreach (LinkLabel lnk in allLinks)
            {
                lnk.LinkColor = p.Accent;
                lnk.ActiveLinkColor = p.AccentHover;
                lnk.VisitedLinkColor = p.Accent;
            }

            if (lblCurrentThemeName != null)
                lblCurrentThemeName.Text = "Текущая: " + ThemeDisplayName(p.Mode);

            if (p.HasParticles)
            {
                bool wasEnabled = particles.Enabled;
                particles.PointColor = p.ParticlePoint;
                particles.LineColor = p.ParticleLine;
                particles.CursorLineColor = p.ParticleCursor;
                particles.Resize(ClientSize.Width, ClientSize.Height);
                if (!wasEnabled) particles.ResetFadeIn();
                particles.Start();
                if (particleOverlay != null)
                {
                    ApplyNeuralSettingsFromStore();
                    particleOverlay.SyncVisibility();
                }
            }
            else
            {
                particles.Pause();
                if (particleOverlay != null) particleOverlay.SyncVisibility();
            }

            foreach (Button b in allButtons) Theme.StyleButton(b, p);
            if (lvProbe != null) lvProbe.Invalidate();
            if (lvStrategies != null) lvStrategies.Invalidate();
            if (lvVersions != null) lvVersions.Invalidate();
            if (sparkline != null) sparkline.Invalidate();
            if (toasts != null) toasts.RefreshTheme();
            if (btnCatPaw != null) btnCatPaw.Invalidate();
            if (catBox != null) catBox.Invalidate();
            if (catOverlay != null) catOverlay.SyncTheme();
            UpdateNavStyles();
            UpdatePingPills();
            UpdateConflictsUi();
        }

        void ApplyNeuralSettingsFromStore()
        {
            int cnt = 46, pct = 54, rad = 115;
            int tmp;
            if (int.TryParse(Settings.Get("NeuralCount", "46"), out tmp)) cnt = Math.Max(15, Math.Min(80, tmp));
            if (int.TryParse(Settings.Get("NeuralOpacity", "54"), out tmp)) pct = Math.Max(15, Math.Min(90, tmp));
            if (int.TryParse(Settings.Get("NeuralRadius", "115"), out tmp)) rad = Math.Max(60, Math.Min(200, tmp));

            particles.MaxParticles = cnt;
            particles.MaxCursorDistance = rad;
            particles.Resize(ClientSize.Width, ClientSize.Height);
            if (particleOverlay != null)
                particleOverlay.OverlayOpacity = pct / 100f;
        }

        // =================================================================
        // Загрузка состояния в UI
        // =================================================================
        void LoadAllUiState()
        {
            suppressSettingEvents = true;
            try
            {
                statusRight.Text = "Zapret: " + Zapret.LocalVersion;

                RefreshStrategies();
                RefreshVersionsList();
                PopulateCompareStrategiesList();
                RefreshServiceDetails();
                LoadUserListsIntoUi();

                cmbFakeDiscord.Items.Clear();
                cmbFakeGame.Items.Clear();
                if (Zapret.HasActiveVersion)
                {
                    string curD = Zapret.CurrentFake("ACTIVE_DISCORD_UDP.bin");
                    string curG = Zapret.CurrentFake("ACTIVE_GAME_UDP.bin");
                    foreach (string f in Zapret.FakeFiles())
                    {
                        cmbFakeDiscord.Items.Add(f);
                        cmbFakeGame.Items.Add(f);
                    }
                    int sd = cmbFakeDiscord.Items.IndexOf(curD);
                    int sg = cmbFakeGame.Items.IndexOf(curG);
                    if (sd < 0 && cmbFakeDiscord.Items.Count > 0) sd = 0;
                    if (sg < 0 && cmbFakeGame.Items.Count > 0) sg = 0;
                    if (sd >= 0) cmbFakeDiscord.SelectedIndex = sd;
                    if (sg >= 0) cmbFakeGame.SelectedIndex = sg;

                    GameFilter g = Zapret.LoadGameFilter();
                    chkGameAll.Checked = g.Mode == "all";
                    chkGameTcp.Checked = g.Mode == "all" || g.Mode == "tcp";
                    chkGameUdp.Checked = g.Mode == "all" || g.Mode == "udp";
                    txtTcp.Text = g.TcpRange;
                    txtUdp.Text = g.UdpRange;

                    string st = Zapret.IpsetStatus();
                    cmbIpset.SelectedIndex = st == "loaded" ? 0 : st == "none" ? 1 : 2;
                    chkAutoUpdate.Checked = Zapret.AutoUpdateEnabled();

                    savedFakeDiscord = cmbFakeDiscord.SelectedItem as string ?? "";
                    savedFakeGame = cmbFakeGame.SelectedItem as string ?? "";
                    savedGameMode = g.Mode;
                    savedGameTcp = g.TcpRange;
                    savedGameUdp = g.UdpRange;
                    savedIpsetIndex = cmbIpset.SelectedIndex;

                    string wsMode = Zapret.IsV2 ? Zapret.LoadYoutubeWsMode() : "ws-disorder";
                    int wsIdx = Array.IndexOf(Zapret.YoutubeWsModes, wsMode);
                    if (wsIdx < 0) wsIdx = 2;
                    savedYoutubeWsIndex = wsIdx;
                    if (cmbYoutubeWs != null)
                    {
                        cmbYoutubeWs.Enabled = Zapret.IsV2;
                        cmbYoutubeWs.SelectedIndex = wsIdx;
                    }
                    if (lblYoutubeWsStatus != null)
                        lblYoutubeWsStatus.Text = Zapret.IsV2 ? ("Текущий режим: [" + wsMode + "]") : "Доступно в Zapret 2.0+ (winws2.exe)";
                }
                else
                {
                    savedFakeDiscord = "";
                    savedFakeGame = "";
                    savedGameMode = "disabled";
                    savedGameTcp = "1024-65535";
                    savedGameUdp = "1024-65535";
                    savedIpsetIndex = 1;
                    savedYoutubeWsIndex = 2;
                    if (cmbYoutubeWs != null)
                    {
                        cmbYoutubeWs.Enabled = false;
                        cmbYoutubeWs.SelectedIndex = 2;
                    }
                    if (lblYoutubeWsStatus != null)
                        lblYoutubeWsStatus.Text = "Версия Zapret не выбрана";
                }
                UpdateFilterApplyButtons();

                chkProbeAuto.Checked = Settings.GetBool("ProbeEvery5Min", false);
                if (chkSelfAutoUpdate != null) chkSelfAutoUpdate.Checked = Settings.GetBool("SelfAutoUpdate", true);
                if (chkWatchdog != null) chkWatchdog.Checked = Settings.GetBool("SmartWatchdog", true);
                ApplyNeuralSettingsFromStore();
                BuildProbeList();
            }
            finally
            {
                suppressSettingEvents = false;
            }
        }

        void LoadUserListsIntoUi()
        {
            if (txtGeneralUser == null || txtExcludeUser == null) return;
            txtGeneralUser.Text = ProfileManager.ReadUserList(ProfileManager.GeneralUserList);
            txtExcludeUser.Text = ProfileManager.ReadUserList(ProfileManager.ExcludeUserList);
        }

        // =================================================================
        // Статус обхода, трей и пинг-индикаторы
        // =================================================================
        void RefreshStatus()
        {
            Task.Run(delegate
            {
                StatusInfo st;
                try { st = Zapret.GetStatus(); }
                catch { return; }
                if (IsDisposed) return;
                BeginUi(delegate { UpdateStatusUi(st); });
            });
        }

        void UpdateStatusUi(StatusInfo st)
        {
            bool running = st.WinwsRunning;
            string strategy = Zapret.CurrentStrategy(st);
            TrayIconState iconState = busy ? TrayIconState.Busy : (running ? TrayIconState.Running : TrayIconState.Stopped);

            if (btnHeroPower != null) btnHeroPower.SetState(iconState);
            if (btnSidePower != null) btnSidePower.SetState(iconState);

            ThemePalette p = Theme.Current;
            if (!Zapret.HasActiveVersion)
            {
                lblHeroStatus.Text = "Версия Zapret не выбрана";
                lblHeroStatus.ForeColor = p.Warning;
                lblHeroDetail.Text = "Перейдите во вкладку «Версии Zapret», чтобы скачать релиз Flowseal или добавить архив.";
                sideStatusText = "Нет версии Zapret";
                sideDetailText = "Добавьте версию";
            }
            else if (running)
            {
                lblHeroStatus.Text = "Обход работает";
                lblHeroStatus.ForeColor = p.Success;
                lblHeroDetail.Text = "Стратегия: " + (strategy.Length > 0 ? strategy : "не определена") +
                    "  •  " + (st.ServiceInstalled ? "Служба Windows (" + st.ServiceState + ")" : "Автономный режим");
                sideStatusText = "Обход активен";
                sideDetailText = (strategy.Length > 0 ? strategy : "winws.exe") +
                    (IsAdmin() ? "" : "\nНет прав админа!");
            }
            else
            {
                lblHeroStatus.Text = "Обход выключен";
                lblHeroStatus.ForeColor = p.Danger;
                lblHeroDetail.Text = (strategy.Length > 0 ? "Выбранная стратегия: " + strategy : "Выберите стратегию или запустите автоподбор") +
                    (IsAdmin() ? "" : "  •  Запустите от имени администратора для службы");
                sideStatusText = "Обход выключен";
                sideDetailText = IsAdmin() ? "Готов к запуску" : "Без прав админа";
            }

            bool hasVer = Zapret.HasActiveVersion;
            bool svcOrProcActive = running || st.ServiceInstalled || string.Equals(st.ServiceState, "Running", StringComparison.OrdinalIgnoreCase);

            btnStart.Enabled = hasVer && !running && !busy;
            btnStop.Enabled = running && !busy;
            btnRestart.Enabled = hasVer && !busy && svcOrProcActive;
            btnInstall.Enabled = hasVer && !busy && listStrategies.SelectedItem != null;
            btnRemove.Enabled = !busy && st.ServiceInstalled && !running;
            btnSmartSelect.Enabled = hasVer && !busy;

            if (btnSvcInstall != null) btnSvcInstall.Enabled = hasVer && !busy && !st.ServiceInstalled;
            if (btnSvcRestart != null) btnSvcRestart.Enabled = hasVer && !busy && svcOrProcActive;
            if (btnSvcStop != null) btnSvcStop.Enabled = !busy && (running || string.Equals(st.ServiceState, "Running", StringComparison.OrdinalIgnoreCase));
            if (btnSvcRemove != null) btnSvcRemove.Enabled = !busy && st.ServiceInstalled;

            statusRight.Text = "Zapret: " + Zapret.LocalVersion;
            UpdateSidebarPowerTooltip();

            if (tray != null)
            {
                tray.Icon = AppIcons.GetTrayIcon(iconState);
                trayToggle.Text = running ? "Остановить обход" : "Запустить обход";
                trayService.Text = st.ServiceInstalled
                    ? "Удалить службу zapret (" + st.ServiceState + ")"
                    : "Установить службу (автозапуск)";
                UpdateTrayTooltip(running, strategy);
            }
        }

        void UpdateTrayTooltip(bool running, string strategy)
        {
            if (tray == null) return;
            string shortStrat = string.IsNullOrEmpty(strategy) ? "" : strategy.Replace("general ", "").Trim();
            StringBuilder sb = new StringBuilder();
            sb.Append("Zapret: ").Append(running ? "ВКЛ" : "ВЫКЛ");
            if (shortStrat.Length > 0) sb.Append(" (").Append(shortStrat).Append(")");
            if (hasPingSnapshot)
            {
                sb.Append(" | DC:");
                sb.Append(lastDiscordOk && lastDiscordMs >= 0 ? lastDiscordMs + "ms" : "×");
                sb.Append(" YT:");
                sb.Append(lastYouTubeOk && lastYouTubeMs >= 0 ? lastYouTubeMs + "ms" : "×");
            }
            string tip = sb.ToString();
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            tray.Text = tip;
        }

        void UpdatePingPills()
        {
            ThemePalette p = Theme.Current;
            ApplyPillStyle(lblPillDiscord, "Discord", hasPingSnapshot, lastDiscordOk, lastDiscordMs, p);
            ApplyPillStyle(lblPillYouTube, "YouTube", hasPingSnapshot, lastYouTubeOk, lastYouTubeMs, p);
        }

        static void ApplyPillStyle(Label pill, string name, bool ready, bool ok, long ms, ThemePalette p)
        {
            if (pill == null) return;
            pill.BackColor = p.BgCard;
            if (!ready)
            {
                pill.Text = name + ": …";
                pill.ForeColor = p.TextMuted;
            }
            else if (ok)
            {
                pill.Text = name + ": " + (ms >= 0 ? ms + " мс" : "OK");
                pill.ForeColor = ms > 250 ? p.Warning : p.Success;
            }
            else
            {
                pill.Text = name + ": нет";
                pill.ForeColor = p.Danger;
            }
        }

        // =================================================================
        // Управление стратегиями и фильтрами
        // =================================================================
        void RefreshStrategies()
        {
            string prev = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
            List<string> sorted = StrategyStats.SortStrategies(Zapret.Strategies());
            listStrategies.BeginUpdate();
            listStrategies.Items.Clear();
            foreach (string s in sorted) listStrategies.Items.Add(s);
            listStrategies.EndUpdate();
            int idx = listStrategies.Items.IndexOf(prev);
            if (idx < 0 && listStrategies.Items.Count > 0) idx = 0;
            if (idx >= 0) listStrategies.SelectedIndex = idx;
            UpdateStrategyInfo();
        }

        void UpdateStrategyInfo()
        {
            string s = listStrategies.SelectedItem as string;
            if (s == null)
            {
                lblStrategyPath.Text = "Стратегии не найдены";
                return;
            }
            int totalKey = KeyTargets().Count;
            StrategyStatEntry st = StrategyStats.Get(s);
            string summary = st != null && st.HasData
                ? st.FormatSummary(totalKey)
                : ("0/" + totalKey + "  •  —");
            lblStrategyPath.Text = s + ".bat   •   " + summary;
        }

        void RebuildTrayStrategiesMenu()
        {
            if (trayStrategies == null) return;
            trayStrategies.DropDownItems.Clear();
            if (!Zapret.HasActiveVersion)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("Нет активной версии Zapret") { Enabled = false };
                trayStrategies.DropDownItems.Add(empty);
                return;
            }

            List<string> sorted = StrategyStats.SortStrategies(Zapret.Strategies());
            if (sorted.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("Стратегии не найдены") { Enabled = false };
                trayStrategies.DropDownItems.Add(empty);
                return;
            }

            int totalKey = KeyTargets().Count;
            string active = Settings.Get("LastStrategy", "");
            foreach (string s in sorted)
            {
                string stratName = s;
                StrategyStatEntry stat = StrategyStats.Get(stratName);
                string summary = stat != null && stat.HasData
                    ? stat.FormatSummary(totalKey)
                    : ("0/" + totalKey + "  •  —");
                string label = stratName + "   [" + summary + "]";
                ToolStripMenuItem item = new ToolStripMenuItem(label)
                {
                    Checked = string.Equals(stratName, active, StringComparison.OrdinalIgnoreCase)
                };
                item.Click += delegate { ApplyStrategyByName(stratName); };
                trayStrategies.DropDownItems.Add(item);
            }
        }

        void StartSelectedStrategy()
        {
            string strat = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
            if (string.IsNullOrEmpty(strat))
            {
                Warn("Выберите стратегию в списке.");
                return;
            }
            Settings.Set("LastStrategy", strat);
            Settings.SetBool("BypassDesired", true);
            RunTask(() => Zapret.StartBypass(strat), "Запуск " + strat);
        }

        string CurrentUiGameMode()
        {
            if (chkGameAll.Checked || (chkGameTcp.Checked && chkGameUdp.Checked)) return "all";
            if (chkGameTcp.Checked) return "tcp";
            if (chkGameUdp.Checked) return "udp";
            return "disabled";
        }

        void UpdateFilterApplyButtons()
        {
            bool hasVer = Zapret.HasActiveVersion;
            bool isV2 = hasVer && Zapret.IsV2;

            string curD = cmbFakeDiscord != null ? (cmbFakeDiscord.SelectedItem as string ?? "") : "";
            string curG = cmbFakeGame != null ? (cmbFakeGame.SelectedItem as string ?? "") : "";
            bool fakeDirty = hasVer && (cmbFakeDiscord.Items.Count > 0 || cmbFakeGame.Items.Count > 0)
                && (!string.Equals(curD, savedFakeDiscord, StringComparison.Ordinal)
                 || !string.Equals(curG, savedFakeGame, StringComparison.Ordinal));
            if (btnApplyFakes != null) btnApplyFakes.Enabled = fakeDirty;
            if (btnResetFakes != null) btnResetFakes.Enabled = hasVer && (cmbFakeDiscord.Items.Count > 0 || cmbFakeGame.Items.Count > 0);

            string curTcp = txtTcp != null ? txtTcp.Text.Replace(" ", "") : "";
            string curUdp = txtUdp != null ? txtUdp.Text.Replace(" ", "") : "";
            bool gameDirty = hasVer && (
                !string.Equals(CurrentUiGameMode(), savedGameMode, StringComparison.Ordinal)
                || !string.Equals(curTcp, savedGameTcp, StringComparison.Ordinal)
                || !string.Equals(curUdp, savedGameUdp, StringComparison.Ordinal));
            if (btnGameApply != null) btnGameApply.Enabled = gameDirty;
            if (btnGameReset != null) btnGameReset.Enabled = hasVer;

            int curIpset = cmbIpset != null ? cmbIpset.SelectedIndex : 1;
            bool ipsetDirty = hasVer && curIpset >= 0 && curIpset != savedIpsetIndex;
            if (btnIpsetApply != null) btnIpsetApply.Enabled = ipsetDirty;
            if (btnIpsetReset != null) btnIpsetReset.Enabled = hasVer;

            int curWs = cmbYoutubeWs != null ? cmbYoutubeWs.SelectedIndex : 2;
            bool wsDirty = isV2 && curWs >= 0 && curWs != savedYoutubeWsIndex;
            if (btnYoutubeWsApply != null) btnYoutubeWsApply.Enabled = wsDirty;
            if (btnYoutubeWsReset != null) btnYoutubeWsReset.Enabled = isV2;
        }

        void FlashApplySuccess(Button btn, string flashText = "✓ Применено", string revertText = "Применить")
        {
            if (btn == null || btn.IsDisposed) return;
            btn.Text = flashText;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1400 };
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (!btn.IsDisposed) btn.Text = revertText;
            };
            t.Start();
        }

        void ApplyFakes()
        {
            string d = cmbFakeDiscord.SelectedItem as string;
            string g = cmbFakeGame.SelectedItem as string;
            if (d == null || g == null) return;
            bool ok = Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", d) & Zapret.ApplyFake("ACTIVE_GAME_UDP.bin", g);
            if (ok)
            {
                savedFakeDiscord = d;
                savedFakeGame = g;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnApplyFakes);
                Log.Write("Fake-файлы применены. Перезапустите обход.", LogKind.Info);
                Notify("Fake-пакеты применены. Перезапустите обход для вступления в силу.", ToastKind.Success);
            }
        }

        void ResetFakes()
        {
            if (!Zapret.HasActiveVersion || cmbFakeDiscord.Items.Count == 0 || cmbFakeGame.Items.Count == 0) return;
            int idx = cmbFakeDiscord.Items.IndexOf("quic_initial_www_google_com");
            if (idx < 0) idx = 0;
            int gIdx = cmbFakeGame.Items.IndexOf("quic_initial_www_google_com");
            if (gIdx < 0) gIdx = 0;

            suppressSettingEvents = true;
            cmbFakeDiscord.SelectedIndex = idx;
            cmbFakeGame.SelectedIndex = gIdx;
            suppressSettingEvents = false;

            string d = cmbFakeDiscord.SelectedItem as string;
            string g = cmbFakeGame.SelectedItem as string;
            if (d != null && g != null && (Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", d) & Zapret.ApplyFake("ACTIVE_GAME_UDP.bin", g)))
            {
                savedFakeDiscord = d;
                savedFakeGame = g;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnResetFakes, "✓ Сброшено", "Сбросить");
                Notify("Fake-пакеты сброшены на значения по умолчанию. Перезапустите обход.", ToastKind.Success);
            }
        }

        void ApplyGameFilter()
        {
            string tcp = Zapret.ValidateRange(txtTcp.Text);
            string udp = Zapret.ValidateRange(txtUdp.Text);
            if (chkGameTcp.Checked && tcp == null) { Warn("Неверный диапазон TCP."); return; }
            if (chkGameUdp.Checked && udp == null) { Warn("Неверный диапазон UDP."); return; }
            GameFilter g = Zapret.LoadGameFilter();
            g.Mode = CurrentUiGameMode();
            if (tcp != null) g.TcpRange = tcp;
            if (udp != null) g.UdpRange = udp;
            try
            {
                Zapret.SaveGameFilter(g);
                suppressSettingEvents = true;
                txtTcp.Text = g.TcpRange;
                txtUdp.Text = g.UdpRange;
                suppressSettingEvents = false;
                savedGameMode = g.Mode;
                savedGameTcp = g.TcpRange;
                savedGameUdp = g.UdpRange;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnGameApply);
                Log.Write("Игровой фильтр сохранён: " + g.Mode + ", TCP " + g.TcpRange + ", UDP " + g.UdpRange, LogKind.Ok);
                Notify("Игровой фильтр сохранён (" + g.Mode + ").", ToastKind.Success);
            }
            catch (Exception ex) { Log.Write("Ошибка сохранения: " + ex.Message, LogKind.Err); }
        }

        void ResetGameFilter()
        {
            if (!Zapret.HasActiveVersion) return;
            GameFilter g = new GameFilter { Mode = "disabled", TcpRange = "1024-65535", UdpRange = "1024-65535" };
            try
            {
                Zapret.SaveGameFilter(g);
                suppressSettingEvents = true;
                chkGameAll.Checked = false;
                chkGameTcp.Checked = false;
                chkGameUdp.Checked = false;
                txtTcp.Text = g.TcpRange;
                txtUdp.Text = g.UdpRange;
                suppressSettingEvents = false;

                savedGameMode = g.Mode;
                savedGameTcp = g.TcpRange;
                savedGameUdp = g.UdpRange;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnGameReset, "✓ Сброшено", "Сбросить");
                Log.Write("Игровой фильтр сброшен: disabled, TCP 1024-65535, UDP 1024-65535", LogKind.Ok);
                Notify("Игровой фильтр сброшен (disabled). Перезапустите обход.", ToastKind.Success);
            }
            catch (Exception ex) { Log.Write("Ошибка сброса: " + ex.Message, LogKind.Err); }
        }

        void ApplyIpset()
        {
            int idx = cmbIpset.SelectedIndex;
            string status = idx == 0 ? "loaded" : idx == 1 ? "none" : "any";
            if (Zapret.SetIpset(status))
            {
                savedIpsetIndex = idx;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnIpsetApply);
                Log.Write("Режим IPSet изменён. Перезапустите обход.", LogKind.Info);
                Notify("Режим IPSet («" + status + "») применён.", ToastKind.Success);
            }
        }

        void ResetIpset()
        {
            if (!Zapret.HasActiveVersion) return;
            suppressSettingEvents = true;
            cmbIpset.SelectedIndex = 1; // none — не фильтровать
            suppressSettingEvents = false;
            if (Zapret.SetIpset("none"))
            {
                savedIpsetIndex = 1;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnIpsetReset, "✓ Сброшено", "Сбросить");
                Notify("IPSet-фильтр сброшен (none — не фильтровать). Перезапустите обход.", ToastKind.Success);
            }
        }

        void ApplyYoutubeWs()
        {
            if (!Zapret.IsV2) return;
            int idx = cmbYoutubeWs != null ? cmbYoutubeWs.SelectedIndex : 2;
            if (idx < 0 || idx >= Zapret.YoutubeWsModes.Length) idx = 2;
            string mode = Zapret.YoutubeWsModes[idx];
            if (Zapret.SaveYoutubeWsMode(mode))
            {
                savedYoutubeWsIndex = idx;
                if (lblYoutubeWsStatus != null)
                    lblYoutubeWsStatus.Text = "Текущий режим: [" + mode + "]";
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnYoutubeWsApply);
                Notify("Режим YouTube WS («" + mode + "») применён. Перезапустите обход.", ToastKind.Success);
            }
        }

        void ResetYoutubeWs()
        {
            if (!Zapret.IsV2) return;
            const string defMode = "ws-disorder";
            const int defIdx = 2;
            suppressSettingEvents = true;
            if (cmbYoutubeWs != null) cmbYoutubeWs.SelectedIndex = defIdx;
            suppressSettingEvents = false;
            if (Zapret.SaveYoutubeWsMode(defMode))
            {
                savedYoutubeWsIndex = defIdx;
                if (lblYoutubeWsStatus != null)
                    lblYoutubeWsStatus.Text = "Текущий режим: [" + defMode + "]";
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnYoutubeWsReset, "✓ Сброшено", "Сбросить");
                Notify("Режим YouTube WS сброшен (ws-disorder). Перезапустите обход.", ToastKind.Success);
            }
        }

        // =================================================================
        // Проверка пинга и доступности сервисов
        // =================================================================
        void BuildProbeList(IList<ProbeTarget> targets = null)
        {
            if (targets == null) targets = NetworkProbe.AllTargets();
            lvProbe.BeginUpdate();
            lvProbe.Items.Clear();
            lvProbe.Groups.Clear();
            probeRowResults.Clear();
            string lastGroup = null;
            foreach (ProbeTarget t in targets)
            {
                if (!string.Equals(lastGroup, t.Group, StringComparison.Ordinal))
                {
                    lastGroup = t.Group;
                    ListViewItem hdr = new ListViewItem(new string[] { t.Group, "", "", "", "" });
                    hdr.Tag = "__group__";
                    lvProbe.Items.Add(hdr);
                }
                ListViewItem it = new ListViewItem(new string[] { t.Name, t.Address, "", "…", "" });
                it.Tag = t;
                lvProbe.Items.Add(it);
            }
            lvProbe.EndUpdate();
        }

        void StartProbe()
        {
            if (probeCts != null) return;
            List<ProbeTarget> targets = NetworkProbe.AllTargets();
            if (targets.Count == 0) return;

            BuildProbeList(targets);
            probeCts = new CancellationTokenSource();
            CancellationToken token = probeCts.Token;
            btnProbeRun.Enabled = false;
            btnProbeCancel.Enabled = true;
            lblProbeSummary.Text = "Проверка… 0 / " + targets.Count;
            lblProbeSummary.ForeColor = Theme.Current.TextPrimary;

            int total = targets.Count;
            int ok = 0, done = 0;

            Action<ProbeResult> report = delegate(ProbeResult r)
            {
                if (IsDisposed) return;
                BeginUi(delegate
                {
                    if (token.IsCancellationRequested) return;
                    ApplyProbeResult(r);
                    done++;
                    if (ProbeReachable(r)) ok++;
                    lblProbeSummary.Text = "Проверка… " + done + " / " + total + "  (доступно: " + ok + ")";
                });
            };

            Task.Run(async delegate
            {
                List<ProbeResult> all;
                try { all = await NetworkProbe.RunAsync(targets, report, token).ConfigureAwait(false); }
                catch { all = null; }
                BeginUi(delegate { EndProbe(all, total); });
            });
        }

        static long EffectivePingMs(ProbeResult r)
        {
            if (r == null) return -1;
            // Если ICMP вернул 0–2 мс (локальный TUN/VPN/Xray) — берём реальную HTTPS-задержку
            if (r.HttpOk && r.HttpMs > 0 && (!r.PingOk || r.PingMs <= 2))
                return r.HttpMs;
            if (r.PingOk && r.PingMs > 0)
                return r.PingMs;
            if (r.HttpOk && r.HttpMs >= 0)
                return r.HttpMs;
            return r.PingOk ? r.PingMs : -1;
        }

        void CloseProbeDetailPopup()
        {
            probeDetailLastKey = null;
            if (probeDetailPopup != null)
            {
                try { probeDetailPopup.Close(); probeDetailPopup.Dispose(); } catch { }
                probeDetailPopup = null;
            }
        }

        static void ExplainProbeDetail(string detail, out string title, out string body)
        {
            string d = (detail ?? "").Trim();
            string low = d.ToLowerInvariant();
            title = d;

            if (low.Contains("200"))
                body = "Сервер ответил успешно (200 OK). Соединение проходит свободно, блокировок нет.";
            else if (low.Contains("204"))
                body = "Сервер ответил успешно (204 No Content). Для служебных адресов проверки подключения это нормальный рабочий ответ.";
            else if (low.Contains("301") || low.Contains("302") || low.Contains("307") || low.Contains("308"))
                body = "Сервер перенаправил запрос (HTTP-редирект). Это значит, что соединение успешно дошло до сервера и обход работает.";
            else if (low.Contains("403"))
                body = "Сервер доступен и ответил (403 Forbidden — прямой доступ к корневой странице закрыт самим сервисом).\n\nДля CDN и API-доменов Discord/YouTube это абсолютно нормально и означает, что обход работает.";
            else if (low.Contains("404"))
                body = "Сервер доступен и ответил (404 Not Found — на корневом адресе нет веб-страницы).\n\nДля Gateway и API-серверов Discord это нормальный рабочий ответ — соединение не блокируется.";
            else if (low.Contains("400") || low.Contains("405"))
                body = "Сервер доступен и ответил на HTTPS-запрос (400/405). Соединение установлено, обход работает.";
            else if (low.Contains("429"))
                body = "Сервер доступен, но временно ограничил частоту проверок (429 Too Many Requests). Блокировки нет.";
            else if (low.Contains("500") || low.Contains("502") || low.Contains("503") || low.Contains("504"))
                body = "Соединение дошло до сервера, но на стороне самого сервиса временная ошибка (5xx).";
            else if (low.Contains("таймаут") || low.Contains("timeout") || low.Contains("timed out"))
                body = "Сервер не ответил за отведённое время. Вероятна блокировка DPI или провайдера — попробуйте другую стратегию на вкладке «Обход».";
            else if (low.Contains("tls") || low.Contains("ssl") || low.Contains("reset") || low.Contains("сброш") || low.Contains("eof") || low.Contains("closed"))
                body = "Соединение разорвано на этапе HTTPS/TLS-рукопожатия — типичный признак DPI-блокировки.\n\nЗапустите «Протестировать стратегии» или выберите другой конфиг.";
            else if (low.Contains("dns") || low.Contains("host") || low.Contains("неизвест"))
                body = "Не удалось разрешить доменное имя через DNS. Проверьте интернет-соединение или настройки DNS.";
            else if (low.Contains("ping") || low.Contains("пинг"))
                body = "Проверка доступности узла по протоколу ICMP (Ping).";
            else
                body = "Результат проверки подключения к узлу: " + d + ". Если строка подсвечена красным — узел недоступен, попробуйте другую стратегию.";
        }

        static string FormatCombinedPing(ProbeResult r)
        {
            if (r == null || r.Target == null) return "—";
            if (r.Target.PingOnly)
                return r.PingOk ? (r.PingMs + " / — мс") : "нет";
            string icmp = r.PingOk ? r.PingMs.ToString() : "—";
            string http = r.HttpOk ? r.HttpMs.ToString() : "нет";
            if (!r.PingOk && !r.HttpOk) return "нет";
            return icmp + " / " + http + (r.HttpOk ? " мс" : "");
        }

        void OnProbeListMouseMove(object sender, MouseEventArgs e)
        {
            if (lvProbe == null || lvProbe.IsDisposed) return;
            ListViewHitTestInfo hit = lvProbe.HitTest(e.Location);
            if (hit.Item == null || hit.SubItem == null || hit.Item.SubItems.Count < 5)
            {
                CloseProbeDetailPopup();
            CloseCompareDetailPopup();
                return;
            }

            bool isPingCol = hit.SubItem == hit.Item.SubItems[3];
            bool isDetailCol = hit.SubItem == hit.Item.SubItems[4];
            if (!isPingCol && !isDetailCol)
            {
                CloseProbeDetailPopup();
            CloseCompareDetailPopup();
                return;
            }

            string cellText = (hit.SubItem.Text ?? "").Trim();
            if (cellText.Length == 0 || cellText == "…" || cellText == "—")
            {
                CloseProbeDetailPopup();
            CloseCompareDetailPopup();
                return;
            }

            string key = (isPingCol ? "P|" : "D|") + hit.Item.Text + "|" + cellText;
            if (probeDetailLastKey == key && probeDetailPopup != null && !probeDetailPopup.IsDisposed)
                return;

            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            probeDetailLastKey = key;

            string title, body;
            if (isPingCol)
            {
                ProbeResult pr;
                probeRowResults.TryGetValue(hit.Item, out pr);
                string icmpStr = (pr != null && pr.PingOk) ? (pr.PingMs + " мс") : "нет ответа";
                string httpStr = (pr != null && pr.Target != null && pr.Target.PingOnly)
                    ? "не проверяется (только ICMP)"
                    : ((pr != null && pr.HttpOk) ? (pr.HttpMs + " мс") : "нет ответа");
                title = hit.Item.Text + " — Ping (ICMP / HTTPS)";
                body = "Формат: первое число — ICMP, второе — HTTPS.\n" +
                       "• ICMP Ping: " + icmpStr + " (базовый сетевой отклик; при работе через TUN/VPN/Xray часто равен 0–1 мс).\n" +
                       "• HTTPS: " + httpStr + " (реальная задержка открытия защищённого соединения через обход).";
            }
            else
            {
                ExplainProbeDetail(cellText, out title, out body);
                title = hit.Item.Text + " — " + title;
            }

            probeDetailPopup = new HelpTooltipPopup(title, body);

            Rectangle cell = hit.SubItem.Bounds;
            Point pt = lvProbe.PointToScreen(new Point(cell.Left, cell.Bottom + 4));
            Rectangle wa = Screen.FromControl(lvProbe).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(pt.X, wa.Right - probeDetailPopup.Width - 8));
            int y = pt.Y;
            if (y + probeDetailPopup.Height > wa.Bottom - 8)
                y = lvProbe.PointToScreen(new Point(cell.Left, cell.Top)).Y - probeDetailPopup.Height - 4;
            if (y < wa.Top + 8) y = wa.Top + 8;

            probeDetailPopup.ShowNoActivateAt(new Point(x, y));
        }

        static string ThemeDisplayName(AppThemeMode mode)
        {
            switch (mode)
            {
                case AppThemeMode.Light: return "Светлая";
                case AppThemeMode.NeuralDark: return "Сеть (Тёмная)";
                case AppThemeMode.NeuralLight: return "Сеть (Светлая)";
                default: return "Тёмная";
            }
        }

        void TickLivePing()
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return;
            if (livePingBusy || probeCts != null || compareCts != null || busy) return;

            List<ProbeTarget> all = NetworkProbe.AllTargets();
            List<ProbeTarget> pair = new List<ProbeTarget>(2);
            foreach (ProbeTarget t in all)
            {
                if (t.Name == "DiscordMain" || t.Name == "YouTubeWeb")
                    pair.Add(t);
            }
            if (pair.Count == 0) return;

            livePingBusy = true;
            Task.Run(async delegate
            {
                try
                {
                    List<ProbeResult> res = await NetworkProbe.RunAsync(pair, null, CancellationToken.None).ConfigureAwait(false);
                    long dcMs = -1, ytMs = -1;
                    bool dcOk = false, ytOk = false;
                    foreach (ProbeResult r in res)
                    {
                        bool good = ProbeReachable(r);
                        long ms = EffectivePingMs(r);
                        if (r.Target.Name == "DiscordMain") { dcOk = good; dcMs = ms; }
                        else if (r.Target.Name == "YouTubeWeb") { ytOk = good; ytMs = ms; }
                    }
                    BeginUi(delegate
                    {
                        hasPingSnapshot = true;
                        lastDiscordOk = dcOk;
                        lastDiscordMs = dcMs;
                        lastYouTubeOk = ytOk;
                        lastYouTubeMs = ytMs;
                        UpdatePingPills();
                        if (sparkline != null) sparkline.AddSample(dcMs, dcOk, ytMs, ytOk);
                    });
                }
                catch { }
                finally { livePingBusy = false; }
            });
        }

        void StopProbe()
        {
            if (probeCts != null) probeCts.Cancel();
        }

        static bool ProbeReachable(ProbeResult r)
        {
            return r.Target != null && (r.Target.PingOnly ? r.PingOk : r.HttpOk);
        }

        void ApplyProbeResult(ProbeResult r)
        {
            if (r == null || r.Target == null) return;
            ListViewItem it = null;
            foreach (ListViewItem i in lvProbe.Items)
            {
                if (ReferenceEquals(i.Tag, r.Target)) { it = i; break; }
                ProbeTarget t = i.Tag as ProbeTarget;
                if (t != null && string.Equals(t.Name, r.Target.Name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t.Address, r.Target.Address, StringComparison.OrdinalIgnoreCase))
                {
                    it = i;
                    break;
                }
            }
            if (it == null) return;
            probeRowResults[it] = r;
            it.SubItems[2].Text = r.Ip ?? "";
            it.SubItems[3].Text = FormatCombinedPing(r);
            it.SubItems[4].Text = r.Detail ?? "";
            bool good = ProbeReachable(r);
            it.ForeColor = good ? Theme.Current.Success : Theme.Current.Danger;
        }

        void EndProbe(List<ProbeResult> all, int total)
        {
            if (probeCts != null) { probeCts.Dispose(); probeCts = null; }
            btnProbeRun.Enabled = true;
            btnProbeCancel.Enabled = false;

            if (all == null)
            {
                lblProbeSummary.Text = "Проверка прервана";
                return;
            }

            int ok = 0, okDiscord = 0, nDiscord = 0, okYouTube = 0, nYouTube = 0, okGoogle = 0, nGoogle = 0;
            bool discordBad = false, googleBad = false;
            long dcMs = -1, ytMs = -1;
            long pingSum = 0; int pingCnt = 0;
            bool dcOk = false, ytOk = false;

            foreach (ProbeResult r in all)
            {
                ApplyProbeResult(r);
                bool good = ProbeReachable(r);
                if (good)
                {
                    ok++;
                    long m = EffectivePingMs(r);
                    if (m >= 0) { pingSum += m; pingCnt++; }
                }
                string g = r.Target.Group ?? "";
                if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                {
                    nDiscord++;
                    if (good) okDiscord++;
                    if (r.Target.Name == "DiscordMain")
                    {
                        dcOk = good;
                        dcMs = EffectivePingMs(r);
                    }
                    if (r.Target.Name == "DiscordMain" || r.Target.Name == "DiscordCDN") { if (!good) discordBad = true; }
                }
                else if (g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                {
                    nYouTube++;
                    nGoogle++;
                    if (good) { okYouTube++; okGoogle++; }
                    if (r.Target.Name == "YouTubeWeb")
                    {
                        ytOk = good;
                        ytMs = EffectivePingMs(r);
                    }
                    if (r.Target.Name == "YouTubeWeb") { if (!good) googleBad = true; }
                }
                else if (g.StartsWith("Google", StringComparison.OrdinalIgnoreCase))
                {
                    nGoogle++;
                    if (good) okGoogle++;
                    if (r.Target.Name == "GoogleMain") { if (!good) googleBad = true; }
                }
            }

            // Сохраняем живую статистику для текущей активной стратегии
            string activeStrat = Settings.Get("LastStrategy", "");
            if (!string.IsNullOrEmpty(activeStrat) && Zapret.IsWinwsRunning())
            {
                long avg = pingCnt > 0 ? pingSum / pingCnt : -1;
                StrategyStats.Record(activeStrat, okYouTube, nYouTube, okDiscord, nDiscord, avg);
                UpdateStrategyInfo();
            }

            hasPingSnapshot = true;
            lastDiscordOk = dcOk || okDiscord > 0;
            lastDiscordMs = dcMs;
            lastYouTubeOk = ytOk || okGoogle > 0;
            lastYouTubeMs = ytMs;
            UpdatePingPills();
            if (sparkline != null) sparkline.AddSample(lastDiscordMs, lastDiscordOk, lastYouTubeMs, lastYouTubeOk);

            ThemePalette p = Theme.Current;
            lblProbeSummary.Text = string.Format("Доступно: {0}/{1}   •   Discord: {2}/{3}   •   YouTube/Google: {4}/{5}",
                ok, all.Count, okDiscord, nDiscord, okGoogle, nGoogle);
            lblProbeSummary.ForeColor = ok == all.Count ? p.Success : (ok == 0 ? p.Danger : p.Warning);
            if (lvProbe != null) lvProbe.Invalidate();

            DateTime now = DateTime.Now;
            if (chkProbeAuto.Checked && lastProbeTotal > 0)
            {
                if (lastProbeOk > 0) NotifyIfBecameUnavailable("Discord", discordBad, now);
                NotifyIfBecameUnavailable("YouTube/Google", googleBad, now);
            }
            lastProbeOk = ok;
            lastProbeTotal = all.Count;
            EvaluateWatchdog(all);
            RefreshStatus();
        }

        void EvaluateWatchdog(List<ProbeResult> all)
        {
            if (chkWatchdog == null || !chkWatchdog.Checked) return;
            if (!Zapret.HasActiveVersion || busy || watchdogRunning) return;

            WatchdogReport rep = SmartWatchdog.Evaluate(all);
            if (rep.Verdict == WatchdogVerdict.InternetDown)
            {
                watchdogFailStreak = 0;
                Log.Write("Детектор падений: " + rep.Reason + " — смена стратегии не предлагается.", LogKind.Info);
                return;
            }
            if (rep.Verdict == WatchdogVerdict.AllHealthy)
            {
                watchdogFailStreak = 0;
                return;
            }

            watchdogFailStreak++;
            bool confirmedByDiscordLogs = rep.Verdict == WatchdogVerdict.BypassFailureDiscordLogs;
            if (!confirmedByDiscordLogs && watchdogFailStreak < 2) return;
            if ((DateTime.Now - lastWatchdogNotify).TotalMinutes < 20) return;

            watchdogRunning = true;
            lastWatchdogNotify = DateTime.Now;
            Log.Write("Детектор падений: " + rep.Reason + " — тихий поиск рабочей стратегии…", LogKind.Warn);

            Task.Run(async delegate
            {
                string active = Settings.Get("LastStrategy", "");
                List<string> candidates = StrategyStats.SortStrategies(Zapret.Strategies());
                List<ProbeTarget> keyTargets = KeyTargets();
                string bestFound = null;
                IsolatedPortSlot portSlot = new IsolatedPortSlot();

                try
                {
                    int tried = 0;
                    foreach (string name in candidates)
                    {
                        if (string.Equals(name, active, StringComparison.OrdinalIgnoreCase)) continue;
                        if (tried++ >= 8) break; // проверяем до 8 лучших кандидатов, чтобы не затягивать

                        try
                        {
                            var probe = await RunIsolatedStrategyProbeAsync(name, keyTargets, portSlot, 650, CancellationToken.None).ConfigureAwait(false);
                            if (probe.Results == null) continue;
                            List<ProbeResult> res = probe.Results;
                            int dcOk = 0, dcTot = 0, ytOk = 0, ytTot = 0;
                            long sumMs = 0; int msCnt = 0;
                            foreach (ProbeResult r in res)
                            {
                                bool g = ProbeReachable(r);
                                string grp = r.Target.Group ?? "";
                                if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { dcTot++; if (g) dcOk++; }
                                else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) { ytTot++; if (g) ytOk++; }
                                if (g)
                                {
                                    long m = EffectivePingMs(r);
                                    if (m >= 0) { sumMs += m; msCnt++; }
                                }
                            }
                            StrategyStats.Record(name, ytOk, ytTot, dcOk, dcTot, msCnt > 0 ? sumMs / msCnt : -1);
                            if (dcOk > 0 && ytOk > 0)
                            {
                                bestFound = name;
                                break;
                            }
                        }
                        catch { }
                    }
                }
                finally
                {
                    watchdogRunning = false;
                }

                if (!string.IsNullOrEmpty(bestFound))
                {
                    BeginUi(delegate
                    {
                        pendingSuggestedStrategy = bestFound;
                        Log.Write("Детектор падений предлагает переключиться на стратегию: " + bestFound, LogKind.Ok);
                        tray.ShowBalloonTip(
                            12000,
                            "Zapret Manager — найден рабочий конфиг",
                            rep.Reason + "\nРекомендуется: " + bestFound + "\nНажмите на это уведомление, чтобы переключиться.",
                            ToolTipIcon.Info);
                    });
                }
            });
        }

        void NotifyIfBecameUnavailable(string name, bool bad, DateTime now)
        {
            if (!bad) { trayAlerted.Remove(name); return; }
            DateTime prev;
            if (trayAlerted.TryGetValue(name, out prev) && (now - prev).TotalMinutes < 15) return;
            trayAlerted[name] = now;
            tray.ShowBalloonTip(8000, "Zapret Manager", name + ": сервисы недоступны.\nПопробуйте автоподбор стратегии.", ToolTipIcon.Warning);
        }

        // =================================================================
        // Smart Auto-Select / Изолированное сравнение стратегий (БЕЗ разрыва сети!)
        // =================================================================
        sealed class IsolatedPortSlot
        {
            public int Start;
            public int End;
        }

        static async Task<(List<ProbeResult> Results, string FailedState)> RunIsolatedStrategyProbeAsync(
            string strategy,
            IList<ProbeTarget> targets,
            IsolatedPortSlot portSlot,
            int startupDelayMs,
            CancellationToken token)
        {
            const int BlockSize = 100;
            const int DefaultStart = 58200;
            const int MaxPortRetries = 3;

            int minFree = Math.Max(16, targets.Count * 2);

            for (int attempt = 0; attempt < MaxPortRetries; attempt++)
            {
                token.ThrowIfCancellationRequested();

                // Проверяем доступность текущего диапазона перед запуском winws;
                // если не выбран или занят — ищем новый свободный диапазон портов.
                if (portSlot.Start <= 0 || !NetworkProbe.HasEnoughFreePorts(portSlot.Start, portSlot.End, minFree))
                {
                    int prevStart = portSlot.Start;
                    int preferred = prevStart > 0 ? prevStart + BlockSize : DefaultStart;
                    var range = NetworkProbe.FindFreePortRange(BlockSize, preferred, minFree, excludeStart: prevStart);
                    portSlot.Start = range.Start;
                    portSlot.End = range.End;
                    if (prevStart > 0 || range.Start != DefaultStart)
                    {
                        Log.Write(string.Format("Изолированный тест: выбран свободный диапазон портов {0}–{1}.",
                            portSlot.Start, portSlot.End), LogKind.Info);
                    }
                }

                Process testProc = null;
                try
                {
                    testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                    if (testProc == null)
                        return (null, "не запустился");

                    await Task.Delay(startupDelayMs, token).ConfigureAwait(false);
                    if (testProc.HasExited)
                        return (null, "завершился с ошибкой");

                    List<ProbeResult> res = await NetworkProbe.QuickIsolatedAsync(targets, portSlot.Start, portSlot.End, token).ConfigureAwait(false);
                    return (res, null);
                }
                catch (IsolatedPortExhaustedException)
                {
                    // Во время теста порты в текущем диапазоне оказались заняты —
                    // принудительно сбрасываем диапазон и ищем новый свободный на следующей итерации.
                    int exhaustedStart = portSlot.Start;
                    var nextRange = NetworkProbe.FindFreePortRange(BlockSize, exhaustedStart + BlockSize, minFree, excludeStart: exhaustedStart);
                    portSlot.Start = nextRange.Start;
                    portSlot.End = nextRange.End;
                    Log.Write(string.Format("Порты {0}–{1} заняты при тесте «{2}» — повтор на новом диапазоне {3}–{4}.",
                        exhaustedStart, exhaustedStart + BlockSize - 1, strategy, portSlot.Start, portSlot.End), LogKind.Warn);
                }
                finally
                {
                    if (testProc != null)
                    {
                        try { if (!testProc.HasExited) testProc.Kill(); } catch { }
                        finally { testProc.Dispose(); }
                    }
                }
            }

            return (null, "порты заняты");
        }

        sealed class StabilityCheckResult
        {
            public int StabilityPct = -1;
            public long JitterMs = -1;
            public long AvgMs = -1;
            public int OkRounds;
            public int TotalRounds;
            public int LastOkCount;
            public bool LastDcOk;
            public bool LastYtOk;
            public List<ProbeResult> LastResults;
            public string FailedState;
        }

        /// <summary>
        /// Прогоняет несколько последовательных раундов на одном изолированном процессе winws
        /// (с автоматическим переподбором свободного диапазона портов при необходимости)
        /// и вычисляет процент стабильности и джиттер задержки (±мс).
        /// </summary>
        static async Task<StabilityCheckResult> RunStabilityCheckAsync(
            string strategy,
            IList<ProbeTarget> targets,
            IsolatedPortSlot portSlot,
            int rounds,
            int delayBetweenRoundsMs,
            Action<int, int> onRoundProgress,
            CancellationToken token)
        {
            const int BlockSize = 100;
            const int DefaultStart = 58200;
            int minFree = Math.Max(16, targets.Count * 2);

            StabilityCheckResult res = new StabilityCheckResult { TotalRounds = rounds };
            List<long> roundLatencies = new List<long>(rounds);
            int okRounds = 0;

            if (portSlot.Start <= 0 || !NetworkProbe.HasEnoughFreePorts(portSlot.Start, portSlot.End, minFree))
            {
                var range = NetworkProbe.FindFreePortRange(BlockSize, portSlot.Start > 0 ? portSlot.Start + BlockSize : DefaultStart, minFree, excludeStart: portSlot.Start);
                portSlot.Start = range.Start;
                portSlot.End = range.End;
            }

            Process testProc = null;
            try
            {
                testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                if (testProc == null) { res.FailedState = "не запустился"; return res; }
                await Task.Delay(700, token).ConfigureAwait(false);
                if (testProc.HasExited) { res.FailedState = "завершился с ошибкой"; return res; }

                for (int r = 0; r < rounds; r++)
                {
                    token.ThrowIfCancellationRequested();
                    if (onRoundProgress != null) onRoundProgress(r + 1, rounds);

                    List<ProbeResult> probe = null;
                    for (int portTry = 0; portTry < 2; portTry++)
                    {
                        try
                        {
                            probe = await NetworkProbe.QuickIsolatedAsync(targets, portSlot.Start, portSlot.End, token).ConfigureAwait(false);
                            break;
                        }
                        catch (IsolatedPortExhaustedException)
                        {
                            if (testProc != null)
                            {
                                try { if (!testProc.HasExited) testProc.Kill(); } catch { }
                                finally { testProc.Dispose(); testProc = null; }
                            }
                            int oldStart = portSlot.Start;
                            var next = NetworkProbe.FindFreePortRange(BlockSize, oldStart + BlockSize, minFree, excludeStart: oldStart);
                            portSlot.Start = next.Start;
                            portSlot.End = next.End;
                            Log.Write(string.Format("Тест стабильности «{0}»: переключение портов {1}–{2} -> {3}–{4}.",
                                strategy, oldStart, oldStart + BlockSize - 1, portSlot.Start, portSlot.End), LogKind.Warn);

                            testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                            if (testProc == null) { res.FailedState = "не запустился"; return res; }
                            await Task.Delay(700, token).ConfigureAwait(false);
                            if (testProc.HasExited) { res.FailedState = "завершился с ошибкой"; return res; }
                        }
                    }

                    if (probe == null)
                    {
                        res.FailedState = "порты заняты";
                        return res;
                    }

                    res.LastResults = probe;
                    int okCount = 0, dcCnt = 0, ytCnt = 0;
                    long sumMs = 0;
                    int msCount = 0;
                    foreach (ProbeResult pr in probe)
                    {
                        bool good = ProbeReachable(pr);
                        string grp = pr.Target.Group ?? "";
                        if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { if (good) dcCnt++; }
                        else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) { if (good) ytCnt++; }
                        if (good)
                        {
                            okCount++;
                            long m = EffectivePingMs(pr);
                            if (m >= 0) { sumMs += m; msCount++; }
                        }
                    }

                    res.LastOkCount = okCount;
                    res.LastDcOk = dcCnt > 0;
                    res.LastYtOk = ytCnt > 0;
                    if (dcCnt > 0 && ytCnt > 0)
                    {
                        okRounds++;
                        if (msCount > 0) roundLatencies.Add(sumMs / msCount);
                    }

                    if (r + 1 < rounds && delayBetweenRoundsMs > 0)
                        await Task.Delay(delayBetweenRoundsMs, token).ConfigureAwait(false);
                }
            }
            finally
            {
                if (testProc != null)
                {
                    try { if (!testProc.HasExited) testProc.Kill(); } catch { }
                    finally { testProc.Dispose(); }
                }
            }

            res.OkRounds = okRounds;
            res.StabilityPct = rounds > 0 ? (int)Math.Round(100.0 * okRounds / rounds) : 0;
            if (roundLatencies.Count > 0)
            {
                long totalMs = 0;
                foreach (long v in roundLatencies) totalMs += v;
                long avg = totalMs / roundLatencies.Count;
                res.AvgMs = avg;
                if (roundLatencies.Count >= 2)
                {
                    long devSum = 0;
                    foreach (long v in roundLatencies) devSum += Math.Abs(v - avg);
                    res.JitterMs = devSum / roundLatencies.Count;
                }
                else
                {
                    res.JitterMs = 0;
                }
            }
            return res;
        }

        void StartSelectedStabilityTest()
        {
            if (busy || compareCts != null) return;
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            if (lvStrategies == null || lvStrategies.SelectedItems.Count == 0)
            {
                Notify("Выберите стратегию в таблице для проверки стабильности.", ToastKind.Info);
                return;
            }

            ListViewItem selItem = lvStrategies.SelectedItems[0];
            string strategy = selItem.Tag as string;
            if (string.IsNullOrEmpty(strategy)) return;

            const int Rounds = 6;
            busy = true;
            compareCts = new CancellationTokenSource();
            CancellationToken token = compareCts.Token;
            btnCompareRun.Enabled = false;
            btnSmartSelect.Enabled = false;
            btnCompareCancel.Enabled = true;
            btnCompareApply.Enabled = false;
            if (btnCompareStability != null) btnCompareStability.Enabled = false;
            if (cmbCompareVersion != null) cmbCompareVersion.Enabled = false;
            CloseCompareDetailPopup();

            Task.Run(async delegate
            {
                List<ProbeTarget> keyTargets = KeyTargets();
                IsolatedPortSlot portSlot = new IsolatedPortSlot();
                StabilityCheckResult stab = null;
                try
                {
                    stab = await RunStabilityCheckAsync(
                        strategy,
                        keyTargets,
                        portSlot,
                        Rounds,
                        800,
                        delegate(int cur, int tot)
                        {
                            BeginUi(delegate
                            {
                                SetStatusText(string.Format("Проверка стабильности «{0}»: раунд {1}/{2}…", strategy, cur, tot));
                                if (!selItem.ListView.IsDisposed && selItem.Index >= 0 && selItem.SubItems.Count > 6)
                                {
                                    selItem.SubItems[5].Text = string.Format("раунд {0}/{1}…", cur, tot);
                                    selItem.ForeColor = Theme.Current.TextMuted;
                                }
                            });
                        },
                        token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    stab = new StabilityCheckResult { TotalRounds = Rounds, FailedState = "ошибка: " + ex.Message };
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (compareCts != null) { compareCts.Dispose(); compareCts = null; }
                        busy = false;
                        btnCompareRun.Enabled = true;
                        btnSmartSelect.Enabled = Zapret.HasActiveVersion;
                        btnCompareCancel.Enabled = false;
                        bool hasSel = lvStrategies.SelectedItems.Count > 0;
                        btnCompareApply.Enabled = hasSel;
                        if (btnCompareStability != null) btnCompareStability.Enabled = hasSel;
                        if (cmbCompareVersion != null) cmbCompareVersion.Enabled = compareVersionItems.Count > 0;

                        if (token.IsCancellationRequested)
                        {
                            SetStatusText("Проверка стабильности остановлена.");
                            return;
                        }
                        if (stab == null) return;

                        if (stab.LastResults != null)
                        {
                            lock (compareRowDetails) compareRowDetails[strategy] = stab.LastResults;
                        }

                        if (!string.IsNullOrEmpty(stab.FailedState))
                        {
                            if (selItem.ListView != null && selItem.Index >= 0 && selItem.SubItems.Count > 6)
                            {
                                selItem.SubItems[5].Text = "—";
                                selItem.SubItems[6].Text = stab.FailedState;
                                selItem.ForeColor = Theme.Current.Danger;
                            }
                            SetStatusText("Стабильность «" + strategy + "»: " + stab.FailedState);
                            Notify("Не удалось проверить стабильность «" + strategy + "»: " + stab.FailedState, ToastKind.Warning);
                            return;
                        }

                        string stabText = stab.JitterMs >= 0
                            ? string.Format("{0}% (±{1} мс)", stab.StabilityPct, stab.JitterMs)
                            : stab.StabilityPct + "%";
                        bool isGood = stab.StabilityPct >= 67;
                        if (selItem.ListView != null && selItem.Index >= 0 && selItem.SubItems.Count > 6)
                        {
                            selItem.SubItems[2].Text = stab.LastDcOk ? "OK" : "нет";
                            selItem.SubItems[3].Text = stab.LastYtOk ? "OK" : "нет";
                            selItem.SubItems[4].Text = stab.AvgMs >= 0 ? stab.AvgMs + " мс" : "—";
                            selItem.SubItems[5].Text = stabText;
                            selItem.SubItems[6].Text = string.Format("{0}/{1} раундов", stab.OkRounds, stab.TotalRounds);
                            selItem.ForeColor = isGood ? Theme.Current.Success : (stab.OkRounds > 0 ? Theme.Current.Warning : Theme.Current.Danger);
                        }

                        string summary = string.Format(
                            "«{0}»: стабильность {1} ({2}/{3} раундов{4})",
                            strategy, stabText, stab.OkRounds, stab.TotalRounds,
                            stab.AvgMs >= 0 ? ", ср. " + stab.AvgMs + " мс" : "");
                        SetStatusText(summary);
                        Notify(summary, isGood ? ToastKind.Success : ToastKind.Warning);
                    });
                }
            });
        }

        void StartSmartAutoSelect(bool fromWizard)
        {
            if (busy || compareCts != null) return;
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            List<string> all = Zapret.Strategies();
            if (all.Count == 0)
            {
                Warn("Стратегии не найдены в активной версии Zapret.");
                return;
            }

            SwitchPage(1);
            busy = true;
            compareCts = new CancellationTokenSource();
            CancellationToken token = compareCts.Token;
            btnCompareRun.Enabled = false;
            btnSmartSelect.Enabled = false;
            btnCompareCancel.Enabled = true;
            btnCompareApply.Enabled = false;
            if (btnCompareStability != null) btnCompareStability.Enabled = false;
            if (cmbCompareVersion != null) cmbCompareVersion.Enabled = false;
            lock (compareRowDetails) compareRowDetails.Clear();
            CloseCompareDetailPopup();

            int totalKeyTargets = KeyTargets().Count;
            lvStrategies.BeginUpdate();
            lvStrategies.Items.Clear();
            for (int k = 0; k < all.Count; k++)
            {
                ListViewItem initItem = new ListViewItem(new string[]
                {
                    (k + 1) + ".",
                    all[k],
                    "—",
                    "—",
                    "—",
                    "—",
                    string.Format("0/{0} серверов", totalKeyTargets)
                });
                initItem.Tag = all[k];
                initItem.ForeColor = Theme.Current.TextSecondary;
                lvStrategies.Items.Add(initItem);
            }
            lvStrategies.EndUpdate();
            SetStatusText("Подбор стратегии…");

            Task.Run(async delegate
            {
                List<ProbeTarget> keyTargets = KeyTargets();
                List<CompareRow> rows = new List<CompareRow>();
                IsolatedPortSlot portSlot = new IsolatedPortSlot();

                try
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (token.IsCancellationRequested) break;
                        string name = all[i];
                        int rowIdx = i;
                        BeginUi(delegate
                        {
                            SetStatusText(string.Format("Тестирование ({0}/{1}): {2}", rowIdx + 1, all.Count, name));
                            if (rowIdx < lvStrategies.Items.Count)
                            {
                                ListViewItem live = lvStrategies.Items[rowIdx];
                                live.SubItems[2].Text = "…";
                                live.SubItems[3].Text = "…";
                                live.SubItems[4].Text = "…";
                                live.SubItems[5].Text = "—";
                                live.SubItems[6].Text = "проверка…";
                                live.ForeColor = Theme.Current.TextMuted;
                                live.EnsureVisible();
                            }
                        });

                        CompareRow finishedRow = null;
                        try
                        {
                            // Запускаем изолированный winws/winws2 на проверенном свободном диапазоне портов!
                            // Активный процесс / служба пользователя НЕ останавливаются.
                            var probe = await RunIsolatedStrategyProbeAsync(name, keyTargets, portSlot, 700, token).ConfigureAwait(false);
                            if (probe.Results == null)
                            {
                                finishedRow = new CompareRow { Name = name, State = probe.FailedState ?? "не запустился" };
                                rows.Add(finishedRow);
                                continue;
                            }

                            List<ProbeResult> res = probe.Results;
                            lock (compareRowDetails) compareRowDetails[name] = res;

                            int okCount = 0, dcCnt = 0, dcTot = 0, ytCnt = 0, ytTot = 0;
                            long sumMs = 0;
                            int msCount = 0;
                            foreach (ProbeResult r in res)
                            {
                                bool good = ProbeReachable(r);
                                string grp = r.Target.Group ?? "";
                                if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { dcTot++; if (good) dcCnt++; }
                                else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) { ytTot++; if (good) ytCnt++; }

                                if (good)
                                {
                                    okCount++;
                                    long m = EffectivePingMs(r);
                                    if (m >= 0) { sumMs += m; msCount++; }
                                }
                            }
                            long avgMs = msCount > 0 ? sumMs / msCount : -1;
                            StrategyStats.Record(name, ytCnt, ytTot, dcCnt, dcTot, avgMs);
                            bool dcOk = dcCnt > 0;
                            bool ytOk = ytCnt > 0;
                            finishedRow = new CompareRow
                            {
                                Name = name,
                                Ok = dcOk && ytOk,
                                DiscordOk = dcOk,
                                YouTubeOk = ytOk,
                                OkCount = okCount,
                                AvgMs = avgMs,
                                State = string.Format("{0}/{1} серверов", okCount, keyTargets.Count)
                            };
                            rows.Add(finishedRow);
                        }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex)
                        {
                            finishedRow = new CompareRow { Name = name, State = "ошибка: " + ex.Message };
                            rows.Add(finishedRow);
                        }
                        finally
                        {
                            if (finishedRow != null)
                            {
                                CompareRow rSnap = finishedRow;
                                BeginUi(delegate
                                {
                                    if (rowIdx < lvStrategies.Items.Count)
                                    {
                                        ListViewItem it = lvStrategies.Items[rowIdx];
                                        it.SubItems[2].Text = rSnap.DiscordOk ? "OK" : "нет";
                                        it.SubItems[3].Text = rSnap.YouTubeOk ? "OK" : "нет";
                                        it.SubItems[4].Text = rSnap.AvgMs >= 0 ? rSnap.AvgMs + " мс" : "—";
                                        it.SubItems[5].Text = rSnap.StabilityText;
                                        it.SubItems[6].Text = rSnap.State;
                                        it.ForeColor = rSnap.Ok ? Theme.Current.Success : (rSnap.OkCount > 0 ? Theme.Current.Warning : Theme.Current.Danger);
                                    }
                                });
                            }
                        }
                    }

                    // Фаза 2: проверка стабильности (3 раунда) для топ-3 рабочих стратегий
                    if (!token.IsCancellationRequested)
                    {
                        List<CompareRow> topCandidates = new List<CompareRow>();
                        foreach (CompareRow r in rows)
                        {
                            if (r.Ok) topCandidates.Add(r);
                        }
                        topCandidates.Sort(delegate(CompareRow a, CompareRow b)
                        {
                            int cnt = b.OkCount.CompareTo(a.OkCount);
                            if (cnt != 0) return cnt;
                            long pa = a.AvgMs < 0 ? long.MaxValue : a.AvgMs;
                            long pb = b.AvgMs < 0 ? long.MaxValue : b.AvgMs;
                            return pa.CompareTo(pb);
                        });
                        if (topCandidates.Count > 3)
                            topCandidates.RemoveRange(3, topCandidates.Count - 3);

                        const int TopStabilityRounds = 3;
                        for (int tIdx = 0; tIdx < topCandidates.Count; tIdx++)
                        {
                            if (token.IsCancellationRequested) break;
                            CompareRow cand = topCandidates[tIdx];
                            int candNo = tIdx + 1;
                            int candTotal = topCandidates.Count;
                            int listIdx = all.IndexOf(cand.Name);

                            try
                            {
                                StabilityCheckResult stab = await RunStabilityCheckAsync(
                                    cand.Name,
                                    keyTargets,
                                    portSlot,
                                    TopStabilityRounds,
                                    700,
                                    delegate(int cur, int tot)
                                    {
                                        BeginUi(delegate
                                        {
                                            SetStatusText(string.Format("Проверка стабильности ({0}/{1}): {2} — раунд {3}/{4}",
                                                candNo, candTotal, cand.Name, cur, tot));
                                            if (listIdx >= 0 && listIdx < lvStrategies.Items.Count)
                                                lvStrategies.Items[listIdx].SubItems[5].Text = string.Format("раунд {0}/{1}…", cur, tot);
                                        });
                                    },
                                    token).ConfigureAwait(false);

                                if (string.IsNullOrEmpty(stab.FailedState))
                                {
                                    cand.StabilityPct = stab.StabilityPct;
                                    cand.JitterMs = stab.JitterMs;
                                    if (stab.AvgMs >= 0) cand.AvgMs = stab.AvgMs;
                                    if (stab.LastResults != null)
                                    {
                                        lock (compareRowDetails) compareRowDetails[cand.Name] = stab.LastResults;
                                    }
                                    if (stab.StabilityPct < 50) cand.Ok = false;

                                    BeginUi(delegate
                                    {
                                        if (listIdx >= 0 && listIdx < lvStrategies.Items.Count)
                                        {
                                            ListViewItem it = lvStrategies.Items[listIdx];
                                            it.SubItems[4].Text = cand.AvgMs >= 0 ? cand.AvgMs + " мс" : "—";
                                            it.SubItems[5].Text = cand.StabilityText;
                                            it.ForeColor = cand.Ok ? Theme.Current.Success : Theme.Current.Warning;
                                        }
                                    });
                                }
                            }
                            catch (OperationCanceledException) { break; }
                            catch { }
                        }
                    }

                    rows.Sort(delegate(CompareRow a, CompareRow b)
                    {
                        int both = b.Ok.CompareTo(a.Ok);
                        if (both != 0) return both;
                        int stabCmp = b.StabilityPct.CompareTo(a.StabilityPct);
                        if (stabCmp != 0) return stabCmp;
                        int cnt = b.OkCount.CompareTo(a.OkCount);
                        if (cnt != 0) return cnt;
                        long pa = a.AvgMs < 0 ? long.MaxValue : a.AvgMs;
                        long pb = b.AvgMs < 0 ? long.MaxValue : b.AvgMs;
                        int pingCmp = pa.CompareTo(pb);
                        if (pingCmp != 0) return pingCmp;
                        long ja = a.JitterMs < 0 ? long.MaxValue : a.JitterMs;
                        long jb = b.JitterMs < 0 ? long.MaxValue : b.JitterMs;
                        return ja.CompareTo(jb);
                    });
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (compareCts != null) { compareCts.Dispose(); compareCts = null; }
                        busy = false;
                        btnCompareRun.Enabled = true;
                        btnSmartSelect.Enabled = Zapret.HasActiveVersion;
                        btnCompareCancel.Enabled = false;
                        if (cmbCompareVersion != null) cmbCompareVersion.Enabled = compareVersionItems.Count > 0;

                        HashSet<string> tested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        lvStrategies.BeginUpdate();
                        lvStrategies.Items.Clear();
                        int rank = 1;
                        foreach (CompareRow r in rows)
                        {
                            tested.Add(r.Name);
                            ListViewItem it = new ListViewItem(new string[]
                            {
                                rank++ + ".",
                                r.Name,
                                r.DiscordOk ? "OK" : "нет",
                                r.YouTubeOk ? "OK" : "нет",
                                r.AvgMs >= 0 ? r.AvgMs + " мс" : "—",
                                r.StabilityText,
                                r.State
                            });
                            it.Tag = r.Name;
                            it.ForeColor = r.Ok ? Theme.Current.Success : (r.OkCount > 0 ? Theme.Current.Warning : Theme.Current.Danger);
                            lvStrategies.Items.Add(it);
                        }
                        foreach (string rem in all)
                        {
                            if (tested.Contains(rem)) continue;
                            ListViewItem it = new ListViewItem(new string[]
                            {
                                rank++ + ".",
                                rem,
                                "—",
                                "—",
                                "—",
                                "—",
                                string.Format("0/{0} серверов", keyTargets.Count)
                            });
                            it.Tag = rem;
                            it.ForeColor = Theme.Current.TextSecondary;
                            lvStrategies.Items.Add(it);
                        }
                        lvStrategies.EndUpdate();

                        if (rows.Count > 0)
                        {
                            lvStrategies.Items[0].Selected = true;
                            btnCompareApply.Enabled = true;
                            if (btnCompareStability != null) btnCompareStability.Enabled = true;
                        }

                        RefreshStrategies();
                        RefreshStatus();
                        CompareRow best = rows.Count > 0 ? rows[0] : null;
                        if (best != null && (best.Ok || best.OkCount > 0) && !token.IsCancellationRequested)
                        {
                            string bestInfo = best.AvgMs >= 0 ? best.AvgMs + " мс" : "";
                            if (best.StabilityPct >= 0)
                                bestInfo += (bestInfo.Length > 0 ? " • " : "") + "стабильность " + best.StabilityText;
                            SetStatusText("Лучшая стратегия: " + best.Name + (bestInfo.Length > 0 ? " (" + bestInfo + ")" : ""));
                            if (Confirm("Лучшая стратегия: " + best.Name +
                                "\nDiscord: " + (best.DiscordOk ? "доступен" : "нет") +
                                "   •   YouTube: " + (best.YouTubeOk ? "доступен" : "нет") +
                                (best.AvgMs >= 0 ? "\nСредний отклик: " + best.AvgMs + " мс" : "") +
                                "\n\nПрименить и запустить эту стратегию сейчас?"))
                            {
                                ApplyStrategyByName(best.Name);
                            }
                        }
                        else if (token.IsCancellationRequested)
                        {
                            SetStatusText("Автоподбор остановлен пользователем.");
                        }
                        else
                        {
                            SetStatusText("Автоподбор завершён — рабочая стратегия не найдена.");
                        }
                    });
                }
            });
        }

        void ApplySelectedBenchmarkedStrategy()
        {
            if (lvStrategies.SelectedItems.Count == 0) return;
            string name = lvStrategies.SelectedItems[0].Tag as string;
            if (!string.IsNullOrEmpty(name)) ApplyStrategyByName(name);
        }

        void ApplyStrategyByName(string name)
        {
            int idx = listStrategies.Items.IndexOf(name);
            if (idx >= 0) listStrategies.SelectedIndex = idx;
            Settings.Set("LastStrategy", name);
            Settings.SetBool("BypassDesired", true);
            RunTask(() => Zapret.StartBypass(name), "Запуск " + name);
        }

        List<ProbeTarget> KeyTargets()
        {
            List<ProbeTarget> l = new List<ProbeTarget>();
            foreach (ProbeTarget t in NetworkProbe.AllTargets())
            {
                string g = t.Group ?? "";
                if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)
                    || g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                    l.Add(t);
            }
            return l;
        }

        // =================================================================
        // Менеджер версий и Автообновление с GitHub
        // =================================================================
        void RefreshVersionsList()
        {
            if (lvVersions == null) return;
            List<ZapretVersionInfo> list = VersionManager.ListVersions();
            lvVersions.BeginUpdate();
            lvVersions.Items.Clear();
            foreach (ZapretVersionInfo v in list)
            {
                ListViewItem it = new ListViewItem(new string[]
                {
                    v.DisplayName,
                    v.StrategyCount.ToString(),
                    v.IsActive ? "Активна" : "—",
                    v.Path
                });
                it.Tag = v;
                it.ForeColor = v.IsActive ? Theme.Current.Success : Theme.Current.TextPrimary;
                lvVersions.Items.Add(it);
            }
            lvVersions.EndUpdate();
            RefreshCompareVersionCombo(list);
        }

        void RefreshCompareVersionCombo(List<ZapretVersionInfo> list = null)
        {
            if (cmbCompareVersion == null || cmbCompareVersion.IsDisposed) return;
            if (list == null) list = VersionManager.ListVersions();
            suppressCompareVersionEvent = true;
            try
            {
                compareVersionItems = list;
                cmbCompareVersion.Items.Clear();
                int activeIdx = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    ZapretVersionInfo v = list[i];
                    cmbCompareVersion.Items.Add("Zapret: " + v.DisplayName);
                    if (v.IsActive) activeIdx = i;
                }
                if (cmbCompareVersion.Items.Count == 0)
                {
                    cmbCompareVersion.Items.Add("Версия не выбрана");
                    cmbCompareVersion.SelectedIndex = 0;
                    cmbCompareVersion.Enabled = false;
                }
                else
                {
                    cmbCompareVersion.Enabled = !busy && compareCts == null;
                    cmbCompareVersion.SelectedIndex = activeIdx >= 0 ? activeIdx : 0;
                }
            }
            finally
            {
                suppressCompareVersionEvent = false;
            }
        }

        void OnCompareVersionChanged(object sender, EventArgs e)
        {
            if (suppressCompareVersionEvent || busy || compareCts != null) return;
            int idx = cmbCompareVersion.SelectedIndex;
            if (idx < 0 || idx >= compareVersionItems.Count) return;
            ZapretVersionInfo v = compareVersionItems[idx];
            if (v == null || v.IsActive) return;
            try
            {
                VersionManager.SelectVersion(v);
                lock (compareRowDetails) compareRowDetails.Clear();
                CloseCompareDetailPopup();
                LoadAllUiState();
                RefreshStatus();
                SetStatusText("Активная версия: " + v.DisplayName);
                Notify("Активная версия переключена на " + v.DisplayName, ToastKind.Success);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                RefreshCompareVersionCombo();
            }
        }

        void PopulateCompareStrategiesList()
        {
            if (lvStrategies == null || lvStrategies.IsDisposed || compareCts != null) return;
            List<string> strats = Zapret.HasActiveVersion
                ? StrategyStats.SortStrategies(Zapret.Strategies())
                : new List<string>();
            int totalServers = KeyTargets().Count;
            string currentSelected = lvStrategies.SelectedItems.Count > 0 ? lvStrategies.SelectedItems[0].Tag as string : null;

            lvStrategies.BeginUpdate();
            lvStrategies.Items.Clear();
            ThemePalette p = Theme.Current;
            for (int i = 0; i < strats.Count; i++)
            {
                string name = strats[i];
                StrategyStatEntry st = StrategyStats.Get(name);
                ListViewItem it;
                if (st != null && st.HasData)
                {
                    int tot = st.YouTubeTotal + st.DiscordTotal;
                    if (tot <= 0) tot = totalServers;
                    it = new ListViewItem(new string[]
                    {
                        (i + 1) + ".",
                        name,
                        st.DiscordOk > 0 ? "OK" : "нет",
                        st.YouTubeOk > 0 ? "OK" : "нет",
                        st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—",
                        "—",
                        string.Format("{0}/{1} серверов", st.TotalOk, tot)
                    });
                    it.ForeColor = st.BothWorking ? p.Success : (st.TotalOk > 0 ? p.Warning : p.Danger);
                }
                else
                {
                    it = new ListViewItem(new string[]
                    {
                        (i + 1) + ".",
                        name,
                        "—",
                        "—",
                        "—",
                        "—",
                        string.Format("0/{0} серверов", totalServers)
                    });
                    it.ForeColor = p.TextSecondary;
                }
                it.Tag = name;
                if (!string.IsNullOrEmpty(currentSelected) && string.Equals(name, currentSelected, StringComparison.OrdinalIgnoreCase))
                    it.Selected = true;
                lvStrategies.Items.Add(it);
            }
            lvStrategies.EndUpdate();
            bool hasSelected = lvStrategies.SelectedItems.Count > 0 && !busy;
            btnCompareApply.Enabled = hasSelected;
            if (btnCompareStability != null) btnCompareStability.Enabled = hasSelected;
        }

        void CloseCompareDetailPopup()
        {
            if (compareDetailPopup != null)
            {
                try { compareDetailPopup.Close(); compareDetailPopup.Dispose(); } catch { }
                compareDetailPopup = null;
            }
            compareDetailLastKey = null;
        }

        void OnCompareListMouseMove(object sender, MouseEventArgs e)
        {
            if (lvStrategies == null || lvStrategies.IsDisposed) return;
            ListViewHitTestInfo hit = lvStrategies.HitTest(e.Location);
            if (hit.Item == null || hit.SubItem == null || hit.Item.SubItems.Count < 6)
            {
                CloseCompareDetailPopup();
                return;
            }

            // Подсказка появляется при наведении на столбец «Состояние» (индекс 5)
            if (hit.SubItem != hit.Item.SubItems[5])
            {
                CloseCompareDetailPopup();
                return;
            }

            string stratName = hit.Item.Tag as string;
            string cellText = (hit.SubItem.Text ?? "").Trim();
            if (string.IsNullOrEmpty(stratName) || cellText.Length == 0)
            {
                CloseCompareDetailPopup();
                return;
            }

            string key = stratName + "|" + cellText;
            if (compareDetailLastKey == key && compareDetailPopup != null && !compareDetailPopup.IsDisposed)
                return;

            CloseCompareDetailPopup();
            compareDetailLastKey = key;

            List<ProbeResult> details = null;
            lock (compareRowDetails)
            {
                compareRowDetails.TryGetValue(stratName, out details);
            }

            string title = stratName + " — " + cellText;
            StringBuilder sb = new StringBuilder();
            if (details != null && details.Count > 0)
            {
                foreach (ProbeResult r in details)
                {
                    if (r == null || r.Target == null) continue;
                    bool good = ProbeReachable(r);
                    long ms = EffectivePingMs(r);
                    sb.Append("• ").Append(r.Target.Name).Append(" — ");
                    if (good)
                        sb.Append(ms >= 0 ? (ms + " мс") : "OK");
                    else
                        sb.Append(string.IsNullOrWhiteSpace(r.Detail) ? "нет ответа" : r.Detail);
                    sb.Append('\n');
                }
            }
            else
            {
                StrategyStatEntry st = StrategyStats.Get(stratName);
                if (st != null && st.HasData)
                {
                    sb.Append("Сохранённый результат (").Append(st.TestedAt.ToString("dd.MM HH:mm")).Append("):\n");
                    sb.Append("• Discord: ").Append(st.DiscordOk).Append('/').Append(st.DiscordTotal).Append('\n');
                    sb.Append("• YouTube: ").Append(st.YouTubeOk).Append('/').Append(st.YouTubeTotal).Append('\n');
                    sb.Append("• Средний пинг: ").Append(st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—").Append("\n\n");
                    sb.Append("Нажмите «Протестировать стратегии», чтобы увидеть пинг по каждому серверу.");
                }
                else
                {
                    sb.Append("Стратегия ещё не проверялась.\nПроверяемые серверы:\n");
                    foreach (ProbeTarget t in KeyTargets())
                        sb.Append("• ").Append(t.Name).Append(" — не проверен\n");
                }
            }

            string body = sb.ToString().TrimEnd('\r', '\n');
            compareDetailPopup = new HelpTooltipPopup(title, body);

            Rectangle cell = hit.SubItem.Bounds;
            Point pt = lvStrategies.PointToScreen(new Point(cell.Left, cell.Bottom + 4));
            Rectangle wa = Screen.FromControl(lvStrategies).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(pt.X, wa.Right - compareDetailPopup.Width - 8));
            int y = pt.Y;
            if (y + compareDetailPopup.Height > wa.Bottom - 8)
                y = lvStrategies.PointToScreen(new Point(cell.Left, cell.Top)).Y - compareDetailPopup.Height - 4;
            if (y < wa.Top + 8) y = wa.Top + 8;

            compareDetailPopup.ShowNoActivateAt(new Point(x, y));
        }

        ZapretVersionInfo SelectedVersionInfo()
        {
            if (lvVersions.SelectedItems.Count == 0) return null;
            return lvVersions.SelectedItems[0].Tag as ZapretVersionInfo;
        }

        void ActivateSelectedVersion()
        {
            ZapretVersionInfo v = SelectedVersionInfo();
            if (v == null) { Warn("Выберите версию в списке."); return; }
            try
            {
                VersionManager.SelectVersion(v);
                LoadAllUiState();
                RefreshStatus();
                SetStatusText("Активная версия: " + v.DisplayName);
                Notify("Активная версия переключена на " + v.DisplayName, ToastKind.Success);
            }
            catch (Exception ex) { Warn(ex.Message); }
        }

        void DeleteSelectedVersion()
        {
            ZapretVersionInfo v = SelectedVersionInfo();
            if (v == null) { Warn("Выберите версию для удаления."); return; }
            if (v.IsLocalAdjacent)
            {
                Warn("Локальную папку рядом с ZapretManager.exe нельзя удалить из программы.");
                return;
            }
            if (!Confirm("Удалить версию «" + v.DisplayName + "»?\n" + v.Path)) return;
            if (VersionManager.DeleteVersion(v))
            {
                LoadAllUiState();
                RefreshStatus();
            }
        }

        void AddVersionFromArchive()
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Title = "Выберите скачанный архив zapret-discord-youtube",
                Filter = "Архивы (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|Все файлы (*.*)|*.*"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string file = d.FileName;
                lblUpdateStatus.Text = "Импорт архива…";
                Task.Run(delegate
                {
                    try
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromArchive(file, s => BeginUi(() => lblUpdateStatus.Text = s));
                        VersionManager.SelectVersion(v);
                        BeginUi(delegate
                        {
                            lblUpdateStatus.Text = "Добавлена и активирована версия: " + v.DisplayName;
                            LoadAllUiState();
                            RefreshStrategies();
                        RefreshStatus();
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginUi(delegate
                        {
                            lblUpdateStatus.Text = "Ошибка импорта: " + ex.Message;
                            Warn("Не удалось добавить версию:\n\n" + ex.Message);
                        });
                    }
                });
            }
        }

        void AddVersionFromFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog
            {
                Description = "Выберите распакованную папку zapret-discord-youtube"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string dir = d.SelectedPath;
                Task.Run(delegate
                {
                    try
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromFolder(dir, copyToManaged: true);
                        VersionManager.SelectVersion(v);
                        BeginUi(delegate
                        {
                            lblUpdateStatus.Text = "Добавлена и активирована версия: " + v.DisplayName;
                            LoadAllUiState();
                            RefreshStrategies();
                        RefreshStatus();
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginUi(delegate { Warn("Не удалось добавить папку:\n\n" + ex.Message); });
                    }
                });
            }
        }

        void RunGitHubAutoUpdate()
        {
            if (updateCts != null) return;
            updateCts = new CancellationTokenSource();
            CancellationToken token = updateCts.Token;

            btnVerAutoUpdate.Enabled = false;
            pbUpdate.Value = 0;
            pbUpdate.Visible = true;
            lblUpdateStatus.Location = new Point(264, 112);
            lblUpdateStatus.Text = "Проверка последнего релиза Flowseal на GitHub…";

            Progress<int> prog = new Progress<int>(pct =>
            {
                if (!IsDisposed) pbUpdate.Value = Math.Max(0, Math.Min(100, pct));
            });

            Task.Run(async delegate
            {
                try
                {
                    GitHubReleaseInfo rel = await VersionManager.GetLatestReleaseAsync(token).ConfigureAwait(false);
                    bool newer = VersionManager.IsNewerVersion(rel.CleanVersion, Zapret.LocalVersion);
                    if (!newer && Zapret.HasActiveVersion)
                    {
                        bool reinstall = false;
                        Invoke((Action)delegate
                        {
                            reinstall = Confirm("У вас уже установлена актуальная версия (" + Zapret.LocalVersion + ").\nВсё равно скачать и переустановить " + rel.TagName + "?");
                        });
                        if (!reinstall)
                        {
                            BeginUi(() => lblUpdateStatus.Text = "Установлена актуальная версия: " + Zapret.LocalVersion);
                            return;
                        }
                    }

                    ZapretVersionInfo installed = await VersionManager.DownloadAndInstallLatestAsync(
                        prog,
                        msg => BeginUi(() => lblUpdateStatus.Text = msg),
                        token).ConfigureAwait(false);

                    BeginUi(delegate
                    {
                        lblUpdateStatus.Text = "Установлена и активирована версия " + installed.Version + " (списки доменов перенесены).";
                        LoadAllUiState();
                        RefreshStrategies();
                        RefreshStatus();
                    });
                }
                catch (Exception ex)
                {
                    Log.Write("Ошибка автообновления: " + ex.Message, LogKind.Err);
                    BeginUi(delegate
                    {
                        lblUpdateStatus.Text = "Ошибка автообновления: " + ex.Message;
                        Warn("Не удалось выполнить автообновление:\n\n" + ex.Message + "\n\nВы можете скачать .zip вручную по ссылке Flowseal выше и нажать «Добавить версию».");
                    });
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (updateCts != null) { updateCts.Dispose(); updateCts = null; }
                        btnVerAutoUpdate.Enabled = true;
                        pbUpdate.Visible = false;
                        lblUpdateStatus.Location = new Point(14, 112);
                    });
                }
            });
        }

        // =================================================================
        // Служба, профиль, диагностика, лог
        // =================================================================
        static Bitmap ExtractConflictIcon(ConflictItem item)
        {
            if (item != null && !string.IsNullOrWhiteSpace(item.ExecutablePath) && File.Exists(item.ExecutablePath))
            {
                try
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(item.ExecutablePath))
                    {
                        if (ico != null)
                        {
                            Bitmap bmp = new Bitmap(16, 16);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                g.DrawIcon(ico, new Rectangle(0, 0, 16, 16));
                            }
                            return bmp;
                        }
                    }
                }
                catch { }
            }
            GlyphKind kind = (item != null && item.Type == ConflictType.Service) ? GlyphKind.Service : GlyphKind.Warning;
            return AppIcons.RenderGlyph(kind, 16, Theme.Current.Warning);
        }

        void UpdateConflictActionButtons()
        {
            int total = lastConflicts.Count;
            int selected = 0;
            foreach (ConflictItem it in lastConflicts)
            {
                if (selectedConflictKeys.Contains(it.Key)) selected++;
            }

            if (btnConflictsUnloadSelected != null)
            {
                btnConflictsUnloadSelected.Enabled = selected > 0;
                btnConflictsUnloadSelected.Text = selected > 0
                    ? "Выгрузить выбранные (" + selected + ")"
                    : "Выгрузить выбранные";
            }
            if (btnConflictsUnload != null) btnConflictsUnload.Enabled = total > 0;
            if (btnConflictsIgnore != null) btnConflictsIgnore.Enabled = total > 0 && !conflictsIgnoredThisSession;
        }

        void UpdateConflictsUi()
        {
            int count = lastConflicts.Count;

            // Синхронизируем набор выбранных ключей: новые конфликты отмечаются по умолчанию,
            // снятые пользователем галочки сохраняются между обновлениями, исчезнувшие — удаляются.
            HashSet<string> currentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ConflictItem it in lastConflicts)
            {
                string key = it.Key;
                currentKeys.Add(key);
                if (knownConflictKeys.Add(key))
                    selectedConflictKeys.Add(key);
            }
            knownConflictKeys.IntersectWith(currentKeys);
            selectedConflictKeys.IntersectWith(currentKeys);

            UpdateConflictActionButtons();

            ThemePalette p = Theme.Current;
            if (lblConflictsStatus != null)
            {
                if (count == 0)
                {
                    lblConflictsStatus.Text = "Сторонних конфликтующих сервисов (GoodbyeDPI, VPN, системный прокси) не обнаружено.";
                    lblConflictsStatus.ForeColor = p.Success;
                }
                else
                {
                    lblConflictsStatus.Text = conflictsIgnoredThisSession
                        ? "Обнаружены конфликты (" + count + ")  •  проигнорировано до перезапуска (отметьте нужные или нажмите ×):"
                        : "Обнаружены конфликты (" + count + ")  •  отметьте нужные для выгрузки или нажмите × на чипе:";
                    lblConflictsStatus.ForeColor = conflictsIgnoredThisSession ? p.TextSecondary : p.Warning;
                }
            }

            if (conflictsChipsPanel != null && !conflictsChipsPanel.IsDisposed)
            {
                conflictsChipsPanel.SuspendLayout();
                try
                {
                    foreach (Control old in conflictsChipsPanel.Controls)
                    {
                        foreach (Control ch in old.Controls)
                        {
                            if (ch is PictureBox pb && pb.Image != null) { pb.Image.Dispose(); pb.Image = null; }
                        }
                        old.Dispose();
                    }
                    conflictsChipsPanel.Controls.Clear();

                    if (count > 0)
                    {
                        foreach (ConflictItem item in lastConflicts)
                        {
                            ConflictItem capturedItem = item;
                            string itemKey = item.Key;
                            bool isSelected = selectedConflictKeys.Contains(itemKey);
                            string text = item.DisplayLabel();
                            Font fChip = new Font("Segoe UI Semibold", 8.6f);
                            Size tSz = TextRenderer.MeasureText(text, fChip);
                            int chipW = Math.Min(390, 8 + 16 + 5 + 16 + 6 + tSz.Width + 6 + 20 + 6);

                            Panel chip = new Panel
                            {
                                Size = new Size(chipW, 30),
                                Margin = new Padding(0, 2, 8, 2),
                                BackColor = p.BgInput
                            };
                            chip.Paint += delegate(object s, PaintEventArgs e)
                            {
                                bool sel = selectedConflictKeys.Contains(itemKey);
                                Color borderCol = conflictsIgnoredThisSession
                                    ? p.Border
                                    : (sel ? p.Warning : p.Border);
                                using (Pen pen = new Pen(borderCol, 1f))
                                    e.Graphics.DrawRectangle(pen, 0, 0, chip.Width - 1, chip.Height - 1);
                            };

                            CheckBox chk = new CheckBox
                            {
                                Location = new Point(8, 7),
                                Size = new Size(16, 16),
                                Checked = isSelected,
                                BackColor = Color.Transparent,
                                Cursor = Cursors.Hand
                            };

                            PictureBox pic = new PictureBox
                            {
                                Location = new Point(28, 7),
                                Size = new Size(16, 16),
                                SizeMode = PictureBoxSizeMode.Zoom,
                                BackColor = Color.Transparent,
                                Image = ExtractConflictIcon(item),
                                Cursor = Cursors.Hand
                            };
                            Label lbl = new Label
                            {
                                Text = text,
                                Font = fChip,
                                ForeColor = (conflictsIgnoredThisSession || !isSelected) ? p.TextSecondary : p.TextPrimary,
                                BackColor = Color.Transparent,
                                Location = new Point(49, 6),
                                Size = new Size(Math.Max(40, chipW - 77), 18),
                                AutoEllipsis = true,
                                Cursor = Cursors.Hand
                            };

                            Label btnClose = new Label
                            {
                                Text = "×",
                                Font = new Font("Segoe UI Semibold", 10.2f),
                                ForeColor = p.TextSecondary,
                                BackColor = Color.Transparent,
                                TextAlign = ContentAlignment.MiddleCenter,
                                Location = new Point(chipW - 24, 3),
                                Size = new Size(20, 22),
                                Cursor = Cursors.Hand
                            };
                            btnClose.MouseEnter += delegate { btnClose.ForeColor = Theme.Current.Danger; };
                            btnClose.MouseLeave += delegate { btnClose.ForeColor = Theme.Current.TextSecondary; };
                            btnClose.Click += delegate
                            {
                                UnloadConflictItemsAsync(new List<ConflictItem> { capturedItem });
                            };

                            chk.CheckedChanged += delegate
                            {
                                if (chk.Checked) selectedConflictKeys.Add(itemKey);
                                else selectedConflictKeys.Remove(itemKey);
                                lbl.ForeColor = (conflictsIgnoredThisSession || !chk.Checked)
                                    ? Theme.Current.TextSecondary
                                    : Theme.Current.TextPrimary;
                                chip.Invalidate();
                                UpdateConflictActionButtons();
                            };
                            lbl.Click += delegate { chk.Checked = !chk.Checked; };
                            pic.Click += delegate { chk.Checked = !chk.Checked; };

                            chip.Controls.Add(chk);
                            chip.Controls.Add(pic);
                            chip.Controls.Add(lbl);
                            chip.Controls.Add(btnClose);

                            if (sidebarTip != null)
                            {
                                if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
                                {
                                    sidebarTip.SetToolTip(chip, item.ExecutablePath);
                                    sidebarTip.SetToolTip(lbl, item.ExecutablePath);
                                    sidebarTip.SetToolTip(pic, item.ExecutablePath);
                                }
                                sidebarTip.SetToolTip(btnClose, "Выгрузить только: " + text);
                            }

                            conflictsChipsPanel.Controls.Add(chip);
                        }
                        conflictsChipsPanel.Visible = true;
                    }
                    else
                    {
                        conflictsChipsPanel.Visible = false;
                    }
                }
                finally
                {
                    conflictsChipsPanel.ResumeLayout(true);
                }
            }

            if (navEntries.Count > 4) navEntries[4].Button.Invalidate();
        }

        void ScanConflictsAsync(bool showToast)
        {
            if (btnConflictsScan != null) btnConflictsScan.Enabled = false;
            Task.Run(delegate
            {
                List<ConflictItem> found = ConflictDetector.Scan();
                BeginUi(delegate
                {
                    lastConflicts = found;
                    if (btnConflictsScan != null) btnConflictsScan.Enabled = true;
                    UpdateConflictsUi();

                    if (found.Count == 0)
                    {
                        if (showToast && currentPageIndex == 4)
                            Notify("Конфликтующих сторонних сервисов не обнаружено.", ToastKind.Success);
                    }
                    else if (showToast && !conflictsIgnoredThisSession && toasts != null)
                    {
                        List<string> names = new List<string>(found.Count);
                        foreach (ConflictItem it in found) names.Add(it.ToString());
                        toasts.Show(
                            "Обнаружены сторонние сервисы (" + found.Count + "): " + string.Join(", ", names),
                            ToastKind.Warning,
                            10000,
                            "Выгрузить все",
                            delegate { UnloadConflictsAsync(); });
                    }
                });
            });
        }

        void UnloadSelectedConflictsAsync()
        {
            List<ConflictItem> selected = new List<ConflictItem>();
            foreach (ConflictItem it in lastConflicts)
            {
                if (selectedConflictKeys.Contains(it.Key))
                    selected.Add(it);
            }
            if (selected.Count == 0)
            {
                Notify("Не выбрано ни одного конфликтующего сервиса.", ToastKind.Info);
                return;
            }
            UnloadConflictItemsAsync(selected);
        }

        void UnloadConflictsAsync()
        {
            List<ConflictItem> snapshot = new List<ConflictItem>(lastConflicts);
            if (snapshot.Count == 0)
            {
                Notify("Конфликтующих сервисов для выгрузки нет.", ToastKind.Info);
                return;
            }
            UnloadConflictItemsAsync(snapshot);
        }

        void UnloadConflictItemsAsync(IList<ConflictItem> items)
        {
            if (items == null || items.Count == 0) return;
            List<ConflictItem> snapshot = new List<ConflictItem>(items);
            if (btnConflictsUnload != null) btnConflictsUnload.Enabled = false;
            if (btnConflictsUnloadSelected != null) btnConflictsUnloadSelected.Enabled = false;
            SetStatusText(snapshot.Count == 1
                ? "Выгрузка: " + snapshot[0].DisplayLabel() + "…"
                : "Выгрузка сторонних сервисов (" + snapshot.Count + ")…");
            Task.Run(delegate
            {
                int done = ConflictDetector.UnloadSelected(snapshot);
                BeginUi(delegate
                {
                    string msg = snapshot.Count == 1
                        ? (done > 0 ? "Выгружен: " + snapshot[0].DisplayLabel() : "Не удалось выгрузить: " + snapshot[0].DisplayLabel())
                        : "Выгружено сторонних сервисов: " + done + " из " + snapshot.Count;
                    SetStatusText(msg);
                    Notify(msg, done > 0 ? ToastKind.Success : ToastKind.Warning);
                    ScanConflictsAsync(showToast: false);
                    RefreshStatus();
                });
            });
        }

        void RefreshServiceDetails()
        {
            Task.Run(delegate
            {
                StatusInfo st;
                try { st = Zapret.GetStatus(); }
                catch { return; }
                string d = "Установлена: " + (st.ServiceInstalled ? "да" : "нет") +
                           "   •   Состояние: " + (st.ServiceState ?? "—") + "\n" +
                           "Стратегия службы: " + (st.ServiceStrategy ?? "—") + "\n" +
                           "Драйвер WinDivert: " + (st.WinDivertState ?? "не загружен") +
                           "   •   Процесс " + Zapret.WinwsExeName + ": " + (st.WinwsRunning ? "запущен" : "не запущен");
                bool autoStart = Zapret.AutostartEnabled();
                bool autoUpd = Zapret.HasActiveVersion && Zapret.AutoUpdateEnabled();
                BeginUi(delegate
                {
                    if (lblServiceDetails != null) lblServiceDetails.Text = d;
                    suppressSettingEvents = true;
                    try
                    {
                        if (chkAutostart != null) chkAutostart.Checked = autoStart;
                        if (chkAutoUpdate != null) chkAutoUpdate.Checked = autoUpd;
                    }
                    finally { suppressSettingEvents = false; }
                });
            });
        }

        void ExportProfileUi()
        {
            using (SaveFileDialog d = new SaveFileDialog
            {
                Filter = "Профиль Zapret Manager (*.json)|*.json",
                FileName = "zapret-profile-" + DateTime.Now.ToString("yyyyMMdd") + ".json"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ProfileManager.ExportProfile(d.FileName);
                    SetStatusText("Профиль сохранён: " + Path.GetFileName(d.FileName));
                    Notify("Профиль успешно экспортирован.", ToastKind.Success);
                }
                catch (Exception ex) { Warn("Ошибка экспорта: " + ex.Message); }
            }
        }

        void ImportProfileUi()
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Filter = "Профиль Zapret Manager (*.json)|*.json"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ProfileManager.ImportProfile(d.FileName);
                    Theme.LoadSaved();
                    ApplyTheme();
                    LoadAllUiState();
                    SetStatusText("Профиль успешно импортирован.");
                    Notify("Профиль настроек успешно импортирован.", ToastKind.Success);
                }
                catch (Exception ex) { Warn("Ошибка импорта: " + ex.Message); }
            }
        }

        void ClearCache()
        {
            if (!Confirm("Очистить кэш Discord (Stable/PTB/Canary/Development)?\nDiscord будет закрыт, если запущен.")) return;
            RunTask(delegate { Zapret.ClearDiscordCaches(); return true; }, "Очистка кэша Discord");
        }

        void RunDiagnostics()
        {
            RunTask(delegate { Zapret.Diagnostics(AskOnUi); return true; }, "Диагностика");
        }

        void AppendLog(string text, LogKind kind)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss");
            string tag = kind == LogKind.Err ? "[ERR] " : kind == LogKind.Warn ? "[WARN] " : kind == LogKind.Ok ? "[OK] " : "";
            lock (logBuffer) logBuffer.WriteLine(stamp + "  " + tag + text);
        }

        void FlushLog()
        {
            string chunk;
            lock (logBuffer)
            {
                chunk = logBuffer.ToString();
                logBuffer.GetStringBuilder().Clear();
            }
            if (chunk.Length == 0 || txtLog == null) return;
            ThemePalette p = Theme.Current;
            string[] lines = chunk.Replace("\r", "").Split('\n');
            txtLog.SelectionStart = txtLog.TextLength;
            foreach (string line in lines)
            {
                if (line.Length == 0) continue;
                Color c = p.TextPrimary;
                if (line.Contains("[ERR]") || line.Contains("Ошибка") || line.Contains("[X]")) c = p.Danger;
                else if (line.Contains("[WARN]") || line.Contains("[?]")) c = p.Warning;
                else if (line.Contains("[OK]")) c = p.Success;
                txtLog.SelectionColor = c;
                txtLog.AppendText(line + "\n");
            }
            txtLog.SelectionColor = p.TextPrimary;
            txtLog.ScrollToCaret();
        }

        void SaveLog()
        {
            using (SaveFileDialog d = new SaveFileDialog { Filter = "Текст (*.txt)|*.txt", FileName = "zapret-manager-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, txtLog.Text, Encoding.UTF8); }
                catch (Exception ex) { Warn(ex.Message); }
            }
        }

        // =================================================================
        // Общие хелперы и трей
        // =================================================================
        void RunTask(Func<bool> work, string title)
        {
            if (busy) return;
            busy = true;
            SetStatusText(title + "…");
            RefreshStatus();
            Task.Run(delegate
            {
                bool ok;
                try { ok = work(); }
                catch (Exception ex) { Log.Write(title + ": " + ex.Message, LogKind.Err); ok = false; }
                BeginUi(delegate
                {
                    busy = false;
                    SetStatusText(title + (ok ? " — готово" : " — ошибка, см. лог"));
                    if (startedInTray || !Visible)
                        tray.ShowBalloonTip(4000, "Zapret Manager", title + (ok ? " — готово" : " — ошибка"), ok ? ToolTipIcon.Info : ToolTipIcon.Error);
                    RefreshStatus();
                    RefreshServiceDetails();
                });
            });
        }

        void ToggleBypassQuick()
        {
            if (busy) return;
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            if (btnSidePower != null) btnSidePower.SetState(TrayIconState.Busy);
            if (btnHeroPower != null) btnHeroPower.SetState(TrayIconState.Busy);
            sideStatusText = "Переключение…";
            UpdateSidebarPowerTooltip();

            RunTask(delegate
            {
                StatusInfo st = Zapret.GetStatus();
                if (st.WinwsRunning)
                {
                    Settings.SetBool("BypassDesired", false);
                    Zapret.StopBypass();
                    return true;
                }
                string strat = Settings.Get("LastStrategy", "");
                if (string.IsNullOrEmpty(strat))
                {
                    List<string> sorted = StrategyStats.SortStrategies(Zapret.Strategies());
                    if (sorted.Count > 0) strat = sorted[0];
                }
                if (string.IsNullOrEmpty(strat)) return false;
                Settings.Set("LastStrategy", strat);
                Settings.SetBool("BypassDesired", true);
                return Zapret.StartBypass(strat);
            }, "Переключение обхода");
        }

        void TrayToggle()
        {
            ToggleBypassQuick();
        }

        void TrayService()
        {
            Task.Run(delegate
            {
                StatusInfo st = Zapret.GetStatus();
                if (st.ServiceInstalled) Zapret.RemoveServices();
                else
                {
                    string s = Zapret.CurrentStrategy(st);
                    if (s.Length == 0) { List<string> all = Zapret.Strategies(); if (all.Count > 0) s = all[0]; }
                    if (s.Length > 0) Zapret.InstallService(s);
                }
                BeginUi(RefreshStatus);
            });
        }

        static string BuildTrayStatusText()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                StatusInfo st = Zapret.GetStatus();
                sb.AppendLine("Обход: " + (st.WinwsRunning ? "работает" : "выключен"));
                string s = Zapret.CurrentStrategy(st);
                if (s.Length > 0) sb.AppendLine("Стратегия: " + s);
                sb.AppendLine("Версия Zapret: " + Zapret.LocalVersion);
                sb.AppendLine(st.ServiceInstalled ? "Служба: " + st.ServiceState : "Служба: не установлена");
            }
            catch { }
            return sb.ToString();
        }

        static bool IsAdmin()
        {
            try
            {
                using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent())
                    return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public void HideToTray()
        {
            particles.Pause();
            if (particleOverlay != null) particleOverlay.Hide();
            Hide();
            ShowInTaskbar = false;
            if (!trayHintShown)
            {
                trayHintShown = true;
                tray.ShowBalloonTip(3000, "Zapret Manager", "Приложение свёрнуто в трей и продолжает работать.", ToolTipIcon.Info);
            }
        }

        void ShowFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
            if (Theme.Current.HasParticles)
            {
                particles.Start();
                if (particleOverlay != null) particleOverlay.SyncVisibility();
            }
            WhatsNewDialog.ShowIfNeeded(this);
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!forceClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (probeCts != null) probeCts.Cancel();
            if (compareCts != null) compareCts.Cancel();
            if (updateCts != null) updateCts.Cancel();
            if (particleOverlay != null) particleOverlay.Dispose();
            if (catOverlay != null) catOverlay.Dispose();
            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            if (sidebarTip != null) { sidebarTip.Dispose(); sidebarTip = null; }
            if (navAnimTimer != null) navAnimTimer.Dispose();
            if (updateBadgeTimer != null) { updateBadgeTimer.Stop(); updateBadgeTimer.Dispose(); }
            if (toasts != null) toasts.Dispose();
            particles.Dispose();
            statusTimer.Stop();
            logTimer.Stop();
            probeAutoTimer.Stop();
            livePingTimer.Stop();
            tray.Visible = false;
            tray.Dispose();
        }

        void BeginUi(Action action)
        {
            if (IsDisposed) return;
            try { BeginInvoke(action); } catch { }
        }

        void SetStatusText(string text)
        {
            if (InvokeRequired) { BeginUi(() => SetStatusText(text)); return; }
            if (statusLeft != null) statusLeft.Text = text;
        }

        bool AskOnUi(string text)
        {
            if (InvokeRequired) return (bool)Invoke(new Func<string, bool>(AskOnUi), text);
            return Confirm(text);
        }

        bool Confirm(string text) { return ModernConfirmDialog.Show(this, text); }
        void Warn(string text) { Notify(text, ToastKind.Warning); }
        void Notify(string text, ToastKind kind = ToastKind.Info)
        {
            if (toasts != null) toasts.Show(text, kind);
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
        }

        void OpenDir(string dir)
        {
            try { Process.Start("explorer.exe", "\"" + dir.TrimEnd('\\') + "\""); }
            catch (Exception ex) { Warn(ex.Message); }
        }

        void StartUpdateBadgeAnimation()
        {
            if (updateBadgeTimer == null)
            {
                updateBadgeTimer = new System.Windows.Forms.Timer { Interval = 25 };
                updateBadgeTimer.Tick += delegate
                {
                    if (pendingSelfUpdate == null || IsDisposed)
                    {
                        updateBadgeTimer.Stop();
                        return;
                    }
                    updateBadgePhase += 0.16;
                    if (updateBadgePhase > Math.PI * 200.0) updateBadgePhase = 0.0;
                    if (navEntries.Count > 5 && navEntries[5].Button != null && !navEntries[5].Button.IsDisposed)
                        navEntries[5].Button.Invalidate();
                };
            }
            if (!updateBadgeTimer.Enabled) updateBadgeTimer.Start();
            if (navEntries.Count > 5 && navEntries[5].Button != null)
                navEntries[5].Button.Invalidate();
        }

        void StopUpdateBadgeAnimation()
        {
            pendingSelfUpdate = null;
            if (updateBadgeTimer != null) updateBadgeTimer.Stop();
            if (navEntries.Count > 5 && navEntries[5].Button != null && !navEntries[5].Button.IsDisposed)
                navEntries[5].Button.Invalidate();
        }

        void CheckSelfUpdateOnStartupAsync()
        {
            if (selfUpdateRunning) return;
            Task.Run(async delegate
            {
                try
                {
                    GitHubReleaseInfo rel = await SelfUpdater.CheckLatestAsync().ConfigureAwait(false);
                    if (rel == null || string.IsNullOrEmpty(rel.CleanVersion)) return;
                    bool newer = VersionManager.IsNewerVersion(rel.CleanVersion, SelfUpdater.CurrentVersion);
                    if (!newer) return;

                    bool autoUpd = Settings.GetBool("SelfAutoUpdate", true);
                    if (autoUpd)
                    {
                        Log.Write("Автообновление Zapret Manager: найдена версия " + rel.TagName + " (текущая v" + SelfUpdater.CurrentVersion + ").", LogKind.Info);
                        BeginUi(delegate
                        {
                            string msg = "Найдено обновление Zapret Manager " + rel.TagName + " — программа сейчас обновится и перезапустится…";
                            SetStatusText("Автообновление до " + rel.TagName + "…");
                            if (Visible && WindowState != FormWindowState.Minimized && toasts != null)
                                toasts.Show(msg, ToastKind.Info, durationMs: 6500);
                            else if (tray != null)
                                tray.ShowBalloonTip(4000, "Zapret Manager", msg, ToolTipIcon.Info);
                        });

                        await Task.Delay(1200).ConfigureAwait(false);
                        BeginUi(() => RunSelfUpdate(btnSelfUpdate, skipConfirm: true, preloadedRelease: rel, silentErrors: true));
                    }
                    else
                    {
                        Log.Write("Доступна новая версия Zapret Manager: " + rel.TagName + " (автообновление отключено).", LogKind.Info);
                        BeginUi(delegate
                        {
                            pendingSelfUpdate = rel;
                            if (btnSelfUpdate != null && !btnSelfUpdate.IsDisposed)
                                btnSelfUpdate.Text = "Обновить до " + rel.TagName;
                            StartUpdateBadgeAnimation();

                            string msg = "Доступна новая версия Zapret Manager: " + rel.TagName + " (текущая v" + SelfUpdater.CurrentVersion + ").";
                            if (Visible && WindowState != FormWindowState.Minimized && toasts != null)
                            {
                                toasts.Show(msg, ToastKind.Info, durationMs: 9000, actionText: "Обновить сейчас",
                                    onAction: delegate { RunSelfUpdate(btnSelfUpdate, skipConfirm: true, preloadedRelease: rel); });
                            }
                            else if (tray != null)
                            {
                                tray.ShowBalloonTip(4500, "Zapret Manager", msg, ToolTipIcon.Info);
                            }
                        });
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("Фоновая проверка обновлений Zapret Manager пропущена: " + ex.Message, LogKind.Warn);
                }
            });
        }

        void RunSelfUpdate(Button btn, bool skipConfirm = false, GitHubReleaseInfo preloadedRelease = null, bool silentErrors = false)
        {
            if (selfUpdateRunning) return;
            selfUpdateRunning = true;
            if (btn != null && !btn.IsDisposed) btn.Enabled = false;
            SetStatusText("Проверка обновлений Zapret Manager…");
            Task.Run(async delegate
            {
                try
                {
                    GitHubReleaseInfo rel = preloadedRelease ?? await SelfUpdater.CheckLatestAsync().ConfigureAwait(false);
                    bool newer = VersionManager.IsNewerVersion(rel.CleanVersion, SelfUpdater.CurrentVersion);
                    if (!newer)
                    {
                        BeginUi(delegate
                        {
                            StopUpdateBadgeAnimation();
                            if (btnSelfUpdate != null && !btnSelfUpdate.IsDisposed)
                                btnSelfUpdate.Text = "Обновить Zapret Manager";
                            SetStatusText("Zapret Manager актуален (v" + SelfUpdater.CurrentVersion + ")");
                            Notify("Установлена актуальная версия Zapret Manager (v" + SelfUpdater.CurrentVersion + ").", ToastKind.Info);
                        });
                        return;
                    }

                    if (!skipConfirm)
                    {
                        bool proceed = false;
                        Invoke((Action)delegate
                        {
                            proceed = Confirm("Доступна новая версия Zapret Manager: " + rel.TagName +
                                " (текущая v" + SelfUpdater.CurrentVersion + ").\n\nСкачать и установить обновление автоматически?\nПриложение перезапустится.");
                        });
                        if (!proceed)
                        {
                            BeginUi(() => SetStatusText("Обновление отменено"));
                            return;
                        }
                    }

                    await SelfUpdater.DownloadAndStageUpdateAsync(
                        rel,
                        new Progress<int>(pct => BeginUi(() => SetStatusText("Скачивание Zapret Manager " + rel.TagName + ": " + pct + "%"))),
                        msg => BeginUi(() => SetStatusText(msg))).ConfigureAwait(false);

                    BeginUi(delegate
                    {
                        StopUpdateBadgeAnimation();
                        forceClose = true;
                        Close();
                    });
                }
                catch (Exception ex)
                {
                    Log.Write("Ошибка обновления Zapret Manager: " + ex.Message, LogKind.Err);
                    BeginUi(delegate
                    {
                        SetStatusText("Ошибка проверки обновлений Zapret Manager");
                        if (!silentErrors)
                        {
                            Warn("Не удалось обновить Zapret Manager:\n\n" + ex.Message +
                                 "\n\nСтраница релизов: " + SelfUpdater.ReleasesUrl);
                        }
                    });
                }
                finally
                {
                    selfUpdateRunning = false;
                    BeginUi(delegate { if (btn != null && !btn.IsDisposed) btn.Enabled = true; });
                }
            });
        }

        void ShowAbout()
        {
            SwitchPage(7);
        }

        Label RegisterPrimary(Label l) { primaryLabels.Add(l); return l; }
        Label RegisterSecondary(Label l) { secondaryLabels.Add(l); return l; }
        Button RegisterButton(Button b) { allButtons.Add(b); return b; }
        Panel RegisterCard(Panel c)
        {
            cardPanels.Add(c);
            return c;
        }

        static bool IsDescendantOf(Control child, Control ancestor)
        {
            Control cur = child;
            while (cur != null)
            {
                if (cur == ancestor) return true;
                cur = cur.Parent;
            }
            return false;
        }
        CheckBox RegisterCheck(CheckBox c) { allCheckBoxes.Add(c); return c; }
        LinkLabel RegisterLink(LinkLabel l) { allLinks.Add(l); return l; }
    }
}
