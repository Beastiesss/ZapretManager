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
            public string ExtractedPath;
            public int Slot;

            public SoundChannel(string resourceSuffix, string prefix, int poolSize)
            {
                ResourceSuffix = resourceSuffix;
                Prefix = prefix;
                PoolSize = poolSize;
            }
        }

        static readonly object sync = new object();
        static readonly SoundChannel chPat = new SoundChannel("pat_pat.mp3", "zm_pat_", 3);
        static readonly SoundChannel chPop = new SoundChannel("pop_bubble.mp3", "zm_pop_", 3);
        static readonly SoundChannel chBoom = new SoundChannel("cat_boom.mp3", "zm_boom_", 2);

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
                    mciSendStringW("play " + alias + " from 0", null, 0, IntPtr.Zero);
                }
                catch { }
            }
        }

        public static void PlayPat() { PlayChannel(chPat); }
        public static void PlayBubblePop() { PlayChannel(chPop); }
        public static void PlayBoom() { PlayChannel(chBoom); }

        public static void Shutdown()
        {
            lock (sync)
            {
                foreach (SoundChannel ch in new[] { chPat, chPop, chBoom })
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
    /// Фиксированная коробочка внизу боковой панели (над футером статуса) в стиле текущей темы.
    /// После 20–35 кликов ЛКМ (на темах с летающими точками) открывает крышечку и выпускает котика.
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
            Height = 56;
            Dock = DockStyle.Bottom;
            Cursor = Cursors.Hand;
            threshold = rng.Next(20, 36); // 20..35 нажатий

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnim(); };
        }

        public void CloseBox()
        {
            IsOpen = false;
            dropHighlight = false;
            clicks = 0;
            threshold = rng.Next(20, 36);
            lidTarget = 0f;
            if (!animTimer.Enabled) animTimer.Start();
            Invalidate();
        }

        public Point GetBoxTopScreenPoint()
        {
            return PointToScreen(new Point(Width / 2, Height / 2 - 4));
        }

        public Rectangle GetScreenDropRect()
        {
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
            if (e.Button != MouseButtons.Left) return;

            shakeAmp = 1f;
            shakePhase = 0f;
            if (!animTimer.Enabled) animTimer.Start();

            if (IsOpen) return;
            if (!Theme.Current.HasParticles) return;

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

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(p.BgSidebar);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float cx = Width / 2f;
            float cy = Height / 2f + 4f;

            // Подсветка зоны посадки, когда котика несут за шкирку к коробочке
            if (dropHighlight)
            {
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(46, p.Accent)))
                    g.FillEllipse(glow, cx - 34f, cy - 22f, 68f, 44f);
                using (Pen dash = new Pen(p.Accent, 1.4f) { DashStyle = DashStyle.Dash })
                    g.DrawEllipse(dash, cx - 32f, cy - 20f, 64f, 40f);
            }

            float shakeX = (float)Math.Sin(shakePhase) * 3.5f * shakeAmp;
            float shakeRot = (float)Math.Sin(shakePhase) * 8f * shakeAmp;

            GraphicsState st = g.Save();
            g.TranslateTransform(cx + shakeX, cy);
            g.RotateTransform(shakeRot);

            // Палитра коробочки в стиле текущей темы (тёмная / светлая)
            Color boxFront = p.IsDark
                ? (hovered || dropHighlight ? Color.FromArgb(42, 50, 66) : Color.FromArgb(30, 36, 48))
                : (hovered || dropHighlight ? Color.FromArgb(224, 232, 242) : Color.FromArgb(236, 241, 248));
            Color boxFlap = p.IsDark
                ? (hovered || dropHighlight ? Color.FromArgb(52, 62, 82) : Color.FromArgb(38, 46, 62))
                : (hovered || dropHighlight ? Color.FromArgb(212, 222, 236) : Color.FromArgb(226, 234, 244));
            Color boxInside = p.IsDark ? Color.FromArgb(14, 18, 25) : Color.FromArgb(186, 198, 214);
            Color boxOutline = (hovered || dropHighlight) ? p.Accent : p.Border;
            Color tapeColor = Color.FromArgb(hovered || dropHighlight ? 220 : 145, p.Accent);

            float bw = 42f;
            float bh = 26f;
            RectangleF body = new RectangleF(-bw / 2f, -bh / 2f + 3f, bw, bh);

            // Внутренность открытой коробочки
            if (lidOpen > 0.05f || dropHighlight)
            {
                using (SolidBrush ib = new SolidBrush(boxInside))
                    g.FillRectangle(ib, body.X + 1.5f, body.Y - 3.5f, body.Width - 3f, 7f);
            }

            // Левый и правый клапаны крышки
            float openAngle = Math.Max(lidOpen, dropHighlight ? 0.92f : 0f) * 118f;
            float flapW = bw / 2f;
            float flapH = 6.5f;

            // Левый клапан
            GraphicsState fl = g.Save();
            g.TranslateTransform(body.Left, body.Top);
            g.RotateTransform(-openAngle);
            using (SolidBrush fb = new SolidBrush(boxFlap))
                g.FillRectangle(fb, 0f, -flapH, flapW, flapH);
            using (Pen fp = new Pen(boxOutline, 1.15f))
                g.DrawRectangle(fp, 0f, -flapH, flapW, flapH);
            g.Restore(fl);

            // Правый клапан
            GraphicsState fr = g.Save();
            g.TranslateTransform(body.Right, body.Top);
            g.RotateTransform(openAngle);
            using (SolidBrush fb = new SolidBrush(boxFlap))
                g.FillRectangle(fb, -flapW, -flapH, flapW, flapH);
            using (Pen fp = new Pen(boxOutline, 1.15f))
                g.DrawRectangle(fp, -flapW, -flapH, flapW, flapH);
            g.Restore(fr);

            // Передняя стенка коробочки
            using (SolidBrush bb = new SolidBrush(boxFront))
                g.FillRectangle(bb, body);
            // Акцентная полоска-пломба в цвет темы
            using (SolidBrush tb = new SolidBrush(tapeColor))
                g.FillRectangle(tb, -4f, body.Top + 0.5f, 8f, 10f);
            using (Pen op = new Pen(boxOutline, 1.25f))
                g.DrawRectangle(op, body.X, body.Y, body.Width, body.Height);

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
    /// - выпрыгивает из фиксированной коробочки на темах с летающими точками («Сеть»);
    /// - бегает, приседает и прыгает за ближайшими точками, лопая их со звуком пузырька и взрывом на частицы;
    /// - останавливается при поглаживании (клик ЛКМ → сердечки + звук pat-pat-pat-pat);
    /// - при 100 кликах смотрит прямо в экран 2 секунды, начинает сильно трястись и взрывается со звуком
    ///   и облаком частиц, после чего из коробочки можно достать нового котика;
    /// - при удержании и перетаскивании ЛКМ берётся за шкирку и может быть посажен обратно в коробочку.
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
            Grabbed,
            ReturningToBox,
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
            if (!Theme.Current.HasParticles && (state != CatState.Hidden || box.IsOpen))
            {
                state = CatState.Hidden;
                patCount = 0;
                hearts.Clear();
                animTimer.Stop();
                clock.Stop();
                if (Visible) Hide();
                box.CloseBox();
            }
            else if (state != CatState.Hidden)
            {
                RenderFrame();
            }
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
            if (ownerForm.IsDisposed || !ownerForm.Visible || ownerForm.WindowState == FormWindowState.Minimized) return;
            Point boxScreen = box.GetBoxTopScreenPoint();
            Point boxClient = ownerForm.PointToClient(boxScreen);

            catX = boxClient.X;
            catY = boxClient.Y;
            vx = 205f;
            vy = -270f;
            facing = 1;
            scale = 0.25f;
            squash = 1.15f;
            swayAngle = 0f;
            swayVel = 0f;
            patCount = 0;
            patPauseTimer = 0f;
            patAnimTimer = 0f;
            doomTimer = 0f;
            state = CatState.Emerging;
            hearts.Clear();

            if (!Visible) Show();
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (!animTimer.Enabled) animTimer.Start();
            RenderFrame();
        }

        void ClampToFloor()
        {
            if (ownerForm.IsDisposed || state == CatState.Hidden) return;
            float maxX = Math.Max(100f, ownerForm.ClientSize.Width - 52f);
            catX = Math.Max(52f, Math.Min(maxX, catX));
            if (state == CatState.Roaming || state == CatState.Crouching || state == CatState.Staring || state == CatState.Shaking)
                catY = FloorY;
        }

        void OnCatMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (state == CatState.Hidden || state == CatState.ReturningToBox || state == CatState.Staring || state == CatState.Shaking) return;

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

                box.DropHighlight = box.GetScreenDropRect().Contains(cur);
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
                bool overBox = box.GetScreenDropRect().Contains(cur);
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
            vx = 0f;
            if (state == CatState.Crouching) state = CatState.Roaming;

            if (patCount >= ExplodeClickCount)
            {
                // 100-й клик → котик смотрит прямо в экран 2 секунды, затем сильно трясётся и взрывается!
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
            ThemePalette p = Theme.Current;
            Color fur = p.IsDark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(34, 40, 52);
            Color earPink = Color.FromArgb(244, 143, 177);

            CatSoundPlayer.PlayBoom();
            if (field != null)
                field.SpawnCatExplosion(catX, catY - 14f, fur, earPink, p.Accent);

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
                        roamTargetX = Math.Min(maxX, catX + 140f);
                        state = CatState.Roaming;
                    }
                    break;

                case CatState.Roaming:
                    catY = floor;

                    // Если котика только что трогали/гладили — стоит на месте и наслаждается
                    if (patPauseTimer > 0f)
                        break;

                    // Ищем ближайшую летающую точку
                    if (huntCooldown <= 0f && field != null && field.Enabled)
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
                    // 1.4 секунды нарастающей сильной тряски и раздувания перед взрывом
                    catY = floor;
                    doomTimer += dt;
                    if (doomTimer >= 1.4f)
                    {
                        DetonateCat();
                        return;
                    }
                    break;
            }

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
                float dangerTint = 0f;

                if (state == CatState.Shaking)
                {
                    float t = Math.Min(1f, doomTimer / 1.4f);
                    float amp = 2.5f + t * 11.5f;
                    shakeOx = (float)((rng.NextDouble() * 2.0 - 1.0) * amp);
                    shakeOy = (float)((rng.NextDouble() * 2.0 - 1.0) * amp);
                    shakeSwell = 1f + t * 0.28f;
                    dangerTint = t;
                }

                g.TranslateTransform(CanvasSize / 2f + shakeOx, CanvasSize / 2f + 14f + shakeOy);

                if (state == CatState.Grabbed)
                {
                    g.TranslateTransform(0f, -30f);
                    g.RotateTransform(swayAngle);
                    g.TranslateTransform(0f, 30f);
                }

                bool frontFacing = (state == CatState.Staring || state == CatState.Shaking);
                float sx = scale * BaseCatScale * shakeSwell * (2f - squash) * (frontFacing ? 1f : facing);
                float sy = scale * BaseCatScale * shakeSwell * squash;
                if (patAnimTimer > 0f)
                {
                    float bounce = (float)Math.Abs(Math.Sin(patAnimTimer * 24f)) * 0.14f;
                    sy *= (1f - bounce);
                    sx *= (1f + bounce * 0.6f);
                }
                g.ScaleTransform(sx, sy);

                if (frontFacing)
                    DrawCatFrontStare(g, p, dangerTint);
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

        static Color LerpColor(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        /// <summary>
        /// Котик анфас — смотрит прямо в экран перед взрывом (при 100 кликах).
        /// </summary>
        void DrawCatFrontStare(Graphics g, ThemePalette p, float dangerTint)
        {
            Color baseFur = p.IsDark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(34, 40, 52);
            Color fur = dangerTint > 0.01f ? LerpColor(baseFur, Color.FromArgb(255, 110, 96), dangerTint * 0.65f) : baseFur;
            Color outline = p.IsDark ? Color.FromArgb(71, 85, 105) : Color.FromArgb(15, 19, 28);
            Color earPink = Color.FromArgb(244, 143, 177);
            Color eyeCol = dangerTint > 0.2f ? Color.FromArgb(220, 38, 38) : (p.IsDark ? Color.FromArgb(18, 22, 32) : Color.FromArgb(56, 189, 248));

            // Сидящее тельце анфас
            using (SolidBrush fb = new SolidBrush(fur))
            using (Pen op = new Pen(outline, 1.4f))
            {
                RectangleF body = new RectangleF(-12f, -4f, 24f, 20f);
                g.FillEllipse(fb, body);
                g.DrawEllipse(op, body);

                // Передние лапки вместе
                g.FillEllipse(fb, -9f, 9f, 7.5f, 7.5f); g.DrawEllipse(op, -9f, 9f, 7.5f, 7.5f);
                g.FillEllipse(fb, 1.5f, 9f, 7.5f, 7.5f); g.DrawEllipse(op, 1.5f, 9f, 7.5f, 7.5f);
            }

            // Симметричная голова анфас
            float headY = -14f;
            PointF[] leftEar = { new PointF(-12f, headY - 3f), new PointF(-14f, headY - 17f), new PointF(-3f, headY - 10f) };
            PointF[] rightEar = { new PointF(3f, headY - 10f), new PointF(14f, headY - 17f), new PointF(12f, headY - 3f) };

            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush pb = new SolidBrush(earPink))
            using (Pen op = new Pen(outline, 1.4f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(fb, leftEar); g.DrawPolygon(op, leftEar);
                g.FillPolygon(fb, rightEar); g.DrawPolygon(op, rightEar);
                g.FillPolygon(pb, new[] { new PointF(-10.5f, headY - 5f), new PointF(-12f, headY - 13.5f), new PointF(-5f, headY - 9f) });
                g.FillPolygon(pb, new[] { new PointF(5f, headY - 9f), new PointF(12f, headY - 13.5f), new PointF(10.5f, headY - 5f) });

                RectangleF head = new RectangleF(-13.5f, headY - 11.5f, 27f, 22f);
                g.FillEllipse(fb, head);
                g.DrawEllipse(op, head);
            }

            // Пристальный взгляд прямо в камеру (большие круглые глаза + зрачки по центру)
            using (SolidBrush wb = new SolidBrush(Color.White))
            using (SolidBrush eb = new SolidBrush(eyeCol))
            using (Pen op = new Pen(outline, 1f))
            {
                g.FillEllipse(wb, -9.5f, headY - 5.5f, 7.5f, 7.5f);
                g.DrawEllipse(op, -9.5f, headY - 5.5f, 7.5f, 7.5f);
                g.FillEllipse(wb, 2.0f, headY - 5.5f, 7.5f, 7.5f);
                g.DrawEllipse(op, 2.0f, headY - 5.5f, 7.5f, 7.5f);

                float pupilSize = dangerTint > 0.01f ? Math.Max(2.0f, 4.4f - dangerTint * 2.0f) : 4.4f;
                float pOff = (7.5f - pupilSize) / 2f;
                g.FillEllipse(eb, -9.5f + pOff, headY - 5.5f + pOff, pupilSize, pupilSize);
                g.FillEllipse(eb, 2.0f + pOff, headY - 5.5f + pOff, pupilSize, pupilSize);
            }

            // Носик и серьёзный ротик
            using (SolidBrush nb = new SolidBrush(earPink))
                g.FillEllipse(nb, -1.8f, headY + 2.2f, 3.6f, 2.5f);
            using (Pen mp = new Pen(outline, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(mp, -3.5f, headY + 6.5f, 3.5f, headY + 6.5f);

            // Усики
            using (Pen wp = new Pen(Color.FromArgb(165, outline), 0.95f))
            {
                g.DrawLine(wp, -10f, headY + 2f, -18f, headY + 1f);
                g.DrawLine(wp, -10f, headY + 4.5f, -18f, headY + 5.5f);
                g.DrawLine(wp, 10f, headY + 2f, 18f, headY + 1f);
                g.DrawLine(wp, 10f, headY + 4.5f, 18f, headY + 5.5f);
            }
        }

        void DrawCat(Graphics g, ThemePalette p)
        {
            Color fur = p.IsDark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(34, 40, 52);
            Color furShade = p.IsDark ? Color.FromArgb(203, 213, 225) : Color.FromArgb(52, 62, 78);
            Color outline = p.IsDark ? Color.FromArgb(71, 85, 105) : Color.FromArgb(15, 19, 28);
            Color earPink = Color.FromArgb(244, 143, 177);
            Color eyeCol = p.IsDark ? Color.FromArgb(24, 30, 42) : Color.FromArgb(56, 189, 248);

            bool grabbed = state == CatState.Grabbed;
            bool jumping = state == CatState.Jumping || state == CatState.Emerging;

            // 1. Хвост
            float wag = (float)Math.Sin(tailPhase) * (state == CatState.Crouching ? 9f : 5.5f);
            using (Pen tailPen = new Pen(fur, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (Pen tailOut = new Pen(outline, 6.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                PointF[] tailPts = grabbed
                    ? new[] { new PointF(-10f, 8f), new PointF(-15f, 18f), new PointF(-9f, 24f) }
                    : new[] { new PointF(-13f, 2f), new PointF(-24f, -4f + wag * 0.5f), new PointF(-21f, -16f + wag) };
                g.DrawCurve(tailOut, tailPts, 0.7f);
                g.DrawCurve(tailPen, tailPts, 0.7f);
            }

            // 2. Задние лапки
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
                else
                {
                    g.FillEllipse(fb, -11f - legSwing, 8f, 8f, 8f);
                    g.DrawEllipse(op, -11f - legSwing, 8f, 8f, 8f);
                }
            }

            // 3. Тело
            RectangleF bodyRect = grabbed
                ? new RectangleF(-11f, -10f, 22f, 28f)
                : new RectangleF(-15f, -5f, 30f, 19f);
            using (SolidBrush fb = new SolidBrush(fur))
            using (Pen op = new Pen(outline, 1.4f))
            {
                g.FillEllipse(fb, bodyRect);
                g.DrawEllipse(op, bodyRect);
            }

            // 4. Передние лапки
            using (SolidBrush fb = new SolidBrush(fur))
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
                    g.FillEllipse(fb, 11f, -16f, 11f, 6f);
                    g.DrawEllipse(op, 11f, -16f, 11f, 6f);
                    g.FillEllipse(fb, -14f, 6f, 9f, 6f);
                    g.DrawEllipse(op, -14f, 6f, 9f, 6f);
                }
                else
                {
                    g.FillEllipse(fb, 5f + legSwing, 8f, 8f, 8f);
                    g.DrawEllipse(op, 5f + legSwing, 8f, 8f, 8f);
                }
            }

            // 5. Голова и ушки
            float headX = grabbed ? 0f : 9f;
            float headY = grabbed ? -16f : -12f;

            PointF[] leftEar = { new PointF(headX - 10f, headY - 4f), new PointF(headX - 12f, headY - 17f), new PointF(headX - 2f, headY - 10f) };
            PointF[] rightEar = { new PointF(headX + 2f, headY - 10f), new PointF(headX + 10f, headY - 17f), new PointF(headX + 11f, headY - 4f) };
            using (SolidBrush fb = new SolidBrush(fur))
            using (SolidBrush pb = new SolidBrush(earPink))
            using (Pen op = new Pen(outline, 1.4f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(fb, leftEar); g.DrawPolygon(op, leftEar);
                g.FillPolygon(fb, rightEar); g.DrawPolygon(op, rightEar);
                g.FillPolygon(pb, new[] { new PointF(headX - 9f, headY - 6f), new PointF(headX - 10.5f, headY - 13.5f), new PointF(headX - 4f, headY - 9.5f) });
                g.FillPolygon(pb, new[] { new PointF(headX + 4f, headY - 9.5f), new PointF(headX + 9f, headY - 13.5f), new PointF(headX + 9.5f, headY - 6f) });

                RectangleF headRect = new RectangleF(headX - 12f, headY - 11f, 24f, 21f);
                g.FillEllipse(fb, headRect);
                g.DrawEllipse(op, headRect);
            }

            // 6. Глазки и мордочка
            if (patAnimTimer > 0f)
            {
                using (Pen ep = new Pen(eyeCol, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(ep, headX - 7f, headY - 4f, 5.5f, 5f, 190, 160);
                    g.DrawArc(ep, headX + 2.5f, headY - 4f, 5.5f, 5f, 190, 160);
                }
            }
            else if (grabbed)
            {
                using (SolidBrush eb = new SolidBrush(eyeCol))
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    g.FillEllipse(eb, headX - 7f, headY - 5f, 5.2f, 5.2f);
                    g.FillEllipse(eb, headX + 2.2f, headY - 5f, 5.2f, 5.2f);
                    g.FillEllipse(wb, headX - 5.5f, headY - 4f, 1.8f, 1.8f);
                    g.FillEllipse(wb, headX + 3.7f, headY - 4f, 1.8f, 1.8f);
                }
            }
            else if (blinkLeft > 0f)
            {
                using (Pen ep = new Pen(eyeCol, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(ep, headX - 6.5f, headY - 2f, headX - 2f, headY - 2f);
                    g.DrawLine(ep, headX + 3f, headY - 2f, headX + 7.5f, headY - 2f);
                }
            }
            else
            {
                using (SolidBrush eb = new SolidBrush(eyeCol))
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    g.FillEllipse(eb, headX - 5.8f, headY - 4.2f, 3.8f, 4.4f);
                    g.FillEllipse(eb, headX + 3.5f, headY - 4.2f, 3.8f, 4.4f);
                    g.FillEllipse(wb, headX - 4.6f, headY - 3.6f, 1.4f, 1.4f);
                    g.FillEllipse(wb, headX + 4.7f, headY - 3.6f, 1.4f, 1.4f);
                }
            }

            // Розовый носик
            using (SolidBrush nb = new SolidBrush(earPink))
                g.FillEllipse(nb, headX - 0.5f, headY + 0.5f, 3.2f, 2.4f);

            // Усики
            using (Pen wp = new Pen(Color.FromArgb(150, outline), 0.9f))
            {
                g.DrawLine(wp, headX - 8f, headY + 1f, headX - 15f, headY - 0.5f);
                g.DrawLine(wp, headX - 8f, headY + 3f, headX - 15f, headY + 4f);
                g.DrawLine(wp, headX + 9f, headY + 1f, headX + 16f, headY - 0.5f);
                g.DrawLine(wp, headX + 9f, headY + 3f, headX + 16f, headY + 4f);
            }
        }

        static void DrawHeart(Graphics g, float cx, float cy, float size, Color color)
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
