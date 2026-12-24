using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class OnboardingOverlay : Form
    {
        readonly Form ownerForm;
        readonly Bitmap blurredBackdrop;
        readonly Bitmap logoBmp;
        readonly float dpiScale;
        readonly Rectangle cardRect;
        readonly Rectangle closeBtnRect;
        readonly Panel contentHost;
        readonly System.Windows.Forms.Timer overlayAnimTimer;
        readonly Stopwatch overlayClock = new Stopwatch();
        CancellationTokenSource workCts;

        float fadeProgress;
        bool opening = true;
        bool closing;
        bool closeHovered;
        int currentStep = 1;
        float stepperVisualPos = 1f;

        TextBox txtDataDir;
        Panel pnlCyrillicBox;
        Label lblCyrillicMsg;
        Button btnFixAscii;
        Button btnStep1Next;

        Label lblStep2Status;
        ProgressBar pbStep2;
        Label lblStep2Prog;
        Button btnStep2Download;
        Button btnStep2ImportArchive;
        Button btnStep2ImportFolder;
        Button btnStep2Back;
        Button btnStep2Next;
        bool step2Busy;
        bool selectedAutostart;

        Label lblStep3Status;
        Panel pnlStep3Box;
        ListBox lstStep3Conflicts;
        Label lblStep3Clean;
        Button btnStep3Unload;
        Button btnStep3Rescan;
        Button btnStep3Back;
        Button btnStep3Next;
        bool step3Scanning;
        readonly List<ConflictItem> step3Conflicts = new List<ConflictItem>();

        LiveTestHeaderPanel liveHeader;
        SeamlessTerminalPanel liveTerminal;
        Button btnLiveBack;
        Button btnLiveStop;
        Button btnLiveRetry;
        Button btnLiveNext;
        Button btnLiveToPresets;
        bool testRunning;

        readonly ToolTip stepTip = new ToolTip { InitialDelay = 200, ReshowDelay = 80, AutoPopDelay = 5000 };
        readonly Dictionary<string, Bitmap> conflictIconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        readonly List<BypassPreset> builtPresets = new List<BypassPreset>();
        int selectedPresetIndex = 0;
        FlowLayoutPanel presetsFlowPanel;
        readonly List<Panel> presetCardPanels = new List<Panel>();
        Button btnApplySelectedPreset;
        Button btnSaveWithoutApply;
        bool finishApplying;

        public bool PresetsChanged { get; private set; }
        public bool DataDirChanged { get; private set; }
        public bool AutostartChanged { get; private set; }
        public BypassPreset AppliedPreset { get; private set; }
        public List<ConflictItem> ScannedConflicts { get; private set; }

        int S(int px) { return (int)Math.Round(px * dpiScale); }

        public OnboardingOverlay(Form owner)
        {
            ownerForm = owner;
            selectedAutostart = Zapret.AutostartEnabled();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            Owner = ownerForm;
            Opacity = 0.0;

            dpiScale = Theme.GetDpiFactor(ownerForm ?? (Control)this);
            Point origin = ownerForm.PointToScreen(Point.Empty);
            Size clientSz = ownerForm.ClientSize;
            Bounds = new Rectangle(origin, clientSz);
            blurredBackdrop = Theme.CaptureBlurredClientBackdrop(ownerForm);
            logoBmp = AppIcons.GetBrandBitmap(Math.Max(32, S(34)));

            int cw = Math.Min(S(710), Math.Max(S(520), clientSz.Width - S(28)));
            int ch = Math.Min(S(540), Math.Max(S(410), clientSz.Height - S(28)));
            cw = Math.Min(cw, Math.Max(280, clientSz.Width - S(12)));
            ch = Math.Min(ch, Math.Max(240, clientSz.Height - S(12)));

            cardRect = new Rectangle((clientSz.Width - cw) / 2, (clientSz.Height - ch) / 2, cw, ch);
            closeBtnRect = new Rectangle(cardRect.Right - S(36), cardRect.Top + S(14), S(24), S(24));

            contentHost = new Panel
            {
                Location = new Point(cardRect.Left + S(22), cardRect.Top + S(82)),
                Size = new Size(Math.Max(S(240), cardRect.Width - S(44)), Math.Max(S(160), cardRect.Height - S(98))),
                BackColor = Theme.Current.BgMain
            };
            Controls.Add(contentHost);

            overlayAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
            overlayAnimTimer.Tick += OnOverlayAnimTick;

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape && currentStep != 6 && !step2Busy && !testRunning && !finishApplying)
                    SkipToFinish();
            };
            MouseMove += OnOverlayMouseMove;
            MouseClick += OnOverlayMouseClick;

            Shown += delegate
            {
                opening = true;
                closing = false;
                fadeProgress = 0f;
                Opacity = 0.0;
                overlayClock.Restart();
                overlayAnimTimer.Start();
                ShowStep1Path();
            };
        }

        void OnOverlayAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed) return;

            bool keepRunning = false;

            float stepDiff = currentStep - stepperVisualPos;
            if (Math.Abs(stepDiff) > 0.008f)
            {
                stepperVisualPos += stepDiff * 0.22f;
                Invalidate(new Rectangle(cardRect.Left, cardRect.Top, cardRect.Width, S(76)));
                keepRunning = true;
            }
            else if (stepperVisualPos != currentStep)
            {
                stepperVisualPos = currentStep;
                Invalidate(new Rectangle(cardRect.Left, cardRect.Top, cardRect.Width, S(76)));
            }

            if (opening && !closing)
            {
                double t = Math.Min(1.0, overlayClock.Elapsed.TotalMilliseconds / 260.0);
                double inv = 1.0 - t;
                fadeProgress = (float)(1.0 - inv * inv * inv);
                Opacity = fadeProgress;
                if (t >= 1.0)
                {
                    opening = false;
                    Opacity = 1.0;
                }
                else
                {
                    keepRunning = true;
                }
            }
            else if (closing)
            {
                double t = Math.Min(1.0, overlayClock.Elapsed.TotalMilliseconds / 380.0);
                double inv = 1.0 - t;
                double ease = inv * inv * inv;
                Opacity = Math.Max(0.0, ease);
                if (t >= 1.0)
                {
                    Opacity = 0.0;
                    overlayAnimTimer.Stop();
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
                keepRunning = true;
            }

            if (!keepRunning)
                overlayAnimTimer.Stop();
        }

        void EnsureAnimTimerRunning()
        {
            if (!IsDisposed && !overlayAnimTimer.Enabled)
                overlayAnimTimer.Start();
        }

        void BeginFadeOutAndClose()
        {
            if (closing || IsDisposed) return;
            closing = true;
            opening = false;
            overlayClock.Restart();
            EnsureAnimTimerRunning();
        }

        void OnOverlayMouseMove(object sender, MouseEventArgs e)
        {
            if (closing || currentStep == 6) return;
            bool nextClose = closeBtnRect.Contains(e.Location) && !step2Busy && !testRunning && !finishApplying;
            if (nextClose != closeHovered)
            {
                closeHovered = nextClose;
                Cursor = closeHovered ? Cursors.Hand : Cursors.Default;
                stepTip.SetToolTip(this, closeHovered ? "Пропустить мастер настройки" : "");
                Invalidate(Rectangle.Inflate(closeBtnRect, 4, 4));
            }
        }

        void SafeUi(Action action)
        {
            if (action == null || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (!IsDisposed) action();
                });
            }
            catch { }
        }

        void DisposeWorkCts()
        {
            CancellationTokenSource cts = Interlocked.Exchange(ref workCts, null);
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && (step2Busy || testRunning || finishApplying))
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }

        void OnOverlayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || closing || currentStep == 6) return;
            if (step2Busy || testRunning || finishApplying) return;
            if (closeBtnRect.Contains(e.Location))
                SkipToFinish();
        }

        Bitmap CaptureContentHostSnapshot()
        {
            if (contentHost.Controls.Count == 0 || contentHost.ClientSize.Width < 10 || contentHost.ClientSize.Height < 10)
                return null;
            try
            {
                Bitmap bmp = new Bitmap(contentHost.ClientSize.Width, contentHost.ClientSize.Height, PixelFormat.Format24bppRgb);
                contentHost.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (liveTerminal != null && !liveTerminal.IsDisposed && liveTerminal.Visible)
                liveTerminal.ScrollByDelta(e.Delta);
        }

        void ClearContentHost()
        {
            while (contentHost.Controls.Count > 0)
            {
                Control c = contentHost.Controls[0];
                contentHost.Controls.RemoveAt(0);
                c.Dispose();
            }
        }

        void TransitionToStep(int step, Action buildContent, bool animateCrossfade = true)
        {
            Bitmap snap = (animateCrossfade && IsHandleCreated && contentHost.Visible) ? CaptureContentHostSnapshot() : null;
            currentStep = step;
            EnsureAnimTimerRunning();
            Invalidate(new Rectangle(cardRect.Left, cardRect.Top, cardRect.Width, S(76)));

            contentHost.SuspendLayout();
            try
            {
                ClearContentHost();
                buildContent();
                if (snap != null)
                {
                    StepCrossfadePanel fader = new StepCrossfadePanel(snap, S(12));
                    contentHost.Controls.Add(fader);
                    fader.BringToFront();
                    fader.StartFade();
                }
            }
            finally
            {
                contentHost.ResumeLayout(true);
            }
        }

        void ShowStep1Path(bool animate = false)
        {
            TransitionToStep(1, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;

                Label lblHead = new Label
                {
                    Text = "Папка установки Zapret и хранения настроек",
                    Font = new Font("Segoe UI Semibold", 11.2f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(0, S(4)),
                    Size = new Size(w, S(26))
                };

                Label lblDesc = new Label
                {
                    Text = "Выберите папку, где будут храниться скачанные сборки Flowseal/zapret, конфиги, статистика стратегий и готовые пресеты. По умолчанию используется LocalAppData.",
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(0, S(34)),
                    Size = new Size(w, S(40))
                };

                Panel pathCard = Theme.CreateCard(12);
                pathCard.Location = new Point(0, S(86));
                pathCard.Size = new Size(w, S(78));
                pathCard.BackColor = p.BgCard;

                Label lblPathCap = new Label
                {
                    Text = "Активная папка данных:",
                    Font = new Font("Segoe UI Semibold", 8.9f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(S(14), S(12)),
                    AutoSize = true
                };

                Button btnBrowse = Theme.CreateButton("Обзор…");
                btnBrowse.Size = new Size(S(102), S(28));
                btnBrowse.Location = new Point(w - S(116), S(36));

                txtDataDir = new TextBox
                {
                    Location = new Point(S(19), S(40)),
                    Size = new Size(Math.Max(S(150), btnBrowse.Left - S(36)), S(20)),
                    Font = new Font("Consolas", 9.1f),
                    BackColor = p.BgInput,
                    ForeColor = p.TextPrimary,
                    BorderStyle = BorderStyle.None,
                    AutoSize = false,
                    Text = Zapret.ManagerDataDir.TrimEnd('\\')
                };

                btnBrowse.Click += delegate
                {
                    using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                    {
                        fbd.Description = "Выберите папку для хранения Zapret и настроек (рекомендуется путь без кириллицы)";
                        fbd.UseDescriptionForTitle = true;
                        if (!string.IsNullOrWhiteSpace(txtDataDir.Text) && Directory.Exists(txtDataDir.Text.Trim()))
                            fbd.SelectedPath = txtDataDir.Text.Trim();
                        if (fbd.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(fbd.SelectedPath))
                            txtDataDir.Text = fbd.SelectedPath.Trim();
                    }
                };

                pathCard.Paint += delegate(object s, PaintEventArgs e)
                {
                    if (txtDataDir == null || txtDataDir.IsDisposed) return;
                    Rectangle box = txtDataDir.Bounds;
                    box.Inflate(S(5), S(4));
                    ThemePalette cur = Theme.Current;
                    using (SolidBrush br = new SolidBrush(cur.BgInput))
                        e.Graphics.FillRectangle(br, box);
                    using (Pen pen = new Pen(cur.Border, 1f))
                        e.Graphics.DrawRectangle(pen, box);
                };

                pathCard.Controls.Add(lblPathCap);
                pathCard.Controls.Add(txtDataDir);
                pathCard.Controls.Add(btnBrowse);

                pnlCyrillicBox = new Panel
                {
                    Location = new Point(0, S(178)),
                    Size = new Size(w, S(94)),
                    BackColor = p.BgCard
                };
                pnlCyrillicBox.Paint += delegate(object s, PaintEventArgs e)
                {
                    bool bad = Zapret.PathContainsCyrillic(txtDataDir.Text);
                    Color barCol = bad ? p.Warning : p.Success;
                    using (SolidBrush br = new SolidBrush(barCol))
                        e.Graphics.FillRectangle(br, 0, 0, Math.Max(3, S(4)), pnlCyrillicBox.Height);
                    using (Pen pen = new Pen(bad ? Color.FromArgb(145, p.Warning) : p.Border, 1f))
                        e.Graphics.DrawRectangle(pen, 0, 0, pnlCyrillicBox.Width - 1, pnlCyrillicBox.Height - 1);
                };

                lblCyrillicMsg = new Label
                {
                    Location = new Point(S(14), S(12)),
                    Size = new Size(w - S(28), S(38)),
                    Font = new Font("Segoe UI", 8.8f),
                    BackColor = Color.Transparent
                };

                btnFixAscii = Theme.CreateButton("Выбрать путь без кириллицы (C:\\ProgramData\\ZapretManager)");
                btnFixAscii.Size = new Size(Math.Min(w - S(28), S(416)), S(28));
                btnFixAscii.Location = new Point(S(14), S(54));
                btnFixAscii.Font = new Font("Segoe UI Semibold", 8.4f);
                btnFixAscii.Click += delegate
                {
                    txtDataDir.Text = Zapret.RecommendedAsciiDataDir.TrimEnd('\\');
                };

                pnlCyrillicBox.Controls.Add(lblCyrillicMsg);
                pnlCyrillicBox.Controls.Add(btnFixAscii);

                Action updatePathWarning = delegate
                {
                    bool bad = Zapret.PathContainsCyrillic(txtDataDir.Text);
                    if (bad)
                    {
                        lblCyrillicMsg.Text = "В пути найдена кириллица — драйвер WinDivert и служба Windows могут работать нестабильно. Рекомендуется выбрать путь без кириллицы (пример: C:\\Program Files\\ZapretManager или C:\\ProgramData\\ZapretManager).";
                        lblCyrillicMsg.ForeColor = p.Warning;
                        lblCyrillicMsg.Height = S(52);
                        pnlCyrillicBox.Height = S(106);
                        btnFixAscii.Visible = true;
                    }
                    else
                    {
                        lblCyrillicMsg.Text = "✓ Путь без кириллицы — полностью совместим с WinDivert и службой Windows.";
                        lblCyrillicMsg.ForeColor = p.Success;
                        lblCyrillicMsg.Height = S(26);
                        pnlCyrillicBox.Height = S(50);
                        btnFixAscii.Visible = false;
                    }
                    pnlCyrillicBox.Invalidate();
                };
                txtDataDir.TextChanged += delegate { updatePathWarning(); };
                updatePathWarning();

                int footY = h - S(46);
                btnStep1Next = CreateArrowStepButton(isNext: true, "Далее");
                btnStep1Next.Location = new Point(w - btnStep1Next.Width, footY);
                btnStep1Next.Click += delegate { OnStep1NextClicked(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblDesc);
                contentHost.Controls.Add(pathCard);
                contentHost.Controls.Add(pnlCyrillicBox);
                contentHost.Controls.Add(btnStep1Next);
            }, animateCrossfade: animate);
        }

        void OnStep1NextClicked()
        {
            string entered = (txtDataDir.Text ?? "").Trim();
            string current = Zapret.ManagerDataDir.TrimEnd('\\');
            if (!string.Equals(entered.TrimEnd('\\'), current, StringComparison.OrdinalIgnoreCase))
            {
                string err;
                if (!Zapret.SetManagerDataDir(entered, migrateExisting: true, out err))
                {
                    ModernConfirmDialog.Show(this, err, "Папка данных");
                    return;
                }
                DataDirChanged = true;
            }
            ShowStep2Autostart();
        }

        Button CreateArrowStepButton(bool isNext, string tipText)
        {
            Button b = Theme.CreateButton("", primary: isNext);
            b.Size = new Size(S(48), S(34));
            if (b is ModernButton mb)
            {
                mb.LeadingGlyph = isNext ? GlyphKind.ArrowRight : GlyphKind.ArrowLeft;
                if (!isNext) mb.AccentGlyph = true;
            }
            stepTip.SetToolTip(b, tipText);
            return b;
        }

        void ClearConflictIconCache()
        {
            foreach (Bitmap bmp in conflictIconCache.Values)
            {
                if (bmp != null) bmp.Dispose();
            }
            conflictIconCache.Clear();
        }

        Bitmap GetConflictItemIcon(ConflictItem item)
        {
            if (item == null) return null;
            string key = (item.ExecutablePath ?? "") + "|" + item.Type;
            Bitmap cached;
            if (conflictIconCache.TryGetValue(key, out cached)) return cached;

            Bitmap bmp = null;
            if (!string.IsNullOrWhiteSpace(item.ExecutablePath) && File.Exists(item.ExecutablePath))
            {
                try
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(item.ExecutablePath))
                    {
                        if (ico != null)
                        {
                            int sz = Math.Max(16, S(16));
                            bmp = new Bitmap(sz, sz);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.DrawIcon(ico, new Rectangle(0, 0, sz, sz));
                            }
                        }
                    }
                }
                catch { bmp = null; }
            }
            if (bmp == null)
            {
                GlyphKind kind = item.Type == ConflictType.Service ? GlyphKind.Service : GlyphKind.Warning;
                bmp = AppIcons.RenderGlyph(kind, Math.Max(16, S(16)), Theme.Current.Warning);
            }
            conflictIconCache[key] = bmp;
            return bmp;
        }

        void RefreshStep2StatusUi()
        {
            if (lblStep2Status == null || lblStep2Status.IsDisposed) return;
            ThemePalette p = Theme.Current;
            bool hasVer = Zapret.HasActiveVersion;
            if (hasVer)
            {
                lblStep2Status.Text = "✓ Установлена и активна версия: zapret v" + Zapret.LocalVersion + "\r\nПуть: " + Zapret.Root.TrimEnd('\\');
                lblStep2Status.ForeColor = p.Success;
                btnStep2Download.Text = "Обновить / скачать последнюю с GitHub";
            }
            else
            {
                lblStep2Status.Text = "Версия Zapret ещё не установлена в выбранную папку.\r\nСкачайте официальный релиз Flowseal с GitHub или импортируйте готовый архив / папку.";
                lblStep2Status.ForeColor = p.Warning;
                btnStep2Download.Text = "Скачать актуальный Flowseal с GitHub";
            }
        }

        void SetStep2Busy(bool busy, string initialStatus = "")
        {
            step2Busy = busy;
            btnStep2Download.Enabled = !busy;
            btnStep2ImportArchive.Enabled = !busy;
            btnStep2ImportFolder.Enabled = !busy;
            btnStep2Back.Enabled = !busy;
            btnStep2Next.Enabled = !busy;
            pbStep2.Visible = busy;
            pbStep2.Value = 0;
            lblStep2Prog.Visible = busy;
            lblStep2Prog.Text = initialStatus;
            Invalidate(new Rectangle(cardRect.Left, cardRect.Top, cardRect.Width, S(76)));
        }

        void ShowStep2InstallZapret()
        {
            TransitionToStep(3, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;

                Label lblHead = new Label
                {
                    Text = "Установка или импорт Zapret (Flowseal)",
                    Font = new Font("Segoe UI Semibold", 11.2f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(0, S(4)),
                    Size = new Size(w, S(26))
                };

                Label lblDesc = new Label
                {
                    Text = "Программа не содержит встроенных бинарников zapret. Установите актуальную сборку Flowseal в пару кликов или подключите уже скачанную:",
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(0, S(34)),
                    Size = new Size(w, S(38))
                };

                Panel statusCard = Theme.CreateCard(12);
                statusCard.Location = new Point(0, S(80));
                statusCard.Size = new Size(w, S(68));
                statusCard.BackColor = p.BgCard;

                lblStep2Status = new Label
                {
                    Location = new Point(S(14), S(10)),
                    Size = new Size(w - S(28), S(48)),
                    Font = new Font("Segoe UI Semibold", 8.9f),
                    AutoEllipsis = true
                };
                statusCard.Controls.Add(lblStep2Status);

                Panel actionsCard = Theme.CreateCard(12);
                actionsCard.Location = new Point(0, S(158));
                actionsCard.Size = new Size(w, S(148));
                actionsCard.BackColor = p.BgCard;

                btnStep2Download = Theme.CreateButton("Скачать актуальный Flowseal с GitHub", primary: !Zapret.HasActiveVersion);
                btnStep2Download.Location = new Point(S(14), S(14));
                btnStep2Download.Size = new Size(w - S(28), S(36));
                if (btnStep2Download is ModernButton mbS2Dl) mbS2Dl.LeadingGlyph = GlyphKind.Download;
                btnStep2Download.Click += delegate { RunStep2DownloadAsync(); };

                int halfW = (w - S(38)) / 2;
                btnStep2ImportArchive = Theme.CreateButton("Импорт архива (.zip / .rar / .7z)");
                btnStep2ImportArchive.Location = new Point(S(14), S(60));
                btnStep2ImportArchive.Size = new Size(halfW, S(32));
                if (btnStep2ImportArchive is ModernButton mbS2Arc) mbS2Arc.LeadingGlyph = GlyphKind.Package;
                btnStep2ImportArchive.Click += delegate { RunStep2ImportArchiveAsync(); };

                btnStep2ImportFolder = Theme.CreateButton("Импорт из распакованной папки");
                btnStep2ImportFolder.Location = new Point(S(24) + halfW, S(60));
                btnStep2ImportFolder.Size = new Size(w - S(14) - (S(24) + halfW), S(32));
                if (btnStep2ImportFolder is ModernButton mbS2Dir) mbS2Dir.LeadingGlyph = GlyphKind.FolderPlus;
                btnStep2ImportFolder.Click += delegate { RunStep2ImportFolderAsync(); };

                pbStep2 = new ProgressBar
                {
                    Location = new Point(S(14), S(104)),
                    Size = new Size(w - S(28), S(14)),
                    Style = ProgressBarStyle.Continuous,
                    Visible = false
                };
                lblStep2Prog = new Label
                {
                    Location = new Point(S(14), S(122)),
                    Size = new Size(w - S(28), S(18)),
                    Font = new Font("Segoe UI", 8.2f),
                    ForeColor = p.TextSecondary,
                    Visible = false
                };

                actionsCard.Controls.Add(btnStep2Download);
                actionsCard.Controls.Add(btnStep2ImportArchive);
                actionsCard.Controls.Add(btnStep2ImportFolder);
                actionsCard.Controls.Add(pbStep2);
                actionsCard.Controls.Add(lblStep2Prog);

                RefreshStep2StatusUi();

                int footY = h - S(46);
                btnStep2Back = CreateArrowStepButton(isNext: false, "Назад");
                btnStep2Back.Location = new Point(0, footY);
                btnStep2Back.Click += delegate { ShowStep2Autostart(); };

                btnStep2Next = CreateArrowStepButton(isNext: true, "Далее");
                btnStep2Next.Location = new Point(w - btnStep2Next.Width, footY);
                btnStep2Next.Click += delegate { ShowStep3Conflicts(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblDesc);
                contentHost.Controls.Add(statusCard);
                contentHost.Controls.Add(actionsCard);
                contentHost.Controls.Add(btnStep2Back);
                contentHost.Controls.Add(btnStep2Next);
            });
        }

        async void RunStep2DownloadAsync()
        {
            if (step2Busy) return;
            SetStep2Busy(true, "Запрос последнего релиза с GitHub…");
            workCts = new CancellationTokenSource();
            try
            {
                Progress<int> prog = new Progress<int>(pct =>
                {
                    if (!IsDisposed && !pbStep2.IsDisposed)
                        pbStep2.Value = Math.Max(0, Math.Min(100, pct));
                });
                Action<string> statusCb = txt =>
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((Action)delegate
                    {
                        if (!IsDisposed && !lblStep2Prog.IsDisposed)
                            lblStep2Prog.Text = txt;
                    });
                };
                await VersionManager.DownloadAndInstallLatestAsync(prog, statusCb, workCts.Token);
                DataDirChanged = true;
                SetStep2Busy(false);
                RefreshStep2StatusUi();
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetStep2Busy(false);
                    lblStep2Status.Text = "Ошибка загрузки с GitHub: " + ex.Message;
                    lblStep2Status.ForeColor = Theme.Current.Danger;
                }
            }
            finally
            {
                if (workCts != null) { workCts.Dispose(); workCts = null; }
            }
        }

        async void RunStep2ImportArchiveAsync()
        {
            if (step2Busy) return;
            using (OpenFileDialog d = new OpenFileDialog
            {
                Title = "Выберите архив Flowseal/zapret-discord-youtube",
                Filter = "Архивы (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|Все файлы (*.*)|*.*"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string file = d.FileName;
                SetStep2Busy(true, "Распаковка архива…");
                pbStep2.Style = ProgressBarStyle.Marquee;
                try
                {
                    await Task.Run(delegate
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromArchive(file, s =>
                        {
                            if (!IsDisposed && IsHandleCreated)
                                BeginInvoke((Action)delegate { if (!lblStep2Prog.IsDisposed) lblStep2Prog.Text = s; });
                        });
                        VersionManager.SelectVersion(v);
                    });
                    DataDirChanged = true;
                    if (IsDisposed) return;
                    pbStep2.Style = ProgressBarStyle.Continuous;
                    SetStep2Busy(false);
                    RefreshStep2StatusUi();
                }
                catch (Exception ex)
                {
                    if (!IsDisposed)
                    {
                        pbStep2.Style = ProgressBarStyle.Continuous;
                        SetStep2Busy(false);
                        lblStep2Status.Text = "Ошибка импорта архива: " + ex.Message;
                        lblStep2Status.ForeColor = Theme.Current.Danger;
                    }
                }
            }
        }

        async void RunStep2ImportFolderAsync()
        {
            if (step2Busy) return;
            using (FolderBrowserDialog d = new FolderBrowserDialog
            {
                Description = "Выберите распакованную папку zapret-discord-youtube",
                UseDescriptionForTitle = true
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(d.SelectedPath)) return;
                string dir = d.SelectedPath;
                SetStep2Busy(true, "Копирование и проверка папки Zapret…");
                pbStep2.Style = ProgressBarStyle.Marquee;
                try
                {
                    await Task.Run(delegate
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromFolder(dir, copyToManaged: true);
                        VersionManager.SelectVersion(v);
                    });
                    DataDirChanged = true;
                    if (IsDisposed) return;
                    pbStep2.Style = ProgressBarStyle.Continuous;
                    SetStep2Busy(false);
                    RefreshStep2StatusUi();
                }
                catch (Exception ex)
                {
                    if (!IsDisposed)
                    {
                        pbStep2.Style = ProgressBarStyle.Continuous;
                        SetStep2Busy(false);
                        lblStep2Status.Text = "Ошибка импорта папки: " + ex.Message;
                        lblStep2Status.ForeColor = Theme.Current.Danger;
                    }
                }
            }
        }

        void ShowStep3Conflicts()
        {
            TransitionToStep(4, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;

                Label lblHead = new Label
                {
                    Text = "Проверка конфликтов (VPN, прокси и другие обходы)",
                    Font = new Font("Segoe UI Semibold", 11.2f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(0, S(4)),
                    Size = new Size(w, S(26))
                };

                Label lblDesc = new Label
                {
                    Text = "Перед проверкой стратегий важно убедиться, что сторонние VPN, прокси-клиенты или старые драйверы WinDivert не мешают тесту и не искажают результаты:",
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(0, S(34)),
                    Size = new Size(w, S(38))
                };

                lblStep3Status = new Label
                {
                    Text = "Сканирование процессов, служб и системного прокси…",
                    Font = new Font("Segoe UI Semibold", 9.2f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(0, S(80)),
                    Size = new Size(w, S(22))
                };

                pnlStep3Box = Theme.CreateCard(12);
                pnlStep3Box.Location = new Point(0, S(108));
                pnlStep3Box.Size = new Size(w, Math.Max(S(120), h - S(218)));
                pnlStep3Box.BackColor = p.BgCard;

                lstStep3Conflicts = new ListBox
                {
                    Location = new Point(S(12), S(12)),
                    Size = new Size(w - S(24), Math.Max(S(80), pnlStep3Box.Height - S(24))),
                    BorderStyle = BorderStyle.None,
                    BackColor = p.BgInput,
                    ForeColor = p.TextPrimary,
                    Font = new Font("Segoe UI", 9.0f),
                    DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = S(28),
                    Visible = false
                };
                lstStep3Conflicts.DrawItem += delegate(object s, DrawItemEventArgs e)
                {
                    if (e.Index < 0 || e.Index >= lstStep3Conflicts.Items.Count) return;
                    ThemePalette cur = Theme.Current;
                    bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                    using (SolidBrush bg = new SolidBrush(sel ? cur.BgHover : cur.BgInput))
                        e.Graphics.FillRectangle(bg, e.Bounds);

                    ConflictItem item = lstStep3Conflicts.Items[e.Index] as ConflictItem;
                    string label = item != null ? item.DisplayLabel() : lstStep3Conflicts.Items[e.Index].ToString();
                    int padL = S(8);
                    Bitmap ico = item != null ? GetConflictItemIcon(item) : null;
                    int tx = e.Bounds.X + padL;
                    if (ico != null)
                    {
                        int iy = e.Bounds.Y + (e.Bounds.Height - ico.Height) / 2;
                        e.Graphics.DrawImage(ico, tx, iy, ico.Width, ico.Height);
                        tx += ico.Width + S(8);
                    }
                    TextRenderer.DrawText(e.Graphics, label, lstStep3Conflicts.Font,
                        new Rectangle(tx, e.Bounds.Y, Math.Max(20, e.Bounds.Right - tx - S(6)), e.Bounds.Height),
                        cur.TextPrimary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                };

                lblStep3Clean = new Label
                {
                    Location = new Point(S(16), S(16)),
                    Size = new Size(w - S(32), pnlStep3Box.Height - S(32)),
                    Font = new Font("Segoe UI Semibold", 9.6f),
                    ForeColor = p.TextMuted,
                    Text = "Идёт проверка…",
                    TextAlign = ContentAlignment.MiddleCenter
                };

                pnlStep3Box.Controls.Add(lstStep3Conflicts);
                pnlStep3Box.Controls.Add(lblStep3Clean);

                int actionY = pnlStep3Box.Bottom + S(8);
                btnStep3Unload = Theme.CreateButton("Выгрузить конфликты", customAccent: Color.FromArgb(220, 38, 38));
                btnStep3Unload.Size = new Size(S(198), S(30));
                btnStep3Unload.Location = new Point(0, actionY);
                if (btnStep3Unload is ModernButton mbS3Unl) mbS3Unl.LeadingGlyph = GlyphKind.Upload;
                btnStep3Unload.Visible = false;
                btnStep3Unload.Click += delegate { RunStep3UnloadConflictsAsync(); };

                btnStep3Rescan = Theme.CreateButton("Проверить снова");
                btnStep3Rescan.Size = new Size(S(160), S(30));
                btnStep3Rescan.Location = new Point(S(208), actionY);
                if (btnStep3Rescan is ModernButton mbS3Ref) mbS3Ref.LeadingGlyph = GlyphKind.Refresh;
                btnStep3Rescan.Enabled = false;
                btnStep3Rescan.Click += delegate { RunStep3ScanAsync(); };

                int footY = h - S(46);
                btnStep3Back = CreateArrowStepButton(isNext: false, "Назад");
                btnStep3Back.Location = new Point(0, footY);
                btnStep3Back.Click += delegate { ShowStep2InstallZapret(); };

                btnStep3Next = CreateArrowStepButton(isNext: true, "Далее");
                btnStep3Next.Location = new Point(w - btnStep3Next.Width, footY);
                btnStep3Next.Click += delegate { ShowStep4Offer(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblDesc);
                contentHost.Controls.Add(lblStep3Status);
                contentHost.Controls.Add(pnlStep3Box);
                contentHost.Controls.Add(btnStep3Unload);
                contentHost.Controls.Add(btnStep3Rescan);
                contentHost.Controls.Add(btnStep3Back);
                contentHost.Controls.Add(btnStep3Next);

                RunStep3ScanAsync();
            });
        }

        async void RunStep3ScanAsync()
        {
            if (step3Scanning) return;
            step3Scanning = true;
            btnStep3Rescan.Enabled = false;
            btnStep3Unload.Enabled = false;
            lblStep3Status.Text = "Сканирование активных процессов, служб и прокси…";
            lblStep3Status.ForeColor = Theme.Current.TextSecondary;

            List<ConflictItem> found = new List<ConflictItem>();
            try
            {
                found = await Task.Run(() => ConflictDetector.Scan()).ConfigureAwait(false);
            }
            catch { }

            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((Action)delegate
            {
                step3Scanning = false;
                if (IsDisposed || currentStep != 4) return;
                step3Conflicts.Clear();
                step3Conflicts.AddRange(found);
                ScannedConflicts = new List<ConflictItem>(found);

                ClearConflictIconCache();
                lstStep3Conflicts.Items.Clear();
                if (found.Count == 0)
                {
                    lblStep3Status.Text = "✓ Конфликтов не обнаружено";
                    lblStep3Status.ForeColor = Theme.Current.Success;
                    lstStep3Conflicts.Visible = false;
                    lblStep3Clean.Visible = true;
                    lblStep3Clean.Text = "✓ Конфликтующие VPN, прокси и сторонние службы DPI-обхода не найдены.\r\nМожно спокойно переходить к тестированию стратегий.";
                    lblStep3Clean.ForeColor = Theme.Current.Success;
                    btnStep3Unload.Visible = false;
                    btnStep3Rescan.Location = new Point(0, btnStep3Unload.Top);
                }
                else
                {
                    lblStep3Status.Text = "Обнаружены возможные конфликты: " + found.Count;
                    lblStep3Status.ForeColor = Theme.Current.Warning;
                    foreach (ConflictItem c in found)
                        lstStep3Conflicts.Items.Add(c);
                    lblStep3Clean.Visible = false;
                    lstStep3Conflicts.Visible = true;
                    btnStep3Unload.Visible = true;
                    btnStep3Unload.Enabled = true;
                    btnStep3Rescan.Location = new Point(S(206), btnStep3Unload.Top);
                }
                btnStep3Rescan.Enabled = true;
            });
        }

        async void RunStep3UnloadConflictsAsync()
        {
            if (step3Scanning || step3Conflicts.Count == 0) return;
            btnStep3Unload.Enabled = false;
            btnStep3Rescan.Enabled = false;
            lblStep3Status.Text = "Выгрузка конфликтующих процессов, служб и прокси…";
            List<ConflictItem> copy = new List<ConflictItem>(step3Conflicts);
            await Task.Run(() => ConflictDetector.UnloadAll(copy)).ConfigureAwait(false);
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke((Action)delegate { if (!IsDisposed && currentStep == 4) RunStep3ScanAsync(); });
        }

        void ShowStep4Offer()
        {
            TransitionToStep(5, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;

                Label lblHead = new Label
                {
                    Text = "Тестирование стратегий и создание пресетов",
                    Font = new Font("Segoe UI Semibold", 11.2f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(0, S(4)),
                    Size = new Size(w, S(26))
                };

                Label lblDesc = new Label
                {
                    Text = "Мастер проверит все конфигурации активной сборки без разрыва текущего подключения и соберёт готовые пресеты:",
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(0, S(34)),
                    Size = new Size(w, S(36))
                };

                Panel infoCard = Theme.CreateCard(14);
                infoCard.Location = new Point(0, S(78));
                infoCard.Size = new Size(w, S(210));
                infoCard.BackColor = p.BgCard;

                Label lblBullets = new Label
                {
                    Text =
                        "1. Изолированный тест стратегий (Discord и загрузка видео YouTube).\r\n" +
                        "    Нерабочие конфигурации плавно исчезнут — останутся только эффективные.\r\n\r\n" +
                        "2. Автоподбор параметров для каждой рабочей стратегии: режим IPSet,\r\n" +
                        "    YouTube WS и UDP Fake-пакеты с итоговой проверкой.\r\n\r\n" +
                        "3. Сохранение пресетов с отчётом «что с чем работает» прямо в главное меню.\r\n\r\n" +
                        "Совет: если зайти в любой голосовой канал Discord, подбор проверит ещё и голос.",
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(S(14), S(12)),
                    Size = new Size(w - S(28), S(186))
                };
                infoCard.Controls.Add(lblBullets);

                bool hasZap = Zapret.HasActiveVersion;
                Label lblNoZap = new Label
                {
                    Text = hasZap ? "" : "Версия Zapret ещё не установлена — вернитесь на шаг 3 или пропустите мастер.",
                    Font = new Font("Segoe UI Semibold", 8.7f),
                    ForeColor = p.Warning,
                    Location = new Point(0, S(298)),
                    Size = new Size(w, S(30)),
                    Visible = !hasZap
                };

                int footY = h - S(46);
                Button btnBack = CreateArrowStepButton(isNext: false, "Назад");
                btnBack.Location = new Point(0, footY);
                btnBack.Click += delegate { ShowStep3Conflicts(); };

                Button btnStartTest = Theme.CreateButton("Начать тестирование", primary: true);
                btnStartTest.Size = new Size(S(184), S(34));
                btnStartTest.Location = new Point(w - S(184), footY);
                btnStartTest.Enabled = hasZap;
                btnStartTest.Click += delegate { StartStep4LiveTest(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblDesc);
                contentHost.Controls.Add(infoCard);
                contentHost.Controls.Add(lblNoZap);
                contentHost.Controls.Add(btnBack);
                contentHost.Controls.Add(btnStartTest);
            });
        }

        void StartStep4LiveTest()
        {
            TransitionToStep(5, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;
                int footY = h - S(58);
                int headerH = S(92);
                int termY = headerH + S(4);
                int termH = Math.Max(S(140), footY - termY - S(10));

                liveHeader = new LiveTestHeaderPanel(dpiScale)
                {
                    Location = new Point(0, 0),
                    Size = new Size(w, headerH)
                };

                liveTerminal = new SeamlessTerminalPanel(dpiScale)
                {
                    Location = new Point(0, termY),
                    Size = new Size(w, termH)
                };

                btnLiveBack = CreateArrowStepButton(isNext: false, "Назад");
                btnLiveBack.Location = new Point(0, footY);
                btnLiveBack.Visible = false;
                btnLiveBack.Click += delegate { ShowStep4Offer(); };

                Label lblLiveHint = new Label
                {
                    Text = "Пинги серверов, пакеты и подбор параметров в реальном времени",
                    Font = new Font("Segoe UI", 8.0f),
                    ForeColor = p.TextMuted,
                    Location = new Point(0, footY + S(38)),
                    Size = new Size(w, S(18)),
                    AutoEllipsis = true
                };

                btnLiveStop = Theme.CreateButton("Остановить");
                btnLiveStop.Size = new Size(S(124), S(34));
                btnLiveStop.Location = new Point(w - S(124), footY);

                btnLiveNext = CreateArrowStepButton(isNext: true, "Далее");
                btnLiveNext.Location = new Point(w - btnLiveNext.Width, footY);
                btnLiveNext.Visible = false;
                btnLiveNext.Click += delegate { ShowStep6Finish(); };

                btnLiveRetry = Theme.CreateButton("Повторить тест");
                btnLiveRetry.Size = new Size(S(148), S(34));
                btnLiveRetry.Location = new Point(btnLiveNext.Left - S(8) - btnLiveRetry.Width, footY);
                if (btnLiveRetry is ModernButton mbRetry) mbRetry.LeadingGlyph = GlyphKind.Refresh;
                btnLiveRetry.Visible = false;
                btnLiveRetry.Click += delegate { StartStep4LiveTest(); };

                btnLiveToPresets = Theme.CreateButton("Готовые пресеты", primary: true);
                btnLiveToPresets.Size = new Size(S(186), S(34));
                btnLiveToPresets.Location = new Point(w - S(318), footY);
                btnLiveToPresets.Visible = false;
                btnLiveToPresets.Click += delegate
                {
                    if (workCts != null) workCts.Cancel();
                    ShowStep4Presets();
                };

                btnLiveStop.Click += delegate
                {
                    btnLiveStop.Enabled = false;
                    if (workCts != null) workCts.Cancel();
                };

                contentHost.Controls.Add(liveHeader);
                contentHost.Controls.Add(liveTerminal);
                contentHost.Controls.Add(btnLiveBack);
                contentHost.Controls.Add(lblLiveHint);
                contentHost.Controls.Add(btnLiveToPresets);
                contentHost.Controls.Add(btnLiveRetry);
                contentHost.Controls.Add(btnLiveNext);
                contentHost.Controls.Add(btnLiveStop);
            });

            RunLiveTestSequenceAsync();
        }

        void AppendTerminalLine(string line, LogKind kind = LogKind.Info)
        {
            if (IsDisposed || liveTerminal == null || liveTerminal.IsDisposed || string.IsNullOrEmpty(line))
                return;
            if (InvokeRequired)
            {
                if (!IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (!IsDisposed && liveTerminal != null && !liveTerminal.IsDisposed)
                            liveTerminal.AppendLine(line, kind);
                    });
                }
                catch { }
                return;
            }
            liveTerminal.AppendLine(line, kind);
        }

        void BeginTerminalBlock(string headerLine, LogKind kind = LogKind.Head)
        {
            if (IsDisposed || liveTerminal == null || liveTerminal.IsDisposed)
                return;
            if (InvokeRequired)
            {
                if (!IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (!IsDisposed && liveTerminal != null && !liveTerminal.IsDisposed)
                            liveTerminal.StartNewBlock(headerLine, kind);
                    });
                }
                catch { }
                return;
            }
            liveTerminal.StartNewBlock(headerLine, kind);
        }

        async void RunLiveTestSequenceAsync()
        {
            testRunning = true;
            builtPresets.Clear();
            workCts = new CancellationTokenSource();
            CancellationToken token = workCts.Token;

            List<string> strategies = Zapret.Strategies();
            if (strategies.Count == 0)
            {
                testRunning = false;
                liveHeader.SetFinishedState("Стратегии не найдены", "Проверьте выбранную папку установки Zapret", true, false);
                AppendTerminalLine("[error] Стратегии general*.bat не найдены в активной папке Zapret.", LogKind.Err);
                btnLiveStop.Visible = false;
                if (btnLiveBack != null) btnLiveBack.Visible = true;
                if (btnLiveRetry != null) btnLiveRetry.Visible = true;
                if (btnLiveNext != null) btnLiveNext.Visible = true;
                return;
            }

            OnboardingPortSlot slot = new OnboardingPortSlot();
            List<ProbeTarget> keyTargets = OnboardingEngine.BuildKeyTargets();
            List<ProbeTarget> allTargets = NetworkProbe.AllTargets();
            List<StrategyScanOutcome> scans = new List<StrategyScanOutcome>();
            DiscordVoiceEndpointInfo voiceEp = SmartWatchdog.FindRecentDiscordVoiceEndpoint();
            Action<string, LogKind> onLog = AppendTerminalLine;

            int fullFound = 0;
            int partialFound = 0;
            PrefetchedStrategyProcess nextPrefetch = null;

            try
            {
                int minFree = Math.Max(16, keyTargets.Count * 2);
                if (strategies.Count > 0)
                    nextPrefetch = OnboardingEngine.StartPrefetch(strategies[0], minFree, 0, OnboardingEngine.PrimaryPortStart);

                for (int i = 0; i < strategies.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    string strat = strategies[i];
                    int idx = i;

                    PrefetchedStrategyProcess currentPrefetch = nextPrefetch;
                    nextPrefetch = null;
                    int currentPortStart = currentPrefetch != null
                        ? currentPrefetch.PortStart
                        : (slot.Start > 0 ? slot.Start : OnboardingEngine.PrimaryPortStart);

                    if (idx + 1 < strategies.Count)
                    {
                        int nextPreferred = OnboardingEngine.NextAlternatingPortStart(currentPortStart);
                        nextPrefetch = OnboardingEngine.StartPrefetch(strategies[idx + 1], minFree, currentPortStart, nextPreferred);
                    }

                    SafeUi(delegate
                    {
                        int eff = fullFound > 0 ? fullFound : partialFound;
                        liveHeader.SetScanProgress(idx + 1, strategies.Count, strat, "проверка серверов…", eff);
                    });

                    BeginTerminalBlock(string.Format("[scan {0}/{1}] {2}", idx + 1, strategies.Count, strat), LogKind.Head);
                    StrategyScanOutcome scan;
                    try
                    {
                        scan = await OnboardingEngine.ScanSingleStrategyAsync(
                            strat,
                            keyTargets,
                            slot,
                            token,
                            onLog,
                            prefetched: currentPrefetch,
                            timeoutMs: 3000).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (currentPrefetch != null) currentPrefetch.Dispose();
                    }
                    scans.Add(scan);

                    if (scan.IsFullEffective) fullFound++;
                    else if (scan.IsPartialEffective) partialFound++;

                    SafeUi(delegate
                    {
                        int eff = fullFound > 0 ? fullFound : partialFound;
                        string sub = scan.IsFullEffective ? "подходит (DC + YT)" : (scan.IsPartialEffective ? "частично" : "пропущена");
                        liveHeader.SetScanProgress(idx + 1, strategies.Count, strat, sub, eff, advanceBar: true);
                    });

                    await Task.Delay(320, token).ConfigureAwait(false);
                }

                List<StrategyScanOutcome> effective = new List<StrategyScanOutcome>();
                bool anyFull = false;
                foreach (StrategyScanOutcome sc in scans)
                {
                    if (sc.IsFullEffective) { anyFull = true; break; }
                }

                foreach (StrategyScanOutcome sc in scans)
                {
                    if (anyFull && !sc.IsFullEffective) continue;
                    if (sc.IsPartialEffective)
                        effective.Add(sc);
                }

                await Task.Delay(380, token).ConfigureAwait(false);

                if (effective.Count == 0)
                {
                    BeginTerminalBlock("[done] Эффективных стратегий для текущей сети не найдено.", LogKind.Warn);
                    SafeUi(delegate
                    {
                        testRunning = false;
                        liveHeader.SetFinishedState("Эффективных стратегий не найдено", "Проверьте VPN/антивирус или пропустите этот шаг", false, true);
                        btnLiveStop.Visible = false;
                        if (btnLiveBack != null) btnLiveBack.Visible = true;
                        if (btnLiveRetry != null) btnLiveRetry.Visible = true;
                        if (btnLiveNext != null) btnLiveNext.Visible = true;
                    });
                    return;
                }

                effective.Sort(delegate(StrategyScanOutcome a, StrategyScanOutcome b)
                {
                    int full = b.IsFullEffective.CompareTo(a.IsFullEffective);
                    if (full != 0) return full;
                    int cnt = b.OkCount.CompareTo(a.OkCount);
                    if (cnt != 0) return cnt;
                    long pa = a.AvgMs >= 0 ? a.AvgMs : long.MaxValue;
                    long pb = b.AvgMs >= 0 ? b.AvgMs : long.MaxValue;
                    return pa.CompareTo(pb);
                });

                BeginTerminalBlock(string.Format("[stage 2/2] Отобрано стратегий для подбора параметров: {0}", effective.Count), LogKind.Head);
                if (voiceEp != null && voiceEp.HasVoiceUdp)
                    AppendTerminalLine(string.Format("  voice udp endpoint: {0}:{1}", voiceEp.VoiceIp, voiceEp.VoicePort), LogKind.Info);
                else
                    AppendTerminalLine("  voice udp endpoint inactive -> STUN fallback", LogKind.Info);
                await Task.Delay(420, token).ConfigureAwait(false);

                for (int eIdx = 0; eIdx < effective.Count; eIdx++)
                {
                    token.ThrowIfCancellationRequested();
                    StrategyScanOutcome scan = effective[eIdx];
                    int curIdx = eIdx;

                    SafeUi(delegate
                    {
                        liveHeader.SetTuningProgress(curIdx + 1, effective.Count, scan.Strategy, "подбор параметров…", effective.Count, builtPresets.Count);
                    });

                    BeginTerminalBlock(string.Format("[tune {0}/{1}] {2}", curIdx + 1, effective.Count, scan.Strategy), LogKind.Head);
                    BypassPreset preset = await OnboardingEngine.TuneStrategyToPresetAsync(
                        scan,
                        allTargets,
                        voiceEp,
                        slot,
                        detail =>
                        {
                            if (IsDisposed || !IsHandleCreated) return;
                            try
                            {
                                BeginInvoke((Action)delegate
                                {
                                    if (!IsDisposed)
                                        liveHeader.SetTuningProgress(curIdx + 1, effective.Count, scan.Strategy, detail, effective.Count, builtPresets.Count);
                                });
                            }
                            catch { }
                        },
                        token,
                        onLog).ConfigureAwait(false);

                    if (preset != null)
                    {
                        PresetManager.AddOrUpdate(preset);
                        PresetsChanged = true;
                        builtPresets.Add(preset);
                        AppendTerminalLine(string.Format("  => preset saved: {0} [{1}] {2}",
                            preset.Name, preset.ShortBadges(), preset.ParamsSummary()), LogKind.Ok);
                    }

                    SafeUi(delegate
                    {
                        if (preset != null)
                        {
                            btnLiveToPresets.Text = "Перейти к пресетам (" + builtPresets.Count + ")";
                            btnLiveToPresets.Visible = true;
                        }
                        liveHeader.SetTuningProgress(curIdx + 1, effective.Count, scan.Strategy, "пресет сохранён", effective.Count, builtPresets.Count, advanceBar: true);
                    });

                    await Task.Delay(340, token).ConfigureAwait(false);
                }

                BeginTerminalBlock(string.Format("[done] Готово пресетов: {0}. Переход к выбору…", builtPresets.Count), LogKind.Ok);
                await Task.Delay(380, token).ConfigureAwait(false);
                SafeUi(delegate
                {
                    testRunning = false;
                    ShowStep4Presets();
                });
            }
            catch (OperationCanceledException)
            {
                AppendTerminalLine("[stop] Тестирование остановлено пользователем.", LogKind.Warn);
                SafeUi(delegate
                {
                    testRunning = false;
                    if (builtPresets.Count > 0)
                        ShowStep4Presets();
                    else
                    {
                        liveHeader.SetFinishedState("Тестирование остановлено", "Можно повторить тест или перейти дальше", false, true);
                        btnLiveStop.Visible = false;
                        if (btnLiveBack != null) btnLiveBack.Visible = true;
                        if (btnLiveRetry != null) btnLiveRetry.Visible = true;
                        if (btnLiveNext != null) btnLiveNext.Visible = true;
                    }
                });
            }
            catch (Exception ex)
            {
                AppendTerminalLine("[error] " + ex.Message, LogKind.Err);
                SafeUi(delegate
                {
                    testRunning = false;
                    liveHeader.SetFinishedState("Ошибка тестирования", ex.Message, true, false);
                    btnLiveStop.Visible = false;
                    if (btnLiveBack != null) btnLiveBack.Visible = true;
                    if (btnLiveRetry != null) btnLiveRetry.Visible = true;
                    if (btnLiveNext != null) btnLiveNext.Visible = true;
                });
            }
            finally
            {
                if (nextPrefetch != null) { nextPrefetch.Dispose(); nextPrefetch = null; }
                Zapret.KillAllIsolatedTestProcesses();
                DisposeWorkCts();
            }
        }

        void ShowStep4Presets()
        {
            TransitionToStep(5, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;

                List<BypassPreset> sorted = PresetManager.SortPresets(builtPresets);
                builtPresets.Clear();
                builtPresets.AddRange(sorted);
                selectedPresetIndex = 0;
                presetCardPanels.Clear();

                Label lblHead = new Label
                {
                    Text = "Готовые пресеты (" + builtPresets.Count + ") — что с чем работает",
                    Font = new Font("Segoe UI Semibold", 11.0f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(0, S(2)),
                    Size = new Size(w, S(24))
                };

                Label lblSub = new Label
                {
                    Text = "Все рабочие связки сохранены в меню «Обход». Выберите основной пресет для запуска:",
                    Font = new Font("Segoe UI", 8.7f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(0, S(28)),
                    Size = new Size(w, S(20))
                };

                presetsFlowPanel = new FlowLayoutPanel
                {
                    Location = new Point(0, S(54)),
                    Size = new Size(w, Math.Max(S(140), h - S(116))),
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    AutoScroll = true,
                    BackColor = p.BgMain
                };
                presetsFlowPanel.HandleCreated += delegate { Theme.ApplyNativeScrollbars(presetsFlowPanel, p); };

                int cardW = Math.Max(S(240), w - SystemInformation.VerticalScrollBarWidth - S(8));
                int cardH = S(74);
                for (int i = 0; i < builtPresets.Count; i++)
                {
                    int idx = i;
                    BypassPreset pr = builtPresets[i];
                    Panel card = new Panel
                    {
                        Size = new Size(cardW, cardH),
                        Margin = new Padding(0, 0, 0, S(8)),
                        BackColor = p.BgCard,
                        Cursor = Cursors.Hand
                    };
                    card.Paint += delegate(object s, PaintEventArgs e)
                    {
                        bool sel = selectedPresetIndex == idx;
                        Graphics g = e.Graphics;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        Rectangle r = new Rectangle(0, 0, card.Width - 1, card.Height - 1);
                        using (SolidBrush bg = new SolidBrush(sel ? p.BgSelected : p.BgCard))
                            g.FillRectangle(bg, r);
                        using (Pen pen = new Pen(sel ? p.Accent : p.Border, sel ? 1.8f : 1f))
                            g.DrawRectangle(pen, r);

                        if (idx == 0)
                        {
                            using (SolidBrush bar = new SolidBrush(p.Success))
                                g.FillRectangle(bar, 0, 0, Math.Max(3, S(4)), card.Height);
                        }

                        string rank = idx == 0 ? "★ Лучший  •  " : ("#" + (idx + 1) + "  •  ");
                        using (Font ft = new Font("Segoe UI Semibold", 9.6f))
                            TextRenderer.DrawText(g, rank + pr.Strategy, ft,
                                new Rectangle(S(12), S(8), Math.Max(S(80), card.Width - S(276)), S(22)),
                                sel ? p.Accent : p.TextPrimary,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                        Color badgeCol = pr.Verified ? p.Success : p.Warning;
                        using (Font fb = new Font("Segoe UI Semibold", 8.6f))
                            TextRenderer.DrawText(g, pr.WorksSummary(), fb,
                                new Rectangle(Math.Max(S(120), card.Width - S(260)), S(8), S(246), S(22)),
                                badgeCol,
                                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                        using (Font fp = new Font("Segoe UI", 8.4f))
                            TextRenderer.DrawText(g, pr.ParamsSummary(), fp,
                                new Rectangle(S(12), S(38), Math.Max(S(120), card.Width - S(24)), S(24)),
                                p.TextSecondary,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    };
                    card.Click += delegate
                    {
                        selectedPresetIndex = idx;
                        foreach (Panel cp in presetCardPanels) cp.Invalidate();
                    };
                    presetCardPanels.Add(card);
                    presetsFlowPanel.Controls.Add(card);
                }

                int footY = h - S(52);
                Button btnRetest = Theme.CreateButton("Повторить");
                btnRetest.Size = new Size(S(112), S(34));
                btnRetest.Location = new Point(0, footY);
                btnRetest.Click += delegate { ShowStep4Offer(); };

                btnSaveWithoutApply = Theme.CreateButton("Сохранить без запуска");
                btnSaveWithoutApply.Size = new Size(S(178), S(34));
                btnSaveWithoutApply.Location = new Point(Math.Max(S(120), w - S(424)), footY);
                btnSaveWithoutApply.Click += delegate { ShowStep6Finish(); };

                btnApplySelectedPreset = Theme.CreateButton("Применить пресет и продолжить", primary: true);
                btnApplySelectedPreset.Size = new Size(S(236), S(34));
                btnApplySelectedPreset.Location = new Point(w - S(236), footY);
                btnApplySelectedPreset.Enabled = builtPresets.Count > 0;
                btnApplySelectedPreset.Click += delegate { ApplySelectedPresetAndFinishAsync(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblSub);
                contentHost.Controls.Add(presetsFlowPanel);
                contentHost.Controls.Add(btnRetest);
                contentHost.Controls.Add(btnSaveWithoutApply);
                contentHost.Controls.Add(btnApplySelectedPreset);
            });
        }

        async void ApplySelectedPresetAndFinishAsync()
        {
            if (finishApplying || selectedPresetIndex < 0 || selectedPresetIndex >= builtPresets.Count)
                return;
            finishApplying = true;
            btnApplySelectedPreset.Enabled = false;
            btnSaveWithoutApply.Enabled = false;
            btnApplySelectedPreset.Text = "Запуск пресета…";

            BypassPreset chosen = builtPresets[selectedPresetIndex];
            bool ok = false;
            await Task.Run(delegate
            {
                string msg;
                ok = PresetManager.ApplyPreset(chosen, out msg);
            }).ConfigureAwait(false);

            SafeUi(delegate
            {
                finishApplying = false;
                if (ok)
                    AppliedPreset = chosen;
                PresetsChanged = true;
                ShowStep6Finish();
            });
        }

        void ShowStep2Autostart()
        {
            TransitionToStep(2, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;

                Label lblHead = new Label
                {
                    Text = "Автозапуск с системой",
                    Font = new Font("Segoe UI Semibold", 13.5f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(0, S(6)),
                    AutoSize = true
                };

                Label lblSub = new Label
                {
                    Text = "Выберите, должен ли Zapret Manager запускаться автоматически вместе с Windows.",
                    Font = new Font("Segoe UI", 9.0f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(0, S(36)),
                    Size = new Size(w, S(22))
                };

                Panel card = Theme.CreateCard(14);
                card.Location = new Point(0, S(74));
                card.Size = new Size(w, S(204));
                card.BackColor = p.BgCard;

                PictureBox picIcon = new PictureBox
                {
                    Size = new Size(S(44), S(44)),
                    Location = new Point((w - S(44)) / 2, S(22)),
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Color.Transparent,
                    Image = AppIcons.RenderGlyph(GlyphKind.Power, Math.Max(28, S(36)), p.Accent)
                };

                Label lblQuestion = new Label
                {
                    Text = "Вы хотите, чтобы приложение запускалось вместе с системой?",
                    Font = new Font("Segoe UI Semibold", 11.0f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(S(24), S(74)),
                    Size = new Size(w - S(48), S(28)),
                    TextAlign = ContentAlignment.MiddleCenter
                };

                Label lblHint = new Label
                {
                    Text = "Zapret Manager будет тихо запускаться в фоне при входе в Windows.\nВы всегда сможете изменить этот параметр в разделе «Настройки».",
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(S(28), S(104)),
                    Size = new Size(w - S(56), S(38)),
                    TextAlign = ContentAlignment.TopCenter
                };

                int btnW = S(176);
                int btnH = S(40);
                int gap = S(16);
                int bx = (w - (btnW * 2 + gap)) / 2;
                int by = S(148);

                Button btnYes = Theme.CreateButton("Да", primary: selectedAutostart);
                btnYes.Bounds = new Rectangle(bx, by, btnW, btnH);
                btnYes.Font = new Font("Segoe UI Semibold", 9.6f);
                if (btnYes is ModernButton mbYes) mbYes.LeadingGlyph = GlyphKind.Check;

                Button btnNo = Theme.CreateButton("Нет", primary: !selectedAutostart);
                btnNo.Bounds = new Rectangle(bx + btnW + gap, by, btnW, btnH);
                btnNo.Font = new Font("Segoe UI Semibold", 9.6f);
                if (btnNo is ModernButton mbNo) mbNo.LeadingGlyph = GlyphKind.Close;

                Action<bool> applyChoice = delegate(bool enable)
                {
                    selectedAutostart = enable;
                    try
                    {
                        Zapret.SetAutostart(enable, Application.ExecutablePath);
                        Settings.Set("OnboardingAutostart", enable ? "да" : "нет");
                        AutostartChanged = true;
                    }
                    catch { }

                    ThemePalette cur = Theme.Current;
                    btnYes.Tag = selectedAutostart ? "primary" : "secondary";
                    btnNo.Tag = !selectedAutostart ? "primary" : "secondary";
                    Theme.StyleButton(btnYes, cur);
                    Theme.StyleButton(btnNo, cur);
                };

                btnYes.Click += delegate { applyChoice(true); };
                btnNo.Click += delegate { applyChoice(false); };

                card.Controls.Add(picIcon);
                card.Controls.Add(lblQuestion);
                card.Controls.Add(lblHint);
                card.Controls.Add(btnYes);
                card.Controls.Add(btnNo);

                int footY = h - S(46);
                Button btnBack = CreateArrowStepButton(isNext: false, "Назад");
                btnBack.Location = new Point(0, footY);
                btnBack.Click += delegate { ShowStep1Path(animate: true); };

                Button btnNext = CreateArrowStepButton(isNext: true, "Далее");
                btnNext.Location = new Point(w - btnNext.Width, footY);
                btnNext.Click += delegate { ShowStep2InstallZapret(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblSub);
                contentHost.Controls.Add(card);
                contentHost.Controls.Add(btnBack);
                contentHost.Controls.Add(btnNext);
            });
        }

        void SkipToFinish()
        {
            if (step2Busy || testRunning || finishApplying) return;
            ShowStep6Finish(skipped: true);
        }

        void ShowStep6Finish(bool skipped = false)
        {
            Settings.SetBool("OnboardingV2Completed", true);
            Theme.MarkFirstRunCompleted();

            BypassPreset summaryPreset = AppliedPreset ?? (builtPresets.Count > 0 ? builtPresets[0] : null);
            string conflictsSummary = ScannedConflicts != null
                ? (ScannedConflicts.Count == 0 ? "конфликтов не найдено" : ("найдено: " + ScannedConflicts.Count))
                : "не проверялись";
            string modeSummary = skipped
                ? "пропущен"
                : (AppliedPreset != null
                    ? "полная настройка и запуск пресета"
                    : (builtPresets.Count > 0 ? "подбор пресетов без запуска" : "базовая настройка"));

            Settings.Set("OnboardingLastRunAt", DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            Settings.Set("OnboardingDataDir", Zapret.ManagerDataDir.TrimEnd('\\'));
            Settings.Set("OnboardingZapretVersion", Zapret.HasActiveVersion ? Zapret.LocalVersion : "не установлена");
            Settings.Set("OnboardingConflicts", conflictsSummary);
            Settings.Set("OnboardingMode", modeSummary);
            Settings.Set("OnboardingStrategy", summaryPreset != null && !string.IsNullOrEmpty(summaryPreset.Strategy) ? summaryPreset.Strategy : "—");
            Settings.Set("OnboardingParams", summaryPreset != null ? summaryPreset.ParamsSummary() : "—");
            Settings.Set("OnboardingPresetsCount", builtPresets.Count.ToString());

            string sub = AppliedPreset != null
                ? ("Запущен пресет: " + AppliedPreset.Strategy)
                : (builtPresets.Count > 0
                    ? ("Сохранено пресетов: " + builtPresets.Count + " — доступны на главной странице «Обход»")
                    : "Всё готово — настройки можно изменить в любой момент");

            TransitionToStep(6, delegate
            {
                FinishAnimationPanel animPanel = new FinishAnimationPanel(dpiScale, "Приятного пользования!", sub)
                {
                    Dock = DockStyle.Fill
                };
                animPanel.CompletedAndHeld += delegate { BeginFadeOutAndClose(); };
                contentHost.Controls.Add(animPanel);
            });
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void DrawProgressStepper(Graphics g, ThemePalette p)
        {
            const int TotalSteps = 6;
            int nodeRadius = Math.Max(5, S(6));
            int gap = S(42);
            int totalSpan = (TotalSteps - 1) * gap;
            int startX = cardRect.Left + (cardRect.Width - totalSpan) / 2;
            int cy = cardRect.Top + S(53);

            for (int i = 0; i < TotalSteps - 1; i++)
            {
                int x1 = startX + i * gap + nodeRadius;
                int x2 = startX + (i + 1) * gap - nodeRadius;
                using (Pen basePen = new Pen(p.Border, Math.Max(1.6f, 2.2f * dpiScale)))
                    g.DrawLine(basePen, x1, cy, x2, cy);

                float segFill = Math.Max(0f, Math.Min(1f, stepperVisualPos - (i + 1)));
                if (segFill > 0.01f)
                {
                    float fillEnd = x1 + (x2 - x1) * segFill;
                    using (Pen greenPen = new Pen(p.Success, Math.Max(1.8f, 2.4f * dpiScale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(greenPen, x1, cy, fillEnd, cy);
                }
            }

            for (int i = 0; i < TotalSteps; i++)
            {
                int stepNum = i + 1;
                int cx = startX + i * gap;
                RectangleF nr = new RectangleF(cx - nodeRadius, cy - nodeRadius, nodeRadius * 2, nodeRadius * 2);

                bool isCompleted = stepNum < currentStep || currentStep == TotalSteps;
                bool isActive = stepNum == currentStep && currentStep < TotalSteps;

                if (isCompleted)
                {
                    using (SolidBrush br = new SolidBrush(p.Success))
                        g.FillEllipse(br, nr);
                    using (Pen wp = new Pen(Color.White, Math.Max(1.4f, 1.8f * dpiScale))
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round
                    })
                    {
                        g.DrawLines(wp, new[]
                        {
                            new PointF(cx - 3.0f * dpiScale, cy + 0.2f * dpiScale),
                            new PointF(cx - 0.6f * dpiScale, cy + 2.6f * dpiScale),
                            new PointF(cx + 3.4f * dpiScale, cy - 2.4f * dpiScale)
                        });
                    }
                }
                else if (isActive)
                {
                    using (SolidBrush bg = new SolidBrush(p.BgMain))
                        g.FillEllipse(bg, nr);
                    using (Pen ap = new Pen(p.Accent, Math.Max(1.6f, 2.0f * dpiScale)))
                        g.DrawEllipse(ap, nr);
                    float dotR = Math.Max(2.2f, 2.6f * dpiScale);
                    using (SolidBrush abr = new SolidBrush(p.Accent))
                        g.FillEllipse(abr, cx - dotR, cy - dotR, dotR * 2f, dotR * 2f);
                }
                else
                {
                    using (SolidBrush bg = new SolidBrush(p.BgMain))
                        g.FillEllipse(bg, nr);
                    using (Pen bp = new Pen(p.Border, Math.Max(1.3f, 1.6f * dpiScale)))
                        g.DrawEllipse(bp, nr);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            ThemePalette p = Theme.Current;

            if (blurredBackdrop != null)
                g.DrawImage(blurredBackdrop, ClientRectangle);
            else
                g.Clear(p.BgMain);

            int sh = S(6);
            using (GraphicsPath sp = RoundedRect(new RectangleF(cardRect.X - sh, cardRect.Y + sh, cardRect.Width + sh * 2, cardRect.Height + sh * 2), 14f * dpiScale))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(88, 0, 0, 0)))
                g.FillPath(sb, sp);

            using (GraphicsPath cp = RoundedRect(cardRect, 12f * dpiScale))
            {
                using (SolidBrush bg = new SolidBrush(p.BgMain))
                    g.FillPath(bg, cp);
                using (Pen bp = new Pen(p.Border, Math.Max(1f, 1.3f * dpiScale)))
                    g.DrawPath(bp, cp);
            }

            if (logoBmp != null)
            {
                Rectangle lr = new Rectangle(cardRect.Left + S(22), cardRect.Top + S(18), S(34), S(34));
                g.DrawImage(logoBmp, lr);
            }

            using (Font fHead = new Font("Segoe UI Semibold", 12.2f))
                TextRenderer.DrawText(g, "Мастер настройки", fHead,
                    new Point(cardRect.Left + S(66), cardRect.Top + S(14)), p.TextPrimary);

            DrawProgressStepper(g, p);

            if (currentStep != 6 && !step2Busy && !testRunning && !finishApplying)
            {
                if (closeHovered)
                {
                    using (SolidBrush hb = new SolidBrush(p.BgHover))
                        g.FillEllipse(hb, closeBtnRect);
                }
                int arm = Math.Max(4, S(4));
                using (Pen xp = new Pen(closeHovered ? p.TextPrimary : p.TextSecondary, Math.Max(1.2f, 1.6f * dpiScale))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                })
                {
                    int xm = closeBtnRect.X + closeBtnRect.Width / 2;
                    int ym = closeBtnRect.Y + closeBtnRect.Height / 2;
                    g.DrawLine(xp, xm - arm, ym - arm, xm + arm, ym + arm);
                    g.DrawLine(xp, xm + arm, ym - arm, xm - arm, ym + arm);
                }
            }

            int sepY = cardRect.Top + S(72);
            using (Pen sp = new Pen(p.Border, 1f))
                g.DrawLine(sp, cardRect.Left + S(20), sepY, cardRect.Right - S(20), sepY);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeWorkCts();
                Zapret.KillAllIsolatedTestProcesses();
                if (overlayAnimTimer != null)
                {
                    overlayAnimTimer.Stop();
                    overlayAnimTimer.Dispose();
                }
                if (blurredBackdrop != null) blurredBackdrop.Dispose();
                if (logoBmp != null) logoBmp.Dispose();
                ClearConflictIconCache();
                stepTip.Dispose();
            }
            base.Dispose(disposing);
        }

        sealed class StepCrossfadePanel : Panel
        {
            readonly Bitmap snapshot;
            readonly int slidePx;
            readonly System.Windows.Forms.Timer timer;
            readonly Stopwatch clock = new Stopwatch();
            float alpha = 1f;
            float slideOffset;

            public StepCrossfadePanel(Bitmap snap, int slideAmountPx)
            {
                snapshot = snap;
                slidePx = slideAmountPx;
                Dock = DockStyle.Fill;
                DoubleBuffered = true;
                BackColor = Color.Transparent;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);

                timer = new System.Windows.Forms.Timer { Interval = 16 };
                timer.Tick += delegate
                {
                    if (IsDisposed)
                    {
                        timer.Stop();
                        return;
                    }
                    double t = Math.Min(1.0, clock.Elapsed.TotalMilliseconds / 180.0);
                    double inv = 1.0 - t;
                    alpha = (float)(inv * inv * inv);
                    slideOffset = (float)(-slidePx * (1.0 - inv * inv));
                    if (t >= 1.0)
                    {
                        timer.Stop();
                        if (Parent != null) Parent.Controls.Remove(this);
                        Dispose();
                        return;
                    }
                    Invalidate();
                };
            }

            public void StartFade()
            {
                clock.Restart();
                timer.Start();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (snapshot == null || alpha <= 0.01f) return;
                Graphics g = e.Graphics;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix { Matrix33 = alpha };
                    ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                    Rectangle dst = new Rectangle((int)Math.Round(slideOffset), 0, ClientSize.Width, ClientSize.Height);
                    g.DrawImage(snapshot, dst, 0, 0, snapshot.Width, snapshot.Height, GraphicsUnit.Pixel, ia);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (timer != null) { timer.Stop(); timer.Dispose(); }
                    if (snapshot != null) snapshot.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        sealed class LiveTestHeaderPanel : Panel
        {
            readonly float dpi;
            readonly System.Windows.Forms.Timer animTimer;
            readonly Stopwatch clock = new Stopwatch();

            int currentStep;
            int totalSteps;
            string stageText = "Подготовка…";
            string activeStrategy = "инициализация модулей…";
            string microAction = "";
            int effectiveCount;
            int presetCount;
            int currentStage = 1;
            float visualRatio;
            float targetRatio;
            bool finishedMode;
            bool isError;
            bool isWarning;

            int S(int px) { return (int)Math.Round(px * dpi); }

            public LiveTestHeaderPanel(float dpiScale)
            {
                dpi = dpiScale;
                DoubleBuffered = true;
                BackColor = Theme.Current.BgMain;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

                clock.Start();
                animTimer = new System.Windows.Forms.Timer { Interval = 16 };
                animTimer.Tick += delegate
                {
                    if (!finishedMode)
                    {
                        visualRatio += (targetRatio - visualRatio) * 0.16f;
                        if (Math.Abs(targetRatio - visualRatio) < 0.001f)
                            visualRatio = targetRatio;
                    }
                    Invalidate();
                };
                animTimer.Start();
            }

            public void SetScanProgress(int step, int total, string strategy, string action, int effective, bool advanceBar = false)
            {
                finishedMode = false;
                isError = false;
                isWarning = false;
                currentStage = 1;
                currentStep = step;
                totalSteps = total;
                stageText = "Этап 1/2  —  Проверка стратегий";
                activeStrategy = string.IsNullOrEmpty(strategy) ? "—" : strategy;
                microAction = action ?? "";
                effectiveCount = effective;
                int done = advanceBar ? step : Math.Max(0, step - 1);
                targetRatio = total > 0 ? Math.Min(0.50f, (done * 0.50f) / total) : 0f;
                if (!animTimer.Enabled) animTimer.Start();
                Invalidate();
            }

            public void SetTuningProgress(int step, int total, string strategy, string action, int effective, int presets, bool advanceBar = false)
            {
                finishedMode = false;
                isError = false;
                isWarning = false;
                currentStage = 2;
                currentStep = step;
                totalSteps = total;
                stageText = "Этап 2/2  —  Подбор параметров";
                activeStrategy = string.IsNullOrEmpty(strategy) ? "—" : strategy;
                microAction = action ?? "";
                effectiveCount = effective;
                presetCount = presets;
                int done = advanceBar ? step : Math.Max(0, step - 1);
                targetRatio = total > 0 ? Math.Min(1.0f, 0.50f + (done * 0.50f) / total) : 0.50f;
                if (!animTimer.Enabled) animTimer.Start();
                Invalidate();
            }

            public void SetFinishedState(string headline, string subline, bool error, bool warning)
            {
                finishedMode = true;
                isError = error;
                isWarning = warning;
                activeStrategy = headline ?? "";
                microAction = subline ?? "";
                animTimer.Stop();
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(p.BgMain);

                int w = ClientSize.Width;
                if (w <= 4) return;

                string counterText = totalSteps > 0 ? string.Format("{0} / {1}", currentStep, totalSteps) : "0 / —";
                using (Font fCounter = new Font("Segoe UI", 19.5f, FontStyle.Bold))
                using (Font fStage = new Font("Segoe UI", 9.0f))
                using (Font fStat = new Font("Segoe UI Semibold", 8.6f))
                using (Font fStrat = new Font("Segoe UI Semibold", 10.6f))
                using (Font fAct = new Font("Segoe UI", 9.0f))
                {
                    Color counterCol = finishedMode
                        ? (isError ? p.Danger : (isWarning ? p.Warning : p.TextPrimary))
                        : p.TextPrimary;
                    Size cntSize = TextRenderer.MeasureText(g, counterText, fCounter, new Size(w, S(42)), TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, counterText, fCounter,
                        new Rectangle(0, S(2), cntSize.Width + S(4), S(38)),
                        counterCol, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                    string rightStats = currentStage == 2 || presetCount > 0
                        ? string.Format("Рабочих: {0}  •  Пресеты: {1}", effectiveCount, presetCount)
                        : string.Format("Рабочих: {0}", effectiveCount);
                    Size stSize = TextRenderer.MeasureText(g, rightStats, fStat, new Size(w, S(30)), TextFormatFlags.NoPadding);
                    int stX = Math.Max(cntSize.Width + S(16), w - stSize.Width);
                    Color stCol = presetCount > 0 ? p.Success : (effectiveCount > 0 ? p.Accent : p.TextMuted);
                    TextRenderer.DrawText(g, rightStats, fStat,
                        new Rectangle(stX, S(8), w - stX, S(28)),
                        stCol, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                    int stageX = cntSize.Width + S(14);
                    int stageW = Math.Max(S(60), stX - stageX - S(10));
                    if (stageW > S(70))
                    {
                        TextRenderer.DrawText(g, stageText, fStage,
                            new Rectangle(stageX, S(10), stageW, S(26)),
                            p.TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    }

                    int rowY = S(44);
                    int rowH = S(28);
                    int dotSz = S(8);
                    int dotY = rowY + (rowH - dotSz) / 2;
                    double pulse = 0.55 + 0.45 * Math.Sin(clock.ElapsedMilliseconds / 240.0);
                    int dotAlpha = finishedMode ? 255 : Math.Max(110, Math.Min(255, (int)Math.Round(pulse * 255.0)));
                    Color baseDot = finishedMode
                        ? (isError ? p.Danger : (isWarning ? p.Warning : p.Success))
                        : (currentStage == 2 ? p.Success : p.Accent);
                    using (SolidBrush db = new SolidBrush(Color.FromArgb(dotAlpha, baseDot)))
                        g.FillEllipse(db, S(2), dotY, dotSz, dotSz);

                    int stratX = S(18);
                    Size stratSize = TextRenderer.MeasureText(g, activeStrategy, fStrat, new Size(w - stratX, rowH), TextFormatFlags.NoPadding);
                    int stratW = Math.Min(stratSize.Width + S(6), (int)(w * 0.58f));
                    Color stratCol = finishedMode
                        ? (isError ? p.Danger : (isWarning ? p.Warning : p.TextPrimary))
                        : p.TextPrimary;
                    TextRenderer.DrawText(g, activeStrategy, fStrat,
                        new Rectangle(stratX, rowY, stratW, rowH),
                        stratCol, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                    if (!string.IsNullOrEmpty(microAction))
                    {
                        int actX = stratX + stratW + S(12);
                        int actW = w - actX;
                        if (actW > S(40))
                        {
                            Color actCol = finishedMode ? p.TextSecondary : (currentStage == 2 ? p.Accent : p.TextSecondary);
                            TextRenderer.DrawText(g, microAction, fAct,
                                new Rectangle(actX, rowY, actW, rowH),
                                actCol, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        }
                    }
                }

                int barY = S(82);
                int barH = Math.Max(2, S(2));
                using (SolidBrush trackBr = new SolidBrush(Color.FromArgb(65, p.Border)))
                    g.FillRectangle(trackBr, 0, barY, w, barH);

                int fillW = (int)Math.Round(w * Math.Max(0f, Math.Min(1f, visualRatio)));
                if (fillW > 0)
                {
                    Color cStart = p.Accent;
                    Color cEnd = currentStage == 2 ? p.Success : p.AccentHover;
                    using (LinearGradientBrush fillBr = new LinearGradientBrush(
                        new Rectangle(0, barY, Math.Max(2, fillW), barH), cStart, cEnd, LinearGradientMode.Horizontal))
                    {
                        g.FillRectangle(fillBr, 0, barY, fillW, barH);
                    }

                    if (!finishedMode && fillW > S(24))
                    {
                        int shimW = Math.Min(S(56), fillW);
                        double loop = (clock.ElapsedMilliseconds % 1400) / 1400.0;
                        int shimX = (int)Math.Round((fillW + shimW) * loop) - shimW;
                        Rectangle shimRect = new Rectangle(Math.Max(0, shimX), barY, Math.Min(shimW, fillW - Math.Max(0, shimX)), barH);
                        if (shimRect.Width > 2)
                        {
                            using (SolidBrush glowBr = new SolidBrush(Color.FromArgb(145, Color.White)))
                                g.FillRectangle(glowBr, shimRect);
                        }
                    }
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && animTimer != null)
                {
                    animTimer.Stop();
                    animTimer.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        sealed class SeamlessTerminalPanel : Panel
        {
            const int MaxLines = 260;
            const double ExitDurationMs = 135.0;
            const double LineFadeDurationMs = 145.0;

            sealed class TermLine
            {
                public string Text;
                public LogKind Kind;
                public long AddedMs;
            }

            readonly float dpi;
            readonly List<TermLine> lines = new List<TermLine>();
            readonly List<TermLine> exitingLines = new List<TermLine>();
            readonly System.Windows.Forms.Timer fadeTimer;
            readonly Stopwatch clock = new Stopwatch();
            long exitStartMs = -1;
            long blockAppearAtMs;
            int scrollBackLines;

            int S(int px) { return (int)Math.Round(px * dpi); }

            public SeamlessTerminalPanel(float dpiScale)
            {
                dpi = dpiScale;
                TabStop = false;
                DoubleBuffered = true;
                BackColor = Theme.Current.BgMain;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

                clock.Start();
                fadeTimer = new System.Windows.Forms.Timer { Interval = 16 };
                fadeTimer.Tick += delegate
                {
                    long now = clock.ElapsedMilliseconds;
                    bool animating = false;
                    if (exitingLines.Count > 0 && exitStartMs >= 0)
                    {
                        if (now - exitStartMs >= ExitDurationMs)
                        {
                            exitingLines.Clear();
                            exitStartMs = -1;
                            animating = true;
                        }
                        else
                        {
                            animating = true;
                        }
                    }
                    if (!animating)
                    {
                        for (int i = Math.Max(0, lines.Count - 48); i < lines.Count; i++)
                        {
                            if (now - lines[i].AddedMs < (long)LineFadeDurationMs + 15)
                            {
                                animating = true;
                                break;
                            }
                        }
                    }
                    Invalidate();
                    if (!animating)
                        fadeTimer.Stop();
                };
            }

            public void StartNewBlock(string headerText, LogKind headerKind)
            {
                long now = clock.ElapsedMilliseconds;
                if (lines.Count > 0)
                {
                    int lineH = Math.Max(S(16), S(17));
                    int h = Math.Max(S(40), ClientSize.Height);
                    int visibleCap = Math.Max(1, (h - S(12)) / lineH);
                    int startIdx = lines.Count <= visibleCap
                        ? 0
                        : Math.Max(0, lines.Count - visibleCap - scrollBackLines);
                    int count = Math.Min(visibleCap, lines.Count - startIdx);
                    exitingLines.Clear();
                    for (int i = 0; i < count; i++)
                        exitingLines.Add(lines[startIdx + i]);
                    exitStartMs = now;
                    blockAppearAtMs = now + (long)ExitDurationMs;
                }
                else
                {
                    exitingLines.Clear();
                    exitStartMs = -1;
                    blockAppearAtMs = now;
                }

                lines.Clear();
                scrollBackLines = 0;
                if (!string.IsNullOrEmpty(headerText))
                {
                    lines.Add(new TermLine
                    {
                        Text = headerText,
                        Kind = headerKind,
                        AddedMs = blockAppearAtMs
                    });
                }
                if (!fadeTimer.Enabled) fadeTimer.Start();
                Invalidate();
            }

            public void AppendLine(string text, LogKind kind)
            {
                if (string.IsNullOrEmpty(text)) return;
                long now = clock.ElapsedMilliseconds;
                long baseTs = Math.Max(now, blockAppearAtMs);
                long stagger = lines.Count > 0 ? lines[lines.Count - 1].AddedMs + 14 : baseTs;
                long ts = Math.Max(baseTs, Math.Min(baseTs + 120, stagger));
                lines.Add(new TermLine
                {
                    Text = text,
                    Kind = kind,
                    AddedMs = ts
                });
                if (lines.Count > MaxLines)
                {
                    int trim = lines.Count - MaxLines;
                    lines.RemoveRange(0, trim);
                }
                if (scrollBackLines > 0)
                    scrollBackLines = Math.Min(Math.Max(0, lines.Count - 1), scrollBackLines + 1);
                if (!fadeTimer.Enabled) fadeTimer.Start();
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                ScrollByDelta(e.Delta);
            }

            public void ScrollByDelta(int wheelDelta)
            {
                int lineH = Math.Max(S(16), S(17));
                int visibleCap = Math.Max(1, (ClientSize.Height - S(10)) / lineH);
                int maxScroll = Math.Max(0, lines.Count - visibleCap);
                int step = Math.Max(1, Math.Abs(wheelDelta) / 40);
                if (wheelDelta > 0)
                    scrollBackLines = Math.Min(maxScroll, scrollBackLines + step);
                else if (wheelDelta < 0)
                    scrollBackLines = Math.Max(0, scrollBackLines - step);
                Invalidate();
            }

            static Color BlendColor(Color from, Color to, double t)
            {
                double c = Math.Max(0.0, Math.Min(1.0, t));
                int r = (int)Math.Round(from.R + (to.R - from.R) * c);
                int g = (int)Math.Round(from.G + (to.G - from.G) * c);
                int b = (int)Math.Round(from.B + (to.B - from.B) * c);
                return Color.FromArgb(r, g, b);
            }

            Color ColorForKind(ThemePalette p, LogKind kind)
            {
                switch (kind)
                {
                    case LogKind.Ok: return p.Success;
                    case LogKind.Warn: return p.Warning;
                    case LogKind.Err: return p.Danger;
                    case LogKind.Head: return p.Accent;
                    default: return p.TextSecondary;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(p.BgMain);

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 4 || h <= 10 || (lines.Count == 0 && exitingLines.Count == 0)) return;

                int padTop = S(6);
                int padBot = S(6);
                int lineH = Math.Max(S(16), S(17));
                long now = clock.ElapsedMilliseconds;

                if (exitingLines.Count > 0 && exitStartMs >= 0)
                {
                    double u = Math.Min(1.0, Math.Max(0.0, (now - exitStartMs) / ExitDurationMs));
                    if (u < 1.0)
                    {
                        double remain = (1.0 - u) * (1.0 - u);
                        int driftY = -(int)Math.Round(S(6) * u);
                        using (Font fMono = new Font("Consolas", 8.8f))
                        {
                            int yExit = padTop + driftY;
                            for (int i = 0; i < exitingLines.Count; i++)
                            {
                                TermLine ln = exitingLines[i];
                                Color col = BlendColor(p.BgMain, ColorForKind(p, ln.Kind), remain);
                                TextRenderer.DrawText(g, ln.Text, fMono,
                                    new Rectangle(0, yExit, w - S(4), lineH),
                                    col, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                                yExit += lineH;
                            }
                        }
                        return;
                    }
                    exitingLines.Clear();
                    exitStartMs = -1;
                }

                if (lines.Count == 0) return;

                int visibleCap = Math.Max(1, (h - padTop - padBot) / lineH);
                int maxScroll = Math.Max(0, lines.Count - visibleCap);
                if (scrollBackLines > maxScroll) scrollBackLines = maxScroll;

                int startIdx = lines.Count <= visibleCap
                    ? 0
                    : Math.Max(0, lines.Count - visibleCap - scrollBackLines);
                int count = Math.Min(visibleCap, lines.Count - startIdx);

                using (Font fMono = new Font("Consolas", 8.8f))
                {
                    int y = padTop;
                    for (int i = 0; i < count; i++)
                    {
                        TermLine ln = lines[startIdx + i];
                        if (now < ln.AddedMs)
                        {
                            y += lineH;
                            continue;
                        }
                        long age = now - ln.AddedMs;
                        double t = Math.Min(1.0, age / LineFadeDurationMs);
                        double ease = 1.0 - (1.0 - t) * (1.0 - t);
                        Color baseCol = ColorForKind(p, ln.Kind);
                        Color col = BlendColor(p.BgMain, baseCol, ease);

                        TextRenderer.DrawText(g, ln.Text, fMono,
                            new Rectangle(0, y, w - S(4), lineH),
                            col, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        y += lineH;
                    }
                }

                if (startIdx > 0 && h > S(28))
                {
                    int fadeH = S(22);
                    using (LinearGradientBrush maskBr = new LinearGradientBrush(
                        new Rectangle(0, 0, w, fadeH),
                        Color.FromArgb(245, p.BgMain),
                        Color.FromArgb(0, p.BgMain),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(maskBr, 0, 0, w, fadeH);
                    }
                }

                if (scrollBackLines > 0 && maxScroll > 0)
                {
                    int trackH = Math.Max(S(24), h - padTop - padBot);
                    int thumbH = Math.Max(S(18), (trackH * visibleCap) / Math.Max(visibleCap, lines.Count));
                    int thumbY = padTop + ((trackH - thumbH) * (maxScroll - scrollBackLines)) / maxScroll;
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(90, p.TextMuted)))
                        g.FillRectangle(sb, w - S(3), thumbY, S(2), thumbH);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && fadeTimer != null)
                {
                    fadeTimer.Stop();
                    fadeTimer.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        sealed class FinishAnimationPanel : Panel
        {
            readonly float dpi;
            readonly string title;
            readonly string subtitle;
            readonly System.Windows.Forms.Timer timer;
            readonly Stopwatch clock = new Stopwatch();
            bool notified;

            public event Action CompletedAndHeld;

            int S(int px) { return (int)Math.Round(px * dpi); }

            public FinishAnimationPanel(float dpiScale, string titleText, string subtitleText)
            {
                dpi = dpiScale;
                title = titleText;
                subtitle = subtitleText;
                DoubleBuffered = true;
                BackColor = Theme.Current.BgMain;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

                clock.Start();
                timer = new System.Windows.Forms.Timer { Interval = 16 };
                timer.Tick += delegate
                {
                    if (IsDisposed) return;
                    Invalidate();
                    if (!notified && clock.ElapsedMilliseconds >= 1900)
                    {
                        notified = true;
                        timer.Stop();
                        Action cb = CompletedAndHeld;
                        if (cb != null) cb();
                    }
                };
                timer.Start();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(p.BgMain);

                long ms = clock.ElapsedMilliseconds;
                int w = ClientSize.Width;
                int h = ClientSize.Height;
                int cx = w / 2;
                int cy = h / 2 - S(36);
                int r = S(34);
                Rectangle arcRect = new Rectangle(cx - r, cy - r, r * 2, r * 2);

                using (Pen trackPen = new Pen(p.Border, Math.Max(2.5f, 3f * dpi)))
                    g.DrawEllipse(trackPen, arcRect);

                if (ms < 520)
                {
                    float startAngle = (ms * 0.65f) % 360f;
                    float sweep = 110f + (float)(ms / 520.0) * 180f;
                    using (Pen spinPen = new Pen(p.Accent, Math.Max(3f, 3.6f * dpi)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(spinPen, arcRect, startAngle, sweep);
                }
                else
                {
                    float circleT = (float)Math.Min(1.0, (ms - 520) / 180.0);
                    float sweep = 270f + 90f * circleT;
                    Color ringCol = UiAnim.LerpColor(p.Accent, p.Success, circleT);
                    using (Pen ringPen = new Pen(ringCol, Math.Max(3f, 3.6f * dpi)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(ringPen, arcRect, -90f, sweep);

                    double checkT = Math.Min(1.0, (ms - 600) / 300.0);
                    if (checkT > 0.0)
                    {
                        PointF p1 = new PointF(cx - 14f * dpi, cy + 1f * dpi);
                        PointF p2 = new PointF(cx - 4f * dpi, cy + 11f * dpi);
                        PointF p3 = new PointF(cx + 15f * dpi, cy - 10f * dpi);

                        using (Pen chkPen = new Pen(p.Success, Math.Max(3f, 3.8f * dpi))
                        {
                            StartCap = LineCap.Round,
                            EndCap = LineCap.Round,
                            LineJoin = LineJoin.Round
                        })
                        {
                            if (checkT <= 0.42)
                            {
                                float seg = (float)(checkT / 0.42);
                                PointF mid = new PointF(p1.X + (p2.X - p1.X) * seg, p1.Y + (p2.Y - p1.Y) * seg);
                                g.DrawLine(chkPen, p1, mid);
                            }
                            else
                            {
                                float seg = (float)((checkT - 0.42) / 0.58);
                                PointF end = new PointF(p2.X + (p3.X - p2.X) * seg, p2.Y + (p3.Y - p2.Y) * seg);
                                g.DrawLines(chkPen, new[] { p1, p2, end });
                            }
                        }
                    }
                }

                float txtAlpha = (float)Math.Min(1.0, ms / 320.0);
                Color titleCol = UiAnim.LerpColor(p.BgMain, p.TextPrimary, txtAlpha);
                Color subCol = UiAnim.LerpColor(p.BgMain, p.TextSecondary, txtAlpha);

                using (Font ft = new Font("Segoe UI Semibold", 15.5f))
                    TextRenderer.DrawText(g, title, ft,
                        new Rectangle(S(20), cy + r + S(24), w - S(40), S(32)), titleCol,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                using (Font fs = new Font("Segoe UI", 9.5f))
                    TextRenderer.DrawText(g, subtitle, fs,
                        new Rectangle(S(24), cy + r + S(60), w - S(48), S(26)), subCol,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && timer != null)
                {
                    timer.Stop();
                    timer.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
