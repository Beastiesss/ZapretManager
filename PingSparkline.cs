using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    /// <summary>
    /// Компактный живой мини-график пинга (Sparkline) за последние 30 замеров
    /// для Discord и YouTube с отображением потерь и автоматическим масштабированием.
    /// </summary>
    public sealed class PingSparklineControl : Control
    {
        const int MaxSamples = 30;
        readonly List<long> discordHistory = new List<long>();
        readonly List<long> youtubeHistory = new List<long>();

        static readonly Color DiscordColor = Color.FromArgb(56, 189, 248);  // Sky-400 (#38BDF8)
        static readonly Color YouTubeColor = Color.FromArgb(249, 115, 22);  // Orange-500 (#F97316)
        static readonly Color LossColor = Color.FromArgb(239, 68, 68);      // Red-500

        public PingSparklineControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Height = 96;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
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

            using (SolidBrush bg = new SolidBrush(p.BgCard))
                g.FillRectangle(bg, ClientRectangle);
            using (Pen border = new Pen(p.Border))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            int padL = 16, padR = 16, padT = 28, padB = 16;
            int gw = Math.Max(20, Width - padL - padR);
            int gh = Math.Max(16, Height - padT - padB);

            // Заголовок и легенда
            string dcText = FormatLegend("Discord", discordHistory);
            string ytText = FormatLegend("YouTube", youtubeHistory);

            using (Font f = new Font("Segoe UI Semibold", 8.2f))
            {
                TextRenderer.DrawText(g, "История пинга", f, new Point(10, 5), p.TextSecondary);

                Size ytSize = TextRenderer.MeasureText(ytText, f);
                Size dcSize = TextRenderer.MeasureText(dcText, f);
                int ytX = Width - ytSize.Width - 10;
                int dcX = ytX - dcSize.Width - 18;

                using (SolidBrush bDc = new SolidBrush(DiscordColor))
                    g.FillEllipse(bDc, dcX - 10, 9, 7, 7);
                TextRenderer.DrawText(g, dcText, f, new Point(dcX, 5), DiscordColor);

                using (SolidBrush bYt = new SolidBrush(YouTubeColor))
                    g.FillEllipse(bYt, ytX - 10, 9, 7, 7);
                TextRenderer.DrawText(g, ytText, f, new Point(ytX, 5), YouTubeColor);
            }

            // Тонкие горизонтальные направляющие
            using (Pen gridPen = new Pen(Color.FromArgb(45, p.Border)) { DashStyle = DashStyle.Dot })
            {
                g.DrawLine(gridPen, padL, padT, padL + gw, padT);
                g.DrawLine(gridPen, padL, padT + gh / 2, padL + gw, padT + gh / 2);
                g.DrawLine(gridPen, padL, padT + gh, padL + gw, padT + gh);
            }

            if (discordHistory.Count == 0 && youtubeHistory.Count == 0)
            {
                using (Font f = new Font("Segoe UI", 8.4f))
                    TextRenderer.DrawText(g, "График заполнится после первой проверки пинга…", f,
                        new Rectangle(padL, padT, gw, gh), p.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            long maxVal = 120;
            foreach (long v in discordHistory) if (v > maxVal) maxVal = v;
            foreach (long v in youtubeHistory) if (v > maxVal) maxVal = v;
            maxVal = (long)(maxVal * 1.15);

            DrawSeries(g, youtubeHistory, YouTubeColor, padL, padT, gw, gh, maxVal, labelAbove: false);
            DrawSeries(g, discordHistory, DiscordColor, padL, padT, gw, gh, maxVal, labelAbove: true);
        }

        static void DrawSeries(Graphics g, List<long> data, Color color, int x0, int y0, int w, int h, long maxVal, bool labelAbove)
        {
            if (data.Count == 0) return;
            float step = data.Count > 1 ? (float)w / (MaxSamples - 1) : 0f;
            float startX = x0 + w - (data.Count - 1) * step;

            List<PointF> segment = new List<PointF>();
            using (Pen pen = new Pen(color, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (SolidBrush dotBrush = new SolidBrush(color))
            using (SolidBrush lossBrush = new SolidBrush(LossColor))
            using (Font valFont = new Font("Segoe UI", 7.2f))
            {
                for (int i = 0; i < data.Count; i++)
                {
                    float px = startX + i * step;
                    long val = data[i];
                    if (val < 0)
                    {
                        FlushSegment(g, segment, pen, color, y0 + h);
                        g.FillEllipse(lossBrush, px - 2.5f, y0 + h - 4f, 5f, 5f);
                    }
                    else
                    {
                        float ratio = Math.Min(1f, (float)val / maxVal);
                        float py = y0 + h - ratio * h;
                        segment.Add(new PointF(px, py));
                    }
                }
                FlushSegment(g, segment, pen, color, y0 + h);

                // Точки и подписи (мс) для каждого замера
                for (int i = 0; i < data.Count; i++)
                {
                    long val = data[i];
                    if (val < 0) continue;
                    float px = startX + i * step;
                    float py = y0 + h - Math.Min(1f, (float)val / maxVal) * h;

                    float r = (i == data.Count - 1) ? 3.2f : 2.5f;
                    g.FillEllipse(dotBrush, px - r, py - r, r * 2f, r * 2f);

                    string txt = (step >= 32f || i == data.Count - 1) ? (val + " мс") : val.ToString();
                    int lx = (int)Math.Round(px - 22f);
                    int ly = labelAbove
                        ? (int)Math.Round(Math.Max(y0 - 9f, py - 15f))
                        : (int)Math.Round(Math.Min(y0 + h - 2f, py + 4f));
                    TextRenderer.DrawText(g, txt, valFont, new Rectangle(lx, ly, 44, 13), color,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                }
            }
        }

        static void FlushSegment(Graphics g, List<PointF> seg, Pen pen, Color color, float bottomY)
        {
            if (seg.Count >= 2)
            {
                using (GraphicsPath area = new GraphicsPath())
                {
                    area.AddLines(seg.ToArray());
                    area.AddLine(seg[seg.Count - 1].X, seg[seg.Count - 1].Y, seg[seg.Count - 1].X, bottomY);
                    area.AddLine(seg[seg.Count - 1].X, bottomY, seg[0].X, bottomY);
                    area.CloseFigure();
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(24, color)))
                        g.FillPath(fill, area);
                }
                g.DrawLines(pen, seg.ToArray());
            }
            else if (seg.Count == 1)
            {
                using (SolidBrush b = new SolidBrush(color))
                    g.FillEllipse(b, seg[0].X - 2.5f, seg[0].Y - 2.5f, 5f, 5f);
            }
            seg.Clear();
        }

        static string FormatLegend(string name, List<long> data)
        {
            if (data.Count == 0) return name + ": —";
            int lost = 0;
            foreach (long v in data) if (v < 0) lost++;
            int lossPct = (lost * 100) / data.Count;
            long last = data[data.Count - 1];
            string cur = last >= 0 ? last + " мс" : "нет";
            return lossPct > 0
                ? string.Format("{0}: {1} (потери {2}%)", name, cur, lossPct)
                : string.Format("{0}: {1}", name, cur);
        }
    }
}
