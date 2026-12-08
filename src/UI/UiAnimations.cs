using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public static class UiAnim
    {
        public static Color LerpColor(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }
    }

    public sealed class AnimatedPowerButton : Control
    {
        static readonly Color ColOff = Color.FromArgb(239, 68, 68);
        static readonly Color ColOn = Color.FromArgb(34, 197, 94);
        static readonly Color ColWarn = Color.FromArgb(245, 158, 11);

        readonly System.Windows.Forms.Timer animTimer;
        TrayIconState currentState = TrayIconState.Stopped;
        Color currentColor = ColOff;
        Color targetColor = ColOff;
        float colorProgress = 1f;
        float spinAngle;
        float hoverT;
        float pulsePhase;
        float rippleT = 1f;
        bool hovered;
        bool pressed;

        public TrayIconState State
        {
            get { return currentState; }
            set { SetState(value); }
        }

        public AnimatedPowerButton()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Size = new Size(40, 40);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnimation(); };

            MouseEnter += delegate { hovered = true; EnsureAnim(); };
            MouseLeave += delegate { hovered = false; pressed = false; EnsureAnim(); };
            MouseDown += delegate { pressed = true; Invalidate(); };
            MouseUp += delegate { pressed = false; Invalidate(); };
        }

        void EnsureAnim()
        {
            if (!IsDisposed && !animTimer.Enabled)
                animTimer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && (currentState == TrayIconState.Busy || currentState == TrayIconState.Running
                || colorProgress < 1f || rippleT < 1f || Math.Abs(hoverT - (hovered ? 1f : 0f)) > 0.01f))
            {
                EnsureAnim();
            }
        }

        public void SetState(TrayIconState next)
        {
            if (next == currentState) return;
            TrayIconState prev = currentState;
            currentState = next;

            Color nextCol = ColorForState(next);
            if (!IsHandleCreated || !Visible)
            {
                currentColor = nextCol;
                targetColor = nextCol;
                colorProgress = 1f;
                rippleT = 1f;
            }
            else
            {
                if (nextCol != targetColor)
                {
                    currentColor = GetRenderedColor();
                    targetColor = nextCol;
                    colorProgress = 0f;
                }

                if (next == TrayIconState.Running && prev != TrayIconState.Running)
                    rippleT = 0f;

                if (colorProgress < 1f || rippleT < 1f || next == TrayIconState.Busy || next == TrayIconState.Running)
                    EnsureAnim();
            }

            Invalidate();
        }

        Color ColorForState(TrayIconState st)
        {
            switch (st)
            {
                case TrayIconState.Running: return ColOn;
                case TrayIconState.Warning: return ColWarn;
                case TrayIconState.Busy:
                    return UiAnim.LerpColor(currentColor, ColOn, 0.45f);
                default: return ColOff;
            }
        }

        Color GetRenderedColor()
        {
            float t = UiAnim.Clamp01(colorProgress);
            float ease = 1f - (1f - t) * (1f - t) * (1f - t);
            return UiAnim.LerpColor(currentColor, targetColor, ease);
        }

        void StepAnimation()
        {
            if (IsDisposed)
            {
                animTimer.Stop();
                return;
            }
            if (!Visible)
            {
                if (currentState != TrayIconState.Busy && currentState != TrayIconState.Running)
                    animTimer.Stop();
                return;
            }
            bool dirty = false;

            float targetHover = hovered ? 1f : 0f;
            if (Math.Abs(hoverT - targetHover) > 0.01f)
            {
                hoverT += (targetHover - hoverT) * 0.22f;
                dirty = true;
            }
            else if (hoverT != targetHover)
            {
                hoverT = targetHover;
                dirty = true;
            }

            if (colorProgress < 1f)
            {
                colorProgress = Math.Min(1f, colorProgress + 0.045f);
                dirty = true;
            }

            if (currentState == TrayIconState.Busy)
            {
                spinAngle = (spinAngle + 6.5f) % 360f;
                pulsePhase = (pulsePhase + 0.06f) % ((float)Math.PI * 2f);
                dirty = true;
            }
            else if (currentState == TrayIconState.Running)
            {
                pulsePhase = (pulsePhase + 0.035f) % ((float)Math.PI * 2f);
                dirty = true;
            }

            if (rippleT < 1f)
            {
                rippleT = Math.Min(1f, rippleT + 0.032f);
                dirty = true;
            }

            if (dirty)
                Invalidate();
            else if (currentState != TrayIconState.Busy && currentState != TrayIconState.Running)
                animTimer.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float s = Math.Min(Width, Height);
            float ox = (Width - s) * 0.5f;
            float oy = (Height - s) * 0.5f;

            Color col = GetRenderedColor();
            if (currentState == TrayIconState.Busy)
            {
                float wave = 0.5f + 0.5f * (float)Math.Sin(pulsePhase);
                col = UiAnim.LerpColor(ColOff, ColOn, wave);
            }

            if (rippleT < 1f)
            {
                float rPad = s * (0.14f - rippleT * 0.12f);
                float rD = s - rPad * 2f;
                int rAlpha = (int)((1f - rippleT) * 140f);
                using (Pen rp = new Pen(Color.FromArgb(rAlpha, ColOn), Math.Max(1.5f, s * 0.045f)))
                    g.DrawEllipse(rp, ox + rPad, oy + rPad, rD, rD);
            }

            float pad = s * (pressed ? 0.13f : (0.10f - hoverT * 0.015f));
            float d = s - pad * 2f;
            int bgAlpha = (int)(26 + hoverT * 28 + (currentState == TrayIconState.Running ? (8 * (0.5f + 0.5f * (float)Math.Sin(pulsePhase))) : 0));
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(Math.Min(100, bgAlpha), col)))
                g.FillEllipse(bg, ox + pad, oy + pad, d, d);

            float ringStroke = Math.Max(1.8f, s * 0.055f);
            if (currentState == TrayIconState.Busy)
            {
                using (Pen track = new Pen(Color.FromArgb(45, col), ringStroke))
                    g.DrawEllipse(track, ox + pad, oy + pad, d, d);

                using (Pen arcPen = new Pen(col, ringStroke * 1.15f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    float sweep = 235f;
                    g.DrawArc(arcPen, ox + pad, oy + pad, d, d, spinAngle, sweep);

                    double endRad = (spinAngle + sweep) * Math.PI / 180.0;
                    float cx = ox + s * 0.5f;
                    float cy = oy + s * 0.5f;
                    float rad = d * 0.5f;
                    float ax = cx + (float)Math.Cos(endRad) * rad;
                    float ay = cy + (float)Math.Sin(endRad) * rad;

                    double tx = -Math.Sin(endRad);
                    double ty = Math.Cos(endRad);
                    double nx = Math.Cos(endRad);
                    double ny = Math.Sin(endRad);
                    float aLen = s * 0.14f;

                    PointF p1 = new PointF(ax, ay);
                    PointF p2 = new PointF(ax - (float)(tx * aLen - nx * aLen * 0.55), ay - (float)(ty * aLen - ny * aLen * 0.55));
                    PointF p3 = new PointF(ax - (float)(tx * aLen + nx * aLen * 0.55), ay - (float)(ty * aLen + ny * aLen * 0.55));
                    using (SolidBrush ab = new SolidBrush(col))
                        g.FillPolygon(ab, new[] { p1, p2, p3 });
                }

                float dotR = s * 0.07f;
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(190, col)))
                    g.FillEllipse(cb, ox + s * 0.5f - dotR, oy + s * 0.5f - dotR, dotR * 2f, dotR * 2f);
            }
            else
            {
                int ringAlpha = (int)(155 + hoverT * 85);
                using (Pen ringPen = new Pen(Color.FromArgb(Math.Min(255, ringAlpha), col), ringStroke))
                    g.DrawEllipse(ringPen, ox + pad, oy + pad, d, d);

                float symStroke = Math.Max(1.8f, s * 0.068f);
                using (Pen sp = new Pen(col, symStroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    if (currentState == TrayIconState.Running)
                    {
                        g.DrawLines(sp, new[]
                        {
                            new PointF(ox + s * 0.34f, oy + s * 0.51f),
                            new PointF(ox + s * 0.46f, oy + s * 0.63f),
                            new PointF(ox + s * 0.67f, oy + s * 0.38f)
                        });
                    }
                    else if (currentState == TrayIconState.Warning)
                    {
                        g.DrawLine(sp, ox + s * 0.50f, oy + s * 0.33f, ox + s * 0.50f, oy + s * 0.55f);
                        using (SolidBrush b = new SolidBrush(col))
                            g.FillEllipse(b, ox + s * 0.45f, oy + s * 0.63f, s * 0.10f, s * 0.10f);
                    }
                    else
                    {
                        float pBox = s * 0.40f;
                        float px = ox + (s - pBox) * 0.5f;
                        float py = oy + (s - pBox) * 0.5f + s * 0.02f;
                        g.DrawArc(sp, px, py, pBox, pBox, -55f, 290f);
                        g.DrawLine(sp, ox + s * 0.50f, oy + s * 0.27f, ox + s * 0.50f, oy + s * 0.48f);
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
