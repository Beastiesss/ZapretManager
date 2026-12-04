using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ZapretManager
{
    public enum AppThemeMode
    {
        Dark,
        Light,
        NeuralDark,
        NeuralLight
    }

    public sealed class ThemePalette
    {
        public AppThemeMode Mode;
        public bool IsDark;
        public bool HasParticles;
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
        const int DWMWA_CAPTION_COLOR = 35;
        const int DWMWA_TEXT_COLOR = 36;
        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOMOVE = 0x0002;
        const uint SWP_NOZORDER = 0x0004;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_FRAMECHANGED = 0x0020;
        const int WM_NCACTIVATE = 0x0086;

        public static readonly ThemePalette Dark = new ThemePalette
        {
            Mode = AppThemeMode.Dark,
            IsDark = true,
            HasParticles = false,
            BgMain = Color.FromArgb(16, 18, 22),
            BgSidebar = Color.FromArgb(22, 25, 32),
            BgCard = Color.FromArgb(28, 32, 41),
            BgInput = Color.FromArgb(20, 23, 30),
            BgHover = Color.FromArgb(38, 43, 55),
            BgSelected = Color.FromArgb(32, 44, 62),
            Border = Color.FromArgb(46, 52, 66),
            TextPrimary = Color.FromArgb(243, 244, 246),
            TextSecondary = Color.FromArgb(160, 170, 188),
            TextMuted = Color.FromArgb(110, 120, 138),
            Accent = Color.FromArgb(14, 165, 233),       // Sky-500
            AccentHover = Color.FromArgb(56, 189, 248),  // Sky-400
            AccentText = Color.White,
            Success = Color.FromArgb(34, 197, 94),
            Warning = Color.FromArgb(245, 158, 11),
            Danger = Color.FromArgb(239, 68, 68),
            LogBg = Color.FromArgb(13, 15, 19)
        };

        public static readonly ThemePalette Light = new ThemePalette
        {
            Mode = AppThemeMode.Light,
            IsDark = false,
            HasParticles = false,
            BgMain = Color.FromArgb(243, 245, 248),
            BgSidebar = Color.FromArgb(255, 255, 255),
            BgCard = Color.FromArgb(255, 255, 255),
            BgInput = Color.FromArgb(249, 250, 252),
            BgHover = Color.FromArgb(235, 241, 248),
            BgSelected = Color.FromArgb(224, 242, 254),
            Border = Color.FromArgb(220, 226, 235),
            TextPrimary = Color.FromArgb(17, 24, 39),
            TextSecondary = Color.FromArgb(82, 92, 110),
            TextMuted = Color.FromArgb(130, 140, 158),
            Accent = Color.FromArgb(2, 132, 199),        // Sky-600
            AccentHover = Color.FromArgb(14, 165, 233),
            AccentText = Color.White,
            Success = Color.FromArgb(22, 163, 74),
            Warning = Color.FromArgb(217, 119, 6),
            Danger = Color.FromArgb(220, 38, 38),
            LogBg = Color.FromArgb(250, 251, 253)
        };

        public static readonly ThemePalette NeuralDark = new ThemePalette
        {
            Mode = AppThemeMode.NeuralDark,
            IsDark = true,
            HasParticles = true,
            BgMain = Color.FromArgb(12, 14, 18),
            BgSidebar = Color.FromArgb(18, 21, 27),
            BgCard = Color.FromArgb(24, 28, 36),
            BgInput = Color.FromArgb(17, 20, 26),
            BgHover = Color.FromArgb(35, 40, 52),
            BgSelected = Color.FromArgb(30, 42, 58),
            Border = Color.FromArgb(44, 50, 64),
            TextPrimary = Color.FromArgb(245, 247, 250),
            TextSecondary = Color.FromArgb(164, 174, 192),
            TextMuted = Color.FromArgb(112, 122, 140),
            Accent = Color.FromArgb(14, 165, 233),
            AccentHover = Color.FromArgb(56, 189, 248),
            AccentText = Color.White,
            Success = Color.FromArgb(34, 197, 94),
            Warning = Color.FromArgb(245, 158, 11),
            Danger = Color.FromArgb(239, 68, 68),
            LogBg = Color.FromArgb(10, 12, 16),
            ParticlePoint = Color.White,
            ParticleLine = Color.FromArgb(203, 213, 225),
            ParticleCursor = Color.White
        };

        public static readonly ThemePalette NeuralLight = new ThemePalette
        {
            Mode = AppThemeMode.NeuralLight,
            IsDark = false,
            HasParticles = true,
            BgMain = Color.FromArgb(246, 248, 251),
            BgSidebar = Color.FromArgb(255, 255, 255),
            BgCard = Color.FromArgb(255, 255, 255),
            BgInput = Color.FromArgb(250, 251, 253),
            BgHover = Color.FromArgb(236, 240, 247),
            BgSelected = Color.FromArgb(224, 242, 254),
            Border = Color.FromArgb(218, 224, 234),
            TextPrimary = Color.FromArgb(15, 23, 42),
            TextSecondary = Color.FromArgb(75, 85, 103),
            TextMuted = Color.FromArgb(128, 138, 156),
            Accent = Color.FromArgb(2, 132, 199),
            AccentHover = Color.FromArgb(14, 165, 233),
            AccentText = Color.White,
            Success = Color.FromArgb(22, 163, 74),
            Warning = Color.FromArgb(217, 119, 6),
            Danger = Color.FromArgb(220, 38, 38),
            LogBg = Color.FromArgb(251, 252, 254),
            ParticlePoint = Color.FromArgb(18, 22, 30),
            ParticleLine = Color.FromArgb(50, 60, 76),
            ParticleCursor = Color.FromArgb(15, 23, 42)
        };

        public static ThemePalette Current { get; private set; } = Dark;
        public static Color? CustomAccent { get; private set; }

        public static ThemePalette GetBasePalette(AppThemeMode mode)
        {
            switch (mode)
            {
                case AppThemeMode.Light: return Light;
                case AppThemeMode.NeuralDark: return NeuralDark;
                case AppThemeMode.NeuralLight: return NeuralLight;
                default: return Dark;
            }
        }

        public static ThemePalette GetPalette(AppThemeMode mode)
        {
            return BuildPalette(mode, CustomAccent);
        }

        public static Color DefaultAccentFor(AppThemeMode mode)
        {
            return GetBasePalette(mode).Accent;
        }

        public static ThemePalette BuildPalette(AppThemeMode mode, Color? customAccent)
        {
            ThemePalette b = GetBasePalette(mode);
            if (!customAccent.HasValue) return b;

            Color c = customAccent.Value;
            float lum = (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;
            return new ThemePalette
            {
                Mode = b.Mode,
                IsDark = b.IsDark,
                HasParticles = b.HasParticles,
                BgMain = b.BgMain,
                BgSidebar = b.BgSidebar,
                BgCard = b.BgCard,
                BgInput = b.BgInput,
                BgHover = b.BgHover,
                BgSelected = b.IsDark ? Blend(b.BgSidebar, c, 0.22f) : Blend(Color.White, c, 0.15f),
                Border = b.Border,
                TextPrimary = b.TextPrimary,
                TextSecondary = b.TextSecondary,
                TextMuted = b.TextMuted,
                Accent = c,
                AccentHover = b.IsDark ? Blend(c, Color.White, 0.22f) : Blend(c, Color.Black, 0.14f),
                AccentText = lum > 0.65f ? Color.FromArgb(15, 23, 42) : Color.White,
                Success = b.Success,
                Warning = b.Warning,
                Danger = b.Danger,
                LogBg = b.LogBg,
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

            Color parsed;
            if (TryParseHex(Settings.Get("ThemeAccent", ""), out parsed))
                CustomAccent = parsed;
            else
                CustomAccent = null;

            Current = BuildPalette(mode, CustomAccent);
        }

        public static void SetTheme(AppThemeMode mode, Color? customAccent)
        {
            CustomAccent = customAccent;
            Current = BuildPalette(mode, CustomAccent);
            string key = mode == AppThemeMode.Light ? "light"
                       : mode == AppThemeMode.NeuralDark ? "neural-dark"
                       : mode == AppThemeMode.NeuralLight ? "neural-light"
                       : "dark";
            Settings.Set("Theme", key);
            Settings.Set("ThemeAccent", customAccent.HasValue ? ToHex(customAccent.Value) : "");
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
                int val = p.IsDark ? 1 : 0;
                if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_20, ref val, sizeof(int)) != 0)
                    DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_19, ref val, sizeof(int));

                // Windows 11: явный цвет заголовка и текста заголовка (0x00BBGGRR)
                Color cap = p.BgSidebar;
                int capRef = cap.R | (cap.G << 8) | (cap.B << 16);
                DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref capRef, sizeof(int));

                Color txt = p.TextPrimary;
                int txtRef = txt.R | (txt.G << 8) | (txt.B << 16);
                DwmSetWindowAttribute(form.Handle, DWMWA_TEXT_COLOR, ref txtRef, sizeof(int));

                // Принудительная мгновенная перерисовка системной рамки (без переключения фокуса)
                SetWindowPos(form.Handle, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                SendMessage(form.Handle, WM_NCACTIVATE, IntPtr.Zero, IntPtr.Zero);
                SendMessage(form.Handle, WM_NCACTIVATE, (IntPtr)1, IntPtr.Zero);
            }
            catch { }
        }

        /// <summary>
        /// Применяет нативную тёмную/светлую тему Windows 10/11 к скроллбарам и системным контролам
        /// (Panel, ListView, ListBox, TextBox, RichTextBox, ComboBox).
        /// </summary>
        public static void ApplyNativeScrollbars(Control root, ThemePalette p)
        {
            if (root == null || root.IsDisposed) return;
            try
            {
                if (root.IsHandleCreated)
                {
                    if (root is ComboBox)
                        SetWindowTheme(root.Handle, p.IsDark ? "DarkMode_CFD" : "Explorer", null);
                    else if (root is ScrollableControl || root is ListView || root is ListBox || root is TextBoxBase)
                        SetWindowTheme(root.Handle, p.IsDark ? "DarkMode_Explorer" : "Explorer", null);
                }
            }
            catch { }

            foreach (Control child in root.Controls)
                ApplyNativeScrollbars(child, p);
        }

        public static Button CreateButton(string text, bool primary = false, Color? customAccent = null)
        {
            ModernButton btn = new ModernButton
            {
                Text = text,
                Height = 34,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9f),
                Tag = customAccent.HasValue ? (object)customAccent.Value : (primary ? "primary" : "secondary")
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
                // Навигация стилизуется отдельно
            }
            else
            {
                btn.BackColor = p.BgCard;
                btn.ForeColor = p.TextPrimary;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = p.Border;
                btn.FlatAppearance.MouseOverBackColor = p.BgHover;
                btn.FlatAppearance.MouseDownBackColor = p.BgSelected;
            }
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

        /// <summary>
        /// Включает кастомную отрисовку шапки и строк ListView и растягивает последнюю колонку
        /// на всю ширину, чтобы справа в шапке никогда не появлялась белая системная полоса.
        /// </summary>
        public static void ConfigureThemedListView(ListView lv)
        {
            lv.OwnerDraw = true;
            Action fitLastColumn = delegate
            {
                if (lv.IsDisposed || lv.Columns.Count == 0) return;
                int others = 0;
                for (int i = 0; i < lv.Columns.Count - 1; i++)
                    others += lv.Columns[i].Width;
                int avail = lv.ClientSize.Width - others;
                if (avail > 80)
                    lv.Columns[lv.Columns.Count - 1].Width = avail;
            };
            lv.HandleCreated += delegate { fitLastColumn(); };
            lv.Resize += delegate { fitLastColumn(); };

            lv.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                ThemePalette p = Current;
                using (SolidBrush bg = new SolidBrush(p.BgSidebar))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                using (Pen sep = new Pen(p.Border))
                {
                    e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                    e.Graphics.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
                }
                Rectangle textRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, new Font("Segoe UI Semibold", 8.6f), textRect, p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            lv.DrawItem += delegate(object s, DrawListViewItemEventArgs e)
            {
                // Делегируем отрисовку в DrawSubItem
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
                        Rectangle grpRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, lv.ClientSize.Width - 16), e.Bounds.Height);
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

                Color fg = e.Item.ForeColor;
                if (fg == Color.Empty || fg == SystemColors.WindowText || fg == Color.Black)
                    fg = p.TextPrimary;

                Rectangle textRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font, textRect, fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
        }
    }

    /// <summary>
    /// Современная кнопка со скруглением, плавным hover-переливом,
    /// круговой волной при клике (ripple) и читаемым текстом в состоянии disabled.
    /// </summary>
    public sealed class ModernButton : Button
    {
        readonly System.Windows.Forms.Timer animTimer;
        bool hovered;
        bool pressed;
        float hoverT;
        float rippleT = 1f;
        PointF rippleOrigin;

        public int CornerRadius { get; set; } = 6;

        public ModernButton()
        {
            FlatStyle = FlatStyle.Flat;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnim(); };

            MouseEnter += delegate { hovered = true; EnsureAnim(); };
            MouseLeave += delegate { hovered = false; pressed = false; EnsureAnim(); };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                pressed = true;
                rippleOrigin = e.Location;
                rippleT = 0f;
                EnsureAnim();
                Invalidate();
            };
            MouseUp += delegate { pressed = false; EnsureAnim(); Invalidate(); };
        }

        void EnsureAnim()
        {
            if (!animTimer.Enabled) animTimer.Start();
        }

        void StepAnim()
        {
            if (IsDisposed) { animTimer.Stop(); return; }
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
            ThemePalette p = Theme.Current;

            Color parentBg = Parent != null ? Parent.BackColor : p.BgMain;
            using (SolidBrush clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            Color fill = BackColor;
            Color textCol = ForeColor;
            bool drawBorder = FlatAppearance.BorderSize > 0;

            if (!Enabled)
            {
                fill = p.IsDark ? Color.FromArgb(30, 34, 43) : Color.FromArgb(236, 239, 245);
                textCol = p.TextMuted;
                drawBorder = true;
            }
            else if (pressed && FlatAppearance.MouseDownBackColor != Color.Empty)
            {
                fill = FlatAppearance.MouseDownBackColor;
            }
            else if (hoverT > 0.01f && FlatAppearance.MouseOverBackColor != Color.Empty)
            {
                fill = UiAnim.LerpColor(BackColor, FlatAppearance.MouseOverBackColor, hoverT);
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float r = Math.Min(CornerRadius, Math.Min(rect.Width, rect.Height) / 2f);
            using (GraphicsPath path = RoundedPath(rect, r))
            {
                using (SolidBrush b = new SolidBrush(fill))
                    g.FillPath(b, path);

                // Круговая волна (ripple) от точки клика внутри контура кнопки
                if (Enabled && rippleT < 1f)
                {
                    Region prevClip = g.Clip;
                    g.SetClip(path, CombineMode.Intersect);
                    float maxR = (float)Math.Sqrt(Width * Width + Height * Height);
                    float curR = maxR * (0.15f + rippleT * 0.85f);
                    int alpha = (int)((1f - rippleT) * (p.IsDark ? 55f : 42f));
                    Color ripCol = ForeColor == Color.White ? Color.White : p.Accent;
                    using (SolidBrush rb = new SolidBrush(Color.FromArgb(alpha, ripCol)))
                        g.FillEllipse(rb, rippleOrigin.X - curR, rippleOrigin.Y - curR, curR * 2f, curR * 2f);
                    g.Clip = prevClip;
                }

                if (drawBorder)
                {
                    Color borderCol = hovered && Enabled ? UiAnim.LerpColor(p.Border, p.Accent, hoverT * 0.65f) : p.Border;
                    using (Pen pen = new Pen(borderCol, 1f))
                        g.DrawPath(pen, path);
                }
            }

            if (Image != null && string.IsNullOrEmpty(Text))
            {
                int ix = (Width - Image.Width) / 2;
                int iy = (Height - Image.Height) / 2;
                g.DrawImage(Image, ix, iy, Image.Width, Image.Height);
            }
            else
            {
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, textCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animTimer.Dispose();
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

    /// <summary>
    /// Карточка с тонкой рамкой и полупрозрачным отображением фоновых точек (чтобы точки
    /// плавно проходили сквозь карточки, не мешая чтению текста).
    /// </summary>
    public sealed class CardPanel : Panel
    {
        public ParticleField Particles { get; set; }
        public Form ParticleRootForm { get; set; }
        public float ParticleOpacity { get; set; } = 0.30f;

        public CardPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (Particles != null && Particles.Enabled && ParticleRootForm != null)
            {
                Point off = ParticleHostPanel.GetOffsetInForm(this, ParticleRootForm);
                Particles.Draw(e.Graphics, off.X, off.Y, ParticleOpacity);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(Theme.Current.Border, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>
    /// DoubleBuffered панель-контейнер, рисующая глобальный ParticleField в координатах главного окна.
    /// </summary>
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
}
