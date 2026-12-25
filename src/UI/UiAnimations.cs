using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public static class UiAnim
    {
        public static bool IsWindowDragging { get; set; }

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

        public static void DrawSnowflake(Graphics g, float cx, float cy, float radius, float angleDeg, Color color, float strokeWidth, bool detailed = true)
        {
            if (radius <= 0.5f || color.A <= 1) return;
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            if (angleDeg != 0f)
                g.RotateTransform(angleDeg);

            float sw = Math.Max(0.8f, strokeWidth);
            using (Pen pen = new Pen(color, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                const double TwigOffset = 55.0 * Math.PI / 180.0;
                for (int i = 0; i < 6; i++)
                {
                    double a = i * (Math.PI / 3.0);
                    float ca = (float)Math.Cos(a);
                    float sa = (float)Math.Sin(a);
                    g.DrawLine(pen, 0f, 0f, ca * radius, sa * radius);

                    if (detailed && radius >= 4.5f)
                    {
                        float p1 = radius * 0.48f;
                        float l1 = radius * 0.27f;
                        float b1x = ca * p1;
                        float b1y = sa * p1;
                        double a1L = a - TwigOffset;
                        double a1R = a + TwigOffset;
                        g.DrawLine(pen, b1x, b1y, b1x + (float)Math.Cos(a1L) * l1, b1y + (float)Math.Sin(a1L) * l1);
                        g.DrawLine(pen, b1x, b1y, b1x + (float)Math.Cos(a1R) * l1, b1y + (float)Math.Sin(a1R) * l1);

                        if (radius >= 8.5f)
                        {
                            float p2 = radius * 0.74f;
                            float l2 = radius * 0.18f;
                            float b2x = ca * p2;
                            float b2y = sa * p2;
                            g.DrawLine(pen, b2x, b2y, b2x + (float)Math.Cos(a1L) * l2, b2y + (float)Math.Sin(a1L) * l2);
                            g.DrawLine(pen, b2x, b2y, b2x + (float)Math.Cos(a1R) * l2, b2y + (float)Math.Sin(a1R) * l2);
                        }
                    }
                }

                if (detailed && radius >= 6.5f)
                {
                    float coreR = radius * 0.16f;
                    using (Pen corePen = new Pen(color, Math.Max(0.9f, sw * 0.85f)))
                        g.DrawEllipse(corePen, -coreR, -coreR, coreR * 2f, coreR * 2f);
                }
            }

            g.Restore(st);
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
        float orbWavePhase;
        float rippleT = 1f;
        readonly System.Diagnostics.Stopwatch animClock = new System.Diagnostics.Stopwatch();
        long lastAnimTicks;
        bool hovered;
        bool pressed;
        bool orbMode;
        string orbStatusText = "";
        string orbTimerText = "";

        public bool OrbMode
        {
            get { return orbMode; }
            set { orbMode = value; Invalidate(); }
        }

        public string OrbStatusText
        {
            get { return orbStatusText; }
            set
            {
                string v = value ?? "";
                if (v != orbStatusText) { orbStatusText = v; Invalidate(); }
            }
        }

        public string OrbTimerText
        {
            get { return orbTimerText; }
            set
            {
                string v = value ?? "";
                if (v != orbTimerText) { orbTimerText = v; Invalidate(); }
            }
        }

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
            {
                animClock.Restart();
                lastAnimTicks = 0;
                animTimer.Start();
            }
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
                {
                    rippleT = 0f;
                    orbWavePhase = 0f;
                }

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
            if (UiAnim.IsWindowDragging) return;
            if (!Visible)
            {
                animTimer.Stop();
                return;
            }
            bool dirty = false;
            long nowTicks = animClock.ElapsedTicks;
            double dt = lastAnimTicks > 0 ? (double)(nowTicks - lastAnimTicks) / System.Diagnostics.Stopwatch.Frequency : (1.0 / 60.0);
            lastAnimTicks = nowTicks;
            if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 60.0;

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
                if (orbMode)
                    orbWavePhase = (orbWavePhase + (float)dt) % 2.6f;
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

            if (orbMode)
            {
                PaintOrb(g, s, ox, oy, col);
                return;
            }

            float pad = s * (pressed ? 0.13f : (0.10f - hoverT * 0.015f));
            float d = s - pad * 2f;
            int bgAlpha = (int)(26 + hoverT * 28 + (currentState == TrayIconState.Running ? (8 * (0.5f + 0.5f * (float)Math.Sin(pulsePhase))) : 0));
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(Math.Min(100, bgAlpha), col)))
                g.FillEllipse(bg, ox + pad, oy + pad, d, d);

            float ringStroke = Math.Max(1.8f, s * 0.055f);
            bool isNewYear = Theme.Current != null && Theme.Current.IsNewYear;
            if (isNewYear)
            {
                float cx = ox + s * 0.5f;
                float cy = oy + s * 0.5f;
                float flakeStroke = Math.Max(1.35f, s * 0.044f);
                if (currentState == TrayIconState.Busy)
                {
                    using (Pen track = new Pen(Color.FromArgb(60, col), ringStroke * 0.85f) { DashStyle = DashStyle.Dot })
                        g.DrawEllipse(track, ox + pad, oy + pad, d, d);

                    float glowR = d * 0.18f;
                    using (SolidBrush gb = new SolidBrush(Color.FromArgb(40, Color.White)))
                        g.FillEllipse(gb, cx - glowR, cy - glowR, glowR * 2f, glowR * 2f);

                    UiAnim.DrawSnowflake(g, cx, cy, d * 0.36f, spinAngle, col, flakeStroke, detailed: true);
                }
                else
                {
                    int ringAlpha = (int)(135 + hoverT * 95);
                    using (Pen ringPen = new Pen(Color.FromArgb(Math.Min(255, ringAlpha), col), ringStroke * 0.92f))
                        g.DrawEllipse(ringPen, ox + pad, oy + pad, d, d);

                    float flakeAngle = hoverT * 18f + (currentState == TrayIconState.Running ? (float)Math.Sin(pulsePhase) * 4f : 0f);
                    UiAnim.DrawSnowflake(g, cx, cy, d * 0.34f, flakeAngle, col, flakeStroke, detailed: true);

                    if (currentState == TrayIconState.Warning)
                    {
                        float dotR = s * 0.06f;
                        using (SolidBrush wb = new SolidBrush(Color.White))
                            g.FillEllipse(wb, cx - dotR, cy - dotR, dotR * 2f, dotR * 2f);
                    }
                }
                return;
            }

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

        void PaintOrb(Graphics g, float s, float ox, float oy, Color col)
        {
            ThemePalette p = Theme.Current;
            bool isDark = p == null || p.IsDark;
            bool isNewYear = p != null && p.IsNewYear;
            Color accent = p != null ? p.Accent : col;
            Color ringCol = currentState == TrayIconState.Running ? accent
                : (currentState == TrayIconState.Busy ? accent
                : (currentState == TrayIconState.Warning ? ColWarn
                : (isDark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(100, 116, 139))));
            Color iconCol = currentState == TrayIconState.Running ? accent
                : (currentState == TrayIconState.Busy ? accent
                : (currentState == TrayIconState.Warning ? ColWarn
                : (p != null ? p.TextSecondary : Color.Silver)));

            float cx = ox + s * 0.5f;
            float cy = oy + s * 0.5f;
            float pulse = currentState == TrayIconState.Running ? (0.5f + 0.5f * (float)Math.Sin(pulsePhase)) : 0f;
            float scaleAdj = pressed ? 0.96f : (1f + hoverT * 0.018f);

            float outerHaloR = s * 0.48f * scaleAdj;
            int glowA = (int)((currentState == TrayIconState.Running ? (34 + pulse * 20) : (currentState == TrayIconState.Busy ? 28 : 12)) + hoverT * 16);
            using (GraphicsPath hp = new GraphicsPath())
            {
                hp.AddEllipse(cx - outerHaloR, cy - outerHaloR, outerHaloR * 2f, outerHaloR * 2f);
                using (PathGradientBrush pgb = new PathGradientBrush(hp))
                {
                    pgb.CenterColor = Color.FromArgb(Math.Min(96, glowA), ringCol);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, ringCol) };
                    g.FillPath(pgb, hp);
                }
            }

            float discR = s * 0.34f * scaleAdj;
            if (currentState == TrayIconState.Running)
            {
                float maxWaveR = s * 0.495f;
                if (orbWavePhase < 1.25f)
                {
                    float w1 = orbWavePhase / 1.25f;
                    float e1 = 1f - (float)Math.Pow(1.0 - w1, 2.4);
                    float r1 = discR + (maxWaveR - discR) * e1;
                    int a1 = (int)Math.Round(150.0 * Math.Pow(1.0 - w1, 1.5));
                    float pw1 = Math.Max(0.8f, 2.1f * (1f - w1 * 0.6f));
                    if (a1 > 1)
                    {
                        using (Pen wp1 = new Pen(Color.FromArgb(Math.Min(255, a1), ringCol), pw1))
                            g.DrawEllipse(wp1, cx - r1, cy - r1, r1 * 2f, r1 * 2f);
                    }
                }
                float echo = orbWavePhase - 0.26f;
                if (echo > 0f && echo < 1.15f)
                {
                    float w2 = echo / 1.15f;
                    float e2 = 1f - (float)Math.Pow(1.0 - w2, 2.2);
                    float r2 = discR + (maxWaveR - discR) * e2;
                    int a2 = (int)Math.Round(75.0 * Math.Pow(1.0 - w2, 1.6));
                    float pw2 = Math.Max(0.7f, 1.4f * (1f - w2 * 0.5f));
                    if (a2 > 1)
                    {
                        using (Pen wp2 = new Pen(Color.FromArgb(Math.Min(255, a2), ringCol), pw2))
                            g.DrawEllipse(wp2, cx - r2, cy - r2, r2 * 2f, r2 * 2f);
                    }
                }
            }

            RectangleF discRect = new RectangleF(cx - discR, cy - discR, discR * 2f, discR * 2f);
            Color discFill = isDark
                ? UiAnim.LerpColor(p != null ? p.BgCard : Color.FromArgb(28, 30, 38), ringCol, currentState == TrayIconState.Running ? 0.10f : 0.02f)
                : UiAnim.LerpColor(Color.FromArgb(252, 253, 255), ringCol, currentState == TrayIconState.Running ? 0.06f : 0.01f);
            if (hovered && !pressed)
                discFill = UiAnim.LerpColor(discFill, isDark ? Color.White : ringCol, isDark ? 0.05f : 0.04f);
            using (SolidBrush db = new SolidBrush(discFill))
                g.FillEllipse(db, discRect);

            float ringWidth = Math.Max(1.8f, s * 0.012f);
            int ringAlpha = currentState == TrayIconState.Busy ? 75 : (int)((currentState == TrayIconState.Running ? 225 : 145) + hoverT * 30);
            using (Pen rim = new Pen(Color.FromArgb(Math.Min(255, ringAlpha), ringCol), ringWidth))
                g.DrawEllipse(rim, discRect);

            if (currentState == TrayIconState.Busy)
            {
                using (Pen spinPen = new Pen(accent, Math.Max(2.2f, ringWidth * 1.25f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(spinPen, discRect, spinAngle, 118f);
            }

            if (isNewYear)
            {
                float flakeAngle = currentState == TrayIconState.Busy ? spinAngle : (hoverT * 16f);
                UiAnim.DrawSnowflake(g, cx, cy, discR * 0.48f, flakeAngle, iconCol, Math.Max(1.4f, s * 0.011f), detailed: true);
            }
            else
            {
                float glyphR = discR * 0.36f;
                float sw = Math.Max(2.2f, s * 0.017f);
                using (Pen sp = new Pen(iconCol, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(sp, cx - glyphR, cy - glyphR * 0.88f, glyphR * 2f, glyphR * 2f, -55f, 290f);
                    g.DrawLine(sp, cx, cy - glyphR * 1.06f, cx, cy - glyphR * 0.06f);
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

    public enum PingChannelState
    {
        IdleEmpty,
        ProbingHoldPlus,
        ProbingAnticipation,
        RollingFromProbe,
        RollingLiveChange,
        SettledOk,
        SettledFailed
    }

    public sealed class PingRollChannel
    {
        public const long CeilingValue = 9999;
        public const double HoldPlusMs = 150.0;
        public const double ProbeRollDurationMs = 680.0;
        public const double LiveRollDurationMs = 420.0;

        double probeStartMs;
        double rollStartMs;
        double rollDurationMs = ProbeRollDurationMs;
        double rollFromValue = CeilingValue;
        double currentDisplayValue = -1.0;

        public PingChannelState State { get; private set; } = PingChannelState.IdleEmpty;
        public bool IsAnimating { get; private set; }
        public bool IsShowingPlus { get; private set; }
        public long TargetMs { get; private set; } = -1;

        public bool IsProbing
        {
            get { return State == PingChannelState.ProbingHoldPlus || State == PingChannelState.ProbingAnticipation; }
        }

        public bool IsRolling
        {
            get { return State == PingChannelState.RollingFromProbe || State == PingChannelState.RollingLiveChange; }
        }

        public long DisplayedMs
        {
            get
            {
                if (IsShowingPlus) return CeilingValue + 1;
                if (currentDisplayValue < 0.0) return -1;
                return (long)Math.Round(currentDisplayValue);
            }
        }

        static double SmoothStep(double t)
        {
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            return t * t * (3.0 - 2.0 * t);
        }

        public void BeginProbe(double nowMs)
        {
            State = PingChannelState.ProbingHoldPlus;
            probeStartMs = nowMs;
            currentDisplayValue = 10000.0;
            IsShowingPlus = true;
            TargetMs = -1;
            IsAnimating = true;
        }

        public void SetProbeResult(bool ok, long measuredMs, double nowMs)
        {
            if (!ok || measuredMs < 0)
            {
                State = PingChannelState.SettledFailed;
                IsShowingPlus = false;
                TargetMs = -1;
                currentDisplayValue = -1.0;
                IsAnimating = false;
                return;
            }

            if ((State == PingChannelState.RollingFromProbe || State == PingChannelState.SettledOk) && TargetMs == measuredMs)
                return;

            if (measuredMs > CeilingValue)
            {
                State = PingChannelState.SettledOk;
                IsShowingPlus = true;
                TargetMs = measuredMs;
                currentDisplayValue = 10000.0;
                IsAnimating = false;
                return;
            }

            if (IsProbing)
            {
                rollStartMs = Math.Max(nowMs, probeStartMs + HoldPlusMs);
                rollFromValue = IsShowingPlus ? 9999.0 : Math.Max((double)measuredMs, currentDisplayValue);
                rollDurationMs = ProbeRollDurationMs;
                TargetMs = measuredMs;
                State = PingChannelState.RollingFromProbe;
                IsAnimating = true;
                return;
            }

            SetLiveValue(true, measuredMs, nowMs);
        }

        public void SetLiveValue(bool ok, long measuredMs, double nowMs)
        {
            if (!ok || measuredMs < 0)
            {
                State = PingChannelState.SettledFailed;
                IsShowingPlus = false;
                TargetMs = -1;
                currentDisplayValue = -1.0;
                IsAnimating = false;
                return;
            }

            if (measuredMs > CeilingValue)
            {
                State = PingChannelState.SettledOk;
                IsShowingPlus = true;
                TargetMs = measuredMs;
                currentDisplayValue = 10000.0;
                IsAnimating = false;
                return;
            }

            if (State == PingChannelState.IdleEmpty || State == PingChannelState.SettledFailed)
            {
                BeginProbe(nowMs);
                SetProbeResult(true, measuredMs, nowMs);
                return;
            }

            if (TargetMs == measuredMs && (State == PingChannelState.SettledOk || IsRolling))
                return;

            IsShowingPlus = false;
            rollFromValue = currentDisplayValue < 0.0 ? 9999.0 : Math.Min(9999.0, currentDisplayValue);
            TargetMs = measuredMs;
            rollStartMs = nowMs;
            rollDurationMs = LiveRollDurationMs;
            State = PingChannelState.RollingLiveChange;
            IsAnimating = true;
        }

        public void CancelProbe(bool restorePrevious = false, bool prevOk = false, long prevMs = -1)
        {
            if (!IsProbing) return;
            IsAnimating = false;
            IsShowingPlus = false;
            if (restorePrevious)
            {
                if (prevOk && prevMs >= 0)
                {
                    State = PingChannelState.SettledOk;
                    TargetMs = prevMs;
                    IsShowingPlus = prevMs > CeilingValue;
                    currentDisplayValue = IsShowingPlus ? 10000.0 : prevMs;
                }
                else if (prevOk)
                {
                    State = PingChannelState.IdleEmpty;
                    TargetMs = -1;
                    currentDisplayValue = -1.0;
                }
                else
                {
                    State = PingChannelState.SettledFailed;
                    TargetMs = -1;
                    currentDisplayValue = -1.0;
                }
            }
            else
            {
                State = PingChannelState.IdleEmpty;
                TargetMs = -1;
                currentDisplayValue = -1.0;
            }
        }

        public bool Step(double nowMs)
        {
            switch (State)
            {
                case PingChannelState.ProbingHoldPlus:
                    if (nowMs - probeStartMs < HoldPlusMs)
                    {
                        IsShowingPlus = true;
                        currentDisplayValue = 10000.0;
                        IsAnimating = true;
                        return true;
                    }
                    IsShowingPlus = false;
                    State = PingChannelState.ProbingAnticipation;
                    goto case PingChannelState.ProbingAnticipation;

                case PingChannelState.ProbingAnticipation:
                    double antElapsed = Math.Max(0.0, (nowMs - probeStartMs) - HoldPlusMs);
                    double decay = 1.0 - Math.Exp(-antElapsed / 1400.0);
                    currentDisplayValue = 9999.0 - (9999.0 - 6200.0) * decay;
                    IsAnimating = true;
                    return true;

                case PingChannelState.RollingFromProbe:
                    if (nowMs < rollStartMs)
                    {
                        IsShowingPlus = true;
                        currentDisplayValue = 10000.0;
                        IsAnimating = true;
                        return true;
                    }
                    if (IsShowingPlus)
                    {
                        IsShowingPlus = false;
                        rollFromValue = 9999.0;
                    }
                    double tp = (nowMs - rollStartMs) / rollDurationMs;
                    if (tp >= 1.0)
                    {
                        currentDisplayValue = TargetMs;
                        State = PingChannelState.SettledOk;
                        IsAnimating = false;
                        return false;
                    }
                    currentDisplayValue = rollFromValue + (TargetMs - rollFromValue) * SmoothStep(tp);
                    IsAnimating = true;
                    return true;

                case PingChannelState.RollingLiveChange:
                    double tl = (nowMs - rollStartMs) / rollDurationMs;
                    if (tl >= 1.0)
                    {
                        currentDisplayValue = TargetMs;
                        State = PingChannelState.SettledOk;
                        IsAnimating = false;
                        return false;
                    }
                    currentDisplayValue = rollFromValue + (TargetMs - rollFromValue) * SmoothStep(tl);
                    IsAnimating = true;
                    return true;

                default:
                    IsAnimating = false;
                    return false;
            }
        }

        public string FormatCellPing(string emptyText = "—", string failText = "нет")
        {
            if (State == PingChannelState.IdleEmpty) return emptyText;
            if (State == PingChannelState.SettledFailed) return failText;
            if (IsShowingPlus || DisplayedMs > CeilingValue) return "9999+ мс";
            return DisplayedMs + " мс";
        }

        public void SetRowResultFromSpinner(bool ok, long measuredMs, double nowMs)
        {
            if (!ok || measuredMs < 0)
            {
                State = PingChannelState.SettledFailed;
                IsShowingPlus = false;
                TargetMs = -1;
                currentDisplayValue = -1.0;
                IsAnimating = false;
                return;
            }

            if (measuredMs > CeilingValue)
            {
                State = PingChannelState.SettledOk;
                IsShowingPlus = true;
                TargetMs = measuredMs;
                currentDisplayValue = 10000.0;
                IsAnimating = false;
                return;
            }

            IsShowingPlus = false;
            rollFromValue = 0.0;
            TargetMs = measuredMs;
            rollStartMs = nowMs;
            rollDurationMs = 260.0;
            currentDisplayValue = 0.0;
            State = PingChannelState.RollingLiveChange;
            IsAnimating = true;
        }

        public static string FormatCompactHeaderPillText(string serviceName, bool showPing, bool isProbing, bool hasSnapshot, bool isOk, PingRollChannel channel)
        {
            if (!showPing)
                return serviceName;

            if (channel != null && (channel.IsProbing || channel.IsRolling))
                return serviceName + "  " + channel.FormatCellPing("…", "×");
            if (!hasSnapshot || !isOk)
                return serviceName;
            if (channel != null && channel.State == PingChannelState.SettledOk)
                return serviceName + "  " + channel.FormatCellPing("", "×");
            return serviceName;
        }

        public static string FormatHeaderPillText(string serviceName, bool showPing, bool isProbing, bool hasSnapshot, bool isOk, PingRollChannel channel)
        {
            if (!showPing)
            {
                if (isProbing) return serviceName + ": Проверка…";
                if (!hasSnapshot) return serviceName + ": …";
                return isOk ? (serviceName + ": Доступен") : (serviceName + ": Недоступен");
            }

            if (channel != null && (channel.IsProbing || channel.IsRolling))
                return serviceName + ": " + channel.FormatCellPing("…", "Недоступен");
            if (!hasSnapshot)
                return serviceName + ": …";
            if (!isOk)
                return serviceName + ": Недоступен";
            if (channel != null && channel.State == PingChannelState.SettledOk)
                return serviceName + ": " + channel.FormatCellPing("Доступен", "Недоступен");
            return serviceName + ": Доступен";
        }
    }
}
