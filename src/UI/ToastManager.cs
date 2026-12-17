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

    public sealed class ToastManager : IDisposable
    {
        sealed class ToastWindow : Form
        {
            const int WS_EX_LAYERED = 0x80000;
            const int WS_EX_NOACTIVATE = 0x08000000;
            const int WS_EX_TOOLWINDOW = 0x80;

            static readonly Font MessageFont = new Font("Segoe UI", 9f);
            static readonly Font ButtonFont = new Font("Segoe UI Semibold", 8.5f);

            public readonly ToastKind Kind;
            public readonly string Message;
            public readonly string ActionText;
            public readonly Action OnAction;
            public readonly double LifetimeSec;
            public double ElapsedSec;
            public float Progress;
            public bool IsClosing;
            public bool Hovered;
            public bool ActionHovered;
            public float CurrentY;
            public int TargetY;
            public readonly int CardWidth;
            public readonly int CardHeight;

            readonly Form ownerRef;
            readonly Rectangle actionRect;
            readonly bool hasAction;
            readonly LayeredDibSurface dib = new LayeredDibSurface();
            bool hasRendered;
            int lastBarW = -1;
            bool lastHovered;
            bool lastActionHovered;
            int lastAccentArgb;
            bool lastIsDark;
            int lastScreenX = int.MinValue;
            int lastScreenY = int.MinValue;
            byte lastAlphaByte = 255;

            int S(int px) { return Theme.Scale(ownerRef, px); }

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
                ownerRef = owner;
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

                CardWidth = S(356);
                CardHeight = MeasureCardHeight(ownerRef, Message, CardWidth, hasAction);
                Size = new Size(CardWidth, CardHeight);
                if (hasAction)
                    actionRect = new Rectangle(S(46), CardHeight - S(38), CardWidth - S(62), S(26));

                dib.EnsureSize(CardWidth, CardHeight);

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

            static int MeasureCardHeight(Form owner, string text, int cardWidth, bool withAction)
            {
                Func<int, int> sc = px => Theme.Scale(owner, px);
                using (Font f = new Font("Segoe UI", 9f))
                {
                    Size sz = TextRenderer.MeasureText(text, f, new Size(cardWidth - sc(74), sc(240)),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                    int baseH = Math.Max(sc(58), Math.Min(sc(164), sz.Height + sc(28)));
                    return withAction ? baseH + sc(34) : baseH;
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

            public void MoveOnly(int screenX, int screenY)
            {
                if (IsDisposed || !IsHandleCreated) return;
                if (screenX == lastScreenX && screenY == lastScreenY) return;
                lastScreenX = screenX;
                lastScreenY = screenY;
                LayeredDibSurface.MoveLayeredWindow(Handle, screenX, screenY);
            }

            public void RenderAt(int screenX, int screenY, float alpha01, bool forceRedraw = false)
            {
                if (IsDisposed || !IsHandleCreated || !dib.EnsureSize(CardWidth, CardHeight)) return;
                byte alphaByte = (byte)Math.Max(0, Math.Min(255, (int)(alpha01 * 255f)));

                ThemePalette p = Theme.Current;
                Color acc = AccentColor(p);
                float remain = (float)Math.Max(0.0, 1.0 - ElapsedSec / Math.Max(0.1, LifetimeSec));
                int barW = (int)((CardWidth - S(6)) * remain);
                int accArgb = acc.ToArgb();
                bool needGdi = forceRedraw || !hasRendered || barW != lastBarW || Hovered != lastHovered
                    || ActionHovered != lastActionHovered || accArgb != lastAccentArgb || p.IsDark != lastIsDark;

                if (needGdi)
                {
                    Color bgCol = p.IsDark
                        ? (Hovered ? Color.FromArgb(255, 36, 41, 54) : Color.FromArgb(255, 28, 32, 42))
                        : (Hovered ? Color.FromArgb(255, 248, 250, 253) : Color.FromArgb(255, 255, 255, 255));

                    dib.Clear();
                    using (Graphics g = Graphics.FromImage(dib.Canvas))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                        RectangleF rect = new RectangleF(1f, 1f, CardWidth - 2.5f, CardHeight - 2.5f);
                        float dScale = Theme.GetDpiFactor(ownerRef);
                        using (GraphicsPath path = RoundedRect(rect, 9f * dScale))
                        {
                            using (SolidBrush bg = new SolidBrush(bgCol))
                                g.FillPath(bg, path);

                            Region prevClip = g.Clip;
                            g.SetClip(path, CombineMode.Intersect);

                            using (SolidBrush bar = new SolidBrush(acc))
                                g.FillRectangle(bar, 1, 1, S(4), CardHeight - 2);

                            if (barW > 0)
                            {
                                int barH = Math.Max(2, S(3));
                                using (SolidBrush pb = new SolidBrush(Color.FromArgb(165, acc)))
                                    g.FillRectangle(pb, S(5), CardHeight - barH - 1, barW, barH);
                            }

                            g.Clip = prevClip;

                            using (Pen border = new Pen(Hovered ? acc : p.Border, 1f))
                                g.DrawPath(border, path);
                        }

                        int iconX = S(15);
                        int iconY = hasAction ? S(16) : (CardHeight - S(20)) / 2;
                        GlyphKind glyph = Kind == ToastKind.Success ? GlyphKind.Check
                                        : Kind == ToastKind.Warning ? GlyphKind.Warning
                                        : Kind == ToastKind.Error ? GlyphKind.Power
                                        : GlyphKind.Shield;
                        int circlePad = S(4);
                        int circleSz = S(28);
                        int glyphSz = S(16);
                        int glyphPad = S(2);
                        using (SolidBrush circle = new SolidBrush(Color.FromArgb(34, acc)))
                            g.FillEllipse(circle, iconX - circlePad, iconY - circlePad, circleSz, circleSz);
                        using (Bitmap bmp = AppIcons.RenderGlyph(glyph, glyphSz, acc))
                            g.DrawImage(bmp, iconX + glyphPad, iconY + glyphPad, glyphSz, glyphSz);

                        Rectangle textRect = new Rectangle(S(46), S(10), CardWidth - S(74), hasAction ? CardHeight - S(52) : CardHeight - S(20));
                        DrawCrispText(g, Message, MessageFont, p.TextPrimary, bgCol, textRect,
                            TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.TextBoxControl | TextFormatFlags.WordEllipsis | TextFormatFlags.NoPadding);

                        if (hasAction)
                        {
                            Color btnFill = ActionHovered ? acc : BlendOver(bgCol, acc, 0.16f);
                            Color btnText = ActionHovered ? Color.White : acc;
                            using (GraphicsPath bp = RoundedRect(actionRect, 5f * dScale))
                            {
                                using (SolidBrush bb = new SolidBrush(btnFill))
                                    g.FillPath(bb, bp);
                                using (Pen bpen = new Pen(Color.FromArgb(150, acc), 1f))
                                    g.DrawPath(bpen, bp);
                            }
                            Rectangle btnTextRect = new Rectangle(actionRect.X + S(4), actionRect.Y + S(2), actionRect.Width - S(8), actionRect.Height - S(4));
                            DrawCrispText(g, ActionText, ButtonFont, btnText, btnFill, btnTextRect,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        }

                        using (Pen xp = new Pen(Hovered ? p.TextPrimary : p.TextMuted, Math.Max(1.2f, 1.4f * dScale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            int cx = CardWidth - S(18);
                            int cy = S(15);
                            int xr = Math.Max(3, S(3));
                            g.DrawLine(xp, cx - xr, cy - xr, cx + xr, cy + xr);
                            g.DrawLine(xp, cx + xr, cy - xr, cx - xr, cy + xr);
                        }
                    }

                    hasRendered = true;
                    lastBarW = barW;
                    lastHovered = Hovered;
                    lastActionHovered = ActionHovered;
                    lastAccentArgb = accArgb;
                    lastIsDark = p.IsDark;
                }

                if (needGdi || alphaByte != lastAlphaByte)
                {
                    lastScreenX = screenX;
                    lastScreenY = screenY;
                    lastAlphaByte = alphaByte;
                    dib.PushToLayeredWindow(Handle, screenX, screenY, alphaByte);
                }
                else
                {
                    MoveOnly(screenX, screenY);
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
                if (disposing) dib.Dispose();
                base.Dispose(disposing);
            }
        }

        readonly Form ownerForm;
        readonly int baseBottomOffset;
        readonly List<ToastWindow> active = new List<ToastWindow>();
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch clock = new Stopwatch();
        long lastTicks;
        bool dragSuspended;

        const int RightMargin = 16;
        const int StackGap = 8;

        int S(int px) { return Theme.Scale(ownerForm, px); }

        public ToastManager(Form host, int bottomOffset = 34)
        {
            ownerForm = host;
            baseBottomOffset = bottomOffset;
            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { Step(); };
            ownerForm.LocationChanged += delegate { MoveAllFast(); };
            ownerForm.SizeChanged += delegate { RepositionAll(snap: true); };
            ownerForm.VisibleChanged += delegate { SyncVisibility(); };
        }

        public void SetDragSuspended(bool suspended)
        {
            if (dragSuspended == suspended) return;
            dragSuspended = suspended;
            if (suspended)
            {
                if (animTimer.Enabled) animTimer.Stop();
            }
            else if (active.Count > 0)
            {
                if (!clock.IsRunning)
                {
                    clock.Restart();
                    lastTicks = 0;
                }
                else
                {
                    lastTicks = clock.ElapsedTicks;
                }
                if (!animTimer.Enabled) animTimer.Start();
            }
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
            int targetX = origin.X + ownerForm.ClientSize.Width - S(RightMargin) - win.CardWidth;
            win.RenderAt(targetX + S(42), origin.Y + win.TargetY, 0f);

            if (!clock.IsRunning)
            {
                clock.Restart();
                lastTicks = 0;
            }
            if (!dragSuspended && !animTimer.Enabled) animTimer.Start();
        }

        public void RefreshTheme()
        {
            RepositionAll(snap: false, forceRedraw: true);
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
            int y = ownerForm.ClientSize.Height - S(baseBottomOffset);
            int gap = S(StackGap);
            for (int i = active.Count - 1; i >= 0; i--)
            {
                ToastWindow w = active[i];
                y -= w.CardHeight;
                w.TargetY = y;
                y -= gap;
            }
        }

        void MoveAllFast()
        {
            if (active.Count == 0 || ownerForm.IsDisposed || !ownerForm.IsHandleCreated) return;
            if (!ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized) { SyncVisibility(); return; }

            Point origin = ownerForm.PointToScreen(Point.Empty);
            int baseRight = origin.X + ownerForm.ClientSize.Width - S(RightMargin);
            float slideOffset = S(42);

            foreach (ToastWindow w in active)
            {
                float ease = EaseOutQuint(w.Progress);
                int targetX = baseRight - w.CardWidth;
                int x = (int)Math.Round(targetX + slideOffset * (1f - ease));
                w.MoveOnly(x, origin.Y + (int)Math.Round(w.CurrentY));
            }
        }

        void RepositionAll(bool snap, bool forceRedraw = false)
        {
            if (active.Count == 0 || ownerForm.IsDisposed || !ownerForm.IsHandleCreated) return;
            if (!ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized) { SyncVisibility(); return; }

            RecalcTargets();
            Point origin = ownerForm.PointToScreen(Point.Empty);
            int baseRight = origin.X + ownerForm.ClientSize.Width - S(RightMargin);
            float slideOffset = S(42);

            foreach (ToastWindow w in active)
            {
                if (snap) w.CurrentY = w.TargetY;
                float ease = EaseOutQuint(w.Progress);
                int targetX = baseRight - w.CardWidth;
                int x = (int)Math.Round(targetX + slideOffset * (1f - ease));
                w.RenderAt(x, origin.Y + (int)Math.Round(w.CurrentY), ease, forceRedraw);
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
            if (dragSuspended) return;
            if (!ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized)
            {
                SyncVisibility();
                return;
            }

            long nowTicks = clock.ElapsedTicks;
            double dt = (double)(nowTicks - lastTicks) / Stopwatch.Frequency;
            lastTicks = nowTicks;
            if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 60.0;

            RecalcTargets();
            Point origin = ownerForm.PointToScreen(Point.Empty);
            int baseRight = origin.X + ownerForm.ClientSize.Width - S(RightMargin);

            for (int i = active.Count - 1; i >= 0; i--)
            {
                ToastWindow w = active[i];
                if (!w.IsClosing)
                {
                    if (w.Progress < 1f)
                        w.Progress = Math.Min(1f, w.Progress + (float)(dt / 0.34));
                    if (!w.Hovered)
                    {
                        w.ElapsedSec += dt;
                        if (w.ElapsedSec >= w.LifetimeSec) w.IsClosing = true;
                    }
                }
                else
                {
                    w.Progress = Math.Max(0f, w.Progress - (float)(dt / 0.24));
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
