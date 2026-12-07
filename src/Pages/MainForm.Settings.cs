using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        Panel BuildSettingsPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = true, Particles = particles };

            Panel cardTheme = RegisterCard(Theme.CreateCard(14));
            cardTheme.Dock = DockStyle.Top;
            cardTheme.Height = 96;
            cardTheme.Controls.Add(RegisterPrimary(new Label { Text = "Тема оформления", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            btnOpenThemePicker = RegisterButton(Theme.CreateButton("Тема", primary: true));
            btnOpenThemePicker.Location = new Point(14, 44);
            btnOpenThemePicker.Size = new Size(140, 36);
            btnOpenThemePicker.Click += delegate
            {
                using (ThemePickerOverlay picker = new ThemePickerOverlay(this, mode => SwitchTheme(mode)))
                    picker.ShowDialog(this);
            };

            lblCurrentThemeName = RegisterSecondary(new Label
            {
                Text = "Текущая: " + ThemeDisplayName(Theme.Current.Mode),
                Location = new Point(168, 53),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.2f)
            });

            cardTheme.Controls.Add(btnOpenThemePicker);
            cardTheme.Controls.Add(lblCurrentThemeName);

            Panel spacer1 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardBehavior = RegisterCard(Theme.CreateCard(14));
            cardBehavior.Dock = DockStyle.Top;
            cardBehavior.Height = 238;
            cardBehavior.Controls.Add(RegisterPrimary(new Label { Text = "Автозапуск, автообновление и мониторинг", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            chkAutostart = RegisterCheck(new CheckBox
            {
                Text = "Запускать Zapret Manager в трее при входе в Windows",
                Location = new Point(14, 44),
                AutoSize = true
            });
            chkAutostart.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                bool on = chkAutostart.Checked;
                Task.Run(() => Zapret.SetAutostart(on, Application.ExecutablePath));
            };

            chkSelfAutoUpdate = RegisterCheck(new CheckBox
            {
                Text = "Автоматически обновлять Zapret Manager с GitHub при запуске",
                Location = new Point(14, 74),
                AutoSize = true
            });
            chkSelfAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("SelfAutoUpdate", chkSelfAutoUpdate.Checked);
            };

            chkAutoUpdate = RegisterCheck(new CheckBox
            {
                Text = "Проверять обновления zapret-discord-youtube при запуске",
                Location = new Point(14, 104),
                AutoSize = true
            });
            chkAutoUpdate.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Zapret.SetAutoUpdate(chkAutoUpdate.Checked);
            };

            chkProbeAuto = RegisterCheck(new CheckBox
            {
                Text = "Автоматически проверять пинг каждые 5 минут в трее",
                Location = new Point(14, 134),
                AutoSize = true
            });
            chkProbeAuto.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("ProbeEvery5Min", chkProbeAuto.Checked);
            };

            chkWatchdog = RegisterCheck(new CheckBox
            {
                Text = "Детектор падений: предлагать рабочую стратегию при сбое обхода",
                Location = new Point(14, 164),
                AutoSize = true
            });
            chkWatchdog.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("SmartWatchdog", chkWatchdog.Checked);
            };

            chkLivePing = RegisterCheck(new CheckBox
            {
                Text = "Фоновый пинг Discord / YouTube (5 сек на «Тестировании», 25 сек на остальных)",
                Location = new Point(14, 194),
                AutoSize = true
            });
            chkLivePing.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("LivePingEnabled", chkLivePing.Checked);
                UpdateLivePingSchedule();
            };

            cardBehavior.Controls.Add(chkAutostart);
            cardBehavior.Controls.Add(chkSelfAutoUpdate);
            cardBehavior.Controls.Add(chkAutoUpdate);
            cardBehavior.Controls.Add(chkProbeAuto);
            cardBehavior.Controls.Add(chkWatchdog);
            cardBehavior.Controls.Add(chkLivePing);

            Panel spacer2 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardDirs = RegisterCard(Theme.CreateCard(14));
            cardDirs.Dock = DockStyle.Top;
            cardDirs.Height = 152;
            cardDirs.Controls.Add(RegisterPrimary(new Label { Text = "Служебные папки и обновления Zapret Manager (v" + SelfUpdater.CurrentVersion + ")", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            FlowLayoutPanel dirFlow = new FlowLayoutPanel { Location = new Point(14, 46), Size = new Size(760, 92), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, WrapContents = true };
            btnSelfUpdate = RegisterButton(Theme.CreateButton("Обновить Zapret Manager", primary: true));
            btnSelfUpdate.Width = 204;
            btnSelfUpdate.Margin = new Padding(0, 0, 8, 8);
            btnSelfUpdate.Click += delegate { RunSelfUpdate(btnSelfUpdate, skipConfirm: false, preloadedRelease: pendingSelfUpdate); };

            btnOpenAppDir = RegisterButton(Theme.CreateButton("Папка программы"));
            btnOpenAppDir.Width = 142;
            btnOpenAppDir.Margin = new Padding(0, 0, 8, 8);
            btnOpenAppDir.Click += delegate { OpenDir(Zapret.AppBaseDir); };

            btnOpenDataDir = RegisterButton(Theme.CreateButton("Папка версий и данных"));
            btnOpenDataDir.Width = 172;
            btnOpenDataDir.Margin = new Padding(0, 0, 8, 8);
            btnOpenDataDir.Click += delegate { Directory.CreateDirectory(Zapret.ManagerDataDir); OpenDir(Zapret.ManagerDataDir); };

            btnOpenLogsDir = RegisterButton(Theme.CreateButton("Папка логов"));
            btnOpenLogsDir.Width = 116;
            btnOpenLogsDir.Margin = new Padding(0, 0, 8, 8);
            btnOpenLogsDir.Click += delegate { Directory.CreateDirectory(Zapret.LogsDir); OpenDir(Zapret.LogsDir); };

            btnRunOnboardingWizard = RegisterButton(Theme.CreateButton("Мастер настройки"));
            btnRunOnboardingWizard.Width = 152;
            btnRunOnboardingWizard.Margin = new Padding(0, 0, 8, 8);
            btnRunOnboardingWizard.Click += delegate { ShowOnboardingOverlay(autoRun: false); };

            btnAbout = RegisterButton(Theme.CreateButton("О программе"));
            btnAbout.Width = 118;
            btnAbout.Margin = new Padding(0, 0, 8, 8);
            btnAbout.Click += delegate { ShowAbout(); };

            dirFlow.Controls.Add(btnSelfUpdate);
            dirFlow.Controls.Add(btnOpenAppDir);
            dirFlow.Controls.Add(btnOpenDataDir);
            dirFlow.Controls.Add(btnOpenLogsDir);
            dirFlow.Controls.Add(btnRunOnboardingWizard);
            dirFlow.Controls.Add(btnAbout);
            cardDirs.Controls.Add(dirFlow);

            page.Controls.Add(cardDirs);
            page.Controls.Add(spacer2);
            page.Controls.Add(cardBehavior);
            page.Controls.Add(spacer1);
            page.Controls.Add(cardTheme);
            return page;
        }

        sealed class TerminalIconButton : Control
        {
            readonly GlyphKind glyph;
            readonly bool dangerHover;
            bool hovered;
            bool pressed;
            Bitmap cachedGlyph;
            int cachedGlyphSize;
            int cachedGlyphArgb;

            public TerminalIconButton(GlyphKind glyphKind, bool dangerHover = false)
            {
                glyph = glyphKind;
                this.dangerHover = dangerHover;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = false;
                BackColor = Theme.Current.BgMain;
                SetStyle(ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.SupportsTransparentBackColor, true);

                MouseEnter += delegate { hovered = true; Invalidate(); };
                MouseLeave += delegate { hovered = false; pressed = false; Invalidate(); };
                MouseDown += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
                };
                MouseUp += delegate
                {
                    if (pressed) { pressed = false; Invalidate(); }
                };
            }

            public void RefreshTheme()
            {
                BackColor = Theme.Current.BgMain;
                if (cachedGlyph != null)
                {
                    cachedGlyph.Dispose();
                    cachedGlyph = null;
                }
                Invalidate();
            }

            static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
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

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(p.BgMain);

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 4 || h <= 4) return;

                Color fill = pressed ? p.BgSelected : (hovered ? p.BgHover : p.BgCard);
                Color border = hovered ? (dangerHover ? p.Danger : p.Accent) : p.Border;
                float r = Math.Max(4f, Math.Min(w, h) / 5f);

                using (GraphicsPath rp = RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, r))
                {
                    using (SolidBrush br = new SolidBrush(fill))
                        g.FillPath(br, rp);
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, rp);
                }

                int iconSz = Math.Max(14, (int)Math.Round(Math.Min(w, h) * 0.52));
                Color iconCol = hovered ? (dangerHover ? p.Danger : p.Accent) : p.TextSecondary;
                int argb = iconCol.ToArgb();
                if (cachedGlyph == null || cachedGlyphSize != iconSz || cachedGlyphArgb != argb)
                {
                    if (cachedGlyph != null) cachedGlyph.Dispose();
                    cachedGlyph = AppIcons.RenderGlyph(glyph, iconSz, iconCol);
                    cachedGlyphSize = iconSz;
                    cachedGlyphArgb = argb;
                }

                int ix = (w - iconSz) / 2;
                int iy = (h - iconSz) / 2;
                g.DrawImage(cachedGlyph, ix, iy, iconSz, iconSz);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && cachedGlyph != null)
                {
                    cachedGlyph.Dispose();
                    cachedGlyph = null;
                }
                base.Dispose(disposing);
            }
        }

        Panel BuildLogPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };
            Panel bar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 0, 0, 6), BackColor = Color.Transparent };

            terminalTip = new ToolTip
            {
                OwnerDraw = true,
                InitialDelay = 160,
                ReshowDelay = 60,
                AutoPopDelay = 3500
            };
            terminalTip.Popup += delegate(object s, PopupEventArgs e)
            {
                string tip = terminalTip != null ? (terminalTip.GetToolTip(e.AssociatedControl) ?? "") : "";
                using (Font tf = new Font("Segoe UI", 8.4f))
                {
                    Size sz = TextRenderer.MeasureText(tip, tf, new Size(S(260), S(40)), TextFormatFlags.NoPadding);
                    e.ToolTipSize = new Size(sz.Width + S(16), sz.Height + S(10));
                }
            };
            terminalTip.Draw += delegate(object s, DrawToolTipEventArgs e)
            {
                ThemePalette tp = Theme.Current;
                using (SolidBrush bg = new SolidBrush(tp.BgCard))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                using (Pen bd = new Pen(tp.Accent, 1f))
                    e.Graphics.DrawRectangle(bd, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                using (Font tf = new Font("Segoe UI", 8.4f))
                    TextRenderer.DrawText(e.Graphics, e.ToolTipText, tf, e.Bounds, tp.TextPrimary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            };

            btnLogSave = new TerminalIconButton(GlyphKind.Save) { Location = new Point(0, 0), Size = new Size(34, 32) };
            btnLogSave.Click += delegate { SaveLog(); };
            terminalTip.SetToolTip(btnLogSave, "Сохранить");

            btnLogClear = new TerminalIconButton(GlyphKind.Trash, dangerHover: true) { Location = new Point(42, 0), Size = new Size(34, 32) };
            btnLogClear.Click += delegate { txtLog.Clear(); };
            terminalTip.SetToolTip(btnLogClear, "Очистить");

            btnLogOpenDir = new TerminalIconButton(GlyphKind.Folder) { Location = new Point(84, 0), Size = new Size(34, 32) };
            btnLogOpenDir.Click += delegate { Directory.CreateDirectory(Zapret.LogsDir); OpenDir(Zapret.LogsDir); };
            terminalTip.SetToolTip(btnLogOpenDir, "Открыть папку");

            bar.Controls.Add(btnLogSave);
            bar.Controls.Add(btnLogClear);
            bar.Controls.Add(btnLogOpenDir);

            txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.2f),
                WordWrap = false,
                ScrollBars = RichTextBoxScrollBars.Both,
                DetectUrls = false
            };

            page.Controls.Add(txtLog);
            page.Controls.Add(bar);
            return page;
        }

        void AppendLog(string text, LogKind kind)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss");
            string tag = kind == LogKind.Err ? "[ERR] " : kind == LogKind.Warn ? "[WARN] " : kind == LogKind.Ok ? "[OK] " : "";
            lock (logBuffer) logBuffer.WriteLine(stamp + "  " + tag + text);
        }

        void FlushLog()
        {
            string chunk;
            lock (logBuffer)
            {
                chunk = logBuffer.ToString();
                logBuffer.GetStringBuilder().Clear();
            }
            if (chunk.Length == 0 || txtLog == null) return;
            ThemePalette p = Theme.Current;
            string[] lines = chunk.Replace("\r", "").Split('\n');
            txtLog.SelectionStart = txtLog.TextLength;
            foreach (string line in lines)
            {
                if (line.Length == 0) continue;
                Color c = p.TextPrimary;
                if (line.Contains("[ERR]") || line.Contains("Ошибка") || line.Contains("[X]")) c = p.Danger;
                else if (line.Contains("[WARN]") || line.Contains("[?]")) c = p.Warning;
                else if (line.Contains("[OK]")) c = p.Success;
                txtLog.SelectionColor = c;
                txtLog.AppendText(line + "\n");
            }
            txtLog.SelectionColor = p.TextPrimary;
            txtLog.ScrollToCaret();
        }

        void SaveLog()
        {
            using (SaveFileDialog d = new SaveFileDialog { Filter = "Текст (*.txt)|*.txt", FileName = "zapret-manager-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, txtLog.Text, Encoding.UTF8); }
                catch (Exception ex) { Warn(ex.Message); }
            }
        }
    }
}
