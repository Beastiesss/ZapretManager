using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ZapretManager
{
    /// <summary>
    /// Воспроизведение встроенных MP3-звуков (pat_pat.mp3, pop_bubble.mp3, cat_boom.mp3)
    /// через нативный WinMM MCI без внешних библиотек.
    /// </summary>
    static class CatSoundPlayer
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendStringW(string command, StringBuilder buffer, int bufferSize, IntPtr hwndCallback);

        sealed class SoundChannel
        {
            public readonly string ResourceSuffix;
            public readonly string Prefix;
            public readonly int PoolSize;
            public readonly int Volume; // 0..1000
            public string ExtractedPath;
            public int Slot;

            public SoundChannel(string resourceSuffix, string prefix, int poolSize, int volume = 1000)
            {
                ResourceSuffix = resourceSuffix;
                Prefix = prefix;
                PoolSize = poolSize;
                Volume = volume;
            }
        }

        static readonly object sync = new object();
        static readonly SoundChannel chPat = new SoundChannel("pat_pat.mp3", "zm_pat_", 3, 55);
        static readonly SoundChannel chPop = new SoundChannel("pop_bubble.mp3", "zm_pop_", 3, 28);
        static readonly SoundChannel chSad = new SoundChannel("cat_sad.mp3", "zm_sad_", 2, 55);
        static readonly SoundChannel chBoom = new SoundChannel("cat_boom.mp3", "zm_boom_", 2, 60);

        static void EnsureExtracted(SoundChannel ch)
        {
            if (!string.IsNullOrEmpty(ch.ExtractedPath) && File.Exists(ch.ExtractedPath)) return;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                string resName = null;
                foreach (string n in asm.GetManifestResourceNames())
                {
                    if (n.EndsWith(ch.ResourceSuffix, StringComparison.OrdinalIgnoreCase))
                    {
                        resName = n;
                        break;
                    }
                }
                if (resName == null) return;

                string path = Path.Combine(Path.GetTempPath(), "zm_" + ch.ResourceSuffix);
                using (Stream s = asm.GetManifestResourceStream(resName))
                {
                    if (s == null) return;
                    using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                        s.CopyTo(fs);
                }
                ch.ExtractedPath = path;
            }
            catch { }
        }

        static void PlayChannel(SoundChannel ch)
        {
            lock (sync)
            {
                EnsureExtracted(ch);
                if (string.IsNullOrEmpty(ch.ExtractedPath) || !File.Exists(ch.ExtractedPath)) return;
                try
                {
                    string alias = ch.Prefix + (ch.Slot++ % ch.PoolSize);
                    mciSendStringW("close " + alias, null, 0, IntPtr.Zero);
                    mciSendStringW("open \"" + ch.ExtractedPath + "\" type mpegvideo alias " + alias, null, 0, IntPtr.Zero);
                    if (ch.Volume < 1000)
                        mciSendStringW("setaudio " + alias + " volume to " + ch.Volume, null, 0, IntPtr.Zero);
                    mciSendStringW("play " + alias + " from 0", null, 0, IntPtr.Zero);
                }
                catch { }
            }
        }

        public static void PlayPat() { PlayChannel(chPat); }
        public static void PlayBubblePop() { PlayChannel(chPop); }
        public static void PlaySad() { PlayChannel(chSad); }
        public static void PlayBoom() { PlayChannel(chBoom); }

        public static void Shutdown()
        {
            lock (sync)
            {
                foreach (SoundChannel ch in new[] { chPat, chPop, chSad, chBoom })
                {
                    for (int i = 0; i < ch.PoolSize; i++)
                    {
                        try { mciSendStringW("close " + ch.Prefix + i, null, 0, IntPtr.Zero); } catch { }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Небольшая кнопка с милой кошачьей лапкой во вкладке «О программе».
    /// После 3 нажатий открывает пасхальную коробочку рядом в карточке.
    /// </summary>
    public sealed class CatPawButton : Control
    {
        readonly System.Windows.Forms.Timer animTimer;
        int pokeCount;
        float bounceAmp;
        float bouncePhase;
        bool hovered;
        bool banished;

        public event Action PawActivated;
        public bool IsBanished { get { return banished; } }

        public CatPawButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(34, 30);
            Cursor = Cursors.Hand;
            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate
            {
                if (bounceAmp > 0.01f)
                {
                    bouncePhase += 0.9f;
                    bounceAmp *= 0.80f;
                    if (bounceAmp < 0.01f) bounceAmp = 0f;
                    Invalidate();
                }
                else
                {
                    animTimer.Stop();
                }
            };
        }

        public void MarkBanished()
        {
            banished = true;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            bounceAmp = 1f;
            bouncePhase = 0f;
            if (!animTimer.Enabled) animTimer.Start();

            if (banished)
            {
                Invalidate();
                return;
            }

            pokeCount++;
            if (pokeCount == 3)
                CatSoundPlayer.PlayPat();
            if (pokeCount >= 3)
            {
                Action h = PawActivated;
                if (h != null) h();
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (hovered && !banished)
            {
                using (GraphicsPath bg = CatBoxControl.CreateRoundedRectPath(1f, 1f, Width - 2f, Height - 2f, 8f))
                using (SolidBrush br = new SolidBrush(Color.FromArgb(p.IsDark ? 36 : 24, p.Accent)))
                using (Pen pen = new Pen(Color.FromArgb(95, p.Accent), 1f))
                {
                    g.FillPath(br, bg);
                    g.DrawPath(pen, bg);
                }
            }

            float scaleKick = 1f - (float)Math.Abs(Math.Sin(bouncePhase)) * 0.16f * bounceAmp;
            GraphicsState st = g.Save();
            g.TranslateTransform(Width / 2f, Height / 2f + 1f);
            g.ScaleTransform(scaleKick, scaleKick);

            int alpha = banished ? 95 : 255;
            Color pawCol = Color.FromArgb(alpha, (hovered && !banished) ? p.Accent : p.TextSecondary);
            Color padPink = Color.FromArgb(banished ? 60 : (hovered || pokeCount > 0 ? 210 : 120), 244, 114, 182);

            using (SolidBrush bMain = new SolidBrush(pawCol))
            using (SolidBrush bPink = new SolidBrush(padPink))
            {
                // 4 пальчика-подушечки дугой сверху
                DrawTiltedEllipse(g, bMain, -7.2f, -4.6f, 4.0f, 5.2f, -24f);
                DrawTiltedEllipse(g, bMain, -2.5f, -7.2f, 4.1f, 5.5f, -8f);
                DrawTiltedEllipse(g, bMain, 2.5f, -7.2f, 4.1f, 5.5f, 8f);
                DrawTiltedEllipse(g, bMain, 7.2f, -4.6f, 4.0f, 5.2f, 24f);

                // Основная мягкая ладошка
                using (GraphicsPath palm = new GraphicsPath())
                {
                    palm.AddEllipse(-6.6f, -1.6f, 13.2f, 9.8f);
                    palm.AddEllipse(-4.6f, -3.2f, 9.2f, 7.0f);
                    g.FillPath(bMain, palm);
                }

                // Нежно-розовые подушечки (при наведении или нажатиях)
                if (!banished && (hovered || pokeCount > 0))
                {
                    g.FillEllipse(bPink, -3.8f, -0.2f, 7.6f, 5.6f);
                    DrawTiltedEllipse(g, bPink, -7.2f, -4.4f, 2.1f, 2.8f, -24f);
                    DrawTiltedEllipse(g, bPink, -2.5f, -7.0f, 2.1f, 3.0f, -8f);
                    DrawTiltedEllipse(g, bPink, 2.5f, -7.0f, 2.1f, 3.0f, 8f);
                    DrawTiltedEllipse(g, bPink, 7.2f, -4.4f, 2.1f, 2.8f, 24f);
                }
            }

            g.Restore(st);
        }

        static void DrawTiltedEllipse(Graphics g, Brush br, float cx, float cy, float w, float h, float angle)
        {
            GraphicsState s = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(angle);
            g.FillEllipse(br, -w / 2f, -h / 2f, w, h);
            g.Restore(s);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Уютная пасхальная коробочка во вкладке «О программе» (появляется после кликов по лапке).
    /// В любой теме после серии кликов приоткрывает ушки/глазки, затем выпускает котика.
    /// При перетаскивании котика за шкирку подсвечивается как зона возврата.
    /// </summary>
    public sealed class CatBoxControl : Control
    {
        readonly Random rng = new Random();
        readonly System.Windows.Forms.Timer animTimer;
        int clicks;
        int threshold;
        float shakeAmp;
        float shakePhase;
        float lidOpen;
        float lidTarget;
        bool hovered;
        bool dropHighlight;
        bool banished;

        public bool IsOpen { get; private set; }
        public event Action BoxOpened;

        public bool DropHighlight
        {
            get { return dropHighlight; }
            set
            {
                if (dropHighlight == value) return;
                dropHighlight = value;
                Invalidate();
            }
        }

        public CatBoxControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(176, 114);
            Visible = false;
            Cursor = Cursors.Hand;
            threshold = rng.Next(12, 22);

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnim(); };
        }

        public void RevealBox()
        {
            if (banished) return;
            Visible = true;
            shakeAmp = 1f;
            shakePhase = 0f;
            if (!animTimer.Enabled) animTimer.Start();
            Invalidate();
        }

        public void BanishBox()
        {
            banished = true;
            IsOpen = false;
            dropHighlight = false;
            clicks = 0;
            lidTarget = 0f;
            Cursor = Cursors.Default;
            if (!animTimer.Enabled) animTimer.Start();
            Invalidate();
        }

        static Color ToGray(Color c)
        {
            int lum = (int)Math.Round(c.R * 0.299 + c.G * 0.587 + c.B * 0.114);
            lum = Math.Max(0, Math.Min(255, lum));
            return Color.FromArgb(c.A, lum, lum, lum);
        }

        public void CloseBox()
        {
            IsOpen = false;
            dropHighlight = false;
            clicks = 0;
            threshold = rng.Next(12, 22);
            lidTarget = 0f;
            if (!animTimer.Enabled) animTimer.Start();
            Invalidate();
        }

        public Point GetBoxTopScreenPoint()
        {
            if (!IsHandleCreated) return Point.Empty;
            return PointToScreen(new Point(Width / 2, Height / 2 - 8));
        }

        public Rectangle GetScreenDropRect()
        {
            if (!IsHandleCreated) return Rectangle.Empty;
            Rectangle r = RectangleToScreen(ClientRectangle);
            r.Inflate(20, 18);
            return r;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || banished) return;

            shakeAmp = 1f;
            shakePhase = 0f;
            if (!animTimer.Enabled) animTimer.Start();

            if (IsOpen) return;

            clicks++;
            if (clicks >= threshold)
            {
                IsOpen = true;
                lidTarget = 1f;
                Action h = BoxOpened;
                if (h != null) h();
            }
            Invalidate();
        }

        void StepAnim()
        {
            bool active = false;
            if (shakeAmp > 0.01f)
            {
                shakePhase += 0.95f;
                shakeAmp *= 0.84f;
                if (shakeAmp < 0.01f) shakeAmp = 0f;
                active = true;
            }

            float diff = lidTarget - lidOpen;
            if (Math.Abs(diff) > 0.01f)
            {
                lidOpen += diff * 0.22f;
                active = true;
            }
            else
            {
                lidOpen = lidTarget;
            }

            Invalidate();
            if (!active) animTimer.Stop();
        }

        internal static GraphicsPath CreateRoundedRectPath(float x, float y, float w, float h, float r)
        {
            GraphicsPath gp = new GraphicsPath();
            float d = Math.Min(r * 2f, Math.Min(w, h));
            if (d <= 0.5f)
            {
                gp.AddRectangle(new RectangleF(x, y, w, h));
                return gp;
            }
            gp.AddArc(x, y, d, d, 180, 90);
            gp.AddArc(x + w - d, y, d, d, 270, 90);
            gp.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            gp.AddArc(x, y + h - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float cx = Width / 2f;
            float cy = Height / 2f + 12f;

            // Подсветка зоны посадки, когда котика несут за шкирку к коробочке
            if (dropHighlight)
            {
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(46, p.Accent)))
                    g.FillEllipse(glow, cx - 70f, cy - 46f, 140f, 92f);
                using (Pen dash = new Pen(p.Accent, 1.6f) { DashStyle = DashStyle.Dash })
                    g.DrawEllipse(dash, cx - 64f, cy - 42f, 128f, 84f);
            }

            float shakeX = (float)Math.Sin(shakePhase) * 4.0f * shakeAmp;
            float shakeRot = (float)Math.Sin(shakePhase) * 6.0f * shakeAmp;

            // Мягкая тень под коробочкой
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(p.IsDark ? 68 : 26, 0, 0, 0)))
                g.FillEllipse(sh, cx - 50f, cy + 25f, 100f, 14f);

            GraphicsState st = g.Save();
            g.TranslateTransform(cx + shakeX, cy);
            g.RotateTransform(shakeRot);

            // Тёплая уютная крафт-палитра коробочки с акцентом темы (становится ч/б, если котика выкинули)
            bool activeHover = !banished && (hovered || dropHighlight);
            Color boxFront = p.IsDark
                ? (activeHover ? Color.FromArgb(148, 108, 76) : Color.FromArgb(128, 92, 64))
                : (activeHover ? Color.FromArgb(238, 200, 154) : Color.FromArgb(228, 186, 138));
            Color boxShade = p.IsDark
                ? (activeHover ? Color.FromArgb(124, 88, 60) : Color.FromArgb(108, 76, 52))
                : (activeHover ? Color.FromArgb(224, 182, 134) : Color.FromArgb(212, 168, 120));
            Color boxFlap = p.IsDark
                ? (activeHover ? Color.FromArgb(166, 124, 88) : Color.FromArgb(144, 106, 74))
                : (activeHover ? Color.FromArgb(246, 214, 174) : Color.FromArgb(236, 198, 152));
            Color boxInside = p.IsDark ? Color.FromArgb(44, 30, 20) : Color.FromArgb(132, 94, 60);
            Color boxOutline = activeHover
                ? p.Accent
                : (p.IsDark ? Color.FromArgb(192, 148, 108) : Color.FromArgb(156, 112, 70));
            Color tapeColor = Color.FromArgb(activeHover ? 225 : 170, p.Accent);
            Color stickerBg = Color.FromArgb(p.IsDark ? 210 : 235, 255, 250, 244);
            Color pawPrintCol = Color.FromArgb(225, 244, 114, 182);
            Color heartCol = p.Accent;

            if (banished)
            {
                boxFront = ToGray(boxFront);
                boxShade = ToGray(boxShade);
                boxFlap = ToGray(boxFlap);
                boxInside = ToGray(boxInside);
                boxOutline = ToGray(boxOutline);
                tapeColor = ToGray(tapeColor);
                stickerBg = ToGray(stickerBg);
                pawPrintCol = ToGray(pawPrintCol);
                heartCol = ToGray(heartCol);
            }

            float bw = 92f;
            float bh = 54f;
            RectangleF body = new RectangleF(-bw / 2f, -bh / 2f + 4f, bw, bh);

            // Внутренность открытой (или приоткрытой при кликах) коробочки
            float peekRatio = !IsOpen && clicks > 0 ? Math.Min(1f, clicks / (float)Math.Max(1, threshold)) : 0f;
            if (lidOpen > 0.04f || dropHighlight || peekRatio > 0f)
            {
                using (GraphicsPath ip = CreateRoundedRectPath(body.X + 3f, body.Y - 8f, body.Width - 6f, 15f, 4f))
                using (SolidBrush ib = new SolidBrush(boxInside))
                    g.FillPath(ib, ip);
            }

            // Выглядывающие из-под крышки ушки и глазки котика перед открытием
            if (!IsOpen && peekRatio > 0.08f)
            {
                float rise = 4f + peekRatio * 14f;
                Color fur = p.IsDark ? Color.FromArgb(245, 247, 250) : Color.FromArgb(46, 52, 66);
                Color furOut = p.IsDark ? Color.FromArgb(88, 100, 118) : Color.FromArgb(18, 22, 32);
                Color earPink = Color.FromArgb(244, 143, 177);

                float headTop = body.Top - rise + 10f;
                using (SolidBrush fb = new SolidBrush(fur))
                using (SolidBrush pb = new SolidBrush(earPink))
                using (Pen op = new Pen(furOut, 1.3f) { LineJoin = LineJoin.Round })
                {
                    // Голова чуть виднеется над краем
                    g.FillEllipse(fb, -14f, headTop - 6f, 28f, 20f);
                    g.DrawEllipse(op, -14f, headTop - 6f, 28f, 20f);

                    // Левое и правое пушистые ушки
                    PointF[] lEar = { new PointF(-12f, headTop), new PointF(-14f, headTop - 13f), new PointF(-4f, headTop - 6f) };
                    PointF[] rEar = { new PointF(4f, headTop - 6f), new PointF(14f, headTop - 13f), new PointF(12f, headTop) };
                    g.FillPolygon(fb, lEar); g.DrawPolygon(op, lEar);
                    g.FillPolygon(fb, rEar); g.DrawPolygon(op, rEar);

                    g.FillPolygon(pb, new[] { new PointF(-10.5f, headTop - 2f), new PointF(-12f, headTop - 10f), new PointF(-5.5f, headTop - 5.5f) });
                    g.FillPolygon(pb, new[] { new PointF(5.5f, headTop - 5.5f), new PointF(12f, headTop - 10f), new PointF(10.5f, headTop - 2f) });

                    // Блестящие любопытные глазки
                    if (peekRatio > 0.35f)
                    {
                        using (SolidBrush eb = new SolidBrush(Color.FromArgb(20, 24, 34)))
                        using (SolidBrush wb = new SolidBrush(Color.White))
                        {
                            g.FillEllipse(eb, -8.5f, headTop - 1.5f, 4.6f, 4.8f);
                            g.FillEllipse(eb, 3.9f, headTop - 1.5f, 4.6f, 4.8f);
                            g.FillEllipse(wb, -7.2f, headTop - 0.8f, 1.7f, 1.7f);
                            g.FillEllipse(wb, 5.2f, headTop - 0.8f, 1.7f, 1.7f);
                        }
                    }
                }
            }

            // Левый и правый мягко скруглённые клапаны крышки
            float peekLid = peekRatio * 0.24f;
            float openAngle = Math.Max(Math.Max(lidOpen, peekLid), dropHighlight ? 0.92f : 0f) * 116f;
            float flapW = bw / 2f;
            float flapH = 12f;

            GraphicsState fl = g.Save();
            g.TranslateTransform(body.Left + 1f, body.Top + 1f);
            g.RotateTransform(-openAngle);
            using (GraphicsPath fpPath = CreateRoundedRectPath(0f, -flapH, flapW, flapH, 3f))
            using (SolidBrush fb = new SolidBrush(boxFlap))
            using (Pen fp = new Pen(boxOutline, 1.3f))
            {
                g.FillPath(fb, fpPath);
                g.DrawPath(fp, fpPath);
            }
            g.Restore(fl);

            GraphicsState fr = g.Save();
            g.TranslateTransform(body.Right - 1f, body.Top + 1f);
            g.RotateTransform(openAngle);
            using (GraphicsPath fpPath = CreateRoundedRectPath(-flapW, -flapH, flapW, flapH, 3f))
            using (SolidBrush fb = new SolidBrush(boxFlap))
            using (Pen fp = new Pen(boxOutline, 1.3f))
            {
                g.FillPath(fb, fpPath);
                g.DrawPath(fp, fpPath);
            }
            g.Restore(fr);

            // Скруглённый корпус коробочки с нижней теневой полосой
            using (GraphicsPath bodyPath = CreateRoundedRectPath(body.X, body.Y, body.Width, body.Height, 7f))
            using (SolidBrush bb = new SolidBrush(boxFront))
            using (SolidBrush sb = new SolidBrush(boxShade))
            using (Pen op = new Pen(boxOutline, 1.5f))
            {
                g.FillPath(bb, bodyPath);
                g.SetClip(bodyPath);
                g.FillRectangle(sb, body.X, body.Bottom - 13f, body.Width, 14f);
                g.ResetClip();
                g.DrawPath(op, bodyPath);
            }

            // Акцентная ленточка-пломба сверху
            using (GraphicsPath tapePath = CreateRoundedRectPath(-8f, body.Top - 1f, 16f, 14f, 3f))
            using (SolidBrush tb = new SolidBrush(tapeColor))
                g.FillPath(tb, tapePath);

            // Милая этикетка с лапкой и сердечком на стенке коробочки
            using (GraphicsPath sticker = CreateRoundedRectPath(-20f, body.Top + 17f, 40f, 24f, 5f))
            using (SolidBrush stBg = new SolidBrush(stickerBg))
            using (Pen stPen = new Pen(Color.FromArgb(140, boxOutline), 1f))
            {
                g.FillPath(stBg, sticker);
                g.DrawPath(stPen, sticker);
            }
            using (SolidBrush pawBr = new SolidBrush(pawPrintCol))
            {
                // Мини-лапка слева на наклейке
                g.FillEllipse(pawBr, -12.5f, body.Top + 28f, 7.5f, 5.5f);
                g.FillEllipse(pawBr, -13.5f, body.Top + 24.5f, 2.3f, 2.8f);
                g.FillEllipse(pawBr, -10.8f, body.Top + 23.4f, 2.3f, 2.8f);
                g.FillEllipse(pawBr, -8.0f, body.Top + 23.4f, 2.3f, 2.8f);
                g.FillEllipse(pawBr, -5.4f, body.Top + 24.5f, 2.3f, 2.8f);
            }
            // Маленькое сердечко справа на наклейке
            CatOverlayWindow.DrawHeart(g, 8.5f, body.Top + 29f, 4.2f, heartCol);

            g.Restore(st);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Интерактивный 120 FPS котик в отдельном DWM layered-окне поверх приложения:
    /// - выпрыгивает из коробочки на вкладке «О программе» в любой теме;
    /// - в теме «Сеть» бегает, приседает и прыгает за летающими точками;
    /// - в стандартной теме без точек после небольшой прогулки понимает, что ловить нечего, и грустно садится;
    /// - останавливается при поглаживании (клик ЛКМ → сердечки + звук pat-pat-pat-pat);
    /// - при 100 кликах смотрит прямо в экран 2 секунды, мелко дрожит и взрывается со звуком и облаком частиц;
    /// - при перетаскивании за шкирку возвращается в коробочку, а если выкинуть за границы окна — убегает до перезапуска программы.
    /// </summary>
    public sealed class CatOverlayWindow : Form
    {
        const int WS_EX_LAYERED = 0x80000;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x80;
        const byte AC_SRC_OVER = 0x00;
        const byte AC_SRC_ALPHA = 0x01;
        const int ULW_ALPHA = 0x02;

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int CX, CY; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        enum CatState
        {
            Hidden,
            Emerging,
            Roaming,
            Crouching,
            Jumping,
            Falling,
            SadSitting,
            Grabbed,
            ReturningToBox,
            ThrownOut,
            Staring,
            Shaking
        }

        struct HeartParticle
        {
            public float X, Y;
            public float Vy;
            public float Life;
        }

        const int CanvasSize = 172;
        const float BaseCatScale = 1.55f;
        const int ExplodeClickCount = 100;

        readonly Form ownerForm;
        readonly ParticleField field;
        readonly CatBoxControl box;
        readonly Random rng = new Random();
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch clock = new Stopwatch();
        readonly Bitmap surface;
        readonly List<HeartParticle> hearts = new List<HeartParticle>();
        long lastTicks;

        CatState state = CatState.Hidden;
        float catX, catY;
        float vx, vy;
        int facing = 1;
        float walkCycle;
        float tailPhase;
        float blinkTimer = 2.5f;
        float blinkLeft;
        float crouchTimer;
        float roamTargetX;
        float patAnimTimer;
        float patPauseTimer;
        int patCount;
        float doomTimer;
        float boredomTimer;
        float sadSighTimer;
        bool sadSoundPlayed;
        float squash = 1f;
        float scale = 1f;
        int targetParticleIdx = -1;
        float targetPx, targetPy;
        float huntCooldown;

        // Перетаскивание за шкирку
        bool mouseDown;
        Point mouseDownScreen;
        float lastGrabScreenX;
        float swayAngle;
        float swayVel;
        float returnStartX, returnStartY, returnTargetX, returnTargetY, returnProgress;

        public bool IsBanishedForSession { get; private set; }
        public event Action CatBanished;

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

        public CatOverlayWindow(Form owner, ParticleField particleField, CatBoxControl boxControl)
        {
            ownerForm = owner;
            field = particleField;
            box = boxControl;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(CanvasSize, CanvasSize);
            Cursor = Cursors.Hand;
            Owner = ownerForm;

            surface = new Bitmap(CanvasSize, CanvasSize, PixelFormat.Format32bppPArgb);

            animTimer = new System.Windows.Forms.Timer { Interval = 8 }; // ~120 FPS
            animTimer.Tick += delegate { Step(); };

            box.BoxOpened += SpawnFromBox;
            ownerForm.LocationChanged += delegate { if (state != CatState.Hidden) RenderFrame(); };
            ownerForm.SizeChanged += delegate { ClampToFloor(); if (state != CatState.Hidden) RenderFrame(); };
            ownerForm.VisibleChanged += delegate { SyncVisibility(); };

            MouseDown += OnCatMouseDown;
            MouseMove += OnCatMouseMove;
            MouseUp += OnCatMouseUp;
        }

        float FloorY
        {
            get { return Math.Max(72f, ownerForm.ClientSize.Height - 54f); }
        }

        public void SyncTheme()
        {
            sadSoundPlayed = false;
            if (Theme.Current.HasParticles && state == CatState.SadSitting)
            {
                boredomTimer = 0f;
                sadSighTimer = 0f;
                state = CatState.Roaming;
            }
            if (state != CatState.Hidden)
                RenderFrame();
        }

        void SyncVisibility()
        {
            if (state == CatState.Hidden)
            {
                if (Visible) Hide();
                return;
            }
            bool show = ownerForm.Visible && ownerForm.WindowState != FormWindowState.Minimized;
            if (show)
            {
                if (!Visible) Show();
                RenderFrame();
            }
            else if (Visible)
            {
                Hide();
            }
        }

        void SpawnFromBox()
        {
            if (IsBanishedForSession || ownerForm.IsDisposed || !ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized) return;
            Point boxScreen = box.GetBoxTopScreenPoint();
            if (boxScreen == Point.Empty) return;
            Point boxClient = ownerForm.PointToClient(boxScreen);

            catX = boxClient.X;
            catY = boxClient.Y;
            vx = 185f;
            vy = -260f;
            facing = 1;
            scale = 0.25f;
            squash = 1.15f;
            swayAngle = 0f;
            swayVel = 0f;
            patCount = 0;
            patPauseTimer = 0f;
            patAnimTimer = 0f;
            doomTimer = 0f;
            boredomTimer = 0f;
            sadSighTimer = 0f;
            sadSoundPlayed = false;
            state = CatState.Emerging;
            hearts.Clear();

            if (!Visible) Show();
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (!animTimer.Enabled) animTimer.Start();
            RenderFrame();
        }

        void ClampToFloor()
        {
            if (ownerForm.IsDisposed || state == CatState.Hidden || state == CatState.ThrownOut) return;
            float maxX = Math.Max(100f, ownerForm.ClientSize.Width - 52f);
            catX = Math.Max(52f, Math.Min(maxX, catX));
            if (state == CatState.Roaming || state == CatState.Crouching || state == CatState.SadSitting || state == CatState.Staring || state == CatState.Shaking)
                catY = FloorY;
        }

        void OnCatMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (state == CatState.Hidden || state == CatState.ReturningToBox || state == CatState.ThrownOut || state == CatState.Staring || state == CatState.Shaking) return;

            mouseDown = true;
            mouseDownScreen = Cursor.Position;
            lastGrabScreenX = mouseDownScreen.X;
            Capture = true;
        }

        void OnCatMouseMove(object sender, MouseEventArgs e)
        {
            if (!mouseDown) return;
            Point cur = Cursor.Position;
            if (state != CatState.Grabbed)
            {
                int dx = cur.X - mouseDownScreen.X;
                int dy = cur.Y - mouseDownScreen.Y;
                if (dx * dx + dy * dy >= 36) // сдвиг >= 6 px → хватаем за шкирку
                {
                    state = CatState.Grabbed;
                    vx = 0f;
                    vy = 0f;
                    targetParticleIdx = -1;
                    swayAngle = 0f;
                    swayVel = 0f;
                    lastGrabScreenX = cur.X;
                }
            }

            if (state == CatState.Grabbed)
            {
                float moveDx = cur.X - lastGrabScreenX;
                lastGrabScreenX = cur.X;
                swayVel += Math.Max(-28f, Math.Min(28f, -moveDx * 1.35f));

                Point cl = ownerForm.PointToClient(cur);
                catX = cl.X;
                catY = cl.Y + 34f;
                if (Math.Abs(moveDx) > 1.2f) facing = moveDx > 0 ? 1 : -1;

                box.DropHighlight = box.Visible && box.GetScreenDropRect().Contains(cur);
            }
        }

        void OnCatMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !mouseDown) return;
            mouseDown = false;
            Capture = false;

            if (state == CatState.Grabbed)
            {
                Point cur = Cursor.Position;
                bool overBox = box.Visible && box.GetScreenDropRect().Contains(cur);
                Rectangle appRect = ownerForm.Bounds;
                if (ownerForm.WindowState == FormWindowState.Maximized)
                {
                    appRect = Screen.FromControl(ownerForm).WorkingArea;
                    appRect.Inflate(-4, -4);
                }
                bool outsideApp = !appRect.Contains(cur);
                box.DropHighlight = false;

                if (overBox)
                {
                    Point bClient = ownerForm.PointToClient(box.GetBoxTopScreenPoint());
                    returnStartX = catX;
                    returnStartY = catY;
                    returnTargetX = bClient.X;
                    returnTargetY = bClient.Y + 6f;
                    returnProgress = 0f;
                    state = CatState.ReturningToBox;
                }
                else if (outsideApp)
                {
                    CatSoundPlayer.PlaySad();
                    Point cl = ownerForm.PointToClient(cur);
                    catX = cl.X;
                    catY = cl.Y + 24f;
                    float cxMid = ownerForm.ClientSize.Width / 2f;
                    vx = cl.X < 0 ? -240f : (cl.X > ownerForm.ClientSize.Width ? 240f : (cl.X < cxMid ? -140f : 140f));
                    vy = -120f;
                    returnProgress = 0f;
                    state = CatState.ThrownOut;
                }
                else
                {
                    vx = 0f;
                    vy = 40f;
                    state = CatState.Falling;
                }
            }
            else
            {
                // Короткий клик → останавливаем котика, гладим + звук pat-pat-pat-pat
                TriggerPat();
            }
        }

        void TriggerPat()
        {
            patCount++;
            patPauseTimer = 1.45f; // Котик останавливается на месте, пока его гладят
            boredomTimer = 0f;
            sadSoundPlayed = false;
            vx = 0f;
            if (state == CatState.Crouching || state == CatState.SadSitting) state = CatState.Roaming;

            if (patCount >= ExplodeClickCount)
            {
                // 100-й клик → котик смотрит жалобным видом в экран с грустным звуком (2 сек), затем трясётся и взрывается
                CatSoundPlayer.PlaySad();
                patAnimTimer = 0f;
                patPauseTimer = 0f;
                hearts.Clear();
                vx = 0f;
                vy = 0f;
                catY = FloorY;
                doomTimer = 0f;
                state = CatState.Staring;
                return;
            }

            CatSoundPlayer.PlayPat();
            patAnimTimer = 0.52f;
            squash = 0.78f;
            for (int i = 0; i < 4; i++)
            {
                hearts.Add(new HeartParticle
                {
                    X = (float)((rng.NextDouble() - 0.5) * 46.0),
                    Y = -36f - (float)(rng.NextDouble() * 14.0),
                    Vy = -(32f + (float)(rng.NextDouble() * 24.0)),
                    Life = 0.75f + (float)(rng.NextDouble() * 0.35f)
                });
            }
        }

        void DetonateCat()
        {
            CatSoundPlayer.PlayBoom();
            if (field != null)
                field.SpawnCatExplosion(catX, catY - 14f);

            state = CatState.Hidden;
            patCount = 0;
            hearts.Clear();
            if (Visible) Hide();
            box.CloseBox();
            animTimer.Stop();
            clock.Stop();
        }

        void Step()
        {
            if (ownerForm.IsDisposed || state == CatState.Hidden)
            {
                animTimer.Stop();
                clock.Stop();
                return;
            }
            if (!ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized)
            {
                SyncVisibility();
                return;
            }

            long now = clock.ElapsedTicks;
            float dt = (float)((double)(now - lastTicks) / Stopwatch.Frequency);
            lastTicks = now;
            if (dt <= 0f || dt > 0.06f) dt = 1f / 120f;

            tailPhase += dt * 4.5f;
            if (huntCooldown > 0f) huntCooldown -= dt;
            if (patAnimTimer > 0f) patAnimTimer = Math.Max(0f, patAnimTimer - dt);
            if (patPauseTimer > 0f) patPauseTimer = Math.Max(0f, patPauseTimer - dt);
            squash += (1f - squash) * Math.Min(1f, dt * 11f);

            // Моргание
            if (blinkLeft > 0f)
            {
                blinkLeft -= dt;
            }
            else
            {
                blinkTimer -= dt;
                if (blinkTimer <= 0f)
                {
                    blinkLeft = 0.13f;
                    blinkTimer = 2.2f + (float)(rng.NextDouble() * 3.4);
                }
            }

            // Сердечки
            for (int i = hearts.Count - 1; i >= 0; i--)
            {
                HeartParticle h = hearts[i];
                h.Life -= dt;
                if (h.Life <= 0f) { hearts.RemoveAt(i); continue; }
                h.Y += h.Vy * dt;
                hearts[i] = h;
            }

            float minX = 52f;
            float maxX = Math.Max(120f, ownerForm.ClientSize.Width - 52f);
            float floor = FloorY;

            switch (state)
            {
                case CatState.Emerging:
                    scale = Math.Min(1f, scale + dt * 3.2f);
                    vy += 800f * dt;
                    catX += vx * dt;
                    catY += vy * dt;
                    if (catX < minX) { catX = minX; vx = Math.Abs(vx) * 0.5f; }
                    if (catX > maxX) { catX = maxX; vx = -Math.Abs(vx) * 0.5f; }
                    if (catY >= floor && vy > 0f)
                    {
                        catY = floor;
                        vy = 0f;
                        scale = 1f;
                        squash = 0.78f;
                        boredomTimer = 0f;
                        roamTargetX = Math.Min(maxX, catX + 140f);
                        state = CatState.Roaming;
                    }
                    break;

                case CatState.Roaming:
                    catY = floor;

                    // Если котика только что трогали/гладили — стоит на месте и наслаждается
                    if (patPauseTimer > 0f)
                        break;

                    bool hasDots = Theme.Current.HasParticles && field != null && field.Enabled;
                    if (hasDots)
                    {
                        boredomTimer = 0f;
                        // Ищем ближайшую летающую точку
                        if (huntCooldown <= 0f)
                        {
                            int pIdx;
                            float px, py;
                            if (field.TryFindNearestParticle(catX, catY - 18f, Math.Max(24f, floor - 270f), floor + 26f, 320f, out pIdx, out px, out py))
                            {
                                targetParticleIdx = pIdx;
                                targetPx = px;
                                targetPy = py;
                                float dx = px - catX;
                                if (Math.Abs(dx) > 58f)
                                {
                                    facing = dx >= 0 ? 1 : -1;
                                    catX += facing * 185f * dt;
                                    walkCycle += dt * 13.5f;
                                }
                                else
                                {
                                    facing = dx >= 0 ? 1 : -1;
                                    crouchTimer = 0.22f;
                                    squash = 0.80f;
                                    state = CatState.Crouching;
                                }
                                CheckCatchAnyParticle();
                                break;
                            }
                        }
                    }
                    else
                    {
                        // В стандартной теме без точек котик походит, поймёт что ловить нечего, и грустно сядет
                        boredomTimer += dt;
                        if (boredomTimer >= 4.2f)
                        {
                            boredomTimer = 0f;
                            sadSighTimer = 0f;
                            vx = 0f;
                            if (!sadSoundPlayed)
                            {
                                CatSoundPlayer.PlaySad();
                                sadSoundPlayed = true;
                            }
                            state = CatState.SadSitting;
                            break;
                        }
                    }

                    // Прогуливается по низу окна
                    float rdx = roamTargetX - catX;
                    if (Math.Abs(rdx) < 14f)
                    {
                        roamTargetX = minX + (float)(rng.NextDouble() * Math.Max(50f, maxX - minX));
                    }
                    else
                    {
                        facing = rdx >= 0 ? 1 : -1;
                        catX += facing * 88f * dt;
                        walkCycle += dt * 8.2f;
                    }
                    break;

                case CatState.SadSitting:
                    if (Theme.Current.HasParticles && field != null && field.Enabled)
                    {
                        boredomTimer = 0f;
                        sadSighTimer = 0f;
                        sadSoundPlayed = false;
                        state = CatState.Roaming;
                        break;
                    }
                    catY = floor;
                    if (patPauseTimer > 0f)
                    {
                        state = CatState.Roaming;
                        break;
                    }
                    sadSighTimer += dt;
                    if (sadSighTimer >= 7.0f)
                    {
                        sadSighTimer = 0f;
                        boredomTimer = 2.4f;
                        roamTargetX = minX + (float)(rng.NextDouble() * Math.Max(50f, maxX - minX));
                        state = CatState.Roaming;
                    }
                    break;

                case CatState.Crouching:
                    catY = floor;
                    squash = 0.76f;
                    crouchTimer -= dt;
                    if (crouchTimer <= 0f)
                    {
                        int pIdx;
                        float px, py;
                        if (field != null && field.TryFindNearestParticle(catX, catY - 18f, Math.Max(24f, floor - 280f), floor + 28f, 300f, out pIdx, out px, out py))
                        {
                            targetParticleIdx = pIdx;
                            targetPx = px;
                            targetPy = py;
                        }

                        float jumpH = Math.Max(80f, Math.Min(260f, (floor - targetPy) + 34f));
                        float grav = 940f;
                        vy = -(float)Math.Sqrt(2.0 * grav * jumpH);
                        float flightTime = Math.Max(0.28f, (-2f * vy) / grav);
                        vx = Math.Max(-300f, Math.Min(300f, (targetPx - catX) / (flightTime * 0.55f)));
                        if (Math.Abs(vx) > 5f) facing = vx > 0 ? 1 : -1;
                        squash = 1.24f;
                        state = CatState.Jumping;
                    }
                    break;

                case CatState.Jumping:
                case CatState.Falling:
                    vy += 940f * dt;
                    catX += vx * dt;
                    catY += vy * dt;
                    if (catX < minX) { catX = minX; vx = -vx * 0.4f; }
                    if (catX > maxX) { catX = maxX; vx = -vx * 0.4f; }
                    if (catY < 42f) { catY = 42f; vy = Math.Abs(vy) * 0.3f; }

                    CheckCatchAnyParticle();

                    if (catY >= floor && vy > 0f)
                    {
                        catY = floor;
                        vy = 0f;
                        vx = 0f;
                        squash = 0.76f;
                        huntCooldown = 0.25f;
                        state = CatState.Roaming;
                    }
                    break;

                case CatState.Grabbed:
                    float springAcc = -48f * swayAngle - 6.2f * swayVel;
                    swayVel += springAcc * dt;
                    swayAngle += swayVel * dt;
                    swayAngle = Math.Max(-36f, Math.Min(36f, swayAngle));
                    break;

                case CatState.ReturningToBox:
                    returnProgress += dt * 3.4f;
                    if (returnProgress >= 1f)
                    {
                        state = CatState.Hidden;
                        patCount = 0;
                        hearts.Clear();
                        if (Visible) Hide();
                        box.CloseBox();
                        animTimer.Stop();
                        clock.Stop();
                        return;
                    }
                    float ease = 1f - (1f - returnProgress) * (1f - returnProgress);
                    catX = returnStartX + (returnTargetX - returnStartX) * ease;
                    catY = returnStartY + (returnTargetY - returnStartY) * ease;
                    scale = Math.Max(0.12f, 1f - ease * 0.88f);
                    swayAngle *= (1f - ease);
                    break;

                case CatState.ThrownOut:
                    returnProgress += dt * 2.8f;
                    vy += 980f * dt;
                    catX += vx * dt;
                    catY += vy * dt;
                    scale = Math.Max(0.05f, 1f - returnProgress);
                    swayAngle += 420f * dt;
                    if (returnProgress >= 1f)
                    {
                        IsBanishedForSession = true;
                        state = CatState.Hidden;
                        patCount = 0;
                        hearts.Clear();
                        if (Visible) Hide();
                        box.BanishBox();
                        animTimer.Stop();
                        clock.Stop();
                        Action h = CatBanished;
                        if (h != null) h();
                        return;
                    }
                    break;

                case CatState.Staring:
                    // 2 секунды смотрит прямо в экран в полной тишине
                    catY = floor;
                    doomTimer += dt;
                    if (doomTimer >= 2.0f)
                    {
                        doomTimer = 0f;
                        state = CatState.Shaking;
                    }
                    break;

                case CatState.Shaking:
                    // 1.4 секунды мелкой частой дрожи перед взрывом
                    catY = floor;
                    doomTimer += dt;
                    if (doomTimer >= 1.4f)
                    {
                        DetonateCat();
                        return;
                    }
                    break;
            }

            if (state != CatState.Grabbed && state != CatState.ThrownOut && state != CatState.ReturningToBox)
                catX = Math.Max(minX, Math.Min(maxX, catX));
            RenderFrame();
        }

        void CheckCatchAnyParticle()
        {
            if (field == null || !field.Enabled) return;
            int idx;
            float px, py;
            float pawX = catX + facing * 22f;
            float pawY = catY - 18f;
            if (field.TryFindNearestParticle(pawX, pawY, 0f, ownerForm.ClientSize.Height, 46f, out idx, out px, out py))
            {
                field.PopParticle(idx, Theme.Current.Accent);
                CatSoundPlayer.PlayBubblePop();
                squash = 1.18f;
                huntCooldown = 0.32f;
            }
        }

        void RenderFrame()
        {
            if (IsDisposed || !IsHandleCreated || surface == null) return;
            ThemePalette p = Theme.Current;

            using (Graphics g = Graphics.FromImage(surface))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                GraphicsState rootSt = g.Save();
                float shakeOx = 0f, shakeOy = 0f;
                float shakeSwell = 1f;

                if (state == CatState.Shaking)
                {
                    float t = Math.Min(1f, doomTimer / 1.4f);
                    float amp = 1.0f + t * 3.2f;
                    shakeOx = (float)((rng.NextDouble() * 2.0 - 1.0) * amp);
                    shakeOy = (float)((rng.NextDouble() * 2.0 - 1.0) * amp);
                    shakeSwell = 1f + t * 0.15f;
                }

                g.TranslateTransform(CanvasSize / 2f + shakeOx, CanvasSize / 2f + 14f + shakeOy);

                if (state == CatState.Grabbed || state == CatState.ThrownOut)
                {
                    g.TranslateTransform(0f, -30f);
                    g.RotateTransform(swayAngle);
                    g.TranslateTransform(0f, 30f);
                }

                bool frontFacing = (state == CatState.Staring || state == CatState.Shaking || state == CatState.SadSitting);
                float sx = scale * BaseCatScale * shakeSwell * (2f - squash) * (frontFacing ? 1f : facing);
                float sy = scale * BaseCatScale * shakeSwell * squash;
                if (patAnimTimer > 0f)
                {
                    float bounce = (float)Math.Abs(Math.Sin(patAnimTimer * 24f)) * 0.14f;
                    sy *= (1f - bounce);
                    sx *= (1f + bounce * 0.6f);
                }
                g.ScaleTransform(sx, sy);

                if (state == CatState.SadSitting)
                    DrawCatSad(g, p);
                else if (state == CatState.Staring || state == CatState.Shaking)
                    DrawCatFrontStare(g, p);
                else
                    DrawCat(g, p);

                g.Restore(rootSt);

                // Сердечки при поглаживании
                for (int i = 0; i < hearts.Count; i++)
                {
                    HeartParticle h = hearts[i];
                    int a = (int)(255f * Math.Max(0f, Math.Min(1f, h.Life / 0.85f)));
                    if (a <= 4) continue;
                    DrawHeart(g, CanvasSize / 2f + h.X, CanvasSize / 2f + h.Y, 6.4f, Color.FromArgb(a, 244, 114, 182));
                }
            }

            Point origin = ownerForm.PointToScreen(Point.Empty);
            int screenX = origin.X + (int)Math.Round(catX) - CanvasSize / 2;
            int screenY = origin.Y + (int)Math.Round(catY) - CanvasSize / 2 - 14;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = surface.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);
                SIZE sz = new SIZE { CX = CanvasSize, CY = CanvasSize };
                POINT src = new POINT { X = 0, Y = 0 };
                POINT dst = new POINT { X = screenX, Y = screenY };
                BLENDFUNCTION blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref sz, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        /// <summary>
        /// Грустящий сидящий котёнок, когда в стандартной теме нет точек для охоты.
        /// </summary>
        void DrawCatSad(Graphics g, ThemePalette p)
        {
            Color fur = p.IsDark ? Color.FromArgb(245, 247, 250) : Color.FromArgb(46, 52, 66);
            Color furShade = p.IsDark ? Color.FromArgb(208, 218, 230) : Color.FromArgb(64, 74, 92);
            Color outline = p.IsDark ? Color.FromArgb(78, 92, 112) : Color.FromArgb(16, 20, 30);
            Color earPink = Color.FromArgb(244, 143, 177);
            Color eyeDark = Color.FromArgb(20, 24, 34);
            Color blush = Color.FromArgb(115, 244, 114, 182);

            // Тихо опущенный свёрнутый хвостик сбоку
            float tailSway = (float)Math.Sin(tailPhase * 0.45f) * 1.8f;
            using (Pen tailOut = new Pen(outline, 5.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (Pen tailPen = new Pen(fur, 4.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                PointF[] tPts = { new PointF(9f, 11f), new PointF(17f, 12f + tailSway), new PointF(19f, 6f + tailSway) };
                g.DrawCurve(tailOut, tPts, 0.7f);
                g.DrawCurve(tailPen, tPts, 0.7f);
            }

            // Сидящее компактное тельце + пушистая грудка
            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush sb = new SolidBrush(furShade))
            using (Pen op = new Pen(outline, 1.35f))
            {
                RectangleF body = new RectangleF(-11.5f, -3f, 23f, 19f);
                g.FillEllipse(fb, body);
                g.DrawEllipse(op, body);

                // Передние лапки скромно вместе
                g.FillEllipse(sb, -8.5f, 9f, 7f, 7f); g.DrawEllipse(op, -8.5f, 9f, 7f, 7f);
                g.FillEllipse(sb, 1.5f, 9f, 7f, 7f); g.DrawEllipse(op, 1.5f, 9f, 7f, 7f);
            }

            // Голова с милыми поникшими ушками
            float headY = -12.5f;
            PointF[] leftEar = { new PointF(-12f, headY - 2f), new PointF(-18.5f, headY - 9f), new PointF(-4f, headY - 10f) };
            PointF[] rightEar = { new PointF(4f, headY - 10f), new PointF(18.5f, headY - 9f), new PointF(12f, headY - 2f) };

            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush pb = new SolidBrush(earPink))
            using (SolidBrush stripe = new SolidBrush(furShade))
            using (Pen op = new Pen(outline, 1.35f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(fb, leftEar); g.DrawPolygon(op, leftEar);
                g.FillPolygon(fb, rightEar); g.DrawPolygon(op, rightEar);
                g.FillPolygon(pb, new[] { new PointF(-11f, headY - 3.5f), new PointF(-15.5f, headY - 8f), new PointF(-6f, headY - 8.5f) });
                g.FillPolygon(pb, new[] { new PointF(6f, headY - 8.5f), new PointF(15.5f, headY - 8f), new PointF(11f, headY - 3.5f) });

                RectangleF head = new RectangleF(-14f, headY - 11f, 28f, 21.5f);
                g.FillEllipse(fb, head);
                g.DrawEllipse(op, head);

                // Мягкие полоски на лобике
                g.FillEllipse(stripe, -1.1f, headY - 10.5f, 2.2f, 4.2f);
                g.FillEllipse(stripe, -4.2f, headY - 9.8f, 1.8f, 3.4f);
                g.FillEllipse(stripe, 2.4f, headY - 9.8f, 1.8f, 3.4f);
            }

            // Румянец на щёчках
            using (SolidBrush bb = new SolidBrush(blush))
            {
                g.FillEllipse(bb, -11.5f, headY + 1.2f, 5.0f, 3.0f);
                g.FillEllipse(bb, 6.5f, headY + 1.2f, 5.0f, 3.0f);
            }

            // Большие влажные глазки (или моргание)
            if (blinkLeft > 0f)
            {
                using (Pen ep = new Pen(outline, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(ep, -9.2f, headY - 3.2f, 6.4f, 4.2f, 15, 150);
                    g.DrawArc(ep, 2.8f, headY - 3.2f, 6.4f, 4.2f, 15, 150);
                }
            }
            else
            {
                using (SolidBrush eb = new SolidBrush(eyeDark))
                using (SolidBrush wb = new SolidBrush(Color.White))
                using (SolidBrush tear = new SolidBrush(Color.FromArgb(175, 147, 197, 253)))
                {
                    g.FillEllipse(eb, -9.4f, headY - 4.4f, 6.8f, 7.2f);
                    g.FillEllipse(eb, 2.6f, headY - 4.4f, 6.8f, 7.2f);
                    g.FillEllipse(wb, -8.2f, headY - 3.4f, 2.6f, 2.6f);
                    g.FillEllipse(wb, 3.8f, headY - 3.4f, 2.6f, 2.6f);
                    g.FillEllipse(tear, -4.8f, headY + 0.4f, 1.8f, 1.8f);
                    g.FillEllipse(tear, 7.2f, headY + 0.4f, 1.8f, 1.8f);
                }
            }

            // Жалобные бровки
            using (Pen bp = new Pen(outline, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(bp, -9.2f, headY - 5.8f, -3.5f, headY - 7.4f);
                g.DrawLine(bp, 3.5f, headY - 7.4f, 9.2f, headY - 5.8f);
            }

            // Розовый носик и маленький грустный ротик
            using (SolidBrush nb = new SolidBrush(earPink))
                g.FillEllipse(nb, -1.7f, headY + 2.4f, 3.4f, 2.3f);
            using (Pen mp = new Pen(outline, 1.15f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(mp, -3.0f, headY + 5.2f, 6f, 3.4f, 200, 140);

            // Маленькая плавающая капелька вздоха возле ушка
            float dropBob = (float)Math.Sin(sadSighTimer * 3.2f) * 1.8f;
            using (SolidBrush db = new SolidBrush(Color.FromArgb(190, 125, 211, 252)))
            using (GraphicsPath dp = new GraphicsPath())
            {
                float dx = -15.5f;
                float dy = headY - 12f + dropBob;
                dp.AddBezier(dx, dy - 4.5f, dx - 3f, dy, dx - 2.4f, dy + 3.2f, dx, dy + 3.2f);
                dp.AddBezier(dx, dy + 3.2f, dx + 2.4f, dy + 3.2f, dx + 3f, dy, dx, dy - 4.5f);
                g.FillPath(db, dp);
            }
        }

        /// <summary>
        /// Котик анфас — жалобный взгляд прямо в экран перед взрывом (без изменения цвета).
        /// </summary>
        void DrawCatFrontStare(Graphics g, ThemePalette p)
        {
            Color fur = p.IsDark ? Color.FromArgb(245, 247, 250) : Color.FromArgb(46, 52, 66);
            Color outline = p.IsDark ? Color.FromArgb(78, 92, 112) : Color.FromArgb(16, 20, 30);
            Color earPink = Color.FromArgb(244, 143, 177);
            Color eyeDark = Color.FromArgb(18, 22, 32);
            Color blush = Color.FromArgb(110, 244, 114, 182);

            // Сидящее тельце анфас
            using (SolidBrush fb = new SolidBrush(fur))
            using (Pen op = new Pen(outline, 1.35f))
            {
                RectangleF body = new RectangleF(-12f, -4f, 24f, 20f);
                g.FillEllipse(fb, body);
                g.DrawEllipse(op, body);

                // Передние лапки скромно вместе
                g.FillEllipse(fb, -9f, 9f, 7.5f, 7.5f); g.DrawEllipse(op, -9f, 9f, 7.5f, 7.5f);
                g.FillEllipse(fb, 1.5f, 9f, 7.5f, 7.5f); g.DrawEllipse(op, 1.5f, 9f, 7.5f, 7.5f);
            }

            // Голова с жалобно опущенными в стороны ушками
            float headY = -14f;
            PointF[] leftEar = { new PointF(-12f, headY - 2f), new PointF(-19f, headY - 10f), new PointF(-4f, headY - 10f) };
            PointF[] rightEar = { new PointF(4f, headY - 10f), new PointF(19f, headY - 10f), new PointF(12f, headY - 2f) };

            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush pb = new SolidBrush(earPink))
            using (Pen op = new Pen(outline, 1.35f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(fb, leftEar); g.DrawPolygon(op, leftEar);
                g.FillPolygon(fb, rightEar); g.DrawPolygon(op, rightEar);
                g.FillPolygon(pb, new[] { new PointF(-11f, headY - 3.5f), new PointF(-16f, headY - 8.5f), new PointF(-6f, headY - 8.5f) });
                g.FillPolygon(pb, new[] { new PointF(6f, headY - 8.5f), new PointF(16f, headY - 8.5f), new PointF(11f, headY - 3.5f) });

                RectangleF head = new RectangleF(-14f, headY - 11.5f, 28f, 22f);
                g.FillEllipse(fb, head);
                g.DrawEllipse(op, head);
            }

            using (SolidBrush bb = new SolidBrush(blush))
            {
                g.FillEllipse(bb, -11.5f, headY + 1.5f, 5.0f, 3.0f);
                g.FillEllipse(bb, 6.5f, headY + 1.5f, 5.0f, 3.0f);
            }

            // Большие жалобные блестящие глазки с двойными «слезливыми» бликами
            using (SolidBrush eb = new SolidBrush(eyeDark))
            using (SolidBrush wb = new SolidBrush(Color.White))
            using (SolidBrush tear = new SolidBrush(Color.FromArgb(165, 186, 230, 253)))
            {
                g.FillEllipse(eb, -9.8f, headY - 5.2f, 7.8f, 8.2f);
                g.FillEllipse(eb, 2.0f, headY - 5.2f, 7.8f, 8.2f);

                // Крупные верхние блики (эффект «глаз кота из Шрека»)
                g.FillEllipse(wb, -8.4f, headY - 4.0f, 3.0f, 3.0f);
                g.FillEllipse(wb, 3.4f, headY - 4.0f, 3.0f, 3.0f);
                // Маленькие нижние «влажные» блики
                g.FillEllipse(tear, -4.6f, headY + 0.3f, 1.9f, 1.9f);
                g.FillEllipse(tear, 7.2f, headY + 0.3f, 1.9f, 1.9f);
            }

            // Жалобно приподнятые внутренние бровки
            using (Pen bp = new Pen(outline, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(bp, -9.5f, headY - 6.8f, -3.5f, headY - 8.6f);
                g.DrawLine(bp, 3.5f, headY - 8.6f, 9.5f, headY - 6.8f);
            }

            // Розовый носик и маленький грустный ротик (дуга вниз)
            using (SolidBrush nb = new SolidBrush(earPink))
                g.FillEllipse(nb, -1.8f, headY + 2.6f, 3.6f, 2.4f);
            using (Pen mp = new Pen(outline, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(mp, -3.5f, headY + 5.6f, 7f, 4f, 200, 140);

            // Усики (слегка опущены вниз)
            using (Pen wp = new Pen(Color.FromArgb(165, outline), 0.95f))
            {
                g.DrawLine(wp, -10f, headY + 2.5f, -17.5f, headY + 3.5f);
                g.DrawLine(wp, -10f, headY + 4.8f, -17.5f, headY + 7.0f);
                g.DrawLine(wp, 10f, headY + 2.5f, 17.5f, headY + 3.5f);
                g.DrawLine(wp, 10f, headY + 4.8f, 17.5f, headY + 7.0f);
            }
        }

        void DrawCat(Graphics g, ThemePalette p)
        {
            Color fur = p.IsDark ? Color.FromArgb(245, 247, 250) : Color.FromArgb(46, 52, 66);
            Color furShade = p.IsDark ? Color.FromArgb(208, 218, 230) : Color.FromArgb(64, 74, 92);
            Color outline = p.IsDark ? Color.FromArgb(78, 92, 112) : Color.FromArgb(16, 20, 30);
            Color earPink = Color.FromArgb(244, 143, 177);
            Color eyeCol = p.IsDark ? Color.FromArgb(24, 30, 42) : Color.FromArgb(16, 22, 34);
            Color irisGlow = p.IsDark ? Color.FromArgb(90, 56, 189, 248) : Color.FromArgb(170, 56, 189, 248);
            Color blush = Color.FromArgb(115, 244, 114, 182);

            bool grabbed = state == CatState.Grabbed || state == CatState.ThrownOut;
            bool jumping = state == CatState.Jumping || state == CatState.Emerging;

            // 1. Пушистый хвостик
            float wag = (float)Math.Sin(tailPhase) * (state == CatState.Crouching ? 9f : 5.5f);
            using (Pen tailPen = new Pen(fur, 4.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (Pen tailOut = new Pen(outline, 6.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                PointF[] tailPts = grabbed
                    ? new[] { new PointF(-10f, 8f), new PointF(-15f, 18f), new PointF(-9f, 24f) }
                    : new[] { new PointF(-13f, 2f), new PointF(-24f, -4f + wag * 0.5f), new PointF(-20f, -17f + wag) };
                g.DrawCurve(tailOut, tailPts, 0.7f);
                g.DrawCurve(tailPen, tailPts, 0.7f);
            }

            // 2. Дальние лапки (рисуются за телом, чтобы при ходьбе были видны все 4 лапы)
            float legSwing = (state == CatState.Roaming && patPauseTimer <= 0f) ? (float)Math.Sin(walkCycle) * 4.5f : 0f;
            using (SolidBrush fb = new SolidBrush(furShade))
            using (Pen op = new Pen(outline, 1.3f))
            {
                if (grabbed)
                {
                    g.FillEllipse(fb, -9f, 14f, 6f, 11f);
                    g.DrawEllipse(op, -9f, 14f, 6f, 11f);
                    g.FillEllipse(fb, 3f, 15f, 6f, 11f);
                    g.DrawEllipse(op, 3f, 15f, 6f, 11f);
                }
                else if (!jumping)
                {
                    // Дальняя задняя и дальняя передняя лапки в противофазе
                    g.FillEllipse(fb, -7.8f + legSwing, 9.2f, 6.8f, 7.8f);
                    g.DrawEllipse(op, -7.8f + legSwing, 9.2f, 6.8f, 7.8f);
                    g.FillEllipse(fb, 2.0f - legSwing, 9.2f, 6.8f, 7.8f);
                    g.DrawEllipse(op, 2.0f - legSwing, 9.2f, 6.8f, 7.8f);
                }
            }

            // 3. Тело + мягкий пушистый воротничок-грудка
            RectangleF bodyRect = grabbed
                ? new RectangleF(-11.5f, -10f, 23f, 28f)
                : new RectangleF(-15f, -5f, 30f, 18.2f);
            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush puff = new SolidBrush(p.IsDark ? Color.White : Color.FromArgb(62, 70, 86)))
            using (Pen op = new Pen(outline, 1.35f))
            {
                g.FillEllipse(fb, bodyRect);
                g.DrawEllipse(op, bodyRect);
                if (!grabbed)
                    g.FillEllipse(puff, 2f, -2f, 11f, 9f);
            }

            // 4. Ближние лапки (при обычной ходьбе обе лапы спереди, при прыжке — обе задние вытянуты назад)
            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush fbBack = new SolidBrush(furShade))
            using (Pen op = new Pen(outline, 1.3f))
            {
                if (grabbed)
                {
                    g.FillEllipse(fb, -13f, -2f, 6f, 11f);
                    g.DrawEllipse(op, -13f, -2f, 6f, 11f);
                    g.FillEllipse(fb, 7f, -2f, 6f, 11f);
                    g.DrawEllipse(op, 7f, -2f, 6f, 11f);
                }
                else if (jumping)
                {
                    g.FillEllipse(fbBack, -18f, 5.5f, 10f, 6.2f);
                    g.DrawEllipse(op, -18f, 5.5f, 10f, 6.2f);
                    g.FillEllipse(fb, -15f, 7.5f, 10f, 6.2f);
                    g.DrawEllipse(op, -15f, 7.5f, 10f, 6.2f);
                }
                else
                {
                    // Ближняя задняя и ближняя передняя лапки
                    g.FillEllipse(fb, -12.5f - legSwing, 9.8f, 7.2f, 8.0f);
                    g.DrawEllipse(op, -12.5f - legSwing, 9.8f, 7.2f, 8.0f);
                    g.FillEllipse(fb, 6.2f + legSwing, 9.8f, 7.2f, 8.0f);
                    g.DrawEllipse(op, 6.2f + legSwing, 9.8f, 7.2f, 8.0f);
                }
            }

            // 5. Круглая милая мордочка и ушки + мягкие тигровые полоски на лобике
            float headX = grabbed ? 0f : 9f;
            float headY = grabbed ? -16f : -12f;

            PointF[] leftEar = { new PointF(headX - 11f, headY - 3.5f), new PointF(headX - 13f, headY - 17.5f), new PointF(headX - 2.5f, headY - 10f) };
            PointF[] rightEar = { new PointF(headX + 2.5f, headY - 10f), new PointF(headX + 11.5f, headY - 17.5f), new PointF(headX + 12f, headY - 3.5f) };
            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush pb = new SolidBrush(earPink))
            using (SolidBrush stripe = new SolidBrush(furShade))
            using (Pen op = new Pen(outline, 1.35f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(fb, leftEar); g.DrawPolygon(op, leftEar);
                g.FillPolygon(fb, rightEar); g.DrawPolygon(op, rightEar);
                g.FillPolygon(pb, new[] { new PointF(headX - 9.5f, headY - 5.5f), new PointF(headX - 11f, headY - 13.5f), new PointF(headX - 4.2f, headY - 9.5f) });
                g.FillPolygon(pb, new[] { new PointF(headX + 4.2f, headY - 9.5f), new PointF(headX + 9.5f, headY - 13.5f), new PointF(headX + 10f, headY - 5.5f) });

                RectangleF headRect = new RectangleF(headX - 13f, headY - 11.5f, 26f, 21.5f);
                g.FillEllipse(fb, headRect);
                g.DrawEllipse(op, headRect);

                // Нежные полосочки на лобике
                g.FillEllipse(stripe, headX - 0.8f, headY - 11f, 2.0f, 3.8f);
                g.FillEllipse(stripe, headX - 3.6f, headY - 10.3f, 1.7f, 3.0f);
                g.FillEllipse(stripe, headX + 2.2f, headY - 10.3f, 1.7f, 3.0f);
            }

            // Румянец на щёчках
            using (SolidBrush bb = new SolidBrush(blush))
            {
                g.FillEllipse(bb, headX - 10.5f, headY + 0.6f, 4.6f, 2.8f);
                g.FillEllipse(bb, headX + 6.2f, headY + 0.6f, 4.6f, 2.8f);
            }

            // 6. Выразительные глазки и мордочка
            if (patAnimTimer > 0f)
            {
                using (Pen ep = new Pen(outline, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(ep, headX - 7.5f, headY - 4.2f, 5.8f, 5f, 190, 160);
                    g.DrawArc(ep, headX + 2.4f, headY - 4.2f, 5.8f, 5f, 190, 160);
                }
            }
            else if (grabbed)
            {
                using (SolidBrush eb = new SolidBrush(eyeCol))
                using (SolidBrush ib = new SolidBrush(irisGlow))
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    g.FillEllipse(eb, headX - 7.4f, headY - 5.2f, 5.6f, 5.8f);
                    g.FillEllipse(eb, headX + 2.0f, headY - 5.2f, 5.6f, 5.8f);
                    g.FillEllipse(ib, headX - 6.6f, headY - 2.6f, 4.0f, 2.6f);
                    g.FillEllipse(ib, headX + 2.8f, headY - 2.6f, 4.0f, 2.6f);
                    g.FillEllipse(wb, headX - 6.0f, headY - 4.3f, 2.1f, 2.1f);
                    g.FillEllipse(wb, headX + 3.4f, headY - 4.3f, 2.1f, 2.1f);
                }
            }
            else if (blinkLeft > 0f)
            {
                using (Pen ep = new Pen(outline, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(ep, headX - 6.8f, headY - 2f, headX - 2f, headY - 2f);
                    g.DrawLine(ep, headX + 3f, headY - 2f, headX + 7.8f, headY - 2f);
                }
            }
            else
            {
                using (SolidBrush eb = new SolidBrush(eyeCol))
                using (SolidBrush ib = new SolidBrush(irisGlow))
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    g.FillEllipse(eb, headX - 6.6f, headY - 4.6f, 4.8f, 5.2f);
                    g.FillEllipse(eb, headX + 3.2f, headY - 4.6f, 4.8f, 5.2f);
                    g.FillEllipse(ib, headX - 5.8f, headY - 2.2f, 3.2f, 2.2f);
                    g.FillEllipse(ib, headX + 4.0f, headY - 2.2f, 3.2f, 2.2f);
                    g.FillEllipse(wb, headX - 5.4f, headY - 3.9f, 1.8f, 1.8f);
                    g.FillEllipse(wb, headX + 4.4f, headY - 3.9f, 1.8f, 1.8f);
                    g.FillEllipse(wb, headX - 3.6f, headY - 1.2f, 1.0f, 1.0f);
                    g.FillEllipse(wb, headX + 6.2f, headY - 1.2f, 1.0f, 1.0f);
                }
            }

            // Розовый носик и милый ротик «ω»
            using (SolidBrush nb = new SolidBrush(earPink))
                g.FillEllipse(nb, headX - 0.6f, headY + 0.5f, 3.4f, 2.4f);
            using (Pen mp = new Pen(outline, 1.05f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(mp, headX - 1.8f, headY + 2.4f, 2.9f, 2.3f, 10, 165);
                g.DrawArc(mp, headX + 1.0f, headY + 2.4f, 2.9f, 2.3f, 5, 165);
            }

            // Усики
            using (Pen wp = new Pen(Color.FromArgb(145, outline), 0.9f))
            {
                g.DrawLine(wp, headX - 8.5f, headY + 1f, headX - 15.5f, headY - 0.4f);
                g.DrawLine(wp, headX - 8.5f, headY + 3f, headX - 15.5f, headY + 4.2f);
                g.DrawLine(wp, headX + 9.5f, headY + 1f, headX + 16.5f, headY - 0.4f);
                g.DrawLine(wp, headX + 9.5f, headY + 3f, headX + 16.5f, headY + 4.2f);
            }

            // Передние лапки в прыжке рисуются поверх головы/тела, чтобы никогда не пропадали
            if (jumping)
            {
                using (SolidBrush fb = new SolidBrush(fur))
                using (SolidBrush fbBack = new SolidBrush(furShade))
                using (Pen op = new Pen(outline, 1.3f))
                {
                    GraphicsState p1 = g.Save();
                    g.TranslateTransform(18f, -6f);
                    g.RotateTransform(-34f);
                    g.FillEllipse(fbBack, -5.5f, -3.2f, 11f, 6.4f);
                    g.DrawEllipse(op, -5.5f, -3.2f, 11f, 6.4f);
                    g.Restore(p1);

                    GraphicsState p2 = g.Save();
                    g.TranslateTransform(16f, 2f);
                    g.RotateTransform(-18f);
                    g.FillEllipse(fb, -5.5f, -3.2f, 11f, 6.4f);
                    g.DrawEllipse(op, -5.5f, -3.2f, 11f, 6.4f);
                    g.Restore(p2);
                }
            }
        }

        internal static void DrawHeart(Graphics g, float cx, float cy, float size, Color color)
        {
            using (SolidBrush b = new SolidBrush(color))
            using (GraphicsPath path = new GraphicsPath())
            {
                float s = size;
                path.AddBezier(cx, cy + s * 0.6f, cx - s * 1.2f, cy - s * 0.2f, cx - s * 0.6f, cy - s * 1.1f, cx, cy - s * 0.35f);
                path.AddBezier(cx, cy - s * 0.35f, cx + s * 0.6f, cy - s * 1.1f, cx + s * 1.2f, cy - s * 0.2f, cx, cy + s * 0.6f);
                g.FillPath(b, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
                clock.Stop();
                surface.Dispose();
                CatSoundPlayer.Shutdown();
            }
            base.Dispose(disposing);
        }
    }
}
