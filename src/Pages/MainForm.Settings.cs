using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        sealed class ToggleSwitch : Control
        {
            const double AnimDurationMs = 150.0;

            bool isChecked;
            bool hovered;
            string labelText = "";
            float visualPos;
            float animStartPos;
            long animStartMs;
            readonly System.Windows.Forms.Timer animTimer;
            readonly Stopwatch clock = new Stopwatch();

            public event EventHandler CheckedChanged;

            public bool Checked
            {
                get { return isChecked; }
                set
                {
                    if (isChecked == value) return;
                    isChecked = value;
                    float target = value ? 1f : 0f;
                    if (IsHandleCreated && Visible)
                    {
                        animStartPos = visualPos;
                        animStartMs = clock.ElapsedMilliseconds;
                        if (!animTimer.Enabled) animTimer.Start();
                    }
                    else
                    {
                        visualPos = target;
                        animTimer.Stop();
                        Invalidate();
                    }
                    EventHandler handler = CheckedChanged;
                    if (handler != null) handler(this, EventArgs.Empty);
                }
            }

            public bool OnMainSurface { get; set; }

            public new string Text
            {
                get { return labelText; }
                set { labelText = value ?? ""; Invalidate(); }
            }

            public ToggleSwitch()
            {
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = true;
                BackColor = Theme.Current.BgCard;
                Font = new Font("Segoe UI", 9.0f);
                SetStyle(ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw, true);

                clock.Start();
                animTimer = new System.Windows.Forms.Timer { Interval = 16 };
                animTimer.Tick += delegate
                {
                    double elapsed = Math.Max(0, clock.ElapsedMilliseconds - animStartMs);
                    double t = Math.Min(1.0, elapsed / AnimDurationMs);
                    double inv = 1.0 - t;
                    double ease = 1.0 - inv * inv * inv;
                    float target = isChecked ? 1f : 0f;
                    visualPos = animStartPos + (target - animStartPos) * (float)ease;
                    Invalidate();
                    if (t >= 1.0)
                    {
                        visualPos = target;
                        animTimer.Stop();
                    }
                };

                MouseEnter += delegate { hovered = true; Invalidate(); };
                MouseLeave += delegate { hovered = false; Invalidate(); };
                MouseDown += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        Focus();
                        Checked = !Checked;
                    }
                };
                KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
                    {
                        e.Handled = true;
                        Checked = !Checked;
                    }
                };
            }

            public void RefreshTheme()
            {
                ThemePalette p = Theme.Current;
                BackColor = OnMainSurface ? p.BgMain : p.BgCard;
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

            static GraphicsPath CapsulePath(float x, float y, float w, float h)
            {
                GraphicsPath gp = new GraphicsPath();
                float r = h;
                gp.AddArc(x, y, r, r, 90, 180);
                gp.AddArc(x + w - r, y, r, r, 270, 180);
                gp.CloseFigure();
                return gp;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (hovered && !ClientRectangle.Contains(PointToClient(Control.MousePosition)))
                    hovered = false;
                g.Clear(OnMainSurface ? p.BgMain : p.BgCard);

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 8 || h <= 8) return;

                int trackW = Theme.Scale(this, 36);
                int trackH = Theme.Scale(this, 20);
                int trackX = Theme.Scale(this, 2);
                int trackY = (h - trackH) / 2;

                Color offTrack = hovered ? p.BgHover : p.BgInput;
                Color onTrack = hovered ? p.AccentHover : p.Accent;
                Color trackCol = BlendColor(offTrack, onTrack, visualPos);
                Color offBorder = hovered ? p.Accent : p.Border;
                Color onBorder = hovered ? p.AccentHover : p.Accent;
                Color borderCol = BlendColor(offBorder, onBorder, visualPos);

                using (GraphicsPath tp = CapsulePath(trackX, trackY, trackW, trackH))
                {
                    using (SolidBrush tb = new SolidBrush(trackCol))
                        g.FillPath(tb, tp);
                    using (Pen pen = new Pen(borderCol, 1f))
                        g.DrawPath(pen, tp);
                }

                int pad = Math.Max(2, Theme.Scale(this, 3));
                int knobD = Math.Max(8, trackH - pad * 2);
                float minX = trackX + pad;
                float maxX = trackX + trackW - knobD - pad;
                float kx = minX + (maxX - minX) * visualPos;
                float ky = trackY + (trackH - knobD) / 2f;
                Color knobOff = hovered ? p.TextPrimary : p.TextSecondary;
                Color knobCol = BlendColor(knobOff, Color.White, visualPos);
                using (SolidBrush kb = new SolidBrush(knobCol))
                    g.FillEllipse(kb, kx, ky, knobD, knobD);

                int textX = trackX + trackW + Theme.Scale(this, 12);
                int textW = Math.Max(20, w - textX - 2);
                TextRenderer.DrawText(g, labelText, Font,
                    new Rectangle(textX, 0, textW, h),
                    p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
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

        Panel BuildSettingsPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = true, Particles = particles };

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

            Panel spacer1 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardBehavior = RegisterCard(Theme.CreateCard(14));
            cardBehavior.Dock = DockStyle.Top;
            cardBehavior.Height = 220;
            cardBehavior.Controls.Add(RegisterPrimary(new Label { Text = "Автозапуск, автообновление и мониторинг", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            chkAutostart = RegisterToggle(new ToggleSwitch
            {
                Text = "Запускать Zapret Manager в трее при входе в Windows",
                Location = new Point(14, 44),
                Size = new Size(740, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            });
            chkAutostart.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                bool on = chkAutostart.Checked;
                Task.Run(() => Zapret.SetAutostart(on, Application.ExecutablePath));
            };

            chkSelfAutoUpdate = RegisterToggle(new ToggleSwitch
            {
                Text = "Автоматически обновлять Zapret Manager с GitHub при запуске",
                Location = new Point(14, 77),
                Size = new Size(740, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            });
            chkSelfAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("SelfAutoUpdate", chkSelfAutoUpdate.Checked);
            };

            chkAutoUpdate = RegisterToggle(new ToggleSwitch
            {
                Text = "Проверять обновления zapret-discord-youtube при запуске",
                Location = new Point(14, 110),
                Size = new Size(740, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            });
            chkAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Zapret.SetAutoUpdate(chkAutoUpdate.Checked);
            };

            chkProbeAuto = RegisterToggle(new ToggleSwitch
            {
                Text = "Автоматически проверять пинг каждые 5 минут в трее",
                Location = new Point(14, 143),
                Size = new Size(740, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            });
            chkProbeAuto.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("ProbeEvery5Min", chkProbeAuto.Checked);
            };

            chkWatchdog = RegisterToggle(new ToggleSwitch
            {
                Text = "Детектор падений: предлагать рабочую стратегию при сбое обхода",
                Location = new Point(14, 176),
                Size = new Size(740, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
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

            Panel spacer2 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardActiveDir = RegisterCard(Theme.CreateCard(14));
            cardActiveDir.Dock = DockStyle.Top;
            cardActiveDir.Height = 124;
            cardActiveDir.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Активная папка",
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(14, 12),
                AutoSize = true
            }));
            cardActiveDir.Controls.Add(RegisterSecondary(new Label
            {
                Text = "Путь хранения сборок Zapret, настроек, статистики и пресетов (из мастера настройки)",
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(14, 34),
                AutoSize = true
            }));

            txtSettingsActiveDir = new TextBox
            {
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                AutoSize = false,
                Font = new Font("Consolas", 9.0f),
                Location = new Point(18, 64),
                Size = new Size(512, 20),
                Text = Zapret.ManagerDataDir.TrimEnd('\\')
            };
            inputControls.Add(txtSettingsActiveDir);

            btnActiveDirChange = RegisterButton(Theme.CreateButton("Изменить"));
            btnActiveDirChange.Size = new Size(106, 28);
            btnActiveDirChange.Click += delegate { ChangeActiveDataDirFromSettings(); };

            btnActiveDirOpen = RegisterButton(Theme.CreateButton("Перейти"));
            btnActiveDirOpen.Size = new Size(100, 28);
            btnActiveDirOpen.Click += delegate
            {
                Directory.CreateDirectory(Zapret.ManagerDataDir);
                OpenDir(Zapret.ManagerDataDir);
            };

            lblSettingsActiveDirWarn = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = Theme.Current.Warning,
                Location = new Point(14, 94),
                Size = new Size(740, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AutoEllipsis = true,
                Visible = false
            };

            Rectangle activeDirFrameRect = new Rectangle(14, 60, 500, 28);
            cardActiveDir.Controls.Add(txtSettingsActiveDir);
            cardActiveDir.Controls.Add(btnActiveDirChange);
            cardActiveDir.Controls.Add(btnActiveDirOpen);
            cardActiveDir.Controls.Add(lblSettingsActiveDirWarn);
            Action layoutActiveDir = delegate
            {
                int cw = cardActiveDir.ClientSize.Width;
                if (cw <= 40) cw = 768;
                int padR = S(14);
                int padL = S(14);
                int gap = S(8);
                int rowY = S(60);
                int btnOpenW = S(100);
                int btnChgW = S(106);
                int btnH = S(28);
                if (btnActiveDirOpen != null && !btnActiveDirOpen.IsDisposed)
                {
                    btnActiveDirOpen.Size = new Size(btnOpenW, btnH);
                    btnActiveDirOpen.Location = new Point(Math.Max(padL + S(260), cw - padR - btnOpenW), rowY);
                }
                if (btnActiveDirChange != null && !btnActiveDirChange.IsDisposed && btnActiveDirOpen != null)
                {
                    btnActiveDirChange.Size = new Size(btnChgW, btnH);
                    btnActiveDirChange.Location = new Point(Math.Max(padL + S(140), btnActiveDirOpen.Left - gap - btnChgW), rowY);
                }
                int frameW = btnActiveDirChange != null ? Math.Max(S(140), btnActiveDirChange.Left - padL - gap) : S(400);
                activeDirFrameRect = new Rectangle(padL, rowY, frameW, btnH);
                if (txtSettingsActiveDir != null && !txtSettingsActiveDir.IsDisposed)
                {
                    int boxH = Math.Min(btnH - S(4), Math.Max(S(14), txtSettingsActiveDir.PreferredHeight));
                    int boxY = rowY + Math.Max(0, (btnH - boxH) / 2);
                    txtSettingsActiveDir.Bounds = new Rectangle(padL + S(10), boxY, Math.Max(S(120), frameW - S(20)), boxH);
                }
                if (lblSettingsActiveDirWarn != null && !lblSettingsActiveDirWarn.IsDisposed)
                    lblSettingsActiveDirWarn.Width = Math.Max(S(180), cw - padL - padR);
                cardActiveDir.Invalidate();
            };
            cardActiveDir.Paint += delegate(object s, PaintEventArgs e)
            {
                if (activeDirFrameRect.Width <= 4 || activeDirFrameRect.Height <= 4) return;
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                RectangleF rf = new RectangleF(activeDirFrameRect.X + 0.5f, activeDirFrameRect.Y + 0.5f, activeDirFrameRect.Width - 1f, activeDirFrameRect.Height - 1f);
                float rad = Math.Min(S(6), Math.Min(rf.Width, rf.Height) / 2f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, rad))
                {
                    using (SolidBrush br = new SolidBrush(p.BgInput))
                        g.FillPath(br, gp);
                    using (Pen pen = new Pen(Theme.SecondaryButtonBorder(p), 1f))
                        g.DrawPath(pen, gp);
                }
                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;
            };
            cardActiveDir.Resize += delegate { layoutActiveDir(); };
            layoutActiveDir();

            Panel spacer3 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardWizard = RegisterCard(Theme.CreateCard(14));
            cardWizard.Dock = DockStyle.Top;
            cardWizard.Height = 188;
            cardWizard.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Мастер настройки",
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(14, 12),
                AutoSize = true
            }));

            btnRunOnboardingWizard = RegisterButton(Theme.CreateButton("Запустить мастер", primary: true));
            btnRunOnboardingWizard.Size = new Size(164, 30);
            btnRunOnboardingWizard.Location = new Point(580, 10);
            btnRunOnboardingWizard.Click += delegate { ShowOnboardingOverlay(autoRun: false); };

            lblWizardLastRun = RegisterSecondary(new Label { Location = new Point(14, 48), Size = new Size(740, 22), Font = new Font("Segoe UI", 8.9f), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoEllipsis = true });
            lblWizardVersion = RegisterSecondary(new Label { Location = new Point(14, 74), Size = new Size(740, 22), Font = new Font("Segoe UI", 8.9f), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoEllipsis = true });
            lblWizardStrategy = RegisterSecondary(new Label { Location = new Point(14, 100), Size = new Size(740, 22), Font = new Font("Segoe UI", 8.9f), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoEllipsis = true });
            lblWizardParams = RegisterSecondary(new Label { Location = new Point(14, 126), Size = new Size(740, 22), Font = new Font("Segoe UI", 8.9f), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoEllipsis = true });
            lblWizardPath = RegisterSecondary(new Label { Location = new Point(14, 152), Size = new Size(740, 22), Font = new Font("Segoe UI", 8.9f), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoEllipsis = true });

            cardWizard.Controls.Add(btnRunOnboardingWizard);
            cardWizard.Controls.Add(lblWizardLastRun);
            cardWizard.Controls.Add(lblWizardVersion);
            cardWizard.Controls.Add(lblWizardStrategy);
            cardWizard.Controls.Add(lblWizardParams);
            cardWizard.Controls.Add(lblWizardPath);
            cardWizard.Resize += delegate
            {
                if (btnRunOnboardingWizard != null && !btnRunOnboardingWizard.IsDisposed)
                {
                    btnRunOnboardingWizard.Size = new Size(S(164), S(30));
                    btnRunOnboardingWizard.Location = new Point(Math.Max(S(200), cardWizard.ClientSize.Width - S(14) - btnRunOnboardingWizard.Width), S(10));
                }
            };

            RefreshSettingsActiveDirAndWizard();

            page.Controls.Add(cardWizard);
            page.Controls.Add(spacer3);
            page.Controls.Add(cardActiveDir);
            page.Controls.Add(spacer2);
            page.Controls.Add(cardBehavior);
            page.Controls.Add(spacer1);
            page.Controls.Add(cardTheme);
            return page;
        }

        void ChangeActiveDataDirFromSettings()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog
            {
                Description = "Выберите активную папку для сборок Zapret, конфигов и пресетов",
                UseDescriptionForTitle = true,
                SelectedPath = Zapret.ManagerDataDir.TrimEnd('\\')
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(d.SelectedPath))
                    return;

                string chosen = d.SelectedPath.Trim().TrimEnd('\\');
                if (string.Equals(chosen, Zapret.ManagerDataDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return;

                if (Zapret.PathContainsCyrillic(chosen))
                {
                    bool okCyr = Confirm("Выбранный путь содержит кириллицу — драйвер WinDivert может работать нестабильно.\n\nВсё равно использовать этот путь?\n" + chosen);
                    if (!okCyr) return;
                }

                string err;
                if (!Zapret.SetManagerDataDir(chosen, migrateExisting: true, out err))
                {
                    Warn(err);
                    return;
                }

                LoadAllUiState();
                RefreshStatus();
                RefreshSettingsActiveDirAndWizard();
                Notify("Активная папка обновлена: " + Zapret.ManagerDataDir.TrimEnd('\\'), ToastKind.Success);
            }
        }

        void RefreshSettingsActiveDirAndWizard()
        {
            string activeDir = Zapret.ManagerDataDir.TrimEnd('\\');
            if (txtSettingsActiveDir != null && !txtSettingsActiveDir.IsDisposed)
                txtSettingsActiveDir.Text = activeDir;

            if (lblSettingsActiveDirWarn != null && !lblSettingsActiveDirWarn.IsDisposed)
            {
                bool hasCyr = Zapret.PathContainsCyrillic(activeDir);
                lblSettingsActiveDirWarn.Visible = hasCyr;
                lblSettingsActiveDirWarn.ForeColor = Theme.Current.Warning;
                lblSettingsActiveDirWarn.Text = hasCyr
                    ? "Внимание: в пути есть кириллица — для стабильной работы WinDivert рекомендуется латинский путь (например C:\\ProgramData\\ZapretManager)."
                    : "";
            }

            if (lblWizardLastRun == null || lblWizardLastRun.IsDisposed) return;

            string lastRunAt = Settings.Get("OnboardingLastRunAt", "");
            if (string.IsNullOrWhiteSpace(lastRunAt))
            {
                string curStrat = Settings.Get("LastStrategy", "");
                int presetCnt = PresetManager.GetAll().Count;
                bool completed = Settings.GetBool("OnboardingV2Completed", false) || presetCnt > 0;
                lblWizardLastRun.Text = completed
                    ? (presetCnt > 0 ? "Статус настройки: выполнена (пресеты готовы)" : "Статус настройки: базовая настройка выполнена")
                    : "Последняя настройка: ещё не выполнялась";
                lblWizardVersion.Text = "Активная версия Zapret: " + (Zapret.HasActiveVersion ? Zapret.LocalVersion : "не установлена");
                lblWizardStrategy.Text = "Текущая стратегия: " + (!string.IsNullOrEmpty(curStrat) ? curStrat : "—");
                lblWizardParams.Text = "Сохранённых пресетов: " + presetCnt;
                lblWizardPath.Text = "Активная папка данных: " + activeDir;
                return;
            }

            string mode = Settings.Get("OnboardingMode", "настройка завершена");
            string ver = Settings.Get("OnboardingZapretVersion", Zapret.HasActiveVersion ? Zapret.LocalVersion : "не установлена");
            string conflicts = Settings.Get("OnboardingConflicts", "не проверялись");
            string strat = Settings.Get("OnboardingStrategy", "—");
            string presetsCnt = Settings.Get("OnboardingPresetsCount", PresetManager.GetAll().Count.ToString());
            string prms = Settings.Get("OnboardingParams", "—");
            string dataDir = Settings.Get("OnboardingDataDir", activeDir);

            lblWizardLastRun.Text = string.Format("Последняя настройка: {0}  •  Режим: {1}", lastRunAt, mode);
            lblWizardVersion.Text = string.Format("Версия Zapret: {0}  •  Конфликты: {1}", ver, conflicts);
            lblWizardStrategy.Text = string.Format("Стратегия: {0}  •  Создано пресетов: {1}", strat, presetsCnt);
            lblWizardParams.Text = "Параметры: " + prms;
            lblWizardPath.Text = "Папка при настройке: " + dataDir;
        }

        sealed class TerminalIconButton : Control
        {
            readonly GlyphKind glyph;
            readonly string labelText;
            readonly bool dangerHover;
            bool hovered;
            bool pressed;
            Bitmap cachedGlyph;
            int cachedGlyphSize;
            int cachedGlyphArgb;

            public TerminalIconButton(GlyphKind glyphKind, string text, bool dangerHover = false)
            {
                glyph = glyphKind;
                labelText = text ?? "";
                this.dangerHover = dangerHover;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = false;
                BackColor = Theme.Current.BgMain;
                Font = new Font("Segoe UI Semibold", 8.6f);
                SetStyle(ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.SupportsTransparentBackColor, true);

                MouseEnter += delegate { hovered = true; Invalidate(); };
                MouseLeave += delegate { hovered = false; pressed = false; Invalidate(); };
                MouseDown += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
                };
                MouseUp += delegate
                {
                    if (pressed) { pressed = false; Invalidate(); }
                };
            }

            public void RefreshTheme()
            {
                BackColor = Theme.Current.BgMain;
                if (cachedGlyph != null)
                {
                    cachedGlyph.Dispose();
                    cachedGlyph = null;
                }
                Invalidate();
            }

            static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
            {
                GraphicsPath p = new GraphicsPath();
                float d = r * 2f;
                p.AddArc(x, y, d, d, 180, 90);
                p.AddArc(x + w - d, y, d, d, 270, 90);
                p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                p.AddArc(x, y + h - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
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

                if (hovered && !ClientRectangle.Contains(PointToClient(Control.MousePosition)))
                    hovered = false;

                Color fill = pressed ? p.BgSelected : (hovered ? Theme.SecondaryButtonHover(p) : Theme.SecondaryButtonFill(p));
                Color border = hovered ? (dangerHover ? p.Danger : p.Accent) : Theme.SecondaryButtonBorder(p);
                float r = Math.Max(4f, Math.Min(w, h) / 5f);

                using (GraphicsPath rp = RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, r))
                {
                    using (SolidBrush br = new SolidBrush(fill))
                        g.FillPath(br, rp);
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, rp);
                }

                int iconSz = Math.Max(14, (int)Math.Round(h * 0.50));
                Color accentCol = hovered ? (dangerHover ? p.Danger : p.Accent) : p.TextSecondary;
                int argb = accentCol.ToArgb();
                if (cachedGlyph == null || cachedGlyphSize != iconSz || cachedGlyphArgb != argb)
                {
                    if (cachedGlyph != null) cachedGlyph.Dispose();
                    cachedGlyph = AppIcons.RenderGlyph(glyph, iconSz, accentCol);
                    cachedGlyphSize = iconSz;
                    cachedGlyphArgb = argb;
                }

                int padL = Theme.Scale(this, 10);
                int ix = padL;
                int iy = (h - iconSz) / 2;
                g.DrawImage(cachedGlyph, ix, iy, iconSz, iconSz);

                int gap = Theme.Scale(this, 7);
                int tx = ix + iconSz + gap;
                int tw = Math.Max(12, w - tx - Theme.Scale(this, 8));
                Color txtCol = hovered ? (dangerHover ? p.Danger : p.Accent) : p.TextPrimary;
                TextRenderer.DrawText(g, labelText, Font,
                    new Rectangle(tx, 0, tw, h),
                    txtCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && cachedGlyph != null)
                {
                    cachedGlyph.Dispose();
                    cachedGlyph = null;
                }
                base.Dispose(disposing);
            }
        }

        Panel BuildLogPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };
            Panel bar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 0, 0, 6), BackColor = Color.Transparent };
            FlowLayoutPanel flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            btnLogSave = new TerminalIconButton(GlyphKind.Save, "Сохранить") { Size = new Size(118, 32), Margin = new Padding(0, 0, 8, 0) };
            btnLogSave.Click += delegate { SaveLog(); };

            btnLogClear = new TerminalIconButton(GlyphKind.Trash, "Очистить", dangerHover: true) { Size = new Size(112, 32), Margin = new Padding(0, 0, 8, 0) };
            btnLogClear.Click += delegate { txtLog.Clear(); };

            btnLogOpenDir = new TerminalIconButton(GlyphKind.Folder, "Открыть папку") { Size = new Size(148, 32), Margin = new Padding(0, 0, 8, 0) };
            btnLogOpenDir.Click += delegate { Directory.CreateDirectory(Zapret.LogsDir); OpenDir(Zapret.LogsDir); };

            flow.Controls.Add(btnLogSave);
            flow.Controls.Add(btnLogClear);
            flow.Controls.Add(btnLogOpenDir);
            bar.Controls.Add(flow);

            txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9.2f),
                WordWrap = false,
                ScrollBars = RichTextBoxScrollBars.Both,
                DetectUrls = false
            };

            page.Controls.Add(txtLog);
            page.Controls.Add(bar);
            return page;
        }

        void AppendLog(string text, LogKind kind)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss");
            string tag = kind == LogKind.Err ? "[ERR] " : kind == LogKind.Warn ? "[WARN] " : kind == LogKind.Ok ? "[OK] " : "";
            lock (logBuffer) logBuffer.WriteLine(stamp + "  " + tag + text);
        }

        void FlushLog()
        {
            if (IsWindowDragActive) return;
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
    }
}
