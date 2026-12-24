using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class SegmentedControl : Control
    {
        const double SlideDurationMs = 210.0;

        string[] items = Array.Empty<string>();
        Color[] itemAccents;
        int selectedIndex;
        int hoverIndex = -1;
        float visualIndex;
        float animStartIndex;
        readonly Stopwatch animClock = new Stopwatch();
        readonly System.Windows.Forms.Timer animTimer;
        public int CornerRadius { get; set; } = 6;

        public event EventHandler SelectedIndexChanged;

        public float VisualIndex { get { return visualIndex; } }

        public string[] Items
        {
            get { return items; }
            set
            {
                items = value ?? Array.Empty<string>();
                if (selectedIndex >= items.Length)
                    selectedIndex = Math.Max(0, items.Length - 1);
                if (visualIndex >= items.Length)
                    visualIndex = selectedIndex;
                Invalidate();
            }
        }

        public Color[] ItemAccentColors
        {
            get { return itemAccents; }
            set { itemAccents = value; Invalidate(); }
        }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int clamped = items.Length == 0 ? 0 : Math.Max(0, Math.Min(items.Length - 1, value));
                if (selectedIndex == clamped) return;
                selectedIndex = clamped;
                if (IsHandleCreated && Visible && items.Length > 1)
                {
                    animStartIndex = visualIndex;
                    animClock.Restart();
                    if (!animTimer.Enabled) animTimer.Start();
                }
                else
                {
                    animTimer.Stop();
                    animClock.Stop();
                    visualIndex = clamped;
                }
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public SegmentedControl()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            TabStop = true;
            Font = new Font("Segoe UI Semibold", 8.3f);
            Height = 26;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepSlideAnimation(animClock.Elapsed.TotalMilliseconds); };

            MouseMove += delegate(object s, MouseEventArgs e)
            {
                int idx = HitTestSegment(e.Location);
                if (idx != hoverIndex)
                {
                    hoverIndex = idx;
                    Invalidate();
                }
            };
            MouseLeave += delegate
            {
                if (hoverIndex != -1)
                {
                    hoverIndex = -1;
                    Invalidate();
                }
            };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || !Enabled) return;
                Focus();
                int idx = HitTestSegment(e.Location);
                if (idx >= 0) SelectedIndex = idx;
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (!Enabled || items.Length == 0) return;
                if (e.KeyCode == Keys.Left)
                {
                    SelectedIndex = Math.Max(0, selectedIndex - 1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Right)
                {
                    SelectedIndex = Math.Min(items.Length - 1, selectedIndex + 1);
                    e.Handled = true;
                }
            };
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right)
                return true;
            return base.IsInputKey(keyData);
        }

        public void BeginAnimationFrom(int fromIndex, int toIndex)
        {
            int maxIdx = Math.Max(0, items.Length - 1);
            fromIndex = Math.Max(0, Math.Min(maxIdx, fromIndex));
            toIndex = Math.Max(0, Math.Min(maxIdx, toIndex));
            animStartIndex = fromIndex;
            visualIndex = fromIndex;
            selectedIndex = toIndex;
            animClock.Restart();
        }

        public void StepAnimationForTest(double elapsedMs)
        {
            StepSlideAnimation(elapsedMs);
        }

        void StepSlideAnimation(double elapsedMs)
        {
            double u = Math.Max(0.0, Math.Min(1.0, elapsedMs / SlideDurationMs));
            double inv = 1.0 - u;
            double ease = 1.0 - inv * inv * inv;
            visualIndex = animStartIndex + (selectedIndex - animStartIndex) * (float)ease;
            if (u >= 1.0 || Math.Abs(visualIndex - selectedIndex) < 0.002f)
            {
                visualIndex = selectedIndex;
                animTimer.Stop();
                animClock.Stop();
            }
            if (!IsDisposed && IsHandleCreated)
                Invalidate();
        }

        int HitTestSegment(Point pt)
        {
            if (items.Length == 0 || Width <= 6 || Height <= 6) return -1;
            int pad = Theme.Scale(this, 2);
            int innerW = Math.Max(1, Width - pad * 2);
            if (pt.X < pad || pt.X > Width - pad || pt.Y < 0 || pt.Y > Height) return -1;
            int idx = (int)((pt.X - pad) / (float)innerW * items.Length);
            return Math.Max(0, Math.Min(items.Length - 1, idx));
        }

        Color ResolveAccentAt(float pos, ThemePalette p)
        {
            if (itemAccents == null || itemAccents.Length == 0)
                return Enabled ? p.Accent : p.BgSelected;

            int i0 = Math.Max(0, Math.Min(itemAccents.Length - 1, (int)Math.Floor(pos)));
            int i1 = Math.Max(0, Math.Min(itemAccents.Length - 1, (int)Math.Ceiling(pos)));
            Color c0 = itemAccents[i0].IsEmpty ? p.Accent : itemAccents[i0];
            Color c1 = itemAccents[i1].IsEmpty ? p.Accent : itemAccents[i1];
            float t = pos - (float)Math.Floor(pos);
            Color blended = UiAnim.LerpColor(c0, c1, t);
            return Enabled ? blended : p.BgSelected;
        }

        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            Color parentBg = Theme.ResolveParentBg(this, p.BgCard);
            using (SolidBrush clr = new SolidBrush(parentBg))
                g.FillRectangle(clr, ClientRectangle);

            if (Width <= 6 || Height <= 6) return;

            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF trackRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float trackRad = Math.Min(Theme.Scale(this, CornerRadius), Math.Min(trackRect.Width, trackRect.Height) / 2f);
            using (GraphicsPath tp = Theme.CreateRoundedPath(trackRect, trackRad))
            {
                using (SolidBrush tb = new SolidBrush(p.BgInput))
                    g.FillPath(tb, tp);
                using (Pen pen = new Pen(p.Border, 1f))
                    g.DrawPath(pen, tp);
            }

            if (items.Length > 0)
            {
                float pad = Theme.Scale(this, 2);
                float segW = (Width - pad * 2f) / items.Length;
                float segH = Math.Max(6f, Height - pad * 2f);
                float segRad = Math.Max(2f, trackRad - 1.5f);

                if (hoverIndex >= 0 && hoverIndex < items.Length && Enabled)
                {
                    float hx = pad + hoverIndex * segW;
                    RectangleF hr = new RectangleF(hx + 0.5f, pad + 0.5f, Math.Max(4f, segW - 1f), segH - 1f);
                    using (GraphicsPath hp = Theme.CreateRoundedPath(hr, Math.Min(segRad, hr.Height / 2f)))
                    using (SolidBrush hb = new SolidBrush(p.BgHover))
                        g.FillPath(hb, hp);
                }

                float clampedVis = Math.Max(0f, Math.Min(items.Length - 1f, visualIndex));
                float px = pad + clampedVis * segW;
                RectangleF pr = new RectangleF(px + 0.5f, pad + 0.5f, Math.Max(4f, segW - 1f), segH - 1f);
                Color activeFill = ResolveAccentAt(clampedVis, p);
                using (GraphicsPath sp = Theme.CreateRoundedPath(pr, Math.Min(segRad, pr.Height / 2f)))
                using (SolidBrush sb = new SolidBrush(activeFill))
                    g.FillPath(sb, sp);

                Color activeFg = Enabled ? p.AccentText : p.TextMuted;
                for (int i = 0; i < items.Length; i++)
                {
                    float sx = pad + i * segW;
                    RectangleF sr = new RectangleF(sx + 0.5f, pad + 0.5f, Math.Max(4f, segW - 1f), segH - 1f);
                    bool hovered = i == hoverIndex && Enabled;
                    float proximity = Math.Max(0f, Math.Min(1f, 1f - Math.Abs(clampedVis - i)));
                    Color baseFg = hovered ? p.TextPrimary : (Enabled ? p.TextSecondary : p.TextMuted);
                    Color fg = UiAnim.LerpColor(baseFg, activeFg, proximity);

                    Rectangle tr = new Rectangle((int)Math.Floor(sr.X), (int)Math.Floor(sr.Y), (int)Math.Ceiling(sr.Width), (int)Math.Ceiling(sr.Height));
                    TextRenderer.DrawText(g, items[i] ?? "", Font, tr, fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
                animClock.Stop();
            }
            base.Dispose(disposing);
        }
    }
}
