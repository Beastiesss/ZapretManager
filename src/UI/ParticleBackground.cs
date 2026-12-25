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
    public sealed class LayeredDibSurface : IDisposable
    {
        const byte AC_SRC_OVER = 0x00;
        const byte AC_SRC_ALPHA = 0x01;
        const int ULW_ALPHA = 0x02;
        const uint SRCCOPY = 0x00CC0020;
        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOZORDER = 0x0004;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_NOOWNERZORDER = 0x0200;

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

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest, IntPtr hdcSrc, int xSrc, int ySrc, uint rop);

        [DllImport("ntdll.dll", EntryPoint = "RtlZeroMemory")]
        static extern void ZeroMemoryBytes(IntPtr dst, IntPtr length);

        IntPtr memDc;
        IntPtr hDib;
        IntPtr oldBmp;
        IntPtr bitsPtr;
        Bitmap canvas;
        bool disposed;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public Bitmap Canvas { get { return canvas; } }
        public IntPtr MemoryDc { get { return memDc; } }

        public bool EnsureSize(int w, int h)
        {
            if (disposed || w <= 0 || h <= 0) return false;
            if (canvas != null && Width == w && Height == h) return true;

            ReleaseDib();

            if (memDc == IntPtr.Zero)
                memDc = CreateCompatibleDC(IntPtr.Zero);
            if (memDc == IntPtr.Zero) return false;

            BITMAPINFO bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;

            hDib = CreateDIBSection(memDc, ref bmi, 0, out bitsPtr, IntPtr.Zero, 0);
            if (hDib == IntPtr.Zero || bitsPtr == IntPtr.Zero)
            {
                ReleaseDib();
                return false;
            }

            oldBmp = SelectObject(memDc, hDib);
            canvas = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bitsPtr);
            Width = w;
            Height = h;
            Clear();
            return true;
        }

        public void Clear()
        {
            if (bitsPtr != IntPtr.Zero && Width > 0 && Height > 0)
                ZeroMemoryBytes(bitsPtr, (IntPtr)((long)Width * Height * 4));
        }

        public void BlitFrom(LayeredDibSurface src, int dstX, int dstY, int srcX, int srcY, int w, int h)
        {
            if (disposed || src == null || src.disposed) return;
            if (memDc == IntPtr.Zero || src.memDc == IntPtr.Zero) return;
            if (w <= 0 || h <= 0) return;

            int copyW = w;
            int copyH = h;
            if (dstX < 0) { srcX -= dstX; copyW += dstX; dstX = 0; }
            if (dstY < 0) { srcY -= dstY; copyH += dstY; dstY = 0; }
            if (srcX < 0) { dstX -= srcX; copyW += srcX; srcX = 0; }
            if (srcY < 0) { dstY -= srcY; copyH += srcY; srcY = 0; }
            if (dstX + copyW > Width) copyW = Width - dstX;
            if (dstY + copyH > Height) copyH = Height - dstY;
            if (srcX + copyW > src.Width) copyW = src.Width - srcX;
            if (srcY + copyH > src.Height) copyH = src.Height - srcY;
            if (copyW <= 0 || copyH <= 0) return;

            BitBlt(memDc, dstX, dstY, copyW, copyH, src.memDc, srcX, srcY, SRCCOPY);
        }

        public void BlitToHdc(IntPtr dstHdc, int dstX, int dstY, int srcX, int srcY, int w, int h)
        {
            if (disposed || dstHdc == IntPtr.Zero || memDc == IntPtr.Zero) return;
            if (w <= 0 || h <= 0) return;

            int copyW = w;
            int copyH = h;
            if (srcX < 0) { dstX -= srcX; copyW += srcX; srcX = 0; }
            if (srcY < 0) { dstY -= srcY; copyH += srcY; srcY = 0; }
            if (srcX + copyW > Width) copyW = Width - srcX;
            if (srcY + copyH > Height) copyH = Height - srcY;
            if (copyW <= 0 || copyH <= 0) return;

            BitBlt(dstHdc, dstX, dstY, copyW, copyH, memDc, srcX, srcY, SRCCOPY);
        }

        public bool CaptureFromHdc(IntPtr srcHdc, int srcX, int srcY, int w, int h)
        {
            if (disposed || srcHdc == IntPtr.Zero || w <= 0 || h <= 0) return false;
            if (!EnsureSize(w, h)) return false;
            return BitBlt(memDc, 0, 0, w, h, srcHdc, srcX, srcY, SRCCOPY);
        }

        public void FillRectOpaque(Rectangle rect, Color color)
        {
            if (disposed || canvas == null || Width <= 0 || Height <= 0) return;
            Rectangle clamped = Rectangle.Intersect(rect, new Rectangle(0, 0, Width, Height));
            if (clamped.Width <= 0 || clamped.Height <= 0) return;
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(255, color)))
                    g.FillRectangle(br, clamped);
            }
        }

        public void ClearRectTransparent(Rectangle rect)
        {
            if (disposed || bitsPtr == IntPtr.Zero || Width <= 0 || Height <= 0) return;
            Rectangle clamped = Rectangle.Intersect(rect, new Rectangle(0, 0, Width, Height));
            if (clamped.Width <= 0 || clamped.Height <= 0) return;
            int stride = Width * 4;
            int rowBytes = clamped.Width * 4;
            for (int y = clamped.Top; y < clamped.Bottom; y++)
            {
                IntPtr rowPtr = IntPtr.Add(bitsPtr, y * stride + clamped.Left * 4);
                ZeroMemoryBytes(rowPtr, (IntPtr)rowBytes);
            }
        }

        public void PushToLayeredWindow(IntPtr hwnd, int screenX, int screenY, byte sourceAlpha = 255)
        {
            if (disposed || hwnd == IntPtr.Zero || memDc == IntPtr.Zero || Width <= 0 || Height <= 0) return;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;
            try
            {
                SIZE sz = new SIZE { CX = Width, CY = Height };
                POINT ptSrc = new POINT { X = 0, Y = 0 };
                POINT ptDst = new POINT { X = screenX, Y = screenY };
                BLENDFUNCTION blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = sourceAlpha,
                    AlphaFormat = AC_SRC_ALPHA
                };
                UpdateLayeredWindow(hwnd, screenDc, ref ptDst, ref sz, memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public static void MoveLayeredWindow(IntPtr hwnd, int screenX, int screenY)
        {
            if (hwnd == IntPtr.Zero) return;
            SetWindowPos(hwnd, IntPtr.Zero, screenX, screenY, 0, 0,
                SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        void ReleaseDib()
        {
            if (canvas != null)
            {
                canvas.Dispose();
                canvas = null;
            }
            if (memDc != IntPtr.Zero && oldBmp != IntPtr.Zero)
            {
                SelectObject(memDc, oldBmp);
                oldBmp = IntPtr.Zero;
            }
            if (hDib != IntPtr.Zero)
            {
                DeleteObject(hDib);
                hDib = IntPtr.Zero;
            }
            bitsPtr = IntPtr.Zero;
            Width = 0;
            Height = 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ReleaseDib();
            if (memDc != IntPtr.Zero)
            {
                DeleteDC(memDc);
                memDc = IntPtr.Zero;
            }
        }
    }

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
            public float Phase;
            public float Angle;
            public float Spin;
            public byte Style;
        }

        struct SettledFlake
        {
            public float X, Y;
            public float Radius;
            public float Angle;
            public float Life;
            public float MaxLife;
            public int BaseAlpha;
            public byte Style;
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

        const int SnowBinPx = 4;
        const float MaxSnowDepth = 24f;
        const long MaxDeferStarveMs = 120;

        readonly Random rng;
        readonly System.Windows.Forms.Timer timer;
        readonly Stopwatch clock = new Stopwatch();
        Control pumpHost;
        object pumpToken;
        long lastTickTicks;
        long deferUntilMs;
        long lastRenderedMs;
        bool dragSuspended;

        Particle[] particles;
        readonly List<SettledFlake> settledFlakes = new List<SettledFlake>(180);
        readonly List<BurstShard> bursts = new List<BurstShard>();
        float[] snowPile = new float[64];
        float[] snowSmoothTmp = new float[64];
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
        public Color LineColor { get; set; } = Color.FromArgb(196, 196, 200);
        public Color CursorLineColor { get; set; } = Color.White;
        public bool Enabled { get; private set; }
        public bool SnowMode { get; private set; }
        public bool IsDragSuspended { get { return dragSuspended; } }
        public int ActiveCount { get { return activeCount; } }

        public int SettledFlakeCount { get { return settledFlakes.Count; } }

        public float TotalSettledSnowHeight
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < snowPile.Length; i++) sum += snowPile[i];
                return sum;
            }
        }

        public PointF GetParticlePosition(int index)
        {
            if (index < 0 || index >= activeCount) return PointF.Empty;
            return new PointF(particles[index].X, particles[index].Y);
        }

        int TargetCapacity
        {
            get { return SnowMode ? Math.Max(36, (int)Math.Round(MaxParticles * 1.45)) : MaxParticles; }
        }

        public event Action FrameReady;

        public ParticleField(int? seed = null)
        {
            rng = seed.HasValue ? new Random(seed.Value) : new Random();
            particles = new Particle[MaxParticles];
            timer = new System.Windows.Forms.Timer { Interval = 30 };
            timer.Tick += delegate { Tick(); };
        }

        public bool IsFrameDeferred
        {
            get { return clock.IsRunning && clock.ElapsedMilliseconds < deferUntilMs; }
        }

        public void DeferNextFrame(int delayMs)
        {
            if (delayMs <= 0) return;
            if (!clock.IsRunning)
            {
                clock.Restart();
                lastTickTicks = 0;
            }
            long target = clock.ElapsedMilliseconds + delayMs;
            if (target > deferUntilMs) deferUntilMs = target;
        }

        public void SetSnowMode(bool snow)
        {
            if (SnowMode == snow) return;
            SnowMode = snow;
            bursts.Clear();
            settledFlakes.Clear();
            if (snowPile != null) Array.Clear(snowPile, 0, snowPile.Length);
            activeCount = 0;
            spawnAccumulatorSec = 0.0;
            particles = new Particle[TargetCapacity];
            if (width >= 10 && height >= 10)
            {
                if (snow)
                    SeedSnowImmediate(TargetCapacity);
                else
                    SeedImmediate(Math.Max(24, (TargetCapacity * 3) / 4), initialFade: 0.78f);
            }
        }

        public void Resize(int w, int h)
        {
            if (w < 10 || h < 10) return;
            width = w;
            height = h;
            int cap = TargetCapacity;
            if (particles.Length != cap)
            {
                Array.Resize(ref particles, cap);
                if (activeCount > cap) activeCount = cap;
            }
            int bins = Math.Max(16, w / SnowBinPx + 3);
            if (snowPile.Length != bins)
            {
                float[] nextPile = new float[bins];
                if (snowPile.Length > 0)
                {
                    for (int i = 0; i < bins; i++)
                    {
                        int srcIdx = (int)Math.Min(snowPile.Length - 1, ((long)i * snowPile.Length) / bins);
                        nextPile[i] = snowPile[srcIdx];
                    }
                }
                snowPile = nextPile;
                snowSmoothTmp = new float[bins];
            }
            if (activeCount == 0)
            {
                if (SnowMode) SeedSnowImmediate(cap);
                else if (Enabled) SeedImmediate(Math.Max(20, (cap * 2) / 3), initialFade: 0.45f);
            }
        }

        public void ResetFadeIn()
        {
            activeCount = 0;
            spawnAccumulatorSec = 0.0;
            if (width >= 10 && height >= 10)
            {
                if (SnowMode)
                    SeedSnowImmediate(Math.Max(18, TargetCapacity / 2));
                else
                    SeedImmediate(Math.Max(18, TargetCapacity / 2), initialFade: 0.25f);
            }
        }

        void SeedSnowImmediate(int count)
        {
            if (width < 10 || height < 10) return;
            int n = Math.Min(count, particles.Length);
            for (int i = activeCount; i < n; i++)
                particles[i] = CreateSnowflake(randomY: true);
            activeCount = Math.Max(activeCount, n);
        }

        Particle CreateSnowflake(bool randomY)
        {
            float r = (float)(1.5 + rng.NextDouble() * 2.5);
            float vy = 0.55f + (r - 1.5f) * 0.42f + (float)(rng.NextDouble() * 0.22);
            byte style = r >= 2.45f ? (byte)(1 + rng.Next(2)) : (byte)0;
            float maxH = Math.Max(20f, height * 0.88f);
            float y = randomY ? (float)(rng.NextDouble() * maxH) : (-4f - (float)(rng.NextDouble() * 22.0));
            return new Particle
            {
                X = (float)(rng.NextDouble() * Math.Max(10, width)),
                Y = y,
                Vx = 0f,
                Vy = vy,
                BaseSpeed = vy,
                Radius = r,
                BaseAlpha = rng.Next(155, 245),
                Fade = randomY ? 0.9f : 0.15f,
                Phase = (float)(rng.NextDouble() * Math.PI * 2.0),
                Angle = (float)(rng.NextDouble() * 360.0),
                Spin = (float)((rng.NextDouble() - 0.5) * 48.0),
                Style = style
            };
        }

        float GetSnowHeightAt(float x)
        {
            if (snowPile.Length == 0) return 0f;
            int bin = (int)(x / SnowBinPx);
            if (bin < 0) bin = 0;
            else if (bin >= snowPile.Length) bin = snowPile.Length - 1;
            return snowPile[bin];
        }

        void DepositSnowAt(Particle p)
        {
            if (snowPile.Length == 0) return;
            int center = (int)(p.X / SnowBinPx);
            if (center < 0) center = 0;
            else if (center >= snowPile.Length) center = snowPile.Length - 1;

            for (int db = -4; db <= 4; db++)
            {
                int b = center + db;
                if (b < 0 || b >= snowPile.Length) continue;
                float weight = Math.Max(0.15f, 1f - Math.Abs(db) * 0.20f);
                float add = (0.85f + p.Radius * 0.45f) * weight;
                snowPile[b] = Math.Min(MaxSnowDepth, snowPile[b] + add);
            }

            if (settledFlakes.Count >= 160)
                settledFlakes.RemoveAt(0);
            settledFlakes.Add(new SettledFlake
            {
                X = Math.Max(2f, Math.Min(Math.Max(4f, width - 2f), p.X)),
                Y = height - Math.Max(1.5f, snowPile[center] * 0.78f),
                Radius = p.Radius,
                Angle = p.Angle,
                Life = 10.0f,
                MaxLife = 10.0f,
                BaseAlpha = p.BaseAlpha,
                Style = p.Style
            });
        }

        public void SeedImmediate(int count, float initialFade = 1f)
        {
            if (width < 10 || height < 10) return;
            int n = Math.Min(count, particles.Length);
            float f = Math.Max(0.05f, Math.Min(1f, initialFade));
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
                    Fade = f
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

        public bool PopParticle(int index, Color accentColor)
        {
            if (!Enabled || index < 0 || index >= activeCount || width < 10 || height < 10) return false;
            Particle p = particles[index];
            float cx = p.X;
            float cy = p.Y;

            int shardCount = 22;
            for (int i = 0; i < shardCount; i++)
            {
                double ang = (Math.PI * 2.0 * i / shardCount) + (rng.NextDouble() - 0.5) * 0.45;
                float spd = (float)(1.6 + rng.NextDouble() * 4.4);
                float maxLife = (float)(0.45 + rng.NextDouble() * 0.48);
                Color col = (i % 3 == 0)
                    ? accentColor
                    : (SnowMode && i % 2 == 0 ? Color.FromArgb(186, 230, 253) : PointColor);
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

            if (SnowMode)
            {
                particles[index] = CreateSnowflake(randomY: false);
                return true;
            }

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

        public void SpawnCatExplosion(float cx, float cy)
        {
            if (width < 10 || height < 10) return;
            Color[] palette =
            {
                Color.White,
                Color.FromArgb(248, 250, 252),
                Color.FromArgb(241, 245, 249)
            };

            int count = 76;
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
                    Radius = (float)(1.8 + rng.NextDouble() * 4.2),
                    Life = maxLife,
                    MaxLife = maxLife,
                    Color = col
                });
            }
        }

        public void AttachPumpHost(Control host)
        {
            if (ReferenceEquals(pumpHost, host)) return;
            DetachPump();
            pumpHost = host;
            if (Enabled && !dragSuspended)
                StartDriver();
        }

        void DetachPump()
        {
            if (pumpToken != null)
            {
                HighFreqFramePump.Unsubscribe(pumpToken);
                pumpToken = null;
            }
        }

        void StartDriver()
        {
            if (pumpHost != null && !pumpHost.IsDisposed)
            {
                if (timer.Enabled) timer.Stop();
                if (pumpToken == null)
                    pumpToken = HighFreqFramePump.Subscribe(pumpHost, Tick, 60.0);
            }
            else
            {
                DetachPump();
                if (!timer.Enabled) timer.Start();
            }
        }

        void StopDriver()
        {
            DetachPump();
            if (timer.Enabled) timer.Stop();
        }

        public void Start()
        {
            Enabled = true;
            deferUntilMs = 0;
            lastRenderedMs = 0;
            if (!dragSuspended)
            {
                if (!clock.IsRunning)
                {
                    clock.Restart();
                    lastTickTicks = 0;
                }
                StartDriver();
            }
        }

        public void Pause()
        {
            Enabled = false;
            deferUntilMs = 0;
            StopDriver();
            clock.Stop();
        }

        public void SetDragSuspended(bool suspended)
        {
            if (dragSuspended == suspended) return;
            dragSuspended = suspended;
            if (suspended)
            {
                StopDriver();
            }
            else if (Enabled)
            {
                deferUntilMs = 0;
                if (!clock.IsRunning)
                {
                    clock.Restart();
                    lastTickTicks = 0;
                }
                else
                {
                    lastTickTicks = clock.ElapsedTicks;
                }
                StartDriver();
            }
        }

        void Tick()
        {
            if (!Enabled || dragSuspended || width < 10 || height < 10) return;
            if (clock.IsRunning)
            {
                long nowMs = clock.ElapsedMilliseconds;
                if (deferUntilMs > nowMs && (lastRenderedMs == 0 || (nowMs - lastRenderedMs) < MaxDeferStarveMs))
                    return;
                lastRenderedMs = nowMs;
            }

            long nowTicks = clock.ElapsedTicks;
            double dtSec = (double)(nowTicks - lastTickTicks) / Stopwatch.Frequency;
            lastTickTicks = nowTicks;
            if (dtSec <= 0.0 || dtSec > 0.12) dtSec = 1.0 / 60.0;

            StepSimulation(dtSec);

            Action h = FrameReady;
            if (h != null) h();
        }

        public void StepSimulation(double dtSec)
        {
            if (!Enabled || width < 10 || height < 10 || dtSec <= 0.0) return;
            float dtNorm = (float)(dtSec * 60.0);

            if (SnowMode)
            {
                if (activeCount < particles.Length)
                {
                    spawnAccumulatorSec += dtSec;
                    const double snowSpawnInterval = 0.055;
                    while (spawnAccumulatorSec >= snowSpawnInterval && activeCount < particles.Length)
                    {
                        spawnAccumulatorSec -= snowSpawnInterval;
                        particles[activeCount++] = CreateSnowflake(randomY: false);
                    }
                }

                for (int b = 0; b < snowPile.Length; b++)
                {
                    if (snowPile[b] > 3.5f)
                        snowPile[b] = Math.Max(3.5f, snowPile[b] - (float)(dtSec * (0.12 + 0.016 * snowPile[b])));
                }
                if (snowPile.Length >= 3)
                {
                    float smoothK = Math.Min(0.25f, 0.035f * dtNorm);
                    snowSmoothTmp[0] = snowPile[0] + ((snowPile[1] - snowPile[0]) * smoothK);
                    for (int b = 1; b < snowPile.Length - 1; b++)
                    {
                        float avg = (snowPile[b - 1] + snowPile[b + 1]) * 0.5f;
                        snowSmoothTmp[b] = snowPile[b] + (avg - snowPile[b]) * smoothK;
                    }
                    int lastB = snowPile.Length - 1;
                    snowSmoothTmp[lastB] = snowPile[lastB] + ((snowPile[lastB - 1] - snowPile[lastB]) * smoothK);
                    Array.Copy(snowSmoothTmp, snowPile, snowPile.Length);
                }

                for (int i = 0; i < activeCount; i++)
                {
                    Particle p = particles[i];
                    if (p.Fade < 1f)
                        p.Fade = Math.Min(1f, p.Fade + (float)(dtSec * 0.9));

                    p.Phase += (float)(dtSec * (1.05 + p.Radius * 0.22));
                    p.Angle = (p.Angle + p.Spin * (float)dtSec) % 360f;
                    p.Vx = (float)Math.Sin(p.Phase) * (0.28f + p.Radius * 0.09f);
                    p.X += p.Vx * dtNorm;
                    p.Y += p.Vy * dtNorm;

                    if (p.X < -6f) p.X += width + 12f;
                    else if (p.X > width + 6f) p.X -= width + 12f;

                    float pileH = GetSnowHeightAt(p.X);
                    float groundY = height - Math.Max(1.5f, pileH * 0.82f);
                    if (p.Y >= groundY)
                    {
                        DepositSnowAt(p);
                        p = CreateSnowflake(randomY: false);
                    }
                    particles[i] = p;
                }

                for (int i = settledFlakes.Count - 1; i >= 0; i--)
                {
                    SettledFlake sf = settledFlakes[i];
                    sf.Life -= (float)dtSec;
                    if (sf.Life <= 0f)
                    {
                        settledFlakes.RemoveAt(i);
                        continue;
                    }
                    sf.Y = Math.Min(height - 1.5f, sf.Y + (float)(dtSec * 0.35));
                    settledFlakes[i] = sf;
                }
            }
            else
            {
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
            }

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
        }

        public void Draw(Graphics g, float offsetX = 0f, float offsetY = 0f, float opacity = 1f)
        {
            if (!Enabled || opacity <= 0.01f) return;
            if (!SnowMode && activeCount == 0 && bursts.Count == 0) return;

            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (offsetX != 0f || offsetY != 0f)
                g.TranslateTransform(-offsetX, -offsetY);

            int n = activeCount;
            if (SnowMode)
            {
                float snowOp = Math.Min(1f, opacity * 1.32f);

                float maxH = 0f;
                for (int b = 0; b < snowPile.Length; b++)
                    if (snowPile[b] > maxH) maxH = snowPile[b];

                if (maxH > 0.8f && snowPile.Length >= 2 && width >= 10 && height >= 10)
                {
                    PointF[] crest = new PointF[snowPile.Length + 1];
                    for (int b = 0; b < snowPile.Length; b++)
                    {
                        float x = Math.Min(width, b * SnowBinPx);
                        crest[b] = new PointF(x, height - snowPile[b]);
                    }
                    crest[snowPile.Length] = new PointF(width, height - snowPile[snowPile.Length - 1]);

                    float topY = Math.Max(0f, height - maxH - 2f);
                    RectangleF gradRect = new RectangleF(0f, topY, width, Math.Max(4f, height - topY + 2f));
                    using (GraphicsPath driftPath = new GraphicsPath())
                    {
                        driftPath.AddLines(crest);
                        driftPath.AddLine(width, height, 0f, height);
                        driftPath.CloseFigure();
                        using (LinearGradientBrush driftBr = new LinearGradientBrush(
                            gradRect,
                            Color.FromArgb((int)(210 * snowOp), 246, 250, 255),
                            Color.FromArgb((int)(165 * snowOp), 205, 224, 246),
                            LinearGradientMode.Vertical))
                        {
                            g.FillPath(driftBr, driftPath);
                        }
                    }
                    using (Pen crestPen = new Pen(Color.FromArgb((int)(225 * snowOp), 255, 255, 255), 1.2f))
                        g.DrawLines(crestPen, crest);
                }

                for (int i = 0; i < settledFlakes.Count; i++)
                {
                    SettledFlake sf = settledFlakes[i];
                    float lifeRatio = Math.Max(0f, Math.Min(1f, sf.Life / Math.Max(0.1f, sf.MaxLife)));
                    float fadeOut = lifeRatio < 0.35f ? (lifeRatio / 0.35f) : 1f;
                    int alpha = (int)(sf.BaseAlpha * fadeOut * snowOp * 0.85f);
                    if (alpha <= 3) continue;
                    if (sf.Style >= 1)
                    {
                        UiAnim.DrawSnowflake(g, sf.X, sf.Y, sf.Radius * 1.15f, sf.Angle,
                            Color.FromArgb(alpha, PointColor), Math.Max(0.85f, sf.Radius * 0.30f), detailed: false);
                    }
                    else
                    {
                        pointBrush.Color = Color.FromArgb(alpha, PointColor);
                        float d = sf.Radius * 1.8f;
                        g.FillEllipse(pointBrush, sf.X - d * 0.5f, sf.Y - d * 0.5f, d, d);
                    }
                }

                for (int i = 0; i < n; i++)
                {
                    Particle p = particles[i];
                    int alpha = (int)(p.BaseAlpha * p.Fade * snowOp);
                    if (alpha <= 3) continue;
                    if (p.Style == 0)
                    {
                        int glowAlpha = Math.Max(2, (int)(alpha * 0.35f));
                        float glowR = p.Radius * 1.6f;
                        pointBrush.Color = Color.FromArgb(glowAlpha, LineColor);
                        g.FillEllipse(pointBrush, p.X - glowR, p.Y - glowR, glowR * 2f, glowR * 2f);

                        pointBrush.Color = Color.FromArgb(alpha, PointColor);
                        float d = p.Radius * 2f;
                        g.FillEllipse(pointBrush, p.X - p.Radius, p.Y - p.Radius, d, d);
                    }
                    else
                    {
                        UiAnim.DrawSnowflake(g, p.X, p.Y, p.Radius * 1.45f, p.Angle,
                            Color.FromArgb(alpha, PointColor), Math.Max(0.95f, p.Radius * 0.36f), detailed: p.Style == 2);
                    }
                }
            }
            else
            {
                float maxP2 = MaxParticleDistance * MaxParticleDistance;
                float maxC2 = MaxCursorDistance * MaxCursorDistance;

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

                for (int i = 0; i < n; i++)
                {
                    Particle p = particles[i];
                    int alpha = (int)(p.BaseAlpha * p.Fade * opacity);
                    if (alpha <= 2) continue;
                    pointBrush.Color = Color.FromArgb(alpha, PointColor);
                    float d = p.Radius * 2f;
                    g.FillEllipse(pointBrush, p.X - p.Radius, p.Y - p.Radius, d, d);
                }
            }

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
            DetachPump();
            timer.Dispose();
            linePen.Dispose();
            cursorPen.Dispose();
            pointBrush.Dispose();
        }
    }

    public sealed class ParticleOverlayForm : Form
    {
        const int WS_EX_LAYERED = 0x80000;
        const int WS_EX_TRANSPARENT = 0x20;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x80;

        readonly Form targetForm;
        readonly ParticleField field;
        readonly LayeredDibSurface dib = new LayeredDibSurface();
        bool dragSuspended;
        Size lastSize;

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

            field.AttachPumpHost(targetForm);
            field.FrameReady += RenderFrame;
            targetForm.LocationChanged += delegate { SyncBounds(); };
            targetForm.SizeChanged += delegate { SyncBounds(); };
            targetForm.VisibleChanged += delegate { SyncVisibility(); };
        }

        public void SetDragSuspended(bool suspended)
        {
            if (dragSuspended == suspended) return;
            dragSuspended = suspended;
            field.SetDragSuspended(suspended);
            if (suspended)
            {
                if (Visible) Hide();
            }
            else
            {
                SyncVisibility();
                if (Visible && field.Enabled) RenderFrame();
            }
        }

        public void SyncBounds()
        {
            if (IsDisposed || targetForm.IsDisposed || !targetForm.IsHandleCreated) return;
            if (dragSuspended || !field.Enabled || targetForm.WindowState == FormWindowState.Minimized || !targetForm.Visible)
            {
                if (Visible) Hide();
                return;
            }
            Point pt = targetForm.PointToScreen(Point.Empty);
            Size sz = targetForm.ClientSize;
            if (sz.Width < 10 || sz.Height < 10) return;

            if (Bounds.Location != pt || Bounds.Size != sz)
                Bounds = new Rectangle(pt, sz);
            if (sz != lastSize || dib.Canvas == null)
            {
                lastSize = sz;
                field.Resize(sz.Width, sz.Height);
                dib.EnsureSize(sz.Width, sz.Height);
            }
        }

        public void SyncVisibility()
        {
            if (IsDisposed || targetForm.IsDisposed || !targetForm.IsHandleCreated) return;
            bool shouldShow = !dragSuspended && field.Enabled && targetForm.Visible && targetForm.WindowState != FormWindowState.Minimized;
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

        public void ForceRedraw()
        {
            SyncVisibility();
            if (Visible && field.Enabled)
                RenderFrame();
        }

        void RenderFrame()
        {
            if (IsDisposed || dragSuspended || !field.Enabled || !Visible || !IsHandleCreated || targetForm.IsDisposed) return;
            if (targetForm.WindowState == FormWindowState.Minimized || !targetForm.Visible) return;

            Size sz = targetForm.ClientSize;
            if (sz.Width < 10 || sz.Height < 10) return;
            if (!dib.EnsureSize(sz.Width, sz.Height)) return;

            Point cursorLocal = targetForm.PointToClient(Control.MousePosition);
            field.SetCursor(cursorLocal, targetForm.ClientRectangle.Contains(cursorLocal));

            dib.Clear();
            using (Graphics g = Graphics.FromImage(dib.Canvas))
            {
                field.Draw(g, 0f, 0f, OverlayOpacity);
            }

            Point pt = targetForm.PointToScreen(Point.Empty);
            dib.PushToLayeredWindow(Handle, pt.X, pt.Y, 255);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                field.FrameReady -= RenderFrame;
                field.AttachPumpHost(null);
                dib.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
