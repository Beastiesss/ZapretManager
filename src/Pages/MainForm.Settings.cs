using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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

        Panel BuildLogPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };
            Panel bar = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 0, 0, 8) };

            btnLogSave = RegisterButton(Theme.CreateButton("Сохранить в файл…"));
            btnLogSave.Location = new Point(0, 0);
            btnLogSave.Size = new Size(156, 32);
            btnLogSave.Click += delegate { SaveLog(); };

            btnLogClear = RegisterButton(Theme.CreateButton("Очистить"));
            btnLogClear.Location = new Point(164, 0);
            btnLogClear.Size = new Size(104, 32);
            btnLogClear.Click += delegate { txtLog.Clear(); };

            bar.Controls.Add(btnLogSave);
            bar.Controls.Add(btnLogClear);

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
