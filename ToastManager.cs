using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public enum ToastKind
    {
        Info,
        Success,
        Warning,
        Error
    }

    /// <summary>
    /// Всплывающие уведомления (Toast) в правом нижнем углу окна приложения
    /// с плавной 60 FPS анимацией выезда/затухания, прогресс-баром времени и стеком.
    /// </summary>
    public sealed class ToastManager : IDisposable
    {
        sealed class ToastCard : Control
        {
            public readonly ToastKind Kind;
            public readonly string Message;
            public readonly int LifetimeMs;
            public int ElapsedMs;
            public float SlideT;        // 0 = скрыт справа, 1 = на месте
            public bool Closing;
            public bool Hovered;
            public int TargetY;
            public float CurrentY;

            readonly Action<ToastCard> onCloseRequest;

            public ToastCard(string message, ToastKind kind, int lifetimeMs, Action<ToastCard> onClose)
            {
                Message = message ?? "";
                Kind = kind;
                LifetimeMs = lifetimeMs;
                onCloseRequest = onClose;

                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

                Width = 344;
                Height = MeasureCardHeight(Message, Width);

                MouseEnter += delegate { Hovered = true; Invalidate(); };
                MouseLeave += delegate { Hovered = false; Invalidate(); };
                Click += delegate { Closing = true; if (onCloseRequest != null) onCloseRequest(this); };
            }

            static int MeasureCardHeight(string text, int cardWidth)
            {
                using (Font f = new Font("Segoe UI", 9f))
                {
                    Size sz = TextRenderer.MeasureText(text, f, new Size(cardWidth - 68, 200),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                    return Math.Max(56, Math.Min(140, sz.Height + 28));
                }
            }

            Color AccentColor(ThemePalette p)
            {
                switch (Kind)
                {
                    case ToastKind.Success: return p.Success;
                    case ToastKind.Warning: return p.Warning;
                    case ToastKind.Error: return p.Danger;
                    default: return p.Accent;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                ThemePalette p = Theme.Current;
                Color acc = AccentColor(p);
                float vis = Math.Max(0f, Math.Min(1f, SlideT));

                // Плавное появление цвета из фона окна (мягкий fade-in + slide)
                Color targetBg = p.IsDark ? Color.FromArgb(30, 34, 44) : Color.FromArgb(255, 255, 255);
                if (Hovered)
                    targetBg = p.IsDark ? Color.FromArgb(38, 43, 56) : Color.FromArgb(248, 250, 253);
                Color bgCol = UiAnim.LerpColor(p.BgMain, targetBg, vis);
                Color borderCol = UiAnim.LerpColor(p.BgMain, Hovered ? acc : p.Border, vis);
                Color textCol = UiAnim.LerpColor(bgCol, p.TextPrimary, vis);
                Color accVis = UiAnim.LerpColor(bgCol, acc, vis);

                using (SolidBrush clear = new SolidBrush(p.BgMain))
                    g.FillRectangle(clear, ClientRectangle);

                RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                using (GraphicsPath path = RoundedRect(rect, 8f))
                {
                    using (SolidBrush bg = new SolidBrush(bgCol))
                        g.FillPath(bg, path);

                    Region prevClip = g.Clip;
                    g.SetClip(path, CombineMode.Intersect);

                    // Цветная вертикальная полоска слева
                    using (SolidBrush bar = new SolidBrush(accVis))
                        g.FillRectangle(bar, 0, 0, 4, Height);

                    // Тонкий прогресс-бар оставшегося времени внизу
                    float remain = Math.Max(0f, 1f - (float)ElapsedMs / Math.Max(1, LifetimeMs));
                    int barW = (int)((Width - 4) * remain);
                    if (barW > 0)
                    {
                        using (SolidBrush pb = new SolidBrush(Color.FromArgb((int)(145 * vis), acc)))
                            g.FillRectangle(pb, 4, Height - 3, barW, 3);
                    }

                    g.Clip = prevClip;

                    using (Pen border = new Pen(borderCol, 1f))
                        g.DrawPath(border, path);
                }

                // Иконка статуса слева
                int iconSize = 20;
                int iconX = 14;
                int iconY = (Height - iconSize) / 2;
                GlyphKind glyph = Kind == ToastKind.Success ? GlyphKind.Check
                                : Kind == ToastKind.Warning ? GlyphKind.Warning
                                : Kind == ToastKind.Error ? GlyphKind.Power
                                : GlyphKind.Shield;
                using (SolidBrush circle = new SolidBrush(Color.FromArgb((int)(34 * vis), acc)))
                    g.FillEllipse(circle, iconX - 4, iconY - 4, iconSize + 8, iconSize + 8);
                using (Bitmap bmp = AppIcons.RenderGlyph(glyph, 16, accVis))
                    g.DrawImage(bmp, iconX + 2, iconY + 2, 16, 16);

                // Текст уведомления
                Rectangle textRect = new Rectangle(46, 10, Width - 74, Height - 20);
                using (Font f = new Font("Segoe UI", 9f))
                {
                    TextRenderer.DrawText(g, Message, f, textRect, textCol,
                        TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.TextBoxControl);
                }

                // Крестик закрытия справа сверху
                Color xCol = UiAnim.LerpColor(bgCol, Hovered ? p.TextPrimary : p.TextMuted, vis);
                using (Pen xp = new Pen(xCol, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    int cx = Width - 18;
                    int cy = 14;
                    g.DrawLine(xp, cx - 3, cy - 3, cx + 3, cy + 3);
                    g.DrawLine(xp, cx + 3, cy - 3, cx - 3, cy + 3);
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
        }

        readonly Form ownerForm;
        readonly int bottomMargin;
        readonly List<ToastCard> active = new List<ToastCard>();
        readonly System.Windows.Forms.Timer animTimer;
        const int RightMargin = 16;
        const int StackGap = 8;

        public ToastManager(Form host, int bottomOffset = 34)
        {
            ownerForm = host;
            bottomMargin = bottomOffset;
            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { Step(); };
            ownerForm.Resize += delegate { RepositionAll(snap: true); };
        }

        public void Show(string message, ToastKind kind = ToastKind.Info, int durationMs = 0)
        {
            if (ownerForm.IsDisposed || string.IsNullOrWhiteSpace(message)) return;
            if (ownerForm.InvokeRequired)
            {
                try { ownerForm.BeginInvoke((Action)(() => Show(message, kind, durationMs))); } catch { }
                return;
            }

            // Максимум 4 одновременных тоста
            while (active.Count >= 4)
            {
                ToastCard oldest = active[0];
                active.RemoveAt(0);
                ownerForm.Controls.Remove(oldest);
                oldest.Dispose();
            }

            int life = durationMs > 0 ? durationMs : (kind == ToastKind.Error || kind == ToastKind.Warning ? 5500 : 4000);
            ToastCard card = new ToastCard(message.Trim(), kind, life, null);
            card.Left = ownerForm.ClientSize.Width + 10;

            active.Add(card);
            ownerForm.Controls.Add(card);
            card.BringToFront();

            RecalcTargets();
            card.CurrentY = card.TargetY;
            card.Top = card.TargetY;

            if (!animTimer.Enabled) animTimer.Start();
        }

        public void RefreshTheme()
        {
            foreach (ToastCard c in active) c.Invalidate();
        }

        void RecalcTargets()
        {
            int y = ownerForm.ClientSize.Height - bottomMargin;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                ToastCard c = active[i];
                y -= c.Height;
                c.TargetY = y;
                y -= StackGap;
            }
        }

        void RepositionAll(bool snap)
        {
            if (active.Count == 0) return;
            RecalcTargets();
            int baseRight = ownerForm.ClientSize.Width - RightMargin;
            foreach (ToastCard c in active)
            {
                if (snap) c.CurrentY = c.TargetY;
                float ease = EaseOutCubic(c.SlideT);
                int targetX = baseRight - c.Width;
                int startX = ownerForm.ClientSize.Width + 16;
                c.Left = (int)(startX + (targetX - startX) * ease);
                c.Top = (int)Math.Round(c.CurrentY);
                c.BringToFront();
            }
        }

        void Step()
        {
            if (ownerForm.IsDisposed) { animTimer.Stop(); return; }
            if (active.Count == 0) { animTimer.Stop(); return; }

            RecalcTargets();
            int baseRight = ownerForm.ClientSize.Width - RightMargin;
            int startX = ownerForm.ClientSize.Width + 16;

            for (int i = active.Count - 1; i >= 0; i--)
            {
                ToastCard c = active[i];

                if (!c.Closing)
                {
                    if (c.SlideT < 1f) c.SlideT = Math.Min(1f, c.SlideT + 0.042f); // ~380 мс мягкий выезд
                    if (!c.Hovered)
                    {
                        c.ElapsedMs += animTimer.Interval;
                        if (c.ElapsedMs >= c.LifetimeMs) c.Closing = true;
                    }
                }
                else
                {
                    c.SlideT = Math.Max(0f, c.SlideT - 0.055f); // ~290 мс мягкое скрытие
                    if (c.SlideT <= 0.01f)
                    {
                        active.RemoveAt(i);
                        ownerForm.Controls.Remove(c);
                        c.Dispose();
                        continue;
                    }
                }

                c.CurrentY += (c.TargetY - c.CurrentY) * 0.16f;
                float ease = EaseOutQuart(c.SlideT);
                int targetX = baseRight - c.Width;
                // Короткий элегантный ход (72 px) + плавный fade-in вместо резкого рывка издалека
                int slideStartX = targetX + 72;
                c.Left = (int)(slideStartX + (targetX - slideStartX) * ease);
                c.Top = (int)Math.Round(c.CurrentY);
                c.Invalidate();
            }

            if (active.Count == 0) animTimer.Stop();
        }

        static float EaseOutQuart(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float inv = 1f - t;
            return 1f - inv * inv * inv * inv;
        }

        static float EaseOutCubic(float t)
        {
            return EaseOutQuart(t);
        }

        public void Dispose()
        {
            animTimer.Stop();
            animTimer.Dispose();
            foreach (ToastCard c in active)
            {
                try { ownerForm.Controls.Remove(c); c.Dispose(); } catch { }
            }
            active.Clear();
        }
    }
}
