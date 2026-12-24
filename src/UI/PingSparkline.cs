using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class PingSparklineControl : Control
    {
        const int MaxSamples = 30;
        readonly List<long> discordHistory = new List<long>();
        readonly List<long> youtubeHistory = new List<long>();

        static readonly Color DiscordColor = Color.FromArgb(110, 123, 255);
        static readonly Color YouTubeColor = Color.FromArgb(255, 0, 51);
        static readonly Color LossColor = Color.FromArgb(239, 68, 68);
        static readonly Font HeadFont = new Font("Segoe UI Semibold", 8.5f);
        static readonly Font ValFont = new Font("Segoe UI Semibold", 8.2f);
        static readonly Font WaitFont = new Font("Segoe UI", 8.2f);
        static readonly Font AxisFont = new Font("Segoe UI", 7.1f);
        static readonly Font TipFont = new Font("Segoe UI Semibold", 8f);
        static readonly Font ResetIconFont = new Font("Segoe UI Semibold", 8.6f);

        readonly ToolTip tip;
        Point mousePos = new Point(-1000, -1000);
        bool mouseInside;
        Rectangle resetLeftRect;
        Rectangle resetRightRect;
        int hoveredReset;
        string discordPingOverride;
        bool discordLossOverride;
        string youtubePingOverride;
        bool youtubeLossOverride;

        public void ResetHistory()
        {
            discordHistory.Clear();
            youtubeHistory.Clear();
            discordPingOverride = null;
            youtubePingOverride = null;
            discordLossOverride = false;
            youtubeLossOverride = false;
            hoveredReset = 0;
            Invalidate();
        }

        public void SetAnimatedHeaderText(string discordText, bool discordLoss, string youtubeText, bool youtubeLoss)
        {
            if (discordPingOverride == discordText
                && discordLossOverride == discordLoss
                && youtubePingOverride == youtubeText
                && youtubeLossOverride == youtubeLoss)
                return;
            discordPingOverride = discordText;
            discordLossOverride = discordLoss;
            youtubePingOverride = youtubeText;
            youtubeLossOverride = youtubeLoss;
            Invalidate();
        }

        public PingSparklineControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Height = 114;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            tip = new ToolTip { InitialDelay = 220, ReshowDelay = 80, AutoPopDelay = 3500 };

            MouseMove += delegate(object s, MouseEventArgs e)
            {
                mouseInside = true;
                mousePos = e.Location;
                int hr = 0;
                if ((discordHistory.Count > 0 || youtubeHistory.Count > 0))
                {
                    if (!resetLeftRect.IsEmpty && resetLeftRect.Contains(e.Location)) hr = 1;
                    else if (!resetRightRect.IsEmpty && resetRightRect.Contains(e.Location)) hr = 2;
                }
                if (hr != hoveredReset)
                {
                    hoveredReset = hr;
                    Cursor = hr > 0 ? Cursors.Hand : Cursors.Default;
                    tip.SetToolTip(this, hr > 0 ? "Сбросить историю графика" : "");
                }
                Invalidate();
            };
            MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                if ((discordHistory.Count > 0 || youtubeHistory.Count > 0)
                    && ((!resetLeftRect.IsEmpty && resetLeftRect.Contains(e.Location))
                     || (!resetRightRect.IsEmpty && resetRightRect.Contains(e.Location))))
                {
                    ResetHistory();
                }
            };
            MouseLeave += delegate
            {
                mouseInside = false;
                hoveredReset = 0;
                Cursor = Cursors.Default;
                mousePos = new Point(-1000, -1000);
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tip != null) tip.Dispose();
            base.Dispose(disposing);
        }

        public void AddSample(long discordMs, bool discordOk, long youtubeMs, bool youtubeOk)
        {
            discordHistory.Add(discordOk && discordMs >= 0 ? discordMs : -1);
            youtubeHistory.Add(youtubeOk && youtubeMs >= 0 ? youtubeMs : -1);
            while (discordHistory.Count > MaxSamples) discordHistory.RemoveAt(0);
            while (youtubeHistory.Count > MaxSamples) youtubeHistory.RemoveAt(0);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            ThemePalette p = Theme.Current;

            using (SolidBrush clr = new SolidBrush(p.BgMain))
                g.FillRectangle(clr, ClientRectangle);

            int gap = 10;
            int cardW = Math.Max(120, (Width - gap) / 2);
            Rectangle leftCard = new Rectangle(0, 0, cardW, Height);
            Rectangle rightCard = new Rectangle(cardW + gap, 0, Math.Max(120, Width - cardW - gap), Height);

            resetLeftRect = DrawGraphCard(g, p, leftCard, "Discord", discordHistory, DiscordColor, discordPingOverride, discordLossOverride, hoveredReset == 1);
            resetRightRect = DrawGraphCard(g, p, rightCard, "YouTube", youtubeHistory, YouTubeColor, youtubePingOverride, youtubeLossOverride, hoveredReset == 2);
        }

        Rectangle DrawGraphCard(Graphics g, ThemePalette p, Rectangle card, string title, List<long> data, Color color, string overrideText, bool overrideLoss, bool resetHov)
        {
            using (SolidBrush bg = new SolidBrush(p.BgCard))
                g.FillRectangle(bg, card);
            using (Pen border = new Pen(p.Border))
                g.DrawRectangle(border, card.X, card.Y, card.Width - 1, card.Height - 1);

            string legend = FormatCurrent(data, overrideText);
            using (SolidBrush dot = new SolidBrush(color))
                g.FillEllipse(dot, card.X + 10, card.Y + 9, 7, 7);
            TextRenderer.DrawText(g, title, HeadFont, new Point(card.X + 21, card.Y + 5), color);

            Rectangle rBtn = Rectangle.Empty;
            int rightReserve = 8;
            if (discordHistory.Count > 0 || youtubeHistory.Count > 0)
            {
                rBtn = new Rectangle(card.Right - 25, card.Y + 4, 18, 18);
                if (resetHov)
                {
                    using (GraphicsPath rp = Theme.CreateRoundedPath(rBtn, 4f))
                    using (SolidBrush rb = new SolidBrush(p.BgHover))
                        g.FillPath(rb, rp);
                }
                TextRenderer.DrawText(g, "↺", ResetIconFont, rBtn, resetHov ? p.Accent : p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                rightReserve = 28;
            }

            Size valSz = TextRenderer.MeasureText(legend, ValFont);
            bool isLoss = !string.IsNullOrEmpty(overrideText) ? overrideLoss : (data.Count > 0 && data[data.Count - 1] < 0);
            Color valCol = isLoss ? LossColor : p.TextPrimary;
            TextRenderer.DrawText(g, legend, ValFont, new Point(card.Right - valSz.Width - rightReserve, card.Y + 5), valCol);

            Rectangle plot = new Rectangle(card.X + 10, card.Y + 25, Math.Max(40, card.Width - 20), Math.Max(26, card.Height - 35));

            using (Pen gridPen = new Pen(Color.FromArgb(p.IsDark ? 34 : 44, color), 1f))
            {
                int rows = 4;
                for (int r = 1; r < rows; r++)
                {
                    int gy = plot.Top + (plot.Height * r) / rows;
                    g.DrawLine(gridPen, plot.Left, gy, plot.Right, gy);
                }
                int cols = 8;
                for (int c = 1; c < cols; c++)
                {
                    int gx = plot.Left + (plot.Width * c) / cols;
                    g.DrawLine(gridPen, gx, plot.Top, gx, plot.Bottom);
                }
            }

            using (Pen plotBorder = new Pen(Color.FromArgb(145, color), 1f))
                g.DrawRectangle(plotBorder, plot.X, plot.Y, plot.Width, plot.Height);

            if (data.Count == 0)
            {
                TextRenderer.DrawText(g, "Ожидание замера…", WaitFont, plot, p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return rBtn;
            }

            long rawMax = 100;
            foreach (long v in data) if (v > rawMax) rawMax = v;
            long maxVal = NiceScaleMax(rawMax);

            string maxText = maxVal + " мс";
            Size maxSz = TextRenderer.MeasureText(maxText, AxisFont);
            TextRenderer.DrawText(g, maxText, AxisFont, new Point(plot.Right - maxSz.Width - 2, plot.Top + 1), p.TextMuted);
            TextRenderer.DrawText(g, "0 мс", AxisFont, new Point(plot.Left + 3, plot.Bottom - 12), p.TextMuted);

            float step = (float)plot.Width / (MaxSamples - 1);
            float startX = plot.Right - (data.Count - 1) * step;

            PointF[] pts = new PointF[data.Count];
            for (int i = 0; i < data.Count; i++)
            {
                float px = startX + i * step;
                long val = data[i];
                float py = val < 0
                    ? plot.Bottom - 2f
                    : plot.Bottom - Math.Min(1f, (float)val / maxVal) * plot.Height;
                pts[i] = new PointF(px, py);
            }

            if (pts.Length >= 2)
            {
                using (Pen linePen = new Pen(color, 1.7f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (GraphicsPath area = new GraphicsPath())
                {
                    area.AddLines(pts);
                    area.AddLine(pts[pts.Length - 1].X, pts[pts.Length - 1].Y, pts[pts.Length - 1].X, plot.Bottom);
                    area.AddLine(pts[pts.Length - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                    area.CloseFigure();
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(34, color)))
                        g.FillPath(fill, area);
                    g.DrawLines(linePen, pts);
                }
            }

            int n = data.Count;
            for (int i = 0; i < n; i++)
            {
                float ageT = n > 1 ? (float)i / (n - 1) : 1f;
                int alpha = (int)(58 + 197 * ageT);
                float r = (i == n - 1) ? 3.2f : (2.1f + 0.7f * ageT);
                Color dotCol = data[i] < 0 ? Color.FromArgb(alpha, LossColor) : Color.FromArgb(alpha, color);
                using (SolidBrush br = new SolidBrush(dotCol))
                    g.FillEllipse(br, pts[i].X - r, pts[i].Y - r, r * 2f, r * 2f);
            }

            if (mouseInside && plot.Contains(mousePos))
            {
                int bestIdx = -1;
                float bestDx = 18f;
                for (int i = 0; i < n; i++)
                {
                    float dx = Math.Abs(pts[i].X - mousePos.X);
                    if (dx < bestDx)
                    {
                        bestDx = dx;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    PointF hp = pts[bestIdx];
                    long hv = data[bestIdx];
                    Color hc = hv < 0 ? LossColor : color;

                    using (Pen guide = new Pen(Color.FromArgb(115, hc), 1f) { DashStyle = DashStyle.Dash })
                        g.DrawLine(guide, hp.X, plot.Top, hp.X, plot.Bottom);

                    using (SolidBrush outer = new SolidBrush(hc))
                        g.FillEllipse(outer, hp.X - 4.5f, hp.Y - 4.5f, 9f, 9f);
                    using (SolidBrush inner = new SolidBrush(p.BgCard))
                        g.FillEllipse(inner, hp.X - 2f, hp.Y - 2f, 4f, 4f);

                    string tip = hv >= 0 ? (hv + " мс") : "нет ответа";
                    Size ts = TextRenderer.MeasureText(tip, TipFont);
                    int bw = ts.Width + 10;
                    int bh = ts.Height + 4;
                    int bx = (int)Math.Round(hp.X - bw / 2f);
                    int by = (int)Math.Round(hp.Y - bh - 7f);
                    if (bx < plot.Left + 2) bx = plot.Left + 2;
                    if (bx + bw > plot.Right - 2) bx = plot.Right - bw - 2;
                    if (by < plot.Top + 2) by = Math.Min(plot.Bottom - bh - 2, (int)Math.Round(hp.Y + 8f));

                    Rectangle pill = new Rectangle(bx, by, bw, bh);
                    using (SolidBrush pb = new SolidBrush(p.IsDark ? Color.FromArgb(238, 22, 26, 36) : Color.FromArgb(245, 255, 255, 255)))
                        g.FillRectangle(pb, pill);
                    using (Pen pp = new Pen(hc, 1f))
                        g.DrawRectangle(pp, pill.X, pill.Y, pill.Width - 1, pill.Height - 1);
                    TextRenderer.DrawText(g, tip, TipFont, pill, hc,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
            return rBtn;
        }

        static long NiceScaleMax(long rawMax)
        {
            long target = (long)(rawMax * 1.18);
            if (target <= 100) return 100;
            if (target <= 200) return 200;
            if (target <= 300) return 300;
            if (target <= 500) return 500;
            if (target <= 800) return 800;
            if (target <= 1000) return 1000;
            return ((target + 499) / 500) * 500;
        }

        static string FormatCurrent(List<long> data, string overrideText)
        {
            if (data.Count == 0) return !string.IsNullOrEmpty(overrideText) ? overrideText : "—";
            int lost = 0;
            foreach (long v in data) if (v < 0) lost++;
            int lossPct = (lost * 100) / data.Count;
            long last = data[data.Count - 1];
            string cur = !string.IsNullOrEmpty(overrideText)
                ? overrideText
                : (last >= 0 ? last + " мс" : "нет");
            return (lossPct > 0 && cur != "—")
                ? string.Format("{0} (потери {1}%)", cur, lossPct)
                : cur;
        }
    }
}
