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

        static readonly Color DiscordColor = Color.FromArgb(56, 189, 248);  // Sky-400
        static readonly Color YouTubeColor = Color.FromArgb(34, 197, 94);   // Green-500
        static readonly Color LossColor = Color.FromArgb(239, 68, 68);      // Red-500

        public PingSparklineControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Height = 76;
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

            int padL = 12, padR = 12, padT = 24, padB = 10;
            int gw = Math.Max(20, Width - padL - padR);
            int gh = Math.Max(16, Height - padT - padB);

            // Заголовок и легенда
            string dcText = FormatLegend("Discord", discordHistory);
            string ytText = FormatLegend("YouTube", youtubeHistory);

            using (Font f = new Font("Segoe UI Semibold", 8.2f))
            {
                TextRenderer.DrawText(g, "История пинга (последние 30 замеров)", f, new Point(10, 5), p.TextSecondary);

                Size ytSize = TextRenderer.MeasureText(ytText, f);
                Size dcSize = TextRenderer.MeasureText(dcText, f);
                int ytX = Width - ytSize.Width - 10;
                int dcX = ytX - dcSize.Width - 18;

                using (SolidBrush bDc = new SolidBrush(DiscordColor))
                    g.FillEllipse(bDc, dcX - 10, 9, 7, 7);
                TextRenderer.DrawText(g, dcText, f, new Point(dcX, 5), p.TextPrimary);

                using (SolidBrush bYt = new SolidBrush(YouTubeColor))
                    g.FillEllipse(bYt, ytX - 10, 9, 7, 7);
                TextRenderer.DrawText(g, ytText, f, new Point(ytX, 5), p.TextPrimary);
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

            DrawSeries(g, youtubeHistory, YouTubeColor, padL, padT, gw, gh, maxVal);
            DrawSeries(g, discordHistory, DiscordColor, padL, padT, gw, gh, maxVal);
        }

        static void DrawSeries(Graphics g, List<long> data, Color color, int x0, int y0, int w, int h, long maxVal)
        {
            if (data.Count == 0) return;
            float step = data.Count > 1 ? (float)w / (MaxSamples - 1) : 0f;
            float startX = x0 + w - (data.Count - 1) * step;

            List<PointF> segment = new List<PointF>();
            using (Pen pen = new Pen(color, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (SolidBrush dotBrush = new SolidBrush(color))
            using (SolidBrush lossBrush = new SolidBrush(LossColor))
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

                // Последняя точка выделяется кружком
                long last = data[data.Count - 1];
                if (last >= 0)
                {
                    float px = startX + (data.Count - 1) * step;
                    float py = y0 + h - Math.Min(1f, (float)last / maxVal) * h;
                    g.FillEllipse(dotBrush, px - 3f, py - 3f, 6f, 6f);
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
