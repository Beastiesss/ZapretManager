using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    internal sealed class LogRecord
    {
        public string Stamp;
        public LogKind Kind;
        public string Text;
        public bool IsAdvanced;

        public string FormatLine()
        {
            string tag = Kind == LogKind.Err ? "[ERR] " : Kind == LogKind.Warn ? "[WARN] " : Kind == LogKind.Ok ? "[OK] " : "";
            string prefix = IsAdvanced ? "[winws] " : "";
            return Stamp + "  " + prefix + tag + Text;
        }
    }

    public sealed partial class MainForm : Form
    {
        static readonly (AppThemeMode Mode, string ShortLabel, string FullLabel, Color PreviewBg, Color PreviewAccent)[] BuiltInThemeChips = new[]
        {
            (AppThemeMode.Dark,        "Тёмная",     "Тёмная — классическая тёмная тема",                 Color.FromArgb(18, 18, 20),    Color.FromArgb(14, 165, 233)),
            (AppThemeMode.Light,       "Светлая",    "Светлая — чистая светлая тема",                   Color.FromArgb(244, 244, 245), Color.FromArgb(14, 165, 233)),
            (AppThemeMode.NeuralDark,  "Сеть Т.",    "Сеть (Тёмная) — с анимированными частицами",      Color.FromArgb(18, 18, 20),    Color.FromArgb(99, 102, 241)),
            (AppThemeMode.NeuralLight, "Сеть С.",    "Сеть (Светлая) — светлая с частицами",            Color.FromArgb(244, 244, 245), Color.FromArgb(99, 102, 241)),
            (AppThemeMode.NewYear,     "Новогодняя", "Новогодняя — снег, гирлянда, шапочка",            Color.FromArgb(18, 18, 20),    Color.FromArgb(239, 68, 68))
        };

        sealed class DualColorPreviewButton : Control
        {
            public string LabelText = "";
            public Color SwatchBg = Color.FromArgb(18, 18, 20);
            public Color SwatchAccent = Color.FromArgb(14, 165, 233);
            public bool IsActive;
            public bool ShowDeleteX;
            public event EventHandler DeleteClicked;

            bool hovered;
            bool closeHovered;
            Rectangle closeRect;

            public DualColorPreviewButton()
            {
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                Font = new Font("Segoe UI Semibold", 8.3f);
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw, true);
                MouseEnter += delegate { hovered = true; Invalidate(); };
                MouseLeave += delegate { hovered = false; closeHovered = false; Invalidate(); };
                MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (!ShowDeleteX) return;
                    bool overX = closeRect.Contains(e.Location);
                    if (overX != closeHovered)
                    {
                        closeHovered = overX;
                        Invalidate();
                    }
                };
            }

            protected override void OnClick(EventArgs e)
            {
                if (ShowDeleteX && closeRect.Contains(PointToClient(Control.MousePosition)))
                {
                    if (DeleteClicked != null) DeleteClicked(this, EventArgs.Empty);
                    return;
                }
                base.OnClick(e);
            }

            public int ComputeWidth()
            {
                int textW = TextRenderer.MeasureText(LabelText ?? "", Font).Width;
                int xW = ShowDeleteX ? Theme.Scale(this, 20) : 0;
                return Theme.Scale(this, 32) + textW + xW + Theme.Scale(this, 10);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Theme.ResolveParentBg(this, p.BgCard));
                g.SmoothingMode = SmoothingMode.AntiAlias;

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w < 6 || h < 6) return;

                Color fill = IsActive
                    ? Color.FromArgb(p.IsDark ? 42 : 28, p.Accent)
                    : (hovered ? p.BgHover : p.BgInput);
                Color border = IsActive
                    ? p.Accent
                    : (hovered ? UiAnim.LerpColor(p.Border, p.Accent, 0.65f) : p.Border);

                RectangleF rf = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(Theme.Scale(this, 7), rf.Height / 2f)))
                {
                    using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(border, IsActive ? 1.4f : 1f)) g.DrawPath(pen, gp);
                }

                int d = Math.Max(12, Theme.Scale(this, 14));
                int dx = Theme.Scale(this, 8);
                int dy = (h - d) / 2;
                using (SolidBrush bBg = new SolidBrush(SwatchBg))
                    g.FillPie(bBg, dx, dy, d, d, 90f, 180f);
                using (SolidBrush bAc = new SolidBrush(SwatchAccent))
                    g.FillPie(bAc, dx, dy, d, d, 270f, 180f);
                using (Pen ring = new Pen(p.Border, 1f))
                    g.DrawEllipse(ring, dx, dy, d, d);

                int tx = dx + d + Theme.Scale(this, 6);
                int rightPad = ShowDeleteX ? Theme.Scale(this, 22) : Theme.Scale(this, 8);
                int tw = Math.Max(10, w - tx - rightPad);
                Color fg = IsActive ? p.TextPrimary : (hovered ? p.TextPrimary : p.TextSecondary);
                TextRenderer.DrawText(g, LabelText ?? "", Font,
                    new Rectangle(tx, 0, tw, h), fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (ShowDeleteX)
                {
                    int xSz = Theme.Scale(this, 16);
                    closeRect = new Rectangle(w - xSz - Theme.Scale(this, 4), (h - xSz) / 2, xSz, xSz);
                    Color xCol = closeHovered ? p.Danger : p.TextMuted;
                    TextRenderer.DrawText(g, "×", Font, closeRect, xCol,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                else
                {
                    closeRect = Rectangle.Empty;
                }
            }
        }

        Panel BuildSettingsPage()
        {
            if (settingsTip == null)
                settingsTip = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 8000 };

            Panel page = new ParticleHostPanel { AutoScroll = false, Particles = particles };
            settingsScrollHost = new SmoothScrollContainer { Dock = DockStyle.Fill, BackColor = Theme.Current.BgMain };
            Panel body = settingsScrollHost.Content;

            Panel cardTheme = RegisterCard(Theme.CreateCard(14));
            cardTheme.Dock = DockStyle.Top;
            cardTheme.Height = 204;

            Label lblThemeTitle = RegisterPrimary(new Label
            {
                Text = "Тема оформления",
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(14, 13),
                AutoSize = true
            });
            cardTheme.Controls.Add(lblThemeTitle);

            lblCurrentThemeName = RegisterSecondary(new Label
            {
                Text = "Текущая: " + ThemeDisplayName(Theme.Current.Mode),
                Location = new Point(166, 15),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 8.8f)
            });
            cardTheme.Controls.Add(lblCurrentThemeName);

            btnOpenThemePicker = RegisterButton(Theme.CreateButton("Настроить тему", primary: true));
            btnOpenThemePicker.Size = new Size(166, 30);
            btnOpenThemePicker.Font = new Font("Segoe UI Semibold", 8.7f);
            if (btnOpenThemePicker is ModernButton mbPicker) mbPicker.LeadingGlyph = GlyphKind.Gear;
            btnOpenThemePicker.Click += delegate
            {
                using (ThemePickerOverlay picker = new ThemePickerOverlay(
                    this,
                    (mode, acc, bg) =>
                    {
                        ThemePalette target = Theme.GetBasePalette(mode);
                        bool keepParticles = Theme.Current.HasParticles && target.HasParticles && Theme.Current.IsNewYear == target.IsNewYear;
                        int dur = mode == Theme.Current.Mode ? 333 : 550;
                        ApplyThemeSmooth(() => Theme.SetTheme(mode, acc, bg), durationMs: dur, keepParticlesVisible: keepParticles);
                    }))
                    picker.ShowDialog(this);
                RefreshCustomThemePresetsUi();
                RefreshQuickThemeButtons();
            };
            settingsTip.SetToolTip(btnOpenThemePicker, "Открыть настройку палитры, фона и параметров частиц");
            cardTheme.Controls.Add(btnOpenThemePicker);

            cardTheme.Controls.Add(RegisterSecondary(new Label
            {
                Text = "Темы:",
                Location = new Point(14, 57),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.8f)
            }));

            FlowLayoutPanel quickThemes = new FlowLayoutPanel
            {
                Location = new Point(108, 50),
                Size = new Size(640, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = false,
                BackColor = Theme.Current.BgCard
            };
            quickThemesFlow = quickThemes;
            quickThemeButtons.Clear();
            foreach (var ti in BuiltInThemeChips)
            {
                AppThemeMode captured = ti.Mode;
                DualColorPreviewButton chip = new DualColorPreviewButton
                {
                    LabelText = ti.ShortLabel,
                    SwatchBg = ti.PreviewBg,
                    SwatchAccent = ti.PreviewAccent,
                    IsActive = Theme.Current.Mode == captured,
                    Height = 28,
                    Margin = new Padding(0, 2, 7, 0),
                    Tag = captured.ToString()
                };
                chip.Width = chip.ComputeWidth();
                chip.Click += delegate { SwitchTheme(captured); };
                settingsTip.SetToolTip(chip, ti.FullLabel);
                quickThemes.Controls.Add(chip);
            }
            cardTheme.Controls.Add(quickThemes);

            cardTheme.Controls.Add(RegisterSecondary(new Label
            {
                Text = "Мои пресеты:",
                Location = new Point(14, 96),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.8f)
            }));

            customThemePresetsFlow = new FlowLayoutPanel
            {
                Location = new Point(108, 89),
                Size = new Size(640, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = false,
                AutoScroll = false,
                BackColor = Theme.Current.BgCard
            };
            cardTheme.Controls.Add(customThemePresetsFlow);
            RefreshCustomThemePresetsUi();

            FlowLayoutPanel swatchRow = new FlowLayoutPanel
            {
                Location = new Point(14, 136),
                Size = new Size(740, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = true,
                BackColor = Theme.Current.BgCard
            };
            swatchRowFlow = swatchRow;

            Label lblAcc = RegisterSecondary(new Label
            {
                Text = "Акцент:",
                AutoSize = true,
                Margin = new Padding(0, 7, 6, 0),
                Font = new Font("Segoe UI", 8.8f)
            });
            swatchRow.Controls.Add(lblAcc);

            quickAccentSwatches.Clear();
            Color[] quickAccents = new[]
            {
                Color.FromArgb(14, 165, 233),
                Color.FromArgb(99, 102, 241),
                Color.FromArgb(168, 85, 247),
                Color.FromArgb(236, 72, 153),
                Color.FromArgb(239, 68, 68),
                Color.FromArgb(249, 115, 22),
                Color.FromArgb(34, 197, 94)
            };
            foreach (Color col in quickAccents)
            {
                Color capturedCol = col;
                Panel sw = new Panel
                {
                    Size = new Size(24, 24),
                    Margin = new Padding(0, 3, 5, 0),
                    Cursor = Cursors.Hand,
                    BackColor = Color.Transparent,
                    Tag = capturedCol
                };
                sw.Paint += delegate(object s, PaintEventArgs e)
                {
                    ThemePalette p = Theme.Current;
                    Graphics g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Theme.ResolveParentBg(sw, p.BgCard));
                    bool picked = p.Accent.ToArgb() == capturedCol.ToArgb();
                    using (SolidBrush br = new SolidBrush(capturedCol))
                        g.FillEllipse(br, 3, 3, 18, 18);
                    if (picked)
                    {
                        using (Pen ring = new Pen(p.TextPrimary, 2f))
                            g.DrawEllipse(ring, 1, 1, 22, 22);
                    }
                };
                sw.Click += delegate
                {
                    StartAccentTransition(capturedCol);
                };
                quickAccentSwatches.Add(sw);
                swatchRow.Controls.Add(sw);
            }

            Button btnAccentDropper = RegisterButton(Theme.CreateButton(""));
            btnAccentDropper.Size = new Size(26, 26);
            btnAccentDropper.Margin = new Padding(2, 2, 4, 0);
            if (btnAccentDropper is ModernButton mbAccDrop) { mbAccDrop.LeadingGlyph = GlyphKind.Eyedropper; mbAccDrop.AccentGlyph = true; }
            settingsTip.SetToolTip(btnAccentDropper, "Выбрать произвольный цвет акцента");
            btnAccentDropper.Click += delegate
            {
                using (ColorDialog dlg = new ColorDialog { FullOpen = true, Color = Theme.Current.Accent })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        StartAccentTransition(dlg.Color);
                    }
                }
            };
            swatchRow.Controls.Add(btnAccentDropper);

            Button btnAccentReset = RegisterButton(Theme.CreateButton(""));
            btnAccentReset.Size = new Size(26, 26);
            btnAccentReset.Margin = new Padding(0, 2, 12, 0);
            if (btnAccentReset is ModernButton mbAccRst) mbAccRst.LeadingGlyph = GlyphKind.Refresh;
            settingsTip.SetToolTip(btnAccentReset, "Сбросить цвет акцента");
            btnAccentReset.Click += delegate
            {
                StartAccentTransition(null);
            };
            swatchRow.Controls.Add(btnAccentReset);

            Panel sepSwatch = new Panel
            {
                Size = new Size(1, 20),
                Margin = new Padding(0, 5, 12, 0),
                BackColor = Theme.Current.Border
            };
            sepSwatch.Paint += delegate(object s, PaintEventArgs e) { e.Graphics.Clear(Theme.Current.Border); };
            swatchRow.Controls.Add(sepSwatch);

            Label lblBg = RegisterSecondary(new Label
            {
                Text = "Фон:",
                AutoSize = true,
                Margin = new Padding(0, 7, 6, 0),
                Font = new Font("Segoe UI", 8.8f)
            });
            swatchRow.Controls.Add(lblBg);

            BuildQuickBackgroundSwatchesInto(swatchRow);

            Button btnBgDropper = RegisterButton(Theme.CreateButton(""));
            btnBgDropper.Size = new Size(26, 26);
            btnBgDropper.Margin = new Padding(2, 2, 4, 0);
            if (btnBgDropper is ModernButton mbBgDrop) { mbBgDrop.LeadingGlyph = GlyphKind.Eyedropper; mbBgDrop.AccentGlyph = true; }
            settingsTip.SetToolTip(btnBgDropper, "Выбрать произвольный цвет фона (с защитой читаемости)");
            btnBgDropper.Click += delegate
            {
                using (ColorDialog dlg = new ColorDialog { FullOpen = true, Color = Theme.Current.BgMain })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        Color safe = Theme.SanitizeCustomBackground(dlg.Color, Theme.Current.IsDark);
                        ApplyThemeSmooth(() => Theme.SetTheme(Theme.Current.Mode, Theme.CustomAccent, safe), durationMs: 333, keepParticlesVisible: true);
                    }
                }
            };
            swatchRow.Controls.Add(btnBgDropper);

            Button btnBgReset = RegisterButton(Theme.CreateButton(""));
            btnBgReset.Size = new Size(26, 26);
            btnBgReset.Margin = new Padding(0, 2, 0, 0);
            if (btnBgReset is ModernButton mbBgRst) mbBgRst.LeadingGlyph = GlyphKind.Refresh;
            settingsTip.SetToolTip(btnBgReset, "Сбросить цвет фона");
            btnBgReset.Click += delegate
            {
                ApplyThemeSmooth(() => Theme.SetTheme(Theme.Current.Mode, Theme.CustomAccent, null), durationMs: 333, keepParticlesVisible: true);
            };
            swatchRow.Controls.Add(btnBgReset);

            cardTheme.Controls.Add(swatchRow);

            Label lblThemeHint = RegisterSecondary(new Label
            {
                Text = "Нажмите «Настроить тему» (шестерёнка) для частиц, палитры и фона. Пипетки задают любой цвет — фон автоматически ограничен для читаемости.",
                Location = new Point(14, 174),
                Size = new Size(740, 20),
                Font = new Font("Segoe UI", 8.0f),
                AutoEllipsis = true
            });
            cardTheme.Controls.Add(lblThemeHint);

            Action layoutThemeCard = delegate
            {
                int cw = cardTheme.ClientSize.Width;
                if (cw <= 40) cw = 768;
                if (btnOpenThemePicker != null && !btnOpenThemePicker.IsDisposed)
                {
                    btnOpenThemePicker.Location = new Point(
                        Math.Max(S(320), cw - btnOpenThemePicker.Width - S(14)),
                        S(9));
                }
                int rowW = Math.Max(S(240), cw - S(122));
                quickThemes.Width = rowW;
                if (customThemePresetsFlow != null) customThemePresetsFlow.Width = rowW;
                swatchRow.Width = Math.Max(S(240), cw - S(28));
                lblThemeHint.Width = Math.Max(S(200), cw - S(28));
            };
            cardTheme.Resize += delegate { layoutThemeCard(); };
            layoutThemeCard();

            Panel spacer1 = new Panel { Dock = DockStyle.Top, Height = 10 };
            Panel cardBehavior = RegisterCard(Theme.CreateCard(14));
            cardBehavior.Dock = DockStyle.Top;
            cardBehavior.Height = 206;
            cardBehavior.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Автозапуск, автообновление и мониторинг",
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(14, 10),
                AutoSize = true
            }));

            behaviorRowIcons.Clear();
            Func<GlyphKind, int, PictureBox> addBehaviorIcon = delegate(GlyphKind kind, int rowY)
            {
                PictureBox pb = new PictureBox
                {
                    Location = new Point(14, rowY + 5),
                    Size = new Size(16, 16),
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Theme.Current.BgCard,
                    Tag = kind,
                    Image = AppIcons.RenderGlyph(kind, 16, Theme.Current.Accent)
                };
                behaviorRowIcons.Add(pb);
                cardBehavior.Controls.Add(pb);
                return pb;
            };

            List<Label> behaviorLabels = new List<Label>();
            Func<int, string, Label> addBehaviorLabel = delegate(int rowY, string text)
            {
                Label lbl = RegisterPrimary(new Label
                {
                    Text = text,
                    Location = new Point(88, rowY + 4),
                    Size = new Size(666, 20),
                    Font = new Font("Segoe UI", 9.0f),
                    AutoEllipsis = true,
                    Cursor = Cursors.Default,
                    BackColor = Theme.Current.BgCard
                });
                behaviorLabels.Add(lbl);
                cardBehavior.Controls.Add(lbl);
                return lbl;
            };

            string tipAutostart = "Автоматически запускает Zapret Manager свёрнутым в фон при входе в Windows.";
            addBehaviorIcon(GlyphKind.Power, 40);
            chkAutostart = RegisterToggle(new ToggleSwitch
            {
                Text = "",
                Location = new Point(38, 40),
                Size = new Size(44, 26),
                SwitchOnlyHitbox = true
            });
            settingsTip.SetToolTip(chkAutostart, tipAutostart);
            addBehaviorLabel(40, "Запускать Zapret Manager в фоне при входе в Windows");
            chkAutostart.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                bool on = chkAutostart.Checked;
                Task.Run(() => Zapret.SetAutostart(on, Application.ExecutablePath));
            };

            string tipSelfUpd = "При каждом старте проверяет новую версию программы на GitHub и автоматически устанавливает её.";
            addBehaviorIcon(GlyphKind.Refresh, 71);
            chkSelfAutoUpdate = RegisterToggle(new ToggleSwitch
            {
                Text = "",
                Location = new Point(38, 71),
                Size = new Size(44, 26),
                SwitchOnlyHitbox = true
            });
            settingsTip.SetToolTip(chkSelfAutoUpdate, tipSelfUpd);
            addBehaviorLabel(71, "Автоматически обновлять Zapret Manager с GitHub при запуске");
            chkSelfAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("SelfAutoUpdate", chkSelfAutoUpdate.Checked);
            };

            string tipZapretUpd = "Проверяет выход новых релизов оригинальной сборки Flowseal (zapret-discord-youtube) и уведомляет о них.";
            addBehaviorIcon(GlyphKind.Download, 102);
            chkAutoUpdate = RegisterToggle(new ToggleSwitch
            {
                Text = "",
                Location = new Point(38, 102),
                Size = new Size(44, 26),
                SwitchOnlyHitbox = true
            });
            settingsTip.SetToolTip(chkAutoUpdate, tipZapretUpd);
            addBehaviorLabel(102, "Проверять обновления zapret-discord-youtube при запуске");
            chkAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Zapret.SetAutoUpdate(chkAutoUpdate.Checked);
            };

            string tipProbe = "Периодически в фоне измеряет доступность и пинг Discord и YouTube, чтобы вовремя заметить сбой.";
            addBehaviorIcon(GlyphKind.Pulse, 133);
            chkProbeAuto = RegisterToggle(new ToggleSwitch
            {
                Text = "",
                Location = new Point(38, 133),
                Size = new Size(44, 26),
                SwitchOnlyHitbox = true
            });
            settingsTip.SetToolTip(chkProbeAuto, tipProbe);
            addBehaviorLabel(133, "Автоматически проверять пинг каждые 5 минут в фоне");
            chkProbeAuto.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("ProbeEvery5Min", chkProbeAuto.Checked);
            };

            string tipWatchdog = "Отслеживает обрывы Discord и YouTube при работающем обходе. Если текущая стратегия перестаёт помогать, тихо подберёт рабочую и предложит переключиться — само соединение не рвёт.";
            addBehaviorIcon(GlyphKind.ShieldCheck, 164);
            chkWatchdog = RegisterToggle(new ToggleSwitch
            {
                Text = "",
                Location = new Point(38, 164),
                Size = new Size(44, 26),
                SwitchOnlyHitbox = true
            });
            settingsTip.SetToolTip(chkWatchdog, tipWatchdog);
            addBehaviorLabel(164, "Детектор падений: предлагать рабочую стратегию при сбое обхода");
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
            cardBehavior.Resize += delegate
            {
                int w = Math.Max(S(160), cardBehavior.ClientSize.Width - S(102));
                for (int i = 0; i < behaviorLabels.Count; i++)
                {
                    Label bl = behaviorLabels[i];
                    if (bl != null && !bl.IsDisposed) bl.Width = w;
                }
            };

            Panel spacer2 = new Panel { Dock = DockStyle.Top, Height = 10 };
            Panel cardActiveDir = RegisterCard(Theme.CreateCard(14));
            cardActiveDir.Dock = DockStyle.Top;
            cardActiveDir.Height = 112;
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
                Size = new Size(490, 20),
                Text = Zapret.ManagerDataDir.TrimEnd('\\')
            };
            inputControls.Add(txtSettingsActiveDir);

            btnActiveDirChange = RegisterButton(Theme.CreateButton("Изменить"));
            btnActiveDirChange.Size = new Size(118, 28);
            if (btnActiveDirChange is ModernButton mbDirChg) mbDirChg.LeadingGlyph = GlyphKind.Folder;
            btnActiveDirChange.Click += delegate { ChangeActiveDataDirFromSettings(); };

            btnActiveDirOpen = RegisterButton(Theme.CreateButton("Перейти"));
            btnActiveDirOpen.Size = new Size(112, 28);
            if (btnActiveDirOpen is ModernButton mbDirOpen) mbDirOpen.LeadingGlyph = GlyphKind.ArrowRight;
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

            Rectangle activeDirFrameRect = new Rectangle(14, 60, 480, 28);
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
                int btnOpenW = S(112);
                int btnChgW = S(118);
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

            Panel spacer3 = new Panel { Dock = DockStyle.Top, Height = 10 };
            Panel cardWizard = RegisterCard(Theme.CreateCard(14));
            cardWizard.Dock = DockStyle.Top;
            cardWizard.Height = 172;
            cardWizard.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Мастер настройки",
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(14, 12),
                AutoSize = true
            }));

            btnRunOnboardingWizard = RegisterButton(Theme.CreateButton("Запустить мастер", primary: true));
            btnRunOnboardingWizard.Size = new Size(180, 30);
            btnRunOnboardingWizard.Location = new Point(564, 10);
            if (btnRunOnboardingWizard is ModernButton mbWizRun) mbWizRun.LeadingGlyph = GlyphKind.Sparkles;
            btnRunOnboardingWizard.Click += delegate { ShowOnboardingOverlay(autoRun: false); };

            lblWizardLastRun = RegisterSecondary(new Label { Location = new Point(14, 44), Size = new Size(740, 20), Font = new Font("Segoe UI", 8.8f), AutoEllipsis = true });
            lblWizardVersion = RegisterSecondary(new Label { Location = new Point(14, 67), Size = new Size(740, 20), Font = new Font("Segoe UI", 8.8f), AutoEllipsis = true });
            lblWizardStrategy = RegisterSecondary(new Label { Location = new Point(14, 90), Size = new Size(740, 20), Font = new Font("Segoe UI", 8.8f), AutoEllipsis = true });
            lblWizardParams = RegisterSecondary(new Label { Location = new Point(14, 113), Size = new Size(740, 20), Font = new Font("Segoe UI", 8.8f), AutoEllipsis = true });
            lblWizardPath = RegisterSecondary(new Label { Location = new Point(14, 136), Size = new Size(740, 20), Font = new Font("Segoe UI", 8.8f), AutoEllipsis = true });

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
                    btnRunOnboardingWizard.Size = new Size(S(180), S(30));
                    btnRunOnboardingWizard.Location = new Point(Math.Max(S(200), cardWizard.ClientSize.Width - S(14) - btnRunOnboardingWizard.Width), S(10));
                }
                int lw = Math.Max(S(200), cardWizard.ClientSize.Width - S(28));
                lblWizardLastRun.Width = lw;
                lblWizardVersion.Width = lw;
                lblWizardStrategy.Width = lw;
                lblWizardParams.Width = lw;
                lblWizardPath.Width = lw;
            };

            RefreshSettingsActiveDirAndWizard();

            body.Controls.Add(cardWizard);
            body.Controls.Add(spacer3);
            body.Controls.Add(cardActiveDir);
            body.Controls.Add(spacer2);
            body.Controls.Add(cardBehavior);
            body.Controls.Add(spacer1);
            body.Controls.Add(cardTheme);
            page.Controls.Add(settingsScrollHost);
            return page;
        }

        void RefreshBehaviorIcons()
        {
            ThemePalette p = Theme.Current;
            Color acc = p.Accent;
            for (int i = 0; i < behaviorRowIcons.Count; i++)
            {
                PictureBox pb = behaviorRowIcons[i];
                if (pb == null || pb.IsDisposed || !(pb.Tag is GlyphKind kind)) continue;
                pb.BackColor = p.BgCard;
                Image old = pb.Image;
                pb.Image = AppIcons.RenderGlyph(kind, 16, acc);
                if (old != null) old.Dispose();
            }
        }

        void RefreshCustomThemePresetsUi()
        {
            if (customThemePresetsFlow == null || customThemePresetsFlow.IsDisposed) return;
            customThemePresetsFlow.SuspendLayout();
            try
            {
                while (customThemePresetsFlow.Controls.Count > 0)
                {
                    Control old = customThemePresetsFlow.Controls[0];
                    customThemePresetsFlow.Controls.RemoveAt(0);
                    old.Dispose();
                }

                List<CustomThemePreset> presets = CustomThemePresetStore.Load();
                for (int i = 0; i < presets.Count; i++)
                {
                    CustomThemePreset captured = presets[i];
                    int capturedIdx = i;
                    AppThemeMode m = CustomThemePresetStore.ParseMode(captured.Mode);
                    ThemePalette previewPal = Theme.BuildPalette(
                        m,
                        CustomThemePresetStore.TryParseHex(captured.AccentHex),
                        CustomThemePresetStore.TryParseHex(captured.BgHex));

                    DualColorPreviewButton chip = new DualColorPreviewButton
                    {
                        LabelText = captured.Name,
                        SwatchBg = previewPal.BgMain,
                        SwatchAccent = previewPal.Accent,
                        ShowDeleteX = true,
                        Height = 28,
                        Margin = new Padding(0, 2, 7, 0)
                    };
                    chip.Width = chip.ComputeWidth();
                    chip.Click += delegate
                    {
                        AppThemeMode mode = CustomThemePresetStore.ParseMode(captured.Mode);
                        Color? acc = CustomThemePresetStore.TryParseHex(captured.AccentHex);
                        Color? bg = CustomThemePresetStore.TryParseHex(captured.BgHex);
                        ThemePalette target = Theme.GetBasePalette(mode);
                        bool keepParticles = Theme.Current.HasParticles && target.HasParticles && Theme.Current.IsNewYear == target.IsNewYear;
                        int dur = mode == Theme.Current.Mode ? 333 : 550;
                        ApplyThemeSmooth(delegate
                        {
                            Settings.Set("NeuralCount", captured.NeuralCount.ToString());
                            Settings.Set("NeuralOpacity", captured.NeuralOpacity.ToString());
                            Settings.Set("NeuralRadius", captured.NeuralRadius.ToString());
                            Theme.SetTheme(mode, acc, bg);
                        }, durationMs: dur, keepParticlesVisible: keepParticles);
                        Notify("Применён пресет темы: " + captured.Name, ToastKind.Success);
                    };
                    chip.DeleteClicked += delegate
                    {
                        List<CustomThemePreset> all = CustomThemePresetStore.Load();
                        if (capturedIdx >= 0 && capturedIdx < all.Count)
                        {
                            string removedName = all[capturedIdx].Name;
                            all.RemoveAt(capturedIdx);
                            CustomThemePresetStore.Save(all);
                            RefreshCustomThemePresetsUi();
                            Notify("Пресет удалён: " + removedName, ToastKind.Info);
                        }
                    };
                    if (settingsTip != null)
                        settingsTip.SetToolTip(chip, captured.Name + " (" + ThemeDisplayName(m) + ") — клик: применить, ×: удалить");
                    customThemePresetsFlow.Controls.Add(chip);
                }

                Button btnSavePreset = Theme.CreateButton("Сохранить текущий");
                btnSavePreset.Size = new Size(156, 28);
                btnSavePreset.Margin = new Padding(0, 2, 0, 0);
                btnSavePreset.Font = new Font("Segoe UI Semibold", 8.2f);
                if (btnSavePreset is ModernButton mbSaveP) { mbSaveP.LeadingGlyph = GlyphKind.Plus; mbSaveP.AccentGlyph = true; }
                Theme.StyleButton(btnSavePreset, Theme.Current);
                btnSavePreset.Click += delegate
                {
                    int nextNum = CustomThemePresetStore.Load().Count + 1;
                    using (PromptThemePresetDialog dlg = new PromptThemePresetDialog("Мой пресет " + nextNum))
                    {
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                        List<CustomThemePreset> all = CustomThemePresetStore.Load();
                        all.Add(CustomThemePresetStore.CaptureCurrent(dlg.PresetName));
                        CustomThemePresetStore.Save(all);
                        RefreshCustomThemePresetsUi();
                        Notify("Сохранён пресет темы: " + dlg.PresetName, ToastKind.Success);
                    }
                };
                if (settingsTip != null)
                    settingsTip.SetToolTip(btnSavePreset, "Сохранить текущую тему, акцент, фон и частицы как свой пресет");
                customThemePresetsFlow.Controls.Add(btnSavePreset);
            }
            finally
            {
                customThemePresetsFlow.ResumeLayout(true);
            }
        }

        static readonly Color[] QuickDarkBgPresets = new[]
        {
            Color.FromArgb(18, 18, 20),
            Color.FromArgb(15, 18, 24),
            Color.FromArgb(20, 17, 25),
            Color.FromArgb(16, 22, 20),
            Color.FromArgb(24, 19, 17),
            Color.FromArgb(26, 26, 30)
        };

        static readonly Color[] QuickLightBgPresets = new[]
        {
            Color.FromArgb(244, 244, 245),
            Color.FromArgb(238, 242, 248),
            Color.FromArgb(244, 240, 248),
            Color.FromArgb(239, 246, 242),
            Color.FromArgb(248, 243, 238),
            Color.FromArgb(234, 234, 238)
        };

        void BuildQuickBackgroundSwatchesInto(FlowLayoutPanel target)
        {
            quickBgSwatches.Clear();
            for (int i = 0; i < 6; i++)
            {
                int slot = i;
                Panel sw = new Panel
                {
                    Size = new Size(24, 24),
                    Margin = new Padding(0, 3, 5, 0),
                    Cursor = Cursors.Hand,
                    BackColor = Color.Transparent,
                    Tag = slot
                };
                sw.Paint += delegate(object s, PaintEventArgs e)
                {
                    ThemePalette p = Theme.Current;
                    Color[] list = p.IsDark ? QuickDarkBgPresets : QuickLightBgPresets;
                    Color col = Theme.SanitizeCustomBackground(list[slot], p.IsDark);
                    Graphics g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Theme.ResolveParentBg(sw, p.BgCard));
                    bool picked = Theme.CustomBackground.HasValue
                        ? (Theme.CustomBackground.Value.ToArgb() == col.ToArgb())
                        : (slot == 0);
                    using (SolidBrush br = new SolidBrush(col))
                        g.FillEllipse(br, 3, 3, 18, 18);
                    using (Pen edge = new Pen(picked ? p.Accent : p.Border, picked ? 2f : 1f))
                        g.DrawEllipse(edge, picked ? 1 : 3, picked ? 1 : 3, picked ? 22 : 18, picked ? 22 : 18);
                };
                sw.Click += delegate
                {
                    ThemePalette cur = Theme.Current;
                    Color[] list = cur.IsDark ? QuickDarkBgPresets : QuickLightBgPresets;
                    Color chosen = Theme.SanitizeCustomBackground(list[slot], cur.IsDark);
                    AppThemeMode curMode = cur.Mode;
                    Color? curAcc = Theme.CustomAccent;
                    ApplyThemeSmooth(() => Theme.SetTheme(curMode, curAcc, slot == 0 ? (Color?)null : chosen), durationMs: 333, keepParticlesVisible: true);
                };
                quickBgSwatches.Add(sw);
                target.Controls.Add(sw);
            }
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

                winwsLogTailer = new WinwsLogTailer(Zapret.WinwsLiveLogPath);
                LoadAllUiState();
                RefreshStatus();
                RefreshSettingsActiveDirAndWizard();
                RefreshCustomThemePresetsUi();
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
            GlyphKind glyph;
            string labelText;
            readonly bool dangerHover;
            bool isActiveAccent;
            bool hovered;
            bool pressed;
            Bitmap cachedGlyph;
            int cachedGlyphSize;
            int cachedGlyphArgb;
            GlyphKind cachedGlyphKind;

            public bool IsActiveAccent
            {
                get { return isActiveAccent; }
                set { if (isActiveAccent != value) { isActiveAccent = value; Invalidate(); } }
            }

            public TerminalIconButton(GlyphKind glyphKind, string text, bool dangerHover = false)
            {
                glyph = glyphKind;
                labelText = text ?? "";
                this.dangerHover = dangerHover;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = false;
                BackColor = Theme.Current.BgMain;
                Font = new Font("Segoe UI Semibold", 8.5f);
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

            public void UpdateContent(GlyphKind newGlyph, string newText)
            {
                glyph = newGlyph;
                labelText = newText ?? "";
                Invalidate();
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

                Color fill = isActiveAccent
                    ? Color.FromArgb(p.IsDark ? 44 : 28, p.Accent)
                    : (pressed ? p.BgSelected : (hovered ? Theme.SecondaryButtonHover(p) : Theme.SecondaryButtonFill(p)));
                Color border = isActiveAccent
                    ? p.Accent
                    : (hovered ? (dangerHover ? p.Danger : p.Accent) : Theme.SecondaryButtonBorder(p));
                float r = Math.Max(4f, Math.Min(w, h) / 5f);

                using (GraphicsPath rp = RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, r))
                {
                    using (SolidBrush br = new SolidBrush(fill))
                        g.FillPath(br, rp);
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, rp);
                }

                int iconSz = Math.Max(14, (int)Math.Round(h * 0.50));
                Color accentCol = isActiveAccent
                    ? p.Accent
                    : (hovered ? (dangerHover ? p.Danger : p.Accent) : p.TextSecondary);
                int argb = accentCol.ToArgb();
                if (cachedGlyph == null || cachedGlyphSize != iconSz || cachedGlyphArgb != argb || cachedGlyphKind != glyph)
                {
                    if (cachedGlyph != null) cachedGlyph.Dispose();
                    cachedGlyph = AppIcons.RenderGlyph(glyph, iconSz, accentCol);
                    cachedGlyphSize = iconSz;
                    cachedGlyphArgb = argb;
                    cachedGlyphKind = glyph;
                }

                int padL = Theme.Scale(this, 10);
                int ix = padL;
                int iy = (h - iconSz) / 2;
                g.DrawImage(cachedGlyph, ix, iy, iconSz, iconSz);

                int gap = Theme.Scale(this, 6);
                int tx = ix + iconSz + gap;
                int tw = Math.Max(12, w - tx - Theme.Scale(this, 8));
                Color txtCol = isActiveAccent ? p.Accent : (hovered ? (dangerHover ? p.Danger : p.Accent) : p.TextPrimary);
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

        void RefreshCustomThemePresetColorsOnly(ThemePalette p)
        {
            if (customThemePresetsFlow == null || customThemePresetsFlow.IsDisposed) return;
            customThemePresetsFlow.BackColor = p.BgCard;
            foreach (Control c in customThemePresetsFlow.Controls)
            {
                if (c == null || c.IsDisposed) continue;
                if (c is DualColorPreviewButton chip) chip.Invalidate();
                else if (c is Button btn) Theme.StyleButton(btn, p);
            }
        }

        void RefreshQuickThemeButtons()
        {
            ThemePalette p = Theme.Current;
            if (quickThemesFlow != null && !quickThemesFlow.IsDisposed) { quickThemesFlow.BackColor = p.BgCard; quickThemesFlow.Invalidate(true); }
            if (customThemePresetsFlow != null && !customThemePresetsFlow.IsDisposed) { customThemePresetsFlow.BackColor = p.BgCard; customThemePresetsFlow.Invalidate(true); }
            if (swatchRowFlow != null && !swatchRowFlow.IsDisposed) { swatchRowFlow.BackColor = p.BgCard; swatchRowFlow.Invalidate(true); }
            foreach (Control ctrl in quickThemeButtons)
            {
                if (ctrl == null || ctrl.IsDisposed) continue;
                if (ctrl is Button tb)
                {
                    bool active = string.Equals(tb.AccessibleName, p.Mode.ToString(), StringComparison.Ordinal);
                    tb.Tag = active ? "primary" : "secondary";
                    Theme.StyleButton(tb, p);
                }
            }
            if (pageSettings != null && !pageSettings.IsDisposed)
                RefreshDualThemeChipsRecursive(pageSettings, p);

            foreach (Control sw in quickAccentSwatches)
            {
                if (sw != null && !sw.IsDisposed) sw.Invalidate();
            }
            foreach (Control bsw in quickBgSwatches)
            {
                if (bsw != null && !bsw.IsDisposed) bsw.Invalidate();
            }
            RefreshCustomThemePresetColorsOnly(p);
        }

        static void RefreshDualThemeChipsRecursive(Control parent, ThemePalette p)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is DualColorPreviewButton chip && chip.Tag is string modeStr)
                {
                    chip.IsActive = string.Equals(modeStr, p.Mode.ToString(), StringComparison.Ordinal);
                    chip.Invalidate();
                }
                else if (c.HasChildren)
                {
                    RefreshDualThemeChipsRecursive(c, p);
                }
            }
        }

        Panel BuildLogPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel barTop = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 0, 0, 6), BackColor = Color.Transparent };
            FlowLayoutPanel actionFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                Width = 680,
                WrapContents = false,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            btnLogCopy = new TerminalIconButton(GlyphKind.Copy, "Копировать") { Size = new Size(116, 30), Margin = new Padding(0, 0, 6, 0) };
            btnLogCopy.Click += delegate
            {
                string txt = logCanvas != null ? logCanvas.GetSelectedOrAllText() : "";
                if (string.IsNullOrEmpty(txt)) { Notify("Журнал пуст — нечего копировать.", ToastKind.Info); return; }
                CopyTextToClipboard(txt);
            };

            btnLogSave = new TerminalIconButton(GlyphKind.Save, "Сохранить") { Size = new Size(108, 30), Margin = new Padding(0, 0, 6, 0) };
            btnLogSave.Click += delegate { SaveLog(); };

            btnLogExportIssue = new TerminalIconButton(GlyphKind.Upload, "Экспортировать проблему") { Size = new Size(192, 30), Margin = new Padding(0, 0, 6, 0) };
            if (sidebarTip != null) sidebarTip.SetToolTip(btnLogExportIssue, "Поставить терминал на паузу, выделить нужные строки и экспортировать отчёт (.zip / .txt / .json)");
            btnLogExportIssue.Click += delegate { SetLogPauseMode(!logPaused); };

            btnLogClear = new TerminalIconButton(GlyphKind.Trash, "Очистить", dangerHover: true) { Size = new Size(102, 30), Margin = new Padding(0, 0, 6, 0) };
            btnLogClear.Click += delegate
            {
                lock (logRecords) logRecords.Clear();
                if (logCanvas != null) logCanvas.ClearLines();
                logPausedPendingCount = 0;
                RefreshLogFilterButtons();
                UpdateLogSelectBanner();
            };

            btnLogOpenDir = new TerminalIconButton(GlyphKind.Folder, "Папка логов") { Size = new Size(120, 30), Margin = new Padding(0) };
            btnLogOpenDir.Click += delegate { Directory.CreateDirectory(Zapret.LogsDir); OpenDir(Zapret.LogsDir); };

            actionFlow.Controls.Add(btnLogCopy);
            actionFlow.Controls.Add(btnLogSave);
            actionFlow.Controls.Add(btnLogExportIssue);
            actionFlow.Controls.Add(btnLogClear);
            actionFlow.Controls.Add(btnLogOpenDir);

            bool advInit = Zapret.TerminalAdvancedMode;
            btnLogModeToggle = new TerminalIconButton(
                advInit ? GlyphKind.Wrench : GlyphKind.User,
                advInit ? "Расширенный" : "Простой")
            {
                Size = new Size(134, 30),
                IsActiveAccent = advInit
            };
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnLogModeToggle, advInit
                    ? "Расширенный режим (включает поток подключений winws --debug)"
                    : "Простой режим (только понятные события Zapret Manager)");
            btnLogModeToggle.Click += delegate { ToggleTerminalMode(); };

            barTop.Controls.Add(actionFlow);
            barTop.Controls.Add(btnLogModeToggle);
            barTop.Resize += delegate
            {
                btnLogModeToggle.Location = new Point(
                    Math.Max(S(200), barTop.ClientSize.Width - btnLogModeToggle.Width),
                    0);
                actionFlow.Width = Math.Max(S(200), btnLogModeToggle.Left - S(8));
            };

            pnlLogRestartDebugBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(10, 4, 10, 4),
                Visible = false
            };
            pnlLogRestartDebugBanner.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                e.Graphics.Clear(UiAnim.LerpColor(p.BgCard, p.Warning, p.IsDark ? 0.14f : 0.10f));
                using (Pen pen = new Pen(UiAnim.LerpColor(p.Border, p.Warning, 0.55f), 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, pnlLogRestartDebugBanner.Width - 1, pnlLogRestartDebugBanner.Height - 1);
            };
            Label lblDbgHint = RegisterPrimary(new Label
            {
                Text = "Чтобы видеть подключения winws в реальном времени, нужен перезапуск обхода с отладкой (--debug).",
                Font = new Font("Segoe UI", 8.6f),
                Location = new Point(10, 8),
                Size = new Size(560, 20),
                BackColor = Color.Transparent,
                AutoEllipsis = true
            });
            Button btnDbgRestart = RegisterButton(Theme.CreateButton("Перезапустить", primary: true));
            btnDbgRestart.Size = new Size(140, 26);
            if (btnDbgRestart is ModernButton mbDbgRst) mbDbgRst.LeadingGlyph = GlyphKind.Refresh;
            btnDbgRestart.Click += delegate { RunTask(Zapret.Restart, "Перезапуск обхода с отладкой"); };
            pnlLogRestartDebugBanner.Controls.Add(lblDbgHint);
            pnlLogRestartDebugBanner.Controls.Add(btnDbgRestart);
            pnlLogRestartDebugBanner.Resize += delegate
            {
                btnDbgRestart.Location = new Point(Math.Max(S(240), pnlLogRestartDebugBanner.ClientSize.Width - btnDbgRestart.Width - S(8)), S(5));
                lblDbgHint.Width = Math.Max(S(140), btnDbgRestart.Left - S(18));
            };

            pnlLogSelectBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                Visible = false
            };
            pnlLogSelectBar.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                e.Graphics.Clear(UiAnim.LerpColor(p.BgCard, p.Accent, p.IsDark ? 0.16f : 0.10f));
                using (Pen pen = new Pen(UiAnim.LerpColor(p.Border, p.Accent, 0.65f), 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, pnlLogSelectBar.Width - 1, pnlLogSelectBar.Height - 1);
            };
            lblLogSelectInfo = RegisterPrimary(new Label
            {
                Text = "Пауза — зажмите ЛКМ по левой полосе и выделите строки (выбрано: 0)",
                Font = new Font("Segoe UI Semibold", 8.6f),
                Location = new Point(10, 9),
                Size = new Size(460, 20),
                BackColor = Color.Transparent,
                AutoEllipsis = true
            });
            btnLogExportConfirm = RegisterButton(Theme.CreateButton("Экспортировать (0)", primary: true));
            btnLogExportConfirm.Size = new Size(166, 26);
            btnLogExportConfirm.Enabled = false;
            if (btnLogExportConfirm is ModernButton mbExpOk) mbExpOk.LeadingGlyph = GlyphKind.Upload;
            btnLogExportConfirm.Click += delegate
            {
                if (logCanvas != null) ExportProblemRecords(logCanvas.GetSelectedRecords());
            };
            Button btnLogSelAll = RegisterButton(Theme.CreateButton("Все"));
            btnLogSelAll.Size = new Size(68, 26);
            btnLogSelAll.Click += delegate { if (logCanvas != null) logCanvas.SelectAllVisible(); };
            Button btnLogSelCancel = RegisterButton(Theme.CreateButton("Отмена"));
            btnLogSelCancel.Size = new Size(88, 26);
            btnLogSelCancel.Click += delegate { SetLogPauseMode(false); };
            pnlLogSelectBar.Controls.Add(lblLogSelectInfo);
            pnlLogSelectBar.Controls.Add(btnLogExportConfirm);
            pnlLogSelectBar.Controls.Add(btnLogSelAll);
            pnlLogSelectBar.Controls.Add(btnLogSelCancel);
            pnlLogSelectBar.Resize += delegate
            {
                int rw = pnlLogSelectBar.ClientSize.Width;
                btnLogSelCancel.Location = new Point(Math.Max(S(240), rw - btnLogSelCancel.Width - S(8)), S(6));
                btnLogSelAll.Location = new Point(btnLogSelCancel.Left - btnLogSelAll.Width - S(6), S(6));
                btnLogExportConfirm.Location = new Point(btnLogSelAll.Left - btnLogExportConfirm.Width - S(6), S(6));
                lblLogSelectInfo.Width = Math.Max(S(120), btnLogExportConfirm.Left - S(16));
            };

            Panel barFilter = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 0, 0, 6), BackColor = Color.Transparent };
            btnLogFilterAll = RegisterButton(Theme.CreateButton("Все (0)", primary: true));
            btnLogFilterAll.Size = new Size(88, 28);
            btnLogFilterAll.Font = new Font("Segoe UI Semibold", 8.2f);
            btnLogFilterAll.Click += delegate { logFilterKind = null; RefreshLogFilterButtons(); RebuildLogDisplay(); };

            btnLogFilterErr = RegisterButton(Theme.CreateButton("Ошибки (0)"));
            btnLogFilterErr.Size = new Size(110, 28);
            btnLogFilterErr.Font = new Font("Segoe UI Semibold", 8.2f);
            btnLogFilterErr.Click += delegate { logFilterKind = LogKind.Err; RefreshLogFilterButtons(); RebuildLogDisplay(); };

            btnLogFilterWarn = RegisterButton(Theme.CreateButton("WARN (0)"));
            btnLogFilterWarn.Size = new Size(98, 28);
            btnLogFilterWarn.Font = new Font("Segoe UI Semibold", 8.2f);
            btnLogFilterWarn.Click += delegate { logFilterKind = LogKind.Warn; RefreshLogFilterButtons(); RebuildLogDisplay(); };

            btnLogFilterOk = RegisterButton(Theme.CreateButton("OK (0)"));
            btnLogFilterOk.Size = new Size(78, 28);
            btnLogFilterOk.Font = new Font("Segoe UI Semibold", 8.2f);
            btnLogFilterOk.Click += delegate { logFilterKind = LogKind.Ok; RefreshLogFilterButtons(); RebuildLogDisplay(); };

            txtLogSearch = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 8.8f),
                AutoSize = false
            };
            Theme.SetCueBanner(txtLogSearch, "Поиск в журнале…");
            txtLogSearch.TextChanged += delegate { RebuildLogDisplay(); };
            inputControls.Add(txtLogSearch);

            barFilter.Controls.Add(btnLogFilterAll);
            barFilter.Controls.Add(btnLogFilterErr);
            barFilter.Controls.Add(btnLogFilterWarn);
            barFilter.Controls.Add(btnLogFilterOk);
            barFilter.Controls.Add(txtLogSearch);

            Rectangle logSearchFrame = new Rectangle(400, 0, 240, 28);
            barFilter.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Theme.ResolveParentBg(barFilter, p.BgMain));
                if (logSearchFrame.Width <= 10) return;
                SmoothingMode prevS = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rf = new RectangleF(logSearchFrame.X + 0.5f, logSearchFrame.Y + 0.5f, logSearchFrame.Width - 1f, logSearchFrame.Height - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(S(6), rf.Height / 2f)))
                {
                    using (SolidBrush br = new SolidBrush(p.BgInput)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(p.Border, 1f)) g.DrawPath(pen, gp);
                }
                g.SmoothingMode = prevS;
            };
            barFilter.Resize += delegate
            {
                int bh = S(28);
                int x = 0;
                int gap = S(6);
                foreach (Button fb in new[] { btnLogFilterAll, btnLogFilterErr, btnLogFilterWarn, btnLogFilterOk })
                {
                    int bw = Math.Max(S(74), TextRenderer.MeasureText(fb.Text, fb.Font).Width + S(20));
                    fb.Bounds = new Rectangle(x, 0, bw, bh);
                    x += bw + gap;
                }
                int sx = x + S(6);
                int sw = Math.Max(S(120), barFilter.ClientSize.Width - sx);
                logSearchFrame = new Rectangle(sx, 0, sw, bh);
                int tbH = Math.Min(bh - S(6), Math.Max(S(15), txtLogSearch.PreferredHeight));
                txtLogSearch.Bounds = new Rectangle(sx + S(10), (bh - tbH) / 2, Math.Max(S(60), sw - S(20)), tbH);
                barFilter.Invalidate();
            };

            logCanvas = new TerminalLineCanvas
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Current.LogBg
            };
            logCanvas.SelectionChanged += UpdateLogSelectBanner;

            winwsLogTailer = new WinwsLogTailer(Zapret.WinwsLiveLogPath);
            winwsLogTailTimer = new System.Windows.Forms.Timer { Interval = 250 };
            winwsLogTailTimer.Tick += delegate { PollWinwsLiveLog(); };
            winwsLogTailTimer.Start();

            page.Controls.Add(logCanvas);
            page.Controls.Add(pnlLogSelectBar);
            page.Controls.Add(pnlLogRestartDebugBanner);
            page.Controls.Add(barFilter);
            page.Controls.Add(barTop);

            RefreshLogFilterButtons();
            UpdateWinwsDebugBanner();
            RebuildLogDisplay();
            return page;
        }

        void ToggleTerminalMode()
        {
            bool next = !Zapret.TerminalAdvancedMode;
            Zapret.TerminalAdvancedMode = next;
            if (btnLogModeToggle != null)
            {
                btnLogModeToggle.UpdateContent(next ? GlyphKind.Wrench : GlyphKind.User, next ? "Расширенный" : "Простой");
                btnLogModeToggle.IsActiveAccent = next;
            }
            if (sidebarTip != null && btnLogModeToggle != null)
            {
                sidebarTip.SetToolTip(btnLogModeToggle, next
                    ? "Расширенный режим (включает поток подключений winws --debug)"
                    : "Простой режим (только понятные события Zapret Manager)");
            }
            if (next && winwsLogTailer != null) winwsLogTailer.Reset();
            UpdateWinwsDebugBanner();
            RefreshLogFilterButtons();
            RebuildLogDisplay();
        }

        void UpdateWinwsDebugBanner()
        {
            if (pnlLogRestartDebugBanner == null || pnlLogRestartDebugBanner.IsDisposed) return;
            bool needBanner = Zapret.TerminalAdvancedMode && cachedWinwsRunningForBanner && !Zapret.LastLaunchHadDebugLog;
            pnlLogRestartDebugBanner.Visible = needBanner;
        }

        void PollWinwsLiveLog()
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return;
            if (!Zapret.TerminalAdvancedMode || winwsLogTailer == null) return;
            if (pageLog == null || !pageLog.Visible) return;
            if (System.Threading.Interlocked.CompareExchange(ref winwsPollInFlight, 1, 0) != 0) return;

            WinwsLogTailer tailer = winwsLogTailer;
            long nowTick = Environment.TickCount64;
            bool checkRunning = (nowTick - lastWinwsRunningCheckTick) >= 1500L;
            if (checkRunning) lastWinwsRunningCheckTick = nowTick;

            Task.Run(delegate
            {
                bool running = cachedWinwsRunningForBanner;
                List<WinwsLogEntry> entries = null;
                try
                {
                    if (checkRunning) running = Zapret.IsWinwsRunning();
                    entries = tailer.ReadNewEnrichedLines(24);
                }
                catch { }
                finally
                {
                    System.Threading.Interlocked.Exchange(ref winwsPollInFlight, 0);
                }

                if (IsDisposed) return;
                BeginUi(delegate
                {
                    if (checkRunning)
                    {
                        cachedWinwsRunningForBanner = running;
                        UpdateWinwsDebugBanner();
                    }
                    if (entries == null || entries.Count == 0) return;
                    for (int i = 0; i < entries.Count; i++)
                        AppendLog(entries[i].Text, entries[i].Kind, isAdvanced: true);
                });
            });
        }

        void SetLogPauseMode(bool paused)
        {
            logPaused = paused;
            if (btnLogExportIssue != null)
                btnLogExportIssue.IsActiveAccent = paused;
            if (pnlLogSelectBar != null)
                pnlLogSelectBar.Visible = paused;
            if (logCanvas != null)
            {
                logCanvas.SelectMode = paused;
                if (!paused) logCanvas.ClearSelection();
            }
            if (!paused)
            {
                logPausedPendingCount = 0;
                RebuildLogDisplay();
            }
            UpdateLogSelectBanner();
        }

        void UpdateLogSelectBanner()
        {
            if (lblLogSelectInfo == null || btnLogExportConfirm == null) return;
            int sel = logCanvas != null ? logCanvas.SelectionCount : 0;
            string pending = logPausedPendingCount > 0 ? (", новых в буфере: " + logPausedPendingCount) : "";
            lblLogSelectInfo.Text = "Пауза — зажмите ЛКМ по левой полосе и выделите строки (выбрано: " + sel + pending + ")";
            btnLogExportConfirm.Text = "Экспортировать (" + sel + ")";
            btnLogExportConfirm.Enabled = sel > 0;
        }

        void RefreshLogFilterButtons()
        {
            if (btnLogFilterAll == null) return;
            ThemePalette p = Theme.Current;
            bool adv = Zapret.TerminalAdvancedMode;
            int total = 0, err = 0, warn = 0, ok = 0;
            lock (logRecords)
            {
                for (int i = 0; i < logRecords.Count; i++)
                {
                    LogRecord rec = logRecords[i];
                    if (rec.IsAdvanced && !adv) continue;
                    total++;
                    if (rec.Kind == LogKind.Err) err++;
                    else if (rec.Kind == LogKind.Warn) warn++;
                    else if (rec.Kind == LogKind.Ok) ok++;
                }
            }

            btnLogFilterAll.Text = "Все (" + total + ")";
            btnLogFilterErr.Text = "Ошибки (" + err + ")";
            btnLogFilterWarn.Text = "WARN (" + warn + ")";
            btnLogFilterOk.Text = "OK (" + ok + ")";

            StyleSemanticFilterPill(btnLogFilterAll, !logFilterKind.HasValue, p.Accent, p);
            StyleSemanticFilterPill(btnLogFilterErr, logFilterKind == LogKind.Err, p.Danger, p);
            StyleSemanticFilterPill(btnLogFilterWarn, logFilterKind == LogKind.Warn, p.Warning, p);
            StyleSemanticFilterPill(btnLogFilterOk, logFilterKind == LogKind.Ok, p.Success, p);
        }

        static void StyleSemanticFilterPill(Button btn, bool active, Color semCol, ThemePalette p)
        {
            if (btn == null || btn.IsDisposed) return;
            if (active)
            {
                btn.Tag = semCol;
                btn.BackColor = semCol;
                btn.ForeColor = (semCol == p.Warning && p.IsDark) ? Color.FromArgb(24, 24, 27) : Color.White;
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(semCol, 0.12f);
                btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(semCol, 0.1f);
            }
            else
            {
                btn.Tag = "secondary";
                btn.BackColor = UiAnim.LerpColor(p.BgCard, semCol, p.IsDark ? 0.12f : 0.08f);
                btn.ForeColor = semCol;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = UiAnim.LerpColor(p.Border, semCol, 0.55f);
                btn.FlatAppearance.MouseOverBackColor = UiAnim.LerpColor(p.BgHover, semCol, 0.22f);
                btn.FlatAppearance.MouseDownBackColor = p.BgSelected;
            }
            btn.Invalidate();
        }

        void AppendLog(string text, LogKind kind, bool isAdvanced = false)
        {
            LogRecord rec = new LogRecord
            {
                Stamp = DateTime.Now.ToString("HH:mm:ss"),
                Kind = kind,
                Text = text ?? "",
                IsAdvanced = isAdvanced
            };
            lock (logRecords)
            {
                logRecords.Add(rec);
                if (logRecords.Count > 3000)
                    logRecords.RemoveRange(0, logRecords.Count - 3000);
            }
            lock (logLock)
            {
                pendingLogQueue.Add(rec);
                if (pendingLogQueue.Count > 1000)
                    pendingLogQueue.RemoveRange(0, pendingLogQueue.Count - 1000);
            }
        }

        bool LogMatchesCurrentFilter(LogRecord rec, string query)
        {
            if (rec == null) return false;
            if (rec.IsAdvanced && !Zapret.TerminalAdvancedMode) return false;
            if (logFilterKind.HasValue && rec.Kind != logFilterKind.Value) return false;
            if (!string.IsNullOrEmpty(query))
            {
                string line = rec.FormatLine();
                if (line.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            }
            return true;
        }

        void RebuildLogDisplay()
        {
            if (logCanvas == null || logCanvas.IsDisposed) return;
            string query = txtLogSearch != null ? (txtLogSearch.Text ?? "").Trim() : "";
            List<LogRecord> filtered = new List<LogRecord>();
            lock (logRecords)
            {
                for (int i = 0; i < logRecords.Count; i++)
                {
                    if (LogMatchesCurrentFilter(logRecords[i], query))
                        filtered.Add(logRecords[i]);
                }
            }
            logCanvas.SetLines(filtered, scrollToBottomIfFollowing: !logPaused);
        }

        void FlushLog()
        {
            if (IsWindowDragActive) return;
            List<LogRecord> batch;
            lock (logLock)
            {
                if (pendingLogQueue.Count == 0) return;
                batch = new List<LogRecord>(pendingLogQueue);
                pendingLogQueue.Clear();
            }

            if (logCanvas == null || logCanvas.IsDisposed) return;
            RefreshLogFilterButtons();

            if (logPaused)
            {
                logPausedPendingCount += batch.Count;
                UpdateLogSelectBanner();
                return;
            }

            string query = txtLogSearch != null ? (txtLogSearch.Text ?? "").Trim() : "";
            List<LogRecord> visibleBatch = new List<LogRecord>(batch.Count);
            for (int i = 0; i < batch.Count; i++)
            {
                if (LogMatchesCurrentFilter(batch[i], query))
                    visibleBatch.Add(batch[i]);
            }
            if (visibleBatch.Count > 0)
                logCanvas.AppendLiveBatch(visibleBatch);
        }

        void SaveLog()
        {
            using (SaveFileDialog d = new SaveFileDialog { Filter = "Текст (*.txt)|*.txt", FileName = "zapret-manager-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string txt = logCanvas != null ? logCanvas.GetAllText() : "";
                    File.WriteAllText(d.FileName, txt, Encoding.UTF8);
                }
                catch (Exception ex) { Warn(ex.Message); }
            }
        }
    }
}
