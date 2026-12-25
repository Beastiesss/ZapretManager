using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public static class PageScrollTransitionMath
    {
        public static double ComputeDurationMs(int indexDelta)
        {
            return Math.Min(460.0, 380.0 + Math.Abs(indexDelta) * 14.0);
        }

        public static double EaseOutQuart(double u)
        {
            if (u <= 0.0) return 0.0;
            if (u >= 1.0) return 1.0;

            const double p1x = 0.32;
            const double p1y = 0.0;
            const double p2x = 0.16;
            const double p2y = 1.0;

            double t = u;
            for (int i = 0; i < 6; i++)
            {
                double inv = 1.0 - t;
                double x = 3.0 * inv * inv * t * p1x + 3.0 * inv * t * t * p2x + t * t * t;
                double dx = 3.0 * inv * inv * p1x + 6.0 * inv * t * (p2x - p1x) + 3.0 * t * t * (1.0 - p2x);
                if (Math.Abs(dx) < 1e-6) break;
                t -= (x - u) / dx;
                if (t < 0.0) t = 0.0;
                else if (t > 1.0) t = 1.0;
            }

            double invT = 1.0 - t;
            return 3.0 * invT * invT * t * p1y + 3.0 * invT * t * t * p2y + t * t * t;
        }

        public static void ComputeOffsets(double u, int viewportH, int gap, int direction, out int oldY, out int newY)
        {
            int total = Math.Max(0, viewportH + Math.Max(0, gap));
            int shift = (int)Math.Round(EaseOutQuart(u) * total);
            if (direction >= 0)
            {
                oldY = -shift;
                newY = total - shift;
            }
            else
            {
                oldY = shift;
                newY = -total + shift;
            }
        }
    }

    public sealed partial class MainForm : Form
    {
        readonly bool startedInTray;
        readonly StartupBootResult bootResult;
        bool onboardingActive;
        bool deferredInitialLoadDone;
        bool initialShownHandled;
        bool forceClose;
        bool trayHintShown;
        bool busy;
        bool suppressSettingEvents;

        readonly NotifyIcon tray;
        ToolStripMenuItem trayStatusHeader;
        ToolStripMenuItem trayPingHeader;
        ToolStripMenuItem trayToggle;
        ToolStripMenuItem trayService;
        ToolStripMenuItem trayTopStrategies;
        ToolStripMenuItem trayStrategies;
        bool trayLastRunning;
        string trayLastStrategy = "";
        TrayIconState currentTrayIconState = TrayIconState.Stopped;

        readonly System.Windows.Forms.Timer statusTimer;
        readonly System.Windows.Forms.Timer logTimer;
        readonly System.Windows.Forms.Timer probeAutoTimer;
        readonly System.Windows.Forms.Timer livePingTimer;
        bool livePingBusy;

        readonly List<LogRecord> pendingLogQueue = new List<LogRecord>();
        readonly object logLock = new object();

        CatPawButton btnCatPaw;
        CatBoxControl catBox;
        CatOverlayWindow catOverlay;

        const int SidebarWidth = 64;
        const int SidebarExpandedWidth = 220;
        const int SidebarLeaveCollapseMs = 150;
        const int SidebarOpenGraceMs = 220;
        ToolTip sidebarTip;
        WindowTitleBar titleBar;
        Panel sidebarSpacer;
        Panel rightWrapPanel;
        ParticleHostPanel sidebarPanel;
        ParticleHostPanel sidebarHeader;
        SidebarToggleButton btnSidebarToggle;
        SidebarDimScrim sidebarDimOverlay;
        ParticleHostPanel sidebarNavPanel;
        System.Windows.Forms.Timer navAnimTimer;
        System.Windows.Forms.Timer sidebarWidthAnimTimer;
        System.Windows.Forms.Timer sidebarLeaveCheckTimer;
        readonly Stopwatch sidebarWidthClock = new Stopwatch();
        long sidebarWidthLastTicks;
        long sidebarOpenedTicks;
        long sidebarLeaveStartTicks;
        float sidebarCurrentW = SidebarWidth;
        float sidebarTargetW = SidebarWidth;
        float sidebarExpandProgress;
        bool sidebarExpanded;
        int helpArticlesThemeGen = -1;
        ThemeCrossfadeForm activeThemeFade;
        PageScrollCanvas pageScrollCanvas;
        Action pendingPostScrollAction;
        object navAnimPumpToken;
        float navIndicatorY = 14f;
        float navIndicatorTargetY = 14f;
        ParticleHostPanel sidebarFooter;
        AnimatedPowerButton btnSidePower;
        string sideStatusText = "Проверка…";
        string sideDetailText = "";

        ParticleHostPanel headerPanel;
        Label lblPageTitle;
        Label lblPageSubtitle;
        HeaderPillLabel lblPillDiscord;
        HeaderPillLabel lblPillYouTube;
        enum VersionBadgeState
        {
            Unknown,
            Checking,
            UpToDate,
            UpdateAvailable
        }

        Panel btnHeaderUpdate;
        bool headerUpdateHovered;
        VersionBadgeState versionBadgeState = VersionBadgeState.Unknown;
        readonly AnimatedStatusIconState versionIconAnim = new AnimatedStatusIconState();
        Color versionIconColor = Color.Empty;
        Color versionIconPrevColor = Color.Empty;
        UpdateDropdownPopup updateDropdown;
        long updateDropdownClosedAt;

        ParticleHostPanel contentHost;
        readonly ParticleField particles = new ParticleField();
        ParticleOverlayForm particleOverlay;
        ToastManager toasts;

        readonly List<NavEntry> navEntries = new List<NavEntry>();
        int currentPageIndex = 0;

        readonly Stopwatch navAnimClock = new Stopwatch();
        long navAnimLastTicks;
        HelpTooltipPopup probeDetailPopup;
        string probeDetailLastKey;
        readonly Dictionary<SmoothTableRow, ProbeResult> probeRowResults = new Dictionary<SmoothTableRow, ProbeResult>();
        readonly Dictionary<SmoothTableRow, PingRollChannel> probeRowPingChannels = new Dictionary<SmoothTableRow, PingRollChannel>();
        Panel pageBypass;
        AnimatedPowerButton btnHeroPower;
        Label lblHeroStatus;
        Label lblHeroDetail;
        Button btnStart, btnStop, btnRestart, btnInstall, btnRemove, btnSmartSelect, btnHeroWizard;
        StrategyListCanvas listStrategies;
        TextBox txtStrategySearch;
        Button btnStratWorkingOnly;
        bool stratWorkingOnly;
        readonly List<string> allLoadedStrategies = new List<string>();
        Panel pnlStratCols;
        int hoveredStrategyIdx = -1;
        HelpTooltipPopup bypassStrategyPopup;
        string bypassStrategyPopupKey;
        System.Windows.Forms.Timer bypassStrategyPopupTimer;
        int pendingStrategyPopupIdx = -1;
        Rectangle pendingStrategyPopupRect;
        Label lblStrategyPath;
        Panel paramsCard;
        SmoothScrollContainer pnlParamsBody;
        Panel pnlSubFake, pnlSubGame, pnlSubIpset, pnlSubYtWs, pnlSubDns;
        Label lblParamsDirtyBadge;
        Button btnParamsApplyAll, btnParamsCancelAll;
        Button btnResetSubFake, btnResetSubGame, btnResetSubIpset, btnResetSubYtWs, btnResetSubDns;
        ComboBox cmbFakeDiscord, cmbFakeGame;
        SegmentedControl segGameMode;
        TextBox txtTcp, txtUdp;
        ComboBox cmbIpset;
        Button btnIpsetUpdate;
        ComboBox cmbYoutubeWs;
        Label lblYoutubeWsStatus;
        ComboBox cmbDnsPreset;
        Button btnTuneParamsStub;
        Label lblDnsStatus;
        Panel presetsStrip;
        Panel pnlPresetTrigger;
        bool presetTriggerHovered;
        PresetDropdownPopup presetDropdown;
        long presetDropdownClosedAt;
        readonly List<BypassPreset> cachedPresets = new List<BypassPreset>();
        HelpTooltipPopup presetTooltipPopup;
        string savedFakeDiscord = "";
        string savedFakeGame = "";
        string savedGameMode = "disabled";
        string savedGameTcp = "1024-65535";
        string savedGameUdp = "1024-65535";
        int savedIpsetIndex = 1;
        int savedYoutubeWsIndex = 2;
        int savedDnsIndex = 0;
        int dnsRefreshSeq;

        Panel pageProbe;
        SmoothTableCanvas lvProbeDiscord;
        SmoothTableCanvas lvProbeYouTube;
        SmoothTableCanvas lvProbeBase;
        Panel probeArea;
        Panel pnlBaseNetBar;
        bool baseNetExpanded;
        bool baseNetHovered;
        bool baseNetTested;
        int baseNetOk;
        int baseNetDone;
        int baseNetTotal;
        PingSparklineControl sparkline;
        Button btnProbeRun, btnProbeCancel;
        Label lblProbeSummary;
        SmoothTableCanvas lvStrategies;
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
        bool pinDiscordPing;
        bool pinYouTubePing;
        readonly PingRollChannel discordHeaderPingChannel = new PingRollChannel();
        readonly PingRollChannel youtubeHeaderPingChannel = new PingRollChannel();
        readonly Stopwatch pingAnimClock = Stopwatch.StartNew();
        System.Windows.Forms.Timer pingAnimTimer;
        AppThemeMode lastAppliedThemeMode = Theme.Current.Mode;

        double NowAnimMs { get { return pingAnimClock.Elapsed.TotalMilliseconds; } }

        Panel pageLists;
        SegmentedControl segListsTab;
        Button btnListsRawMode, btnListsAdd, btnListsPingEnabled;
        TextBox txtListsSearch;
        Panel pnlListsStructured, pnlListsRawWrap, pnlAddDomainInline;
        DomainListCanvas domainListCanvas;
        CancellationTokenSource domainPingCts;
        bool listsDataLoaded;
        DateTime lastListsJsonWriteUtc;
        DateTime lastGeneralTxtWriteUtc;
        DateTime lastExcludeTxtWriteUtc;
        TextBox txtNewEntryTitle, txtNewEntryDomains;
        bool listsExcludeActive;
        bool listsRawMode;
        readonly List<DomainListEntry> generalDomainEntries = new List<DomainListEntry>();
        readonly List<DomainListEntry> excludeDomainEntries = new List<DomainListEntry>();
        TextBox txtGeneralUser;
        TextBox txtExcludeUser;
        SmoothTextScrollHost generalEditorHost;
        SmoothTextScrollHost excludeEditorHost;
        Button btnSaveRawList;

        Panel pageVersions;
        VersionListCanvas versionListCanvas;
        Button btnVerAddArchive, btnVerAddFolder, btnVerAutoUpdate;
        Button btnVerRefresh;
        LinkLabel lnkFlowseal;
        ThemedProgressBar pbUpdate;
        Label lblUpdateStatus;
        Label lblFlowsealUpdateBadge;
        CancellationTokenSource updateCts;

        Panel pageService;
        SmoothScrollContainer serviceScrollHost;
        Panel cardConflicts;
        Panel cardTools;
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

        Panel pageSettings;
        SmoothScrollContainer settingsScrollHost;
        Button btnOpenThemePicker;
        Label lblCurrentThemeName;
        ToggleSwitch chkAutostart, chkSelfAutoUpdate, chkAutoUpdate, chkProbeAuto, chkWatchdog, chkLivePing;
        TextBox txtSettingsActiveDir;
        Label lblSettingsActiveDirWarn;
        Button btnActiveDirChange, btnActiveDirOpen;
        Label lblWizardLastRun, lblWizardVersion, lblWizardStrategy, lblWizardParams, lblWizardPath;
        Button btnRunOnboardingWizard;
        GitHubReleaseInfo pendingSelfUpdate;
        string currentVersionReleaseNotes;
        System.Windows.Forms.Timer updateBadgeTimer;
        double updateBadgePhase;
        bool selfUpdateRunning;

        int watchdogFailStreak;
        bool watchdogRunning;
        bool watchdogEvaluating;
        CancellationTokenSource watchdogCts;
        DateTime lastWatchdogNotify = DateTime.MinValue;
        string pendingSuggestedStrategy;
        bool startHiddenInTray;
        long lastTrayIconKey = -1;
        Label lblTransientStatus;
        System.Windows.Forms.Timer transientStatusTimer;
        int winwsPollInFlight;
        long lastWinwsRunningCheckTick;
        bool cachedWinwsRunningForBanner;

        Panel pnlOutageBanner;
        BaseNetHeaderPanel pnlOutageBannerInner;
        bool outageBannerLinkHovered;
        bool outageBannerCloseHovered;
        string activeOutageBannerText = "";
        string activeOutageBannerUrl = "";
        bool activeOutageBannerDanger;
        readonly List<string> activeOutageSignatures = new List<string>();
        readonly HashSet<string> dismissedOutageSignatures = new HashSet<string>(StringComparer.Ordinal);
        HelpTooltipPopup headerPillTooltipPopup;
        System.Windows.Forms.Timer outageTimer;
        DateTime lastExternalOutageNotify = DateTime.MinValue;

        Panel pageLog;
        TerminalLineCanvas logCanvas;
        Panel pnlLogSelectBar;
        Label lblLogSelectInfo;
        Button btnLogExportConfirm;
        Panel pnlLogRestartDebugBanner;
        bool logPaused;
        int logPausedPendingCount;
        WinwsLogTailer winwsLogTailer;
        System.Windows.Forms.Timer winwsLogTailTimer;
        TextBox txtLogSearch;
        TerminalIconButton btnLogSave, btnLogCopy, btnLogClear, btnLogOpenDir, btnLogExportIssue, btnLogModeToggle;
        Button btnLogFilterAll, btnLogFilterErr, btnLogFilterWarn, btnLogFilterOk;
        readonly List<LogRecord> logRecords = new List<LogRecord>();
        LogKind? logFilterKind;

        Panel pageHelp;
        TextBox txtHelpSearch;
        SmoothScrollContainer pnlHelpArticles;
        string helpCategoryFilter = "Все";
        readonly List<Button> helpCategoryButtons = new List<Button>();

        Panel pageAbout;
        SmoothScrollContainer aboutScrollHost;
        PictureBox picAboutLogo;
        readonly List<LinkLabel> allLinks = new List<LinkLabel>();
        readonly List<Button> quickThemeButtons = new List<Button>();
        readonly List<Control> quickAccentSwatches = new List<Control>();
        readonly List<Control> quickBgSwatches = new List<Control>();
        FlowLayoutPanel customThemePresetsFlow;
        FlowLayoutPanel quickThemesFlow;
        FlowLayoutPanel swatchRowFlow;
        readonly List<PictureBox> behaviorRowIcons = new List<PictureBox>();
        readonly List<PictureBox> aboutFeedbackIcons = new List<PictureBox>();
        ToolTip settingsTip;

        readonly List<Label> primaryLabels = new List<Label>();
        readonly List<Label> secondaryLabels = new List<Label>();
        readonly List<Button> allButtons = new List<Button>();
        readonly List<Panel> cardPanels = new List<Panel>();
        readonly List<Control> inputControls = new List<Control>();
        readonly List<CheckBox> allCheckBoxes = new List<CheckBox>();
        readonly List<ToggleSwitch> allToggles = new List<ToggleSwitch>();

        sealed class ThemeCrossfadeForm : Form
        {
            const int WS_EX_LAYERED = 0x80000;
            const int WS_EX_TRANSPARENT = 0x20;
            const int WS_EX_NOACTIVATE = 0x08000000;
            const int WS_EX_TOOLWINDOW = 0x80;
            const uint SWP_NOACTIVATE = 0x0010;
            const uint SWP_NOOWNERZORDER = 0x0200;

            [DllImport("user32.dll", SetLastError = true)]
            static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

            Bitmap snapshot;
            readonly LayeredDibSurface dib = new LayeredDibSurface();
            object pumpToken;
            readonly Stopwatch sw = new Stopwatch();
            readonly double durationMs;
            float currentAlpha = 1f;
            bool surfaceReady;
            bool fading;

            public Bitmap Snapshot { get { return snapshot; } }
            public float CurrentAlpha { get { return currentAlpha; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                    return cp;
                }
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            public event Action FadeCompleted;

            public ThemeCrossfadeForm(Form owner, Bitmap bmp, int durationMs = 550)
            {
                snapshot = bmp;
                this.durationMs = Math.Max(120.0, durationMs);
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Owner = owner;
                Bounds = new Rectangle(owner.PointToScreen(Point.Empty), owner.ClientSize);
            }

            public bool ShowOpaque(IntPtr insertAfterHwnd = default)
            {
                if (IsDisposed || snapshot == null || Owner == null || Owner.IsDisposed)
                    return false;

                Point pt = Owner.PointToScreen(Point.Empty);
                Size sz = Owner.ClientSize;
                if (sz.Width < 20 || sz.Height < 20)
                    return false;

                if (!dib.EnsureSize(sz.Width, sz.Height))
                    return false;

                using (Graphics g = Graphics.FromImage(dib.Canvas))
                {
                    g.Clear(Color.FromArgb(255, 0, 0, 0));
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.DrawImage(snapshot, 0, 0, sz.Width, sz.Height);
                }

                Bounds = new Rectangle(pt, sz);
                Show();
                if (insertAfterHwnd != IntPtr.Zero)
                    SetWindowPos(Handle, insertAfterHwnd, pt.X, pt.Y, sz.Width, sz.Height, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                else
                    BringToFront();
                dib.PushToLayeredWindow(Handle, pt.X, pt.Y, 255);
                currentAlpha = 1f;
                surfaceReady = true;
                return true;
            }

            public void PauseFade()
            {
                StopPump();
            }

            public void StartFadeOut()
            {
                if (fading || IsDisposed || !surfaceReady) return;
                fading = true;
                sw.Restart();
                pumpToken = HighFreqFramePump.Subscribe(this, StepFade, 120.0);
            }

            void StopPump()
            {
                if (pumpToken != null)
                {
                    HighFreqFramePump.Unsubscribe(pumpToken);
                    pumpToken = null;
                }
            }

            void StepFade()
            {
                if (IsDisposed || !surfaceReady || Owner == null || Owner.IsDisposed)
                {
                    StopPump();
                    return;
                }
                double u = Math.Min(1.0, sw.Elapsed.TotalMilliseconds / durationMs);
                double ease = u * u * u * (u * (u * 6.0 - 15.0) + 10.0);
                currentAlpha = (float)Math.Max(0.0, 1.0 - ease);
                byte alphaByte = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(255.0 * currentAlpha)));
                Point pt = Owner.PointToScreen(Point.Empty);
                dib.PushToLayeredWindow(Handle, pt.X, pt.Y, alphaByte);
                if (u >= 1.0 || alphaByte == 0)
                {
                    StopPump();
                    Action cb = FadeCompleted;
                    if (cb != null) cb();
                    Close();
                    Dispose();
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    StopPump();
                    dib.Dispose();
                    if (snapshot != null) { snapshot.Dispose(); snapshot = null; }
                }
                base.Dispose(disposing);
            }
        }

        sealed class PageScrollCanvas : Control
        {
            readonly LayeredDibSurface oldDib = new LayeredDibSurface();
            readonly LayeredDibSurface newDib = new LayeredDibSurface();
            readonly LayeredDibSurface frameDib = new LayeredDibSurface();
            readonly LayeredDibSurface pillsDib = new LayeredDibSurface();
            readonly Stopwatch sw = new Stopwatch();
            Color gapBg;
            Rectangle pillsRect;
            bool hasPills;
            int direction = 1;
            int gapPx = 14;
            double durationMs = 394.0;
            double currentU;
            bool scrolling;
            object pumpToken;

            public LayeredDibSurface OldSurface { get { return oldDib; } }
            public LayeredDibSurface NewSurface { get { return newDib; } }
            public LayeredDibSurface PillsSurface { get { return pillsDib; } }
            public bool IsScrolling { get { return scrolling; } }

            public event Action ScrollCompleted;

            public PageScrollCanvas()
            {
                TabStop = false;
                Visible = false;
                SetStyle(ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.Opaque, true);
            }

            void SetPillsCutout(Rectangle pillsCutout)
            {
                pillsRect = pillsCutout;
                hasPills = pillsCutout.Width > 0 && pillsCutout.Height > 0
                    && pillsDib.Width >= pillsCutout.Width && pillsDib.Height >= pillsCutout.Height;
            }

            void ComposeFrame(double u)
            {
                int w = frameDib.Width;
                int h = frameDib.Height;
                if (w <= 0 || h <= 0) return;

                int oldY;
                int newY;
                PageScrollTransitionMath.ComputeOffsets(u, h, gapPx, direction, out oldY, out newY);

                int oldBot = oldY + h;
                int newBot = newY + h;
                int gapTop = Math.Min(oldBot, newBot);
                int gapBot = Math.Max(oldY, newY);
                if (gapBot > gapTop)
                {
                    int gy1 = Math.Max(0, gapTop);
                    int gy2 = Math.Min(h, gapBot);
                    if (gy2 > gy1)
                        frameDib.FillRectOpaque(new Rectangle(0, gy1, w, gy2 - gy1), gapBg);
                }

                if (oldY > -h && oldY < h)
                {
                    int dstY = Math.Max(0, oldY);
                    int srcY = Math.Max(0, -oldY);
                    int sliceH = Math.Min(h - dstY, h - srcY);
                    if (sliceH > 0) frameDib.BlitFrom(oldDib, 0, dstY, 0, srcY, w, sliceH);
                }

                if (newY > -h && newY < h)
                {
                    int dstY = Math.Max(0, newY);
                    int srcY = Math.Max(0, -newY);
                    int sliceH = Math.Min(h - dstY, h - srcY);
                    if (sliceH > 0) frameDib.BlitFrom(newDib, 0, dstY, 0, srcY, w, sliceH);
                }

                if (hasPills)
                    frameDib.BlitFrom(pillsDib, pillsRect.X, pillsRect.Y, 0, 0, pillsRect.Width, pillsRect.Height);
            }

            void PresentFrameNow()
            {
                if (IsDisposed || !IsHandleCreated || !Visible) return;
                int w = Math.Min(ClientSize.Width, frameDib.Width);
                int h = Math.Min(ClientSize.Height, frameDib.Height);
                if (w <= 0 || h <= 0) return;
                IntPtr hdc = GetDC(Handle);
                if (hdc == IntPtr.Zero) return;
                try { frameDib.BlitToHdc(hdc, 0, 0, 0, 0, w, h); }
                finally { ReleaseDC(Handle, hdc); }
            }

            public void PrepareAndShowOld(int w, int h, Color bg, Rectangle pillsCutout)
            {
                if (IsDisposed || w < 20 || h < 20) return;
                if (!frameDib.EnsureSize(w, h)) return;
                gapBg = bg;
                currentU = 0.0;
                scrolling = false;
                SetPillsCutout(pillsCutout);
                frameDib.BlitFrom(oldDib, 0, 0, 0, 0, w, h);
                if (hasPills)
                    frameDib.BlitFrom(pillsDib, pillsRect.X, pillsRect.Y, 0, 0, pillsRect.Width, pillsRect.Height);
                Bounds = new Rectangle(0, 0, w, h);
                Visible = true;
                BringToFront();
                PresentFrameNow();
            }

            public bool CaptureMidFlightIntoOld(int w, int h, Color bg, Rectangle pillsCutout)
            {
                if (IsDisposed || !scrolling || frameDib.Width != w || frameDib.Height != h) return false;
                StopPump();
                scrolling = false;
                if (!oldDib.EnsureSize(w, h)) return false;
                oldDib.BlitFrom(frameDib, 0, 0, 0, 0, w, h);
                if (pillsCutout.Width > 0 && pillsCutout.Height > 0)
                    oldDib.FillRectOpaque(pillsCutout, bg);
                gapBg = bg;
                currentU = 0.0;
                SetPillsCutout(pillsCutout);
                Bounds = new Rectangle(0, 0, w, h);
                Visible = true;
                BringToFront();
                return true;
            }

            public void StartScroll(int dir, int gap, double durMs)
            {
                if (IsDisposed || oldDib.Width <= 0 || newDib.Width <= 0 || frameDib.Width <= 0)
                {
                    CancelImmediate();
                    return;
                }
                direction = dir;
                gapPx = Math.Max(0, gap);
                durationMs = Math.Max(120.0, durMs);
                currentU = 0.0;
                scrolling = true;
                sw.Restart();
                StopPump();
                pumpToken = HighFreqFramePump.Subscribe(this, StepScroll, 120.0);
                ComposeFrame(0.0);
                PresentFrameNow();
            }

            void StopPump()
            {
                if (pumpToken != null)
                {
                    HighFreqFramePump.Unsubscribe(pumpToken);
                    pumpToken = null;
                }
            }

            void StepScroll()
            {
                if (IsDisposed || !scrolling)
                {
                    StopPump();
                    return;
                }
                currentU = Math.Min(1.0, sw.Elapsed.TotalMilliseconds / durationMs);
                ComposeFrame(currentU);
                PresentFrameNow();
                if (currentU >= 1.0)
                {
                    StopPump();
                    scrolling = false;
                    Visible = false;
                    Action cb = ScrollCompleted;
                    if (cb != null) cb();
                }
            }

            public void CancelImmediate()
            {
                StopPump();
                scrolling = false;
                if (!IsDisposed) Visible = false;
            }

            protected override void OnPaintBackground(PaintEventArgs pevent)
            {
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                int w = Math.Min(ClientSize.Width, frameDib.Width);
                int h = Math.Min(ClientSize.Height, frameDib.Height);
                if (w <= 0 || h <= 0) return;
                IntPtr dstHdc = e.Graphics.GetHdc();
                try { frameDib.BlitToHdc(dstHdc, 0, 0, 0, 0, w, h); }
                finally { e.Graphics.ReleaseHdc(dstHdc); }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    StopPump();
                    oldDib.Dispose();
                    newDib.Dispose();
                    frameDib.Dispose();
                    pillsDib.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        sealed class SidebarDimScrim : Control
        {
            Bitmap backdrop;
            float dimProgress;
            int shadowOffsetX;

            public event EventHandler ScrimClicked;

            public int ShadowOffsetX
            {
                get { return shadowOffsetX; }
                set { if (shadowOffsetX != value) { shadowOffsetX = value; Invalidate(); } }
            }

            public float DimProgress
            {
                get { return dimProgress; }
                set
                {
                    float clamped = Math.Max(0f, Math.Min(1f, value));
                    if (Math.Abs(dimProgress - clamped) < 0.005f) return;
                    dimProgress = clamped;
                    Invalidate();
                }
            }

            public SidebarDimScrim()
            {
                DoubleBuffered = true;
                Visible = false;
                Cursor = Cursors.Default;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw, true);
                MouseDown += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left && ScrimClicked != null)
                        ScrimClicked(this, EventArgs.Empty);
                };
            }

            public void CaptureBackdrop(Control target)
            {
                ClearBackdrop();
                if (target == null || target.IsDisposed || !target.IsHandleCreated) return;
                int w = target.ClientSize.Width;
                int h = target.ClientSize.Height;
                if (w < 8 || h < 8) return;
                try
                {
                    Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    target.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                    backdrop = bmp;
                }
                catch { }
            }

            public void ClearBackdrop()
            {
                if (backdrop != null)
                {
                    backdrop.Dispose();
                    backdrop = null;
                }
            }

            protected override void OnPaintBackground(PaintEventArgs pevent) { }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                if (backdrop != null)
                    g.DrawImage(backdrop, ClientRectangle);
                else
                    g.Clear(Theme.Current.BgMain);

                float maxVeil = Theme.Current.IsDark ? 0.38f : 0.16f;
                int alpha = (int)Math.Round(255f * maxVeil * dimProgress);
                if (alpha > 0)
                {
                    using (SolidBrush veil = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
                        g.FillRectangle(veil, ClientRectangle);
                }

                int shAlpha = (int)Math.Round(115f * dimProgress);
                int shW = Theme.Scale(this, 16);
                if (shAlpha > 0 && shW > 2 && shadowOffsetX < ClientSize.Width)
                {
                    Rectangle shRect = new Rectangle(Math.Max(0, shadowOffsetX), 0, shW, ClientSize.Height);
                    using (LinearGradientBrush sh = new LinearGradientBrush(
                        shRect,
                        Color.FromArgb(shAlpha, 0, 0, 0),
                        Color.FromArgb(0, 0, 0, 0),
                        LinearGradientMode.Horizontal))
                    {
                        g.FillRectangle(sh, shRect);
                    }
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) ClearBackdrop();
                base.Dispose(disposing);
            }
        }

        sealed class SidebarToggleButton : Control
        {
            static readonly Font ToggleFont = new Font("Segoe UI Semibold", 9.0f);

            public float ExpandProgress;
            bool isHovered;
            Bitmap cachedExpandBmp;
            Bitmap cachedCollapseBmp;
            int cachedGlyphArgb;
            int cachedGlyphSz;

            public SidebarToggleButton()
            {
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = false;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw, true);
                MouseEnter += delegate { isHovered = true; Invalidate(); };
                MouseLeave += delegate { isHovered = false; Invalidate(); };
            }

            protected override void OnPaintBackground(PaintEventArgs pevent) { }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (isHovered && !ClientRectangle.Contains(PointToClient(Control.MousePosition)))
                    isHovered = false;

                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(p.BgSidebar);

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w < 8 || h < 8) return;

                SmoothingMode prevS = g.SmoothingMode;
                PixelOffsetMode prevO = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                int padX = Theme.Scale(this, 12);
                int btnH = Math.Max(22, Theme.Scale(this, 32));
                int by = (h - btnH) / 2;
                RectangleF rf = new RectangleF(padX + 0.5f, by + 0.5f, Math.Max(20, w - padX * 2 - 1f), btnH - 1f);
                Color fill = isHovered
                    ? UiAnim.LerpColor(p.BgSidebar, p.Accent, p.IsDark ? 0.18f : 0.13f)
                    : UiAnim.LerpColor(p.BgSidebar, p.BgCard, 0.72f);
                Color border = isHovered ? p.Accent : p.Border;

                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Theme.Scale(this, 8)))
                {
                    using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, gp);
                }

                int gSz = Math.Max(14, Theme.Scale(this, 16));
                Color gCol = isHovered ? p.Accent : p.TextPrimary;
                int argb = gCol.ToArgb();
                if (cachedExpandBmp == null || cachedCollapseBmp == null || cachedGlyphArgb != argb || cachedGlyphSz != gSz)
                {
                    if (cachedExpandBmp != null) cachedExpandBmp.Dispose();
                    if (cachedCollapseBmp != null) cachedCollapseBmp.Dispose();
                    cachedExpandBmp = AppIcons.RenderGlyph(GlyphKind.MenuExpand, gSz, gCol);
                    cachedCollapseBmp = AppIcons.RenderGlyph(GlyphKind.ChevronLeft, gSz, gCol);
                    cachedGlyphArgb = argb;
                    cachedGlyphSz = gSz;
                }

                int collapsedW = Math.Max(24, Theme.Scale(this, SidebarWidth));
                int iconX = Math.Max(padX + 2, (collapsedW - gSz) / 2);
                int iconY = by + (btnH - gSz) / 2;
                Bitmap bmp = ExpandProgress > 0.45f ? cachedCollapseBmp : cachedExpandBmp;
                g.DrawImage(bmp, iconX, iconY, gSz, gSz);

                if (ExpandProgress > 0.25f)
                {
                    int textX = iconX + gSz + Theme.Scale(this, 10);
                    int textW = Math.Max(0, (int)rf.Right - textX - Theme.Scale(this, 8));
                    if (textW > 18)
                    {
                        Color fg = UiAnim.LerpColor(fill, isHovered ? p.Accent : p.TextPrimary,
                            Math.Max(0f, Math.Min(1f, (ExpandProgress - 0.25f) / 0.75f)));
                        TextRenderer.DrawText(g, "Свернуть", ToggleFont,
                            new Rectangle(textX, by, textW, btnH), fg,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    }
                }

                g.SmoothingMode = prevS;
                g.PixelOffsetMode = prevO;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (cachedExpandBmp != null) { cachedExpandBmp.Dispose(); cachedExpandBmp = null; }
                    if (cachedCollapseBmp != null) { cachedCollapseBmp.Dispose(); cachedCollapseBmp = null; }
                }
                base.Dispose(disposing);
            }
        }

        sealed class SidebarNavButton : Control
        {
            static readonly Font NavTitleFont = new Font("Segoe UI Semibold", 9.4f);

            public string NavTitle = "";
            public Image NavIcon;
            public bool IsActive;
            public float ExpandProgress;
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
                Font = NavTitleFont;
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
                if (isHovered && !ClientRectangle.Contains(PointToClient(Control.MousePosition)))
                    isHovered = false;

                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                using (SolidBrush bgClear = new SolidBrush(p.BgSidebar))
                    g.FillRectangle(bgClear, ClientRectangle);

                Color pillFill = Color.Empty;
                if ((IsActive || isHovered) && Width > 6 && Height > 6)
                {
                    pillFill = IsActive ? p.BgSelected : p.BgHover;
                    SmoothingMode prevSmooth = g.SmoothingMode;
                    PixelOffsetMode prevOffset = g.PixelOffsetMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float padX = Math.Max(2f, Theme.Scale(this, 4));
                    float padY = Math.Max(2f, Theme.Scale(this, 2));
                    RectangleF pillRect = new RectangleF(padX, padY, Width - padX * 2f, Height - padY * 2f);
                    float rad = Theme.Scale(this, 8);
                    using (GraphicsPath gp = Theme.CreateRoundedPath(pillRect, rad))
                    using (SolidBrush pillBr = new SolidBrush(pillFill))
                        g.FillPath(pillBr, gp);
                    g.SmoothingMode = prevSmooth;
                    g.PixelOffsetMode = prevOffset;
                }

                int collapsedW = Math.Max(16, Theme.Scale(this, SidebarWidth - 16));
                int iconX = 0;
                int iconW = 0;
                if (NavIcon != null)
                {
                    iconW = NavIcon.Width;
                    iconX = Math.Max(0, (collapsedW - iconW) / 2);
                    int iconY = Math.Max(0, (Height - NavIcon.Height) / 2);
                    g.DrawImage(NavIcon, iconX, iconY, iconW, NavIcon.Height);
                }

                if (ExpandProgress > 0.05f && !string.IsNullOrEmpty(NavTitle))
                {
                    int textX = iconX + iconW + Theme.Scale(this, 12);
                    int textW = Width - textX - Theme.Scale(this, 10);
                    if (textW > 12)
                    {
                        Color targetFg = (IsActive || isHovered) ? p.TextPrimary : p.TextSecondary;
                        Color textBg = pillFill != Color.Empty ? pillFill : p.BgSidebar;
                        Color fadedFg = UiAnim.LerpColor(textBg, targetFg, Math.Max(0f, Math.Min(1f, ExpandProgress)));
                        Rectangle tr = new Rectangle(textX, 0, textW, Height);
                        TextRenderer.DrawText(g, NavTitle, NavTitleFont, tr, fadedFg, textBg,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    }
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
            public int AppliedThemeGen = -1;
        }

        int appliedThemeGeneration;
        static readonly Font FontOutageClose = new Font("Segoe UI Semibold", 9.6f);
        static readonly Font FontOutageLink = new Font("Segoe UI Semibold", 8.4f);
        static readonly Font FontOutageText = new Font("Segoe UI Semibold", 8.5f);
        static readonly Font FontHeaderUpdate = new Font("Segoe UI Semibold", 8.5f);

        sealed class CompareRow
        {
            public string Name;
            public bool Ok;
            public bool DiscordOk;
            public bool YouTubeOk;
            public bool YouTubeVideoOk;
            public int OkCount;
            public long AvgMs = -1;
            public int StabilityPct = -1;
            public long JitterMs = -1;
            public bool VoiceTested;
            public bool VoiceUsedFallback;
            public int VoiceReplies = -1;
            public int VoiceSent;
            public long VoiceMs = -1;
            public bool MediaWsTested;
            public bool MediaWsOk;
            public string State;

            public bool VoiceWorking
            {
                get { return VoiceTested && VoiceReplies > 0 && (!MediaWsTested || MediaWsOk); }
            }

            public bool VoicePerfect
            {
                get { return VoiceTested && VoiceReplies == VoiceSent && (!MediaWsTested || MediaWsOk); }
            }

            public int PriorityTier
            {
                get { return StrategyStats.ComputePriorityTier(DiscordOk, YouTubeOk, VoiceTested, VoiceWorking, VoicePerfect); }
            }

            public string VoiceText
            {
                get
                {
                    if (VoiceTested)
                        return string.Format("{0}/{1}{2}", VoiceReplies, VoiceSent, (MediaWsTested && !MediaWsOk) ? " !WS" : "");
                    if (VoiceUsedFallback && VoiceSent > 0)
                        return VoiceReplies > 0 ? "STUN" : "нет";
                    return "—";
                }
            }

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

        const int BaseMinWidth = 1060;
        const int BaseMinHeight = 820;
        const int WS_MINIMIZEBOX = 0x00020000;
        const int WS_MAXIMIZEBOX = 0x00010000;
        const int CS_DBLCLKS = 0x0008;
        const int WM_SETREDRAW = 0x000B;
        const int WM_SETTINGCHANGE = 0x001A;
        const int WM_GETMINMAXINFO = 0x0024;
        const int WM_DISPLAYCHANGE = 0x007E;
        const int WM_NCHITTEST = 0x0084;
        const int WM_SIZING = 0x0214;
        const int WM_CAPTURECHANGED = 0x0215;
        const int WM_ENTERSIZEMOVE = 0x0231;
        const int WM_EXITSIZEMOVE = 0x0232;
        const int WM_DPICHANGED = 0x02E0;
        const int WMSZ_LEFT = 1;
        const int WMSZ_RIGHT = 2;
        const int WMSZ_TOP = 3;
        const int WMSZ_TOPLEFT = 4;
        const int WMSZ_TOPRIGHT = 5;
        const int WMSZ_BOTTOM = 6;
        const int WMSZ_BOTTOMLEFT = 7;
        const int WMSZ_BOTTOMRIGHT = 8;
        const int HTCLIENT = 1;
        const int HTLEFT = 10;
        const int HTRIGHT = 11;
        const int HTTOP = 12;
        const int HTTOPLEFT = 13;
        const int HTTOPRIGHT = 14;
        const int HTBOTTOM = 15;
        const int HTBOTTOMLEFT = 16;
        const int HTBOTTOMRIGHT = 17;
        const int HTTRANSPARENT = -1;
        const uint RDW_INVALIDATE = 0x0001;
        const uint RDW_ERASE = 0x0004;
        const uint RDW_UPDATENOW = 0x0100;
        const uint RDW_ALLCHILDREN = 0x0080;
        const uint RDW_FRAME = 0x0400;
        const uint MONITOR_DEFAULTTONEAREST = 2;
        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOZORDER = 0x0004;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_NOOWNERZORDER = 0x0200;

        bool customTitleDragActive;
        bool nativeSizeMoveActive;
        IntPtr cachedMinMaxMonitor;
        RECT cachedWorkRect;
        RECT cachedMonRect;

        internal bool IsWindowDragActive { get { return customTitleDragActive || nativeSizeMoveActive; } }

        [DllImport("dwmapi.dll")]
        static extern int DwmFlush();

        [DllImport("user32.dll")]
        static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        const uint PW_RENDERFULLCONTENT = 0x00000002;
        const int WM_PRINT = 0x0317;
        const int PRF_ALL = 0x0000001F;

        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern bool SetViewportOrgEx(IntPtr hdc, int X, int Y, IntPtr lpPoint);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        sealed class HeaderPillLabel : Label
        {
            bool hovered;
            public Color DotColor { get; set; }
            public OutageSeverity OutageLevel { get; set; }
            public bool IsHovered { get { return hovered; } }
            public bool SuppressHoverPingUntilLeave { get; set; }
            public readonly AnimatedStatusIconState IconAnim = new AnimatedStatusIconState();
            public Color IconColor { get; private set; } = Color.Empty;
            public Color PrevIconColor { get; private set; } = Color.Empty;
            public double AnimNowMs { get; set; }
            public event EventHandler HoverStateChanged;

            public void SetIconState(StatusIconKind kind, Color col, double nowMs)
            {
                AnimNowMs = nowMs;
                if (IconAnim.CurrentKind != kind)
                {
                    PrevIconColor = IconColor.IsEmpty ? col : IconColor;
                    IconColor = col;
                    IconAnim.SetKind(kind, nowMs);
                    Invalidate();
                }
                else if (IconColor != col)
                {
                    IconColor = col;
                    Invalidate();
                }
            }

            public HeaderPillLabel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                AutoSize = false;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw, true);

                MouseEnter += delegate { hovered = true; Invalidate(); RaiseHoverChanged(); };
                MouseLeave += delegate { hovered = false; SuppressHoverPingUntilLeave = false; Invalidate(); RaiseHoverChanged(); };
                VisibleChanged += delegate { if (!Visible) { hovered = false; SuppressHoverPingUntilLeave = false; } else Invalidate(); };
            }

            void RaiseHoverChanged()
            {
                EventHandler h = HoverStateChanged;
                if (h != null) h(this, EventArgs.Empty);
            }

            bool IsPointerInside()
            {
                if (IsDisposed || !IsHandleCreated || !Visible || !Enabled) return false;
                return ClientRectangle.Contains(PointToClient(Control.MousePosition));
            }

            protected override void OnPaintBackground(PaintEventArgs pevent) { }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                Color parentBg = Theme.ResolveParentBg(this, p.BgMain);
                using (SolidBrush clr = new SolidBrush(parentBg))
                    g.FillRectangle(clr, ClientRectangle);

                int w = Width;
                int h = Height;
                if (w <= 4 || h <= 4) return;

                if (hovered && !IsPointerInside())
                {
                    hovered = false;
                    SuppressHoverPingUntilLeave = false;
                }

                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                RectangleF rect = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                float rad = Math.Min(Theme.Scale(this, 6), Math.Min(rect.Width, rect.Height) / 2f);
                Color fill = hovered ? p.BgHover : p.BgCard;
                Color border = p.Border;
                if (OutageLevel == OutageSeverity.GlobalServerOutage)
                    border = hovered ? p.Danger : UiAnim.LerpColor(p.Border, p.Danger, 0.72f);
                else if (OutageLevel == OutageSeverity.RegionalMassSpike)
                    border = hovered ? p.Warning : UiAnim.LerpColor(p.Border, p.Warning, 0.65f);
                else if (hovered)
                    border = p.Accent;

                using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
                {
                    using (SolidBrush bg = new SolidBrush(fill))
                        g.FillPath(bg, gp);
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, gp);
                }

                int iconSz = Math.Max(12, Theme.Scale(this, 14));
                int iconX = Theme.Scale(this, 9);
                float iconY = (h - iconSz) / 2f;
                Color dCol = !IconColor.IsEmpty ? IconColor : (DotColor != Color.Empty ? DotColor : ForeColor);
                if (OutageLevel >= OutageSeverity.RegionalMassSpike)
                {
                    float glowPad = Math.Max(2f, Theme.Scale(this, 2));
                    Color haloCol = Color.FromArgb(60, OutageLevel == OutageSeverity.GlobalServerOutage ? p.Danger : p.Warning);
                    using (SolidBrush hbr = new SolidBrush(haloCol))
                        g.FillEllipse(hbr, iconX - glowPad, iconY - glowPad, iconSz + glowPad * 2f, iconSz + glowPad * 2f);
                }
                StatusGlyphRenderer.DrawAnimated(
                    g,
                    new RectangleF(iconX, iconY, iconSz, iconSz),
                    IconAnim,
                    dCol,
                    PrevIconColor,
                    AnimNowMs);

                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;

                int textLeft = iconX + iconSz + Theme.Scale(this, 4);
                Rectangle tr = new Rectangle(textLeft, 0, Math.Max(16, w - textLeft - Theme.Scale(this, 8)), h);
                TextRenderer.DrawText(g, Text ?? "", Font, tr, ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        sealed class WindowTitleBar : Control
        {
            struct GarlandBulb
            {
                public float X;
                public float CordY;
                public float BulbCenterY;
                public float Radius;
                public int ColorIdx;
            }

            struct BulbSpark
            {
                public float X, Y, Vx, Vy, Radius, Life, MaxLife;
                public Color Color;
            }

            static readonly Color[] GarlandColors =
            {
                Color.FromArgb(251, 191, 36),
                Color.FromArgb(244, 63, 94),
                Color.FromArgb(34, 197, 94),
                Color.FromArgb(56, 189, 248),
                Color.FromArgb(232, 121, 249)
            };

            const double DragMinStepMs = 6.2;

            readonly Form owner;
            readonly Random rng = new Random();
            readonly Font titleFont = new Font("Segoe UI Semibold", 8.8f);
            readonly System.Windows.Forms.Timer garlandTimer;
            readonly System.Windows.Forms.Timer dragFlushTimer;
            readonly Stopwatch dragClock = Stopwatch.StartNew();
            readonly bool[] poppedBulbs = new bool[96];
            readonly List<GarlandBulb> activeBulbs = new List<GarlandBulb>(32);
            readonly List<BulbSpark> bulbSparks = new List<BulbSpark>(32);
            int hoverIdx = -1;
            int pressedIdx = -1;
            int hoverBulbIdx = -1;
            double twinklePhase;
            bool dragSuspended;
            bool dragArmed;
            bool isDraggingWindow;
            bool suppressCaptureLoss;
            Point dragDownScreen;
            Point dragDownLocal;
            Point dragStartWinPos;
            Point pendingWinPos;
            Point lastAppliedWinPos = new Point(int.MinValue, int.MinValue);
            double lastDragApplyMs;
            float garlandStartX;
            float garlandArchW;
            int garlandArchCount;
            int lastGarlandWidth = -1;
            float lastGarlandStartX = -1f;
            int lastGarlandEndX = -1;
            Bitmap cachedBrandBmp;
            int cachedBrandSize;
            int cachedBrandAccent;
            bool cachedBrandHat;

            public int ActiveBulbCount
            {
                get
                {
                    if (lastGarlandWidth != ClientSize.Width || activeBulbs.Count == 0)
                        RebuildGarlandLayout();
                    return activeBulbs.Count;
                }
            }

            public bool IsBulbPopped(int idx)
            {
                return idx >= 0 && idx < poppedBulbs.Length && poppedBulbs[idx];
            }

            int Sc(int px) { return Theme.Scale(this, px); }

            public WindowTitleBar(Form ownerForm)
            {
                owner = ownerForm;
                DoubleBuffered = true;
                TabStop = false;
                Dock = DockStyle.Top;
                Height = Theme.Current.IsNewYear ? 38 : 34;
                BackColor = Theme.Current.BgMain;
                SetStyle(ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.StandardClick
                    | ControlStyles.StandardDoubleClick, true);

                garlandTimer = new System.Windows.Forms.Timer { Interval = 33 };
                garlandTimer.Tick += delegate { StepGarland(); };
                dragFlushTimer = new System.Windows.Forms.Timer { Interval = 10 };
                dragFlushTimer.Tick += delegate
                {
                    if (isDraggingWindow)
                    {
                        POINT cur;
                        if (GetCursorPos(out cur))
                        {
                            pendingWinPos = new Point(
                                dragStartWinPos.X + (cur.x - dragDownScreen.X),
                                dragStartWinPos.Y + (cur.y - dragDownScreen.Y));
                        }
                        FlushDragPosition();
                    }
                };
                if (owner != null)
                    owner.VisibleChanged += delegate { SyncFestiveState(resetPopped: false); };

                MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (dragArmed)
                    {
                        if ((e.Button & MouseButtons.Left) == 0 && (Control.MouseButtons & MouseButtons.Left) == 0)
                        {
                            EndWindowDrag(allowTopSnap: false);
                            return;
                        }
                        UpdateWindowDrag(e.Location, forceFlush: false);
                        return;
                    }
                    int hit = HitButton(e.Location);
                    int bHit = hit < 0 ? HitGarlandBulb(e.Location) : -1;
                    if (hit != hoverIdx || bHit != hoverBulbIdx)
                    {
                        hoverIdx = hit;
                        hoverBulbIdx = bHit;
                        Cursor = (bHit >= 0) ? Cursors.Hand : Cursors.Default;
                        Invalidate();
                    }
                };
                MouseLeave += delegate
                {
                    if (dragArmed || isDraggingWindow) return;
                    if (hoverIdx != -1 || pressedIdx != -1 || hoverBulbIdx != -1)
                    {
                        hoverIdx = -1;
                        pressedIdx = -1;
                        hoverBulbIdx = -1;
                        Cursor = Cursors.Default;
                        Invalidate();
                    }
                };
                MouseDown += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button != MouseButtons.Left || owner == null || owner.IsDisposed) return;
                    int hit = HitButton(e.Location);
                    if (hit >= 0)
                    {
                        pressedIdx = hit;
                        Invalidate();
                        return;
                    }
                    int bHit = HitGarlandBulb(e.Location);
                    if (bHit >= 0)
                    {
                        PopBulb(bHit);
                        return;
                    }
                    if (e.Clicks >= 2)
                    {
                        dragArmed = false;
                        isDraggingWindow = false;
                        if (dragFlushTimer.Enabled) dragFlushTimer.Stop();
                        if (Capture) Capture = false;
                        MainForm mf = owner as MainForm;
                        if (mf != null) mf.SetWindowDragState(false, mf.nativeSizeMoveActive);
                        owner.WindowState = owner.WindowState == FormWindowState.Maximized
                            ? FormWindowState.Normal
                            : FormWindowState.Maximized;
                        return;
                    }
                    dragArmed = true;
                    isDraggingWindow = false;
                    dragDownScreen = GetDragScreenPoint(e.Location);
                    dragDownLocal = e.Location;
                    lastAppliedWinPos = new Point(int.MinValue, int.MinValue);
                    RECT wr;
                    if (GetWindowRect(owner.Handle, out wr))
                        dragStartWinPos = new Point(wr.Left, wr.Top);
                    else
                        dragStartWinPos = owner.Location;
                    Capture = true;
                };
                MouseUp += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left && (dragArmed || isDraggingWindow))
                    {
                        EndWindowDrag(allowTopSnap: true);
                        return;
                    }
                    int pIdx = pressedIdx;
                    int hit = HitButton(e.Location);
                    pressedIdx = -1;
                    if (pIdx >= 0) Invalidate();
                    if (e.Button != MouseButtons.Left || owner == null || pIdx < 0 || pIdx != hit)
                        return;
                    if (hit == 0)
                        owner.WindowState = FormWindowState.Minimized;
                    else if (hit == 1)
                        owner.WindowState = owner.WindowState == FormWindowState.Maximized
                            ? FormWindowState.Normal
                            : FormWindowState.Maximized;
                    else if (hit == 2)
                        owner.Close();
                };
                SizeChanged += delegate
                {
                    if (Theme.Current.IsNewYear)
                        RebuildGarlandLayout();
                };
            }

            Point GetDragScreenPoint(Point localPt)
            {
                POINT cur;
                if (GetCursorPos(out cur))
                    return new Point(cur.x, cur.y);
                return PointToScreen(localPt);
            }

            void UpdateWindowDrag(Point localPt, bool forceFlush)
            {
                if (!dragArmed || owner == null || owner.IsDisposed || !owner.IsHandleCreated) return;
                Point cur = GetDragScreenPoint(localPt);

                if (!isDraggingWindow)
                {
                    int dx0 = cur.X - dragDownScreen.X;
                    int dy0 = cur.Y - dragDownScreen.Y;
                    if (dx0 * dx0 + dy0 * dy0 < 16) return;

                    isDraggingWindow = true;
                    lastAppliedWinPos = new Point(int.MinValue, int.MinValue);
                    MainForm mf = owner as MainForm;
                    if (mf != null) mf.SetWindowDragState(true, mf.nativeSizeMoveActive);

                    if (owner.WindowState == FormWindowState.Maximized)
                    {
                        int maxW = Math.Max(1, owner.ClientSize.Width);
                        double relX = Math.Max(0.08, Math.Min(0.85, (double)dragDownLocal.X / maxW));
                        int localY = Math.Max(4, Math.Min(Math.Max(8, ClientSize.Height - 4), dragDownLocal.Y));
                        suppressCaptureLoss = true;
                        try { owner.WindowState = FormWindowState.Normal; }
                        finally { suppressCaptureLoss = false; }
                        if (!Capture) Capture = true;
                        RECT normWr;
                        int normW = GetWindowRect(owner.Handle, out normWr) ? (normWr.Right - normWr.Left) : owner.Width;
                        int maxTitleX = Math.Max(Sc(24), normW - Sc(128));
                        int anchorOffsetX = Math.Max(Sc(24), Math.Min(maxTitleX, (int)Math.Round(normW * relX)));
                        dragStartWinPos = new Point(cur.X - anchorOffsetX, cur.Y - localY);
                        dragDownScreen = cur;
                    }
                    else
                    {
                        RECT wr;
                        if (GetWindowRect(owner.Handle, out wr))
                            dragStartWinPos = new Point(wr.Left, wr.Top);
                        else
                            dragStartWinPos = owner.Location;
                    }

                    pendingWinPos = new Point(
                        dragStartWinPos.X + (cur.X - dragDownScreen.X),
                        dragStartWinPos.Y + (cur.Y - dragDownScreen.Y));
                    FlushDragPosition();
                    if (!dragFlushTimer.Enabled) dragFlushTimer.Start();
                    return;
                }

                pendingWinPos = new Point(
                    dragStartWinPos.X + (cur.X - dragDownScreen.X),
                    dragStartWinPos.Y + (cur.Y - dragDownScreen.Y));

                if (forceFlush || (dragClock.Elapsed.TotalMilliseconds - lastDragApplyMs) >= DragMinStepMs)
                    FlushDragPosition();
            }

            void FlushDragPosition()
            {
                if (!isDraggingWindow || owner == null || owner.IsDisposed || !owner.IsHandleCreated) return;
                if (pendingWinPos == lastAppliedWinPos) return;
                lastAppliedWinPos = pendingWinPos;
                lastDragApplyMs = dragClock.Elapsed.TotalMilliseconds;
                SetWindowPos(owner.Handle, IntPtr.Zero, pendingWinPos.X, pendingWinPos.Y, 0, 0,
                    SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }

            void EndWindowDrag(bool allowTopSnap)
            {
                bool wasDragging = isDraggingWindow;
                if (wasDragging)
                    FlushDragPosition();

                dragArmed = false;
                isDraggingWindow = false;
                if (dragFlushTimer.Enabled) dragFlushTimer.Stop();
                if (Capture) Capture = false;

                MainForm mf = owner as MainForm;
                if (mf != null) mf.SetWindowDragState(false, mf.nativeSizeMoveActive);

                if (allowTopSnap && wasDragging && owner != null && !owner.IsDisposed && owner.WindowState == FormWindowState.Normal)
                {
                    POINT cur;
                    if (GetCursorPos(out cur))
                    {
                        Rectangle wa = Screen.FromPoint(new Point(cur.x, cur.y)).WorkingArea;
                        if (cur.y <= wa.Top + 3)
                            owner.WindowState = FormWindowState.Maximized;
                    }
                }
            }

            public void SetDragSuspended(bool suspended)
            {
                if (dragSuspended == suspended) return;
                dragSuspended = suspended;
                if (suspended)
                {
                    if (garlandTimer.Enabled) garlandTimer.Stop();
                }
                else
                {
                    bool ny = Theme.Current != null && Theme.Current.IsNewYear;
                    if (ny && !IsDisposed && owner != null && !owner.IsDisposed && owner.Visible && owner.WindowState != FormWindowState.Minimized)
                    {
                        garlandTimer.Interval = bulbSparks.Count > 0 ? 16 : 33;
                        if (!garlandTimer.Enabled) garlandTimer.Start();
                    }
                }
            }

            public void SyncFestiveState(bool resetPopped)
            {
                if (resetPopped)
                {
                    Array.Clear(poppedBulbs, 0, poppedBulbs.Length);
                    bulbSparks.Clear();
                    hoverBulbIdx = -1;
                    Cursor = Cursors.Default;
                }
                bool ny = Theme.Current != null && Theme.Current.IsNewYear;
                int desiredH = ny ? Sc(38) : Sc(34);
                if (Height != desiredH) Height = desiredH;

                bool canRun = ny && !dragSuspended && !IsDisposed && owner != null && !owner.IsDisposed && owner.Visible && owner.WindowState != FormWindowState.Minimized;
                if (canRun)
                {
                    RebuildGarlandLayout();
                    garlandTimer.Interval = bulbSparks.Count > 0 ? 16 : 33;
                    if (!garlandTimer.Enabled) garlandTimer.Start();
                }
                else
                {
                    if (garlandTimer.Enabled) garlandTimer.Stop();
                }
                Invalidate();
            }

            void StepGarland()
            {
                bool ny = Theme.Current != null && Theme.Current.IsNewYear;
                if (!ny || dragSuspended || IsDisposed || !Visible || owner == null || owner.IsDisposed || !owner.Visible || owner.WindowState == FormWindowState.Minimized)
                {
                    garlandTimer.Stop();
                    return;
                }

                twinklePhase = (twinklePhase + 0.09) % (Math.PI * 200.0);
                float dt = garlandTimer.Interval / 1000f;
                for (int i = bulbSparks.Count - 1; i >= 0; i--)
                {
                    BulbSpark sp = bulbSparks[i];
                    sp.Life -= dt;
                    if (sp.Life <= 0f)
                    {
                        bulbSparks.RemoveAt(i);
                        continue;
                    }
                    sp.X += sp.Vx * (dt * 60f);
                    sp.Y += sp.Vy * (dt * 60f);
                    sp.Vy += 0.14f * (dt * 60f);
                    sp.Vx *= 0.96f;
                    bulbSparks[i] = sp;
                }
                int desiredInterval = bulbSparks.Count > 0 ? 16 : 33;
                if (garlandTimer.Interval != desiredInterval)
                    garlandTimer.Interval = desiredInterval;
                Invalidate();
            }

            void RebuildGarlandLayout()
            {
                int w = ClientSize.Width;
                if (w < 100 || Theme.Current == null || !Theme.Current.IsNewYear)
                {
                    activeBulbs.Clear();
                    garlandArchCount = 0;
                    lastGarlandWidth = w;
                    return;
                }

                int iconSz = Math.Max(14, Sc(20));
                int iconX = Sc(12);
                int titleX = iconX + iconSz + Sc(8);
                int titleW = Sc(104);
                try
                {
                    titleW = TextRenderer.MeasureText("Zapret Manager", titleFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                }
                catch { }

                Rectangle rMin = GetButtonRect(0);
                float startX = Math.Max(Sc(164), titleX + titleW + Sc(20));
                int endX = rMin.Left - Sc(18);
                lastGarlandWidth = w;
                lastGarlandStartX = startX;
                lastGarlandEndX = endX;

                activeBulbs.Clear();
                float span = endX - startX;
                if (span < Sc(120))
                {
                    garlandArchCount = 0;
                    return;
                }

                int arches = Math.Max(2, (int)Math.Round(span / Sc(96)));
                float archW = span / arches;
                garlandStartX = startX;
                garlandArchW = archW;
                garlandArchCount = arches;

                float topY = Sc(3);
                float dip = Sc(9);
                float r = Math.Max(4.2f, Sc(5));

                for (int a = 0; a < arches; a++)
                {
                    float ax0 = startX + a * archW;
                    foreach (float u in new[] { 0.28f, 0.72f })
                    {
                        if (activeBulbs.Count >= poppedBulbs.Length) break;
                        float bx = ax0 + u * archW;
                        float cordY = topY + dip * (float)Math.Sin(Math.PI * u);
                        float bulbCy = cordY + Sc(4) + r * 1.15f;
                        activeBulbs.Add(new GarlandBulb
                        {
                            X = bx,
                            CordY = cordY,
                            BulbCenterY = bulbCy,
                            Radius = r,
                            ColorIdx = activeBulbs.Count % GarlandColors.Length
                        });
                    }
                }
            }

            int HitGarlandBulb(Point pt)
            {
                if (Theme.Current == null || !Theme.Current.IsNewYear || pt.Y < Sc(6)) return -1;
                if (lastGarlandWidth != ClientSize.Width)
                    RebuildGarlandLayout();

                float hitPad = Sc(5);
                for (int i = 0; i < activeBulbs.Count; i++)
                {
                    if (i < poppedBulbs.Length && poppedBulbs[i]) continue;
                    GarlandBulb b = activeBulbs[i];
                    float dx = pt.X - b.X;
                    float dy = pt.Y - b.BulbCenterY;
                    float rr = b.Radius + hitPad;
                    if (dx * dx + dy * dy <= rr * rr)
                        return i;
                }
                return -1;
            }

            public bool PopBulb(int idx)
            {
                if (Theme.Current == null || !Theme.Current.IsNewYear) return false;
                if (lastGarlandWidth != ClientSize.Width || activeBulbs.Count == 0)
                    RebuildGarlandLayout();
                if (idx < 0 || idx >= activeBulbs.Count || idx >= poppedBulbs.Length || poppedBulbs[idx])
                    return false;

                poppedBulbs[idx] = true;
                if (hoverBulbIdx == idx)
                {
                    hoverBulbIdx = -1;
                    Cursor = Cursors.Default;
                }

                GarlandBulb b = activeBulbs[idx];
                Color col = GarlandColors[b.ColorIdx];
                for (int i = 0; i < 14; i++)
                {
                    double ang = (Math.PI * 2.0 * i / 14.0) + (rng.NextDouble() - 0.5) * 0.4;
                    float spd = (float)(1.3 + rng.NextDouble() * 3.1);
                    float maxLife = (float)(0.26 + rng.NextDouble() * 0.22);
                    bulbSparks.Add(new BulbSpark
                    {
                        X = b.X,
                        Y = b.BulbCenterY,
                        Vx = (float)Math.Cos(ang) * spd,
                        Vy = (float)Math.Sin(ang) * spd - 0.6f,
                        Radius = (float)(1.2 + rng.NextDouble() * 1.6),
                        Life = maxLife,
                        MaxLife = maxLife,
                        Color = (i % 3 == 0) ? Color.White : col
                    });
                }

                CatSoundPlayer.PlayBubblePop();
                garlandTimer.Interval = 16;
                if (!garlandTimer.Enabled) garlandTimer.Start();
                Invalidate();
                return true;
            }

            void DrawGarland(Graphics g)
            {
                if (lastGarlandWidth != ClientSize.Width || activeBulbs.Count == 0)
                    RebuildGarlandLayout();
                if (garlandArchCount <= 0 || activeBulbs.Count == 0) return;

                float topY = Sc(3);
                float dip = Sc(9);
                float needleLen = Math.Max(3f, Sc(4));

                using (Pen pineDark = new Pen(Color.FromArgb(26, 86, 52), Math.Max(1.1f, Sc(1))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (Pen pineLight = new Pen(Color.FromArgb(40, 124, 72), Math.Max(1.0f, Sc(1))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (Pen cordPen = new Pen(Color.FromArgb(56, 72, 92), Math.Max(1.2f, Sc(1))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    for (int a = 0; a < garlandArchCount; a++)
                    {
                        float ax0 = garlandStartX + a * garlandArchW;
                        const int steps = 10;
                        PointF[] pts = new PointF[steps + 1];
                        for (int s = 0; s <= steps; s++)
                        {
                            float u = (float)s / steps;
                            pts[s] = new PointF(ax0 + u * garlandArchW, topY + dip * (float)Math.Sin(Math.PI * u));
                        }
                        for (int s = 1; s < steps; s++)
                        {
                            PointF p0 = pts[s];
                            Pen np = (s % 2 == 0) ? pineLight : pineDark;
                            g.DrawLine(np, p0.X, p0.Y, p0.X - needleLen * 0.7f, p0.Y - needleLen * 0.6f);
                            g.DrawLine(np, p0.X, p0.Y, p0.X + needleLen * 0.6f, p0.Y + needleLen * 0.65f);
                        }
                        g.DrawCurve(cordPen, pts, 0.55f);
                    }
                }

                float sockW = Math.Max(3.5f, Sc(4));
                float sockH = Math.Max(3.2f, Sc(4));
                using (SolidBrush sockBr = new SolidBrush(Color.FromArgb(184, 152, 92)))
                using (Pen deadWirePen = new Pen(Color.FromArgb(135, 118, 128, 142), 1.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (SolidBrush shardBr = new SolidBrush(Color.FromArgb(115, 148, 163, 184)))
                {
                    for (int i = 0; i < activeBulbs.Count; i++)
                    {
                        GarlandBulb b = activeBulbs[i];
                        g.FillRectangle(sockBr, b.X - sockW * 0.5f, b.CordY - 0.5f, sockW, sockH);

                        if (i < poppedBulbs.Length && poppedBulbs[i])
                        {
                            float topShardY = b.CordY + sockH - 0.5f;
                            g.DrawLine(deadWirePen, b.X - 1.1f, topShardY, b.X - 2.0f, topShardY + Sc(3));
                            g.DrawLine(deadWirePen, b.X + 1.0f, topShardY, b.X + 2.1f, topShardY + Sc(3));
                            g.FillPolygon(shardBr, new[]
                            {
                                new PointF(b.X - sockW * 0.45f, topShardY),
                                new PointF(b.X - sockW * 0.65f, topShardY + Sc(2)),
                                new PointF(b.X - 0.4f, topShardY + Sc(1))
                            });
                            g.FillPolygon(shardBr, new[]
                            {
                                new PointF(b.X + sockW * 0.45f, topShardY),
                                new PointF(b.X + sockW * 0.65f, topShardY + Sc(2)),
                                new PointF(b.X + 0.5f, topShardY + Sc(1))
                            });
                            continue;
                        }

                        Color col = GarlandColors[b.ColorIdx];
                        float tw = (i == hoverBulbIdx) ? 1.0f : (0.72f + 0.28f * (float)Math.Sin(twinklePhase + i * 1.15));

                        float outerR = b.Radius * (i == hoverBulbIdx ? 2.15f : 1.75f);
                        float innerR = b.Radius * 1.25f;
                        using (SolidBrush halo1 = new SolidBrush(Color.FromArgb((int)(46 * tw), col)))
                            g.FillEllipse(halo1, b.X - outerR, b.BulbCenterY - outerR, outerR * 2f, outerR * 2f);
                        using (SolidBrush halo2 = new SolidBrush(Color.FromArgb((int)(92 * tw), col)))
                            g.FillEllipse(halo2, b.X - innerR, b.BulbCenterY - innerR, innerR * 2f, innerR * 2f);

                        float bw = b.Radius * 1.68f;
                        float bh = b.Radius * 2.10f;
                        RectangleF bulbRect = new RectangleF(b.X - bw * 0.5f, b.BulbCenterY - bh * 0.5f, bw, bh);
                        Color fillCol = UiAnim.LerpColor(col, Color.White, 0.20f * tw);
                        Color rimCol = UiAnim.LerpColor(col, Color.White, 0.46f);
                        using (SolidBrush bb = new SolidBrush(Color.FromArgb(245, fillCol)))
                        using (Pen bp = new Pen(rimCol, 0.9f))
                        {
                            g.FillEllipse(bb, bulbRect);
                            g.DrawEllipse(bp, bulbRect);
                        }

                        float spSize = Math.Max(1.6f, b.Radius * 0.42f);
                        using (SolidBrush sp = new SolidBrush(Color.FromArgb(215, Color.White)))
                            g.FillEllipse(sp, bulbRect.X + bw * 0.24f, bulbRect.Y + bh * 0.22f, spSize, spSize * 1.25f);
                    }
                }

                for (int i = 0; i < bulbSparks.Count; i++)
                {
                    BulbSpark sp = bulbSparks[i];
                    float t = Math.Max(0f, Math.Min(1f, sp.Life / Math.Max(0.01f, sp.MaxLife)));
                    int alpha = (int)(240f * t * t);
                    if (alpha <= 2) continue;
                    float sr = Math.Max(0.6f, sp.Radius * (0.4f + 0.6f * t));
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(alpha, sp.Color)))
                        g.FillEllipse(sb, sp.X - sr, sp.Y - sr, sr * 2f, sr * 2f);
                }
            }

            Rectangle GetButtonRect(int idx)
            {
                int bw = Sc(32);
                int bh = Sc(24);
                int gap = Sc(4);
                int padR = Sc(8);
                int y = Math.Max(0, (ClientSize.Height - bh) / 2);
                int xClose = ClientSize.Width - padR - bw;
                int xMax = xClose - gap - bw;
                int xMin = xMax - gap - bw;
                if (idx == 0) return new Rectangle(xMin, y, bw, bh);
                if (idx == 1) return new Rectangle(xMax, y, bw, bh);
                return new Rectangle(xClose, y, bw, bh);
            }

            int HitButton(Point pt)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (GetButtonRect(i).Contains(pt))
                        return i;
                }
                return -1;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_NCHITTEST)
                {
                    if (owner != null && owner.WindowState != FormWindowState.Maximized)
                    {
                        Point pt = PointToClient(new Point(
                            (int)(short)(m.LParam.ToInt64() & 0xFFFF),
                            (int)(short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
                        int grip = Math.Max(4, Sc(6));
                        if ((pt.Y <= grip || pt.X <= grip || pt.X >= ClientSize.Width - grip)
                            && HitButton(pt) < 0 && HitGarlandBulb(pt) < 0)
                        {
                            m.Result = (IntPtr)HTTRANSPARENT;
                            return;
                        }
                    }
                    base.WndProc(ref m);
                    return;
                }
                base.WndProc(ref m);
                if (m.Msg == WM_CAPTURECHANGED && !suppressCaptureLoss && (dragArmed || isDraggingWindow))
                    EndWindowDrag(allowTopSnap: false);
            }

            static GraphicsPath RoundedRect(Rectangle r, float radius)
            {
                GraphicsPath gp = new GraphicsPath();
                float d = Math.Max(1f, radius * 2f);
                gp.AddArc(r.X, r.Y, d, d, 180, 90);
                gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                gp.CloseFigure();
                return gp;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(p.BgMain);

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 4 || h <= 4) return;

                int iconSz = Math.Max(16, Sc(p.IsNewYear ? 24 : 18));
                int curArgb = p.Accent.ToArgb();
                bool curHat = p.IsNewYear;
                if (cachedBrandBmp == null || cachedBrandSize != iconSz || cachedBrandAccent != curArgb || cachedBrandHat != curHat)
                {
                    if (cachedBrandBmp != null) cachedBrandBmp.Dispose();
                    cachedBrandBmp = AppIcons.GetBrandBitmap(iconSz);
                    cachedBrandSize = iconSz;
                    cachedBrandAccent = curArgb;
                    cachedBrandHat = curHat;
                }

                int iconX = Sc(12);
                int iconY = Math.Max(0, (h - iconSz) / 2);
                if (cachedBrandBmp != null)
                    g.DrawImage(cachedBrandBmp, iconX, iconY, iconSz, iconSz);

                Rectangle rMin = GetButtonRect(0);
                int titleX = iconX + iconSz + Sc(8);
                int maxTitleW = Math.Max(40, rMin.Left - titleX - Sc(10));
                TextRenderer.DrawText(g, "Zapret Manager", titleFont,
                    new Rectangle(titleX, 0, maxTitleW, h),
                    p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                if (p.IsNewYear)
                    DrawGarland(g);

                float dpiF = Theme.GetDpiFactor(this);
                float strokeW = Math.Max(1.4f, 1.55f * dpiF);
                float rad = Math.Max(4f, Sc(6));

                for (int i = 0; i < 3; i++)
                {
                    Rectangle r = GetButtonRect(i);
                    bool hov = hoverIdx == i;
                    bool prs = pressedIdx == i;

                    if (hov || prs)
                    {
                        Color pillCol = i == 2
                            ? (prs ? Color.FromArgb(185, 28, 28) : Color.FromArgb(220, 38, 38))
                            : (prs ? p.BgSelected : p.BgHover);
                        using (GraphicsPath rp = RoundedRect(r, rad))
                        using (SolidBrush br = new SolidBrush(pillCol))
                            g.FillPath(br, rp);
                    }

                    Color glyphCol = i == 2 && (hov || prs)
                        ? Color.White
                        : (hov ? p.TextPrimary : p.TextSecondary);

                    using (Pen pen = new Pen(glyphCol, strokeW)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round
                    })
                    {
                        float cx = r.X + r.Width / 2f;
                        float cy = r.Y + r.Height / 2f;
                        if (i == 0)
                        {
                            float half = Sc(5);
                            g.DrawLine(pen, cx - half, cy + 0.5f, cx + half, cy + 0.5f);
                        }
                        else if (i == 1)
                        {
                            if (owner != null && owner.WindowState == FormWindowState.Maximized)
                            {
                                float sq = Sc(7);
                                float off = Math.Max(2f, Sc(2));
                                float x0 = cx - sq / 2f - off / 2f;
                                float y0 = cy - sq / 2f + off / 2f;
                                g.DrawRectangle(pen, x0, y0, sq, sq);
                                g.DrawLines(pen, new[]
                                {
                                    new PointF(x0 + off, y0),
                                    new PointF(x0 + off, y0 - off),
                                    new PointF(x0 + off + sq, y0 - off),
                                    new PointF(x0 + off + sq, y0 - off + sq),
                                    new PointF(x0 + sq, y0 - off + sq)
                                });
                            }
                            else
                            {
                                float sz = Sc(9);
                                Rectangle box = new Rectangle(
                                    (int)Math.Round(cx - sz / 2f),
                                    (int)Math.Round(cy - sz / 2f),
                                    (int)Math.Round(sz),
                                    (int)Math.Round(sz));
                                using (GraphicsPath gp = RoundedRect(box, Math.Max(1.5f, 2.2f * dpiF)))
                                    g.DrawPath(pen, gp);
                            }
                        }
                        else
                        {
                            float arm = Math.Max(3.5f, Sc(4));
                            g.DrawLine(pen, cx - arm, cy - arm, cx + arm, cy + arm);
                            g.DrawLine(pen, cx + arm, cy - arm, cx - arm, cy + arm);
                        }
                    }
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (garlandTimer != null)
                    {
                        garlandTimer.Stop();
                        garlandTimer.Dispose();
                    }
                    if (dragFlushTimer != null)
                    {
                        dragFlushTimer.Stop();
                        dragFlushTimer.Dispose();
                    }
                    titleFont.Dispose();
                    if (cachedBrandBmp != null)
                    {
                        cachedBrandBmp.Dispose();
                        cachedBrandBmp = null;
                    }
                }
                base.Dispose(disposing);
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= WS_MINIMIZEBOX | WS_MAXIMIZEBOX;
                cp.ClassStyle |= CS_DBLCLKS;
                return cp;
            }
        }

        void SetWindowDragState(bool customDrag, bool nativeSizeMove)
        {
            bool wasActive = IsWindowDragActive;
            customTitleDragActive = customDrag;
            nativeSizeMoveActive = nativeSizeMove;
            bool nowActive = IsWindowDragActive;
            if (wasActive == nowActive) return;

            UiAnim.IsWindowDragging = nowActive;
            if (nowActive)
            {
                CancelActivePageScroll();
                if (updateDropdown != null) CloseUpdateDropdown(immediate: true);
                if (presetDropdown != null) ClosePresetDropdown(immediate: true);
                if (presetTooltipPopup != null) ClosePresetTooltip();
                CloseHeaderPillTooltip();
                CloseProbeDetailPopup();
                CloseCompareDetailPopup();
                CloseBypassStrategyPopup();

                particles.SetDragSuspended(true);
                if (particleOverlay != null && !particleOverlay.IsDisposed) particleOverlay.SetDragSuspended(true);
                if (catOverlay != null && !catOverlay.IsDisposed) catOverlay.SetDragSuspended(true);
                if (titleBar != null && !titleBar.IsDisposed) titleBar.SetDragSuspended(true);
                if (toasts != null) toasts.SetDragSuspended(true);
            }
            else
            {
                particles.SetDragSuspended(false);
                if (particleOverlay != null && !particleOverlay.IsDisposed) particleOverlay.SetDragSuspended(false);
                if (catOverlay != null && !catOverlay.IsDisposed) catOverlay.SetDragSuspended(false);
                if (titleBar != null && !titleBar.IsDisposed) titleBar.SetDragSuspended(false);
                if (toasts != null) toasts.SetDragSuspended(false);
                FlushLog();
                if (pingAnimTimer != null && pingAnimTimer.Enabled) StepPingAnimations();
            }
        }

        void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            if (hwnd == IntPtr.Zero) return;
            IntPtr hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (hMon != IntPtr.Zero && hMon != cachedMinMaxMonitor)
            {
                MONITORINFO mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (GetMonitorInfo(hMon, ref mi))
                {
                    cachedMinMaxMonitor = hMon;
                    cachedWorkRect = mi.rcWork;
                    cachedMonRect = mi.rcMonitor;
                }
            }
            if (cachedMinMaxMonitor == IntPtr.Zero) return;

            int waW = Math.Max(640, cachedWorkRect.Right - cachedWorkRect.Left);
            int waH = Math.Max(480, cachedWorkRect.Bottom - cachedWorkRect.Top);
            MINMAXINFO mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.ptMaxPosition.x = Math.Abs(cachedWorkRect.Left - cachedMonRect.Left);
            mmi.ptMaxPosition.y = Math.Abs(cachedWorkRect.Top - cachedMonRect.Top);
            mmi.ptMaxSize.x = waW;
            mmi.ptMaxSize.y = waH;
            int minW = MinimumSize.Width > 0 ? MinimumSize.Width : S(BaseMinWidth);
            int minH = MinimumSize.Height > 0 ? MinimumSize.Height : S(BaseMinHeight);
            minW = Math.Min(minW, Math.Max(640, waW - 24));
            minH = Math.Min(minH, Math.Max(480, waH - 24));
            mmi.ptMinTrackSize.x = minW;
            mmi.ptMinTrackSize.y = minH;
            Marshal.StructureToPtr(mmi, lParam, false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DISPLAYCHANGE || m.Msg == WM_SETTINGCHANGE || m.Msg == WM_DPICHANGED)
            {
                cachedMinMaxMonitor = IntPtr.Zero;
            }
            if (m.Msg == WM_GETMINMAXINFO)
            {
                WmGetMinMaxInfo(m.HWnd, m.LParam);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_SIZING && MinimumSize.Width > 0 && MinimumSize.Height > 0)
            {
                RECT rc = Marshal.PtrToStructure<RECT>(m.LParam);
                int edge = m.WParam.ToInt32();
                if (rc.Right - rc.Left < MinimumSize.Width)
                {
                    if (edge == WMSZ_LEFT || edge == WMSZ_TOPLEFT || edge == WMSZ_BOTTOMLEFT)
                        rc.Left = rc.Right - MinimumSize.Width;
                    else
                        rc.Right = rc.Left + MinimumSize.Width;
                }
                if (rc.Bottom - rc.Top < MinimumSize.Height)
                {
                    if (edge == WMSZ_TOP || edge == WMSZ_TOPLEFT || edge == WMSZ_TOPRIGHT)
                        rc.Top = rc.Bottom - MinimumSize.Height;
                    else
                        rc.Bottom = rc.Top + MinimumSize.Height;
                }
                Marshal.StructureToPtr(rc, m.LParam, true);
                m.Result = (IntPtr)1;
                return;
            }
            if (m.Msg == WM_ENTERSIZEMOVE)
            {
                SetWindowDragState(customTitleDragActive, true);
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == WM_EXITSIZEMOVE)
            {
                base.WndProc(ref m);
                SetWindowDragState(customTitleDragActive, false);
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if ((int)m.Result == HTCLIENT && WindowState != FormWindowState.Maximized)
                {
                    Point pt = PointToClient(new Point(
                        (int)(short)(m.LParam.ToInt64() & 0xFFFF),
                        (int)(short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
                    int grip = Math.Max(4, S(6));
                    bool left = pt.X <= grip;
                    bool right = pt.X >= ClientSize.Width - grip;
                    bool top = pt.Y <= grip;
                    bool bottom = pt.Y >= ClientSize.Height - grip;
                    if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                    else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                    else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                    else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                    else if (left) m.Result = (IntPtr)HTLEFT;
                    else if (right) m.Result = (IntPtr)HTRIGHT;
                    else if (top) m.Result = (IntPtr)HTTOP;
                    else if (bottom) m.Result = (IntPtr)HTBOTTOM;
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (WindowState != FormWindowState.Maximized && ClientSize.Width > 2 && ClientSize.Height > 2)
            {
                using (Pen pen = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData >= (Keys.Control | Keys.D1) && keyData <= (Keys.Control | Keys.D9))
            {
                int pageIdx = (int)(keyData - (Keys.Control | Keys.D1));
                if (pageIdx >= 0 && pageIdx < navEntries.Count)
                {
                    SwitchPage(pageIdx);
                    return true;
                }
            }
            if (keyData == (Keys.Control | Keys.F))
            {
                TextBox target = currentPageIndex == 0 ? txtStrategySearch
                               : currentPageIndex == 2 ? txtListsSearch
                               : currentPageIndex == 6 ? txtLogSearch
                               : currentPageIndex == 7 ? txtHelpSearch
                               : null;
                if (target != null && !target.IsDisposed && target.Visible)
                {
                    target.Focus();
                    target.SelectAll();
                    return true;
                }
            }
            if (keyData == Keys.F5)
            {
                StartProbe();
                return true;
            }
            if (keyData == (Keys.Control | Keys.S))
            {
                if (currentPageIndex == 0 && btnParamsApplyAll != null && btnParamsApplyAll.Enabled)
                {
                    btnParamsApplyAll.PerformClick();
                    return true;
                }
                if (currentPageIndex == 2 && listsRawMode && btnSaveRawList != null && btnSaveRawList.Enabled)
                {
                    btnSaveRawList.PerformClick();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        int S(int px) { return Theme.Scale(this, px); }

        public MainForm(string[] args, StartupBootResult boot = null)
        {
            SuspendLayout();
            startedInTray = Array.IndexOf(args, "--tray") >= 0;
            bootResult = boot;

            Text = "Zapret Manager";
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(2);
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1100, 820);
            MinimumSize = new Size(BaseMinWidth, BaseMinHeight);
            Font = new Font("Segoe UI", 9.2f);
            DoubleBuffered = true;
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            pinDiscordPing = Settings.GetBool("HeaderPinPingDiscord", false);
            pinYouTubePing = Settings.GetBool("HeaderPinPingYouTube", false);

            BuildLayout();
            SizeChanged += delegate
            {
                Padding = WindowState == FormWindowState.Maximized ? Padding.Empty : new Padding(2);
                if (titleBar != null && !titleBar.IsDisposed) titleBar.SyncFestiveState(resetPopped: false);
                Invalidate();
            };
            Move += delegate
            {
                if (IsWindowDragActive) return;
                if (updateDropdown != null) CloseUpdateDropdown(immediate: true);
                if (presetDropdown != null) ClosePresetDropdown(immediate: true);
                if (presetTooltipPopup != null) ClosePresetTooltip();
                CloseHeaderPillTooltip();
            };
            Resize += delegate
            {
                CancelActivePageScroll();
                CloseUpdateDropdown(immediate: true);
                ClosePresetDropdown(immediate: true);
                ClosePresetTooltip();
                CloseHeaderPillTooltip();
            };
            toasts = new ToastManager(this, bottomOffset: 14);
            BuildPages();
            RegisterNavPages();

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
            trayStatusHeader = new ToolStripMenuItem("○ Обход выключен")
            {
                Enabled = false,
                Font = new Font("Segoe UI Semibold", 9f)
            };
            trayPingHeader = new ToolStripMenuItem("Discord: …  •  YouTube: …")
            {
                Enabled = false,
                Visible = false
            };
            trayToggle = new ToolStripMenuItem("Запустить обход", null, delegate { TrayToggle(); });
            trayService = new ToolStripMenuItem("Служба: …", null, delegate { TrayService(); });
            trayTopStrategies = new ToolStripMenuItem("Топ-5 стратегий");
            trayTopStrategies.DropDownOpening += delegate { RebuildTrayStrategiesMenu(trayTopStrategies, 5); };
            trayStrategies = new ToolStripMenuItem("Все стратегии");
            trayStrategies.DropDownOpening += delegate { RebuildTrayStrategiesMenu(trayStrategies, 0); };

            trayMenu.Opening += delegate { UpdateTrayHeader(); };
            trayMenu.Items.Add(trayStatusHeader);
            trayMenu.Items.Add(trayPingHeader);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(new ToolStripMenuItem("Открыть окно", null, delegate { ShowFromTray(); }));
            trayMenu.Items.Add(trayToggle);
            trayMenu.Items.Add(trayTopStrategies);
            trayMenu.Items.Add(trayStrategies);
            trayMenu.Items.Add(trayService);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(new ToolStripMenuItem("Проверить пинг сервисов", null, delegate { StartProbe(); }));
            trayMenu.Items.Add(new ToolStripMenuItem("Настроить DNS…", null, delegate { ShowFromTray(); ShowDnsPickerDialog(); }));
            trayMenu.Items.Add(new ToolStripMenuItem("Перезапустить Discord", null, delegate { RunTask(ProfileManager.RestartDiscord, "Перезапуск Discord"); }));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(new ToolStripMenuItem("Выход", null, delegate { forceClose = true; Close(); }));
            tray.ContextMenuStrip = trayMenu;

            logTimer = new System.Windows.Forms.Timer { Interval = 80 };
            logTimer.Tick += delegate { FlushLog(); };
            logTimer.Start();
            Log.Message += delegate(string t, LogKind k) { AppendLog(t, k); };

            probeAutoTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
            probeAutoTimer.Tick += delegate { if (chkProbeAuto != null && chkProbeAuto.Checked) StartProbe(); };
            probeAutoTimer.Start();

            statusTimer = new System.Windows.Forms.Timer { Interval = 3000 };
            statusTimer.Tick += delegate { if (!IsWindowDragActive) RefreshStatus(); };
            statusTimer.Start();

            livePingTimer = new System.Windows.Forms.Timer { Interval = 25000 };
            livePingTimer.Tick += delegate { TickLivePing(); };
            UpdateLivePingSchedule();

            outageTimer = new System.Windows.Forms.Timer { Interval = 10 * 60 * 1000 };
            outageTimer.Tick += delegate { RefreshOutageStatusAsync(TimeSpan.FromMinutes(9)); };
            outageTimer.Start();

            pingAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
            pingAnimTimer.Tick += delegate { StepPingAnimations(); };

            HandleCreated += delegate { Theme.ApplyTitleBar(this, Theme.Current); };
            Load += OnFormLoad;
            FormClosing += OnFormClosing;
            Resize += delegate { if (particleOverlay != null) particleOverlay.SyncVisibility(); };
            DpiChanged += delegate { ApplyDpiLayoutAdjustments(); };

            ApplyTheme();
            bool willShowOnboarding = !startedInTray && !Settings.GetBool("OnboardingV2Completed", false);
            SwitchPage((Zapret.HasActiveVersion || willShowOnboarding) ? 0 : 3);

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
        }

        void ApplyDpiLayoutAdjustments()
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int minW = Math.Min(S(BaseMinWidth), Math.Max(640, wa.Width - 24));
            int minH = Math.Min(S(BaseMinHeight), Math.Max(480, wa.Height - 24));
            MinimumSize = new Size(minW, minH);
            int targetW = Math.Max(minW, Math.Min(Width, wa.Width - 16));
            int targetH = Math.Max(minH, Math.Min(Height, wa.Height - 16));
            if (Width != targetW || Height != targetH)
                Size = new Size(targetW, targetH);

            if (listStrategies != null && !listStrategies.IsDisposed)
            {
                listStrategies.ItemHeight = S(25);
                if (pnlStratCols != null && !pnlStratCols.IsDisposed) pnlStratCols.Invalidate();
                listStrategies.Invalidate();
            }

            if (sidebarSpacer != null && !sidebarSpacer.IsDisposed)
                sidebarSpacer.Width = S(SidebarWidth);
            sidebarTargetW = S(sidebarExpanded ? SidebarExpandedWidth : SidebarWidth);
            sidebarCurrentW = sidebarTargetW;
            ApplySidebarCurrentWidth();

            PositionHeaderPills();
            UpdateProbeAreaLayout();
            if (titleBar != null && !titleBar.IsDisposed)
                titleBar.SyncFestiveState(resetPopped: false);
        }

        void OnFormLoad(object sender, EventArgs e)
        {
            SuspendLayout();
            try
            {
                ApplyDpiLayoutAdjustments();
                LoadAllUiState(isInitialLoad: true);
                if (bootResult != null && bootResult.PreloadedStatus != null)
                    UpdateStatusUi(bootResult.PreloadedStatus);
            }
            finally
            {
                ResumeLayout(true);
                PerformLayout();
            }
            if (pageBypass != null && !pageBypass.IsDisposed)
                pageBypass.AutoScroll = false;
            if (sidebarNavPanel != null && currentPageIndex >= 0 && currentPageIndex < navEntries.Count)
            {
                Control activeBtn = navEntries[currentPageIndex].Button;
                float exactY = activeBtn.Top + (activeBtn.Height - 24f * Theme.GetDpiFactor(this)) / 2f;
                navIndicatorY = exactY;
                navIndicatorTargetY = exactY;
                navAnimTimer.Stop();
                navAnimClock.Stop();
            }
            Theme.ApplyTitleBar(this, Theme.Current);
            Theme.ApplyNativeScrollbars(this, Theme.Current);
            if (bootResult == null || bootResult.PreloadedStatus == null)
                RefreshStatus();
            if (particleOverlay != null) particleOverlay.SyncVisibility();
            Log.Write("Zapret Manager запущен (активная версия: " + Zapret.LocalVersion + ").", LogKind.Info);

            Task.Run(async delegate
            {
                await Task.Delay(7000).ConfigureAwait(false);
                SelfUpdater.CleanupPendingUpdateBackups();
            });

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

            if (bootResult != null && !string.IsNullOrWhiteSpace(bootResult.PreloadedCurrentReleaseNotes))
                currentVersionReleaseNotes = bootResult.PreloadedCurrentReleaseNotes;

            bool needOnboarding = !startedInTray && !Settings.GetBool("OnboardingV2Completed", false);

            if (bootResult != null && bootResult.PreloadedConflicts != null)
            {
                ApplyConflictsResult(bootResult.PreloadedConflicts, showToast: !startedInTray && !needOnboarding);
            }
            else if (!startedInTray && !needOnboarding)
            {
                System.Windows.Forms.Timer tc = new System.Windows.Forms.Timer { Interval = 2200 };
                tc.Tick += delegate { tc.Stop(); tc.Dispose(); ScanConflictsAsync(showToast: true); };
                tc.Start();
            }

            if (!startedInTray)
            {
                Shown += delegate
                {
                    if (initialShownHandled || IsDisposed) return;
                    initialShownHandled = true;
                    if (Visible && IsHandleCreated)
                        RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, RDW_UPDATENOW | RDW_ALLCHILDREN);
                    BeginUi(CompleteDeferredInitialLoad);
                    if (needOnboarding)
                    {
                        BeginUi(delegate
                        {
                            if (!IsDisposed && Visible)
                                ShowOnboardingOverlay(autoRun: true);
                        });
                    }
                    else
                    {
                        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1500 };
                        t.Tick += delegate { t.Stop(); t.Dispose(); StartProbe(); };
                        t.Start();
                    }
                };
            }
            else
            {
                BeginUi(CompleteDeferredInitialLoad);
            }

            if (WhatsNewDialog.HasUnseen())
                StartUpdateBadgeAnimation();

            if (bootResult != null && bootResult.SelfUpdateChecked)
            {
                if (bootResult.PreloadedSelfUpdate != null)
                {
                    if (needOnboarding || bootResult.SelfUpdateAutoAttemptFailed)
                    {
                        pendingSelfUpdate = bootResult.PreloadedSelfUpdate;
                        SetVersionBadgeState(VersionBadgeState.UpdateAvailable);
                        StartUpdateBadgeAnimation();
                    }
                    else
                    {
                        ProcessFoundSelfUpdate(bootResult.PreloadedSelfUpdate);
                    }
                }
                else
                {
                    SetVersionBadgeState(VersionBadgeState.UpToDate);
                }
            }
            else if (Settings.GetBool("SelfAutoUpdate", true))
            {
                System.Windows.Forms.Timer tUpd = new System.Windows.Forms.Timer { Interval = 1800 };
                tUpd.Tick += delegate { tUpd.Stop(); tUpd.Dispose(); CheckSelfUpdateOnStartupAsync(); };
                tUpd.Start();
            }
        }

        void ShowOnboardingOverlay(bool autoRun)
        {
            if (IsDisposed || onboardingActive) return;
            if (ClientSize.Width < 200 || ClientSize.Height < 200) return;

            onboardingActive = true;
            CloseUpdateDropdown(immediate: true);
            CloseBypassStrategyPopup();
            ClosePresetTooltip();
            CloseHeaderPillTooltip();
            ClosePresetDropdown(immediate: true);
            try
            {
                using (OnboardingOverlay ov = new OnboardingOverlay(this))
                {
                    ov.ShowDialog(this);
                    if (ov.ScannedConflicts != null)
                        ApplyConflictsResult(ov.ScannedConflicts, showToast: false);
                    if (ov.DataDirChanged || ov.PresetsChanged)
                        LoadAllUiState();
                    else
                        RefreshPresetsStrip();
                    if (ov.AutostartChanged && chkAutostart != null && !chkAutostart.IsDisposed)
                    {
                        suppressSettingEvents = true;
                        try { chkAutostart.Checked = Zapret.AutostartEnabled(); }
                        finally { suppressSettingEvents = false; }
                    }
                    RefreshSettingsActiveDirAndWizard();
                    RefreshStatus();
                    if (ov.AppliedPreset != null)
                        Notify("Запущен пресет «" + ov.AppliedPreset.Strategy + "».", ToastKind.Success);
                }
            }
            finally
            {
                onboardingActive = false;
            }

            if (autoRun && !IsDisposed)
            {
                StartProbe();
                if (pendingSelfUpdate != null)
                    ProcessFoundSelfUpdate(pendingSelfUpdate);
            }
        }

        void BuildLayout()
        {
            sidebarTip = new ToolTip { InitialDelay = 250, ReshowDelay = 120, AutoPopDelay = 4000 };
            titleBar = new WindowTitleBar(this);

            int initSideW = S(SidebarWidth);
            sidebarCurrentW = initSideW;
            sidebarTargetW = initSideW;
            sidebarSpacer = new Panel { Dock = DockStyle.Left, Width = initSideW, BackColor = Color.Transparent };

            sidebarPanel = new ParticleHostPanel
            {
                Dock = DockStyle.None,
                Location = new Point(0, 0),
                Width = initSideW,
                Padding = new Padding(0)
            };
            sidebarPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawLine(pen, sidebarPanel.Width - 1, 0, sidebarPanel.Width - 1, sidebarPanel.Height);
            };

            sidebarLeaveCheckTimer = new System.Windows.Forms.Timer { Interval = 60 };
            sidebarLeaveCheckTimer.Tick += delegate
            {
                if (IsDisposed || !sidebarExpanded || sidebarPanel == null || sidebarPanel.IsDisposed || !sidebarPanel.IsHandleCreated)
                {
                    sidebarLeaveCheckTimer.Stop();
                    sidebarLeaveStartTicks = 0;
                    return;
                }
                bool inside = sidebarPanel.RectangleToScreen(sidebarPanel.ClientRectangle).Contains(Control.MousePosition);
                if (inside)
                {
                    sidebarLeaveStartTicks = 0;
                    return;
                }
                long now = Stopwatch.GetTimestamp();
                double sinceOpenMs = (now - sidebarOpenedTicks) * 1000.0 / Stopwatch.Frequency;
                if (sinceOpenMs < SidebarOpenGraceMs) return;

                if (sidebarLeaveStartTicks == 0)
                {
                    sidebarLeaveStartTicks = now;
                    return;
                }
                double outsideMs = (now - sidebarLeaveStartTicks) * 1000.0 / Stopwatch.Frequency;
                if (outsideMs >= SidebarLeaveCollapseMs)
                    SetSidebarExpanded(false);
            };

            sidebarWidthAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
            sidebarWidthAnimTimer.Tick += delegate
            {
                if (IsDisposed || sidebarPanel == null || sidebarPanel.IsDisposed)
                {
                    sidebarWidthAnimTimer.Stop();
                    sidebarWidthClock.Stop();
                    return;
                }
                long now = sidebarWidthClock.ElapsedTicks;
                double dt = (double)(now - sidebarWidthLastTicks) / Stopwatch.Frequency;
                sidebarWidthLastTicks = now;
                if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 60.0;

                float diff = sidebarTargetW - sidebarCurrentW;
                if (Math.Abs(diff) < 0.75f)
                {
                    sidebarCurrentW = sidebarTargetW;
                    sidebarWidthAnimTimer.Stop();
                    sidebarWidthClock.Stop();
                }
                else
                {
                    float k = (float)(1.0 - Math.Exp(-18.0 * dt));
                    sidebarCurrentW += diff * k;
                }

                ApplySidebarCurrentWidth();
            };

            sidebarHeader = new ParticleHostPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(0) };
            btnSidebarToggle = new SidebarToggleButton { Dock = DockStyle.Fill };
            btnSidebarToggle.Click += delegate { SetSidebarExpanded(!sidebarExpanded); };
            if (sidebarTip != null) sidebarTip.SetToolTip(btnSidebarToggle, "Развернуть меню разделов");
            sidebarHeader.Controls.Add(btnSidebarToggle);

            sidebarFooter = new ParticleHostPanel { Dock = DockStyle.Bottom, Height = 68, Padding = new Padding(0) };
            btnSidePower = new AnimatedPowerButton
            {
                Location = new Point(13, 15),
                Size = new Size(38, 38)
            };
            btnSidePower.Click += delegate { ToggleBypassQuick(); };
            sidebarFooter.Controls.Add(btnSidePower);
            Font sideStatFont = new Font("Segoe UI Semibold", 8.7f);
            Font sideSubFont = new Font("Segoe UI", 7.8f);
            sidebarFooter.Paint += delegate(object s, PaintEventArgs e)
            {
                if (sidebarExpandProgress <= 0.25f) return;
                ThemePalette p = Theme.Current;
                float t = Math.Max(0f, Math.Min(1f, (sidebarExpandProgress - 0.25f) / 0.75f));
                int tx = btnSidePower.Right + S(10);
                int tw = sidebarFooter.ClientSize.Width - tx - S(10);
                if (tw <= 16) return;
                Color fg1 = UiAnim.LerpColor(p.BgSidebar, p.TextPrimary, t);
                Color fg2 = UiAnim.LerpColor(p.BgSidebar, p.TextSecondary, t);
                string mainTxt = sideStatusText ?? "";
                string subTxt = (sideDetailText ?? "").Replace("\n", " ");
                TextRenderer.DrawText(e.Graphics, mainTxt, sideStatFont,
                    new Rectangle(tx, btnSidePower.Top + S(2), tw, S(18)), fg1,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (!string.IsNullOrEmpty(subTxt))
                {
                    TextRenderer.DrawText(e.Graphics, subTxt, sideSubFont,
                        new Rectangle(tx, btnSidePower.Top + S(19), tw, S(16)), fg2,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            };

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
                        float dScale = Theme.GetDpiFactor(this);
                        float x = 3f * dScale, w = Math.Max(3f, 3.2f * dScale), h = 24f * dScale, r = 1.5f * dScale;
                        gp.AddArc(x, y, r * 2f, r * 2f, 180, 90);
                        gp.AddArc(x + w - r * 2f, y, r * 2f, r * 2f, 270, 90);
                        gp.AddArc(x + w - r * 2f, y + h - r * 2f, r * 2f, r * 2f, 0, 90);
                        gp.AddArc(x, y + h - r * 2f, r * 2f, r * 2f, 90, 90);
                        gp.CloseFigure();
                        e.Graphics.FillPath(br, gp);
                    }
                }
            };
            navAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
            navAnimTimer.Tick += delegate { StepNavIndicator(); };

            sidebarPanel.Controls.Add(sidebarNavPanel);
            sidebarPanel.Controls.Add(sidebarFooter);
            sidebarPanel.Controls.Add(sidebarHeader);

            Panel rightWrap = new Panel { Dock = DockStyle.Fill };
            rightWrapPanel = rightWrap;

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

            lblPillYouTube = new HeaderPillLabel
            {
                Text = "YouTube",
                Font = new Font("Segoe UI Semibold", 8.6f),
                Size = new Size(116, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            lblPillYouTube.HoverStateChanged += delegate { UpdatePingPills(); PositionHeaderPills(); };
            lblPillYouTube.MouseEnter += delegate { ShowHeaderPillTooltip(lblPillYouTube, isDiscord: false); };
            lblPillYouTube.MouseLeave += delegate { CloseHeaderPillTooltip(); };
            lblPillYouTube.MouseDown += delegate { CloseHeaderPillTooltip(); };
            lblPillYouTube.Click += delegate { ToggleHeaderPillPin(isDiscord: false); PositionHeaderPills(); };

            lblPillDiscord = new HeaderPillLabel
            {
                Text = "Discord",
                Font = new Font("Segoe UI Semibold", 8.6f),
                Size = new Size(116, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            lblPillDiscord.HoverStateChanged += delegate { UpdatePingPills(); PositionHeaderPills(); };
            lblPillDiscord.MouseEnter += delegate { ShowHeaderPillTooltip(lblPillDiscord, isDiscord: true); };
            lblPillDiscord.MouseLeave += delegate { CloseHeaderPillTooltip(); };
            lblPillDiscord.MouseDown += delegate { CloseHeaderPillTooltip(); };
            lblPillDiscord.Click += delegate { ToggleHeaderPillPin(isDiscord: true); PositionHeaderPills(); };

            btnHeaderUpdate = new BaseNetHeaderPanel
            {
                Size = new Size(124, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            btnHeaderUpdate.Paint += OnPaintHeaderUpdatePill;
            btnHeaderUpdate.MouseEnter += delegate { headerUpdateHovered = true; btnHeaderUpdate.Invalidate(); };
            btnHeaderUpdate.MouseLeave += delegate { headerUpdateHovered = false; btnHeaderUpdate.Invalidate(); };
            btnHeaderUpdate.Click += delegate { ToggleUpdateDropdown(); };
            sidebarTip.SetToolTip(btnHeaderUpdate, "Версия программы, список изменений и проверка обновлений");

            lblTransientStatus = RegisterSecondary(new Label
            {
                Text = "",
                Visible = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Segoe UI", 8.2f),
                BackColor = Color.Transparent
            });
            transientStatusTimer = new System.Windows.Forms.Timer { Interval = 5500 };
            transientStatusTimer.Tick += delegate
            {
                transientStatusTimer.Stop();
                if (lblTransientStatus != null && !lblTransientStatus.IsDisposed)
                {
                    lblTransientStatus.Text = "";
                    lblTransientStatus.Visible = false;
                }
            };

            headerPanel.Controls.Add(lblPageTitle);
            headerPanel.Controls.Add(lblPageSubtitle);
            headerPanel.Controls.Add(lblTransientStatus);
            headerPanel.Controls.Add(btnHeaderUpdate);
            headerPanel.Controls.Add(lblPillDiscord);
            headerPanel.Controls.Add(lblPillYouTube);
            headerPanel.Resize += delegate { PositionHeaderPills(); };

            pnlOutageBanner = new ParticleHostPanel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(18, 0, 18, 4),
                Visible = false,
                BackColor = Theme.Current.BgMain
            };
            pnlOutageBannerInner = new BaseNetHeaderPanel { Dock = DockStyle.Fill, Cursor = Cursors.Default };
            pnlOutageBannerInner.Paint += OnPaintOutageBanner;
            pnlOutageBannerInner.MouseMove += OnOutageBannerMouseMove;
            pnlOutageBannerInner.MouseLeave += delegate
            {
                if (outageBannerLinkHovered || outageBannerCloseHovered)
                {
                    outageBannerLinkHovered = false;
                    outageBannerCloseHovered = false;
                    pnlOutageBannerInner.Cursor = Cursors.Default;
                    pnlOutageBannerInner.Invalidate();
                }
            };
            pnlOutageBannerInner.MouseClick += OnOutageBannerMouseClick;
            pnlOutageBanner.Controls.Add(pnlOutageBannerInner);

            contentHost = new ParticleHostPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 14) };
            particleOverlay = new ParticleOverlayForm(this, particles) { OverlayOpacity = 0.54f };

            rightWrap.Controls.Add(contentHost);
            rightWrap.Controls.Add(pnlOutageBanner);
            rightWrap.Controls.Add(headerPanel);
            pageScrollCanvas = new PageScrollCanvas();
            pageScrollCanvas.ScrollCompleted += delegate
            {
                Action post = pendingPostScrollAction;
                pendingPostScrollAction = null;
                if (IsDisposed) return;
                particles.DeferNextFrame(0);
                if (Theme.Current.HasParticles && particleOverlay != null && !particleOverlay.IsDisposed)
                    particleOverlay.ForceRedraw();
                if (post != null) post();
            };
            rightWrap.Controls.Add(pageScrollCanvas);

            sidebarDimOverlay = new SidebarDimScrim();
            sidebarDimOverlay.ScrimClicked += delegate
            {
                if (sidebarExpanded) SetSidebarExpanded(false);
            };

            Panel bodyWrap = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            bodyWrap.Controls.Add(rightWrap);
            bodyWrap.Controls.Add(sidebarSpacer);
            bodyWrap.Controls.Add(sidebarDimOverlay);
            bodyWrap.Controls.Add(sidebarPanel);
            sidebarPanel.Location = new Point(0, 0);
            sidebarPanel.Height = bodyWrap.ClientSize.Height;
            sidebarPanel.BringToFront();
            bodyWrap.Resize += delegate
            {
                if (sidebarSpacer != null && !sidebarSpacer.IsDisposed)
                    sidebarSpacer.Width = S(SidebarWidth);
                if (sidebarExpanded)
                {
                    sidebarExpanded = false;
                    sidebarLeaveCheckTimer.Stop();
                    sidebarWidthAnimTimer.Stop();
                    sidebarWidthClock.Stop();
                    sidebarLeaveStartTicks = 0;
                    sidebarCurrentW = S(SidebarWidth);
                    sidebarTargetW = sidebarCurrentW;
                    if (sidebarTip != null) sidebarTip.Active = true;
                    if (sidebarDimOverlay != null && !sidebarDimOverlay.IsDisposed)
                    {
                        sidebarDimOverlay.DimProgress = 0f;
                        sidebarDimOverlay.Visible = false;
                        sidebarDimOverlay.ClearBackdrop();
                    }
                    ApplySidebarCurrentWidth();
                }
                if (sidebarPanel != null && !sidebarPanel.IsDisposed)
                {
                    sidebarPanel.Height = bodyWrap.ClientSize.Height;
                    sidebarPanel.BringToFront();
                }
            };

            Controls.Add(bodyWrap);
            Controls.Add(titleBar);
        }

        void SetSidebarExpanded(bool expanded)
        {
            if (sidebarExpanded == expanded) return;
            sidebarExpanded = expanded;
            sidebarTargetW = S(expanded ? SidebarExpandedWidth : SidebarWidth);

            if (expanded)
            {
                if (sidebarDimOverlay != null && !sidebarDimOverlay.IsDisposed && rightWrapPanel != null && !rightWrapPanel.IsDisposed)
                {
                    sidebarDimOverlay.Bounds = rightWrapPanel.Bounds;
                    sidebarDimOverlay.CaptureBackdrop(rightWrapPanel);
                    sidebarDimOverlay.DimProgress = 0f;
                    sidebarDimOverlay.Visible = true;
                    sidebarDimOverlay.BringToFront();
                }
                sidebarPanel.BringToFront();
                sidebarOpenedTicks = Stopwatch.GetTimestamp();
                sidebarLeaveStartTicks = 0;
                if (sidebarLeaveCheckTimer != null && !sidebarLeaveCheckTimer.Enabled)
                    sidebarLeaveCheckTimer.Start();
            }
            else
            {
                sidebarLeaveStartTicks = 0;
                if (sidebarLeaveCheckTimer != null)
                    sidebarLeaveCheckTimer.Stop();
            }

            if (!sidebarWidthClock.IsRunning)
            {
                sidebarWidthClock.Restart();
                sidebarWidthLastTicks = 0;
            }
            if (!sidebarWidthAnimTimer.Enabled)
                sidebarWidthAnimTimer.Start();
            if (sidebarTip != null)
                sidebarTip.Active = !expanded;
        }

        void ApplySidebarCurrentWidth()
        {
            if (sidebarPanel == null || sidebarPanel.IsDisposed) return;
            int wMin = S(SidebarWidth);
            int wMax = Math.Max(wMin + 1, S(SidebarExpandedWidth));
            int intW = Math.Max(wMin, Math.Min(wMax, (int)Math.Round(sidebarCurrentW)));
            if (sidebarPanel.Width != intW)
            {
                sidebarPanel.Width = intW;
                sidebarPanel.BringToFront();
            }

            float progress = Math.Max(0f, Math.Min(1f, (sidebarCurrentW - wMin) / Math.Max(1f, wMax - wMin)));
            sidebarExpandProgress = progress;
            if (btnSidebarToggle != null && !btnSidebarToggle.IsDisposed)
            {
                btnSidebarToggle.ExpandProgress = progress;
                btnSidebarToggle.Invalidate();
            }
            for (int i = 0; i < navEntries.Count; i++)
            {
                SidebarNavButton btn = navEntries[i].Button;
                if (btn != null && !btn.IsDisposed)
                {
                    btn.ExpandProgress = progress;
                    btn.Invalidate();
                }
            }
            if (sidebarDimOverlay != null && !sidebarDimOverlay.IsDisposed && sidebarDimOverlay.Visible)
            {
                sidebarDimOverlay.ShadowOffsetX = Math.Max(0, intW - wMin);
                sidebarDimOverlay.DimProgress = progress;
                if (!sidebarExpanded && Math.Abs(sidebarCurrentW - wMin) < 0.8f)
                {
                    sidebarDimOverlay.Visible = false;
                    sidebarDimOverlay.ClearBackdrop();
                }
            }
            if (sidebarFooter != null && !sidebarFooter.IsDisposed)
                sidebarFooter.Invalidate();
            sidebarPanel.Invalidate(new Rectangle(Math.Max(0, intW - 2), 0, 2, sidebarPanel.Height));
        }

        void PositionHeaderPills()
        {
            if (headerPanel == null || lblPillYouTube == null || lblPillDiscord == null || btnHeaderUpdate == null) return;
            int padR = S(20);
            int gap = S(8);
            int pillH = S(28);
            int y = Math.Max(0, (headerPanel.ClientSize.Height - pillH) / 2);

            int ytW = MeasureHeaderPillWidth(lblPillYouTube, 102, 168);
            int dcW = MeasureHeaderPillWidth(lblPillDiscord, 102, 168);
            int updW = Math.Max(S(112), btnHeaderUpdate.Width);

            lblPillYouTube.Size = new Size(ytW, pillH);
            lblPillDiscord.Size = new Size(dcW, pillH);
            btnHeaderUpdate.Size = new Size(updW, pillH);

            int xYt = headerPanel.ClientSize.Width - ytW - padR;
            int xDc = xYt - dcW - gap;
            int xUpd = xDc - updW - gap;
            lblPillYouTube.Location = new Point(xYt, y);
            lblPillDiscord.Location = new Point(xDc, y);
            btnHeaderUpdate.Location = new Point(xUpd, y);
            if (lblTransientStatus != null && !lblTransientStatus.IsDisposed)
            {
                int leftBound = Math.Max(lblPageTitle.Right, lblPageSubtitle.Visible ? lblPageSubtitle.Right : lblPageTitle.Right) + S(16);
                int avail = Math.Max(0, xUpd - S(12) - leftBound);
                if (avail >= S(120))
                {
                    int w = Math.Min(S(320), avail);
                    lblTransientStatus.Bounds = new Rectangle(xUpd - S(12) - w, y, w, pillH);
                }
                else
                {
                    lblTransientStatus.Bounds = new Rectangle(leftBound, y, 0, pillH);
                }
            }
        }

        int MeasureHeaderPillWidth(HeaderPillLabel pill, int minPx, int maxPx)
        {
            if (pill == null) return S(minPx);
            Size sz = TextRenderer.MeasureText(pill.Text ?? "", pill.Font, new Size(S(240), S(28)), TextFormatFlags.NoPadding);
            int raw = S(9) + S(14) + S(6) + sz.Width + S(16);
            return Math.Max(S(minPx), Math.Min(S(maxPx), raw));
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
            pageHelp = BuildHelpPage();
            pageAbout = BuildAboutPage();
        }

        void RegisterNavPages()
        {
            AddNav("Обход", "Управление стратегиями, службой и фильтрами обхода", GlyphKind.Shield, pageBypass);
            AddNav("Тестирование", "Проверка доступности Discord / YouTube", GlyphKind.Pulse, pageProbe);
            AddNav("Списки доменов", "Пользовательские домены для обхода и исключения", GlyphKind.Globe, pageLists);
            AddNav("Версии Zapret", "", GlyphKind.Package, pageVersions);
            AddNav("Служба и система", "", GlyphKind.Service, pageService);
            SidebarNavButton svcNavBtn = navEntries[4].Button;
            svcNavBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                if (lastConflicts.Count > 0 && !conflictsIgnoredThisSession)
                {
                    int sz = S(12);
                    using (Bitmap warnIcon = AppIcons.RenderGlyph(GlyphKind.Warning, sz, Theme.Current.Warning))
                    {
                        int collapsedW = S(SidebarWidth - 16);
                        int x = collapsedW - sz - S(3);
                        int y = S(4);
                        e.Graphics.DrawImage(warnIcon, x, y, sz, sz);
                    }
                }
            };
            AddNav("Настройки", "", GlyphKind.Settings, pageSettings);
            SidebarNavButton settingsNavBtn = navEntries[5].Button;
            settingsNavBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                if (pendingSelfUpdate != null)
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    int bounce = S((int)Math.Round(Math.Abs(Math.Sin(updateBadgePhase)) * 3.0));
                    int size = S(12);
                    int collapsedW = S(SidebarWidth - 16);
                    int x = collapsedW - size - S(3);
                    int y = S(5) - bounce;
                    using (SolidBrush br = new SolidBrush(Theme.Current.Accent))
                        e.Graphics.FillEllipse(br, x, y, size, size);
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
            AddNav("Терминал", "Журнал операций, проверок и ошибок в реальном времени", GlyphKind.Terminal, pageLog);
            AddNav("Помощь и FAQ", "Поиск решений проблем простым языком", GlyphKind.Help, pageHelp);
            AddNav("О программе", "Описание Zapret Manager и обратная связь", GlyphKind.Info, pageAbout);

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

        void StopNavIndicatorPump()
        {
            if (navAnimPumpToken != null)
            {
                HighFreqFramePump.Unsubscribe(navAnimPumpToken);
                navAnimPumpToken = null;
            }
            if (navAnimTimer != null) navAnimTimer.Stop();
            navAnimClock.Stop();
        }

        void StepNavIndicator()
        {
            if (IsDisposed || sidebarNavPanel == null || sidebarNavPanel.IsDisposed)
            {
                StopNavIndicatorPump();
                return;
            }
            long now = navAnimClock.ElapsedTicks;
            double dt = (double)(now - navAnimLastTicks) / Stopwatch.Frequency;
            navAnimLastTicks = now;
            if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 120.0;

            float diff = navIndicatorTargetY - navIndicatorY;
            if (Math.Abs(diff) < 0.35f)
            {
                navIndicatorY = navIndicatorTargetY;
                StopNavIndicatorPump();
            }
            else
            {
                float k = (float)(1.0 - Math.Exp(-13.5 * dt));
                navIndicatorY += diff * k;
            }
            sidebarNavPanel.Invalidate(new Rectangle(0, 0, S(12), sidebarNavPanel.Height));
        }

        void CancelActivePageScroll()
        {
            pendingPostScrollAction = null;
            if (pageScrollCanvas != null && !pageScrollCanvas.IsDisposed)
                pageScrollCanvas.CancelImmediate();
        }

        void RenderRightWrapIntoDib(LayeredDibSurface dst, Color bg, Rectangle erasePills)
        {
            if (rightWrapPanel == null || rightWrapPanel.IsDisposed) return;
            int w = rightWrapPanel.ClientSize.Width;
            int h = rightWrapPanel.ClientSize.Height;
            if (w < 20 || h < 20 || !dst.EnsureSize(w, h)) return;
            dst.FillRectOpaque(new Rectangle(0, 0, w, h), bg);

            Control[] layers = new Control[] { contentHost, pnlOutageBanner, headerPanel };
            for (int i = 0; i < layers.Length; i++)
            {
                Control c = layers[i];
                if (c == null || c.IsDisposed || !c.Visible || !c.IsHandleCreated) continue;
                SetViewportOrgEx(dst.MemoryDc, c.Left, c.Top, IntPtr.Zero);
                SendMessage(c.Handle, WM_PRINT, dst.MemoryDc, (IntPtr)PRF_ALL);
            }
            SetViewportOrgEx(dst.MemoryDc, 0, 0, IntPtr.Zero);

            if (erasePills.Width > 0 && erasePills.Height > 0)
                dst.FillRectOpaque(erasePills, bg);
        }

        Rectangle ComputeHeaderPillsCutout()
        {
            if (rightWrapPanel == null || headerPanel == null || rightWrapPanel.IsDisposed || headerPanel.IsDisposed)
                return Rectangle.Empty;
            int minLeft = rightWrapPanel.ClientSize.Width;
            Control[] pinned = new Control[] { btnHeaderUpdate, lblPillDiscord, lblPillYouTube, lblTransientStatus };
            bool any = false;
            for (int i = 0; i < pinned.Length; i++)
            {
                Control c = pinned[i];
                if (c != null && !c.IsDisposed && c.Visible && c.Width > 0)
                {
                    if (c.Left < minLeft) minLeft = c.Left;
                    any = true;
                }
            }
            if (!any) return Rectangle.Empty;
            int x = Math.Max(0, minLeft - S(8));
            int w = Math.Max(0, rightWrapPanel.ClientSize.Width - x);
            int h = Math.Max(0, Math.Min(headerPanel.Height, rightWrapPanel.ClientSize.Height));
            return new Rectangle(x, 0, w, h);
        }

        Bitmap CaptureControlRegionFast(Control target)
        {
            if (target == null || target.IsDisposed || !target.IsHandleCreated) return null;
            Size tsz = target.ClientSize;
            Rectangle winBounds = Bounds;
            if (tsz.Width < 20 || tsz.Height < 20 || winBounds.Width < 20 || winBounds.Height < 20)
                return null;

            Point orig = target.PointToScreen(Point.Empty);
            int ox = orig.X - winBounds.Left;
            int oy = orig.Y - winBounds.Top;
            if (ox < 0 || oy < 0 || ox + tsz.Width > winBounds.Width || oy + tsz.Height > winBounds.Height)
                return null;

            using (Bitmap full = new Bitmap(winBounds.Width, winBounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                bool ok = false;
                try
                {
                    using (Graphics gf = Graphics.FromImage(full))
                    {
                        IntPtr hdc = gf.GetHdc();
                        try { ok = PrintWindow(Handle, hdc, PW_RENDERFULLCONTENT); }
                        finally { gf.ReleaseHdc(hdc); }
                    }
                }
                catch { ok = false; }

                if (!ok)
                    DrawToBitmap(full, new Rectangle(0, 0, winBounds.Width, winBounds.Height));

                Bitmap crop = new Bitmap(tsz.Width, tsz.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(crop))
                    g.DrawImage(full, new Rectangle(0, 0, tsz.Width, tsz.Height), new Rectangle(ox, oy, tsz.Width, tsz.Height), GraphicsUnit.Pixel);
                return crop;
            }
        }

        void NavigateAndHighlight(int pageIndex, Func<Control> resolveTarget, Action beforeHighlight = null)
        {
            UiHighlightBeacon.Clear();
            SwitchPage(pageIndex);
            if (beforeHighlight != null)
            {
                try { beforeHighlight(); } catch { }
            }
            Action trigger = delegate
            {
                BeginUi(delegate
                {
                    Control target = resolveTarget != null ? resolveTarget() : null;
                    if (target != null && !target.IsDisposed)
                        UiHighlightBeacon.Highlight(target, 3800);
                });
            };
            if (pageScrollCanvas != null && pageScrollCanvas.IsScrolling)
                pendingPostScrollAction = trigger;
            else
                trigger();
        }

        void SwitchPage(int index)
        {
            if (index < 0 || index >= navEntries.Count) return;
            if (sidebarExpanded)
            {
                SetSidebarExpanded(false);
                if (sidebarWidthAnimTimer != null) sidebarWidthAnimTimer.Stop();
                sidebarWidthClock.Stop();
                sidebarCurrentW = S(SidebarWidth);
                sidebarTargetW = sidebarCurrentW;
                ApplySidebarCurrentWidth();
                if (sidebarDimOverlay != null && !sidebarDimOverlay.IsDisposed)
                {
                    sidebarDimOverlay.Visible = false;
                    sidebarDimOverlay.ClearBackdrop();
                }
            }
            UiHighlightBeacon.Clear();
            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            CloseBypassStrategyPopup();
            ClosePresetTooltip();
            CloseHeaderPillTooltip();
            ClosePresetDropdown(immediate: true);
            CloseHappPopups();
            CloseUpdateDropdown(immediate: true);

            if (index == currentPageIndex && navEntries[index].Page.Visible)
                return;

            int oldIndex = currentPageIndex;
            bool canAnimate = oldIndex >= 0
                && oldIndex != index
                && IsHandleCreated
                && Visible
                && WindowState != FormWindowState.Minimized
                && !IsWindowDragActive
                && activeThemeFade == null
                && pageScrollCanvas != null
                && !pageScrollCanvas.IsDisposed
                && rightWrapPanel != null
                && !rightWrapPanel.IsDisposed
                && rightWrapPanel.Visible
                && rightWrapPanel.ClientSize.Width >= 40
                && rightWrapPanel.ClientSize.Height >= 40;

            bool startedScroll = false;
            Rectangle cutout = Rectangle.Empty;
            Color bgCol = Theme.Current.BgMain;
            if (canAnimate)
            {
                int w = rightWrapPanel.ClientSize.Width;
                int h = rightWrapPanel.ClientSize.Height;
                cutout = ComputeHeaderPillsCutout();
                if (pageScrollCanvas.IsScrolling)
                {
                    startedScroll = pageScrollCanvas.CaptureMidFlightIntoOld(w, h, bgCol, cutout);
                }
                else
                {
                    IntPtr hdc = GetDC(rightWrapPanel.Handle);
                    if (hdc != IntPtr.Zero)
                    {
                        try
                        {
                            startedScroll = pageScrollCanvas.OldSurface.CaptureFromHdc(hdc, 0, 0, w, h);
                            if (startedScroll && cutout.Width > 0 && cutout.Height > 0)
                                pageScrollCanvas.PillsSurface.CaptureFromHdc(hdc, cutout.X, cutout.Y, cutout.Width, cutout.Height);
                        }
                        finally { ReleaseDC(rightWrapPanel.Handle, hdc); }
                    }
                    if (startedScroll)
                    {
                        if (cutout.Width > 0 && cutout.Height > 0)
                            pageScrollCanvas.OldSurface.FillRectOpaque(cutout, bgCol);
                        pageScrollCanvas.PrepareAndShowOld(w, h, bgCol, cutout);
                    }
                }
            }

            currentPageIndex = index;
            if (!startedScroll)
                particles.DeferNextFrame(55);

            bool freeze = !startedScroll && contentHost != null && !contentHost.IsDisposed && contentHost.IsHandleCreated && contentHost.Visible;
            if (freeze)
                SendMessage(contentHost.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            if (contentHost != null && !contentHost.IsDisposed)
                contentHost.SuspendLayout();

            try
            {
                if (index == 2) LoadUserListsIntoUi(force: false);
                if (index == 3) RefreshVersionsList();
                if (index == 7 && helpArticlesThemeGen != appliedThemeGeneration) RenderHelpArticles();

                for (int i = 0; i < navEntries.Count; i++)
                {
                    if (i != index && navEntries[i].Page.Visible)
                        navEntries[i].Page.Visible = false;
                }

                NavEntry activeEntry = navEntries[index];
                lblPageTitle.Text = activeEntry.Title;
                bool hasSub = !string.IsNullOrWhiteSpace(activeEntry.Subtitle);
                lblPageSubtitle.Text = activeEntry.Subtitle;
                lblPageSubtitle.Visible = hasSub;
                lblPageTitle.Location = hasSub ? new Point(S(22), S(10)) : new Point(S(22), S(18));

                if (activeEntry.AppliedThemeGen != appliedThemeGeneration)
                {
                    Theme.ApplyNativeScrollbars(activeEntry.Page, Theme.Current);
                    activeEntry.AppliedThemeGen = appliedThemeGeneration;
                }

                activeEntry.Page.Visible = true;
                activeEntry.Page.BringToFront();
                activeEntry.Page.CreateControl();
            }
            finally
            {
                if (contentHost != null && !contentHost.IsDisposed)
                    contentHost.ResumeLayout(true);
                if (freeze)
                {
                    SendMessage(contentHost.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                    RedrawWindow(contentHost.Handle, IntPtr.Zero, IntPtr.Zero,
                        RDW_ERASE | RDW_FRAME | RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW);
                }
            }

            UpdateNavStyles();
            UpdateLivePingSchedule();

            Action deferredTabAction = delegate
            {
                if (IsDisposed) return;
                if (index == 0)
                {
                    if (listStrategies != null) listStrategies.Invalidate();
                    if (pnlStratCols != null) pnlStratCols.Invalidate();
                    UpdateStrategyInfo();
                }
                if (index == 4) { RefreshServiceDetails(); ScanConflictsAsync(showToast: false); }
                if (index == 6) { lastWinwsRunningCheckTick = 0; PollWinwsLiveLog(); }
            };

            if (startedScroll)
            {
                rightWrapPanel.PerformLayout();
                RenderRightWrapIntoDib(pageScrollCanvas.NewSurface, bgCol, cutout);
                int dir = index > oldIndex ? 1 : -1;
                double durMs = PageScrollTransitionMath.ComputeDurationMs(index - oldIndex);
                particles.DeferNextFrame((int)durMs + 30);
                Action prevPost = pendingPostScrollAction;
                pendingPostScrollAction = delegate
                {
                    deferredTabAction();
                    if (prevPost != null) prevPost();
                };
                pageScrollCanvas.BringToFront();
                pageScrollCanvas.StartScroll(dir, S(14), durMs);
            }
            else
            {
                deferredTabAction();
            }
        }

        void UpdateLivePingSchedule()
        {
            if (livePingTimer == null) return;
            bool enabled = Settings.GetBool("LivePingEnabled", true);
            if (!enabled)
            {
                livePingTimer.Stop();
                return;
            }
            int desired = (currentPageIndex == 1) ? 5000 : 25000;
            if (livePingTimer.Interval != desired)
                livePingTimer.Interval = desired;
            if (!livePingTimer.Enabled)
                livePingTimer.Start();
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
                e.Button.NavIcon = AppIcons.RenderGlyph(e.Icon, Math.Max(16, S(18)), active ? p.Accent : p.TextSecondary);
                if (old != null) old.Dispose();
                e.Button.Invalidate();
            }
            if (sidebarNavPanel != null && currentPageIndex >= 0 && currentPageIndex < navEntries.Count)
            {
                Control activeBtn = navEntries[currentPageIndex].Button;
                float newTarget = activeBtn.Top + (activeBtn.Height - 24f * Theme.GetDpiFactor(this)) / 2f;
                if (!IsHandleCreated || !Visible || (navIndicatorY <= 0.01f && navIndicatorTargetY <= 0.01f))
                    navIndicatorY = newTarget;
                navIndicatorTargetY = newTarget;
                if (Math.Abs(navIndicatorTargetY - navIndicatorY) >= 0.35f)
                {
                    if (!navAnimClock.IsRunning)
                    {
                        navAnimClock.Restart();
                        navAnimLastTicks = 0;
                    }
                    if (navAnimPumpToken == null && IsHandleCreated && Visible)
                        navAnimPumpToken = HighFreqFramePump.Subscribe(this, StepNavIndicator, 120.0);
                    else if (navAnimPumpToken == null && !navAnimTimer.Enabled)
                        navAnimTimer.Start();
                }
                else
                {
                    navIndicatorY = navIndicatorTargetY;
                    StopNavIndicatorPump();
                }
                sidebarNavPanel.Invalidate(new Rectangle(0, 0, S(12), sidebarNavPanel.Height));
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

        void CopyTextToClipboard(string text)
        {
            try
            {
                Clipboard.SetText(text);
                Notify("Скопировано в буфер обмена: " + text, ToastKind.Success);
            }
            catch (Exception ex) { Warn("Не удалось скопировать: " + ex.Message); }
        }

        void SwitchTheme(AppThemeMode mode)
        {
            ThemePalette target = Theme.GetBasePalette(mode);
            bool keepParticles = Theme.Current.HasParticles && target.HasParticles && Theme.Current.IsNewYear == target.IsNewYear;
            ApplyThemeSmooth(() => Theme.SetMode(mode), durationMs: 550, keepParticlesVisible: keepParticles);
            Log.Write("Тема интерфейса изменена: " + mode, LogKind.Info);
        }

        void StartAccentTransition(Color? targetCustomAccent)
        {
            Color targetResolved = targetCustomAccent ?? Theme.GetBasePalette(Theme.Current.Mode).Accent;
            bool sameCustom = Theme.CustomAccent.HasValue == targetCustomAccent.HasValue
                && (!targetCustomAccent.HasValue || Theme.CustomAccent.Value.ToArgb() == targetCustomAccent.Value.ToArgb());
            if (sameCustom && Theme.Current.Accent.ToArgb() == targetResolved.ToArgb())
                return;

            ApplyThemeSmooth(() => Theme.SetTheme(Theme.Current.Mode, targetCustomAccent, Theme.CustomBackground), durationMs: 333, keepParticlesVisible: true);
        }

        static Bitmap BlendBitmaps(Bitmap underBmp, Bitmap overBmp, float overAlpha)
        {
            if (underBmp == null) return overBmp != null ? new Bitmap(overBmp) : null;
            if (overBmp == null || overAlpha <= 0.01f) return new Bitmap(underBmp);
            if (overAlpha >= 0.99f) return new Bitmap(overBmp);

            Bitmap blended = new Bitmap(underBmp.Width, underBmp.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(blended))
            {
                g.DrawImage(underBmp, 0, 0, blended.Width, blended.Height);
                using (System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    System.Drawing.Imaging.ColorMatrix cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = overAlpha };
                    ia.SetColorMatrix(cm, System.Drawing.Imaging.ColorMatrixFlag.Default, System.Drawing.Imaging.ColorAdjustType.Bitmap);
                    g.DrawImage(overBmp, new Rectangle(0, 0, blended.Width, blended.Height), 0, 0, overBmp.Width, overBmp.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return blended;
        }

        Bitmap CaptureClientSnapshotFast()
        {
            Size csz = ClientSize;
            Rectangle winBounds = Bounds;
            if (csz.Width < 20 || csz.Height < 20 || winBounds.Width < 20 || winBounds.Height < 20)
                return null;

            Point orig = PointToScreen(Point.Empty);
            int ox = Math.Max(0, orig.X - winBounds.Left);
            int oy = Math.Max(0, orig.Y - winBounds.Top);

            using (Bitmap full = new Bitmap(winBounds.Width, winBounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                bool ok = false;
                try
                {
                    using (Graphics gf = Graphics.FromImage(full))
                    {
                        IntPtr hdc = gf.GetHdc();
                        try { ok = PrintWindow(Handle, hdc, PW_RENDERFULLCONTENT); }
                        finally { gf.ReleaseHdc(hdc); }
                    }
                }
                catch { ok = false; }

                if (!ok)
                    DrawToBitmap(full, new Rectangle(0, 0, winBounds.Width, winBounds.Height));

                Bitmap crop = new Bitmap(csz.Width, csz.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(crop))
                    g.DrawImage(full, new Rectangle(0, 0, csz.Width, csz.Height), new Rectangle(ox, oy, csz.Width, csz.Height), GraphicsUnit.Pixel);
                return crop;
            }
        }

        void ApplyThemeSmooth(Action mutateTheme, int durationMs = 550, bool keepParticlesVisible = false)
        {
            CancelActivePageScroll();
            if (IsDisposed || !IsHandleCreated || !Visible || WindowState == FormWindowState.Minimized || IsWindowDragActive)
            {
                if (mutateTheme != null) mutateTheme();
                ApplyTheme();
                return;
            }

            bool keepParticlesOnTop = keepParticlesVisible
                && Theme.Current.HasParticles
                && particleOverlay != null
                && !particleOverlay.IsDisposed
                && particleOverlay.Visible
                && particleOverlay.IsHandleCreated;

            if (!keepParticlesOnTop && particleOverlay != null && !particleOverlay.IsDisposed && particleOverlay.Visible)
                particleOverlay.Hide();

            ThemeCrossfadeForm prevFade = null;
            Bitmap snap = null;
            try
            {
                if (activeThemeFade != null && !activeThemeFade.IsDisposed)
                {
                    prevFade = activeThemeFade;
                    activeThemeFade = null;
                    prevFade.PauseFade();
                    float prevAlpha = prevFade.CurrentAlpha;
                    Bitmap prevSnapCopy = prevFade.Snapshot != null ? new Bitmap(prevFade.Snapshot) : null;

                    using (Bitmap underSnap = CaptureClientSnapshotFast())
                        snap = BlendBitmaps(underSnap, prevSnapCopy, prevAlpha);
                    if (prevSnapCopy != null) prevSnapCopy.Dispose();
                }
                else
                {
                    snap = CaptureClientSnapshotFast();
                }
            }
            catch
            {
                if (snap != null) { snap.Dispose(); snap = null; }
            }

            if (snap == null)
            {
                if (prevFade != null && !prevFade.IsDisposed)
                {
                    try { prevFade.Close(); prevFade.Dispose(); } catch { }
                }
                if (mutateTheme != null) mutateTheme();
                ApplyTheme();
                return;
            }

            ThemeCrossfadeForm fade = new ThemeCrossfadeForm(this, snap, durationMs: durationMs);
            fade.FadeCompleted += delegate
            {
                if (activeThemeFade == fade) activeThemeFade = null;
                if (IsDisposed) return;
                if (Theme.Current.HasParticles && particleOverlay != null && !particleOverlay.IsDisposed)
                    particleOverlay.ForceRedraw();
                else if (particleOverlay != null && !particleOverlay.IsDisposed)
                    particleOverlay.SyncVisibility();
            };

            IntPtr insertAfter = keepParticlesOnTop
                ? particleOverlay.Handle
                : ((catOverlay != null && !catOverlay.IsDisposed && catOverlay.Visible && catOverlay.IsHandleCreated)
                    ? catOverlay.Handle
                    : IntPtr.Zero);

            bool shown = fade.ShowOpaque(insertAfter);
            if (!shown)
            {
                try { fade.Dispose(); } catch { }
                if (prevFade != null && !prevFade.IsDisposed)
                {
                    try { prevFade.Close(); prevFade.Dispose(); } catch { }
                }
                if (mutateTheme != null) mutateTheme();
                ApplyTheme();
                return;
            }

            activeThemeFade = fade;
            try { DwmFlush(); } catch { }

            if (prevFade != null && !prevFade.IsDisposed)
            {
                try { prevFade.Close(); prevFade.Dispose(); } catch { }
            }

            if (mutateTheme != null) mutateTheme();

            SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            SuspendLayout();
            try
            {
                ApplyTheme(skipParticleShow: !keepParticlesOnTop);
            }
            finally
            {
                ResumeLayout(true);
                SendMessage(Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            }
            RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero,
                RDW_ERASE | RDW_FRAME | RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW);
            try { DwmFlush(); } catch { }
            fade.StartFadeOut();
        }

        void ApplyTheme(bool skipParticleShow = false)
        {
            ThemePalette p = Theme.Current;
            bool enteringNewYear = p.IsNewYear && lastAppliedThemeMode != AppThemeMode.NewYear;
            lastAppliedThemeMode = p.Mode;
            appliedThemeGeneration++;

            Theme.ApplyTitleBar(this, p);
            for (int i = 0; i < navEntries.Count; i++)
                navEntries[i].AppliedThemeGen = (i == currentPageIndex) ? appliedThemeGeneration : -1;
            Theme.ApplyNativeScrollbars(this, p);

            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            try { Icon = AppIcons.GetAppIcon(); } catch { }
            Invalidate();

            if (titleBar != null && !titleBar.IsDisposed)
            {
                titleBar.BackColor = p.BgMain;
                titleBar.SyncFestiveState(resetPopped: enteringNewYear);
            }
            if (picAboutLogo != null && !picAboutLogo.IsDisposed)
            {
                Image oldLogo = picAboutLogo.Image;
                picAboutLogo.Image = AppIcons.GetBrandBitmap(Math.Max(52, picAboutLogo.Width));
                if (oldLogo != null) oldLogo.Dispose();
            }
            if (tray != null)
            {
                try
                {
                    lastTrayIconKey = -1;
                    tray.Icon = AppIcons.GetTrayIcon(currentTrayIconState);
                    lastTrayIconKey = ComputeTrayIconKey(currentTrayIconState, p);
                }
                catch { }
            }

            sidebarPanel.BackColor = p.BgSidebar;
            sidebarPanel.Invalidate();
            sidebarNavPanel.BackColor = p.BgSidebar;
            sidebarFooter.BackColor = p.BgSidebar;

            headerPanel.BackColor = p.BgMain;
            if (pnlOutageBanner != null)
            {
                pnlOutageBanner.BackColor = p.BgMain;
                if (pnlOutageBannerInner != null) pnlOutageBannerInner.Invalidate();
            }
            contentHost.BackColor = p.BgMain;

            foreach (NavEntry e in navEntries)
                e.Page.BackColor = p.BgMain;

            if (pnlParamsBody != null && !pnlParamsBody.IsDisposed) pnlParamsBody.RefreshTheme(p.BgCard);
            if (serviceScrollHost != null && !serviceScrollHost.IsDisposed) serviceScrollHost.RefreshTheme(p.BgMain);
            if (settingsScrollHost != null && !settingsScrollHost.IsDisposed) settingsScrollHost.RefreshTheme(p.BgMain);
            if (aboutScrollHost != null && !aboutScrollHost.IsDisposed) aboutScrollHost.RefreshTheme(p.BgMain);
            if (quickThemesFlow != null && !quickThemesFlow.IsDisposed) quickThemesFlow.BackColor = p.BgCard;
            if (customThemePresetsFlow != null && !customThemePresetsFlow.IsDisposed) customThemePresetsFlow.BackColor = p.BgCard;
            if (swatchRowFlow != null && !swatchRowFlow.IsDisposed) swatchRowFlow.BackColor = p.BgCard;

            foreach (Panel c in cardPanels)
            {
                c.BackColor = p.BgCard;
                c.Invalidate(true);
            }
            if (versionListCanvas != null && !versionListCanvas.IsDisposed)
                versionListCanvas.RefreshTheme();

            foreach (Label l in primaryLabels)
            {
                l.ForeColor = p.TextPrimary;
                if (l.Parent is Panel lp && cardPanels.Contains(lp)) l.BackColor = p.BgCard;
            }
            foreach (Label l in secondaryLabels)
            {
                l.ForeColor = p.TextSecondary;
                if (l.Parent is Panel lp && cardPanels.Contains(lp)) l.BackColor = p.BgCard;
            }
            foreach (CheckBox cb in allCheckBoxes) { cb.ForeColor = p.TextPrimary; cb.Invalidate(); }
            foreach (ToggleSwitch tg in allToggles) tg.RefreshTheme();
            if (lblSettingsActiveDirWarn != null && !lblSettingsActiveDirWarn.IsDisposed)
                lblSettingsActiveDirWarn.ForeColor = p.Warning;

            foreach (Control inp in inputControls)
            {
                inp.BackColor = p.BgInput;
                inp.ForeColor = p.TextPrimary;
                if (inp is ThemedComboBox tcb) tcb.RefreshTheme();
                else inp.Invalidate();
            }

            if (logCanvas != null && !logCanvas.IsDisposed)
                logCanvas.RefreshTheme();
            if (btnLogSave != null) btnLogSave.RefreshTheme();
            if (btnLogCopy != null) btnLogCopy.RefreshTheme();
            if (btnLogClear != null) btnLogClear.RefreshTheme();
            if (btnLogOpenDir != null) btnLogOpenDir.RefreshTheme();
            if (btnLogExportIssue != null) btnLogExportIssue.RefreshTheme();
            if (btnLogModeToggle != null) btnLogModeToggle.RefreshTheme();
            RefreshBehaviorIcons();
            RefreshAboutFeedbackIcons();
            if (btnSidebarToggle != null && !btnSidebarToggle.IsDisposed) btnSidebarToggle.Invalidate();
            RefreshDomainListTheme();
            if (segGameMode != null) segGameMode.Invalidate();
            if (segListsTab != null) segListsTab.Invalidate();
            if (lblFlowsealUpdateBadge != null) lblFlowsealUpdateBadge.ForeColor = p.TextSecondary;

            Color softLink = p.IsDark ? Color.FromArgb(96, 165, 250) : Color.FromArgb(2, 132, 199);
            Color softLinkActive = p.IsDark ? Color.FromArgb(147, 197, 253) : Color.FromArgb(3, 105, 161);
            if (lnkFlowseal != null)
            {
                lnkFlowseal.LinkColor = softLink;
                lnkFlowseal.ActiveLinkColor = softLinkActive;
                lnkFlowseal.VisitedLinkColor = softLink;
                lnkFlowseal.LinkBehavior = LinkBehavior.HoverUnderline;
            }
            foreach (LinkLabel lnk in allLinks)
            {
                lnk.LinkColor = softLink;
                lnk.ActiveLinkColor = softLinkActive;
                lnk.VisitedLinkColor = softLink;
                lnk.LinkBehavior = LinkBehavior.HoverUnderline;
            }

            if (lblCurrentThemeName != null)
                lblCurrentThemeName.Text = "Текущая: " + ThemeDisplayName(p.Mode);

            particles.PointColor = p.ParticlePoint;
            particles.LineColor = p.ParticleLine;
            particles.CursorLineColor = p.ParticleCursor;
            particles.Resize(ClientSize.Width, ClientSize.Height);
            particles.SetSnowMode(p.IsNewYear);
            if (p.HasParticles)
            {
                bool wasEnabled = particles.Enabled;
                ApplyNeuralSettingsFromStore();
                if (!wasEnabled || particles.ActiveCount == 0)
                    particles.ResetFadeIn();
                particles.Start();
                if (!skipParticleShow && particleOverlay != null)
                    particleOverlay.ForceRedraw();
            }
            else
            {
                particles.Pause();
                if (!skipParticleShow && particleOverlay != null) particleOverlay.SyncVisibility();
            }

            foreach (Button b in allButtons) Theme.StyleButton(b, p);
            RefreshLogFilterButtons();
            RefreshQuickThemeButtons();
            RefreshHelpTheme();
            if (btnHeroPower != null && !btnHeroPower.IsDisposed) btnHeroPower.Invalidate();
            RefreshHappTheme();
            if (btnSidePower != null && !btnSidePower.IsDisposed) btnSidePower.Invalidate();
            if (lvProbeDiscord != null) lvProbeDiscord.Invalidate();
            if (lvProbeYouTube != null) lvProbeYouTube.Invalidate();
            if (lvProbeBase != null) lvProbeBase.Invalidate();
            if (pnlBaseNetBar != null) pnlBaseNetBar.Invalidate();
            if (listStrategies != null) listStrategies.Invalidate();
            if (pnlStratCols != null) pnlStratCols.Invalidate();
            if (lvStrategies != null) lvStrategies.Invalidate();
            if (versionListCanvas != null) versionListCanvas.Invalidate();
            if (sparkline != null) sparkline.Invalidate();
            if (toasts != null) toasts.RefreshTheme();
            if (btnCatPaw != null) btnCatPaw.Invalidate();
            if (catBox != null) catBox.Invalidate();
            if (catOverlay != null) catOverlay.SyncTheme();
            UpdateNavStyles();
            UpdatePingPills();
            if (btnHeaderUpdate != null) btnHeaderUpdate.Invalidate();
            UpdateConflictsUi();
            RefreshPresetsStrip();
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

        void CompleteDeferredInitialLoad()
        {
            if (deferredInitialLoadDone || IsDisposed) return;
            deferredInitialLoadDone = true;
            suppressSettingEvents = true;
            try
            {
                if (currentPageIndex != 3)
                    RefreshVersionsList(bootResult != null ? bootResult.PreloadedVersions : null);
                PopulateCompareStrategiesList();
                RefreshServiceDetails(bootResult != null ? bootResult.PreloadedStatus : null);
                LoadUserListsIntoUi();
                BuildProbeList(preloadedVoice: bootResult != null ? bootResult.PreloadedVoiceEndpoint : null);
                RefreshSettingsActiveDirAndWizard();
                OutageMonitor.LoadCached();
                UpdateOutageUi();
                Task.Run(async delegate
                {
                    await Task.Delay(3500).ConfigureAwait(false);
                    await RefreshOutageStatusAsync(TimeSpan.FromMinutes(5)).ConfigureAwait(false);
                });
            }
            finally
            {
                suppressSettingEvents = false;
            }
        }

        void LoadAllUiState(bool isInitialLoad = false)
        {
            suppressSettingEvents = true;
            try
            {
                RefreshStrategies();
                if (!isInitialLoad)
                {
                    RefreshVersionsList();
                    PopulateCompareStrategiesList();
                    RefreshServiceDetails();
                    LoadUserListsIntoUi();
                }
                else if (currentPageIndex == 3)
                {
                    RefreshVersionsList(bootResult != null ? bootResult.PreloadedVersions : null);
                }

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
                    if (segGameMode != null)
                    {
                        int modeIdx = g.Mode == "all" ? 1 : g.Mode == "tcp" ? 2 : g.Mode == "udp" ? 3 : 0;
                        segGameMode.SelectedIndex = modeIdx;
                    }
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
                RefreshDnsCardState(
                    isInitialLoad && bootResult != null ? bootResult.PreloadedDnsSummary : null,
                    isInitialLoad && bootResult != null ? bootResult.PreloadedDnsPresetId : null);
                UpdateFilterApplyButtons();

                chkProbeAuto.Checked = Settings.GetBool("ProbeEvery5Min", false);
                if (chkSelfAutoUpdate != null) chkSelfAutoUpdate.Checked = Settings.GetBool("SelfAutoUpdate", true);
                if (chkWatchdog != null) chkWatchdog.Checked = Settings.GetBool("SmartWatchdog", true);
                if (chkLivePing != null) chkLivePing.Checked = Settings.GetBool("LivePingEnabled", true);
                pinDiscordPing = Settings.GetBool("HeaderPinPingDiscord", false);
                pinYouTubePing = Settings.GetBool("HeaderPinPingYouTube", false);
                UpdatePingPills();
                UpdateLivePingSchedule();
                ApplyNeuralSettingsFromStore();
                if (!isInitialLoad)
                {
                    BuildProbeList();
                    RefreshSettingsActiveDirAndWizard();
                }
                RefreshPresetsStrip();
            }
            finally
            {
                suppressSettingEvents = false;
            }
        }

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
            UpdateHappBypassVisuals(st, strategy);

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
            if (btnTuneParamsStub != null) btnTuneParamsStub.Enabled = hasVer && !busy && listStrategies.SelectedItem != null;

            if (btnSvcInstall != null) btnSvcInstall.Enabled = hasVer && !busy && !st.ServiceInstalled;
            if (btnSvcRestart != null) btnSvcRestart.Enabled = hasVer && !busy && svcOrProcActive;
            if (btnSvcStop != null) btnSvcStop.Enabled = !busy && (running || string.Equals(st.ServiceState, "Running", StringComparison.OrdinalIgnoreCase));
            if (btnSvcRemove != null) btnSvcRemove.Enabled = !busy && st.ServiceInstalled;

            UpdateSidebarPowerTooltip();

            if (tray != null)
            {
                currentTrayIconState = iconState;
                long trayKey = ComputeTrayIconKey(iconState, Theme.Current);
                if (trayKey != lastTrayIconKey)
                {
                    lastTrayIconKey = trayKey;
                    tray.Icon = AppIcons.GetTrayIcon(iconState);
                }
                trayToggle.Text = running ? "Остановить обход" : "Запустить обход";
                trayService.Text = st.ServiceInstalled
                    ? "Удалить службу zapret (" + st.ServiceState + ")"
                    : "Установить службу (автозапуск)";
                UpdateTrayTooltip(running, strategy);
                UpdateTrayHeader(running, strategy);
            }
        }

        void UpdateTrayHeader()
        {
            UpdateTrayHeader(trayLastRunning, trayLastStrategy);
        }

        void UpdateTrayHeader(bool running, string strategy)
        {
            trayLastRunning = running;
            trayLastStrategy = strategy ?? "";
            if (trayStatusHeader != null)
            {
                string stratLabel = string.IsNullOrEmpty(trayLastStrategy) ? "" : (": " + trayLastStrategy);
                trayStatusHeader.Text = running
                    ? "● Обход активен" + stratLabel
                    : "○ Обход выключен" + stratLabel;
            }
            if (trayPingHeader != null)
            {
                trayPingHeader.Visible = hasPingSnapshot;
                if (hasPingSnapshot)
                {
                    string dc = lastDiscordOk ? (lastDiscordMs >= 0 ? lastDiscordMs + " мс" : "OK") : "нет";
                    string yt = lastYouTubeOk ? (lastYouTubeMs >= 0 ? lastYouTubeMs + " мс" : "OK") : "нет";
                    trayPingHeader.Text = "Discord: " + dc + "   •   YouTube: " + yt;
                }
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

        void ToggleHeaderPillPin(bool isDiscord)
        {
            if (isDiscord)
            {
                pinDiscordPing = !pinDiscordPing;
                Settings.SetBool("HeaderPinPingDiscord", pinDiscordPing);
                if (lblPillDiscord != null)
                    lblPillDiscord.SuppressHoverPingUntilLeave = !pinDiscordPing;
            }
            else
            {
                pinYouTubePing = !pinYouTubePing;
                Settings.SetBool("HeaderPinPingYouTube", pinYouTubePing);
                if (lblPillYouTube != null)
                    lblPillYouTube.SuppressHoverPingUntilLeave = !pinYouTubePing;
            }
            UpdatePingPills();
        }

        void UpdatePingPills()
        {
            ThemePalette p = Theme.Current;
            bool showDcPing = pinDiscordPing || (lblPillDiscord != null && lblPillDiscord.IsHovered && !lblPillDiscord.SuppressHoverPingUntilLeave);
            bool showYtPing = pinYouTubePing || (lblPillYouTube != null && lblPillYouTube.IsHovered && !lblPillYouTube.SuppressHoverPingUntilLeave);
            bool dcProbing = probeCts != null && discordHeaderPingChannel.IsProbing;
            bool ytProbing = probeCts != null && youtubeHeaderPingChannel.IsProbing;
            double now = NowAnimMs;
            ApplyPillStyle(lblPillDiscord, "Discord", showDcPing, dcProbing, hasPingSnapshot, lastDiscordOk, lastDiscordMs, discordHeaderPingChannel, now, p);
            ApplyPillStyle(lblPillYouTube, "YouTube", showYtPing, ytProbing, hasPingSnapshot, lastYouTubeOk, lastYouTubeMs, youtubeHeaderPingChannel, now, p);
            if ((lblPillDiscord != null && lblPillDiscord.IconAnim.NeedsAnimation(now))
                || (lblPillYouTube != null && lblPillYouTube.IconAnim.NeedsAnimation(now)))
            {
                EnsurePingAnimRunning();
            }
            PositionHeaderPills();
        }

        static void ApplyPillStyle(HeaderPillLabel pill, string name, bool showPing, bool isProbing, bool ready, bool ok, long rawMs, PingRollChannel channel, double nowMs, ThemePalette p)
        {
            if (pill == null) return;
            string newText = PingRollChannel.FormatCompactHeaderPillText(name, showPing, isProbing, ready, ok, channel);
            Color fgCol;
            Color iconCol;
            StatusIconKind iconKind;

            if (isProbing)
            {
                fgCol = p.TextSecondary;
                iconCol = p.Warning;
                iconKind = StatusIconKind.Spinner;
            }
            else if (!ready && (channel == null || channel.State == PingChannelState.IdleEmpty))
            {
                fgCol = p.TextMuted;
                iconCol = p.TextMuted;
                iconKind = StatusIconKind.Dot;
            }
            else if (!ok)
            {
                fgCol = p.Danger;
                iconCol = p.Danger;
                iconKind = StatusIconKind.Cross;
            }
            else if (!showPing)
            {
                fgCol = p.TextPrimary;
                iconCol = p.Success;
                iconKind = StatusIconKind.Check;
            }
            else
            {
                long dispMs = (channel != null && channel.DisplayedMs >= 0) ? channel.DisplayedMs : rawMs;
                Color pingCol = dispMs < 0 ? p.Success : UiAnim.LerpColor(p.Success, p.Warning, UiAnim.Clamp01((dispMs - 220f) / 120f));
                fgCol = pingCol;
                iconCol = pingCol;
                iconKind = StatusIconKind.Check;
            }

            pill.AnimNowMs = nowMs;
            bool iconChanged = pill.IconAnim.CurrentKind != iconKind || pill.IconColor != iconCol;
            if (iconChanged)
                pill.SetIconState(iconKind, iconCol, nowMs);

            if (pill.Text != newText || pill.ForeColor != fgCol || pill.DotColor != iconCol || pill.BackColor != p.BgCard)
            {
                pill.BackColor = p.BgCard;
                pill.Text = newText;
                pill.ForeColor = fgCol;
                pill.DotColor = iconCol;
                pill.Invalidate();
            }
        }

        void RebuildTrayStrategiesMenu(ToolStripMenuItem targetMenu, int maxItems)
        {
            if (targetMenu == null) return;
            targetMenu.DropDownItems.Clear();
            if (!Zapret.HasActiveVersion)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("Нет активной версии Zapret") { Enabled = false };
                targetMenu.DropDownItems.Add(empty);
                return;
            }

            List<string> sorted = StrategyStats.SortStrategies(Zapret.Strategies());
            if (sorted.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("Стратегии не найдены") { Enabled = false };
                targetMenu.DropDownItems.Add(empty);
                return;
            }

            if (maxItems > 0 && sorted.Count > maxItems)
                sorted = sorted.GetRange(0, maxItems);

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
                targetMenu.DropDownItems.Add(item);
            }
        }

        static string ThemeDisplayName(AppThemeMode mode)
        {
            switch (mode)
            {
                case AppThemeMode.Light: return "Светлая";
                case AppThemeMode.NeuralDark: return "Сеть (Тёмная)";
                case AppThemeMode.NeuralLight: return "Сеть (Светлая)";
                case AppThemeMode.NewYear: return "Новогодняя";
                default: return "Тёмная";
            }
        }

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
                    SetStatusText(title + (ok ? " — готово" : " — ошибка, см. терминал"));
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
            if (btnHeroPower != null)
            {
                btnHeroPower.SetState(TrayIconState.Busy);
                btnHeroPower.OrbStatusText = lastKnownRunningForTimer ? "ОСТАНОВКА…" : "ЗАПУСК…";
                if (pnlOrbCaption != null && !pnlOrbCaption.IsDisposed) pnlOrbCaption.Invalidate();
            }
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

        static long ComputeTrayIconKey(TrayIconState state, ThemePalette p)
        {
            long hat = (p != null && p.IsNewYear) ? 1L : 0L;
            long argb = p != null ? (uint)p.Accent.ToArgb() : 0L;
            return (hat << 40) | (((long)(int)state) << 32) | argb;
        }

        void CancelWatchdogRecovery()
        {
            CancellationTokenSource cts = Interlocked.Exchange(ref watchdogCts, null);
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
            }
        }

        void TrayService()
        {
            if (busy || !Zapret.HasActiveVersion) return;
            busy = true;
            Task.Run(delegate
            {
                try
                {
                    StatusInfo st = Zapret.GetStatus();
                    if (st.ServiceInstalled) Zapret.RemoveServices();
                    else
                    {
                        string s = Zapret.CurrentStrategy(st);
                        if (s.Length == 0) { List<string> all = Zapret.Strategies(); if (all.Count > 0) s = all[0]; }
                        if (s.Length > 0) Zapret.InstallService(s);
                    }
                }
                catch (Exception ex)
                {
                    BeginUi(() => Warn("Ошибка операции со службой: " + ex.Message));
                }
                finally
                {
                    BeginUi(delegate
                    {
                        busy = false;
                        RefreshServiceDetails();
                        RefreshStatus();
                    });
                }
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

        public void PrepareStartInTray()
        {
            startHiddenInTray = true;
            ShowInTaskbar = false;
            if (tray != null && !trayHintShown)
            {
                trayHintShown = true;
                tray.ShowBalloonTip(3000, "Zapret Manager", "Приложение запущено в фоне и продолжает работать.", ToolTipIcon.Info);
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHiddenInTray && value)
            {
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        public void HideToTray()
        {
            CancelActivePageScroll();
            particles.Pause();
            if (particleOverlay != null) particleOverlay.Hide();
            if (updateBadgeTimer != null) updateBadgeTimer.Stop();
            if (happUptimeTimer != null) happUptimeTimer.Stop();
            Hide();
            if (titleBar != null && !titleBar.IsDisposed) titleBar.SyncFestiveState(resetPopped: false);
            ShowInTaskbar = false;
            if (!trayHintShown)
            {
                trayHintShown = true;
                tray.ShowBalloonTip(3000, "Zapret Manager", "Приложение свёрнуто в трей и продолжает работать.", ToolTipIcon.Info);
            }
        }

        internal void ShowFromTray()
        {
            startHiddenInTray = false;
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            if (titleBar != null && !titleBar.IsDisposed) titleBar.SyncFestiveState(resetPopped: false);
            if (Theme.Current.HasParticles)
            {
                particles.Start();
                if (particleOverlay != null) particleOverlay.SyncVisibility();
            }
            if (lastKnownRunningForTimer && happUptimeTimer != null && !happUptimeTimer.Enabled)
                happUptimeTimer.Start();
            if (WhatsNewDialog.HasUnseen() || pendingSelfUpdate != null)
                EnsureUpdateBadgeTimer();
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!forceClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            UiAnim.IsWindowDragging = false;
            UiHighlightBeacon.Clear();
            if (probeCts != null) probeCts.Cancel();
            if (compareCts != null) compareCts.Cancel();
            if (updateCts != null) updateCts.Cancel();
            CancelWatchdogRecovery();
            if (domainPingCts != null) { try { domainPingCts.Cancel(); domainPingCts.Dispose(); } catch { } domainPingCts = null; }
            if (bypassStrategyPopupTimer != null) { try { bypassStrategyPopupTimer.Stop(); bypassStrategyPopupTimer.Dispose(); } catch { } bypassStrategyPopupTimer = null; }
            if (transientStatusTimer != null) { try { transientStatusTimer.Stop(); transientStatusTimer.Dispose(); } catch { } transientStatusTimer = null; }
            DisposeHelpIcons();
            Zapret.KillAllIsolatedTestProcesses();
            if (particleOverlay != null) particleOverlay.Dispose();
            if (catOverlay != null) catOverlay.Dispose();
            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            CloseBypassStrategyPopup();
            ClosePresetTooltip();
            CloseHeaderPillTooltip();
            ClosePresetDropdown(immediate: true);
            CloseHappPopups();
            CloseUpdateDropdown(immediate: true);
            if (sidebarTip != null) { sidebarTip.Dispose(); sidebarTip = null; }
            if (settingsTip != null) { settingsTip.Dispose(); settingsTip = null; }
            StopNavIndicatorPump();
            CancelActivePageScroll();
            if (navAnimTimer != null) navAnimTimer.Dispose();
            if (sidebarDimOverlay != null) { sidebarDimOverlay.Dispose(); sidebarDimOverlay = null; }
            if (activeThemeFade != null && !activeThemeFade.IsDisposed) { activeThemeFade.Close(); activeThemeFade.Dispose(); activeThemeFade = null; }
            if (sidebarWidthAnimTimer != null) { sidebarWidthAnimTimer.Stop(); sidebarWidthAnimTimer.Dispose(); }
            if (sidebarLeaveCheckTimer != null) { sidebarLeaveCheckTimer.Stop(); sidebarLeaveCheckTimer.Dispose(); }
            if (happUptimeTimer != null) { happUptimeTimer.Stop(); happUptimeTimer.Dispose(); happUptimeTimer = null; }
            if (winwsLogTailTimer != null) { winwsLogTailTimer.Stop(); winwsLogTailTimer.Dispose(); }
            if (updateBadgeTimer != null) { updateBadgeTimer.Stop(); updateBadgeTimer.Dispose(); }
            if (toasts != null) toasts.Dispose();
            particles.Dispose();
            statusTimer.Stop();
            statusTimer.Dispose();
            logTimer.Stop();
            logTimer.Dispose();
            probeAutoTimer.Stop();
            probeAutoTimer.Dispose();
            livePingTimer.Stop();
            livePingTimer.Dispose();
            if (outageTimer != null) { outageTimer.Stop(); outageTimer.Dispose(); }
            if (pingAnimTimer != null) { pingAnimTimer.Stop(); pingAnimTimer.Dispose(); }
            tray.Visible = false;
            if (tray.ContextMenuStrip != null) { tray.ContextMenuStrip.Dispose(); tray.ContextMenuStrip = null; }
            tray.Dispose();
        }

        void BeginUi(Action action)
        {
            if (IsDisposed) return;
            try { BeginInvoke(action); } catch { }
        }

        void SetStatusText(string text)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginUi(() => SetStatusText(text));
                return;
            }
            string clean = (text ?? "").Trim();
            sideDetailText = clean;
            UpdateSidebarPowerTooltip();
            if (lblTransientStatus != null && !lblTransientStatus.IsDisposed)
            {
                lblTransientStatus.Text = clean;
                lblTransientStatus.Visible = clean.Length > 0 && lblTransientStatus.Width >= S(120);
                if (transientStatusTimer != null)
                {
                    transientStatusTimer.Stop();
                    if (clean.Length > 0) transientStatusTimer.Start();
                }
            }
        }

        bool AskOnUi(string text)
        {
            if (InvokeRequired) return (bool)Invoke(new Func<string, bool>(AskOnUi), text);
            return Confirm(text);
        }

        bool Confirm(string text) { return ModernConfirmDialog.Show(this, text); }
        void Warn(string text) { Notify(text, ToastKind.Warning); }
        void Notify(string text, ToastKind kind = ToastKind.Info, int durationMs = 5500)
        {
            if (toasts != null) toasts.Show(text, kind, durationMs);
        }

        Task RefreshOutageStatusAsync(TimeSpan minInterval)
        {
            return Task.Run(async delegate
            {
                try
                {
                    await OutageMonitor.RefreshIfStaleAsync(minInterval, CancellationToken.None).ConfigureAwait(false);
                    BeginUi(UpdateOutageUi);
                }
                catch
                {
                }
            });
        }

        void UpdateOutageUi()
        {
            if (IsDisposed) return;
            OutageSnapshot snap = OutageMonitor.Current;
            if (lblPillDiscord != null && !lblPillDiscord.IsDisposed)
            {
                lblPillDiscord.OutageLevel = snap != null && snap.Discord != null ? snap.Discord.Severity : OutageSeverity.Normal;
                lblPillDiscord.Invalidate();
            }
            if (lblPillYouTube != null && !lblPillYouTube.IsDisposed)
            {
                lblPillYouTube.OutageLevel = snap != null && snap.YouTube != null ? snap.YouTube.Severity : OutageSeverity.Normal;
                lblPillYouTube.Invalidate();
            }

            if (pnlOutageBanner == null || pnlOutageBanner.IsDisposed) return;

            string text = "";
            bool isDanger = false;
            string url = "";
            List<string> sigs = null;
            bool show = snap != null && snap.TryBuildActiveBanner(dismissedOutageSignatures, out text, out isDanger, out url, out sigs);

            activeOutageBannerText = text ?? "";
            activeOutageBannerDanger = isDanger;
            activeOutageBannerUrl = url ?? "";
            activeOutageSignatures.Clear();
            if (sigs != null) activeOutageSignatures.AddRange(sigs);

            if (pnlOutageBanner.Visible != show)
                pnlOutageBanner.Visible = show;
            if (show && pnlOutageBannerInner != null && !pnlOutageBannerInner.IsDisposed)
                pnlOutageBannerInner.Invalidate();
        }

        Rectangle GetOutageBannerCloseRect()
        {
            if (pnlOutageBannerInner == null) return Rectangle.Empty;
            int w = pnlOutageBannerInner.Width;
            int h = pnlOutageBannerInner.Height;
            int bw = S(24);
            int bh = S(22);
            return new Rectangle(Math.Max(0, w - bw - S(6)), Math.Max(0, (h - bh) / 2), bw, bh);
        }

        Rectangle GetOutageBannerLinkRect()
        {
            if (pnlOutageBannerInner == null) return Rectangle.Empty;
            Rectangle closeRect = GetOutageBannerCloseRect();
            int lw = S(96);
            int lh = S(22);
            int h = pnlOutageBannerInner.Height;
            return new Rectangle(Math.Max(0, closeRect.Left - lw - S(6)), Math.Max(0, (h - lh) / 2), lw, lh);
        }

        void OnOutageBannerMouseMove(object sender, MouseEventArgs e)
        {
            if (pnlOutageBannerInner == null || pnlOutageBannerInner.IsDisposed) return;
            bool linkHov = !string.IsNullOrEmpty(activeOutageBannerUrl) && GetOutageBannerLinkRect().Contains(e.Location);
            bool closeHov = GetOutageBannerCloseRect().Contains(e.Location);
            if (linkHov != outageBannerLinkHovered || closeHov != outageBannerCloseHovered)
            {
                outageBannerLinkHovered = linkHov;
                outageBannerCloseHovered = closeHov;
                pnlOutageBannerInner.Cursor = (linkHov || closeHov) ? Cursors.Hand : Cursors.Default;
                pnlOutageBannerInner.Invalidate();
            }
        }

        void OnOutageBannerMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (GetOutageBannerCloseRect().Contains(e.Location))
            {
                foreach (string sig in activeOutageSignatures)
                    dismissedOutageSignatures.Add(sig);
                outageBannerLinkHovered = false;
                outageBannerCloseHovered = false;
                UpdateOutageUi();
                return;
            }
            if (!string.IsNullOrEmpty(activeOutageBannerUrl) && GetOutageBannerLinkRect().Contains(e.Location))
                OpenUrl(activeOutageBannerUrl);
        }

        void OnPaintOutageBanner(object sender, PaintEventArgs e)
        {
            if (pnlOutageBannerInner == null || pnlOutageBannerInner.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            Color parentBg = Theme.ResolveParentBg(pnlOutageBannerInner, p.BgMain);
            using (SolidBrush clr = new SolidBrush(parentBg))
                g.FillRectangle(clr, pnlOutageBannerInner.ClientRectangle);

            int w = pnlOutageBannerInner.Width;
            int h = pnlOutageBannerInner.Height;
            if (w <= 20 || h <= 10) return;

            Color accentCol = activeOutageBannerDanger ? p.Danger : p.Warning;
            Color fill = UiAnim.LerpColor(p.BgCard, accentCol, p.IsDark ? 0.18f : 0.12f);
            Color border = UiAnim.LerpColor(p.Border, accentCol, 0.65f);

            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF rect = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            float rad = Math.Min(S(6), Math.Min(rect.Width, rect.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
            {
                using (SolidBrush br = new SolidBrush(fill))
                    g.FillPath(br, gp);

                GraphicsState st = g.Save();
                g.SetClip(gp, CombineMode.Intersect);
                using (SolidBrush stripe = new SolidBrush(accentCol))
                    g.FillRectangle(stripe, 0, 0, S(4), h);
                g.Restore(st);

                using (Pen pen = new Pen(border, 1f))
                    g.DrawPath(pen, gp);
            }

            int iconSz = Math.Max(12, S(15));
            using (Bitmap warnBmp = AppIcons.RenderGlyph(GlyphKind.Warning, iconSz, accentCol))
                g.DrawImage(warnBmp, S(12), Math.Max(0, (h - iconSz) / 2), iconSz, iconSz);

            Rectangle closeRect = GetOutageBannerCloseRect();
            if (outageBannerCloseHovered)
            {
                using (GraphicsPath cp = Theme.CreateRoundedPath(closeRect, Math.Max(3f, S(4))))
                using (SolidBrush cbr = new SolidBrush(Color.FromArgb(40, accentCol)))
                    g.FillPath(cbr, cp);
            }

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;

            TextRenderer.DrawText(g, "×", FontOutageClose, closeRect, outageBannerCloseHovered ? p.TextPrimary : p.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            Rectangle linkRect = GetOutageBannerLinkRect();
            int rightLimit = closeRect.Left - S(8);
            if (!string.IsNullOrEmpty(activeOutageBannerUrl) && linkRect.Left > S(140))
            {
                TextRenderer.DrawText(g, "Подробнее ↗", FontOutageLink, linkRect, outageBannerLinkHovered ? p.TextPrimary : accentCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                rightLimit = linkRect.Left - S(8);
            }

            int textLeft = S(34);
            Rectangle textRect = new Rectangle(textLeft, 0, Math.Max(40, rightLimit - textLeft), h);
            TextRenderer.DrawText(g, activeOutageBannerText, FontOutageText, textRect, p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void CloseHeaderPillTooltip()
        {
            if (headerPillTooltipPopup != null)
            {
                try { headerPillTooltipPopup.Close(); headerPillTooltipPopup.Dispose(); } catch { }
                headerPillTooltipPopup = null;
            }
        }

        void ShowHeaderPillTooltip(Control pill, bool isDiscord)
        {
            if (pill == null || pill.IsDisposed || !pill.IsHandleCreated) return;
            CloseHeaderPillTooltip();

            OutageSnapshot snap = OutageMonitor.Current;
            ServiceOutageStatus status = isDiscord
                ? (snap != null ? snap.Discord : null)
                : (snap != null ? snap.YouTube : null);
            if (status == null)
                status = new ServiceOutageStatus { ServiceName = isDiscord ? "Discord" : "YouTube" };

            string title = isDiscord
                ? "Discord — доступность и мониторинг сбоев"
                : "YouTube — доступность и мониторинг сбоев";
            string body = status.BuildTooltipBody(
                hasPingSnapshot,
                isDiscord ? lastDiscordOk : lastYouTubeOk,
                isDiscord ? lastDiscordMs : lastYouTubeMs);
            bool isPinned = isDiscord ? pinDiscordPing : pinYouTubePing;
            body = body + "\n• Клик по индикатору: " + (isPinned ? "показывать только статус" : "закрепить показ пинга");

            headerPillTooltipPopup = new HelpTooltipPopup(title, body);

            int gap = S(6);
            int margin = S(8);
            Point rightBottom = pill.PointToScreen(new Point(pill.Width, pill.Height + gap));
            Rectangle wa = Screen.FromControl(pill).WorkingArea;
            int x = Math.Max(wa.Left + margin, Math.Min(rightBottom.X - headerPillTooltipPopup.Width, wa.Right - headerPillTooltipPopup.Width - margin));
            int y = rightBottom.Y;
            if (y + headerPillTooltipPopup.Height > wa.Bottom - margin)
                y = pill.PointToScreen(Point.Empty).Y - headerPillTooltipPopup.Height - gap;
            if (y < wa.Top + margin)
                y = wa.Top + margin;

            headerPillTooltipPopup.ShowNoActivateAt(new Point(x, y));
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

        void SetVersionBadgeState(VersionBadgeState next)
        {
            ThemePalette p = Theme.Current;
            double now = NowAnimMs;
            Color nextCol = next == VersionBadgeState.UpToDate || next == VersionBadgeState.UpdateAvailable
                ? p.Success
                : (next == VersionBadgeState.Checking ? p.TextSecondary : p.TextMuted);
            StatusIconKind nextKind = next == VersionBadgeState.Checking ? StatusIconKind.Spinner
                : next == VersionBadgeState.UpToDate ? StatusIconKind.Check
                : next == VersionBadgeState.UpdateAvailable ? StatusIconKind.UpdateArrow
                : StatusIconKind.Dot;

            versionBadgeState = next;
            versionIconPrevColor = versionIconColor.IsEmpty ? nextCol : versionIconColor;
            versionIconColor = nextCol;
            versionIconAnim.SetKind(nextKind, now);
            EnsureUpdateBadgeTimer();
            if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                btnHeaderUpdate.Invalidate();
        }

        void EnsureUpdateBadgeTimer()
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            if (updateBadgeTimer == null)
            {
                updateBadgeTimer = new System.Windows.Forms.Timer { Interval = 16 };
                updateBadgeTimer.Tick += delegate
                {
                    if (IsWindowDragActive) return;
                    if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized)
                    {
                        updateBadgeTimer.Stop();
                        return;
                    }
                    double now = NowAnimMs;
                    bool keep = pendingSelfUpdate != null
                        || WhatsNewDialog.HasUnseen()
                        || versionIconAnim.NeedsAnimation(now);
                    if (!keep)
                    {
                        updateBadgeTimer.Stop();
                        if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                            btnHeaderUpdate.Invalidate();
                        return;
                    }
                    updateBadgePhase += 0.10;
                    if (updateBadgePhase > Math.PI * 200.0) updateBadgePhase = 0.0;
                    if (pendingSelfUpdate != null && navEntries.Count > 5 && navEntries[5].Button != null && !navEntries[5].Button.IsDisposed)
                        navEntries[5].Button.Invalidate();
                    if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                        btnHeaderUpdate.Invalidate();
                };
            }
            if (!updateBadgeTimer.Enabled) updateBadgeTimer.Start();
        }

        void OnPaintHeaderUpdatePill(object sender, PaintEventArgs e)
        {
            if (btnHeaderUpdate == null || btnHeaderUpdate.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            Color parentBg = Theme.ResolveParentBg(btnHeaderUpdate, p.BgMain);
            using (SolidBrush clr = new SolidBrush(parentBg))
                g.FillRectangle(clr, btnHeaderUpdate.ClientRectangle);

            int w = btnHeaderUpdate.Width;
            int h = btnHeaderUpdate.Height;
            if (w <= 4 || h <= 4) return;

            bool isOpen = updateDropdown != null && !updateDropdown.IsDisposed;
            bool hasUpd = pendingSelfUpdate != null;
            bool hasUnseen = WhatsNewDialog.HasUnseen();
            double now = NowAnimMs;
            float pulse2s = AnimatedStatusIconState.GetUpdatePulse01(now);

            Color fill;
            Color border;
            Color iconCol;
            Color txtCol;
            string txt;

            if (hasUpd)
            {
                fill = UiAnim.LerpColor(p.BgCard, p.Success, (p.IsDark ? 0.16f : 0.10f) + pulse2s * 0.12f);
                if (headerUpdateHovered || isOpen)
                    fill = UiAnim.LerpColor(fill, p.Success, 0.10f);
                border = UiAnim.LerpColor(p.Border, p.Success, 0.52f + pulse2s * 0.42f);
                iconCol = p.Success;
                txtCol = p.Success;
                string tag = string.IsNullOrEmpty(pendingSelfUpdate.TagName) ? "Обновление" : pendingSelfUpdate.TagName;
                txt = tag + (isOpen ? " ▴" : " ▾");
            }
            else if (versionBadgeState == VersionBadgeState.Checking)
            {
                fill = headerUpdateHovered || isOpen ? p.BgHover : p.BgCard;
                border = headerUpdateHovered || isOpen ? p.Accent : p.Border;
                iconCol = p.TextSecondary;
                txtCol = p.TextSecondary;
                txt = "v" + SelfUpdater.CurrentVersion + (isOpen ? " ▴" : " ▾");
            }
            else if (versionBadgeState == VersionBadgeState.UpToDate)
            {
                fill = headerUpdateHovered || isOpen ? p.BgHover : p.BgCard;
                border = headerUpdateHovered || isOpen ? p.Success : p.Border;
                iconCol = p.Success;
                txtCol = headerUpdateHovered || isOpen ? p.TextPrimary : p.TextSecondary;
                txt = "v" + SelfUpdater.CurrentVersion + (isOpen ? " ▴" : " ▾");
            }
            else if (hasUnseen)
            {
                fill = UiAnim.LerpColor(p.BgCard, p.Accent, (p.IsDark ? 0.18f : 0.12f) + pulse2s * 0.10f);
                if (headerUpdateHovered || isOpen)
                    fill = UiAnim.LerpColor(fill, p.Accent, 0.10f);
                border = UiAnim.LerpColor(p.Border, p.Accent, 0.55f + pulse2s * 0.35f);
                iconCol = p.Accent;
                txtCol = p.Accent;
                txt = "v" + SelfUpdater.CurrentVersion + (isOpen ? " ▴" : " ▾");
            }
            else
            {
                fill = headerUpdateHovered || isOpen ? p.BgHover : p.BgCard;
                border = headerUpdateHovered || isOpen ? p.Accent : p.Border;
                iconCol = p.TextMuted;
                txtCol = headerUpdateHovered || isOpen ? p.TextPrimary : p.TextSecondary;
                txt = "v" + SelfUpdater.CurrentVersion + (isOpen ? " ▴" : " ▾");
            }

            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF rect = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            float rad = Math.Min(S(6), Math.Min(rect.Width, rect.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
            {
                using (SolidBrush br = new SolidBrush(fill))
                    g.FillPath(br, gp);
                using (Pen pen = new Pen(border, 1f))
                    g.DrawPath(pen, gp);
            }

            int iconSz = Math.Max(12, S(14));
            float iconY = (h - iconSz) / 2f;
            StatusGlyphRenderer.DrawAnimated(
                g,
                new RectangleF(S(8), iconY, iconSz, iconSz),
                versionIconAnim,
                iconCol,
                versionIconPrevColor,
                now);
            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;

            Rectangle tr = new Rectangle(S(24), 0, Math.Max(S(20), w - S(30)), h);
            TextRenderer.DrawText(g, txt, FontHeaderUpdate, tr, txtCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void ToggleUpdateDropdown()
        {
            CloseHeaderPillTooltip();
            if (updateDropdown != null && !updateDropdown.IsDisposed)
            {
                updateDropdown.BeginClose();
                return;
            }
            if (Environment.TickCount64 - updateDropdownClosedAt < 250)
                return;

            if (WhatsNewDialog.HasUnseen())
            {
                WhatsNewDialog.MarkSeen();
                if (pendingSelfUpdate == null && updateBadgeTimer != null)
                    updateBadgeTimer.Stop();
            }

            GitHubReleaseInfo snap = pendingSelfUpdate;
            UpdateDropdownPopup dlg = new UpdateDropdownPopup(
                snap,
                delegate
                {
                    if (snap != null)
                        RunSelfUpdate(skipConfirm: true, preloadedRelease: snap);
                    else
                        RunSelfUpdate(skipConfirm: false);
                },
                delegate(string url) { OpenUrl(url); },
                delegate
                {
                    updateDropdown = null;
                    updateDropdownClosedAt = Environment.TickCount64;
                    if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                        btnHeaderUpdate.Invalidate();
                },
                currentVersionNotes: currentVersionReleaseNotes);

            updateDropdown = dlg;
            Control anchorCtrl = (lblPillYouTube != null && !lblPillYouTube.IsDisposed)
                ? (Control)lblPillYouTube
                : (Control)btnHeaderUpdate;
            Point rightBottom = anchorCtrl.PointToScreen(new Point(anchorCtrl.Width, anchorCtrl.Height + S(6)));
            dlg.ShowAnimatedAt(this, new Point(rightBottom.X - dlg.ScaledPopupWidth, rightBottom.Y));
            if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                btnHeaderUpdate.Invalidate();
        }

        void CloseUpdateDropdown(bool immediate = false)
        {
            UpdateDropdownPopup dlg = updateDropdown;
            if (dlg == null || dlg.IsDisposed) return;
            if (immediate) dlg.CloseImmediate();
            else dlg.BeginClose();
        }

        void StartUpdateBadgeAnimation()
        {
            if (pendingSelfUpdate != null)
                SetVersionBadgeState(VersionBadgeState.UpdateAvailable);
            else
                EnsureUpdateBadgeTimer();
            if (pendingSelfUpdate != null && navEntries.Count > 5 && navEntries[5].Button != null)
                navEntries[5].Button.Invalidate();
            if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                btnHeaderUpdate.Invalidate();
        }

        void StopUpdateBadgeAnimation()
        {
            pendingSelfUpdate = null;
            if (versionBadgeState == VersionBadgeState.UpdateAvailable)
                SetVersionBadgeState(VersionBadgeState.UpToDate);
            if (navEntries.Count > 5 && navEntries[5].Button != null && !navEntries[5].Button.IsDisposed)
                navEntries[5].Button.Invalidate();
            if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                btnHeaderUpdate.Invalidate();
        }

        void ProcessFoundSelfUpdate(GitHubReleaseInfo rel)
        {
            if (rel == null || string.IsNullOrEmpty(rel.CleanVersion)) return;
            bool newer = VersionManager.IsNewerVersion(rel.CleanVersion, SelfUpdater.CurrentVersion);
            if (!newer)
            {
                BeginUi(() => SetVersionBadgeState(VersionBadgeState.UpToDate));
                return;
            }

            bool autoUpd = Settings.GetBool("SelfAutoUpdate", true);
            if (autoUpd)
            {
                Log.Write("Автообновление Zapret Manager: найдена версия " + rel.TagName + " (текущая v" + SelfUpdater.CurrentVersion + ").", LogKind.Info);
                BeginUi(delegate
                {
                    pendingSelfUpdate = rel;
                    SetVersionBadgeState(VersionBadgeState.UpdateAvailable);
                    if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                        btnHeaderUpdate.Invalidate();
                    string msg = "Найдено обновление Zapret Manager " + rel.TagName + " — программа сейчас обновится и перезапустится…";
                    SetStatusText("Автообновление до " + rel.TagName + "…");
                    if (Visible && WindowState != FormWindowState.Minimized && toasts != null)
                        toasts.Show(msg, ToastKind.Info, durationMs: 6500);
                    else if (tray != null)
                        tray.ShowBalloonTip(4000, "Zapret Manager", msg, ToolTipIcon.Info);
                });

                Task.Run(async delegate
                {
                    await Task.Delay(1200).ConfigureAwait(false);
                    BeginUi(() => RunSelfUpdate(skipConfirm: true, preloadedRelease: rel, silentErrors: true));
                });
            }
            else
            {
                Log.Write("Доступна новая версия Zapret Manager: " + rel.TagName + " (автообновление отключено).", LogKind.Info);
                BeginUi(delegate
                {
                    pendingSelfUpdate = rel;
                    StartUpdateBadgeAnimation();

                    string msg = "Доступна новая версия Zapret Manager: " + rel.TagName + " (текущая v" + SelfUpdater.CurrentVersion + ").";
                    if (Visible && WindowState != FormWindowState.Minimized && toasts != null)
                    {
                        toasts.Show(msg, ToastKind.Info, durationMs: 9000, actionText: "Обновить сейчас",
                            onAction: delegate { RunSelfUpdate(skipConfirm: true, preloadedRelease: rel); });
                    }
                    else if (tray != null)
                    {
                        tray.ShowBalloonTip(4500, "Zapret Manager", msg, ToolTipIcon.Info);
                    }
                });
            }
        }

        void CheckSelfUpdateOnStartupAsync()
        {
            if (selfUpdateRunning) return;
            BeginUi(() => SetVersionBadgeState(VersionBadgeState.Checking));
            Task.Run(async delegate
            {
                try
                {
                    GitHubReleaseInfo rel = await SelfUpdater.CheckLatestAsync().ConfigureAwait(false);
                    if (rel == null || string.IsNullOrEmpty(rel.CleanVersion))
                    {
                        BeginUi(() => SetVersionBadgeState(VersionBadgeState.Unknown));
                        return;
                    }
                    if (VersionManager.CompareVersions(rel.CleanVersion, SelfUpdater.CurrentVersion) == 0 && !string.IsNullOrWhiteSpace(rel.ReleaseNotes))
                        currentVersionReleaseNotes = rel.ReleaseNotes;
                    ProcessFoundSelfUpdate(rel);
                }
                catch (Exception ex)
                {
                    Log.Write("Фоновая проверка обновлений Zapret Manager пропущена: " + ex.Message, LogKind.Warn);
                    BeginUi(() => SetVersionBadgeState(VersionBadgeState.Unknown));
                }
            });
        }

        void RunSelfUpdate(bool skipConfirm = false, GitHubReleaseInfo preloadedRelease = null, bool silentErrors = false)
        {
            if (selfUpdateRunning) return;
            selfUpdateRunning = true;
            BeginUi(() => SetVersionBadgeState(VersionBadgeState.Checking));
            SetStatusText("Проверка обновлений Zapret Manager…");
            Task.Run(async delegate
            {
                try
                {
                    GitHubReleaseInfo rel = preloadedRelease ?? await SelfUpdater.CheckLatestAsync().ConfigureAwait(false);
                    if (rel != null && VersionManager.CompareVersions(rel.CleanVersion, SelfUpdater.CurrentVersion) == 0 && !string.IsNullOrWhiteSpace(rel.ReleaseNotes))
                        currentVersionReleaseNotes = rel.ReleaseNotes;
                    bool newer = VersionManager.IsNewerVersion(rel.CleanVersion, SelfUpdater.CurrentVersion);
                    if (!newer)
                    {
                        BeginUi(delegate
                        {
                            StopUpdateBadgeAnimation();
                            SetStatusText("Zapret Manager актуален (v" + SelfUpdater.CurrentVersion + ")");
                            Notify("Установлена актуальная версия Zapret Manager (v" + SelfUpdater.CurrentVersion + ").", ToastKind.Info);
                        });
                        return;
                    }

                    if (!skipConfirm)
                    {
                        bool proceed = false;
                        if (IsDisposed || !IsHandleCreated) return;
                        try
                        {
                            Invoke((Action)delegate
                            {
                                if (IsDisposed) return;
                                proceed = Confirm("Доступна новая версия Zapret Manager: " + rel.TagName +
                                    " (текущая v" + SelfUpdater.CurrentVersion + ").\n\nСкачать и установить обновление автоматически?\nПриложение перезапустится.");
                            });
                        }
                        catch { return; }
                        if (!proceed)
                        {
                            BeginUi(delegate
                            {
                                SetVersionBadgeState(pendingSelfUpdate != null ? VersionBadgeState.UpdateAvailable : VersionBadgeState.Unknown);
                                SetStatusText("Обновление отменено");
                            });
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
                        SetVersionBadgeState(pendingSelfUpdate != null ? VersionBadgeState.UpdateAvailable : VersionBadgeState.Unknown);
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
                }
            });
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
        ToggleSwitch RegisterToggle(ToggleSwitch t) { allToggles.Add(t); return t; }
        LinkLabel RegisterLink(LinkLabel l) { allLinks.Add(l); return l; }
    }
}
