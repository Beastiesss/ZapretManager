using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class ToggleSwitch : Control
    {
        const double AnimDurationMs = 150.0;

        bool isChecked;
        bool hovered;
        string labelText = "";
        float visualPos;
        float animStartPos;
        long animStartMs;
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch clock = new Stopwatch();

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                float target = value ? 1f : 0f;
                if (IsHandleCreated && Visible)
                {
                    animStartPos = visualPos;
                    animStartMs = clock.ElapsedMilliseconds;
                    if (!animTimer.Enabled) animTimer.Start();
                }
                else
                {
                    visualPos = target;
                    animTimer.Stop();
                    Invalidate();
                }
                EventHandler handler = CheckedChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public bool OnMainSurface { get; set; }
        public Color? CustomBackground { get; set; }
        public bool SwitchOnlyHitbox { get; set; }

        Rectangle GetTrackRect()
        {
            int trackW = Theme.Scale(this, 36);
            int trackH = Theme.Scale(this, 20);
            int trackX = Theme.Scale(this, 2);
            int trackY = (ClientSize.Height - trackH) / 2;
            return new Rectangle(trackX, trackY, trackW, trackH);
        }

        public new string Text
        {
            get { return labelText; }
            set { labelText = value ?? ""; Invalidate(); }
        }

        public ToggleSwitch()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            TabStop = true;
            BackColor = Theme.Current.BgCard;
            Font = new Font("Segoe UI", 9.0f);
            SetStyle(ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);

            clock.Start();
            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate
            {
                double elapsed = Math.Max(0, clock.ElapsedMilliseconds - animStartMs);
                double t = Math.Min(1.0, elapsed / AnimDurationMs);
                double inv = 1.0 - t;
                double ease = 1.0 - inv * inv * inv;
                float target = isChecked ? 1f : 0f;
                visualPos = animStartPos + (target - animStartPos) * (float)ease;
                Invalidate();
                if (t >= 1.0)
                {
                    visualPos = target;
                    animTimer.Stop();
                }
            };

            MouseEnter += delegate
            {
                bool hov = !SwitchOnlyHitbox || GetTrackRect().Contains(PointToClient(Control.MousePosition));
                hovered = hov;
                Cursor = hov ? Cursors.Hand : Cursors.Default;
                Invalidate();
            };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!SwitchOnlyHitbox) return;
                bool hov = GetTrackRect().Contains(e.Location);
                if (hov != hovered)
                {
                    hovered = hov;
                    Cursor = hov ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            };
            MouseLeave += delegate { hovered = false; Cursor = SwitchOnlyHitbox ? Cursors.Default : Cursors.Hand; Invalidate(); };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (SwitchOnlyHitbox && !GetTrackRect().Contains(e.Location))
                        return;
                    Focus();
                    Checked = !Checked;
                }
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    Checked = !Checked;
                }
            };
        }

        public void RefreshTheme()
        {
            ThemePalette p = Theme.Current;
            BackColor = CustomBackground ?? (OnMainSurface ? p.BgMain : p.BgCard);
            Invalidate();
        }

        static Color BlendColor(Color from, Color to, double t)
        {
            double c = Math.Max(0.0, Math.Min(1.0, t));
            int r = (int)Math.Round(from.R + (to.R - from.R) * c);
            int g = (int)Math.Round(from.G + (to.G - from.G) * c);
            int b = (int)Math.Round(from.B + (to.B - from.B) * c);
            return Color.FromArgb(r, g, b);
        }

        static GraphicsPath CapsulePath(float x, float y, float w, float h)
        {
            GraphicsPath gp = new GraphicsPath();
            float r = h;
            gp.AddArc(x, y, r, r, 90, 180);
            gp.AddArc(x + w - r, y, r, r, 270, 180);
            gp.CloseFigure();
            return gp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (hovered)
            {
                Point local = PointToClient(Control.MousePosition);
                bool inside = SwitchOnlyHitbox ? GetTrackRect().Contains(local) : ClientRectangle.Contains(local);
                if (!inside) hovered = false;
            }
            Color bgCol = CustomBackground ?? (OnMainSurface ? p.BgMain : (Parent != null ? Theme.ResolveParentBg(this, p.BgCard) : p.BgCard));
            g.Clear(bgCol);

            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 8 || h <= 8) return;

            int trackW = Theme.Scale(this, 36);
            int trackH = Theme.Scale(this, 20);
            int trackX = Theme.Scale(this, 2);
            int trackY = (h - trackH) / 2;

            Color offTrack = hovered ? p.BgHover : p.BgInput;
            Color onTrack = hovered ? p.AccentHover : p.Accent;
            Color trackCol = BlendColor(offTrack, onTrack, visualPos);
            Color offBorder = hovered ? p.Accent : p.Border;
            Color onBorder = hovered ? p.AccentHover : p.Accent;
            Color borderCol = BlendColor(offBorder, onBorder, visualPos);

            using (GraphicsPath tp = CapsulePath(trackX, trackY, trackW, trackH))
            {
                using (SolidBrush tb = new SolidBrush(trackCol))
                    g.FillPath(tb, tp);
                using (Pen pen = new Pen(borderCol, 1f))
                    g.DrawPath(pen, tp);
            }

            int pad = Math.Max(2, Theme.Scale(this, 3));
            int knobD = Math.Max(8, trackH - pad * 2);
            float minX = trackX + pad;
            float maxX = trackX + trackW - knobD - pad;
            float kx = minX + (maxX - minX) * visualPos;
            float ky = trackY + (trackH - knobD) / 2f;
            Color knobOff = hovered ? p.TextPrimary : p.TextSecondary;
            Color knobCol = BlendColor(knobOff, Color.White, visualPos);

            using (SolidBrush kb = new SolidBrush(knobCol))
                g.FillEllipse(kb, kx, ky, knobD, knobD);

            if (!string.IsNullOrEmpty(labelText))
            {
                int textX = trackX + trackW + Theme.Scale(this, 10);
                Rectangle tr = new Rectangle(textX, 0, Math.Max(0, w - textX), h);
                Color fg = Enabled ? (hovered ? p.TextPrimary : (isChecked ? p.TextPrimary : p.TextSecondary)) : p.TextMuted;
                TextRenderer.DrawText(g, labelText, Font, tr, fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
