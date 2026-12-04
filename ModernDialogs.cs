using System;
using System.Drawing;
using System.Drawing.Drawing2D;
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
    /// </summary>
    public sealed class HelpTooltipPopup : Form
    {
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x80;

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

        public HelpTooltipPopup(string title, string body)
        {
            titleText = title ?? "";
            bodyText = body ?? "";

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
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

            popup.Location = new Point(x, y);
            popup.Show();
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
}
