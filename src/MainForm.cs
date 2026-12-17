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

        readonly StringWriter logBuffer = new StringWriter();
        readonly object logLock = new object();

        CatPawButton btnCatPaw;
        CatBoxControl catBox;
        CatOverlayWindow catOverlay;

        const int SidebarWidth = 64;
        ToolTip sidebarTip;
        WindowTitleBar titleBar;
        ParticleHostPanel sidebarPanel;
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
        HeaderPillLabel lblPillDiscord;
        HeaderPillLabel lblPillYouTube;
        Panel btnHeaderUpdate;
        bool headerUpdateHovered;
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
        readonly Dictionary<ListViewItem, ProbeResult> probeRowResults = new Dictionary<ListViewItem, ProbeResult>();
        Panel pageBypass;
        AnimatedPowerButton btnHeroPower;
        Label lblHeroStatus;
        Label lblHeroDetail;
        Button btnStart, btnStop, btnRestart, btnInstall, btnRemove, btnSmartSelect;
        ListBox listStrategies;
        Panel pnlStratCols;
        int hoveredStrategyIdx = -1;
        HelpTooltipPopup bypassStrategyPopup;
        string bypassStrategyPopupKey;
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
        ComboBox cmbDnsPreset;
        Button btnDnsApply, btnDnsReset, btnTuneParamsStub;
        Label lblDnsStatus;
        Panel presetsStrip;
        Panel pnlPresetTrigger;
        bool presetTriggerHovered;
        Button btnPresetsWizard;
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
        ListView lvProbeDiscord;
        ListView lvProbeYouTube;
        ListView lvProbeBase;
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

        Panel pageLists;
        TextBox txtGeneralUser;
        TextBox txtExcludeUser;
        Button btnSaveGeneralUser, btnSaveExcludeUser;
        Label lblListsHint;

        Panel pageVersions;
        ListView lvVersions;
        Button btnVerAddArchive, btnVerAddFolder, btnVerAutoUpdate;
        Button btnVerActivate, btnVerOpenDir, btnVerDelete, btnVerRefresh;
        LinkLabel lnkFlowseal;
        ThemedProgressBar pbUpdate;
        Label lblUpdateStatus;
        CancellationTokenSource updateCts;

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

        Panel pageSettings;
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
        DateTime lastWatchdogNotify = DateTime.MinValue;
        string pendingSuggestedStrategy;

        Panel pageLog;
        RichTextBox txtLog;
        TerminalIconButton btnLogSave, btnLogClear, btnLogOpenDir;

        Panel pageAbout;
        PictureBox picAboutLogo;
        readonly List<LinkLabel> allLinks = new List<LinkLabel>();

        readonly List<Label> primaryLabels = new List<Label>();
        readonly List<Label> secondaryLabels = new List<Label>();
        readonly List<Button> allButtons = new List<Button>();
        readonly List<Panel> cardPanels = new List<Panel>();
        readonly List<Control> inputControls = new List<Control>();
        readonly List<CheckBox> allCheckBoxes = new List<CheckBox>();
        readonly List<ToggleSwitch> allToggles = new List<ToggleSwitch>();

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
                if (isHovered && !ClientRectangle.Contains(PointToClient(Control.MousePosition)))
                    isHovered = false;

                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                using (SolidBrush bgClear = new SolidBrush(p.BgSidebar))
                    g.FillRectangle(bgClear, ClientRectangle);

                if ((IsActive || isHovered) && Width > 6 && Height > 6)
                {
                    SmoothingMode prevSmooth = g.SmoothingMode;
                    PixelOffsetMode prevOffset = g.PixelOffsetMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float padX = Math.Max(2f, Theme.Scale(this, 4));
                    float padY = Math.Max(2f, Theme.Scale(this, 2));
                    RectangleF pillRect = new RectangleF(padX, padY, Width - padX * 2f, Height - padY * 2f);
                    float rad = Theme.Scale(this, 8);
                    using (GraphicsPath gp = Theme.CreateRoundedPath(pillRect, rad))
                    using (SolidBrush pillBr = new SolidBrush(IsActive ? p.BgSelected : p.BgHover))
                        g.FillPath(pillBr, gp);
                    g.SmoothingMode = prevSmooth;
                    g.PixelOffsetMode = prevOffset;
                }

                if (NavIcon != null)
                {
                    int iconX = Math.Max(0, (Width - NavIcon.Width) / 2);
                    int iconY = Math.Max(0, (Height - NavIcon.Height) / 2);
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
        const int WM_GETMINMAXINFO = 0x0024;
        const int WM_SIZING = 0x0214;
        const int WM_NCHITTEST = 0x0084;
        const int WM_ENTERSIZEMOVE = 0x0231;
        const int WM_EXITSIZEMOVE = 0x0232;
        const int WMSZ_LEFT = 1;
        const int WMSZ_RIGHT = 2;
        const int WMSZ_TOP = 3;
        const int WMSZ_TOPLEFT = 4;
        const int WMSZ_TOPRIGHT = 5;
        const int WMSZ_BOTTOM = 6;
        const int WMSZ_BOTTOMLEFT = 7;
        const int WMSZ_BOTTOMRIGHT = 8;
        const int HTCLIENT = 1;
        const int HTCAPTION = 2;
        const int HTLEFT = 10;
        const int HTRIGHT = 11;
        const int HTTOP = 12;
        const int HTTOPLEFT = 13;
        const int HTTOPRIGHT = 14;
        const int HTBOTTOM = 15;
        const int HTBOTTOMLEFT = 16;
        const int HTBOTTOMRIGHT = 17;
        const int HTTRANSPARENT = -1;
        const uint RDW_UPDATENOW = 0x0100;
        const uint RDW_ALLCHILDREN = 0x0080;

        [DllImport("user32.dll")]
        static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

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

            public HeaderPillLabel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                AutoSize = false;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw, true);

                MouseEnter += delegate { hovered = true; Invalidate(); };
                MouseLeave += delegate { hovered = false; Invalidate(); };
                VisibleChanged += delegate { if (!Visible) hovered = false; else Invalidate(); };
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
                    hovered = false;

                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                RectangleF rect = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                float rad = Math.Min(Theme.Scale(this, 6), Math.Min(rect.Width, rect.Height) / 2f);
                Color fill = hovered ? p.BgHover : p.BgCard;
                Color border = hovered ? p.Accent : p.Border;

                using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
                {
                    using (SolidBrush bg = new SolidBrush(fill))
                        g.FillPath(bg, gp);
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, gp);
                }

                int dotSz = Math.Max(4, Theme.Scale(this, 6));
                int dotX = Theme.Scale(this, 10);
                int dotY = (h - dotSz) / 2;
                Color dCol = DotColor != Color.Empty ? DotColor : ForeColor;
                using (SolidBrush dbr = new SolidBrush(dCol))
                    g.FillEllipse(dbr, dotX, dotY, dotSz, dotSz);

                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;

                int textLeft = dotX + dotSz + Theme.Scale(this, 5);
                Rectangle tr = new Rectangle(textLeft, 0, Math.Max(16, w - textLeft - Theme.Scale(this, 8)), h);
                TextRenderer.DrawText(g, Text ?? "", Font, tr, ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        sealed class WindowTitleBar : Control
        {
            readonly Form owner;
            int hoverIdx = -1;
            int pressedIdx = -1;
            Bitmap cachedBrandBmp;
            int cachedBrandSize;
            int cachedBrandAccent;

            int Sc(int px) { return Theme.Scale(this, px); }

            public WindowTitleBar(Form ownerForm)
            {
                owner = ownerForm;
                DoubleBuffered = true;
                TabStop = false;
                Dock = DockStyle.Top;
                Height = 34;
                BackColor = Theme.Current.BgMain;
                SetStyle(ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw, true);

                MouseMove += delegate(object s, MouseEventArgs e)
                {
                    int hit = HitButton(e.Location);
                    if (hit != hoverIdx)
                    {
                        hoverIdx = hit;
                        Invalidate();
                    }
                };
                MouseLeave += delegate
                {
                    if (hoverIdx != -1 || pressedIdx != -1)
                    {
                        hoverIdx = -1;
                        pressedIdx = -1;
                        Invalidate();
                    }
                };
                MouseDown += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button != MouseButtons.Left || owner == null) return;
                    int hit = HitButton(e.Location);
                    if (hit >= 0)
                    {
                        pressedIdx = hit;
                        Invalidate();
                    }
                };
                MouseUp += delegate(object s, MouseEventArgs e)
                {
                    int pIdx = pressedIdx;
                    int hit = HitButton(e.Location);
                    pressedIdx = -1;
                    Invalidate();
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
                    Point pt = PointToClient(new Point(
                        (int)(short)(m.LParam.ToInt64() & 0xFFFF),
                        (int)(short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
                    if (HitButton(pt) < 0)
                    {
                        m.Result = (IntPtr)HTTRANSPARENT;
                        return;
                    }
                }
                base.WndProc(ref m);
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

                int iconSz = Math.Max(14, Sc(18));
                int curArgb = p.Accent.ToArgb();
                if (cachedBrandBmp == null || cachedBrandSize != iconSz || cachedBrandAccent != curArgb)
                {
                    if (cachedBrandBmp != null) cachedBrandBmp.Dispose();
                    cachedBrandBmp = AppIcons.GetBrandBitmap(iconSz);
                    cachedBrandSize = iconSz;
                    cachedBrandAccent = curArgb;
                }

                int iconX = Sc(12);
                int iconY = Math.Max(0, (h - iconSz) / 2);
                if (cachedBrandBmp != null)
                    g.DrawImage(cachedBrandBmp, iconX, iconY, iconSz, iconSz);

                Rectangle rMin = GetButtonRect(0);
                int titleX = iconX + iconSz + Sc(8);
                using (Font tf = new Font("Segoe UI Semibold", 8.8f))
                {
                    TextRenderer.DrawText(g, "Zapret Manager", tf,
                        new Rectangle(titleX, 0, Math.Max(40, rMin.Left - titleX - Sc(10)), h),
                        p.TextSecondary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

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
                if (disposing && cachedBrandBmp != null)
                {
                    cachedBrandBmp.Dispose();
                    cachedBrandBmp = null;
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

        void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            if (hwnd == IntPtr.Zero) return;
            Screen scr = Screen.FromHandle(hwnd);
            Rectangle wa = scr.WorkingArea;
            Rectangle bnd = scr.Bounds;
            MINMAXINFO mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.ptMaxPosition.x = Math.Abs(wa.Left - bnd.Left);
            mmi.ptMaxPosition.y = Math.Abs(wa.Top - bnd.Top);
            mmi.ptMaxSize.x = wa.Width;
            mmi.ptMaxSize.y = wa.Height;
            int minW = MinimumSize.Width > 0 ? MinimumSize.Width : S(BaseMinWidth);
            int minH = MinimumSize.Height > 0 ? MinimumSize.Height : S(BaseMinHeight);
            minW = Math.Min(minW, Math.Max(640, wa.Width - 24));
            minH = Math.Min(minH, Math.Max(480, wa.Height - 24));
            mmi.ptMinTrackSize.x = minW;
            mmi.ptMinTrackSize.y = minH;
            Marshal.StructureToPtr(mmi, lParam, true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_GETMINMAXINFO)
            {
                base.WndProc(ref m);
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
                if (updateDropdown != null) CloseUpdateDropdown(immediate: true);
                if (presetDropdown != null) ClosePresetDropdown(immediate: true);
                if (presetTooltipPopup != null) ClosePresetTooltip();
                if (particleOverlay != null && !particleOverlay.IsDisposed) particleOverlay.SetDragSuspended(true);
                if (catOverlay != null && !catOverlay.IsDisposed) catOverlay.SetDragSuspended(true);
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == WM_EXITSIZEMOVE)
            {
                base.WndProc(ref m);
                if (particleOverlay != null && !particleOverlay.IsDisposed) particleOverlay.SetDragSuspended(false);
                if (catOverlay != null && !catOverlay.IsDisposed) catOverlay.SetDragSuspended(false);
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if ((int)m.Result == HTCLIENT)
                {
                    Point pt = PointToClient(new Point(
                        (int)(short)(m.LParam.ToInt64() & 0xFFFF),
                        (int)(short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
                    if (WindowState != FormWindowState.Maximized)
                    {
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
                    if ((int)m.Result == HTCLIENT && titleBar != null && !titleBar.IsDisposed && pt.Y < titleBar.Bottom)
                        m.Result = (IntPtr)HTCAPTION;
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

            BuildLayout();
            SizeChanged += delegate
            {
                Padding = WindowState == FormWindowState.Maximized ? Padding.Empty : new Padding(2);
                if (titleBar != null && !titleBar.IsDisposed) titleBar.Invalidate();
                Invalidate();
            };
            Move += delegate
            {
                if (updateDropdown != null) CloseUpdateDropdown(immediate: true);
                if (presetDropdown != null) ClosePresetDropdown(immediate: true);
                if (presetTooltipPopup != null) ClosePresetTooltip();
            };
            Resize += delegate { CloseUpdateDropdown(immediate: true); ClosePresetDropdown(immediate: true); ClosePresetTooltip(); };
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

            livePingTimer = new System.Windows.Forms.Timer { Interval = 25000 };
            livePingTimer.Tick += delegate { TickLivePing(); };
            UpdateLivePingSchedule();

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

            PositionHeaderPills();
            UpdateProbeAreaLayout();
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
                pageBypass.AutoScroll = true;
            if (sidebarNavPanel != null && currentPageIndex >= 0 && currentPageIndex < navEntries.Count)
            {
                Control activeBtn = navEntries[currentPageIndex].Button;
                float exactY = activeBtn.Top + (activeBtn.Height - 24f) / 2f;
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
                        StartUpdateBadgeAnimation();
                    }
                    else
                    {
                        ProcessFoundSelfUpdate(bootResult.PreloadedSelfUpdate);
                    }
                }
            }
            else if (Settings.GetBool("SelfAutoUpdate", true))
            {
                System.Windows.Forms.Timer tUpd = new System.Windows.Forms.Timer { Interval = 3000 };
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

            sidebarPanel = new ParticleHostPanel { Dock = DockStyle.Left, Width = SidebarWidth, Padding = new Padding(0) };
            sidebarPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawLine(pen, sidebarPanel.Width - 1, 0, sidebarPanel.Width - 1, sidebarPanel.Height);
            };

            sidebarFooter = new ParticleHostPanel { Dock = DockStyle.Bottom, Height = 68, Padding = new Padding(0) };
            btnSidePower = new AnimatedPowerButton
            {
                Location = new Point(13, 15),
                Size = new Size(38, 38)
            };
            btnSidePower.Click += delegate { ToggleBypassQuick(); };
            sidebarFooter.Controls.Add(btnSidePower);

            sidebarNavPanel = new ParticleHostPanel { Dock = DockStyle.Fill, Padding = new Padding(8, 8, 8, 6), AutoScroll = false };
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
            navAnimTimer = new System.Windows.Forms.Timer { Interval = 8 };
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
                sidebarNavPanel.Invalidate(new Rectangle(0, 0, S(12), sidebarNavPanel.Height));
            };

            sidebarPanel.Controls.Add(sidebarNavPanel);
            sidebarPanel.Controls.Add(sidebarFooter);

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

            lblPillYouTube = new HeaderPillLabel
            {
                Text = "YouTube: …",
                Font = new Font("Segoe UI Semibold", 8.6f),
                Size = new Size(134, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            lblPillYouTube.Click += delegate { SwitchPage(1); StartProbe(); };

            lblPillDiscord = new HeaderPillLabel
            {
                Text = "Discord: …",
                Font = new Font("Segoe UI Semibold", 8.6f),
                Size = new Size(134, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            lblPillDiscord.Click += delegate { SwitchPage(1); StartProbe(); };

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

            headerPanel.Controls.Add(lblPageTitle);
            headerPanel.Controls.Add(lblPageSubtitle);
            headerPanel.Controls.Add(btnHeaderUpdate);
            headerPanel.Controls.Add(lblPillDiscord);
            headerPanel.Controls.Add(lblPillYouTube);
            headerPanel.Resize += delegate { PositionHeaderPills(); };

            contentHost = new ParticleHostPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 14) };
            particleOverlay = new ParticleOverlayForm(this, particles) { OverlayOpacity = 0.54f };

            rightWrap.Controls.Add(contentHost);
            rightWrap.Controls.Add(headerPanel);

            Panel bodyWrap = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            bodyWrap.Controls.Add(rightWrap);
            bodyWrap.Controls.Add(sidebarPanel);

            Controls.Add(bodyWrap);
            Controls.Add(titleBar);
        }

        void PositionHeaderPills()
        {
            if (headerPanel == null || lblPillYouTube == null || lblPillDiscord == null || btnHeaderUpdate == null) return;
            int padR = S(20);
            int gap = S(8);
            int y = Math.Max(0, (headerPanel.ClientSize.Height - lblPillYouTube.Height) / 2);
            int xYt = headerPanel.ClientSize.Width - lblPillYouTube.Width - padR;
            int xDc = xYt - lblPillDiscord.Width - gap;
            int xUpd = xDc - btnHeaderUpdate.Width - gap;
            lblPillYouTube.Location = new Point(xYt, y);
            lblPillDiscord.Location = new Point(xDc, y);
            btnHeaderUpdate.Location = new Point(xUpd, y);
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
            SidebarNavButton svcNavBtn = navEntries[4].Button;
            svcNavBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                if (lastConflicts.Count > 0 && !conflictsIgnoredThisSession)
                {
                    int sz = S(12);
                    using (Bitmap warnIcon = AppIcons.RenderGlyph(GlyphKind.Warning, sz, Theme.Current.Warning))
                    {
                        int x = svcNavBtn.Width - sz - S(3);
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
                    int x = settingsNavBtn.Width - size - S(3);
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
            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            CloseBypassStrategyPopup();
            ClosePresetTooltip();
            ClosePresetDropdown(immediate: true);
            CloseUpdateDropdown(immediate: true);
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
            UpdateLivePingSchedule();
            if (index == 0)
            {
                if (listStrategies != null) listStrategies.Invalidate();
                if (pnlStratCols != null) pnlStratCols.Invalidate();
                UpdateStrategyInfo();
            }
            if (index == 2) LoadUserListsIntoUi();
            if (index == 3) RefreshVersionsList();
            if (index == 4) { RefreshServiceDetails(); ScanConflictsAsync(showToast: false); }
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
                float newTarget = activeBtn.Top + (activeBtn.Height - 24f) / 2f;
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
                    if (!navAnimTimer.Enabled) navAnimTimer.Start();
                }
                else
                {
                    navIndicatorY = navIndicatorTargetY;
                    navAnimTimer.Stop();
                    navAnimClock.Stop();
                }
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
            try { Icon = AppIcons.GetAppIcon(); } catch { }
            Invalidate();

            if (titleBar != null && !titleBar.IsDisposed)
            {
                titleBar.BackColor = p.BgMain;
                titleBar.Invalidate();
            }
            if (picAboutLogo != null && !picAboutLogo.IsDisposed)
            {
                Image oldLogo = picAboutLogo.Image;
                picAboutLogo.Image = AppIcons.GetBrandBitmap(Math.Max(52, picAboutLogo.Width));
                if (oldLogo != null) oldLogo.Dispose();
            }
            if (tray != null)
            {
                try { tray.Icon = AppIcons.GetTrayIcon(currentTrayIconState); } catch { }
            }

            sidebarPanel.BackColor = p.BgSidebar;
            sidebarPanel.Invalidate();
            sidebarNavPanel.BackColor = p.BgSidebar;
            sidebarFooter.BackColor = p.BgSidebar;

            headerPanel.BackColor = p.BgMain;
            contentHost.BackColor = p.BgMain;

            foreach (NavEntry e in navEntries)
                e.Page.BackColor = p.BgMain;

            foreach (Panel c in cardPanels)
            {
                c.BackColor = p.BgCard;
                c.Invalidate();
            }
            if (btnVerActivate != null && btnVerActivate.Parent != null)
            {
                btnVerActivate.Parent.BackColor = p.BgCard;
                btnVerActivate.Parent.Invalidate();
            }

            foreach (Label l in primaryLabels) l.ForeColor = p.TextPrimary;
            foreach (Label l in secondaryLabels) l.ForeColor = p.TextSecondary;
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

            if (txtLog != null)
            {
                txtLog.BackColor = p.LogBg;
                txtLog.ForeColor = p.TextPrimary;
            }
            if (btnLogSave != null) btnLogSave.RefreshTheme();
            if (btnLogClear != null) btnLogClear.RefreshTheme();
            if (btnLogOpenDir != null) btnLogOpenDir.RefreshTheme();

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
            if (lvProbeDiscord != null) lvProbeDiscord.Invalidate();
            if (lvProbeYouTube != null) lvProbeYouTube.Invalidate();
            if (lvProbeBase != null) lvProbeBase.Invalidate();
            if (pnlBaseNetBar != null) pnlBaseNetBar.Invalidate();
            if (listStrategies != null) listStrategies.Invalidate();
            if (pnlStratCols != null) pnlStratCols.Invalidate();
            if (lvStrategies != null) lvStrategies.Invalidate();
            if (lvVersions != null) lvVersions.Invalidate();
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
                RefreshDnsCardState(
                    isInitialLoad && bootResult != null ? bootResult.PreloadedDnsSummary : null,
                    isInitialLoad && bootResult != null ? bootResult.PreloadedDnsPresetId : null);
                UpdateFilterApplyButtons();

                chkProbeAuto.Checked = Settings.GetBool("ProbeEvery5Min", false);
                if (chkSelfAutoUpdate != null) chkSelfAutoUpdate.Checked = Settings.GetBool("SelfAutoUpdate", true);
                if (chkWatchdog != null) chkWatchdog.Checked = Settings.GetBool("SmartWatchdog", true);
                if (chkLivePing != null) chkLivePing.Checked = Settings.GetBool("LivePingEnabled", true);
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
                tray.Icon = AppIcons.GetTrayIcon(iconState);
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

        void UpdatePingPills()
        {
            ThemePalette p = Theme.Current;
            ApplyPillStyle(lblPillDiscord, "Discord", hasPingSnapshot, lastDiscordOk, lastDiscordMs, p);
            ApplyPillStyle(lblPillYouTube, "YouTube", hasPingSnapshot, lastYouTubeOk, lastYouTubeMs, p);
        }

        static void ApplyPillStyle(HeaderPillLabel pill, string name, bool ready, bool ok, long ms, ThemePalette p)
        {
            if (pill == null) return;
            pill.BackColor = p.BgCard;
            if (!ready)
            {
                pill.Text = name + ": …";
                pill.ForeColor = p.TextMuted;
                pill.DotColor = p.TextMuted;
            }
            else if (ok)
            {
                Color col = ms > 250 ? p.Warning : p.Success;
                pill.Text = name + ": " + (ms >= 0 ? ms + " мс" : "OK");
                pill.ForeColor = col;
                pill.DotColor = col;
            }
            else
            {
                pill.Text = name + ": нет";
                pill.ForeColor = p.Danger;
                pill.DotColor = p.Danger;
            }
            pill.Invalidate();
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

        internal void ShowFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            if (Theme.Current.HasParticles)
            {
                particles.Start();
                if (particleOverlay != null) particleOverlay.SyncVisibility();
            }
            if (WhatsNewDialog.HasUnseen() || pendingSelfUpdate != null)
                StartUpdateBadgeAnimation();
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
            Zapret.KillAllIsolatedTestProcesses();
            if (particleOverlay != null) particleOverlay.Dispose();
            if (catOverlay != null) catOverlay.Dispose();
            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            CloseBypassStrategyPopup();
            ClosePresetTooltip();
            ClosePresetDropdown(immediate: true);
            CloseUpdateDropdown(immediate: true);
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

            Color fill;
            Color border;
            Color dotCol;
            Color txtCol;
            string txt;
            float pulse = (float)(0.5 + 0.5 * Math.Sin(updateBadgePhase * 2.0));

            if (hasUpd)
            {
                fill = UiAnim.LerpColor(p.BgCard, p.Success, p.IsDark ? 0.22f : 0.16f);
                if (headerUpdateHovered || isOpen)
                    fill = UiAnim.LerpColor(fill, p.Success, 0.10f);
                border = UiAnim.LerpColor(p.Border, p.Success, 0.70f);
                dotCol = UiAnim.LerpColor(p.Success, Color.White, p.IsDark ? pulse * 0.45f : pulse * 0.25f);
                txtCol = p.Success;
                string tag = string.IsNullOrEmpty(pendingSelfUpdate.TagName) ? "Обновление" : pendingSelfUpdate.TagName;
                txt = tag + (isOpen ? " ▴" : " ▾");
            }
            else if (hasUnseen)
            {
                fill = UiAnim.LerpColor(p.BgCard, p.Accent, (p.IsDark ? 0.22f : 0.16f) + pulse * 0.12f);
                if (headerUpdateHovered || isOpen)
                    fill = UiAnim.LerpColor(fill, p.Accent, 0.10f);
                border = UiAnim.LerpColor(p.Border, p.Accent, 0.72f + pulse * 0.28f);
                dotCol = UiAnim.LerpColor(p.Accent, Color.White, p.IsDark ? pulse * 0.45f : pulse * 0.25f);
                txtCol = p.Accent;
                txt = "v" + SelfUpdater.CurrentVersion + (isOpen ? " ▴" : " ▾");
            }
            else
            {
                fill = headerUpdateHovered || isOpen ? p.BgHover : p.BgCard;
                border = headerUpdateHovered || isOpen ? p.Accent : p.Border;
                dotCol = p.Accent;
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

            int dotSz = S(7);
            int dotY = (h - dotSz) / 2;
            if (hasUpd || hasUnseen)
            {
                int glowPad = S(3);
                Color glowCol = Color.FromArgb(40 + (int)(pulse * 60), hasUpd ? p.Success : p.Accent);
                using (SolidBrush gbr = new SolidBrush(glowCol))
                    g.FillEllipse(gbr, S(10) - glowPad, dotY - glowPad, dotSz + glowPad * 2, dotSz + glowPad * 2);
            }
            using (SolidBrush dbr = new SolidBrush(dotCol))
                g.FillEllipse(dbr, S(10), dotY, dotSz, dotSz);
            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;

            using (Font f = new Font("Segoe UI Semibold", 8.5f))
            {
                Rectangle tr = new Rectangle(S(20), 0, Math.Max(S(20), w - S(26)), h);
                TextRenderer.DrawText(g, txt, f, tr, txtCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        void ToggleUpdateDropdown()
        {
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
            if (updateBadgeTimer == null)
            {
                updateBadgeTimer = new System.Windows.Forms.Timer { Interval = 25 };
                updateBadgeTimer.Tick += delegate
                {
                    if ((pendingSelfUpdate == null && !WhatsNewDialog.HasUnseen()) || IsDisposed)
                    {
                        updateBadgeTimer.Stop();
                        return;
                    }
                    updateBadgePhase += 0.16;
                    if (updateBadgePhase > Math.PI * 200.0) updateBadgePhase = 0.0;
                    if (pendingSelfUpdate != null && navEntries.Count > 5 && navEntries[5].Button != null && !navEntries[5].Button.IsDisposed)
                        navEntries[5].Button.Invalidate();
                    if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                        btnHeaderUpdate.Invalidate();
                };
            }
            if (!updateBadgeTimer.Enabled) updateBadgeTimer.Start();
            if (pendingSelfUpdate != null && navEntries.Count > 5 && navEntries[5].Button != null)
                navEntries[5].Button.Invalidate();
            if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                btnHeaderUpdate.Invalidate();
        }

        void StopUpdateBadgeAnimation()
        {
            pendingSelfUpdate = null;
            if (updateBadgeTimer != null) updateBadgeTimer.Stop();
            if (navEntries.Count > 5 && navEntries[5].Button != null && !navEntries[5].Button.IsDisposed)
                navEntries[5].Button.Invalidate();
            if (btnHeaderUpdate != null && !btnHeaderUpdate.IsDisposed)
                btnHeaderUpdate.Invalidate();
        }

        void ProcessFoundSelfUpdate(GitHubReleaseInfo rel)
        {
            if (rel == null || string.IsNullOrEmpty(rel.CleanVersion)) return;
            bool newer = VersionManager.IsNewerVersion(rel.CleanVersion, SelfUpdater.CurrentVersion);
            if (!newer) return;

            bool autoUpd = Settings.GetBool("SelfAutoUpdate", true);
            if (autoUpd)
            {
                Log.Write("Автообновление Zapret Manager: найдена версия " + rel.TagName + " (текущая v" + SelfUpdater.CurrentVersion + ").", LogKind.Info);
                BeginUi(delegate
                {
                    pendingSelfUpdate = rel;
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
            Task.Run(async delegate
            {
                try
                {
                    GitHubReleaseInfo rel = await SelfUpdater.CheckLatestAsync().ConfigureAwait(false);
                    if (rel == null || string.IsNullOrEmpty(rel.CleanVersion)) return;
                    if (VersionManager.CompareVersions(rel.CleanVersion, SelfUpdater.CurrentVersion) == 0 && !string.IsNullOrWhiteSpace(rel.ReleaseNotes))
                        currentVersionReleaseNotes = rel.ReleaseNotes;
                    ProcessFoundSelfUpdate(rel);
                }
                catch (Exception ex)
                {
                    Log.Write("Фоновая проверка обновлений Zapret Manager пропущена: " + ex.Message, LogKind.Warn);
                }
            });
        }

        void RunSelfUpdate(bool skipConfirm = false, GitHubReleaseInfo preloadedRelease = null, bool silentErrors = false)
        {
            if (selfUpdateRunning) return;
            selfUpdateRunning = true;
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
