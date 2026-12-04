using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ZapretManager
{
    /// <summary>
    /// Кастомный диалог подтверждения («Да / Отмена») в стиле текущей темы приложения,
    /// полностью заменяющий стандартный системный Windows MessageBox.
    /// </summary>
    public sealed class ModernConfirmDialog : Form
    {
        public ModernConfirmDialog(string message, string title = "Zapret Manager", string yesText = "Да", string noText = "Отмена")
        {
            ThemePalette p = Theme.Current;

            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.3f);
            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            int width = 440;
            Size textSize;
            using (Font f = new Font("Segoe UI", 9.3f))
            {
                textSize = TextRenderer.MeasureText(message ?? "", f, new Size(width - 88, 320),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            }
            int bodyH = Math.Max(44, Math.Min(280, textSize.Height + 10));
            ClientSize = new Size(width, bodyH + 92);

            PictureBox pbIcon = new PictureBox
            {
                Location = new Point(22, 22),
                Size = new Size(34, 34),
                SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Color.Transparent,
                Image = AppIcons.RenderGlyph(GlyphKind.Warning, 26, p.Accent)
            };

            Label lblMsg = new Label
            {
                Text = message ?? "",
                Location = new Point(66, 20),
                Size = new Size(width - 86, bodyH),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9.3f)
            };

            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = p.BgSidebar,
                Padding = new Padding(16, 11, 16, 11)
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Button btnYes = Theme.CreateButton(yesText, primary: true);
            btnYes.Size = new Size(106, 34);
            btnYes.Location = new Point(width - 232, 11);
            btnYes.Click += delegate { DialogResult = DialogResult.Yes; Close(); };

            Button btnNo = Theme.CreateButton(noText);
            btnNo.Size = new Size(106, 34);
            btnNo.Location = new Point(width - 118, 11);
            btnNo.Click += delegate { DialogResult = DialogResult.No; Close(); };

            footer.Controls.Add(btnYes);
            footer.Controls.Add(btnNo);

            Controls.Add(pbIcon);
            Controls.Add(lblMsg);
            Controls.Add(footer);

            AcceptButton = btnYes;
            CancelButton = btnNo;
            HandleCreated += delegate { Theme.ApplyTitleBar(this, p); };
        }

        public static bool Show(IWin32Window owner, string message, string title = "Zapret Manager")
        {
            using (ModernConfirmDialog dlg = new ModernConfirmDialog(message, title))
            {
                return dlg.ShowDialog(owner) == DialogResult.Yes;
            }
        }
    }

    /// <summary>
    /// Окно «Что нового» поверх главного окна при первом запуске новой версии Zapret Manager.
    /// </summary>
    public sealed class WhatsNewDialog : Form
    {
        public WhatsNewDialog()
        {
            ThemePalette p = Theme.Current;
            string ver = SelfUpdater.CurrentVersion;

            Text = "Что нового — Zapret Manager v" + ver;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            TopMost = true;
            Font = new Font("Segoe UI", 9.2f);
            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            ClientSize = new Size(540, 408);
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            // Шапка с логотипом и заголовком
            PictureBox pbLogo = new PictureBox
            {
                Location = new Point(22, 18),
                Size = new Size(42, 42),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Image = AppIcons.GetBrandBitmap(42)
            };

            Label lblTitle = new Label
            {
                Text = "Zapret Manager обновлён до v" + ver,
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Location = new Point(74, 16),
                AutoSize = true
            };

            Label lblSub = new Label
            {
                Text = "Основные нововведения и улучшения в этой версии",
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                Location = new Point(76, 42),
                AutoSize = true
            };

            // Карточка со списком изменений
            Panel card = Theme.CreateCard(14);
            card.Location = new Point(20, 74);
            card.Size = new Size(500, 260);
            card.BackColor = p.BgCard;

            (string Title, string Body)[] items = new[]
            {
                ("Полная поддержка zapret-discord-youtube 2.0.0 (zapret2)",
                 "Нативная работа с новым ядром bin\\winws2.exe, папкой lua\\, режимом Youtube WS и службой Windows с сохранением совместимости с версиями 1.x."),
                ("Изолированный автоподбор стратегий под 2.0.0",
                 "Тестирование всех стратегий на выделенных локальных портах без разрыва текущих соединений и звонков в Discord."),
                ("Автообновление и детектор конфликтов",
                 "Автоматическое обновление с GitHub при запуске, проверка сторонних VPN/прокси, выгрузка в 1 клик и кнопка «Игнорировать»."),
                ("Плавные уведомления и вкладка «О программе»",
                 "Всплывающие 120 FPS уведомления с чётким ClearType-шрифтом, умная блокировка кнопок службы и контакты обратной связи.")
            };

            int y = 14;
            foreach (var it in items)
            {
                Panel dot = new Panel
                {
                    Location = new Point(14, y + 6),
                    Size = new Size(7, 7),
                    BackColor = p.Accent
                };
                dot.Paint += delegate(object s, PaintEventArgs e)
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.Clear(p.BgCard);
                    using (SolidBrush b = new SolidBrush(p.Accent))
                        e.Graphics.FillEllipse(b, 0, 0, 6, 6);
                };

                Label lHead = new Label
                {
                    Text = it.Title,
                    Font = new Font("Segoe UI Semibold", 9.3f),
                    ForeColor = p.TextPrimary,
                    BackColor = Color.Transparent,
                    Location = new Point(28, y),
                    Size = new Size(456, 18)
                };

                Label lBody = new Label
                {
                    Text = it.Body,
                    Font = new Font("Segoe UI", 8.6f),
                    ForeColor = p.TextSecondary,
                    BackColor = Color.Transparent,
                    Location = new Point(28, y + 19),
                    Size = new Size(456, 36)
                };

                card.Controls.Add(dot);
                card.Controls.Add(lHead);
                card.Controls.Add(lBody);
                y += 60;
            }

            // Нижняя панель с кнопкой закрытия
            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = p.BgSidebar,
                Padding = new Padding(16, 11, 16, 11)
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Button btnOk = Theme.CreateButton("Отлично", primary: true);
            btnOk.Size = new Size(124, 34);
            btnOk.Location = new Point(540 - 144, 11);
            btnOk.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            footer.Controls.Add(btnOk);

            Controls.Add(pbLogo);
            Controls.Add(lblTitle);
            Controls.Add(lblSub);
            Controls.Add(card);
            Controls.Add(footer);

            AcceptButton = btnOk;
            CancelButton = btnOk;
            HandleCreated += delegate { Theme.ApplyTitleBar(this, p); };
        }

        public static void ShowIfNeeded(Form owner)
        {
            string curVer = SelfUpdater.CurrentVersion;
            string seenVer = Settings.Get("LastSeenWhatsNewVersion", "");
            if (string.Equals(seenVer, curVer, StringComparison.OrdinalIgnoreCase))
                return;

            Settings.Set("LastSeenWhatsNewVersion", curVer);
            using (WhatsNewDialog dlg = new WhatsNewDialog())
            {
                dlg.ShowDialog(owner);
            }
        }
    }

    /// <summary>
    /// Всплывающее окно с подробным пояснением функции при наведении на значок «?».
    /// Показывается через WinAPI SW_SHOWNOACTIVATE, чтобы главное окно не теряло фокус и не меняло цвет заголовка.
    /// </summary>
    public sealed class HelpTooltipPopup : Form
    {
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x80;
        const int WM_MOUSEACTIVATE = 0x0021;
        const int MA_NOACTIVATE = 3;
        const int SW_SHOWNOACTIVATE = 4;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_SHOWWINDOW = 0x0040;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        readonly string titleText;
        readonly string bodyText;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        public HelpTooltipPopup(string title, string body)
        {
            titleText = title ?? "";
            bodyText = body ?? "";

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Theme.Current.BgCard;

            int bodyH;
            using (Font bf = new Font("Segoe UI", 8.7f))
            {
                Size sz = TextRenderer.MeasureText(bodyText, bf, new Size(308, 400),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                bodyH = sz.Height;
            }
            Size = new Size(340, bodyH + 48);
        }

        public void ShowNoActivateAt(Point screenLocation)
        {
            Location = screenLocation;
            if (!IsHandleCreated) CreateHandle();
            SetWindowPos(Handle, HWND_TOPMOST, screenLocation.X, screenLocation.Y, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush bg = new SolidBrush(p.BgCard))
                g.FillRectangle(bg, ClientRectangle);
            using (SolidBrush bar = new SolidBrush(p.Accent))
                g.FillRectangle(bar, 0, 0, 4, Height);
            using (Pen border = new Pen(p.Accent, 1f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            using (Font tf = new Font("Segoe UI Semibold", 9.3f))
                TextRenderer.DrawText(g, titleText, tf, new Rectangle(16, 10, Width - 26, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            using (Font bf = new Font("Segoe UI", 8.7f))
                TextRenderer.DrawText(g, bodyText, bf, new Rectangle(16, 32, 308, Math.Max(16, Height - 42)), p.TextSecondary,
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>
    /// Компактный значок «?» — при наведении показывает всплывающую подсказку с пояснением.
    /// </summary>
    public sealed class HelpBadgeControl : Control
    {
        readonly string helpTitle;
        readonly string helpBody;
        bool hovered;
        HelpTooltipPopup popup;

        public HelpBadgeControl(string title, string body)
        {
            helpTitle = title ?? "";
            helpBody = body ?? "";
            Size = new Size(20, 20);
            Cursor = Cursors.Help;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
            ShowPopup();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
            ClosePopup();
        }

        void ShowPopup()
        {
            ClosePopup();
            if (IsDisposed || !IsHandleCreated) return;

            popup = new HelpTooltipPopup(helpTitle, helpBody);
            Point pt = PointToScreen(new Point(0, Height + 6));
            Rectangle wa = Screen.FromControl(this).WorkingArea;

            int x = Math.Max(wa.Left + 8, Math.Min(pt.X, wa.Right - popup.Width - 8));
            int y = pt.Y;
            if (y + popup.Height > wa.Bottom - 8)
                y = PointToScreen(Point.Empty).Y - popup.Height - 6;
            if (y < wa.Top + 8)
                y = wa.Top + 8;

            popup.ShowNoActivateAt(new Point(x, y));
        }

        void ClosePopup()
        {
            if (popup != null)
            {
                try { popup.Close(); popup.Dispose(); } catch { }
                popup = null;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = hovered ? p.Accent : p.BgInput;
            Color borderCol = hovered ? p.Accent : p.Border;
            Color textCol = hovered ? Color.White : p.TextSecondary;

            using (SolidBrush br = new SolidBrush(fill))
                g.FillEllipse(br, 1, 1, 17, 17);
            using (Pen pen = new Pen(borderCol, 1f))
                g.DrawEllipse(pen, 1, 1, 17, 17);

            using (Font f = new Font("Segoe UI Semibold", 8.5f))
                TextRenderer.DrawText(g, "?", f, new Rectangle(0, 0, Width, Height), textCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClosePopup();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Встроенное центральное окно выбора темы с плавным Fade-In и эффектом Blur 40% поверх окна программы,
    /// содержащее 4 интерактивные карточки с мини-предпросмотром каждой темы.
    /// </summary>
    public sealed class ThemePickerOverlay : Form
    {
        readonly Form ownerForm;
        readonly Action<AppThemeMode> onSelect;
        readonly Bitmap blurredBackdrop;
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch clock = new Stopwatch();
        long lastTicks;

        readonly AppThemeMode initialMode;
        AppThemeMode selectedMode;
        float animProgress; // 0..1
        bool closing;
        int hoveredIndex = -1;
        bool closeHovered;
        bool applyHovered;

        readonly Rectangle dialogRect;
        readonly Rectangle closeBtnRect;
        readonly Rectangle applyBtnRect;
        readonly Rectangle[] cardRects = new Rectangle[4];
        static readonly (AppThemeMode Mode, string Title, string Sub)[] Themes = new[]
        {
            (AppThemeMode.Dark,        "Тёмная",         "Классическая тёмная"),
            (AppThemeMode.Light,       "Светлая",        "Чистая светлая"),
            (AppThemeMode.NeuralDark,  "Сеть (Тёмная)",  "Тёмная с частицами"),
            (AppThemeMode.NeuralLight, "Сеть (Светлая)", "Светлая с частицами")
        };

        public ThemePickerOverlay(Form owner, Action<AppThemeMode> selectCallback)
        {
            ownerForm = owner;
            onSelect = selectCallback;
            initialMode = Theme.Current.Mode;
            selectedMode = initialMode;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            Owner = ownerForm;
            Opacity = 0.0;

            Point origin = ownerForm.PointToScreen(Point.Empty);
            Size clientSz = ownerForm.ClientSize;
            Bounds = new Rectangle(origin, clientSz);

            blurredBackdrop = CaptureBlurredBackdrop(origin, clientSz);

            int dw = Math.Min(548, Math.Max(380, clientSz.Width - 48));
            int dh = Math.Min(438, Math.Max(340, clientSz.Height - 40));
            dialogRect = new Rectangle((clientSz.Width - dw) / 2, (clientSz.Height - dh) / 2, dw, dh);
            closeBtnRect = new Rectangle(dialogRect.Right - 36, dialogRect.Top + 12, 24, 24);
            applyBtnRect = new Rectangle(dialogRect.Left + (dw - 156) / 2, dialogRect.Bottom - 50, 156, 34);

            int padX = 20, padTop = 58, padBottom = 64, gapX = 14, gapY = 14;
            int cw = (dw - padX * 2 - gapX) / 2;
            int ch = (dh - padTop - padBottom - gapY) / 2;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                cardRects[i] = new Rectangle(
                    dialogRect.Left + padX + col * (cw + gapX),
                    dialogRect.Top + padTop + row * (ch + gapY),
                    cw, ch);
            }

            animTimer = new System.Windows.Forms.Timer { Interval = 8 }; // ~120 FPS
            animTimer.Tick += delegate { StepAnim(); };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) BeginClose();
                else if (e.KeyCode == Keys.Enter) ApplyAndClose();
            };
            MouseMove += OnOverlayMouseMove;
            MouseClick += OnOverlayMouseClick;

            // Запускаем Fade-In строго после показа формы, чтобы всё окно и превью тем
            // появлялись синхронно единым кадром без опережения внутреннего контента.
            Shown += delegate
            {
                animProgress = 0f;
                Opacity = 0.0;
                clock.Restart();
                lastTicks = 0;
                animTimer.Start();
            };
        }

        static Bitmap CaptureBlurredBackdrop(Point screenOrigin, Size size)
        {
            if (size.Width < 10 || size.Height < 10) return null;
            try
            {
                using (Bitmap raw = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(raw))
                        g.CopyFromScreen(screenOrigin, Point.Empty, size);

                    // Деликатный Blur ~15%: лёгкое уменьшение и возврат с HighQualityBicubic
                    int smallW = Math.Max(32, (int)(size.Width / 2.3));
                    int smallH = Math.Max(32, (int)(size.Height / 2.3));
                    using (Bitmap small = new Bitmap(smallW, smallH, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g1 = Graphics.FromImage(small))
                        {
                            g1.InterpolationMode = InterpolationMode.HighQualityBilinear;
                            g1.DrawImage(raw, 0, 0, smallW, smallH);
                        }

                        Bitmap blurred = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
                        using (Graphics gb = Graphics.FromImage(blurred))
                        {
                            gb.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            gb.DrawImage(small, 0, 0, size.Width, size.Height);
                            // Лёгкое затемнение матового стекла (~15%)
                            Color dim = Theme.Current.IsDark
                                ? Color.FromArgb(62, 8, 11, 18)
                                : Color.FromArgb(48, 15, 23, 42);
                            using (SolidBrush br = new SolidBrush(dim))
                                gb.FillRectangle(br, 0, 0, size.Width, size.Height);
                        }
                        return blurred;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        void ApplyAndClose()
        {
            if (closing) return;
            if (selectedMode != initialMode && onSelect != null)
                onSelect(selectedMode);
            BeginClose();
        }

        void BeginClose()
        {
            if (closing) return;
            closing = true;
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (!animTimer.Enabled) animTimer.Start();
        }

        void StepAnim()
        {
            long now = clock.ElapsedTicks;
            double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
            lastTicks = now;
            if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 120.0;

            if (!closing)
            {
                animProgress = Math.Min(1f, animProgress + (float)(dt / 0.24)); // 240 мс плавный синхронный fade-in
                float ease = 1f - (1f - animProgress) * (1f - animProgress) * (1f - animProgress);
                Opacity = ease;
                if (animProgress >= 1f)
                {
                    Opacity = 1.0;
                    animTimer.Stop();
                    clock.Stop();
                }
            }
            else
            {
                animProgress = Math.Max(0f, animProgress - (float)(dt / 0.18)); // 180 мс плавный синхронный fade-out
                Opacity = animProgress * animProgress;
                if (animProgress <= 0.01f)
                {
                    Opacity = 0.0;
                    animTimer.Stop();
                    clock.Stop();
                    Close();
                }
            }
        }

        void OnOverlayMouseMove(object sender, MouseEventArgs e)
        {
            if (closing) return;
            int nextHover = -1;
            for (int i = 0; i < 4; i++)
            {
                if (cardRects[i].Contains(e.Location)) { nextHover = i; break; }
            }
            bool nextClose = closeBtnRect.Contains(e.Location);
            bool nextApply = selectedMode != initialMode && applyBtnRect.Contains(e.Location);
            if (nextHover != hoveredIndex || nextClose != closeHovered || nextApply != applyHovered)
            {
                hoveredIndex = nextHover;
                closeHovered = nextClose;
                applyHovered = nextApply;
                Cursor = (hoveredIndex >= 0 || closeHovered || applyHovered) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        void OnOverlayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || closing) return;
            if (closeBtnRect.Contains(e.Location) || !dialogRect.Contains(e.Location))
            {
                BeginClose();
                return;
            }
            if (applyBtnRect.Contains(e.Location))
            {
                if (selectedMode != initialMode) ApplyAndClose();
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                if (cardRects[i].Contains(e.Location))
                {
                    selectedMode = Themes[i].Mode;
                    Invalidate();
                    return;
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
                g.DrawImageUnscaled(blurredBackdrop, 0, 0);
            else
                g.Clear(Color.FromArgb(16, 20, 28));

            // Тень центральной карточки
            using (GraphicsPath shadowPath = RoundedRect(new RectangleF(dialogRect.X - 4, dialogRect.Y + 4, dialogRect.Width + 8, dialogRect.Height + 8), 14f))
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillPath(sh, shadowPath);

            // Центральная карточка
            using (GraphicsPath panelPath = RoundedRect(dialogRect, 12f))
            {
                using (SolidBrush bg = new SolidBrush(p.BgMain))
                    g.FillPath(bg, panelPath);
                using (Pen border = new Pen(p.Border, 1.2f))
                    g.DrawPath(border, panelPath);
            }

            // Заголовок
            using (Font tf = new Font("Segoe UI Semibold", 11.5f))
                TextRenderer.DrawText(g, "Выбор темы оформления", tf, new Point(dialogRect.Left + 20, dialogRect.Top + 16), p.TextPrimary);

            // Крестик закрытия
            if (closeHovered)
            {
                using (SolidBrush hb = new SolidBrush(p.BgHover))
                    g.FillEllipse(hb, closeBtnRect);
            }
            using (Pen xp = new Pen(closeHovered ? p.TextPrimary : p.TextSecondary, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                int xMid = closeBtnRect.X + closeBtnRect.Width / 2;
                int yMid = closeBtnRect.Y + closeBtnRect.Height / 2;
                g.DrawLine(xp, xMid - 4, yMid - 4, xMid + 4, yMid + 4);
                g.DrawLine(xp, xMid + 4, yMid - 4, xMid - 4, yMid + 4);
            }

            // 4 карточки с мини-предпросмотром тем (выделена выбранная, окно остаётся открытым до нажатия «Применить»)
            for (int i = 0; i < 4; i++)
                DrawThemePreviewCard(g, cardRects[i], Themes[i].Mode, Themes[i].Title, Themes[i].Sub, selectedMode == Themes[i].Mode, i == hoveredIndex);

            // Кнопка «Применить» снизу по центру
            bool canApply = selectedMode != initialMode;
            Color applyAccent = Theme.GetPalette(selectedMode).Accent;
            Color btnFill = canApply
                ? (applyHovered ? ControlPaint.Light(applyAccent, 0.12f) : applyAccent)
                : (p.IsDark ? Color.FromArgb(30, 34, 43) : Color.FromArgb(236, 239, 245));
            Color btnFore = canApply ? Color.White : p.TextMuted;
            using (GraphicsPath bp = RoundedRect(applyBtnRect, 7f))
            {
                using (SolidBrush bb = new SolidBrush(btnFill))
                    g.FillPath(bb, bp);
                if (!canApply)
                {
                    using (Pen bpen = new Pen(p.Border, 1f))
                        g.DrawPath(bpen, bp);
                }
            }
            using (Font bf = new Font("Segoe UI Semibold", 9.3f))
                TextRenderer.DrawText(g, "Применить", bf, applyBtnRect, btnFore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        static void DrawThemePreviewCard(Graphics g, Rectangle rect, AppThemeMode mode, string title, string sub, bool selected, bool hovered)
        {
            ThemePalette cur = Theme.Current;
            ThemePalette tp = Theme.GetPalette(mode);

            using (GraphicsPath cp = RoundedRect(rect, 9f))
            {
                using (SolidBrush bg = new SolidBrush(cur.BgCard))
                    g.FillPath(bg, cp);

                // Область мини-предпросмотра интерфейса (верхняя часть карточки)
                Rectangle prev = new Rectangle(rect.X + 8, rect.Y + 8, rect.Width - 16, rect.Height - 52);
                using (GraphicsPath pp = RoundedRect(prev, 6f))
                {
                    Region oldClip = g.Clip;
                    g.SetClip(pp, CombineMode.Intersect);

                    // Фон окна превью
                    using (SolidBrush mbg = new SolidBrush(tp.BgMain))
                        g.FillRectangle(mbg, prev);

                    // Мини-сайдбар слева
                    int sbW = Math.Max(42, prev.Width / 4);
                    using (SolidBrush sbg = new SolidBrush(tp.BgSidebar))
                        g.FillRectangle(sbg, prev.X, prev.Y, sbW, prev.Height);

                    // Активная вкладка в мини-сайдбаре
                    using (SolidBrush selBg = new SolidBrush(tp.BgSelected))
                        g.FillRectangle(selBg, prev.X + 4, prev.Y + 18, sbW - 8, 12);
                    using (SolidBrush acc = new SolidBrush(tp.Accent))
                        g.FillRectangle(acc, prev.X + 2, prev.Y + 20, 2, 8);
                    using (SolidBrush line = new SolidBrush(tp.TextMuted))
                    {
                        g.FillRectangle(line, prev.X + 8, prev.Y + 36, sbW - 18, 4);
                        g.FillRectangle(line, prev.X + 8, prev.Y + 46, sbW - 22, 4);
                        g.FillRectangle(line, prev.X + 8, prev.Y + 56, sbW - 16, 4);
                    }

                    // Мини-шапка и пилл-индикаторы справа
                    int rx = prev.X + sbW + 8;
                    int rw = prev.Right - rx - 8;
                    using (SolidBrush okBr = new SolidBrush(Color.FromArgb(65, tp.Success)))
                        g.FillRectangle(okBr, prev.Right - 46, prev.Y + 6, 38, 9);
                    using (SolidBrush cardBr = new SolidBrush(tp.BgCard))
                    using (Pen cardPen = new Pen(tp.Border, 1f))
                    {
                        Rectangle c1 = new Rectangle(rx, prev.Y + 20, rw, 24);
                        g.FillRectangle(cardBr, c1);
                        g.DrawRectangle(cardPen, c1);
                        using (SolidBrush accBtn = new SolidBrush(tp.Accent))
                            g.FillRectangle(accBtn, c1.Right - 36, c1.Y + 6, 30, 11);

                        Rectangle c2 = new Rectangle(rx, prev.Y + 50, rw, Math.Max(18, prev.Bottom - prev.Y - 56));
                        g.FillRectangle(cardBr, c2);
                        g.DrawRectangle(cardPen, c2);
                    }

                    // Если тема с частицами («Сеть») — рисуем мини-точки и связи
                    if (tp.HasParticles)
                    {
                        Color ptCol = tp.IsDark ? Color.FromArgb(195, 255, 255, 255) : Color.FromArgb(165, 15, 23, 42);
                        Color lnCol = tp.IsDark ? Color.FromArgb(75, 203, 213, 225) : Color.FromArgb(65, 51, 65, 85);
                        PointF[] dots =
                        {
                            new PointF(prev.X + prev.Width * 0.22f, prev.Y + prev.Height * 0.25f),
                            new PointF(prev.X + prev.Width * 0.48f, prev.Y + prev.Height * 0.18f),
                            new PointF(prev.X + prev.Width * 0.72f, prev.Y + prev.Height * 0.36f),
                            new PointF(prev.X + prev.Width * 0.36f, prev.Y + prev.Height * 0.68f),
                            new PointF(prev.X + prev.Width * 0.64f, prev.Y + prev.Height * 0.76f),
                            new PointF(prev.X + prev.Width * 0.86f, prev.Y + prev.Height * 0.62f)
                        };
                        using (Pen lp = new Pen(lnCol, 0.9f))
                        {
                            g.DrawLine(lp, dots[0], dots[1]);
                            g.DrawLine(lp, dots[1], dots[2]);
                            g.DrawLine(lp, dots[0], dots[3]);
                            g.DrawLine(lp, dots[3], dots[4]);
                            g.DrawLine(lp, dots[2], dots[4]);
                            g.DrawLine(lp, dots[2], dots[5]);
                            g.DrawLine(lp, dots[4], dots[5]);
                        }
                        using (SolidBrush pb = new SolidBrush(ptCol))
                        {
                            foreach (PointF d in dots)
                                g.FillEllipse(pb, d.X - 2f, d.Y - 2f, 4f, 4f);
                        }
                    }

                    g.Clip = oldClip;
                    using (Pen pBorder = new Pen(tp.Border, 1f))
                        g.DrawPath(pBorder, pp);
                }

                // Название и подпись темы внизу карточки
                using (Font fTitle = new Font("Segoe UI Semibold", 9.3f))
                using (Font fSub = new Font("Segoe UI", 8f))
                {
                    TextRenderer.DrawText(g, title, fTitle, new Point(rect.X + 10, rect.Bottom - 39), selected ? cur.Accent : cur.TextPrimary);
                    TextRenderer.DrawText(g, sub, fSub, new Point(rect.X + 10, rect.Bottom - 20), cur.TextSecondary);
                }

                // Галочка у активной темы
                if (selected)
                {
                    Rectangle chk = new Rectangle(rect.Right - 26, rect.Bottom - 34, 18, 18);
                    using (SolidBrush cb = new SolidBrush(cur.Accent))
                        g.FillEllipse(cb, chk);
                    using (Pen wp = new Pen(Color.White, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        g.DrawLines(wp, new[]
                        {
                            new PointF(chk.X + 4.5f, chk.Y + 9.2f),
                            new PointF(chk.X + 7.8f, chk.Y + 12.5f),
                            new PointF(chk.X + 13.5f, chk.Y + 6.0f)
                        });
                    }
                }

                // Рамка карточки
                Color bCol = selected ? cur.Accent : (hovered ? Color.FromArgb(180, cur.Accent) : cur.Border);
                using (Pen bp = new Pen(bCol, selected ? 2f : 1.1f))
                    g.DrawPath(bp, cp);
            }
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
                clock.Stop();
                if (blurredBackdrop != null) blurredBackdrop.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
