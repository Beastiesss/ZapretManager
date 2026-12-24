using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ZapretManager
{
    public enum AppThemeMode
    {
        Dark,
        Light,
        NeuralDark,
        NeuralLight,
        NewYear
    }

    public sealed class ThemePalette
    {
        public AppThemeMode Mode;
        public bool IsDark;
        public bool HasParticles;
        public bool IsNewYear;
        public Color BgMain;
        public Color BgSidebar;
        public Color BgCard;
        public Color BgInput;
        public Color BgHover;
        public Color BgSelected;
        public Color Border;
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color Accent;
        public Color AccentHover;
        public Color AccentText;
        public Color Success;
        public Color Warning;
        public Color Danger;
        public Color LogBg;
        public Color ParticlePoint;
        public Color ParticleLine;
        public Color ParticleCursor;
    }

    public static class Theme
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        static extern bool SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        const int DWMWA_USE_IMMERSIVE_DARK_MODE_20 = 20;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE_19 = 19;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWCP_ROUND = 2;
        const int DWMWA_CAPTION_COLOR = 35;
        const int DWMWA_TEXT_COLOR = 36;
        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOMOVE = 0x0002;
        const uint SWP_NOZORDER = 0x0004;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_FRAMECHANGED = 0x0020;
        const int WM_NCACTIVATE = 0x0086;

        public static float GetDpiFactor(Control c)
        {
            int dpi = (c != null && !c.IsDisposed && c.DeviceDpi > 0) ? c.DeviceDpi : 96;
            return dpi / 96f;
        }

        public static int Scale(Control c, int logicalPx)
        {
            return (int)Math.Round(logicalPx * GetDpiFactor(c));
        }

        public static int ScaleDpi(int logicalPx, int deviceDpi)
        {
            int dpi = deviceDpi > 0 ? deviceDpi : 96;
            return (int)Math.Round(logicalPx * (dpi / 96f));
        }

        public static Color ResolveParentBg(Control c, Color fallback)
        {
            Control cur = c != null ? c.Parent : null;
            while (cur != null)
            {
                if (cur.BackColor != Color.Empty && cur.BackColor != Color.Transparent && cur.BackColor.A == 255)
                    return cur.BackColor;
                cur = cur.Parent;
            }
            return fallback;
        }

        public static GraphicsPath CreateRoundedPath(RectangleF r, float radius)
        {
            GraphicsPath gp = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                gp.AddRectangle(r);
                return gp;
            }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        public static Bitmap CaptureBlurredClientBackdrop(Form owner)
        {
            if (owner == null || owner.IsDisposed || !owner.IsHandleCreated) return null;
            Size clientSz = owner.ClientSize;
            if (clientSz.Width < 10 || clientSz.Height < 10) return null;

            try
            {
                owner.Update();
                Rectangle winBounds = owner.Bounds;
                if (winBounds.Width < 10 || winBounds.Height < 10) return null;

                Point clientOrigin = owner.PointToScreen(Point.Empty);
                int offsetX = Math.Max(0, clientOrigin.X - winBounds.Left);
                int offsetY = Math.Max(0, clientOrigin.Y - winBounds.Top);

                using (Bitmap fullWin = new Bitmap(winBounds.Width, winBounds.Height, PixelFormat.Format24bppRgb))
                {
                    using (Graphics gf = Graphics.FromImage(fullWin))
                        gf.Clear(Current.BgMain);
                    owner.DrawToBitmap(fullWin, new Rectangle(0, 0, winBounds.Width, winBounds.Height));

                    using (Bitmap raw = new Bitmap(clientSz.Width, clientSz.Height, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics gr = Graphics.FromImage(raw))
                        {
                            gr.Clear(Current.BgMain);
                            Rectangle srcRect = new Rectangle(offsetX, offsetY, clientSz.Width, clientSz.Height);
                            gr.DrawImage(fullWin, new Rectangle(0, 0, clientSz.Width, clientSz.Height), srcRect, GraphicsUnit.Pixel);
                        }

                        int w1 = Math.Max(24, clientSz.Width / 3);
                        int h1 = Math.Max(24, clientSz.Height / 3);
                        int w2 = Math.Max(12, clientSz.Width / 7);
                        int h2 = Math.Max(12, clientSz.Height / 7);

                        using (Bitmap pass1 = new Bitmap(w1, h1, PixelFormat.Format24bppRgb))
                        using (Bitmap pass2 = new Bitmap(w2, h2, PixelFormat.Format24bppRgb))
                        using (Bitmap pass3 = new Bitmap(w1, h1, PixelFormat.Format24bppRgb))
                        {
                            using (Graphics g1 = Graphics.FromImage(pass1))
                                DrawClampedResample(g1, raw, w1, h1, InterpolationMode.HighQualityBilinear);
                            using (Graphics g2 = Graphics.FromImage(pass2))
                                DrawClampedResample(g2, pass1, w2, h2, InterpolationMode.HighQualityBilinear);
                            using (Graphics g3 = Graphics.FromImage(pass3))
                                DrawClampedResample(g3, pass2, w1, h1, InterpolationMode.HighQualityBicubic);

                            Bitmap blurred = new Bitmap(clientSz.Width, clientSz.Height, PixelFormat.Format24bppRgb);
                            using (Graphics gb = Graphics.FromImage(blurred))
                                DrawClampedResample(gb, pass3, clientSz.Width, clientSz.Height, InterpolationMode.HighQualityBicubic);
                            return blurred;
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        static void DrawClampedResample(Graphics g, Bitmap src, int dstW, int dstH, InterpolationMode mode)
        {
            g.InterpolationMode = mode;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = CompositingMode.SourceCopy;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(src, new Rectangle(0, 0, dstW, dstH), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
        }

        public static void AttachFadeIn(Form form, int durationMs = 170, Action onFinished = null)
        {
            if (form == null || form.IsDisposed) return;
            form.Opacity = 0.0;
            bool started = false;
            System.Windows.Forms.Timer t = null;
            Stopwatch sw = new Stopwatch();
            double dur = Math.Max(60.0, durationMs);

            form.Shown += delegate
            {
                if (started || form.IsDisposed) return;
                started = true;
                form.Opacity = 0.0;
                sw.Restart();
                t = new System.Windows.Forms.Timer { Interval = 16 };
                t.Tick += delegate
                {
                    if (form.IsDisposed)
                    {
                        t.Stop();
                        t.Dispose();
                        return;
                    }
                    double u = Math.Min(1.0, sw.Elapsed.TotalMilliseconds / dur);
                    double inv = 1.0 - u;
                    form.Opacity = 1.0 - inv * inv * inv;
                    if (u >= 1.0)
                    {
                        form.Opacity = 1.0;
                        t.Stop();
                        t.Dispose();
                        t = null;
                        if (onFinished != null) onFinished();
                    }
                };
                t.Start();
            };

            form.Disposed += delegate
            {
                if (t != null)
                {
                    try { t.Stop(); t.Dispose(); } catch { }
                    t = null;
                }
            };
        }

        public static readonly ThemePalette Dark = new ThemePalette
        {
            Mode = AppThemeMode.Dark,
            IsDark = true,
            HasParticles = false,
            BgMain = Color.FromArgb(18, 18, 20),
            BgSidebar = Color.FromArgb(23, 23, 26),
            BgCard = Color.FromArgb(28, 28, 31),
            BgInput = Color.FromArgb(21, 21, 24),
            BgHover = Color.FromArgb(39, 39, 43),
            BgSelected = Color.FromArgb(46, 46, 51),
            Border = Color.FromArgb(44, 44, 49),
            TextPrimary = Color.FromArgb(244, 244, 246),
            TextSecondary = Color.FromArgb(170, 170, 176),
            TextMuted = Color.FromArgb(120, 120, 126),
            Accent = Color.FromArgb(14, 165, 233),
            AccentHover = Color.FromArgb(56, 189, 248),
            AccentText = Color.White,
            Success = Color.FromArgb(34, 197, 94),
            Warning = Color.FromArgb(245, 158, 11),
            Danger = Color.FromArgb(239, 68, 68),
            LogBg = Color.FromArgb(14, 14, 16)
        };

        public static readonly ThemePalette Light = new ThemePalette
        {
            Mode = AppThemeMode.Light,
            IsDark = false,
            HasParticles = false,
            BgMain = Color.FromArgb(244, 244, 245),
            BgSidebar = Color.FromArgb(255, 255, 255),
            BgCard = Color.FromArgb(255, 255, 255),
            BgInput = Color.FromArgb(249, 249, 250),
            BgHover = Color.FromArgb(235, 235, 238),
            BgSelected = Color.FromArgb(228, 228, 232),
            Border = Color.FromArgb(222, 222, 226),
            TextPrimary = Color.FromArgb(24, 24, 27),
            TextSecondary = Color.FromArgb(92, 92, 98),
            TextMuted = Color.FromArgb(138, 138, 145),
            Accent = Color.FromArgb(2, 132, 199),
            AccentHover = Color.FromArgb(14, 165, 233),
            AccentText = Color.White,
            Success = Color.FromArgb(22, 163, 74),
            Warning = Color.FromArgb(217, 119, 6),
            Danger = Color.FromArgb(220, 38, 38),
            LogBg = Color.FromArgb(250, 250, 251)
        };

        public static readonly ThemePalette NeuralDark = new ThemePalette
        {
            Mode = AppThemeMode.NeuralDark,
            IsDark = true,
            HasParticles = true,
            BgMain = Color.FromArgb(18, 18, 20),
            BgSidebar = Color.FromArgb(23, 23, 26),
            BgCard = Color.FromArgb(28, 28, 31),
            BgInput = Color.FromArgb(21, 21, 24),
            BgHover = Color.FromArgb(39, 39, 43),
            BgSelected = Color.FromArgb(46, 46, 51),
            Border = Color.FromArgb(44, 44, 49),
            TextPrimary = Color.FromArgb(244, 244, 246),
            TextSecondary = Color.FromArgb(170, 170, 176),
            TextMuted = Color.FromArgb(120, 120, 126),
            Accent = Color.FromArgb(14, 165, 233),
            AccentHover = Color.FromArgb(56, 189, 248),
            AccentText = Color.White,
            Success = Color.FromArgb(34, 197, 94),
            Warning = Color.FromArgb(245, 158, 11),
            Danger = Color.FromArgb(239, 68, 68),
            LogBg = Color.FromArgb(14, 14, 16),
            ParticlePoint = Color.White,
            ParticleLine = Color.FromArgb(196, 196, 200),
            ParticleCursor = Color.White
        };

        public static readonly ThemePalette NeuralLight = new ThemePalette
        {
            Mode = AppThemeMode.NeuralLight,
            IsDark = false,
            HasParticles = true,
            BgMain = Color.FromArgb(245, 245, 246),
            BgSidebar = Color.FromArgb(255, 255, 255),
            BgCard = Color.FromArgb(255, 255, 255),
            BgInput = Color.FromArgb(249, 249, 250),
            BgHover = Color.FromArgb(236, 236, 239),
            BgSelected = Color.FromArgb(228, 228, 232),
            Border = Color.FromArgb(220, 220, 224),
            TextPrimary = Color.FromArgb(24, 24, 27),
            TextSecondary = Color.FromArgb(88, 88, 94),
            TextMuted = Color.FromArgb(136, 136, 142),
            Accent = Color.FromArgb(2, 132, 199),
            AccentHover = Color.FromArgb(14, 165, 233),
            AccentText = Color.White,
            Success = Color.FromArgb(22, 163, 74),
            Warning = Color.FromArgb(217, 119, 6),
            Danger = Color.FromArgb(220, 38, 38),
            LogBg = Color.FromArgb(250, 250, 251),
            ParticlePoint = Color.FromArgb(32, 32, 36),
            ParticleLine = Color.FromArgb(72, 72, 78),
            ParticleCursor = Color.FromArgb(24, 24, 27)
        };

        public static readonly ThemePalette NewYear = new ThemePalette
        {
            Mode = AppThemeMode.NewYear,
            IsDark = true,
            HasParticles = true,
            IsNewYear = true,
            BgMain = Color.FromArgb(18, 18, 20),
            BgSidebar = Color.FromArgb(23, 23, 26),
            BgCard = Color.FromArgb(28, 28, 31),
            BgInput = Color.FromArgb(21, 21, 24),
            BgHover = Color.FromArgb(39, 39, 43),
            BgSelected = Color.FromArgb(46, 46, 51),
            Border = Color.FromArgb(44, 44, 49),
            TextPrimary = Color.FromArgb(244, 244, 246),
            TextSecondary = Color.FromArgb(170, 170, 176),
            TextMuted = Color.FromArgb(120, 120, 126),
            Accent = Color.FromArgb(225, 29, 72),
            AccentHover = Color.FromArgb(244, 63, 94),
            AccentText = Color.White,
            Success = Color.FromArgb(34, 197, 94),
            Warning = Color.FromArgb(245, 158, 11),
            Danger = Color.FromArgb(239, 68, 68),
            LogBg = Color.FromArgb(14, 14, 16),
            ParticlePoint = Color.FromArgb(245, 250, 255),
            ParticleLine = Color.FromArgb(186, 230, 253),
            ParticleCursor = Color.White
        };

        public static ThemePalette Current { get; private set; } = Dark;
        public static Color? CustomAccent { get; private set; }
        public static Color? CustomBackground { get; private set; }

        public static Color SanitizeCustomBackground(Color raw, bool isDark)
        {
            float h, s, l;
            RgbToHsl(raw, out h, out s, out l);
            if (isDark)
            {
                l = Math.Max(0.055f, Math.Min(0.145f, l));
                s = Math.Max(0f, Math.Min(0.28f, s));
            }
            else
            {
                l = Math.Max(0.89f, Math.Min(0.975f, l));
                s = Math.Max(0f, Math.Min(0.24f, s));
            }
            return HslToRgb(h, s, l);
        }

        static void RgbToHsl(Color c, out float h, out float s, out float l)
        {
            float r = c.R / 255f;
            float g = c.G / 255f;
            float b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            float d = max - min;
            l = (max + min) * 0.5f;
            if (d <= 0.0001f)
            {
                h = 0f;
                s = 0f;
                return;
            }
            s = l > 0.5f ? d / Math.Max(0.0001f, 2f - max - min) : d / Math.Max(0.0001f, max + min);
            if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * (((b - r) / d) + 2f);
            else h = 60f * (((r - g) / d) + 4f);
            if (h < 0f) h += 360f;
        }

        static Color HslToRgb(float h, float s, float l)
        {
            h = ((h % 360f) + 360f) % 360f;
            s = Math.Max(0f, Math.Min(1f, s));
            l = Math.Max(0f, Math.Min(1f, l));
            float c = (1f - Math.Abs(2f * l - 1f)) * s;
            float x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
            float m = l - c * 0.5f;
            float r = 0f, g = 0f, b = 0f;
            if (h < 60f) { r = c; g = x; }
            else if (h < 120f) { r = x; g = c; }
            else if (h < 180f) { g = c; b = x; }
            else if (h < 240f) { g = x; b = c; }
            else if (h < 300f) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, (int)Math.Round((r + m) * 255f))),
                Math.Max(0, Math.Min(255, (int)Math.Round((g + m) * 255f))),
                Math.Max(0, Math.Min(255, (int)Math.Round((b + m) * 255f))));
        }

        public static ThemePalette GetBasePalette(AppThemeMode mode)
        {
            switch (mode)
            {
                case AppThemeMode.Light: return Light;
                case AppThemeMode.NeuralDark: return NeuralDark;
                case AppThemeMode.NeuralLight: return NeuralLight;
                case AppThemeMode.NewYear: return NewYear;
                default: return Dark;
            }
        }

        public static ThemePalette GetPalette(AppThemeMode mode)
        {
            return BuildPalette(mode, CustomAccent, CustomBackground);
        }

        public static Color DefaultAccentFor(AppThemeMode mode)
        {
            return GetBasePalette(mode).Accent;
        }

        public static ThemePalette BuildPalette(AppThemeMode mode, Color? customAccent)
        {
            return BuildPalette(mode, customAccent, CustomBackground);
        }

        public static ThemePalette BuildPalette(AppThemeMode mode, Color? customAccent, Color? customBackground)
        {
            ThemePalette b = GetBasePalette(mode);
            if (!customAccent.HasValue && !customBackground.HasValue) return b;

            Color accent = customAccent.HasValue ? customAccent.Value : b.Accent;
            float lum = (0.299f * accent.R + 0.587f * accent.G + 0.114f * accent.B) / 255f;

            Color bgMain = b.BgMain;
            Color bgSidebar = b.BgSidebar;
            Color bgCard = b.BgCard;
            Color bgInput = b.BgInput;
            Color bgHover = b.BgHover;
            Color border = b.Border;
            Color logBg = b.LogBg;

            if (customBackground.HasValue)
            {
                bgMain = SanitizeCustomBackground(customBackground.Value, b.IsDark);
                if (b.IsDark)
                {
                    bgSidebar = Blend(bgMain, Color.White, 0.025f);
                    bgCard = Blend(bgMain, Color.White, 0.052f);
                    bgInput = Blend(bgMain, Color.White, 0.015f);
                    bgHover = Blend(bgMain, Color.White, 0.105f);
                    border = Blend(bgMain, Color.White, 0.13f);
                    logBg = Blend(bgMain, Color.Black, 0.24f);
                }
                else
                {
                    bgSidebar = Blend(bgMain, Color.White, 0.65f);
                    bgCard = Blend(bgMain, Color.White, 0.72f);
                    bgInput = Blend(bgMain, Color.White, 0.35f);
                    bgHover = Blend(bgMain, Color.Black, 0.05f);
                    border = Blend(bgMain, Color.Black, 0.11f);
                    logBg = Blend(bgMain, Color.White, 0.45f);
                }
            }

            Color bgSelected = b.IsDark ? Blend(bgSidebar, accent, 0.18f) : Blend(Color.White, accent, 0.14f);
            Color accentHover = customAccent.HasValue
                ? (b.IsDark ? Blend(accent, Color.White, 0.22f) : Blend(accent, Color.Black, 0.14f))
                : b.AccentHover;
            Color accentText = customAccent.HasValue
                ? (lum > 0.65f ? Color.FromArgb(24, 24, 27) : Color.White)
                : b.AccentText;

            return new ThemePalette
            {
                Mode = b.Mode,
                IsDark = b.IsDark,
                HasParticles = b.HasParticles,
                IsNewYear = b.IsNewYear,
                BgMain = bgMain,
                BgSidebar = bgSidebar,
                BgCard = bgCard,
                BgInput = bgInput,
                BgHover = bgHover,
                BgSelected = bgSelected,
                Border = border,
                TextPrimary = b.TextPrimary,
                TextSecondary = b.TextSecondary,
                TextMuted = b.TextMuted,
                Accent = accent,
                AccentHover = accentHover,
                AccentText = accentText,
                Success = b.Success,
                Warning = b.Warning,
                Danger = b.Danger,
                LogBg = logBg,
                ParticlePoint = b.ParticlePoint,
                ParticleLine = b.ParticleLine,
                ParticleCursor = b.ParticleCursor
            };
        }

        static Color Blend(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        static bool TryParseHex(string hex, out Color color)
        {
            color = Color.Empty;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return false;
            int rgb;
            if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out rgb))
                return false;
            color = Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            return true;
        }

        public static string ToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static void LoadSaved()
        {
            string saved = Settings.Get("Theme", "dark");
            AppThemeMode mode = AppThemeMode.Dark;
            if (string.Equals(saved, "light", StringComparison.OrdinalIgnoreCase)) mode = AppThemeMode.Light;
            else if (string.Equals(saved, "neural-dark", StringComparison.OrdinalIgnoreCase)) mode = AppThemeMode.NeuralDark;
            else if (string.Equals(saved, "neural-light", StringComparison.OrdinalIgnoreCase)) mode = AppThemeMode.NeuralLight;
            else if (string.Equals(saved, "new-year", StringComparison.OrdinalIgnoreCase)) mode = AppThemeMode.NewYear;

            Color parsed;
            if (TryParseHex(Settings.Get("ThemeAccent", ""), out parsed))
                CustomAccent = parsed;
            else
                CustomAccent = null;

            Color parsedBg;
            if (TryParseHex(Settings.Get("ThemeBg", ""), out parsedBg))
                CustomBackground = SanitizeCustomBackground(parsedBg, GetBasePalette(mode).IsDark);
            else
                CustomBackground = null;

            Current = BuildPalette(mode, CustomAccent, CustomBackground);
        }

        public static Color LerpColorHsl(Color from, Color to, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            if (t <= 0f) return from;
            if (t >= 1f) return to;

            float h1, s1, l1, h2, s2, l2;
            RgbToHsl(from, out h1, out s1, out l1);
            RgbToHsl(to, out h2, out s2, out l2);

            if (s1 < 0.04f && s2 >= 0.04f) h1 = h2;
            else if (s2 < 0.04f && s1 >= 0.04f) h2 = h1;

            float dh = h2 - h1;
            if (dh > 180f) dh -= 360f;
            else if (dh < -180f) dh += 360f;

            float h = h1 + dh * t;
            float s = s1 + (s2 - s1) * t;
            float l = l1 + (l2 - l1) * t;
            return HslToRgb(h, s, l);
        }

        public static void SetTransientAccent(Color accent)
        {
            Current = BuildPalette(Current.Mode, accent, CustomBackground);
        }

        public static void SetTheme(AppThemeMode mode, Color? customAccent)
        {
            SetTheme(mode, customAccent, CustomBackground);
        }

        public static void SetTheme(AppThemeMode mode, Color? customAccent, Color? customBackground)
        {
            CustomAccent = customAccent;
            bool isDark = GetBasePalette(mode).IsDark;
            CustomBackground = customBackground.HasValue
                ? (Color?)SanitizeCustomBackground(customBackground.Value, isDark)
                : null;
            Current = BuildPalette(mode, CustomAccent, CustomBackground);
            string key = mode == AppThemeMode.Light ? "light"
                       : mode == AppThemeMode.NeuralDark ? "neural-dark"
                       : mode == AppThemeMode.NeuralLight ? "neural-light"
                       : mode == AppThemeMode.NewYear ? "new-year"
                       : "dark";
            Settings.Set("Theme", key);
            Settings.Set("ThemeAccent", customAccent.HasValue ? ToHex(customAccent.Value) : "");
            Settings.Set("ThemeBg", CustomBackground.HasValue ? ToHex(CustomBackground.Value) : "");
        }

        public static void SetMode(AppThemeMode mode)
        {
            SetTheme(mode, CustomAccent);
        }

        public static bool IsFirstRun()
        {
            return string.IsNullOrEmpty(Settings.Get("FirstRunCompleted", ""));
        }

        public static void MarkFirstRunCompleted()
        {
            Settings.Set("FirstRunCompleted", "1");
        }

        public static void ApplyTitleBar(Form form, ThemePalette p)
        {
            if (form == null || !form.IsHandleCreated) return;
            try
            {
                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                int val = p.IsDark ? 1 : 0;
                if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_20, ref val, sizeof(int)) != 0)
                    DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_19, ref val, sizeof(int));

                Color cap = p.BgSidebar;
                int capRef = cap.R | (cap.G << 8) | (cap.B << 16);
                DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref capRef, sizeof(int));

                Color txt = p.TextPrimary;
                int txtRef = txt.R | (txt.G << 8) | (txt.B << 16);
                DwmSetWindowAttribute(form.Handle, DWMWA_TEXT_COLOR, ref txtRef, sizeof(int));

                if (form.FormBorderStyle != FormBorderStyle.None)
                {
                    SetWindowPos(form.Handle, IntPtr.Zero, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                    SendMessage(form.Handle, WM_NCACTIVATE, IntPtr.Zero, IntPtr.Zero);
                    SendMessage(form.Handle, WM_NCACTIVATE, (IntPtr)1, IntPtr.Zero);
                }
            }
            catch { }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        const int EM_SETCUEBANNER = 0x1501;

        public static void SetCueBanner(TextBox tb, string text)
        {
            if (tb == null || string.IsNullOrEmpty(text)) return;
            Action apply = delegate
            {
                if (!tb.IsDisposed && tb.IsHandleCreated)
                    SendMessageW(tb.Handle, EM_SETCUEBANNER, (IntPtr)1, text);
            };
            if (tb.IsHandleCreated) apply();
            else tb.HandleCreated += delegate { apply(); };
        }

        public static void ApplyNativeScrollbars(Control root, ThemePalette p)
        {
            if (root == null || root.IsDisposed || !root.IsHandleCreated) return;
            try
            {
                if (root is ThemedComboBox tcb)
                {
                    tcb.RefreshTheme();
                }
                else if (root is ComboBox cb)
                {
                    SetWindowTheme(cb.Handle, p.IsDark ? "DarkMode_CFD" : "Explorer", null);
                }
                else if (root is ScrollableControl || root is ListView || root is ListBox || root is TextBoxBase)
                {
                    SetWindowTheme(root.Handle, p.IsDark ? "DarkMode_Explorer" : "Explorer", null);
                }
            }
            catch { }

            foreach (Control child in root.Controls)
                ApplyNativeScrollbars(child, p);
        }

        public static Color SecondaryButtonFill(ThemePalette p)
        {
            return p.IsDark ? Color.FromArgb(50, 50, 55) : Color.FromArgb(236, 236, 240);
        }

        public static Color SecondaryButtonBorder(ThemePalette p)
        {
            return p.IsDark ? Color.FromArgb(74, 74, 81) : Color.FromArgb(196, 196, 204);
        }

        public static Color SecondaryButtonHover(ThemePalette p)
        {
            return p.IsDark ? Color.FromArgb(62, 62, 68) : Color.FromArgb(224, 224, 230);
        }

        public static Color DisabledButtonFill(ThemePalette p)
        {
            return p.IsDark ? Color.FromArgb(32, 32, 35) : Color.FromArgb(245, 245, 247);
        }

        public static Color DisabledButtonBorder(ThemePalette p)
        {
            return p.IsDark ? Color.FromArgb(46, 46, 51) : Color.FromArgb(226, 226, 230);
        }

        public static Button CreateButton(string text, bool primary = false, Color? customAccent = null, bool dangerOutline = false)
        {
            ModernButton btn = new ModernButton
            {
                Text = text,
                Height = 34,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9f),
                Tag = customAccent.HasValue
                    ? (object)customAccent.Value
                    : (dangerOutline ? "danger-outline" : (primary ? "primary" : "secondary"))
            };
            StyleButton(btn, Current);
            return btn;
        }

        public static void StyleButton(Button btn, ThemePalette p)
        {
            if (btn == null) return;
            if (btn.Tag is Color customColor)
            {
                btn.BackColor = customColor;
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(customColor, 0.12f);
                btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(customColor, 0.08f);
            }
            else if (string.Equals(btn.Tag as string, "danger-outline", StringComparison.Ordinal))
            {
                btn.BackColor = UiAnim.LerpColor(p.BgCard, p.Danger, p.IsDark ? 0.12f : 0.06f);
                btn.ForeColor = p.Danger;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = UiAnim.LerpColor(p.Border, p.Danger, 0.58f);
                btn.FlatAppearance.MouseOverBackColor = p.Danger;
                btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(p.Danger, 0.12f);
            }
            else if (string.Equals(btn.Tag as string, "primary", StringComparison.Ordinal))
            {
                btn.BackColor = p.Accent;
                btn.ForeColor = p.AccentText;
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = p.AccentHover;
                btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(p.Accent, 0.1f);
            }
            else if (string.Equals(btn.Tag as string, "nav", StringComparison.Ordinal))
            {
            }
            else
            {
                btn.BackColor = SecondaryButtonFill(p);
                btn.ForeColor = p.TextPrimary;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = SecondaryButtonBorder(p);
                btn.FlatAppearance.MouseOverBackColor = SecondaryButtonHover(p);
                btn.FlatAppearance.MouseDownBackColor = p.BgSelected;
            }
            if (btn is ModernButton mb)
                mb.SyncVisualState();
            btn.Invalidate();
        }

        public static Panel CreateCard(int padding = 14)
        {
            return new CardPanel
            {
                Padding = new Padding(padding),
                BackColor = Current.BgCard
            };
        }

        public static void ConfigureThemedListView(ListView lv, int[] statusDotColumns = null)
        {
            if (lv == null) return;
            try
            {
                System.Reflection.PropertyInfo dp = typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (dp != null) dp.SetValue(lv, true, null);
            }
            catch { }
            lv.OwnerDraw = true;
            int[] baseWidths = new int[lv.Columns.Count];
            for (int i = 0; i < lv.Columns.Count; i++)
                baseWidths[i] = lv.Columns[i].Width;
            int lastScaledDpi = 96;
            Action syncColumns = delegate
            {
                if (lv.IsDisposed || lv.Columns.Count == 0) return;
                int curDpi = lv.DeviceDpi > 0 ? lv.DeviceDpi : 96;
                if (curDpi != lastScaledDpi)
                {
                    int count = Math.Min(lv.Columns.Count, baseWidths.Length);
                    for (int i = 0; i < count; i++)
                        lv.Columns[i].Width = ScaleDpi(baseWidths[i], curDpi);
                    lastScaledDpi = curDpi;
                }
                int others = 0;
                for (int i = 0; i < lv.Columns.Count - 1; i++)
                    others += lv.Columns[i].Width;
                int avail = lv.ClientSize.Width - others;
                if (avail > Scale(lv, 80))
                    lv.Columns[lv.Columns.Count - 1].Width = avail;
            };
            lv.HandleCreated += delegate { syncColumns(); };
            lv.Resize += delegate { syncColumns(); };
            lv.DpiChangedAfterParent += delegate { syncColumns(); };

            lv.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                ThemePalette p = Current;
                int sepPad = Scale(lv, 4);
                using (SolidBrush bg = new SolidBrush(p.BgSidebar))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                using (Pen sep = new Pen(p.Border))
                {
                    e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                    e.Graphics.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Top + sepPad, e.Bounds.Right - 1, e.Bounds.Bottom - sepPad);
                }
                bool isCenterDotCol = statusDotColumns != null && Array.IndexOf(statusDotColumns, e.ColumnIndex) >= 0;
                Rectangle textRect = isCenterDotCol
                    ? e.Bounds
                    : new Rectangle(e.Bounds.X + Scale(lv, 8), e.Bounds.Y, Math.Max(0, e.Bounds.Width - Scale(lv, 12)), e.Bounds.Height);
                TextFormatFlags flags = (isCenterDotCol ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left)
                    | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
                using (Font hf = new Font("Segoe UI Semibold", 8.6f))
                    TextRenderer.DrawText(e.Graphics, e.Header.Text, hf, textRect, p.TextSecondary, flags);
            };
            lv.DrawItem += delegate(object s, DrawListViewItemEventArgs e)
            {
                e.DrawDefault = false;
            };
            lv.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
            {
                ThemePalette p = Current;
                bool isGroupHeader = string.Equals(e.Item.Tag as string, "__group__", StringComparison.Ordinal);
                if (isGroupHeader)
                {
                    Color grpBg = p.BgCard;
                    using (SolidBrush bg = new SolidBrush(grpBg))
                        e.Graphics.FillRectangle(bg, e.Bounds);
                    using (Pen sep = new Pen(p.Border))
                        e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

                    if (e.ColumnIndex == 0)
                    {
                        Color grpFg = p.IsDark ? Blend(p.Accent, Color.White, 0.35f) : p.Accent;
                        Rectangle grpRect = new Rectangle(e.Bounds.X + Scale(lv, 8), e.Bounds.Y, Math.Max(0, lv.ClientSize.Width - Scale(lv, 16)), e.Bounds.Height);
                        using (Font gf = new Font("Segoe UI Semibold", 8.8f))
                            TextRenderer.DrawText(e.Graphics, e.Item.Text, gf, grpRect, grpFg,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    }
                    return;
                }

                bool selected = e.Item.Selected;
                Color bgColor = selected ? p.BgSelected : p.BgInput;
                using (SolidBrush bg = new SolidBrush(bgColor))
                    e.Graphics.FillRectangle(bg, e.Bounds);

                if (statusDotColumns != null && Array.IndexOf(statusDotColumns, e.ColumnIndex) >= 0)
                {
                    string sub = (e.SubItem.Text ?? "").Trim();
                    if (string.Equals(sub, "OK", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(sub, "нет", StringComparison.OrdinalIgnoreCase))
                    {
                        bool isOk = string.Equals(sub, "OK", StringComparison.OrdinalIgnoreCase);
                        int dotSz = Scale(lv, 8);
                        float dx = e.Bounds.X + (e.Bounds.Width - dotSz) / 2f;
                        float dy = e.Bounds.Y + (e.Bounds.Height - dotSz) / 2f;
                        SmoothingMode prev = e.Graphics.SmoothingMode;
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        using (SolidBrush db = new SolidBrush(isOk ? p.Success : p.Danger))
                            e.Graphics.FillEllipse(db, dx, dy, dotSz, dotSz);
                        e.Graphics.SmoothingMode = prev;
                        return;
                    }
                    TextRenderer.DrawText(e.Graphics, sub, lv.Font, e.Bounds, p.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    return;
                }

                Color fg = e.Item.ForeColor;
                if (fg == Color.Empty || fg == SystemColors.WindowText || fg == Color.Black)
                    fg = p.TextPrimary;

                string rawCell = e.SubItem.Text ?? "";
                if (rawCell == "__probing__" || rawCell == "__fail__")
                {
                    float gSz = Math.Max(12f, Math.Min(e.Bounds.Height - Scale(lv, 6), Scale(lv, 14)));
                    RectangleF iconRect = new RectangleF(
                        e.Bounds.X + Scale(lv, 10),
                        e.Bounds.Y + (e.Bounds.Height - gSz) * 0.5f,
                        gSz,
                        gSz);
                    SmoothingMode prevSm = e.Graphics.SmoothingMode;
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    if (rawCell == "__probing__")
                    {
                        float spinDeg = (float)((Environment.TickCount64 * 0.36) % 360.0);
                        StatusGlyphRenderer.DrawGlyph(e.Graphics, iconRect, StatusIconKind.Spinner, p.Warning, 1f, 1f, spinDeg, 0f);
                    }
                    else
                    {
                        StatusGlyphRenderer.DrawGlyph(e.Graphics, iconRect, StatusIconKind.Cross, p.Danger, 1f, 1f, 0f, 0f);
                    }
                    e.Graphics.SmoothingMode = prevSm;
                    return;
                }

                Rectangle textRect = new Rectangle(e.Bounds.X + Scale(lv, 8), e.Bounds.Y, Math.Max(0, e.Bounds.Width - Scale(lv, 12)), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font, textRect, fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
        }
    }

    public sealed class ModernButton : Button
    {
        const int WM_CAPTURECHANGED = 0x0215;
        const int WM_MOUSELEAVE = 0x02A3;

        readonly System.Windows.Forms.Timer animTimer;
        bool hovered;
        bool pressed;
        float hoverT;
        float rippleT = 1f;
        PointF rippleOrigin;
        GlyphKind? leadingGlyph;
        Bitmap cachedLeadBmp;
        GlyphKind cachedLeadKind;
        int cachedLeadSize;
        int cachedLeadArgb;

        public int CornerRadius { get; set; } = 6;
        public bool AccentGlyph { get; set; }
        public GlyphKind? LeadingGlyph
        {
            get { return leadingGlyph; }
            set
            {
                if (leadingGlyph == value) return;
                leadingGlyph = value;
                if (cachedLeadBmp != null) { cachedLeadBmp.Dispose(); cachedLeadBmp = null; }
                Invalidate();
            }
        }

        public ModernButton()
        {
            FlatStyle = FlatStyle.Flat;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnim(); };

            MouseEnter += delegate { hovered = true; EnsureAnim(); };
            MouseLeave += delegate { hovered = false; pressed = false; EnsureAnim(); };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                pressed = true;
                rippleOrigin = e.Location;
                rippleT = 0f;
                EnsureAnim();
                Invalidate();
            };
            MouseUp += delegate { pressed = false; EnsureAnim(); Invalidate(); };
        }

        protected override bool ShowFocusCues { get { return false; } }

        public override void NotifyDefault(bool value) { }

        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        bool IsPointerInside()
        {
            if (IsDisposed || !IsHandleCreated || !Visible || !Enabled) return false;
            return ClientRectangle.Contains(PointToClient(Control.MousePosition));
        }

        void ResetVisualState(bool repaint)
        {
            hovered = false;
            pressed = false;
            hoverT = 0f;
            rippleT = 1f;
            animTimer.Stop();
            if (repaint && !IsDisposed && IsHandleCreated)
                Invalidate();
        }

        public void SyncVisualState()
        {
            if (!IsPointerInside())
            {
                hovered = false;
                pressed = false;
                if (hoverT > 0.01f && IsHandleCreated && Visible && Enabled)
                    EnsureAnim();
                else
                    ResetVisualState(repaint: false);
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled)
                ResetVisualState(repaint: true);
            else
                SyncVisualState();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible)
                ResetVisualState(repaint: false);
            else
                SyncVisualState();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            SyncVisualState();
            Invalidate();
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            SyncVisualState();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_CAPTURECHANGED || m.Msg == WM_MOUSELEAVE)
            {
                if (!IsPointerInside() && (hovered || pressed))
                {
                    hovered = false;
                    pressed = false;
                    EnsureAnim();
                }
            }
        }

        void EnsureAnim()
        {
            if (!IsDisposed && IsHandleCreated && !animTimer.Enabled)
                animTimer.Start();
        }

        void StepAnim()
        {
            if (IsDisposed || !Enabled || !Visible)
            {
                ResetVisualState(repaint: false);
                return;
            }
            if (hovered && !IsPointerInside())
            {
                hovered = false;
                pressed = false;
            }
            bool active = false;

            float targetH = hovered ? 1f : 0f;
            if (Math.Abs(hoverT - targetH) > 0.015f)
            {
                hoverT += (targetH - hoverT) * 0.25f;
                active = true;
            }
            else hoverT = targetH;

            if (rippleT < 1f)
            {
                rippleT = Math.Min(1f, rippleT + 0.065f);
                active = true;
            }

            Invalidate();
            if (!active) animTimer.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette p = Theme.Current;

            if (hovered && !IsPointerInside())
            {
                hovered = false;
                pressed = false;
                hoverT = 0f;
            }

            Color parentBg = Theme.ResolveParentBg(this, p.BgMain);
            using (SolidBrush clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            Color fill = BackColor;
            Color textCol = ForeColor;
            bool drawBorder = FlatAppearance.BorderSize > 0;
            bool isDangerOutline = string.Equals(Tag as string, "danger-outline", StringComparison.Ordinal);

            if (!Enabled)
            {
                fill = Theme.DisabledButtonFill(p);
                textCol = p.TextMuted;
                drawBorder = true;
            }
            else if (pressed && FlatAppearance.MouseDownBackColor != Color.Empty)
            {
                fill = FlatAppearance.MouseDownBackColor;
                if (isDangerOutline) textCol = Color.White;
            }
            else if (hoverT > 0.01f && FlatAppearance.MouseOverBackColor != Color.Empty)
            {
                fill = UiAnim.LerpColor(BackColor, FlatAppearance.MouseOverBackColor, hoverT);
                if (isDangerOutline) textCol = UiAnim.LerpColor(ForeColor, Color.White, hoverT);
            }

            if (Width > 2 && Height > 2)
            {
                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                float r = Math.Min(CornerRadius, Math.Min(rect.Width, rect.Height) / 2f);
                using (GraphicsPath path = RoundedPath(rect, r))
                {
                    using (SolidBrush b = new SolidBrush(fill))
                        g.FillPath(b, path);

                    if (Enabled && rippleT < 1f)
                    {
                        GraphicsState gs = g.Save();
                        g.SetClip(path, CombineMode.Intersect);
                        float maxR = (float)Math.Sqrt(Width * Width + Height * Height);
                        float curR = maxR * (0.15f + rippleT * 0.85f);
                        int alpha = (int)((1f - rippleT) * (p.IsDark ? 55f : 42f));
                        Color ripCol = ForeColor == Color.White ? Color.White : p.Accent;
                        using (SolidBrush rb = new SolidBrush(Color.FromArgb(alpha, ripCol)))
                            g.FillEllipse(rb, rippleOrigin.X - curR, rippleOrigin.Y - curR, curR * 2f, curR * 2f);
                        g.Restore(gs);
                    }

                    if (drawBorder)
                    {
                        Color baseBorder = !Enabled
                            ? Theme.DisabledButtonBorder(p)
                            : (FlatAppearance.BorderColor != Color.Empty ? FlatAppearance.BorderColor : Theme.SecondaryButtonBorder(p));
                        Color hoverTarget = isDangerOutline ? p.Danger : p.Accent;
                        Color borderCol = hovered && Enabled && hoverT > 0.01f
                            ? UiAnim.LerpColor(baseBorder, hoverTarget, hoverT * 0.65f)
                            : baseBorder;
                        using (Pen pen = new Pen(borderCol, 1f))
                            g.DrawPath(pen, path);
                    }
                }

                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;
            }

            if (Image != null && string.IsNullOrEmpty(Text))
            {
                int ix = (Width - Image.Width) / 2;
                int iy = (Height - Image.Height) / 2;
                g.DrawImage(Image, ix, iy, Image.Width, Image.Height);
            }
            else if (leadingGlyph.HasValue && string.IsNullOrEmpty(Text))
            {
                bool isPrimary = string.Equals(Tag as string, "primary", StringComparison.Ordinal);
                Color glyphCol = !Enabled
                    ? p.TextMuted
                    : ((AccentGlyph && !isPrimary && !isDangerOutline) ? p.Accent : textCol);
                int gSz = Math.Max(13, Theme.Scale(this, 16));
                int argb = glyphCol.ToArgb();
                if (cachedLeadBmp == null || cachedLeadKind != leadingGlyph.Value || cachedLeadSize != gSz || cachedLeadArgb != argb)
                {
                    if (cachedLeadBmp != null) cachedLeadBmp.Dispose();
                    cachedLeadBmp = AppIcons.RenderGlyph(leadingGlyph.Value, gSz, glyphCol);
                    cachedLeadKind = leadingGlyph.Value;
                    cachedLeadSize = gSz;
                    cachedLeadArgb = argb;
                }
                int ix = (Width - gSz) / 2;
                int iy = (Height - gSz) / 2;
                g.DrawImage(cachedLeadBmp, ix, iy, gSz, gSz);
            }
            else if (leadingGlyph.HasValue && !string.IsNullOrEmpty(Text))
            {
                bool isPrimary = string.Equals(Tag as string, "primary", StringComparison.Ordinal);
                Color glyphCol = !Enabled
                    ? p.TextMuted
                    : ((AccentGlyph && !isPrimary && !isDangerOutline) ? p.Accent : textCol);
                int gSz = Math.Max(12, Theme.Scale(this, 14));
                int gap = Theme.Scale(this, 6);
                int argb = glyphCol.ToArgb();
                if (cachedLeadBmp == null || cachedLeadKind != leadingGlyph.Value || cachedLeadSize != gSz || cachedLeadArgb != argb)
                {
                    if (cachedLeadBmp != null) cachedLeadBmp.Dispose();
                    cachedLeadBmp = AppIcons.RenderGlyph(leadingGlyph.Value, gSz, glyphCol);
                    cachedLeadKind = leadingGlyph.Value;
                    cachedLeadSize = gSz;
                    cachedLeadArgb = argb;
                }
                Size tSz = TextRenderer.MeasureText(g, Text, Font, new Size(Math.Max(10, Width - gSz - gap - Theme.Scale(this, 10)), Height), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                int maxTw = Math.Max(10, Width - gSz - gap - Theme.Scale(this, 12));
                int tw = Math.Min(maxTw, tSz.Width + Theme.Scale(this, 2));
                int totalW = gSz + gap + tw;
                int startX = Math.Max(Theme.Scale(this, 6), (Width - totalW) / 2);
                int iy = (Height - gSz) / 2;
                g.DrawImage(cachedLeadBmp, startX, iy, gSz, gSz);
                Rectangle tr = new Rectangle(startX + gSz + gap, 0, Math.Max(10, Width - (startX + gSz + gap) - Theme.Scale(this, 4)), Height);
                TextRenderer.DrawText(g, Text, Font, tr, textCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, textCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Dispose();
                if (cachedLeadBmp != null) { cachedLeadBmp.Dispose(); cachedLeadBmp = null; }
            }
            base.Dispose(disposing);
        }

        static GraphicsPath RoundedPath(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    public sealed class ThemedComboBox : ComboBox
    {
        const int WM_PAINT = 0x000F;
        const int WM_ERASEBKGND = 0x0014;
        const int WM_CAPTURECHANGED = 0x0215;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        [DllImport("user32.dll")]
        static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref COMBOBOXINFO pcbi);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PAINTSTRUCT
        {
            public IntPtr hdc;
            public bool fErase;
            public RECT rcPaint;
            public bool fRestore;
            public bool fIncUpdate;
            public int r0, r1, r2, r3, r4, r5, r6, r7;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct COMBOBOXINFO
        {
            public int cbSize;
            public RECT rcItem;
            public RECT rcButton;
            public int stateButton;
            public IntPtr hwndCombo;
            public IntPtr hwndItem;
            public IntPtr hwndList;
        }

        bool hovered;
        bool dropOpen;

        public ThemedComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawVariable;
            FlatStyle = FlatStyle.Flat;
            IntegralHeight = false;
            MaxDropDownItems = 10;
            Cursor = Cursors.Hand;
            BackColor = Theme.Current.BgInput;
            ForeColor = Theme.Current.TextPrimary;

            MouseEnter += delegate { hovered = true; Invalidate(); };
            MouseLeave += delegate { hovered = false; Invalidate(); };
            DropDown += delegate { dropOpen = true; Invalidate(); };
            DropDownClosed += delegate { dropOpen = false; hovered = IsPointerInside(); Invalidate(); };
            EnabledChanged += delegate { if (!Enabled) hovered = false; Invalidate(); };
            VisibleChanged += delegate { if (!Visible) { hovered = false; dropOpen = false; } else Invalidate(); };
            SelectedIndexChanged += delegate { Invalidate(); };
            TextChanged += delegate { Invalidate(); };
        }

        bool IsPointerInside()
        {
            if (IsDisposed || !IsHandleCreated || !Visible || !Enabled) return false;
            return ClientRectangle.Contains(PointToClient(Control.MousePosition));
        }

        void SyncMetrics()
        {
            int target = Theme.Scale(this, 18);
            if (ItemHeight != target)
                ItemHeight = target;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SyncMetrics();
            RefreshTheme();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            SyncMetrics();
            Invalidate();
        }

        protected override void OnMeasureItem(MeasureItemEventArgs e)
        {
            base.OnMeasureItem(e);
            e.ItemHeight = Theme.Scale(this, 24);
        }

        public void RefreshTheme()
        {
            ThemePalette p = Theme.Current;
            BackColor = p.BgInput;
            ForeColor = p.TextPrimary;
            if (hovered && !IsPointerInside()) hovered = false;
            if (IsHandleCreated)
            {
                try
                {
                    SetWindowTheme(Handle, p.IsDark ? "DarkMode_CFD" : "Explorer", null);
                    COMBOBOXINFO info = new COMBOBOXINFO { cbSize = Marshal.SizeOf(typeof(COMBOBOXINFO)) };
                    if (GetComboBoxInfo(Handle, ref info) && info.hwndList != IntPtr.Zero)
                        SetWindowTheme(info.hwndList, p.IsDark ? "DarkMode_Explorer" : "Explorer", null);
                }
                catch { }
            }
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (!IsPointerInside()) hovered = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            ThemePalette p = Theme.Current;
            bool isEdit = (e.State & DrawItemState.ComboBoxEdit) != 0;
            bool sel = !isEdit && (e.State & DrawItemState.Selected) != 0;
            Color bg = isEdit
                ? (Enabled ? p.BgInput : Theme.DisabledButtonFill(p))
                : (sel ? p.BgSelected : p.BgInput);

            using (SolidBrush br = new SolidBrush(bg))
                e.Graphics.FillRectangle(br, e.Bounds);

            if (sel)
            {
                int barW = Math.Max(2, Theme.Scale(this, 2));
                using (SolidBrush ab = new SolidBrush(p.Accent))
                    e.Graphics.FillRectangle(ab, e.Bounds.Left, e.Bounds.Top + 2, barW, Math.Max(4, e.Bounds.Height - 4));
            }

            if (e.Index >= 0 && e.Index < Items.Count)
            {
                string txt = GetItemText(Items[e.Index]);
                int padL = Theme.Scale(this, 8);
                Rectangle tr = new Rectangle(e.Bounds.Left + padL, e.Bounds.Top, Math.Max(8, e.Bounds.Width - padL - Theme.Scale(this, 6)), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, txt, Font, tr, Enabled ? p.TextPrimary : p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND)
            {
                m.Result = (IntPtr)1;
                return;
            }
            if (m.Msg == WM_PAINT && IsHandleCreated && ClientSize.Width > 2 && ClientSize.Height > 2)
            {
                PAINTSTRUCT ps;
                IntPtr hdc = BeginPaint(Handle, out ps);
                try
                {
                    if (hdc != IntPtr.Zero)
                    {
                        using (Graphics target = Graphics.FromHdc(hdc))
                            PaintComboSurface(target);
                    }
                }
                finally
                {
                    EndPaint(Handle, ref ps);
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == WM_CAPTURECHANGED)
            {
                bool inside = IsPointerInside();
                if (hovered != inside)
                {
                    hovered = inside;
                    Invalidate();
                }
            }
        }

        void PaintComboSurface(Graphics target)
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 2 || h <= 2) return;

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                ThemePalette p = Theme.Current;
                Color parentBg = Theme.ResolveParentBg(this, p.BgCard);
                g.Clear(parentBg);

                if (hovered && !IsPointerInside()) hovered = false;
                bool isHov = hovered && Enabled && Visible;

                Color fill = !Enabled
                    ? Theme.DisabledButtonFill(p)
                    : (dropOpen || isHov ? Theme.SecondaryButtonFill(p) : p.BgInput);
                Color border = !Enabled
                    ? Theme.DisabledButtonBorder(p)
                    : (dropOpen ? p.Accent : (isHov ? UiAnim.LerpColor(Theme.SecondaryButtonBorder(p), p.Accent, 0.65f) : Theme.SecondaryButtonBorder(p)));

                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                RectangleF rect = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                float rad = Math.Min(Theme.Scale(this, 5), Math.Min(rect.Width, rect.Height) / 2f);
                using (GraphicsPath gp = BuildRoundedRect(rect, rad))
                {
                    using (SolidBrush br = new SolidBrush(fill))
                        g.FillPath(br, gp);
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, gp);
                }

                int arrowW = Theme.Scale(this, 24);
                float dpiF = Theme.GetDpiFactor(this);
                float cx = w - arrowW / 2f;
                float cy = h / 2f;
                float arm = Math.Max(3f, 3.5f * dpiF);
                float dy = arm * 0.5f;
                Color arrowCol = !Enabled ? p.TextMuted : (dropOpen || isHov ? p.Accent : p.TextSecondary);
                using (Pen ap = new Pen(arrowCol, Math.Max(1.3f, 1.5f * dpiF))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                })
                {
                    if (dropOpen)
                    {
                        g.DrawLines(ap, new[]
                        {
                            new PointF(cx - arm, cy + dy * 0.7f),
                            new PointF(cx, cy - dy),
                            new PointF(cx + arm, cy + dy * 0.7f)
                        });
                    }
                    else
                    {
                        g.DrawLines(ap, new[]
                        {
                            new PointF(cx - arm, cy - dy * 0.7f),
                            new PointF(cx, cy + dy),
                            new PointF(cx + arm, cy - dy * 0.7f)
                        });
                    }
                }

                g.SmoothingMode = SmoothingMode.Default;
                g.PixelOffsetMode = PixelOffsetMode.Default;

                string text = (SelectedIndex >= 0 && SelectedIndex < Items.Count) ? GetItemText(Items[SelectedIndex]) : Text;
                int padL = Theme.Scale(this, 8);
                Rectangle tr = new Rectangle(padL, 0, Math.Max(8, w - arrowW - Theme.Scale(this, 10)), h);
                TextRenderer.DrawText(g, text ?? "", Font, tr, Enabled ? p.TextPrimary : p.TextMuted, fill,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                target.DrawImageUnscaled(bmp, 0, 0);
            }
        }

        static GraphicsPath BuildRoundedRect(RectangleF r, float radius)
        {
            GraphicsPath gp = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0.5f) { gp.AddRectangle(r); return gp; }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }
    }

    public sealed class CardPanel : Panel
    {
        public ParticleField Particles { get; set; }
        public Form ParticleRootForm { get; set; }
        public float ParticleOpacity { get; set; } = 0.30f;
        public int CornerRadius { get; set; } = 8;

        public CardPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Theme.ResolveParentBg(this, Theme.Current.BgMain);
            using (SolidBrush clr = new SolidBrush(parentBg))
                e.Graphics.FillRectangle(clr, ClientRectangle);

            if (Width <= 2 || Height <= 2) return;

            Graphics g = e.Graphics;
            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float rad = Math.Min(Theme.Scale(this, CornerRadius), Math.Min(rect.Width, rect.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
            {
                using (SolidBrush fill = new SolidBrush(BackColor))
                    g.FillPath(fill, gp);

                if (Particles != null && Particles.Enabled && ParticleRootForm != null)
                {
                    GraphicsState st = g.Save();
                    g.SetClip(gp, CombineMode.Intersect);
                    Point off = ParticleHostPanel.GetOffsetInForm(this, ParticleRootForm);
                    Particles.Draw(g, off.X, off.Y, ParticleOpacity);
                    g.Restore(st);
                }
            }

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= 2 || Height <= 2) return;

            Graphics g = e.Graphics;
            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float rad = Math.Min(Theme.Scale(this, CornerRadius), Math.Min(rect.Width, rect.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
            using (Pen pen = new Pen(Theme.Current.Border, 1f))
                g.DrawPath(pen, gp);

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;
        }
    }

    public sealed class ThemedCheckBox : CheckBox
    {
        bool hovered;

        public ThemedCheckBox()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);

            MouseEnter += delegate { hovered = true; Invalidate(); };
            MouseLeave += delegate { hovered = false; Invalidate(); };
            LostFocus += delegate { if (!IsPointerInside()) { hovered = false; Invalidate(); } };
            VisibleChanged += delegate { if (!Visible) hovered = false; else Invalidate(); };
            EnabledChanged += delegate { if (!Enabled) hovered = false; Invalidate(); };
        }

        protected override bool ShowFocusCues { get { return false; } }

        bool IsPointerInside()
        {
            if (IsDisposed || !IsHandleCreated || !Visible || !Enabled) return false;
            return ClientRectangle.Contains(PointToClient(Control.MousePosition));
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int box = Theme.Scale(this, 16);
            if (string.IsNullOrEmpty(Text))
                return new Size(box + Theme.Scale(this, 2), box + Theme.Scale(this, 2));
            Size tSz = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
            return new Size(
                box + Theme.Scale(this, 7) + tSz.Width + Theme.Scale(this, 4),
                Math.Max(Theme.Scale(this, 20), tSz.Height + Theme.Scale(this, 4)));
        }

        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            Color parentBg = Theme.ResolveParentBg(this, p.BgCard);
            using (SolidBrush clr = new SolidBrush(parentBg))
                g.FillRectangle(clr, ClientRectangle);

            if (hovered && !IsPointerInside())
                hovered = false;

            int boxSz = Math.Max(12, Math.Min(Math.Min(Width, Height), Theme.Scale(this, 16)));
            bool hasText = !string.IsNullOrEmpty(Text);
            int boxX = hasText ? 0 : Math.Max(0, (Width - boxSz) / 2);
            int boxY = Math.Max(0, (Height - boxSz) / 2);
            RectangleF boxRect = new RectangleF(boxX + 0.5f, boxY + 0.5f, boxSz - 1f, boxSz - 1f);
            float rad = Math.Min(Theme.Scale(this, 4), boxSz / 3f);

            Color fill;
            Color border;
            if (!Enabled)
            {
                fill = Theme.DisabledButtonFill(p);
                border = Theme.DisabledButtonBorder(p);
            }
            else if (Checked)
            {
                fill = hovered ? p.AccentHover : p.Accent;
                border = fill;
            }
            else
            {
                fill = hovered ? p.BgHover : p.BgInput;
                border = hovered ? p.Accent : Theme.SecondaryButtonBorder(p);
            }

            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (GraphicsPath gp = Theme.CreateRoundedPath(boxRect, rad))
            {
                using (SolidBrush br = new SolidBrush(fill))
                    g.FillPath(br, gp);
                using (Pen pen = new Pen(border, 1f))
                    g.DrawPath(pen, gp);
            }

            if (Checked)
            {
                Color checkCol = Enabled ? p.AccentText : p.TextMuted;
                float strokeW = Math.Max(1.6f, 1.8f * Theme.GetDpiFactor(this));
                using (Pen cp = new Pen(checkCol, strokeW)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                })
                {
                    g.DrawLines(cp, new[]
                    {
                        new PointF(boxX + boxSz * 0.23f, boxY + boxSz * 0.52f),
                        new PointF(boxX + boxSz * 0.43f, boxY + boxSz * 0.72f),
                        new PointF(boxX + boxSz * 0.78f, boxY + boxSz * 0.29f)
                    });
                }
            }

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;

            if (hasText)
            {
                int textX = boxX + boxSz + Theme.Scale(this, 7);
                Rectangle tr = new Rectangle(textX, 0, Math.Max(4, Width - textX), Height);
                TextRenderer.DrawText(g, Text, Font, tr, Enabled ? p.TextPrimary : p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
    }

    public sealed class ThemedProgressBar : Control
    {
        int min = 0;
        int max = 100;
        int val = 0;

        public ThemedProgressBar()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
        }

        public int Minimum
        {
            get { return min; }
            set
            {
                min = value;
                if (max < min) max = min;
                if (val < min) val = min;
                Invalidate();
            }
        }

        public int Maximum
        {
            get { return max; }
            set
            {
                max = Math.Max(min, value);
                if (val > max) val = max;
                Invalidate();
            }
        }

        public int Value
        {
            get { return val; }
            set
            {
                int clamped = Math.Max(min, Math.Min(max, value));
                if (val != clamped)
                {
                    val = clamped;
                    Invalidate();
                }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            Color parentBg = Theme.ResolveParentBg(this, p.BgCard);
            using (SolidBrush clr = new SolidBrush(parentBg))
                g.FillRectangle(clr, ClientRectangle);

            if (Width <= 4 || Height <= 4) return;

            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF track = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float rad = Math.Min(Theme.Scale(this, 5), Math.Min(track.Width, track.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(track, rad))
            {
                using (SolidBrush bg = new SolidBrush(p.BgInput))
                    g.FillPath(bg, gp);

                if (max > min && val > min)
                {
                    float t = (float)(val - min) / (max - min);
                    float fillW = Math.Max(track.Height, track.Width * t);
                    fillW = Math.Min(track.Width, fillW);
                    RectangleF fillRect = new RectangleF(track.X, track.Y, fillW, track.Height);
                    GraphicsState gs = g.Save();
                    g.SetClip(gp, CombineMode.Intersect);
                    using (GraphicsPath fp = Theme.CreateRoundedPath(fillRect, Math.Min(rad, fillW / 2f)))
                    using (SolidBrush ab = new SolidBrush(p.Accent))
                        g.FillPath(ab, fp);
                    g.Restore(gs);
                }

                using (Pen pen = new Pen(p.Border, 1f))
                    g.DrawPath(pen, gp);
            }

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;
        }
    }

    public sealed class ParticleHostPanel : Panel
    {
        public ParticleField Particles { get; set; }
        public Form ParticleRootForm { get; set; }
        public float ParticleOpacity { get; set; } = 1.0f;

        public ParticleHostPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (Particles != null && Particles.Enabled)
            {
                Point off = ParticleRootForm != null ? GetOffsetInForm(this, ParticleRootForm) : Point.Empty;
                Particles.Draw(e.Graphics, off.X, off.Y, ParticleOpacity);
            }
        }

        public static Point GetOffsetInForm(Control c, Form root)
        {
            int x = 0, y = 0;
            Control cur = c;
            while (cur != null && cur != root)
            {
                x += cur.Left;
                y += cur.Top;
                cur = cur.Parent;
            }
            return new Point(x, y);
        }
    }

    public sealed class BufferedListView : ListView
    {
        public BufferedListView()
        {
            DoubleBuffered = true;
        }
    }
}
