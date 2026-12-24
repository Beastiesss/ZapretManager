using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public enum StatusIconKind
    {
        None,
        Dot,
        Spinner,
        Check,
        Cross,
        UpdateArrow
    }

    public sealed class AnimatedStatusIconState
    {
        public const double DefaultTransitionMs = 220.0;
        public const double UpdatePulsePeriodMs = 2000.0;

        public StatusIconKind CurrentKind { get; private set; } = StatusIconKind.Dot;
        public StatusIconKind PrevKind { get; private set; } = StatusIconKind.None;
        public double TransitionStartMs { get; private set; }
        public double SpinStartMs { get; private set; }
        public double TransitionDurationMs { get; set; } = DefaultTransitionMs;

        public void SetKind(StatusIconKind next, double nowMs)
        {
            if (next == CurrentKind) return;
            PrevKind = CurrentKind;
            CurrentKind = next;
            TransitionStartMs = nowMs;
            if (next == StatusIconKind.Spinner)
                SpinStartMs = nowMs;
        }

        public void SnapKind(StatusIconKind next, double nowMs)
        {
            PrevKind = StatusIconKind.None;
            CurrentKind = next;
            TransitionStartMs = nowMs - TransitionDurationMs - 1.0;
            if (next == StatusIconKind.Spinner)
                SpinStartMs = nowMs;
        }

        public float GetTransitionT(double nowMs)
        {
            if (PrevKind == StatusIconKind.None) return 1f;
            double dt = nowMs - TransitionStartMs;
            if (dt <= 0.0) return 0f;
            if (dt >= TransitionDurationMs) return 1f;
            double u = dt / TransitionDurationMs;
            double inv = 1.0 - u;
            return (float)(1.0 - inv * inv * inv);
        }

        public bool NeedsAnimation(double nowMs)
        {
            if (CurrentKind == StatusIconKind.Spinner || CurrentKind == StatusIconKind.UpdateArrow)
                return true;
            return PrevKind != StatusIconKind.None && (nowMs - TransitionStartMs) < TransitionDurationMs;
        }

        public float GetSpinDegrees(double nowMs)
        {
            return (float)(((nowMs - SpinStartMs) * 0.36) % 360.0);
        }

        public static float GetUpdatePulse01(double nowMs)
        {
            double phase = (nowMs % UpdatePulsePeriodMs) / UpdatePulsePeriodMs;
            if (phase < 0.0) phase += 1.0;
            return (float)(0.5 - 0.5 * Math.Cos(phase * Math.PI * 2.0));
        }
    }

    public static class StatusGlyphRenderer
    {
        public static void DrawAnimated(
            Graphics g,
            RectangleF bounds,
            AnimatedStatusIconState state,
            Color currentCol,
            Color prevCol,
            double nowMs)
        {
            if (g == null || state == null || bounds.Width < 4f || bounds.Height < 4f) return;

            float t = state.GetTransitionT(nowMs);
            float spinDeg = state.GetSpinDegrees(nowMs);
            float pulse01 = AnimatedStatusIconState.GetUpdatePulse01(nowMs);

            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (t < 0.999f && state.PrevKind != StatusIconKind.None)
            {
                Color pCol = prevCol.IsEmpty ? currentCol : prevCol;
                DrawGlyph(g, bounds, state.PrevKind, pCol, 1f - t, 1f - 0.35f * t, spinDeg, pulse01);
                DrawGlyph(g, bounds, state.CurrentKind, currentCol, t, 0.65f + 0.35f * t, spinDeg, pulse01);
            }
            else
            {
                DrawGlyph(g, bounds, state.CurrentKind, currentCol, 1f, 1f, spinDeg, pulse01);
            }

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;
        }

        public static void DrawGlyph(
            Graphics g,
            RectangleF bounds,
            StatusIconKind kind,
            Color col,
            float alpha,
            float scale,
            float spinDeg,
            float pulse01)
        {
            if (g == null || kind == StatusIconKind.None || alpha <= 0.01f || scale <= 0.05f) return;
            alpha = Math.Max(0f, Math.Min(1f, alpha));
            int a = (int)Math.Round(alpha * 255f);
            Color drawCol = Color.FromArgb(a, col);

            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            float dim = Math.Min(bounds.Width, bounds.Height) * scale;
            float stroke = Math.Max(1.4f, dim * 0.145f);

            switch (kind)
            {
                case StatusIconKind.Dot:
                {
                    float r = dim * 0.25f;
                    using (SolidBrush br = new SolidBrush(drawCol))
                        g.FillEllipse(br, cx - r, cy - r, r * 2f, r * 2f);
                    break;
                }

                case StatusIconKind.Spinner:
                {
                    float r = dim * 0.34f;
                    int trackA = (int)Math.Round(alpha * 55f);
                    using (Pen track = new Pen(Color.FromArgb(trackA, col), stroke))
                        g.DrawEllipse(track, cx - r, cy - r, r * 2f, r * 2f);
                    using (Pen arc = new Pen(drawCol, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(arc, cx - r, cy - r, r * 2f, r * 2f, spinDeg, 255f);
                    break;
                }

                case StatusIconKind.Check:
                {
                    PointF p1 = new PointF(cx - dim * 0.28f, cy + dim * 0.02f);
                    PointF p2 = new PointF(cx - dim * 0.06f, cy + dim * 0.24f);
                    PointF p3 = new PointF(cx + dim * 0.30f, cy - dim * 0.20f);
                    using (Pen pen = new Pen(drawCol, stroke)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round
                    })
                    {
                        g.DrawLines(pen, new[] { p1, p2, p3 });
                    }
                    break;
                }

                case StatusIconKind.Cross:
                {
                    float d = dim * 0.24f;
                    using (Pen pen = new Pen(drawCol, stroke)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round
                    })
                    {
                        g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                        g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
                    }
                    break;
                }

                case StatusIconKind.UpdateArrow:
                {
                    int glowA = (int)Math.Round(alpha * (32f + 88f * pulse01));
                    float glowR = dim * (0.40f + 0.14f * pulse01);
                    using (SolidBrush halo = new SolidBrush(Color.FromArgb(Math.Min(255, glowA), col)))
                        g.FillEllipse(halo, cx - glowR, cy - glowR, glowR * 2f, glowR * 2f);

                    float lift = -dim * 0.09f * pulse01;
                    float topY = cy - dim * 0.27f + lift;
                    float botY = cy + dim * 0.26f + lift;
                    float wing = dim * 0.23f;

                    using (Pen pen = new Pen(drawCol, stroke)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round
                    })
                    {
                        g.DrawLine(pen, cx, botY, cx, topY);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx - wing, topY + wing),
                            new PointF(cx, topY),
                            new PointF(cx + wing, topY + wing)
                        });
                    }
                    break;
                }
            }
        }
    }

    public static class UiHighlightBeacon
    {
        static Control activeParent;
        static Control activeTarget;
        static PaintEventHandler activePaintHandler;
        static MouseEventHandler activeMouseHandler;
        static EventHandler activeClickHandler;
        static System.Windows.Forms.Timer activeTimer;
        static long startTick;
        static int totalDurationMs;

        public static Control ActiveTarget { get { return activeTarget; } }

        public static void Clear()
        {
            Control prevParent = activeParent;
            Control prevTarget = activeTarget;
            PaintEventHandler prevPaint = activePaintHandler;
            MouseEventHandler prevMouse = activeMouseHandler;
            EventHandler prevClick = activeClickHandler;
            System.Windows.Forms.Timer prevTimer = activeTimer;

            activeParent = null;
            activeTarget = null;
            activePaintHandler = null;
            activeMouseHandler = null;
            activeClickHandler = null;
            activeTimer = null;

            if (prevTimer != null)
            {
                try { prevTimer.Stop(); prevTimer.Dispose(); } catch { }
            }
            if (prevParent != null && prevPaint != null && !prevParent.IsDisposed)
            {
                try
                {
                    prevParent.Paint -= prevPaint;
                    prevParent.Invalidate();
                }
                catch { }
            }
            if (prevTarget != null && !prevTarget.IsDisposed)
            {
                try
                {
                    if (prevMouse != null) prevTarget.MouseDown -= prevMouse;
                    if (prevClick != null) prevTarget.Click -= prevClick;
                }
                catch { }
            }
        }

        public static void Highlight(Control target, int durationMs = 3800)
        {
            Clear();
            if (target == null || target.IsDisposed || target.Parent == null) return;

            SmoothScrollContainer smoothScroller = FindSmoothScrollAncestor(target);
            if (smoothScroller != null)
            {
                try { smoothScroller.ScrollControlIntoViewSmooth(target); } catch { }
            }
            else
            {
                ScrollableControl scroller = FindScrollableAncestor(target);
                if (scroller != null)
                {
                    try { scroller.ScrollControlIntoView(target); } catch { }
                }
            }

            Control parent = target.Parent;
            activeParent = parent;
            activeTarget = target;
            startTick = Environment.TickCount64;
            totalDurationMs = Math.Max(800, durationMs);

            activePaintHandler = delegate(object s, PaintEventArgs e)
            {
                if (activeTarget == null || activeTarget.IsDisposed || !activeTarget.Visible) return;
                long elapsed = Environment.TickCount64 - startTick;
                if (elapsed >= totalDurationMs) return;

                float fadeOut = 1f;
                int tailMs = 600;
                if (elapsed > totalDurationMs - tailMs)
                    fadeOut = Math.Max(0f, (totalDurationMs - elapsed) / (float)tailMs);

                float pulse = (float)(0.5 - 0.5 * Math.Cos((elapsed % 1100L) / 1100.0 * Math.PI * 2.0));
                ThemePalette p = Theme.Current;
                Color baseCol = p.Accent;
                float lum = (0.299f * baseCol.R + 0.587f * baseCol.G + 0.114f * baseCol.B) / 255f;
                Color glowCol = lum < 0.25f ? UiAnim.LerpColor(baseCol, Color.White, 0.35f) : baseCol;

                Graphics g = e.Graphics;
                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                Rectangle b = activeTarget.Bounds;
                float inflateOuter = Theme.Scale(parent, 4) + pulse * Theme.Scale(parent, 3);
                float inflateInner = Theme.Scale(parent, 2);

                RectangleF outerRect = new RectangleF(
                    b.X - inflateOuter, b.Y - inflateOuter,
                    b.Width + inflateOuter * 2f, b.Height + inflateOuter * 2f);
                RectangleF innerRect = new RectangleF(
                    b.X - inflateInner, b.Y - inflateInner,
                    b.Width + inflateInner * 2f, b.Height + inflateInner * 2f);

                float radOuter = Math.Min(Theme.Scale(parent, 9), Math.Min(outerRect.Width, outerRect.Height) / 2f);
                float radInner = Math.Min(Theme.Scale(parent, 7), Math.Min(innerRect.Width, innerRect.Height) / 2f);

                int outerA = (int)Math.Round((42f + 68f * pulse) * fadeOut);
                int innerA = (int)Math.Round((140f + 100f * pulse) * fadeOut);

                using (GraphicsPath gpOuter = Theme.CreateRoundedPath(outerRect, radOuter))
                using (Pen penOuter = new Pen(Color.FromArgb(Math.Min(255, outerA), glowCol), Theme.Scale(parent, 4)))
                    g.DrawPath(penOuter, gpOuter);

                using (GraphicsPath gpInner = Theme.CreateRoundedPath(innerRect, radInner))
                using (Pen penInner = new Pen(Color.FromArgb(Math.Min(255, innerA), glowCol), Math.Max(1.6f, Theme.GetDpiFactor(parent) * 1.8f)))
                    g.DrawPath(penInner, gpInner);

                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;
            };

            activeMouseHandler = delegate { Clear(); };
            activeClickHandler = delegate { Clear(); };

            parent.Paint += activePaintHandler;
            target.MouseDown += activeMouseHandler;
            target.Click += activeClickHandler;

            activeTimer = new System.Windows.Forms.Timer { Interval = 25 };
            activeTimer.Tick += delegate
            {
                if (activeTarget == null || activeTarget.IsDisposed || activeParent == null || activeParent.IsDisposed)
                {
                    Clear();
                    return;
                }
                long elapsed = Environment.TickCount64 - startTick;
                if (elapsed >= totalDurationMs)
                {
                    Clear();
                    return;
                }
                Rectangle dirty = activeTarget.Bounds;
                int pad = Theme.Scale(activeParent, 12);
                dirty.Inflate(pad, pad);
                activeParent.Invalidate(dirty);
            };
            activeTimer.Start();
            parent.Invalidate();
        }

        static SmoothScrollContainer FindSmoothScrollAncestor(Control target)
        {
            Control cur = target.Parent;
            while (cur != null)
            {
                if (cur is SmoothScrollContainer ssc)
                    return ssc;
                cur = cur.Parent;
            }
            return null;
        }

        static ScrollableControl FindScrollableAncestor(Control target)
        {
            Control cur = target.Parent;
            while (cur != null)
            {
                if (cur is ScrollableControl sc && sc.AutoScroll)
                    return sc;
                cur = cur.Parent;
            }
            return null;
        }
    }
}
