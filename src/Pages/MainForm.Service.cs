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
        Panel BuildServicePage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = false, Particles = particles };
            serviceScrollHost = new SmoothScrollContainer { Dock = DockStyle.Fill, BackColor = Theme.Current.BgMain };
            Panel body = serviceScrollHost.Content;

            Panel cardSvc = RegisterCard(Theme.CreateCard(14));
            cardSvc.Dock = DockStyle.Top;
            cardSvc.Height = 166;
            cardSvc.Controls.Add(RegisterPrimary(new Label { Text = "Состояние службы Windows (zapret)", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));
            lblServiceDetails = RegisterSecondary(new Label { Location = new Point(14, 40), Size = new Size(740, 72), Font = new Font("Segoe UI", 9.2f) });
            cardSvc.Controls.Add(lblServiceDetails);

            FlowLayoutPanel svcBtns = new FlowLayoutPanel
            {
                Location = new Point(14, 118),
                Size = new Size(760, 38),
                WrapContents = false
            };
            cardSvc.Resize += delegate
            {
                int w = Math.Max(S(200), cardSvc.ClientSize.Width - S(28));
                lblServiceDetails.Width = w;
                svcBtns.Width = w;
            };

            btnSvcInstall = RegisterButton(Theme.CreateButton("Установить службу", primary: true));
            btnSvcInstall.Width = 172;
            btnSvcInstall.Margin = new Padding(0, 0, 8, 0);
            if (btnSvcInstall is ModernButton mbSvcInst) mbSvcInst.LeadingGlyph = GlyphKind.ShieldCheck;
            btnSvcInstall.Click += delegate
            {
                string strat = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
                if (string.IsNullOrEmpty(strat)) { Warn("Сначала выберите стратегию на вкладке «Обход»."); return; }
                Settings.SetBool("BypassDesired", true);
                RunTask(() => Zapret.InstallService(strat), "Установка службы (" + strat + ")");
            };

            btnSvcRestart = RegisterButton(Theme.CreateButton("Перезапустить"));
            btnSvcRestart.Width = 142;
            btnSvcRestart.Margin = new Padding(0, 0, 8, 0);
            if (btnSvcRestart is ModernButton mbSvcRst) mbSvcRst.LeadingGlyph = GlyphKind.Refresh;
            btnSvcRestart.Click += delegate { RunTask(Zapret.Restart, "Перезапуск службы"); };

            btnSvcStop = RegisterButton(Theme.CreateButton("Остановить", dangerOutline: true));
            btnSvcStop.Width = 126;
            btnSvcStop.Margin = new Padding(0, 0, 8, 0);
            if (btnSvcStop is ModernButton mbSvcStop) mbSvcStop.LeadingGlyph = GlyphKind.Stop;
            btnSvcStop.Click += delegate { Settings.SetBool("BypassDesired", false); RunTask(() => { Zapret.StopBypass(); return true; }, "Остановка службы"); };

            btnSvcRemove = RegisterButton(Theme.CreateButton("Удалить службу", dangerOutline: true));
            btnSvcRemove.Width = 150;
            btnSvcRemove.Margin = new Padding(0, 0, 8, 0);
            if (btnSvcRemove is ModernButton mbSvcRem) mbSvcRem.LeadingGlyph = GlyphKind.Trash;
            btnSvcRemove.Click += delegate
            {
                if (Confirm("Удалить службу zapret и выгрузить WinDivert?"))
                {
                    Settings.SetBool("BypassDesired", false);
                    RunTask(() => { Zapret.RemoveServices(); return true; }, "Удаление службы");
                }
            };

            btnSvcRefresh = RegisterButton(Theme.CreateButton("Обновить статус"));
            btnSvcRefresh.Width = 154;
            if (btnSvcRefresh is ModernButton mbSvcRef) mbSvcRef.LeadingGlyph = GlyphKind.Pulse;
            btnSvcRefresh.Click += delegate { RefreshServiceDetails(); RefreshStatus(); };

            svcBtns.Controls.Add(btnSvcInstall);
            svcBtns.Controls.Add(btnSvcRestart);
            svcBtns.Controls.Add(btnSvcStop);
            svcBtns.Controls.Add(btnSvcRemove);
            svcBtns.Controls.Add(btnSvcRefresh);
            cardSvc.Controls.Add(svcBtns);

            Panel spacerConf = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardConf = RegisterCard(Theme.CreateCard(14));
            cardConflicts = cardConf;
            cardConf.Dock = DockStyle.Top;
            cardConf.Height = 160;
            cardConf.Controls.Add(RegisterPrimary(new Label { Text = "Конфликты и сторонние сервисы (VPN / GoodbyeDPI / Прокси)", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));
            lblConflictsStatus = RegisterSecondary(new Label
            {
                Text = "Проверка не выполнялась…",
                Location = new Point(14, 38),
                Size = new Size(740, 22),
                Font = new Font("Segoe UI", 9f)
            });
            conflictsChipsPanel = new FlowLayoutPanel
            {
                Location = new Point(14, 40),
                Size = new Size(740, 62),
                BackColor = Color.Transparent,
                WrapContents = true,
                AutoScroll = true,
                Visible = false
            };
            cardConf.Controls.Add(lblConflictsStatus);
            cardConf.Controls.Add(conflictsChipsPanel);
            FlowLayoutPanel confBtns = new FlowLayoutPanel
            {
                Location = new Point(14, 112),
                Size = new Size(760, 36),
                WrapContents = false
            };
            cardConf.Resize += delegate
            {
                int w = Math.Max(S(200), cardConf.ClientSize.Width - S(28));
                lblConflictsStatus.Width = w;
                conflictsChipsPanel.Width = w;
                confBtns.Width = w;
            };

            btnConflictsScan = RegisterButton(Theme.CreateButton("Проверить конфликты"));
            btnConflictsScan.Size = new Size(186, 32);
            btnConflictsScan.Margin = new Padding(0, 0, 8, 0);
            if (btnConflictsScan is ModernButton mbConfScan) mbConfScan.LeadingGlyph = GlyphKind.Radar;
            btnConflictsScan.Click += delegate { ScanConflictsAsync(showToast: true); };

            btnConflictsUnloadSelected = RegisterButton(Theme.CreateButton("Выгрузить выбранные", dangerOutline: true));
            btnConflictsUnloadSelected.Size = new Size(212, 32);
            btnConflictsUnloadSelected.Margin = new Padding(0, 0, 8, 0);
            if (btnConflictsUnloadSelected is ModernButton mbConfUnloadSel) mbConfUnloadSel.LeadingGlyph = GlyphKind.Upload;
            btnConflictsUnloadSelected.Enabled = false;
            btnConflictsUnloadSelected.Click += delegate { UnloadSelectedConflictsAsync(); };

            btnConflictsUnload = RegisterButton(Theme.CreateButton("Выгрузить все", dangerOutline: true));
            btnConflictsUnload.Size = new Size(148, 32);
            btnConflictsUnload.Margin = new Padding(0, 0, 8, 0);
            if (btnConflictsUnload is ModernButton mbConfUnloadAll) mbConfUnloadAll.LeadingGlyph = GlyphKind.Trash;
            btnConflictsUnload.Enabled = false;
            btnConflictsUnload.Click += delegate { UnloadConflictsAsync(); };

            btnConflictsIgnore = RegisterButton(Theme.CreateButton("Игнорировать"));
            btnConflictsIgnore.Size = new Size(140, 32);
            btnConflictsIgnore.Margin = new Padding(0);
            if (btnConflictsIgnore is ModernButton mbConfIgn) mbConfIgn.LeadingGlyph = GlyphKind.EyeOff;
            btnConflictsIgnore.Enabled = false;
            btnConflictsIgnore.Click += delegate
            {
                conflictsIgnoredThisSession = true;
                UpdateConflictsUi();
                Notify("Предупреждение о конфликтах скрыто до следующего запуска программы.", ToastKind.Info);
            };

            confBtns.Controls.Add(btnConflictsScan);
            confBtns.Controls.Add(btnConflictsUnloadSelected);
            confBtns.Controls.Add(btnConflictsUnload);
            confBtns.Controls.Add(btnConflictsIgnore);
            cardConf.Controls.Add(confBtns);

            Panel spacer1 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardToolsLocal = RegisterCard(Theme.CreateCard(14));
            cardTools = cardToolsLocal;
            cardToolsLocal.Dock = DockStyle.Top;
            cardToolsLocal.Height = 102;
            cardToolsLocal.Controls.Add(RegisterPrimary(new Label { Text = "Инструменты", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            FlowLayoutPanel toolsFlow = new FlowLayoutPanel { Location = new Point(14, 44), Size = new Size(760, 44), WrapContents = true };
            Action layoutToolsCard = delegate
            {
                int w = Math.Max(S(200), cardToolsLocal.ClientSize.Width - S(28));
                toolsFlow.Width = w;
                int prefH = Math.Max(S(38), toolsFlow.GetPreferredSize(new Size(w, 0)).Height);
                toolsFlow.Height = prefH;
                cardToolsLocal.Height = toolsFlow.Top + prefH + S(12);
            };
            cardToolsLocal.Resize += delegate { layoutToolsCard(); };
            btnSvcDiag = RegisterButton(Theme.CreateButton("Диагностика"));
            btnSvcDiag.Width = 136;
            btnSvcDiag.Margin = new Padding(0, 0, 8, 6);
            if (btnSvcDiag is ModernButton mbSvcDiag) mbSvcDiag.LeadingGlyph = GlyphKind.Info;
            btnSvcDiag.Click += delegate { RunDiagnostics(); };

            btnSvcTests = RegisterButton(Theme.CreateButton("Тесты (PowerShell)"));
            btnSvcTests.Width = 164;
            btnSvcTests.Margin = new Padding(0, 0, 8, 6);
            if (btnSvcTests is ModernButton mbSvcTests) mbSvcTests.LeadingGlyph = GlyphKind.Terminal;
            btnSvcTests.Click += delegate { RunTask(() => { Zapret.OpenTests(); return true; }, "Тесты"); };

            btnSvcHosts = RegisterButton(Theme.CreateButton("Обновить hosts"));
            btnSvcHosts.Width = 148;
            btnSvcHosts.Margin = new Padding(0, 0, 8, 6);
            if (btnSvcHosts is ModernButton mbSvcHosts) mbSvcHosts.LeadingGlyph = GlyphKind.Globe;
            btnSvcHosts.Click += delegate { RunTask(Zapret.UpdateHosts, "Обновление hosts"); };

            btnSvcRestartDiscord = RegisterButton(Theme.CreateButton("Перезапустить Discord"));
            btnSvcRestartDiscord.Width = 192;
            btnSvcRestartDiscord.Margin = new Padding(0, 0, 8, 6);
            if (btnSvcRestartDiscord is ModernButton mbSvcDs) mbSvcDs.LeadingGlyph = GlyphKind.DiscordMascot;
            btnSvcRestartDiscord.Click += delegate { RunTask(ProfileManager.RestartDiscord, "Перезапуск Discord"); };

            btnSvcCache = RegisterButton(Theme.CreateButton("Очистить кэш Discord"));
            btnSvcCache.Width = 180;
            btnSvcCache.Margin = new Padding(0, 0, 8, 6);
            if (btnSvcCache is ModernButton mbSvcCache) mbSvcCache.LeadingGlyph = GlyphKind.Trash;
            btnSvcCache.Click += delegate { ClearCache(); };

            toolsFlow.Controls.Add(btnSvcDiag);
            toolsFlow.Controls.Add(btnSvcTests);
            toolsFlow.Controls.Add(btnSvcHosts);
            toolsFlow.Controls.Add(btnSvcRestartDiscord);
            toolsFlow.Controls.Add(btnSvcCache);
            cardToolsLocal.Controls.Add(toolsFlow);

            Panel spacer2 = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardProfile = RegisterCard(Theme.CreateCard(14));
            cardProfile.Dock = DockStyle.Top;
            cardProfile.Height = 96;
            cardProfile.Controls.Add(RegisterPrimary(new Label { Text = "Экспорт и импорт профиля настроек", Font = new Font("Segoe UI Semibold", 10.2f), Location = new Point(14, 12), AutoSize = true }));

            btnProfileExport = RegisterButton(Theme.CreateButton("Экспорт профиля (.json)"));
            btnProfileExport.Location = new Point(14, 44);
            btnProfileExport.Size = new Size(210, 34);
            if (btnProfileExport is ModernButton mbProfExp) mbProfExp.LeadingGlyph = GlyphKind.Upload;
            btnProfileExport.Click += delegate { ExportProfileUi(); };

            btnProfileImport = RegisterButton(Theme.CreateButton("Импорт профиля (.json)"));
            btnProfileImport.Location = new Point(232, 44);
            btnProfileImport.Size = new Size(210, 34);
            if (btnProfileImport is ModernButton mbProfImp) mbProfImp.LeadingGlyph = GlyphKind.Download;
            btnProfileImport.Click += delegate { ImportProfileUi(); };

            cardProfile.Controls.Add(btnProfileExport);
            cardProfile.Controls.Add(btnProfileImport);

            body.Controls.Add(cardProfile);
            body.Controls.Add(spacer2);
            body.Controls.Add(cardToolsLocal);
            body.Controls.Add(spacer1);
            body.Controls.Add(cardConf);
            body.Controls.Add(spacerConf);
            body.Controls.Add(cardSvc);
            page.Controls.Add(serviceScrollHost);
            return page;
        }

        static readonly Font ConflictChipFont = new Font("Segoe UI Semibold", 8.6f);
        static readonly Font ConflictCloseFont = new Font("Segoe UI Semibold", 10.2f);

        static Bitmap ExtractConflictIcon(ConflictItem item)
        {
            if (item != null && !string.IsNullOrWhiteSpace(item.ExecutablePath) && File.Exists(item.ExecutablePath))
            {
                try
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(item.ExecutablePath))
                    {
                        if (ico != null)
                        {
                            Bitmap bmp = new Bitmap(16, 16);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                g.DrawIcon(ico, new Rectangle(0, 0, 16, 16));
                            }
                            return bmp;
                        }
                    }
                }
                catch { }
            }
            GlyphKind kind = (item != null && item.Type == ConflictType.Service) ? GlyphKind.Service : GlyphKind.Warning;
            return AppIcons.RenderGlyph(kind, 16, Theme.Current.Warning);
        }

        void UpdateConflictActionButtons()
        {
            int total = lastConflicts.Count;
            int selected = 0;
            foreach (ConflictItem it in lastConflicts)
            {
                if (selectedConflictKeys.Contains(it.Key)) selected++;
            }

            if (btnConflictsUnloadSelected != null)
            {
                btnConflictsUnloadSelected.Enabled = selected > 0;
                btnConflictsUnloadSelected.Text = selected > 0
                    ? "Выгрузить выбранные (" + selected + ")"
                    : "Выгрузить выбранные";
            }
            if (btnConflictsUnload != null) btnConflictsUnload.Enabled = total > 0;
            if (btnConflictsIgnore != null) btnConflictsIgnore.Enabled = total > 0 && !conflictsIgnoredThisSession;
        }

        void UpdateConflictsUi()
        {
            int count = lastConflicts.Count;

            HashSet<string> currentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ConflictItem it in lastConflicts)
            {
                string key = it.Key;
                currentKeys.Add(key);
                if (knownConflictKeys.Add(key))
                    selectedConflictKeys.Add(key);
            }
            knownConflictKeys.IntersectWith(currentKeys);
            selectedConflictKeys.IntersectWith(currentKeys);

            UpdateConflictActionButtons();

            ThemePalette p = Theme.Current;
            if (lblConflictsStatus != null)
            {
                if (count == 0)
                {
                    lblConflictsStatus.Visible = true;
                    lblConflictsStatus.Text = "Сторонних конфликтующих сервисов (GoodbyeDPI, VPN, системный прокси) не обнаружено.";
                    lblConflictsStatus.ForeColor = p.Success;
                }
                else
                {
                    lblConflictsStatus.Visible = false;
                    lblConflictsStatus.Text = "";
                }
            }

            if (conflictsChipsPanel != null && !conflictsChipsPanel.IsDisposed)
            {
                conflictsChipsPanel.SuspendLayout();
                try
                {
                    Control[] oldChips = new Control[conflictsChipsPanel.Controls.Count];
                    conflictsChipsPanel.Controls.CopyTo(oldChips, 0);
                    conflictsChipsPanel.Controls.Clear();
                    for (int oi = 0; oi < oldChips.Length; oi++)
                    {
                        Control old = oldChips[oi];
                        foreach (Control ch in old.Controls)
                        {
                            if (ch is PictureBox pb && pb.Image != null) { pb.Image.Dispose(); pb.Image = null; }
                        }
                        old.Dispose();
                    }

                    if (count > 0)
                    {
                        foreach (ConflictItem item in lastConflicts)
                        {
                            ConflictItem capturedItem = item;
                            string itemKey = item.Key;
                            bool isSelected = selectedConflictKeys.Contains(itemKey);
                            string text = item.DisplayLabel();
                            Size tSz = TextRenderer.MeasureText(text, ConflictChipFont);
                            int chipW = Math.Min(390, 8 + 16 + 5 + 16 + 6 + tSz.Width + 6 + 20 + 6);

                            Panel chip = new Panel
                            {
                                Size = new Size(chipW, 30),
                                Margin = new Padding(0, 2, 8, 2),
                                BackColor = p.BgInput
                            };
                            chip.Paint += delegate(object s, PaintEventArgs e)
                            {
                                Graphics g = e.Graphics;
                                ThemePalette cur = Theme.Current;
                                using (SolidBrush clr = new SolidBrush(cur.BgCard))
                                    g.FillRectangle(clr, chip.ClientRectangle);

                                bool sel = selectedConflictKeys.Contains(itemKey);
                                Color borderCol = conflictsIgnoredThisSession
                                    ? cur.Border
                                    : (sel ? cur.Warning : cur.Border);
                                SmoothingMode prevSmooth = g.SmoothingMode;
                                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                                g.SmoothingMode = SmoothingMode.AntiAlias;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                RectangleF rect = new RectangleF(0.5f, 0.5f, chip.Width - 1f, chip.Height - 1f);
                                float rad = Math.Min(S(6), Math.Min(rect.Width, rect.Height) / 2f);
                                using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
                                {
                                    using (SolidBrush br = new SolidBrush(cur.BgInput))
                                        g.FillPath(br, gp);
                                    using (Pen pen = new Pen(borderCol, 1f))
                                        g.DrawPath(pen, gp);
                                }
                                g.SmoothingMode = prevSmooth;
                                g.PixelOffsetMode = prevOffset;
                            };

                            ThemedCheckBox chk = new ThemedCheckBox
                            {
                                AutoSize = false,
                                Location = new Point(8, 7),
                                Size = new Size(16, 16),
                                Checked = isSelected,
                                BackColor = p.BgInput,
                                Cursor = Cursors.Hand
                            };

                            PictureBox pic = new PictureBox
                            {
                                Location = new Point(28, 7),
                                Size = new Size(16, 16),
                                SizeMode = PictureBoxSizeMode.Zoom,
                                BackColor = Color.Transparent,
                                Image = ExtractConflictIcon(item),
                                Cursor = Cursors.Hand
                            };
                            Label lbl = new Label
                            {
                                Text = text,
                                Font = ConflictChipFont,
                                ForeColor = (conflictsIgnoredThisSession || !isSelected) ? p.TextSecondary : p.TextPrimary,
                                BackColor = Color.Transparent,
                                Location = new Point(49, 6),
                                Size = new Size(Math.Max(40, chipW - 77), 18),
                                AutoEllipsis = true,
                                Cursor = Cursors.Hand
                            };

                            Label btnClose = new Label
                            {
                                Text = "×",
                                Font = ConflictCloseFont,
                                ForeColor = p.TextSecondary,
                                BackColor = Color.Transparent,
                                TextAlign = ContentAlignment.MiddleCenter,
                                Location = new Point(chipW - 24, 3),
                                Size = new Size(20, 22),
                                Cursor = Cursors.Hand
                            };
                            btnClose.MouseEnter += delegate { btnClose.ForeColor = Theme.Current.Danger; };
                            btnClose.MouseLeave += delegate { btnClose.ForeColor = Theme.Current.TextSecondary; };
                            btnClose.Click += delegate
                            {
                                UnloadConflictItemsAsync(new List<ConflictItem> { capturedItem });
                            };

                            chk.CheckedChanged += delegate
                            {
                                if (chk.Checked) selectedConflictKeys.Add(itemKey);
                                else selectedConflictKeys.Remove(itemKey);
                                lbl.ForeColor = (conflictsIgnoredThisSession || !chk.Checked)
                                    ? Theme.Current.TextSecondary
                                    : Theme.Current.TextPrimary;
                                chip.Invalidate();
                                UpdateConflictActionButtons();
                            };
                            lbl.Click += delegate { chk.Checked = !chk.Checked; };
                            pic.Click += delegate { chk.Checked = !chk.Checked; };

                            chip.Controls.Add(chk);
                            chip.Controls.Add(pic);
                            chip.Controls.Add(lbl);
                            chip.Controls.Add(btnClose);

                            if (sidebarTip != null)
                            {
                                if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
                                {
                                    sidebarTip.SetToolTip(chip, item.ExecutablePath);
                                    sidebarTip.SetToolTip(lbl, item.ExecutablePath);
                                    sidebarTip.SetToolTip(pic, item.ExecutablePath);
                                }
                                sidebarTip.SetToolTip(btnClose, "Выгрузить только: " + text);
                            }

                            conflictsChipsPanel.Controls.Add(chip);
                        }
                        conflictsChipsPanel.Visible = true;
                    }
                    else
                    {
                        conflictsChipsPanel.Visible = false;
                    }
                }
                finally
                {
                    conflictsChipsPanel.ResumeLayout(true);
                }
            }

            if (navEntries.Count > 4) navEntries[4].Button.Invalidate();
        }

        void ApplyConflictsResult(List<ConflictItem> found, bool showToast)
        {
            lastConflicts = found ?? new List<ConflictItem>();
            if (btnConflictsScan != null) btnConflictsScan.Enabled = true;
            UpdateConflictsUi();

            if (lastConflicts.Count == 0)
            {
                if (showToast && currentPageIndex == 4)
                    Notify("Конфликтующих сторонних сервисов не обнаружено.", ToastKind.Success);
            }
            else if (showToast && !conflictsIgnoredThisSession && toasts != null)
            {
                List<string> names = new List<string>(lastConflicts.Count);
                foreach (ConflictItem it in lastConflicts) names.Add(it.ToString());
                toasts.Show(
                    "Обнаружены сторонние сервисы (" + lastConflicts.Count + "): " + string.Join(", ", names),
                    ToastKind.Warning,
                    10000,
                    "Выгрузить все",
                    delegate { UnloadConflictsAsync(); });
            }
        }

        void ScanConflictsAsync(bool showToast)
        {
            if (btnConflictsScan != null) btnConflictsScan.Enabled = false;
            Task.Run(delegate
            {
                List<ConflictItem> found = ConflictDetector.Scan();
                BeginUi(delegate
                {
                    ApplyConflictsResult(found, showToast);
                });
            });
        }

        void UnloadSelectedConflictsAsync()
        {
            List<ConflictItem> selected = new List<ConflictItem>();
            foreach (ConflictItem it in lastConflicts)
            {
                if (selectedConflictKeys.Contains(it.Key))
                    selected.Add(it);
            }
            if (selected.Count == 0)
            {
                Notify("Не выбрано ни одного конфликтующего сервиса.", ToastKind.Info);
                return;
            }
            UnloadConflictItemsAsync(selected);
        }

        void UnloadConflictsAsync()
        {
            List<ConflictItem> snapshot = new List<ConflictItem>(lastConflicts);
            if (snapshot.Count == 0)
            {
                Notify("Конфликтующих сервисов для выгрузки нет.", ToastKind.Info);
                return;
            }
            UnloadConflictItemsAsync(snapshot);
        }

        void UnloadConflictItemsAsync(IList<ConflictItem> items)
        {
            if (items == null || items.Count == 0) return;
            List<ConflictItem> snapshot = new List<ConflictItem>(items);
            if (btnConflictsUnload != null) btnConflictsUnload.Enabled = false;
            if (btnConflictsUnloadSelected != null) btnConflictsUnloadSelected.Enabled = false;
            SetStatusText(snapshot.Count == 1
                ? "Выгрузка: " + snapshot[0].DisplayLabel() + "…"
                : "Выгрузка сторонних сервисов (" + snapshot.Count + ")…");
            Task.Run(delegate
            {
                int done = ConflictDetector.UnloadSelected(snapshot);
                BeginUi(delegate
                {
                    string msg = snapshot.Count == 1
                        ? (done > 0 ? "Выгружен: " + snapshot[0].DisplayLabel() : "Не удалось выгрузить: " + snapshot[0].DisplayLabel())
                        : "Выгружено сторонних сервисов: " + done + " из " + snapshot.Count;
                    SetStatusText(msg);
                    Notify(msg, done > 0 ? ToastKind.Success : ToastKind.Warning);
                    ScanConflictsAsync(showToast: false);
                    RefreshStatus();
                });
            });
        }

        void RefreshServiceDetails(StatusInfo preloadedStatus = null)
        {
            Task.Run(delegate
            {
                StatusInfo st;
                try { st = preloadedStatus ?? Zapret.GetStatus(); }
                catch { return; }
                string d = "Установлена: " + (st.ServiceInstalled ? "да" : "нет") +
                           "   •   Состояние: " + (st.ServiceState ?? "—") + "\n" +
                           "Стратегия службы: " + (st.ServiceStrategy ?? "—") + "\n" +
                           "Драйвер WinDivert: " + (st.WinDivertState ?? "не загружен") +
                           "   •   Процесс " + Zapret.WinwsExeName + ": " + (st.WinwsRunning ? "запущен" : "не запущен");
                bool autoStart = Zapret.AutostartEnabled();
                bool autoUpd = Zapret.HasActiveVersion && Zapret.AutoUpdateEnabled();
                BeginUi(delegate
                {
                    if (lblServiceDetails != null) lblServiceDetails.Text = d;
                    suppressSettingEvents = true;
                    try
                    {
                        if (chkAutostart != null) chkAutostart.Checked = autoStart;
                        if (chkAutoUpdate != null) chkAutoUpdate.Checked = autoUpd;
                    }
                    finally { suppressSettingEvents = false; }
                });
            });
        }

        void ExportProfileUi()
        {
            using (SaveFileDialog d = new SaveFileDialog
            {
                Filter = "Профиль Zapret Manager (*.json)|*.json",
                FileName = "zapret-profile-" + DateTime.Now.ToString("yyyyMMdd") + ".json"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ProfileManager.ExportProfile(d.FileName);
                    SetStatusText("Профиль сохранён: " + Path.GetFileName(d.FileName));
                    Notify("Профиль успешно экспортирован.", ToastKind.Success);
                }
                catch (Exception ex) { Warn("Ошибка экспорта: " + ex.Message); }
            }
        }

        void ImportProfileUi()
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Filter = "Профиль Zapret Manager (*.json)|*.json"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ProfileManager.ImportProfile(d.FileName);
                    Theme.LoadSaved();
                    ApplyTheme();
                    LoadAllUiState();
                    SetStatusText("Профиль успешно импортирован.");
                    Notify("Профиль настроек успешно импортирован.", ToastKind.Success);
                }
                catch (Exception ex) { Warn("Ошибка импорта: " + ex.Message); }
            }
        }

        void ShowDnsPickerDialog()
        {
            using (DnsPickerDialog dlg = new DnsPickerDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedPreset == null)
                    return;

                DnsPreset chosen = dlg.SelectedPreset;
                if (btnResetSubDns != null) btnResetSubDns.Enabled = false;
                SetStatusText("Применение DNS: " + chosen.Name + "…");
                Task.Run(delegate
                {
                    string msg;
                    bool ok = DnsManager.ApplyPreset(chosen, out msg);
                    BeginUi(delegate
                    {
                        RefreshDnsCardState();
                        SetStatusText(ok ? "DNS обновлён" : "Ошибка настройки DNS");
                        Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                    });
                });
            }
        }

        void ClearCache()
        {
            if (!Confirm("Очистить кэш Discord (Stable/PTB/Canary/Development)?\nDiscord будет закрыт, если запущен.")) return;
            RunTask(delegate { Zapret.ClearDiscordCaches(); return true; }, "Очистка кэша Discord");
        }

        void RunDiagnostics()
        {
            RunTask(delegate { Zapret.Diagnostics(AskOnUi); return true; }, "Диагностика");
        }
    }
}
