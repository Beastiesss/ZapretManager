using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ZapretManager
{
    /// <summary>
    /// 120 FPS интерактивное поле частиц (нейросеть):
    /// - Zero-lag привязка нитей к курсору (субпиксельный float-рендер);
    /// - компактный радиус взаимодействия (115 px) + мягкое отталкивание вблизи курсора (< 44 px),
    ///   чтобы точки не слипались в комок и не липли к курсору;
    /// - плавный fade-in от 0 до максимума за 60 секунд с вылетом от краёв окна.
    /// </summary>
    public sealed class ParticleField : IDisposable
    {
        struct Particle
        {
            public float X, Y;
            public float Vx, Vy;
            public float BaseSpeed;
            public float Radius;
            public int BaseAlpha;
            public float Fade;
        }

        struct BurstShard
        {
            public float X, Y;
            public float Vx, Vy;
            public float Radius;
            public float Life;
            public float MaxLife;
            public Color Color;
        }

        [DllImport("winmm.dll")]
        static extern uint timeBeginPeriod(uint period);

        [DllImport("winmm.dll")]
        static extern uint timeEndPeriod(uint period);

        readonly Random rng = new Random();
        readonly System.Windows.Forms.Timer timer;
        readonly Stopwatch clock = new Stopwatch();
        long lastTickTicks;
        bool periodSet;

        Particle[] particles;
        readonly List<BurstShard> bursts = new List<BurstShard>();
        int activeCount;
        double spawnAccumulatorSec;

        float mouseX = -1000f, mouseY = -1000f;
        bool mouseActive;
        int width, height;

        readonly Pen linePen = new Pen(Color.White, 1f);
        readonly Pen cursorPen = new Pen(Color.White, 1.15f);
        readonly SolidBrush pointBrush = new SolidBrush(Color.White);

        public int MaxParticles { get; set; } = 46;
        public double SpawnDurationSeconds { get; set; } = 60.0;
        public float MaxParticleDistance { get; set; } = 120f;
        public float MaxCursorDistance { get; set; } = 115f;
        public float CursorRepelRadius { get; set; } = 44f;
        public Color PointColor { get; set; } = Color.White;
        public Color LineColor { get; set; } = Color.FromArgb(203, 213, 225);
        public Color CursorLineColor { get; set; } = Color.White;
        public bool Enabled { get; private set; }

        public event Action FrameReady;

        public ParticleField()
        {
            particles = new Particle[MaxParticles];
            timer = new System.Windows.Forms.Timer { Interval = 8 }; // ~120 FPS (с timeBeginPeriod(1))
            timer.Tick += delegate { Tick(); };
        }

        public void Resize(int w, int h)
        {
            if (w < 10 || h < 10) return;
            width = w;
            height = h;
            if (particles.Length != MaxParticles)
            {
                Array.Resize(ref particles, MaxParticles);
                if (activeCount > MaxParticles) activeCount = MaxParticles;
            }
        }

        public void ResetFadeIn()
        {
            activeCount = 0;
            spawnAccumulatorSec = 0.0;
        }

        public void SeedImmediate(int count)
        {
            if (width < 10 || height < 10) return;
            int n = Math.Min(count, particles.Length);
            for (int i = activeCount; i < n; i++)
            {
                double ang = rng.NextDouble() * Math.PI * 2.0;
                float spd = (float)(0.34 + rng.NextDouble() * 0.30);
                particles[i] = new Particle
                {
                    X = (float)(rng.NextDouble() * width),
                    Y = (float)(rng.NextDouble() * height),
                    Vx = (float)(Math.Cos(ang) * spd),
                    Vy = (float)(Math.Sin(ang) * spd),
                    BaseSpeed = spd,
                    Radius = (float)(1.6 + rng.NextDouble() * 1.1),
                    BaseAlpha = rng.Next(110, 195),
                    Fade = 1f
                };
            }
            activeCount = Math.Max(activeCount, n);
        }

        void SpawnFromEdge()
        {
            if (activeCount >= particles.Length || width < 10 || height < 10) return;

            int edge = rng.Next(4);
            float x, y;
            double dirAngle;
            switch (edge)
            {
                case 0:
                    x = 1f;
                    y = (float)(rng.NextDouble() * height);
                    dirAngle = (rng.NextDouble() - 0.5) * (Math.PI * 0.65);
                    break;
                case 1:
                    x = width - 1f;
                    y = (float)(rng.NextDouble() * height);
                    dirAngle = Math.PI + (rng.NextDouble() - 0.5) * (Math.PI * 0.65);
                    break;
                case 2:
                    x = (float)(rng.NextDouble() * width);
                    y = 1f;
                    dirAngle = Math.PI * 0.5 + (rng.NextDouble() - 0.5) * (Math.PI * 0.65);
                    break;
                default:
                    x = (float)(rng.NextDouble() * width);
                    y = height - 1f;
                    dirAngle = -Math.PI * 0.5 + (rng.NextDouble() - 0.5) * (Math.PI * 0.65);
                    break;
            }

            float baseSpd = (float)(0.34 + rng.NextDouble() * 0.30);
            float entrySpd = baseSpd * 1.9f;

            particles[activeCount++] = new Particle
            {
                X = x,
                Y = y,
                Vx = (float)(Math.Cos(dirAngle) * entrySpd),
                Vy = (float)(Math.Sin(dirAngle) * entrySpd),
                BaseSpeed = baseSpd,
                Radius = (float)(1.6 + rng.NextDouble() * 1.1),
                BaseAlpha = rng.Next(110, 195),
                Fade = 0.02f
            };
        }

        public void SetCursor(Point clientPos, bool inside)
        {
            mouseActive = inside;
            if (inside)
            {
                mouseX = clientPos.X;
                mouseY = clientPos.Y;
            }
        }

        /// <summary>
        /// Ищет ближайшую видимую точку в заданной области (используется котиком-охотником).
        /// </summary>
        public bool TryFindNearestParticle(float x, float y, float minY, float maxY, float maxDist, out int bestIndex, out float px, out float py)
        {
            bestIndex = -1;
            px = 0f;
            py = 0f;
            if (!Enabled || activeCount == 0) return false;

            float bestD2 = maxDist * maxDist;
            for (int i = 0; i < activeCount; i++)
            {
                Particle p = particles[i];
                if (p.Fade < 0.25f) continue;
                if (p.Y < minY || p.Y > maxY) continue;
                float dx = p.X - x;
                float dy = p.Y - y;
                float d2 = dx * dx + dy * dy;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bestIndex = i;
                    px = p.X;
                    py = p.Y;
                }
            }
            return bestIndex >= 0;
        }

        /// <summary>
        /// Лопает точку по индексу со взрывом на множество разлетающихся и исчезающих частиц,
        /// а саму точку мягко перерождает у края окна.
        /// </summary>
        public bool PopParticle(int index, Color accentColor)
        {
            if (!Enabled || index < 0 || index >= activeCount || width < 10 || height < 10) return false;
            Particle p = particles[index];
            float cx = p.X;
            float cy = p.Y;

            // Взрыв на 22 мелких разлетающихся частицы
            int shardCount = 22;
            for (int i = 0; i < shardCount; i++)
            {
                double ang = (Math.PI * 2.0 * i / shardCount) + (rng.NextDouble() - 0.5) * 0.45;
                float spd = (float)(1.6 + rng.NextDouble() * 4.4);
                float maxLife = (float)(0.45 + rng.NextDouble() * 0.48);
                Color col = (i % 3 == 0) ? accentColor : PointColor;
                bursts.Add(new BurstShard
                {
                    X = cx,
                    Y = cy,
                    Vx = (float)(Math.Cos(ang) * spd),
                    Vy = (float)(Math.Sin(ang) * spd) - (float)(rng.NextDouble() * 1.1),
                    Radius = (float)(1.1 + rng.NextDouble() * 2.1),
                    Life = maxLife,
                    MaxLife = maxLife,
                    Color = col
                });
            }

            // Перерождаем точку с края экрана
            int edge = rng.Next(4);
            float nx, ny;
            double dirAngle;
            switch (edge)
            {
                case 0: nx = 1f; ny = (float)(rng.NextDouble() * height); dirAngle = (rng.NextDouble() - 0.5) * (Math.PI * 0.65); break;
                case 1: nx = width - 1f; ny = (float)(rng.NextDouble() * height); dirAngle = Math.PI + (rng.NextDouble() - 0.5) * (Math.PI * 0.65); break;
                case 2: nx = (float)(rng.NextDouble() * width); ny = 1f; dirAngle = Math.PI * 0.5 + (rng.NextDouble() - 0.5) * (Math.PI * 0.65); break;
                default: nx = (float)(rng.NextDouble() * width); ny = height - 1f; dirAngle = -Math.PI * 0.5 + (rng.NextDouble() - 0.5) * (Math.PI * 0.65); break;
            }
            float baseSpd = (float)(0.34 + rng.NextDouble() * 0.30);
            particles[index] = new Particle
            {
                X = nx,
                Y = ny,
                Vx = (float)(Math.Cos(dirAngle) * baseSpd * 1.8f),
                Vy = (float)(Math.Sin(dirAngle) * baseSpd * 1.8f),
                BaseSpeed = baseSpd,
                Radius = (float)(1.6 + rng.NextDouble() * 1.1),
                BaseAlpha = rng.Next(110, 195),
                Fade = 0.02f
            };
            return true;
        }

        /// <summary>
        /// Мощный взрыв частиц от лопнувшего котика (шерсть, розовые ушки, огненные и акцентные искры).
        /// </summary>
        public void SpawnCatExplosion(float cx, float cy, Color furColor, Color earPink, Color accentColor)
        {
            if (width < 10 || height < 10) return;
            Color[] palette =
            {
                furColor,
                furColor,
                furColor,
                earPink,
                accentColor,
                Color.FromArgb(255, 168, 48),
                Color.FromArgb(255, 96, 56),
                Color.FromArgb(255, 226, 112)
            };

            int count = 72;
            for (int i = 0; i < count; i++)
            {
                double ang = (Math.PI * 2.0 * i / count) + (rng.NextDouble() - 0.5) * 0.4;
                float spd = (float)(2.4 + rng.NextDouble() * 9.5);
                float maxLife = (float)(0.85 + rng.NextDouble() * 0.95);
                Color col = palette[rng.Next(palette.Length)];
                bursts.Add(new BurstShard
                {
                    X = cx + (float)((rng.NextDouble() - 0.5) * 26.0),
                    Y = cy + (float)((rng.NextDouble() - 0.5) * 22.0),
                    Vx = (float)(Math.Cos(ang) * spd),
                    Vy = (float)(Math.Sin(ang) * spd) - (float)(rng.NextDouble() * 2.6),
                    Radius = (float)(1.8 + rng.NextDouble() * 4.4),
                    Life = maxLife,
                    MaxLife = maxLife,
                    Color = col
                });
            }
        }

        public void Start()
        {
            Enabled = true;
            if (!periodSet)
            {
                try { timeBeginPeriod(1); periodSet = true; } catch { }
            }
            if (!clock.IsRunning)
            {
                clock.Restart();
                lastTickTicks = 0;
            }
            if (!timer.Enabled) timer.Start();
        }

        public void Pause()
        {
            Enabled = false;
            if (timer.Enabled) timer.Stop();
            clock.Stop();
            if (periodSet)
            {
                try { timeEndPeriod(1); periodSet = false; } catch { }
            }
        }

        void Tick()
        {
            if (!Enabled || width < 10 || height < 10) return;

            long nowTicks = clock.ElapsedTicks;
            double dtSec = (double)(nowTicks - lastTickTicks) / Stopwatch.Frequency;
            lastTickTicks = nowTicks;
            if (dtSec <= 0.0 || dtSec > 0.08) dtSec = 1.0 / 120.0;
            float dtNorm = (float)(dtSec * 60.0); // 0.5 при 120 FPS, 1.0 при 60 FPS

            // Постепенное добавление точек в течение 60 секунд от 0 до MaxParticles
            if (activeCount < particles.Length)
            {
                spawnAccumulatorSec += dtSec;
                double interval = Math.Max(0.15, SpawnDurationSeconds / Math.Max(1, particles.Length));
                while (spawnAccumulatorSec >= interval && activeCount < particles.Length)
                {
                    spawnAccumulatorSec -= interval;
                    SpawnFromEdge();
                }
            }

            float maxCursor2 = MaxCursorDistance * MaxCursorDistance;
            for (int i = 0; i < activeCount; i++)
            {
                Particle p = particles[i];

                if (p.Fade < 1f)
                    p.Fade = Math.Min(1f, p.Fade + (float)(dtSec * 0.75));

                p.X += p.Vx * dtNorm;
                p.Y += p.Vy * dtNorm;

                if (p.X < 0f) { p.X = 0f; p.Vx = Math.Abs(p.Vx); }
                else if (p.X > width) { p.X = width; p.Vx = -Math.Abs(p.Vx); }

                if (p.Y < 0f) { p.Y = 0f; p.Vy = Math.Abs(p.Vy); }
                else if (p.Y > height) { p.Y = height; p.Vy = -Math.Abs(p.Vy); }

                // Мягкое взаимодействие с курсором:
                // - в ближней зоне (< CursorRepelRadius): деликатно отталкиваются (не липнут к курсору!)
                // - в средней зоне (CursorRepelRadius..MaxCursorDistance): едва заметно тянутся
                if (mouseActive)
                {
                    float dx = mouseX - p.X;
                    float dy = mouseY - p.Y;
                    float d2 = dx * dx + dy * dy;
                    if (d2 > 4f && d2 < maxCursor2)
                    {
                        float dist = (float)Math.Sqrt(d2);
                        float nx = dx / dist;
                        float ny = dy / dist;
                        if (dist < CursorRepelRadius)
                        {
                            float push = (1f - dist / CursorRepelRadius) * 0.042f * dtNorm;
                            p.Vx -= nx * push;
                            p.Vy -= ny * push;
                        }
                        else
                        {
                            float t = 1f - (dist - CursorRepelRadius) / Math.Max(1f, MaxCursorDistance - CursorRepelRadius);
                            float pull = t * 0.0085f * dtNorm;
                            p.Vx += nx * pull;
                            p.Vy += ny * pull;
                        }
                    }
                }

                // Плавное возвращение к комфортной крейсерской скорости
                float spd = (float)Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy);
                const float MaxSpeed = 1.25f;
                if (spd > MaxSpeed)
                {
                    float scale = MaxSpeed / spd;
                    p.Vx *= scale;
                    p.Vy *= scale;
                }
                else if (spd > p.BaseSpeed)
                {
                    float damp = (float)Math.Pow(0.972, dtNorm);
                    p.Vx *= damp;
                    p.Vy *= damp;
                }
                else if (spd < p.BaseSpeed * 0.65f && spd > 0.001f)
                {
                    float boost = (float)Math.Pow(1.02, dtNorm);
                    p.Vx *= boost;
                    p.Vy *= boost;
                }

                particles[i] = p;
            }

            // Обновляем осколки лопнувших точек (разлёт + гравитация + затухание)
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                BurstShard b = bursts[i];
                b.Life -= (float)dtSec;
                if (b.Life <= 0f)
                {
                    bursts.RemoveAt(i);
                    continue;
                }
                b.X += b.Vx * dtNorm;
                b.Y += b.Vy * dtNorm;
                float drag = (float)Math.Pow(0.945, dtNorm);
                b.Vx *= drag;
                b.Vy = b.Vy * drag + 0.055f * dtNorm;
                bursts[i] = b;
            }

            Action h = FrameReady;
            if (h != null) h();
        }

        public void Draw(Graphics g, float offsetX = 0f, float offsetY = 0f, float opacity = 1f)
        {
            if (!Enabled || activeCount == 0 || opacity <= 0.01f) return;

            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (offsetX != 0f || offsetY != 0f)
                g.TranslateTransform(-offsetX, -offsetY);

            int n = activeCount;
            float maxP2 = MaxParticleDistance * MaxParticleDistance;
            float maxC2 = MaxCursorDistance * MaxCursorDistance;

            // 1. Связи между точками
            for (int i = 0; i < n; i++)
            {
                Particle pi = particles[i];
                for (int j = i + 1; j < n; j++)
                {
                    Particle pj = particles[j];
                    float dx = pi.X - pj.X;
                    float dy = pi.Y - pj.Y;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < maxP2)
                    {
                        float dist = (float)Math.Sqrt(d2);
                        float fade = Math.Min(pi.Fade, pj.Fade);
                        int alpha = (int)((1f - dist / MaxParticleDistance) * 78f * fade * opacity);
                        if (alpha > 2)
                        {
                            linePen.Color = Color.FromArgb(alpha, LineColor);
                            g.DrawLine(linePen, pi.X, pi.Y, pj.X, pj.Y);
                        }
                    }
                }
            }

            // 2. Нити от курсора к ближайшим точкам
            if (mouseActive && mouseX >= 0 && mouseX <= width && mouseY >= 0 && mouseY <= height)
            {
                for (int i = 0; i < n; i++)
                {
                    Particle p = particles[i];
                    float dx = p.X - mouseX;
                    float dy = p.Y - mouseY;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < maxC2)
                    {
                        float dist = (float)Math.Sqrt(d2);
                        float factor = 1f - dist / MaxCursorDistance;
                        int alpha = (int)(factor * 150f * p.Fade * opacity);
                        if (alpha > 3)
                        {
                            cursorPen.Color = Color.FromArgb(alpha, CursorLineColor);
                            cursorPen.Width = 0.85f + factor * 0.65f;
                            g.DrawLine(cursorPen, mouseX, mouseY, p.X, p.Y);
                        }
                    }
                }
            }

            // 3. Сами точки
            for (int i = 0; i < n; i++)
            {
                Particle p = particles[i];
                int alpha = (int)(p.BaseAlpha * p.Fade * opacity);
                if (alpha <= 2) continue;
                pointBrush.Color = Color.FromArgb(alpha, PointColor);
                float d = p.Radius * 2f;
                g.FillEllipse(pointBrush, p.X - p.Radius, p.Y - p.Radius, d, d);
            }

            // 4. Осколки лопнувших точек (ярче общего оверлея, чтобы взрыв хорошо читался)
            for (int i = 0; i < bursts.Count; i++)
            {
                BurstShard b = bursts[i];
                float t = Math.Max(0f, Math.Min(1f, b.Life / Math.Max(0.01f, b.MaxLife)));
                int alpha = (int)(245f * t * t * Math.Min(1f, opacity + 0.42f));
                if (alpha <= 2) continue;
                float r = Math.Max(0.5f, b.Radius * (0.35f + 0.65f * t));
                pointBrush.Color = Color.FromArgb(alpha, b.Color);
                g.FillEllipse(pointBrush, b.X - r, b.Y - r, r * 2f, r * 2f);
            }

            g.Restore(state);
        }

        public void Dispose()
        {
            Pause();
            timer.Dispose();
            linePen.Dispose();
            cursorPen.Dispose();
            pointBrush.Dispose();
        }
    }

    /// <summary>
    /// Прозрачный click-through DWM-оверлей (WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE),
    /// рисующий ParticleField поверх всей клиентской области главного окна при 120 FPS через UpdateLayeredWindow.
    /// Проходит бесшовно сквозь текст, карточки, кнопки Discord/YouTube, списки и статус-бар,
    /// не перехватывая ни одного клика мыши и не вызывая перерисовку WinForms-контролов.
    /// </summary>
    public sealed class ParticleOverlayForm : Form
    {
        const int WS_EX_LAYERED = 0x80000;
        const int WS_EX_TRANSPARENT = 0x20;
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
        static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        readonly Form targetForm;
        readonly ParticleField field;
        Bitmap surface;

        public float OverlayOpacity { get; set; } = 0.56f;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public ParticleOverlayForm(Form owner, ParticleField particleField)
        {
            targetForm = owner;
            field = particleField;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Owner = owner;

            field.FrameReady += RenderFrame;
            targetForm.LocationChanged += delegate { SyncBounds(); };
            targetForm.SizeChanged += delegate { SyncBounds(); };
            targetForm.VisibleChanged += delegate { SyncVisibility(); };
        }

        public void SyncBounds()
        {
            if (IsDisposed || targetForm.IsDisposed || !targetForm.IsHandleCreated) return;
            if (targetForm.WindowState == FormWindowState.Minimized || !targetForm.Visible)
            {
                if (Visible) Hide();
                return;
            }
            Point pt = targetForm.PointToScreen(Point.Empty);
            Size sz = targetForm.ClientSize;
            if (sz.Width < 10 || sz.Height < 10) return;

            Bounds = new Rectangle(pt, sz);
            field.Resize(sz.Width, sz.Height);
            EnsureSurface(sz.Width, sz.Height);
        }

        public void SyncVisibility()
        {
            if (IsDisposed || targetForm.IsDisposed || !targetForm.IsHandleCreated) return;
            bool shouldShow = field.Enabled && targetForm.Visible && targetForm.WindowState != FormWindowState.Minimized;
            if (shouldShow)
            {
                SyncBounds();
                if (!Visible)
                {
                    if (Owner != targetForm) Owner = targetForm;
                    Show();
                }
            }
            else
            {
                if (Visible) Hide();
            }
        }

        void EnsureSurface(int w, int h)
        {
            if (surface != null && surface.Width == w && surface.Height == h) return;
            if (surface != null) surface.Dispose();
            surface = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        }

        void RenderFrame()
        {
            if (IsDisposed || !Visible || !IsHandleCreated || targetForm.IsDisposed) return;
            if (targetForm.WindowState == FormWindowState.Minimized || !targetForm.Visible) return;

            Size sz = targetForm.ClientSize;
            if (sz.Width < 10 || sz.Height < 10) return;
            EnsureSurface(sz.Width, sz.Height);

            // Мгновенно считываем позицию курсора прямо перед отрисовкой кадра (0 мс задержки)
            Point cursorLocal = targetForm.PointToClient(Control.MousePosition);
            field.SetCursor(cursorLocal, targetForm.ClientRectangle.Contains(cursorLocal));

            using (Graphics g = Graphics.FromImage(surface))
            {
                g.Clear(Color.Transparent);
                field.Draw(g, 0f, 0f, OverlayOpacity);
            }

            PushLayeredBitmap(surface);
        }

        void PushLayeredBitmap(Bitmap bmp)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                SIZE size = new SIZE { CX = bmp.Width, CY = bmp.Height };
                POINT ptSrc = new POINT { X = 0, Y = 0 };
                POINT ptDst = new POINT { X = Left, Y = Top };
                BLENDFUNCTION blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };

                UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref size, memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                field.FrameReady -= RenderFrame;
                if (surface != null) { surface.Dispose(); surface = null; }
            }
            base.Dispose(disposing);
        }
    }
}
