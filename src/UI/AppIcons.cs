using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace ZapretManager
{
    public enum TrayIconState
    {
        Stopped,
        Running,
        Busy,
        Warning
    }

    public enum GlyphKind
    {
        Shield,
        Pulse,
        Package,
        Service,
        Settings,
        Terminal,
        Folder,
        Sun,
        Moon,
        ArrowRight,
        Power,
        Check,
        Warning,
        Info,
        Save,
        Trash
    }

    public static class AppIcons
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool DestroyIcon(IntPtr hIcon);

        static readonly Color BrandBg = Color.FromArgb(28, 28, 31);
        static readonly Color DefaultBrandChevron = Color.FromArgb(34, 211, 238);
        static readonly Color DefaultBrandShield = Color.FromArgb(14, 165, 233);

        static readonly Dictionary<long, Icon> trayCache = new Dictionary<long, Icon>();
        static readonly Dictionary<long, Icon> appIconCache = new Dictionary<long, Icon>();

        static Color BlendColor(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static void ResolveBrandColors(Color? accentOverride, out Color shieldColor, out Color chevronColor)
        {
            Color baseAccent = accentOverride ?? (Theme.Current != null ? Theme.Current.Accent : DefaultBrandShield);
            float lum = (0.299f * baseAccent.R + 0.587f * baseAccent.G + 0.114f * baseAccent.B) / 255f;
            shieldColor = lum < 0.20f ? BlendColor(baseAccent, Color.White, 0.28f) : baseAccent;
            if (shieldColor.ToArgb() == DefaultBrandShield.ToArgb())
                chevronColor = DefaultBrandChevron;
            else
                chevronColor = BlendColor(shieldColor, Color.White, 0.32f);
        }

        public static Bitmap GetBrandBitmap(int size, Color? statusDot = null, Color? accentOverride = null, bool? festiveHat = null)
        {
            Color shieldCol;
            Color chevronCol;
            ResolveBrandColors(accentOverride, out shieldCol, out chevronCol);
            bool withHat = festiveHat ?? (Theme.Current != null && Theme.Current.IsNewYear);

            int hi = Math.Max(64, size * 2);
            using (Bitmap big = new Bitmap(hi, hi, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(big))
                {
                    ConfigureQuality(g);
                    g.Clear(Color.Transparent);

                    float s = hi;
                    float bx = s * 0.06f;
                    float by = withHat ? s * 0.14f : s * 0.06f;
                    float box = withHat ? s * 0.80f : s * 0.88f;
                    float radius = box * 0.24f;

                    using (GraphicsPath bg = CreateRoundedRectPath(bx, by, box, box, radius))
                    using (SolidBrush br = new SolidBrush(BrandBg))
                    {
                        g.FillPath(br, bg);
                    }

                    Func<float, float, PointF> mapPt = (ox, oy) => new PointF(
                        bx + box * ((ox - 0.06f) / 0.88f),
                        by + box * ((oy - 0.06f) / 0.88f));

                    PointF[] chevron = new PointF[]
                    {
                        mapPt(0.23f, 0.291f),
                        mapPt(0.33f, 0.291f),
                        mapPt(0.47f, 0.476f),
                        mapPt(0.33f, 0.661f),
                        mapPt(0.23f, 0.661f),
                        mapPt(0.37f, 0.476f)
                    };
                    using (SolidBrush cb = new SolidBrush(chevronCol))
                    {
                        g.FillPolygon(cb, chevron);
                    }

                    float stroke = Math.Max(3.5f, box * 0.095f);
                    using (Pen sp = new Pen(shieldCol, stroke)
                    {
                        StartCap = LineCap.Flat,
                        EndCap = LineCap.Flat,
                        LineJoin = LineJoin.Miter
                    })
                    {
                        PointF[] shield = new PointF[]
                        {
                            mapPt(0.45f, 0.291f),
                            mapPt(0.57f, 0.240f),
                            mapPt(0.76f, 0.320f),
                            mapPt(0.76f, 0.580f),
                            mapPt(0.57f, 0.800f),
                            mapPt(0.45f, 0.661f)
                        };
                        g.DrawLines(sp, shield);
                    }

                    if (withHat)
                        DrawBrandSantaHat(g, s);

                    if (statusDot.HasValue)
                    {
                        float r = s * 0.30f;
                        float dx = s - r - s * 0.04f;
                        float dy = s - r - s * 0.04f;
                        using (SolidBrush ring = new SolidBrush(BrandBg))
                            g.FillEllipse(ring, dx - s * 0.05f, dy - s * 0.05f, r + s * 0.10f, r + s * 0.10f);
                        using (SolidBrush dot = new SolidBrush(statusDot.Value))
                            g.FillEllipse(dot, dx, dy, r, r);
                    }
                }

                Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (Graphics gd = Graphics.FromImage(dst))
                {
                    ConfigureQuality(gd);
                    gd.Clear(Color.Transparent);
                    gd.DrawImage(big, 0, 0, size, size);
                }
                return dst;
            }
        }

        static void DrawBrandSantaHat(Graphics g, float s)
        {
            using (Pen shPen = new Pen(Color.FromArgb(95, 0, 0, 0), s * 0.115f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                g.DrawLine(shPen, s * 0.14f, s * 0.205f, s * 0.76f, s * 0.165f);
            }

            using (GraphicsPath hat = new GraphicsPath())
            {
                hat.AddBezier(
                    s * 0.15f, s * 0.19f,
                    s * 0.22f, s * 0.03f,
                    s * 0.40f, s * 0.01f,
                    s * 0.54f, s * 0.04f);
                hat.AddBezier(
                    s * 0.54f, s * 0.04f,
                    s * 0.70f, s * 0.07f,
                    s * 0.84f, s * 0.15f,
                    s * 0.89f, s * 0.26f);
                hat.AddBezier(
                    s * 0.89f, s * 0.26f,
                    s * 0.82f, s * 0.23f,
                    s * 0.77f, s * 0.18f,
                    s * 0.73f, s * 0.15f);
                hat.CloseFigure();

                using (SolidBrush red = new SolidBrush(Color.FromArgb(220, 38, 38)))
                    g.FillPath(red, hat);
            }

            using (Pen hiPen = new Pen(Color.FromArgb(145, 254, 150, 150), Math.Max(2f, s * 0.032f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                g.DrawCurve(hiPen, new[]
                {
                    new PointF(s * 0.24f, s * 0.135f),
                    new PointF(s * 0.48f, s * 0.055f),
                    new PointF(s * 0.72f, s * 0.12f)
                });
            }

            using (Pen shadePen = new Pen(Color.FromArgb(115, 127, 29, 29), Math.Max(1.6f, s * 0.022f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                g.DrawLine(shadePen, s * 0.62f, s * 0.12f, s * 0.74f, s * 0.165f);
            }

            using (Pen rimOut = new Pen(Color.FromArgb(165, 148, 163, 184), s * 0.122f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            using (Pen rimFur = new Pen(Color.FromArgb(248, 250, 252), s * 0.104f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                g.DrawLine(rimOut, s * 0.13f, s * 0.19f, s * 0.76f, s * 0.15f);
                g.DrawLine(rimFur, s * 0.13f, s * 0.19f, s * 0.76f, s * 0.15f);
            }

            float pomD = s * 0.15f;
            float pomX = s * 0.89f - pomD * 0.5f;
            float pomY = s * 0.28f - pomD * 0.5f;
            using (SolidBrush pomBr = new SolidBrush(Color.FromArgb(250, 252, 255)))
            using (Pen pomPen = new Pen(Color.FromArgb(160, 148, 163, 184), Math.Max(1.4f, s * 0.018f)))
            {
                g.FillEllipse(pomBr, pomX, pomY, pomD, pomD);
                g.DrawEllipse(pomPen, pomX, pomY, pomD, pomD);
            }
        }

        public static Icon GetAppIcon(Color? accentOverride = null, bool? festiveHat = null)
        {
            Color shieldCol;
            Color chevronCol;
            ResolveBrandColors(accentOverride, out shieldCol, out chevronCol);
            bool withHat = festiveHat ?? (Theme.Current != null && Theme.Current.IsNewYear);
            long key = ((withHat ? 1L : 0L) << 33) | (uint)shieldCol.ToArgb();
            Icon cached;
            if (appIconCache.TryGetValue(key, out cached))
                return cached;

            using (Bitmap bmp = GetBrandBitmap(64, null, accentOverride, withHat))
            {
                Icon ico = BitmapToIcon(bmp);
                if (appIconCache.Count < 32)
                    appIconCache[key] = ico;
                return ico;
            }
        }

        public static Icon GetTrayIcon(TrayIconState state, Color? accentOverride = null, bool? festiveHat = null)
        {
            Color shieldCol;
            Color chevronCol;
            ResolveBrandColors(accentOverride, out shieldCol, out chevronCol);
            bool withHat = festiveHat ?? (Theme.Current != null && Theme.Current.IsNewYear);
            long key = ((withHat ? 1L : 0L) << 40) | (((long)(int)state) << 32) | (uint)shieldCol.ToArgb();

            Icon cached;
            if (trayCache.TryGetValue(key, out cached))
                return cached;

            Color dotColor;
            switch (state)
            {
                case TrayIconState.Running: dotColor = Color.FromArgb(34, 197, 94); break;
                case TrayIconState.Busy: dotColor = chevronCol; break;
                case TrayIconState.Warning: dotColor = Color.FromArgb(245, 158, 11); break;
                default: dotColor = Color.FromArgb(239, 68, 68); break;
            }

            using (Bitmap bmp = GetBrandBitmap(32, dotColor, accentOverride, withHat))
            {
                Icon ico = BitmapToIcon(bmp);
                if (trayCache.Count < 128)
                    trayCache[key] = ico;
                return ico;
            }
        }

        public static void ExportMultiSizeIco(string filePath)
        {
            int[] sizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
            List<byte[]> frames = new List<byte[]>(sizes.Length);
            foreach (int sz in sizes)
            {
                using (Bitmap bmp = GetBrandBitmap(sz, null, DefaultBrandShield, festiveHat: false))
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    frames.Add(ms.ToArray());
                }
            }

            using (FileStream fs = File.Create(filePath))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((short)0);
                bw.Write((short)1);
                bw.Write((short)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int sz = sizes[i];
                    byte[] d = frames[i];
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((short)1);
                    bw.Write((short)32);
                    bw.Write(d.Length);
                    bw.Write(offset);
                    offset += d.Length;
                }
                foreach (byte[] d in frames) bw.Write(d);
            }
        }

        public static Bitmap RenderStatusBadge(TrayIconState state, int size = 48)
        {
            Color accent;
            GlyphKind sym;
            switch (state)
            {
                case TrayIconState.Running:
                    accent = Color.FromArgb(34, 197, 94);
                    sym = GlyphKind.Check;
                    break;
                case TrayIconState.Busy:
                    accent = Color.FromArgb(56, 189, 248);
                    sym = GlyphKind.Pulse;
                    break;
                case TrayIconState.Warning:
                    accent = Color.FromArgb(245, 158, 11);
                    sym = GlyphKind.Warning;
                    break;
                default:
                    accent = Color.FromArgb(239, 68, 68);
                    sym = GlyphKind.Power;
                    break;
            }

            int hi = size * 2;
            using (Bitmap big = new Bitmap(hi, hi, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(big))
                {
                    ConfigureQuality(g);
                    g.Clear(Color.Transparent);

                    float pad = hi * 0.06f;
                    float d = hi - pad * 2f;

                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(30, accent)))
                        g.FillEllipse(bg, pad, pad, d, d);

                    using (Pen ringPen = new Pen(Color.FromArgb(145, accent), Math.Max(2f, hi * 0.038f)))
                        g.DrawEllipse(ringPen, pad + hi * 0.02f, pad + hi * 0.02f, d - hi * 0.04f, d - hi * 0.04f);

                    int symSize = (int)(hi * 0.50f);
                    int offset = (hi - symSize) / 2;
                    using (Bitmap glyph = RenderGlyphDirect(sym, symSize, accent, hi * 0.055f))
                        g.DrawImage(glyph, offset, offset, symSize, symSize);
                }

                Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (Graphics gd = Graphics.FromImage(dst))
                {
                    ConfigureQuality(gd);
                    gd.Clear(Color.Transparent);
                    gd.DrawImage(big, 0, 0, size, size);
                }
                return dst;
            }
        }

        public static Bitmap RenderGlyph(GlyphKind kind, int size, Color color)
        {
            int hi = size * 2;
            using (Bitmap big = RenderGlyphDirect(kind, hi, color, Math.Max(2.6f, hi * 0.095f)))
            {
                Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(dst))
                {
                    ConfigureQuality(g);
                    g.Clear(Color.Transparent);
                    g.DrawImage(big, 0, 0, size, size);
                }
                return dst;
            }
        }

        static Bitmap RenderGlyphDirect(GlyphKind kind, int size, Color color, float stroke)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                ConfigureQuality(g);
                g.Clear(Color.Transparent);
                float s = size;

                using (Pen pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (SolidBrush brush = new SolidBrush(color))
                {
                    switch (kind)
                    {
                        case GlyphKind.Shield:
                            using (GraphicsPath p = new GraphicsPath())
                            {
                                p.AddLine(s * 0.50f, s * 0.12f, s * 0.82f, s * 0.24f);
                                p.AddLine(s * 0.82f, s * 0.24f, s * 0.82f, s * 0.52f);
                                p.AddBezier(s * 0.82f, s * 0.52f, s * 0.82f, s * 0.72f, s * 0.65f, s * 0.84f, s * 0.50f, s * 0.90f);
                                p.AddBezier(s * 0.50f, s * 0.90f, s * 0.35f, s * 0.84f, s * 0.18f, s * 0.72f, s * 0.18f, s * 0.52f);
                                p.AddLine(s * 0.18f, s * 0.52f, s * 0.18f, s * 0.24f);
                                p.CloseFigure();
                                g.DrawPath(pen, p);
                            }
                            break;

                        case GlyphKind.Pulse:
                            float barW = Math.Max(stroke * 1.12f, s * 0.115f);
                            using (Pen barPen = new Pen(color, barW) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            {
                                float yBot = s * 0.80f;
                                g.DrawLine(barPen, s * 0.19f, s * 0.65f, s * 0.19f, yBot);
                                g.DrawLine(barPen, s * 0.40f, s * 0.51f, s * 0.40f, yBot);
                                g.DrawLine(barPen, s * 0.61f, s * 0.36f, s * 0.61f, yBot);
                                g.DrawLine(barPen, s * 0.82f, s * 0.20f, s * 0.82f, yBot);
                            }
                            break;

                        case GlyphKind.Package:
                            PointF top = new PointF(s * 0.50f, s * 0.12f);
                            PointF left = new PointF(s * 0.17f, s * 0.30f);
                            PointF right = new PointF(s * 0.83f, s * 0.30f);
                            PointF mid = new PointF(s * 0.50f, s * 0.49f);
                            PointF bLeft = new PointF(s * 0.17f, s * 0.70f);
                            PointF bRight = new PointF(s * 0.83f, s * 0.70f);
                            PointF bottom = new PointF(s * 0.50f, s * 0.88f);
                            g.DrawPolygon(pen, new[] { top, right, bRight, bottom, bLeft, left });
                            g.DrawLine(pen, left, mid);
                            g.DrawLine(pen, right, mid);
                            g.DrawLine(pen, mid, bottom);
                            break;

                        case GlyphKind.Service:
                            DrawRoundedRect(g, pen, s * 0.15f, s * 0.16f, s * 0.70f, s * 0.27f, s * 0.08f);
                            DrawRoundedRect(g, pen, s * 0.15f, s * 0.57f, s * 0.70f, s * 0.27f, s * 0.08f);
                            g.FillEllipse(brush, s * 0.26f, s * 0.25f, s * 0.09f, s * 0.09f);
                            g.FillEllipse(brush, s * 0.26f, s * 0.66f, s * 0.09f, s * 0.09f);
                            g.DrawLine(pen, s * 0.48f, s * 0.30f, s * 0.73f, s * 0.30f);
                            g.DrawLine(pen, s * 0.48f, s * 0.70f, s * 0.73f, s * 0.70f);
                            break;

                        case GlyphKind.Settings:
                            g.DrawLine(pen, s * 0.16f, s * 0.28f, s * 0.84f, s * 0.28f);
                            g.DrawLine(pen, s * 0.16f, s * 0.50f, s * 0.84f, s * 0.50f);
                            g.DrawLine(pen, s * 0.16f, s * 0.72f, s * 0.84f, s * 0.72f);
                            g.FillEllipse(brush, s * 0.30f, s * 0.20f, s * 0.16f, s * 0.16f);
                            g.FillEllipse(brush, s * 0.56f, s * 0.42f, s * 0.16f, s * 0.16f);
                            g.FillEllipse(brush, s * 0.36f, s * 0.64f, s * 0.16f, s * 0.16f);
                            break;

                        case GlyphKind.Terminal:
                            DrawRoundedRect(g, pen, s * 0.13f, s * 0.18f, s * 0.74f, s * 0.64f, s * 0.10f);
                            g.DrawLines(pen, new[]
                            {
                                new PointF(s * 0.27f, s * 0.38f),
                                new PointF(s * 0.43f, s * 0.50f),
                                new PointF(s * 0.27f, s * 0.62f)
                            });
                            g.DrawLine(pen, s * 0.50f, s * 0.62f, s * 0.71f, s * 0.62f);
                            break;

                        case GlyphKind.Folder:
                            g.DrawLines(pen, new[]
                            {
                                new PointF(s * 0.15f, s * 0.25f),
                                new PointF(s * 0.41f, s * 0.25f),
                                new PointF(s * 0.49f, s * 0.35f),
                                new PointF(s * 0.85f, s * 0.35f),
                                new PointF(s * 0.85f, s * 0.78f),
                                new PointF(s * 0.15f, s * 0.78f),
                                new PointF(s * 0.15f, s * 0.25f)
                            });
                            break;

                        case GlyphKind.Sun:
                            g.DrawEllipse(pen, s * 0.33f, s * 0.33f, s * 0.34f, s * 0.34f);
                            for (int i = 0; i < 8; i++)
                            {
                                double ang = i * Math.PI / 4.0;
                                g.DrawLine(pen,
                                    s * 0.50f + (float)Math.Cos(ang) * s * 0.28f,
                                    s * 0.50f + (float)Math.Sin(ang) * s * 0.28f,
                                    s * 0.50f + (float)Math.Cos(ang) * s * 0.39f,
                                    s * 0.50f + (float)Math.Sin(ang) * s * 0.39f);
                            }
                            break;

                        case GlyphKind.Moon:
                            using (GraphicsPath moon = new GraphicsPath())
                            {
                                moon.AddArc(s * 0.18f, s * 0.18f, s * 0.64f, s * 0.64f, 45f, 250f);
                                moon.AddArc(s * 0.34f, s * 0.12f, s * 0.52f, s * 0.52f, 225f, -155f);
                                g.DrawPath(pen, moon);
                            }
                            break;

                        case GlyphKind.ArrowRight:
                            g.DrawLine(pen, s * 0.20f, s * 0.50f, s * 0.78f, s * 0.50f);
                            g.DrawLines(pen, new[]
                            {
                                new PointF(s * 0.54f, s * 0.26f),
                                new PointF(s * 0.78f, s * 0.50f),
                                new PointF(s * 0.54f, s * 0.74f)
                            });
                            break;

                        case GlyphKind.Power:
                            g.DrawArc(pen, s * 0.20f, s * 0.22f, s * 0.60f, s * 0.60f, -55f, 290f);
                            g.DrawLine(pen, s * 0.50f, s * 0.14f, s * 0.50f, s * 0.48f);
                            break;

                        case GlyphKind.Check:
                            g.DrawLines(pen, new[]
                            {
                                new PointF(s * 0.20f, s * 0.52f),
                                new PointF(s * 0.42f, s * 0.74f),
                                new PointF(s * 0.80f, s * 0.28f)
                            });
                            break;

                        case GlyphKind.Warning:
                            g.DrawPolygon(pen, new[]
                            {
                                new PointF(s * 0.50f, s * 0.16f),
                                new PointF(s * 0.84f, s * 0.82f),
                                new PointF(s * 0.16f, s * 0.82f)
                            });
                            g.DrawLine(pen, s * 0.50f, s * 0.40f, s * 0.50f, s * 0.59f);
                            g.FillEllipse(brush, s * 0.45f, s * 0.67f, s * 0.10f, s * 0.10f);
                            break;

                        case GlyphKind.Info:
                            g.DrawEllipse(pen, s * 0.14f, s * 0.14f, s * 0.72f, s * 0.72f);
                            g.FillEllipse(brush, s * 0.45f, s * 0.28f, s * 0.10f, s * 0.10f);
                            g.DrawLine(pen, s * 0.50f, s * 0.46f, s * 0.50f, s * 0.70f);
                            break;

                        case GlyphKind.Save:
                            g.DrawPolygon(pen, new[]
                            {
                                new PointF(s * 0.18f, s * 0.16f),
                                new PointF(s * 0.68f, s * 0.16f),
                                new PointF(s * 0.84f, s * 0.32f),
                                new PointF(s * 0.84f, s * 0.84f),
                                new PointF(s * 0.18f, s * 0.84f)
                            });
                            g.DrawLines(pen, new[]
                            {
                                new PointF(s * 0.32f, s * 0.16f),
                                new PointF(s * 0.32f, s * 0.38f),
                                new PointF(s * 0.62f, s * 0.38f),
                                new PointF(s * 0.62f, s * 0.16f)
                            });
                            DrawRoundedRect(g, pen, s * 0.30f, s * 0.56f, s * 0.40f, s * 0.28f, s * 0.04f);
                            break;

                        case GlyphKind.Trash:
                            g.DrawLine(pen, s * 0.18f, s * 0.28f, s * 0.82f, s * 0.28f);
                            g.DrawLines(pen, new[]
                            {
                                new PointF(s * 0.38f, s * 0.28f),
                                new PointF(s * 0.38f, s * 0.17f),
                                new PointF(s * 0.62f, s * 0.17f),
                                new PointF(s * 0.62f, s * 0.28f)
                            });
                            g.DrawLines(pen, new[]
                            {
                                new PointF(s * 0.25f, s * 0.28f),
                                new PointF(s * 0.30f, s * 0.84f),
                                new PointF(s * 0.70f, s * 0.84f),
                                new PointF(s * 0.75f, s * 0.28f)
                            });
                            g.DrawLine(pen, s * 0.42f, s * 0.43f, s * 0.43f, s * 0.71f);
                            g.DrawLine(pen, s * 0.58f, s * 0.43f, s * 0.57f, s * 0.71f);
                            break;
                    }
                }
            }
            return bmp;
        }

        static GraphicsPath CreateRoundedRectPath(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = r * 2f;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void DrawRoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath p = CreateRoundedRectPath(x, y, w, h, r))
                g.DrawPath(pen, p);
        }

        static void ConfigureQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
        }

        static Icon BitmapToIcon(Bitmap bmp)
        {
            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using (Icon temp = Icon.FromHandle(hIcon))
                    return (Icon)temp.Clone();
            }
            finally { DestroyIcon(hIcon); }
        }
    }
}
