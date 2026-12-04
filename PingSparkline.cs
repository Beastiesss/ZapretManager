using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    /// <summary>
    /// Два раздельных живых графика пинга (Discord и YouTube) в стиле Диспетчера задач Windows:
    /// - ось Y от 0 мс внизу до авто-масштаба сверху;
    /// - старые точки плавно затухают (полупрозрачные слева -> яркие справа);
    /// - при наведении на любую точку показывается точная задержка в мс.
    /// </summary>
    public sealed class PingSparklineControl : Control
    {
        const int MaxSamples = 30;
        readonly List<long> discordHistory = new List<long>();
        readonly List<long> youtubeHistory = new List<long>();

        static readonly Color DiscordColor = Color.FromArgb(56, 189, 248);  // Sky-400 (#38BDF8)
        static readonly Color YouTubeColor = Color.FromArgb(249, 115, 22);  // Orange-500 (#F97316)
        static readonly Color LossColor = Color.FromArgb(239, 68, 68);      // Red-500

        Point mousePos = new Point(-1000, -1000);
        bool mouseInside;

        public PingSparklineControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Height = 114;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            MouseMove += delegate(object s, MouseEventArgs e)
            {
                mouseInside = true;
                mousePos = e.Location;
                Invalidate();
            };
            MouseLeave += delegate
            {
                mouseInside = false;
                mousePos = new Point(-1000, -1000);
                Invalidate();
            };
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

            Color parentBg = Parent != null ? Parent.BackColor : p.BgMain;
            using (SolidBrush clr = new SolidBrush(parentBg))
                g.FillRectangle(clr, ClientRectangle);

            int gap = 10;
            int cardW = Math.Max(120, (Width - gap) / 2);
            Rectangle leftCard = new Rectangle(0, 0, cardW, Height);
            Rectangle rightCard = new Rectangle(cardW + gap, 0, Math.Max(120, Width - cardW - gap), Height);

            DrawGraphCard(g, p, leftCard, "Discord", discordHistory, DiscordColor);
            DrawGraphCard(g, p, rightCard, "YouTube", youtubeHistory, YouTubeColor);
        }

        void DrawGraphCard(Graphics g, ThemePalette p, Rectangle card, string title, List<long> data, Color color)
        {
            // Фон и внешняя рамка карточки
            using (SolidBrush bg = new SolidBrush(p.BgCard))
                g.FillRectangle(bg, card);
            using (Pen border = new Pen(p.Border))
                g.DrawRectangle(border, card.X, card.Y, card.Width - 1, card.Height - 1);

            // Шапка карточки: название слева, текущее значение справа
            string legend = FormatCurrent(data);
            using (Font fHead = new Font("Segoe UI Semibold", 8.5f))
            using (Font fVal = new Font("Segoe UI Semibold", 8.2f))
            {
                using (SolidBrush dot = new SolidBrush(color))
                    g.FillEllipse(dot, card.X + 10, card.Y + 9, 7, 7);
                TextRenderer.DrawText(g, title, fHead, new Point(card.X + 21, card.Y + 5), color);

                Size valSz = TextRenderer.MeasureText(legend, fVal);
                Color valCol = (data.Count > 0 && data[data.Count - 1] < 0) ? LossColor : p.TextPrimary;
                TextRenderer.DrawText(g, legend, fVal, new Point(card.Right - valSz.Width - 8, card.Y + 5), valCol);
            }

            // Область графика в стиле Диспетчера задач
            Rectangle plot = new Rectangle(card.X + 10, card.Y + 25, Math.Max(40, card.Width - 20), Math.Max(26, card.Height - 35));

            // Сетка (вертикальные и горизонтальные линии)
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

            // Рамка графика в цвете серии (как в Диспетчере задач)
            using (Pen plotBorder = new Pen(Color.FromArgb(145, color), 1f))
                g.DrawRectangle(plotBorder, plot.X, plot.Y, plot.Width, plot.Height);

            if (data.Count == 0)
            {
                using (Font f = new Font("Segoe UI", 8.2f))
                    TextRenderer.DrawText(g, "Ожидание замера…", f, plot, p.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            // Шкала Y: 0 мс внизу, авто-максимум сверху
            long rawMax = 100;
            foreach (long v in data) if (v > rawMax) rawMax = v;
            long maxVal = NiceScaleMax(rawMax);

            using (Font fAxis = new Font("Segoe UI", 7.1f))
            {
                string maxText = maxVal + " мс";
                Size maxSz = TextRenderer.MeasureText(maxText, fAxis);
                TextRenderer.DrawText(g, maxText, fAxis, new Point(plot.Right - maxSz.Width - 2, plot.Top + 1), p.TextMuted);
                TextRenderer.DrawText(g, "0 мс", fAxis, new Point(plot.Left + 3, plot.Bottom - 12), p.TextMuted);
            }

            // Расчёт координат всех точек (справа налево, новые справа)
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

            // 1. Заливка под графиком и линия (разрывается на потерях)
            List<PointF> seg = new List<PointF>();
            using (Pen linePen = new Pen(color, 1.7f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                for (int i = 0; i < data.Count; i++)
                {
                    if (data[i] < 0)
                    {
                        FlushSegment(g, seg, linePen, color, plot.Bottom);
                    }
                    else
                    {
                        seg.Add(pts[i]);
                    }
                }
                FlushSegment(g, seg, linePen, color, plot.Bottom);
            }

            // 2. Точки замеров: старые (слева) — полупрозрачные, свежие (справа) — яркие
            int n = data.Count;
            for (int i = 0; i < n; i++)
            {
                float ageT = n > 1 ? (float)i / (n - 1) : 1f;
                int alpha = (int)(58 + 197 * ageT); // ~23% -> 100%
                float r = (i == n - 1) ? 3.2f : (2.1f + 0.7f * ageT);
                Color dotCol = data[i] < 0 ? Color.FromArgb(alpha, LossColor) : Color.FromArgb(alpha, color);
                using (SolidBrush br = new SolidBrush(dotCol))
                    g.FillEllipse(br, pts[i].X - r, pts[i].Y - r, r * 2f, r * 2f);
            }

            // 3. Наведение мыши: находим ближайшую точку и показываем точные цифры пинга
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

                    // Вертикальная направляющая
                    using (Pen guide = new Pen(Color.FromArgb(115, hc), 1f) { DashStyle = DashStyle.Dash })
                        g.DrawLine(guide, hp.X, plot.Top, hp.X, plot.Bottom);

                    // Выделенная точка
                    using (SolidBrush outer = new SolidBrush(hc))
                        g.FillEllipse(outer, hp.X - 4.5f, hp.Y - 4.5f, 9f, 9f);
                    using (SolidBrush inner = new SolidBrush(p.BgCard))
                        g.FillEllipse(inner, hp.X - 2f, hp.Y - 2f, 4f, 4f);

                    // Плашка с точным значением мс
                    string tip = hv >= 0 ? (hv + " мс") : "нет ответа";
                    using (Font ft = new Font("Segoe UI Semibold", 8f))
                    {
                        Size ts = TextRenderer.MeasureText(tip, ft);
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
                        TextRenderer.DrawText(g, tip, ft, pill, hc,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                }
            }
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
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(34, color)))
                        g.FillPath(fill, area);
                }
                g.DrawLines(pen, seg.ToArray());
            }
            seg.Clear();
        }

        static string FormatCurrent(List<long> data)
        {
            if (data.Count == 0) return "—";
            int lost = 0;
            foreach (long v in data) if (v < 0) lost++;
            int lossPct = (lost * 100) / data.Count;
            long last = data[data.Count - 1];
            string cur = last >= 0 ? last + " мс" : "нет";
            return lossPct > 0
                ? string.Format("{0} (потери {1}%)", cur, lossPct)
                : cur;
        }
    }
}
