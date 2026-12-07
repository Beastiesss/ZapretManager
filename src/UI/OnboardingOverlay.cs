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
        Button btnStep1Skip;
        Button btnStep1Next;

        Label lblStep2Status;
        ProgressBar pbStep2;
        Label lblStep2Prog;
        Button btnStep2Download;
        Button btnStep2ImportArchive;
        Button btnStep2ImportFolder;
        Button btnStep2Back;
        Button btnStep2Next;
        Button btnStep2Skip;
        bool step2Busy;

        Label lblStep3Status;
        Panel pnlStep3Box;
        ListBox lstStep3Conflicts;
        Label lblStep3Clean;
        Button btnStep3Unload;
        Button btnStep3Rescan;
        Button btnStep3Back;
        Button btnStep3Next;
        Button btnStep3Skip;
        bool step3Scanning;
        readonly List<ConflictItem> step3Conflicts = new List<ConflictItem>();

        AnimatedStrategyListPanel liveList;
        Label lblLiveStatus;
        ProgressBar pbLive;
        Button btnLiveStop;
        Button btnLiveToPresets;
        Button btnLiveSkip;
        bool testRunning;

        readonly List<BypassPreset> builtPresets = new List<BypassPreset>();
        int selectedPresetIndex = 0;
        FlowLayoutPanel presetsFlowPanel;
        readonly List<Panel> presetCardPanels = new List<Panel>();
        Button btnApplySelectedPreset;
        Button btnSaveWithoutApply;
        bool finishApplying;

        public bool PresetsChanged { get; private set; }
        public bool DataDirChanged { get; private set; }
        public BypassPreset AppliedPreset { get; private set; }
        public List<ConflictItem> ScannedConflicts { get; private set; }

        int S(int px) { return (int)Math.Round(px * dpiScale); }

        public OnboardingOverlay(Form owner)
        {
            ownerForm = owner;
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
                if (e.KeyCode == Keys.Escape && currentStep != 5 && !step2Busy && !testRunning && !finishApplying)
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
            if (closing || currentStep == 5) return;
            bool nextClose = closeBtnRect.Contains(e.Location) && !step2Busy && !testRunning && !finishApplying;
            if (nextClose != closeHovered)
            {
                closeHovered = nextClose;
                Cursor = closeHovered ? Cursors.Hand : Cursors.Default;
                Invalidate(Rectangle.Inflate(closeBtnRect, 4, 4));
            }
        }

        void OnOverlayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || closing || currentStep == 5) return;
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
                    Location = new Point(S(14), S(38)),
                    Size = new Size(Math.Max(S(160), btnBrowse.Left - S(26)), S(24)),
                    Font = new Font("Consolas", 9.1f),
                    BackColor = p.BgInput,
                    ForeColor = p.TextPrimary,
                    BorderStyle = BorderStyle.FixedSingle,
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
                        lblCyrillicMsg.Height = S(38);
                        pnlCyrillicBox.Height = S(94);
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

                int footY = h - S(60);
                btnStep1Skip = Theme.CreateButton("Пропустить");
                btnStep1Skip.Size = new Size(S(126), S(34));
                btnStep1Skip.Location = new Point(0, footY);
                btnStep1Skip.Click += delegate { SkipToFinish(); };

                Label lblSkipHint = new Label
                {
                    Text = "Можно пропустить, если уже знаете, как работать с программой",
                    Font = new Font("Segoe UI", 8.0f),
                    ForeColor = p.TextMuted,
                    Location = new Point(0, footY + S(38)),
                    Size = new Size(Math.Max(S(240), w - S(160)), S(18))
                };

                btnStep1Next = Theme.CreateButton("Далее  →", primary: true);
                btnStep1Next.Size = new Size(S(144), S(34));
                btnStep1Next.Location = new Point(w - S(144), footY);
                btnStep1Next.Click += delegate { OnStep1NextClicked(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblDesc);
                contentHost.Controls.Add(pathCard);
                contentHost.Controls.Add(pnlCyrillicBox);
                contentHost.Controls.Add(btnStep1Skip);
                contentHost.Controls.Add(lblSkipHint);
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
            ShowStep2InstallZapret();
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
            btnStep2Skip.Enabled = !busy;
            pbStep2.Visible = busy;
            pbStep2.Value = 0;
            lblStep2Prog.Visible = busy;
            lblStep2Prog.Text = initialStatus;
            Invalidate(new Rectangle(cardRect.Left, cardRect.Top, cardRect.Width, S(76)));
        }

        void ShowStep2InstallZapret()
        {
            TransitionToStep(2, delegate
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
                btnStep2Download.Click += delegate { RunStep2DownloadAsync(); };

                int halfW = (w - S(38)) / 2;
                btnStep2ImportArchive = Theme.CreateButton("Импорт архива (.zip / .rar / .7z)");
                btnStep2ImportArchive.Location = new Point(S(14), S(60));
                btnStep2ImportArchive.Size = new Size(halfW, S(32));
                btnStep2ImportArchive.Click += delegate { RunStep2ImportArchiveAsync(); };

                btnStep2ImportFolder = Theme.CreateButton("Импорт из распакованной папки");
                btnStep2ImportFolder.Location = new Point(S(24) + halfW, S(60));
                btnStep2ImportFolder.Size = new Size(w - S(14) - (S(24) + halfW), S(32));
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

                int footY = h - S(60);
                btnStep2Skip = Theme.CreateButton("Пропустить");
                btnStep2Skip.Size = new Size(S(126), S(34));
                btnStep2Skip.Location = new Point(0, footY);
                btnStep2Skip.Click += delegate { SkipToFinish(); };

                Label lblSkipHint = new Label
                {
                    Text = "Можно пропустить, если уже знаете, как работать с программой",
                    Font = new Font("Segoe UI", 8.0f),
                    ForeColor = p.TextMuted,
                    Location = new Point(0, footY + S(38)),
                    Size = new Size(Math.Max(S(240), w - S(270)), S(18))
                };

                btnStep2Back = Theme.CreateButton("← Назад");
                btnStep2Back.Size = new Size(S(104), S(34));
                btnStep2Back.Location = new Point(w - S(258), footY);
                btnStep2Back.Click += delegate { ShowStep1Path(animate: true); };

                btnStep2Next = Theme.CreateButton("Далее  →", primary: true);
                btnStep2Next.Size = new Size(S(144), S(34));
                btnStep2Next.Location = new Point(w - S(144), footY);
                btnStep2Next.Click += delegate { ShowStep3Conflicts(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblDesc);
                contentHost.Controls.Add(statusCard);
                contentHost.Controls.Add(actionsCard);
                contentHost.Controls.Add(btnStep2Skip);
                contentHost.Controls.Add(lblSkipHint);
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
            TransitionToStep(3, delegate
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
                    BorderStyle = BorderStyle.FixedSingle,
                    BackColor = p.BgInput,
                    ForeColor = p.TextPrimary,
                    Font = new Font("Segoe UI", 9.0f),
                    Visible = false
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
                btnStep3Unload.Size = new Size(S(184), S(30));
                btnStep3Unload.Location = new Point(0, actionY);
                btnStep3Unload.Visible = false;
                btnStep3Unload.Click += delegate { RunStep3UnloadConflictsAsync(); };

                btnStep3Rescan = Theme.CreateButton("Проверить снова");
                btnStep3Rescan.Size = new Size(S(150), S(30));
                btnStep3Rescan.Location = new Point(S(194), actionY);
                btnStep3Rescan.Enabled = false;
                btnStep3Rescan.Click += delegate { RunStep3ScanAsync(); };

                int footY = h - S(60);
                btnStep3Skip = Theme.CreateButton("Пропустить");
                btnStep3Skip.Size = new Size(S(126), S(34));
                btnStep3Skip.Location = new Point(0, footY);
                btnStep3Skip.Click += delegate { SkipToFinish(); };

                Label lblSkipHint = new Label
                {
                    Text = "Можно пропустить, если уже знаете, как работать с программой",
                    Font = new Font("Segoe UI", 8.0f),
                    ForeColor = p.TextMuted,
                    Location = new Point(0, footY + S(38)),
                    Size = new Size(Math.Max(S(240), w - S(270)), S(18))
                };

                btnStep3Back = Theme.CreateButton("← Назад");
                btnStep3Back.Size = new Size(S(104), S(34));
                btnStep3Back.Location = new Point(w - S(258), footY);
                btnStep3Back.Click += delegate { ShowStep2InstallZapret(); };

                btnStep3Next = Theme.CreateButton("Далее  →", primary: true);
                btnStep3Next.Size = new Size(S(144), S(34));
                btnStep3Next.Location = new Point(w - S(144), footY);
                btnStep3Next.Click += delegate { ShowStep4Offer(); };

                contentHost.Controls.Add(lblHead);
                contentHost.Controls.Add(lblDesc);
                contentHost.Controls.Add(lblStep3Status);
                contentHost.Controls.Add(pnlStep3Box);
                contentHost.Controls.Add(btnStep3Unload);
                contentHost.Controls.Add(btnStep3Rescan);
                contentHost.Controls.Add(btnStep3Skip);
                contentHost.Controls.Add(lblSkipHint);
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
                if (IsDisposed || currentStep != 3) return;
                step3Conflicts.Clear();
                step3Conflicts.AddRange(found);
                ScannedConflicts = new List<ConflictItem>(found);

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
                        lstStep3Conflicts.Items.Add(c.DisplayLabel());
                    lblStep3Clean.Visible = false;
                    lstStep3Conflicts.Visible = true;
                    btnStep3Unload.Visible = true;
                    btnStep3Unload.Enabled = true;
                    btnStep3Rescan.Location = new Point(S(194), btnStep3Unload.Top);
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
                BeginInvoke((Action)delegate { if (!IsDisposed && currentStep == 3) RunStep3ScanAsync(); });
        }

        void ShowStep4Offer()
        {
            TransitionToStep(4, delegate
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
                    Text = hasZap ? "" : "Версия Zapret ещё не установлена — вернитесь на шаг 2 или пропустите мастер.",
                    Font = new Font("Segoe UI Semibold", 8.7f),
                    ForeColor = p.Warning,
                    Location = new Point(0, S(298)),
                    Size = new Size(w, S(30)),
                    Visible = !hasZap
                };

                int footY = h - S(60);
                Button btnSkip = Theme.CreateButton("Пропустить");
                btnSkip.Size = new Size(S(126), S(34));
                btnSkip.Location = new Point(0, footY);
                btnSkip.Click += delegate { SkipToFinish(); };

                Label lblSkipHint = new Label
                {
                    Text = "Можно пропустить, если уже знаете, как работать с программой",
                    Font = new Font("Segoe UI", 8.0f),
                    ForeColor = p.TextMuted,
                    Location = new Point(0, footY + S(38)),
                    Size = new Size(Math.Max(S(240), w - S(320)), S(18))
                };

                Button btnBack = Theme.CreateButton("← Назад");
                btnBack.Size = new Size(S(102), S(34));
                btnBack.Location = new Point(w - S(296), footY);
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
                contentHost.Controls.Add(btnSkip);
                contentHost.Controls.Add(lblSkipHint);
                contentHost.Controls.Add(btnBack);
                contentHost.Controls.Add(btnStartTest);
            });
        }

        void StartStep4LiveTest()
        {
            TransitionToStep(4, delegate
            {
                ThemePalette p = Theme.Current;
                int w = contentHost.ClientSize.Width;
                int h = contentHost.ClientSize.Height;

                lblLiveStatus = new Label
                {
                    Text = "Подготовка к проверке стратегий…",
                    Font = new Font("Segoe UI Semibold", 9.6f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(0, S(2)),
                    Size = new Size(w, S(24))
                };

                pbLive = new ProgressBar
                {
                    Location = new Point(0, S(30)),
                    Size = new Size(w, S(16)),
                    Style = ProgressBarStyle.Continuous
                };

                liveList = new AnimatedStrategyListPanel(dpiScale)
                {
                    Location = new Point(0, S(54)),
                    Size = new Size(w, Math.Max(S(140), h - S(122)))
                };

                int footY = h - S(58);
                btnLiveSkip = Theme.CreateButton("Пропустить");
                btnLiveSkip.Size = new Size(S(120), S(34));
                btnLiveSkip.Location = new Point(0, footY);
                btnLiveSkip.Visible = false;
                btnLiveSkip.Click += delegate { SkipToFinish(); };

                Label lblLiveHint = new Label
                {
                    Text = "Неэффективные конфигурации плавно скрываются из списка",
                    Font = new Font("Segoe UI", 8.0f),
                    ForeColor = p.TextMuted,
                    Location = new Point(0, footY + S(38)),
                    Size = new Size(Math.Max(S(240), w - S(320)), S(18))
                };

                btnLiveStop = Theme.CreateButton("Остановить");
                btnLiveStop.Size = new Size(S(124), S(34));
                btnLiveStop.Location = new Point(w - S(124), footY);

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

                contentHost.Controls.Add(lblLiveStatus);
                contentHost.Controls.Add(pbLive);
                contentHost.Controls.Add(liveList);
                contentHost.Controls.Add(btnLiveSkip);
                contentHost.Controls.Add(lblLiveHint);
                contentHost.Controls.Add(btnLiveToPresets);
                contentHost.Controls.Add(btnLiveStop);
            });

            RunLiveTestSequenceAsync();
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
                lblLiveStatus.Text = "Стратегии не найдены в папке Zapret.";
                lblLiveStatus.ForeColor = Theme.Current.Warning;
                btnLiveStop.Visible = false;
                btnLiveSkip.Visible = true;
                return;
            }

            liveList.SetStrategies(strategies);
            OnboardingPortSlot slot = new OnboardingPortSlot();
            List<ProbeTarget> keyTargets = OnboardingEngine.BuildKeyTargets();
            List<ProbeTarget> allTargets = NetworkProbe.AllTargets();
            List<StrategyScanOutcome> scans = new List<StrategyScanOutcome>();

            try
            {
                for (int i = 0; i < strategies.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    string strat = strategies[i];
                    int idx = i;

                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        lblLiveStatus.Text = string.Format("Этап 1/2 — Проверка стратегий ({0}/{1}): {2}", idx + 1, strategies.Count, strat);
                        pbLive.Value = Math.Min(50, ((idx) * 50) / strategies.Count);
                        liveList.MarkTesting(strat);
                    });

                    StrategyScanOutcome scan = await OnboardingEngine.ScanSingleStrategyAsync(strat, keyTargets, slot, token).ConfigureAwait(false);
                    scans.Add(scan);

                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        if (scan.IsPartialEffective)
                            liveList.MarkEffective(strat, scan.DiscordOk, scan.YouTubeOk, scan.AvgMs);
                        else
                            liveList.MarkFadingOut(strat);
                        pbLive.Value = Math.Min(50, ((idx + 1) * 50) / strategies.Count);
                    });
                }

                List<StrategyScanOutcome> effective = new List<StrategyScanOutcome>();
                bool anyFull = false;
                foreach (StrategyScanOutcome sc in scans)
                {
                    if (sc.IsFullEffective) { anyFull = true; break; }
                }

                foreach (StrategyScanOutcome sc in scans)
                {
                    if (anyFull && !sc.IsFullEffective)
                    {
                        if (sc.IsPartialEffective)
                        {
                            string sName = sc.Strategy;
                            BeginInvoke((Action)delegate
                            {
                                if (!IsDisposed) liveList.MarkFadingOut(sName);
                            });
                        }
                        continue;
                    }
                    if (sc.IsPartialEffective)
                        effective.Add(sc);
                }

                await Task.Delay(460, token).ConfigureAwait(false);

                if (effective.Count == 0)
                {
                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        testRunning = false;
                        pbLive.Value = 100;
                        lblLiveStatus.Text = "Эффективных стратегий для текущей сети не найдено — проверьте VPN или пропустите шаг.";
                        lblLiveStatus.ForeColor = Theme.Current.Warning;
                        btnLiveStop.Visible = false;
                        btnLiveSkip.Visible = true;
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

                DiscordVoiceEndpointInfo voiceEp = SmartWatchdog.FindRecentDiscordVoiceEndpoint();
                for (int eIdx = 0; eIdx < effective.Count; eIdx++)
                {
                    token.ThrowIfCancellationRequested();
                    StrategyScanOutcome scan = effective[eIdx];
                    int curIdx = eIdx;

                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        lblLiveStatus.Text = string.Format("Этап 2/2 — Подбор параметров ({0}/{1}): {2}", curIdx + 1, effective.Count, scan.Strategy);
                        pbLive.Value = Math.Min(98, 50 + ((curIdx) * 50) / effective.Count);
                        liveList.MarkTuning(scan.Strategy, "подбор параметров…");
                    });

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
                                    if (!IsDisposed) liveList.MarkTuning(scan.Strategy, detail);
                                });
                            }
                            catch { }
                        },
                        token).ConfigureAwait(false);

                    if (preset != null)
                    {
                        PresetManager.AddOrUpdate(preset);
                        PresetsChanged = true;
                        builtPresets.Add(preset);
                    }

                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        if (preset != null)
                        {
                            liveList.MarkPresetReady(scan.Strategy, preset);
                            btnLiveToPresets.Text = "Перейти к пресетам (" + builtPresets.Count + ")";
                            btnLiveToPresets.Visible = true;
                        }
                        pbLive.Value = Math.Min(100, 50 + ((curIdx + 1) * 50) / effective.Count);
                    });
                }

                await Task.Delay(380, token).ConfigureAwait(false);
                BeginInvoke((Action)delegate
                {
                    if (!IsDisposed)
                    {
                        testRunning = false;
                        ShowStep4Presets();
                    }
                });
            }
            catch (OperationCanceledException)
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) return;
                    testRunning = false;
                    if (builtPresets.Count > 0)
                        ShowStep4Presets();
                    else
                    {
                        lblLiveStatus.Text = "Тестирование остановлено.";
                        btnLiveStop.Visible = false;
                        btnLiveSkip.Visible = true;
                    }
                });
            }
            catch (Exception ex)
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) return;
                    testRunning = false;
                    lblLiveStatus.Text = "Ошибка тестирования: " + ex.Message;
                    lblLiveStatus.ForeColor = Theme.Current.Danger;
                    btnLiveStop.Visible = false;
                    btnLiveSkip.Visible = true;
                });
            }
            finally
            {
                Zapret.KillAllIsolatedTestProcesses();
                if (workCts != null) { workCts.Dispose(); workCts = null; }
            }
        }

        void ShowStep4Presets()
        {
            TransitionToStep(4, delegate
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
                                new Rectangle(S(12), S(8), Math.Max(S(80), card.Width - S(210)), S(22)),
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
                btnSaveWithoutApply.Click += delegate { ShowStep5Finish(); };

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

            BeginInvoke((Action)delegate
            {
                finishApplying = false;
                if (IsDisposed) return;
                if (ok)
                    AppliedPreset = chosen;
                PresetsChanged = true;
                ShowStep5Finish();
            });
        }

        void SkipToFinish()
        {
            if (step2Busy || testRunning || finishApplying) return;
            ShowStep5Finish();
        }

        void ShowStep5Finish()
        {
            Settings.SetBool("OnboardingV2Completed", true);
            Theme.MarkFirstRunCompleted();

            string sub = AppliedPreset != null
                ? ("Запущен пресет: " + AppliedPreset.Strategy)
                : (builtPresets.Count > 0
                    ? ("Сохранено пресетов: " + builtPresets.Count + " — доступны на главной странице «Обход»")
                    : "Всё готово — настройки можно изменить в любой момент");

            TransitionToStep(5, delegate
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
            const int TotalSteps = 5;
            int nodeRadius = Math.Max(5, S(6));
            int gap = S(52);
            int startX = cardRect.Left + S(66) + nodeRadius;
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

            if (currentStep != 5 && !step2Busy && !testRunning && !finishApplying)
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
                if (workCts != null)
                {
                    try { workCts.Cancel(); } catch { }
                    workCts.Dispose();
                    workCts = null;
                }
                Zapret.KillAllIsolatedTestProcesses();
                if (overlayAnimTimer != null)
                {
                    overlayAnimTimer.Stop();
                    overlayAnimTimer.Dispose();
                }
                if (blurredBackdrop != null) blurredBackdrop.Dispose();
                if (logoBmp != null) logoBmp.Dispose();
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

        sealed class AnimatedStrategyListPanel : Panel
        {
            enum RowState { Pending, Testing, Effective, FadingOut, Tuning, PresetReady }

            sealed class RowEntry
            {
                public string Strategy;
                public RowState State;
                public bool DiscordOk;
                public bool YouTubeOk;
                public long AvgMs = -1;
                public string Detail = "ожидание…";
                public float Alpha = 1f;
                public float HeightFactor = 1f;
                public long FadeStartMs;
                public bool Removed;
            }

            readonly float dpi;
            readonly List<RowEntry> rows = new List<RowEntry>();
            readonly System.Windows.Forms.Timer animTimer;
            readonly Stopwatch clock = new Stopwatch();
            readonly int baseRowHeight;
            readonly int rowGap;

            int S(int px) { return (int)Math.Round(px * dpi); }

            public AnimatedStrategyListPanel(float dpiScale)
            {
                dpi = dpiScale;
                baseRowHeight = S(36);
                rowGap = S(5);
                AutoScroll = true;
                DoubleBuffered = true;
                BackColor = Theme.Current.BgCard;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

                animTimer = new System.Windows.Forms.Timer { Interval = 16 };
                animTimer.Tick += OnAnimTick;
                clock.Start();
            }

            public void SetStrategies(IList<string> list)
            {
                rows.Clear();
                if (list != null)
                {
                    foreach (string s in list)
                        rows.Add(new RowEntry { Strategy = s, State = RowState.Pending, Detail = "ожидание…" });
                }
                UpdateScrollExtent();
                Invalidate();
            }

            RowEntry Find(string strategy)
            {
                foreach (RowEntry r in rows)
                {
                    if (string.Equals(r.Strategy, strategy, StringComparison.OrdinalIgnoreCase))
                        return r;
                }
                return null;
            }

            public void MarkTesting(string strategy)
            {
                RowEntry r = Find(strategy);
                if (r == null) return;
                r.State = RowState.Testing;
                r.Detail = "проверка…";
                EnsureRowVisible(r);
                Invalidate();
            }

            public void MarkEffective(string strategy, bool dcOk, bool ytOk, long avgMs)
            {
                RowEntry r = Find(strategy);
                if (r == null) return;
                r.State = RowState.Effective;
                r.DiscordOk = dcOk;
                r.YouTubeOk = ytOk;
                r.AvgMs = avgMs;
                string dc = dcOk ? "DC OK" : "DC —";
                string yt = ytOk ? "YT OK" : "YT —";
                r.Detail = avgMs >= 0 ? (dc + " • " + yt + " • " + avgMs + " мс") : (dc + " • " + yt);
                Invalidate();
            }

            public void MarkFadingOut(string strategy)
            {
                RowEntry r = Find(strategy);
                if (r == null || r.State == RowState.FadingOut || r.Removed) return;
                r.State = RowState.FadingOut;
                r.Detail = "не подошла";
                r.FadeStartMs = clock.ElapsedMilliseconds;
                if (!animTimer.Enabled) animTimer.Start();
                Invalidate();
            }

            public void MarkTuning(string strategy, string detail)
            {
                RowEntry r = Find(strategy);
                if (r == null) return;
                r.State = RowState.Tuning;
                r.Detail = detail ?? "подбор…";
                EnsureRowVisible(r);
                Invalidate();
            }

            public void MarkPresetReady(string strategy, BypassPreset preset)
            {
                RowEntry r = Find(strategy);
                if (r == null) return;
                r.State = RowState.PresetReady;
                r.Detail = preset.ShortBadges() + "  •  " + preset.ParamsSummary();
                Invalidate();
            }

            void EnsureRowVisible(RowEntry target)
            {
                int y = S(4);
                foreach (RowEntry r in rows)
                {
                    if (r.Removed) continue;
                    int h = (int)Math.Round(baseRowHeight * r.HeightFactor);
                    if (r == target)
                    {
                        int curScrollY = -AutoScrollPosition.Y;
                        if (y < curScrollY)
                            AutoScrollPosition = new Point(0, y);
                        else if (y + h + S(6) > curScrollY + ClientSize.Height)
                            AutoScrollPosition = new Point(0, Math.Max(0, y + h + S(6) - ClientSize.Height));
                        return;
                    }
                    y += h + (int)Math.Round(rowGap * r.HeightFactor);
                }
            }

            void UpdateScrollExtent()
            {
                int total = S(8);
                foreach (RowEntry r in rows)
                {
                    if (r.Removed) continue;
                    total += (int)Math.Round((baseRowHeight + rowGap) * r.HeightFactor);
                }
                AutoScrollMinSize = new Size(0, total);
            }

            void OnAnimTick(object sender, EventArgs e)
            {
                long now = clock.ElapsedMilliseconds;
                bool anyActive = false;

                foreach (RowEntry r in rows)
                {
                    if (r.State != RowState.FadingOut || r.Removed) continue;
                    long el = Math.Max(0, now - r.FadeStartMs);
                    double alphaT = Math.Min(1.0, el / 220.0);
                    r.Alpha = (float)(1.0 - alphaT);

                    double collapseT = Math.Max(0.0, Math.Min(1.0, (el - 110.0) / 280.0));
                    double inv = 1.0 - collapseT;
                    double easeOut = 1.0 - inv * inv * inv;
                    r.HeightFactor = (float)Math.Max(0.0, 1.0 - easeOut);

                    if (el >= 400)
                    {
                        r.Alpha = 0f;
                        r.HeightFactor = 0f;
                        r.Removed = true;
                    }
                    else
                    {
                        anyActive = true;
                    }
                }

                UpdateScrollExtent();
                Invalidate();
                if (!anyActive)
                    animTimer.Stop();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(p.BgInput);

                int scrollY = AutoScrollPosition.Y;
                int x = S(8);
                int w = Math.Max(S(140), ClientSize.Width - S(16));
                int y = S(6) + scrollY;

                using (Font fName = new Font("Segoe UI Semibold", 9.0f))
                using (Font fDet = new Font("Segoe UI", 8.4f))
                {
                    foreach (RowEntry r in rows)
                    {
                        if (r.Removed || r.HeightFactor <= 0.02f) continue;
                        int h = (int)Math.Round(baseRowHeight * r.HeightFactor);
                        if (h <= 2) continue;

                        if (y + h >= 0 && y <= ClientSize.Height)
                        {
                            int a = Math.Max(0, Math.Min(255, (int)Math.Round(r.Alpha * 255f)));
                            Color fill = Color.FromArgb(a, r.State == RowState.Testing || r.State == RowState.Tuning ? p.BgSelected : p.BgCard);
                            Color border = Color.FromArgb(a,
                                r.State == RowState.PresetReady ? p.Success :
                                (r.State == RowState.Testing || r.State == RowState.Tuning ? p.Accent :
                                (r.State == RowState.FadingOut ? p.Danger : p.Border)));

                            Rectangle rr = new Rectangle(x, y, w, h);
                            using (SolidBrush br = new SolidBrush(fill))
                                g.FillRectangle(br, rr);
                            using (Pen pen = new Pen(border, 1f))
                                g.DrawRectangle(pen, rr);

                            if (a > 12)
                            {
                                Color nameCol = Color.FromArgb(a, r.State == RowState.Pending ? p.TextMuted : p.TextPrimary);
                                Color detCol = Color.FromArgb(a,
                                    r.State == RowState.PresetReady || (r.State == RowState.Effective && r.DiscordOk && r.YouTubeOk) ? p.Success :
                                    (r.State == RowState.Testing || r.State == RowState.Tuning ? p.Accent :
                                    (r.State == RowState.Effective ? p.Warning :
                                    (r.State == RowState.FadingOut ? p.Danger : p.TextMuted))));

                                int nameW = Math.Max(S(100), w / 2 - S(16));
                                TextRenderer.DrawText(g, r.Strategy, fName,
                                    new Rectangle(x + S(10), y, nameW, h), nameCol,
                                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                                int detX = x + S(12) + nameW;
                                TextRenderer.DrawText(g, r.Detail, fDet,
                                    new Rectangle(detX, y, Math.Max(S(60), w - (detX - x) - S(10)), h), detCol,
                                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                            }
                        }

                        y += h + (int)Math.Round(rowGap * r.HeightFactor);
                    }
                }

                using (Pen op = new Pen(p.Border, 1f))
                    g.DrawRectangle(op, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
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
