using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    /// <summary>
    /// Мастер первого запуска: выбор одной из 4 тем (Тёмная, Светлая, Нейросеть Тёмная,
    /// Нейросеть Светлая) с живым превью и кнопкой-стрелочкой «→».
    /// </summary>
    public sealed class FirstRunWizard : Form
    {
        public AppThemeMode SelectedTheme { get; private set; } = AppThemeMode.Dark;
        public bool RunSmartAutoSelect { get; private set; }

        readonly List<Panel> themeCards = new List<Panel>();
        readonly Label lblTitle;
        readonly Label lblSubtitle;
        readonly CheckBox chkAutoSelect;
        readonly ModernButton btnNext;
        readonly ParticleField previewParticles;

        public FirstRunWizard(bool hasZapretVersion)
        {
            Text = "Zapret Manager";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(560, 486);
            Font = new Font("Segoe UI", 9.2f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            previewParticles = new ParticleField { MaxParticles = 26, MaxParticleDistance = 100f, MaxCursorDistance = 140f };
            previewParticles.FrameReady += delegate
            {
                if (!IsDisposed && Visible)
                {
                    Point local = PointToClient(Control.MousePosition);
                    previewParticles.SetCursor(local, ClientRectangle.Contains(local));
                    Invalidate();
                }
            };

            PictureBox logo = new PictureBox
            {
                Size = new Size(42, 42),
                Location = new Point(24, 20),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Image = AppIcons.GetBrandBitmap(42)
            };

            lblTitle = new Label
            {
                Text = "Добро пожаловать в Zapret Manager",
                Font = new Font("Segoe UI Semibold", 13.5f),
                Location = new Point(76, 18),
                Size = new Size(460, 28),
                BackColor = Color.Transparent
            };

            lblSubtitle = new Label
            {
                Text = "Выберите тему оформления (можно изменить позже в «Настройках»)",
                Font = new Font("Segoe UI", 9f),
                Location = new Point(77, 46),
                Size = new Size(460, 22),
                BackColor = Color.Transparent
            };

            // Сетка 2×2 из 4 тем
            themeCards.Add(BuildThemeCard("Тёмная", "Спокойный графит", AppThemeMode.Dark, new Point(24, 84)));
            themeCards.Add(BuildThemeCard("Светлая", "Чистая дневная палитра", AppThemeMode.Light, new Point(292, 84)));
            themeCards.Add(BuildThemeCard("Нейросеть (Тёмная)", "Тёмный фон + белые точки", AppThemeMode.NeuralDark, new Point(24, 240)));
            themeCards.Add(BuildThemeCard("Нейросеть (Светлая)", "Светлый фон + чёрные точки", AppThemeMode.NeuralLight, new Point(292, 240)));

            chkAutoSelect = new CheckBox
            {
                Text = hasZapretVersion
                    ? "Сразу подобрать лучшую стратегию при старте"
                    : "Версия Zapret не найдена — откроется вкладка «Версии Zapret»",
                Checked = false,
                Enabled = hasZapretVersion,
                Location = new Point(24, 412),
                Size = new Size(440, 26),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9.2f)
            };

            // Только круглая кнопка-стрелочка без текста «Начать работу»
            btnNext = new ModernButton
            {
                Text = "",
                Tag = "primary",
                Size = new Size(46, 46),
                Location = new Point(490, 414),
                CornerRadius = 23,
                Cursor = Cursors.Hand,
                Image = AppIcons.RenderGlyph(GlyphKind.ArrowRight, 20, Color.White)
            };
            btnNext.Click += delegate
            {
                RunSmartAutoSelect = chkAutoSelect.Enabled && chkAutoSelect.Checked;
                Theme.SetMode(SelectedTheme);
                Theme.MarkFirstRunCompleted();
                DialogResult = DialogResult.OK;
                Close();
            };

            Controls.Add(logo);
            Controls.Add(lblTitle);
            Controls.Add(lblSubtitle);
            foreach (Panel c in themeCards) Controls.Add(c);
            Controls.Add(chkAutoSelect);
            Controls.Add(btnNext);

            HandleCreated += delegate
            {
                previewParticles.Resize(ClientSize.Width, ClientSize.Height);
                ApplyPreviewTheme();
            };
            FormClosed += delegate { previewParticles.Dispose(); };
            ApplyPreviewTheme();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (previewParticles != null && previewParticles.Enabled)
                previewParticles.Draw(e.Graphics);
        }

        Panel BuildThemeCard(string title, string desc, AppThemeMode mode, Point loc)
        {
            ThemePalette pal = Theme.GetPalette(mode);
            Panel card = new Panel
            {
                Location = loc,
                Size = new Size(244, 144),
                Cursor = Cursors.Hand,
                BackColor = pal.BgCard,
                Tag = mode
            };

            // Мини-макет интерфейса (нарисован в OnPaint без вложенных disabled-контролов)
            Panel preview = new Panel
            {
                Location = new Point(12, 12),
                Size = new Size(220, 74),
                Cursor = Cursors.Hand,
                BackColor = pal.BgMain
            };
            preview.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // Боковая панель
                using (SolidBrush sb = new SolidBrush(pal.BgSidebar))
                    g.FillRectangle(sb, 0, 0, 54, preview.Height);
                // Активная кнопка в сайдбаре
                using (SolidBrush ab = new SolidBrush(pal.Accent))
                    g.FillRectangle(ab, 8, 12, 38, 8);
                using (SolidBrush mb = new SolidBrush(pal.Border))
                {
                    g.FillRectangle(mb, 8, 26, 30, 6);
                    g.FillRectangle(mb, 8, 38, 34, 6);
                }

                // Если нейросетевая тема — рисуем мини-созвездие точек и нитей
                if (pal.HasParticles)
                {
                    PointF[] pts = new[]
                    {
                        new PointF(74, 16), new PointF(112, 24), new PointF(156, 14),
                        new PointF(198, 28), new PointF(88, 56), new PointF(140, 52),
                        new PointF(186, 58)
                    };
                    using (Pen lp = new Pen(Color.FromArgb(115, pal.ParticleLine), 1f))
                    {
                        g.DrawLine(lp, pts[0], pts[1]);
                        g.DrawLine(lp, pts[1], pts[2]);
                        g.DrawLine(lp, pts[2], pts[3]);
                        g.DrawLine(lp, pts[1], pts[4]);
                        g.DrawLine(lp, pts[1], pts[5]);
                        g.DrawLine(lp, pts[2], pts[5]);
                        g.DrawLine(lp, pts[5], pts[6]);
                        g.DrawLine(lp, pts[3], pts[6]);
                    }
                    using (SolidBrush pb = new SolidBrush(pal.ParticlePoint))
                    {
                        foreach (PointF pt in pts)
                            g.FillEllipse(pb, pt.X - 2.3f, pt.Y - 2.3f, 4.6f, 4.6f);
                    }
                }
                else
                {
                    // Обычная карточка-макет
                    using (SolidBrush cb = new SolidBrush(pal.BgCard))
                        g.FillRectangle(cb, 64, 12, 144, 50);
                    using (Pen bp = new Pen(pal.Border))
                        g.DrawRectangle(bp, 64, 12, 144, 50);
                    using (SolidBrush ab = new SolidBrush(pal.Accent))
                        g.FillRectangle(ab, 74, 40, 52, 12);
                    using (SolidBrush tb = new SolidBrush(pal.TextMuted))
                        g.FillRectangle(tb, 74, 22, 86, 7);
                }

                using (Pen borderPen = new Pen(pal.Border))
                    g.DrawRectangle(borderPen, 0, 0, preview.Width - 1, preview.Height - 1);
            };

            Label lblName = new Label
            {
                Text = title,
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = pal.TextPrimary,
                Location = new Point(12, 94),
                Size = new Size(220, 20),
                Cursor = Cursors.Hand
            };

            Label lblDesc = new Label
            {
                Text = desc,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = pal.TextSecondary,
                Location = new Point(12, 116),
                Size = new Size(220, 18),
                Cursor = Cursors.Hand
            };

            card.Controls.Add(preview);
            card.Controls.Add(lblName);
            card.Controls.Add(lblDesc);

            card.Paint += delegate(object s, PaintEventArgs e)
            {
                bool active = SelectedTheme == mode;
                using (Pen pen = new Pen(active ? pal.Accent : pal.Border, active ? 2.2f : 1f))
                    e.Graphics.DrawRectangle(pen, 1, 1, card.Width - 3, card.Height - 3);
            };

            EventHandler pick = delegate
            {
                SelectedTheme = mode;
                ApplyPreviewTheme();
            };
            card.Click += pick;
            preview.Click += pick;
            lblName.Click += pick;
            lblDesc.Click += pick;
            return card;
        }

        void ApplyPreviewTheme()
        {
            ThemePalette p = Theme.GetPalette(SelectedTheme);
            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            lblTitle.ForeColor = p.TextPrimary;
            lblSubtitle.ForeColor = p.TextSecondary;
            chkAutoSelect.ForeColor = p.TextPrimary;
            Theme.StyleButton(btnNext, p);
            Theme.ApplyTitleBar(this, p);

            if (p.HasParticles)
            {
                previewParticles.PointColor = p.ParticlePoint;
                previewParticles.LineColor = p.ParticleLine;
                previewParticles.CursorLineColor = p.ParticleCursor;
                previewParticles.Resize(ClientSize.Width, ClientSize.Height);
                previewParticles.SeedImmediate(24);
                previewParticles.Start();
            }
            else
            {
                previewParticles.Pause();
            }

            foreach (Panel c in themeCards) c.Invalidate();
            Invalidate();
        }
    }
}
