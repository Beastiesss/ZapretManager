using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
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
    /// Ультра-плавные 120 FPS всплывающие уведомления (Toast) на базе аппаратного DWM-композитора
    /// (WS_EX_LAYERED + UpdateLayeredWindow). Нулевое дёрганье WinForms-контролов под тостом,
    /// настоящая аппаратная прозрачность (SourceConstantAlpha) и плавный выезд EaseOutQuint.
    /// </summary>
    public sealed class ToastManager : IDisposable
    {
        sealed class ToastWindow : Form
        {
            const int WS_EX_LAYERED = 0x80000;
            const int WS_EX_NOACTIVATE = 0x08000000;
            const int WS_EX_TOOLWINDOW = 0x80;
            const byte AC_SRC_OVER = 0x00;
            const byte AC_SRC_ALPHA = 0x01;
            const int ULW_ALPHA = 0x02;

            [StructLayout(LayoutKind.Sequential)]
            struct POINT { public int X, Y; }

            [StructLayout(LayoutKind.Sequential)]
            struct SIZE { public int CX, CY; }

            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            struct BLENDFUNCTION
            {
                public byte BlendOp;
                public byte BlendFlags;
                public byte SourceConstantAlpha;
                public byte AlphaFormat;
            }

            [DllImport("user32.dll", SetLastError = true)]
            static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
                IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

            [DllImport("user32.dll")]
            static extern IntPtr GetDC(IntPtr hWnd);

            [DllImport("user32.dll")]
            static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

            [DllImport("gdi32.dll")]
            static extern IntPtr CreateCompatibleDC(IntPtr hDC);

            [DllImport("gdi32.dll")]
            static extern bool DeleteDC(IntPtr hdc);

            [DllImport("gdi32.dll")]
            static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

            [DllImport("gdi32.dll")]
            static extern bool DeleteObject(IntPtr hObject);

            public readonly ToastKind Kind;
            public readonly string Message;
            public readonly string ActionText;
            public readonly Action OnAction;
            public readonly double LifetimeSec;
            public double ElapsedSec;
            public float Progress;       // 0..1 (анимация появления/скрытия)
            public bool IsClosing;
            public bool Hovered;
            public bool ActionHovered;
            public float CurrentY;
            public int TargetY;
            public readonly int CardWidth = 356;
            public readonly int CardHeight;

            readonly Rectangle actionRect;
            readonly bool hasAction;
            Bitmap surface;

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                    return cp;
                }
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            public ToastWindow(Form owner, string message, ToastKind kind, double lifetimeSec, string actionText, Action onAction)
            {
                Message = message ?? "";
                Kind = kind;
                LifetimeSec = lifetimeSec;
                ActionText = actionText;
                OnAction = onAction;
                hasAction = !string.IsNullOrWhiteSpace(ActionText) && OnAction != null;

                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Cursor = Cursors.Hand;
                Owner = owner;

                CardHeight = MeasureCardHeight(Message, CardWidth, hasAction);
                Size = new Size(CardWidth, CardHeight);
                if (hasAction)
                    actionRect = new Rectangle(46, CardHeight - 38, CardWidth - 62, 26);

                surface = new Bitmap(CardWidth, CardHeight, PixelFormat.Format32bppPArgb);

                MouseEnter += delegate { Hovered = true; };
                MouseLeave += delegate { Hovered = false; ActionHovered = false; };
                MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (!hasAction) return;
                    ActionHovered = actionRect.Contains(e.Location);
                };
                MouseClick += delegate(object s, MouseEventArgs e)
                {
                    IsClosing = true;
                    if (hasAction && actionRect.Contains(e.Location))
                    {
                        try { OnAction(); } catch { }
                    }
                };
            }

            static int MeasureCardHeight(string text, int cardWidth, bool withAction)
            {
                using (Font f = new Font("Segoe UI", 9f))
                {
                    Size sz = TextRenderer.MeasureText(text, f, new Size(cardWidth - 74, 240),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                    int baseH = Math.Max(58, Math.Min(164, sz.Height + 28));
                    return withAction ? baseH + 34 : baseH;
                }
            }

            static Color BlendOver(Color bg, Color fg, float alpha)
            {
                int r = (int)Math.Round(bg.R + (fg.R - bg.R) * alpha);
                int g = (int)Math.Round(bg.G + (fg.G - bg.G) * alpha);
                int b = (int)Math.Round(bg.B + (fg.B - bg.B) * alpha);
                return Color.FromArgb(255, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, g)), Math.Max(0, Math.Min(255, b)));
            }

            static void DrawCrispText(Graphics target, string text, Font font, Color foreColor, Color backColor, Rectangle rect, TextFormatFlags flags)
            {
                if (rect.Width <= 0 || rect.Height <= 0 || string.IsNullOrEmpty(text)) return;
                // Рисуем через GDI ClearType на непрозрачном Format32bppRgb, затем переносим на premultiplied-поверхность:
                // текст остаётся идеально чётким (как в нативных WinForms), без мыла и без порчи альфа-канала.
                using (Bitmap tmp = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppRgb))
                using (Graphics tg = Graphics.FromImage(tmp))
                {
                    tg.Clear(backColor);
                    TextRenderer.DrawText(tg, text, font, new Rectangle(0, 0, rect.Width, rect.Height), foreColor, backColor, flags);
                    target.DrawImageUnscaled(tmp, rect.X, rect.Y);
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

            public void RenderAt(int screenX, int screenY, float alpha01)
            {
                if (IsDisposed || !IsHandleCreated || surface == null) return;
                byte alphaByte = (byte)Math.Max(0, Math.Min(255, (int)(alpha01 * 255f)));

                ThemePalette p = Theme.Current;
                Color acc = AccentColor(p);
                Color bgCol = p.IsDark
                    ? (Hovered ? Color.FromArgb(255, 36, 41, 54) : Color.FromArgb(255, 28, 32, 42))
                    : (Hovered ? Color.FromArgb(255, 248, 250, 253) : Color.FromArgb(255, 255, 255, 255));

                using (Graphics g = Graphics.FromImage(surface))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    RectangleF rect = new RectangleF(1f, 1f, CardWidth - 2.5f, CardHeight - 2.5f);
                    using (GraphicsPath path = RoundedRect(rect, 9f))
                    {
                        using (SolidBrush bg = new SolidBrush(bgCol))
                            g.FillPath(bg, path);

                        Region prevClip = g.Clip;
                        g.SetClip(path, CombineMode.Intersect);

                        // Акцентная полоса слева
                        using (SolidBrush bar = new SolidBrush(acc))
                            g.FillRectangle(bar, 1, 1, 4, CardHeight - 2);

                        // Прогресс-бар оставшегося времени внизу
                        float remain = (float)Math.Max(0.0, 1.0 - ElapsedSec / Math.Max(0.1, LifetimeSec));
                        int barW = (int)((CardWidth - 6) * remain);
                        if (barW > 0)
                        {
                            using (SolidBrush pb = new SolidBrush(Color.FromArgb(165, acc)))
                                g.FillRectangle(pb, 5, CardHeight - 4, barW, 3);
                        }

                        g.Clip = prevClip;

                        using (Pen border = new Pen(Hovered ? acc : p.Border, 1f))
                            g.DrawPath(border, path);
                    }

                    // Иконка статуса
                    int iconX = 15;
                    int iconY = hasAction ? 16 : (CardHeight - 20) / 2;
                    GlyphKind glyph = Kind == ToastKind.Success ? GlyphKind.Check
                                    : Kind == ToastKind.Warning ? GlyphKind.Warning
                                    : Kind == ToastKind.Error ? GlyphKind.Power
                                    : GlyphKind.Shield;
                    using (SolidBrush circle = new SolidBrush(Color.FromArgb(34, acc)))
                        g.FillEllipse(circle, iconX - 4, iconY - 4, 28, 28);
                    using (Bitmap bmp = AppIcons.RenderGlyph(glyph, 16, acc))
                        g.DrawImage(bmp, iconX + 2, iconY + 2, 16, 16);

                    // Текст (нативный ClearType через непрозрачный буфер — идеально чёткий шрифт)
                    Rectangle textRect = new Rectangle(46, 10, CardWidth - 74, hasAction ? CardHeight - 52 : CardHeight - 20);
                    using (Font f = new Font("Segoe UI", 9f))
                    {
                        DrawCrispText(g, Message, f, p.TextPrimary, bgCol, textRect,
                            TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.TextBoxControl | TextFormatFlags.WordEllipsis | TextFormatFlags.NoPadding);
                    }

                    // Кнопка действия
                    if (hasAction)
                    {
                        Color btnFill = ActionHovered ? acc : BlendOver(bgCol, acc, 0.16f);
                        Color btnText = ActionHovered ? Color.White : acc;
                        using (GraphicsPath bp = RoundedRect(actionRect, 5f))
                        {
                            using (SolidBrush bb = new SolidBrush(btnFill))
                                g.FillPath(bb, bp);
                            using (Pen bpen = new Pen(Color.FromArgb(150, acc), 1f))
                                g.DrawPath(bpen, bp);
                        }
                        Rectangle btnTextRect = new Rectangle(actionRect.X + 4, actionRect.Y + 2, actionRect.Width - 8, actionRect.Height - 4);
                        using (Font bf = new Font("Segoe UI Semibold", 8.5f))
                        {
                            DrawCrispText(g, ActionText, bf, btnText, btnFill, btnTextRect,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        }
                    }

                    // Крестик закрытия
                    using (Pen xp = new Pen(Hovered ? p.TextPrimary : p.TextMuted, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        int cx = CardWidth - 18;
                        int cy = 15;
                        g.DrawLine(xp, cx - 3, cy - 3, cx + 3, cy + 3);
                        g.DrawLine(xp, cx + 3, cy - 3, cx - 3, cy + 3);
                    }
                }

                // Атомарное обновление позиции + аппаратной прозрачности в DWM (0 дёрганий!)
                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero;
                IntPtr oldBitmap = IntPtr.Zero;
                try
                {
                    hBitmap = surface.GetHbitmap(Color.FromArgb(0));
                    oldBitmap = SelectObject(memDc, hBitmap);
                    SIZE sz = new SIZE { CX = CardWidth, CY = CardHeight };
                    POINT ptSrc = new POINT { X = 0, Y = 0 };
                    POINT ptDst = new POINT { X = screenX, Y = screenY };
                    BLENDFUNCTION blend = new BLENDFUNCTION
                    {
                        BlendOp = AC_SRC_OVER,
                        BlendFlags = 0,
                        SourceConstantAlpha = alphaByte,
                        AlphaFormat = AC_SRC_ALPHA
                    };
                    UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref sz, memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);
                }
                finally
                {
                    if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                    if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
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
                if (disposing && surface != null) { surface.Dispose(); surface = null; }
                base.Dispose(disposing);
            }
        }

        readonly Form ownerForm;
        readonly int bottomMargin;
        readonly List<ToastWindow> active = new List<ToastWindow>();
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch clock = new Stopwatch();
        long lastTicks;

        const int RightMargin = 16;
        const int StackGap = 8;

        public ToastManager(Form host, int bottomOffset = 34)
        {
            ownerForm = host;
            bottomMargin = bottomOffset;
            animTimer = new System.Windows.Forms.Timer { Interval = 8 }; // ~120 FPS
            animTimer.Tick += delegate { Step(); };
            ownerForm.LocationChanged += delegate { RepositionAll(snap: true); };
            ownerForm.SizeChanged += delegate { RepositionAll(snap: true); };
            ownerForm.VisibleChanged += delegate { SyncVisibility(); };
        }

        public void Show(string message, ToastKind kind = ToastKind.Info, int durationMs = 0, string actionText = null, Action onAction = null)
        {
            if (ownerForm.IsDisposed || string.IsNullOrWhiteSpace(message)) return;
            if (ownerForm.InvokeRequired)
            {
                try { ownerForm.BeginInvoke((Action)(() => Show(message, kind, durationMs, actionText, onAction))); } catch { }
                return;
            }
            if (!ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized) return;

            while (active.Count >= 4)
            {
                ToastWindow oldest = active[0];
                active.RemoveAt(0);
                oldest.Close();
                oldest.Dispose();
            }

            bool hasAction = !string.IsNullOrWhiteSpace(actionText) && onAction != null;
            double lifeSec = durationMs > 0 ? durationMs / 1000.0 : (hasAction ? 10.0 : (kind == ToastKind.Error || kind == ToastKind.Warning ? 5.5 : 4.0));
            ToastWindow win = new ToastWindow(ownerForm, message.Trim(), kind, lifeSec, actionText, onAction);

            active.Add(win);
            RecalcTargets();
            win.CurrentY = win.TargetY;
            win.Show();

            Point origin = ownerForm.PointToScreen(Point.Empty);
            int targetX = origin.X + ownerForm.ClientSize.Width - RightMargin - win.CardWidth;
            win.RenderAt(targetX + 42, origin.Y + win.TargetY, 0f);

            if (!clock.IsRunning)
            {
                clock.Restart();
                lastTicks = 0;
            }
            if (!animTimer.Enabled) animTimer.Start();
        }

        public void RefreshTheme()
        {
            RepositionAll(snap: false);
        }

        void SyncVisibility()
        {
            bool show = ownerForm.Visible && ownerForm.WindowState != FormWindowState.Minimized;
            foreach (ToastWindow w in active)
            {
                if (show) { if (!w.Visible) w.Show(); }
                else { if (w.Visible) w.Hide(); }
            }
        }

        void RecalcTargets()
        {
            int y = ownerForm.ClientSize.Height - bottomMargin;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                ToastWindow w = active[i];
                y -= w.CardHeight;
                w.TargetY = y;
                y -= StackGap;
            }
        }

        void RepositionAll(bool snap)
        {
            if (active.Count == 0 || ownerForm.IsDisposed || !ownerForm.IsHandleCreated) return;
            if (!ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized) { SyncVisibility(); return; }

            RecalcTargets();
            Point origin = ownerForm.PointToScreen(Point.Empty);
            int baseRight = origin.X + ownerForm.ClientSize.Width - RightMargin;

            foreach (ToastWindow w in active)
            {
                if (snap) w.CurrentY = w.TargetY;
                float ease = EaseOutQuint(w.Progress);
                int targetX = baseRight - w.CardWidth;
                int x = (int)Math.Round(targetX + 42f * (1f - ease));
                w.RenderAt(x, origin.Y + (int)Math.Round(w.CurrentY), ease);
            }
        }

        void Step()
        {
            if (ownerForm.IsDisposed || active.Count == 0)
            {
                animTimer.Stop();
                clock.Stop();
                return;
            }
            if (!ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized)
            {
                SyncVisibility();
                return;
            }

            long nowTicks = clock.ElapsedTicks;
            double dt = (double)(nowTicks - lastTicks) / Stopwatch.Frequency;
            lastTicks = nowTicks;
            if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 120.0;

            RecalcTargets();
            Point origin = ownerForm.PointToScreen(Point.Empty);
            int baseRight = origin.X + ownerForm.ClientSize.Width - RightMargin;

            for (int i = active.Count - 1; i >= 0; i--)
            {
                ToastWindow w = active[i];
                if (!w.IsClosing)
                {
                    if (w.Progress < 1f)
                        w.Progress = Math.Min(1f, w.Progress + (float)(dt / 0.34)); // 340 мс шёлковый выезд
                    if (!w.Hovered)
                    {
                        w.ElapsedSec += dt;
                        if (w.ElapsedSec >= w.LifetimeSec) w.IsClosing = true;
                    }
                }
                else
                {
                    w.Progress = Math.Max(0f, w.Progress - (float)(dt / 0.24)); // 240 мс мягкое затухание
                    if (w.Progress <= 0.005f)
                    {
                        active.RemoveAt(i);
                        w.Close();
                        w.Dispose();
                        continue;
                    }
                }

                float yLerp = (float)(1.0 - Math.Exp(-14.0 * dt));
                w.CurrentY += (w.TargetY - w.CurrentY) * yLerp;

                float ease = EaseOutQuint(w.Progress);
                int targetX = baseRight - w.CardWidth;
                int x = (int)Math.Round(targetX + 42f * (1f - ease));
                w.RenderAt(x, origin.Y + (int)Math.Round(w.CurrentY), ease);
            }

            if (active.Count == 0)
            {
                animTimer.Stop();
                clock.Stop();
            }
        }

        static float EaseOutQuint(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float inv = 1f - t;
            return 1f - inv * inv * inv * inv * inv;
        }

        public void Dispose()
        {
            animTimer.Stop();
            animTimer.Dispose();
            clock.Stop();
            foreach (ToastWindow w in active)
            {
                try { w.Close(); w.Dispose(); } catch { }
            }
            active.Clear();
        }
    }
}
