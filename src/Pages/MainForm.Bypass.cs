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
        sealed class BufferedFlowLayoutPanel : FlowLayoutPanel
        {
            public BufferedFlowLayoutPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        Panel BuildBypassPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = false, Particles = particles };
            page.SuspendLayout();

            Panel heroCard = RegisterCard(Theme.CreateCard(14));
            heroCard.Dock = DockStyle.Top;
            heroCard.Height = 122;

            btnHeroPower = new AnimatedPowerButton
            {
                Location = new Point(14, 12),
                Size = new Size(50, 50)
            };
            btnHeroPower.Click += delegate { ToggleBypassQuick(); };
            lblHeroStatus = RegisterPrimary(new Label
            {
                Text = "Обход выключен",
                Font = new Font("Segoe UI Semibold", 13f),
                Location = new Point(74, 10),
                Size = new Size(340, 26)
            });
            lblHeroDetail = RegisterSecondary(new Label
            {
                Text = "Выберите стратегию или запустите автоподбор.",
                Font = new Font("Segoe UI", 8.8f),
                Location = new Point(74, 36),
                Size = new Size(420, 32)
            });

            btnSmartSelect = RegisterButton(Theme.CreateButton("Автоподбор лучшей стратегии", primary: true));
            btnSmartSelect.Size = new Size(246, 34);
            btnSmartSelect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSmartSelect.Click += delegate { StartSmartAutoSelect(fromWizard: false); };

            btnTuneParamsStub = RegisterButton(Theme.CreateButton("Подбор параметров"));
            btnTuneParamsStub.Size = new Size(246, 26);
            btnTuneParamsStub.Font = new Font("Segoe UI Semibold", 8.6f);
            btnTuneParamsStub.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnTuneParamsStub.Click += delegate { StartParameterTuning(); };
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnTuneParamsStub, "Пошаговый подбор IPSet, YouTube WS и Discord UDP для выбранной стратегии (~25 сек)");

            FlowLayoutPanel actionRow = new BufferedFlowLayoutPanel
            {
                Location = new Point(14, 76),
                Height = 38,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight
            };
            btnStart = RegisterButton(Theme.CreateButton("Запустить", primary: true));
            btnStart.Width = 118;
            btnStart.Click += delegate { StartSelectedStrategy(); };

            btnStop = RegisterButton(Theme.CreateButton("Остановить", customAccent: Color.FromArgb(220, 38, 38)));
            btnStop.Width = 118;
            btnStop.Click += delegate { Settings.SetBool("BypassDesired", false); RunTask(() => { Zapret.StopBypass(); return true; }, "Остановка обхода"); };

            btnRestart = RegisterButton(Theme.CreateButton("Перезапустить"));
            btnRestart.Width = 128;
            btnRestart.Click += delegate { RunTask(Zapret.Restart, "Перезапуск обхода"); };

            btnInstall = RegisterButton(Theme.CreateButton("Установить службу"));
            btnInstall.Width = 150;
            btnInstall.Click += delegate
            {
                if (listStrategies.SelectedItem != null)
                {
                    Settings.SetBool("BypassDesired", true);
                    RunTask(() => Zapret.InstallService((string)listStrategies.SelectedItem), "Установка службы");
                }
            };

            btnRemove = RegisterButton(Theme.CreateButton("Удалить службу"));
            btnRemove.Width = 136;
            btnRemove.Click += delegate
            {
                if (Confirm("Удалить службу zapret и выгрузить WinDivert?"))
                    RunTask(() => { Zapret.RemoveServices(); return true; }, "Удаление службы");
            };

            foreach (Button b in new[] { btnStart, btnStop, btnRestart, btnInstall, btnRemove })
            {
                b.Margin = new Padding(0, 0, 8, 0);
                actionRow.Controls.Add(b);
            }

            heroCard.Controls.Add(btnHeroPower);
            heroCard.Controls.Add(lblHeroStatus);
            heroCard.Controls.Add(lblHeroDetail);
            heroCard.Controls.Add(btnSmartSelect);
            heroCard.Controls.Add(btnTuneParamsStub);
            heroCard.Controls.Add(actionRow);
            heroCard.Resize += delegate
            {
                int rx = heroCard.ClientSize.Width - btnSmartSelect.Width - S(16);
                btnSmartSelect.Location = new Point(rx, S(10));
                btnTuneParamsStub.Location = new Point(rx, S(48));
                actionRow.Width = Math.Max(S(240), heroCard.ClientSize.Width - S(28));
            };

            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 6, 0, 0),
                MinimumSize = new Size(0, 470)
            };
            grid.SuspendLayout();
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Panel stratCard = RegisterCard(Theme.CreateCard(14));
            stratCard.Dock = DockStyle.Fill;
            stratCard.Margin = new Padding(0, 0, 10, 0);

            Label lblStratHead = RegisterPrimary(new Label
            {
                Text = "Стратегии обхода",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 24
            });
            pnlStratCols = new BaseNetHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 20
            };
            pnlStratCols.Paint += OnPaintStrategyColsHeader;
            lblStrategyPath = RegisterSecondary(new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.2f),
                Dock = DockStyle.Bottom,
                Height = 38,
                Padding = new Padding(0, 4, 0, 0),
                TextAlign = ContentAlignment.TopLeft
            });
            listStrategies = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 25,
                Font = new Font("Segoe UI", 9f)
            };
            inputControls.Add(listStrategies);
            listStrategies.DrawItem += OnDrawStrategyListItem;
            listStrategies.MouseMove += OnStrategyListMouseMove;
            listStrategies.MouseLeave += delegate { ClearStrategyListHover(); CloseBypassStrategyPopup(); };
            listStrategies.SizeChanged += delegate
            {
                if (pnlStratCols != null) pnlStratCols.Invalidate();
                listStrategies.Invalidate();
            };
            listStrategies.SelectedIndexChanged += delegate { UpdateStrategyInfo(); };
            listStrategies.DoubleClick += delegate
            {
                if (listStrategies.SelectedItem != null)
                    StartSelectedStrategy();
            };

            stratCard.Controls.Add(listStrategies);
            stratCard.Controls.Add(lblStrategyPath);
            stratCard.Controls.Add(pnlStratCols);
            stratCard.Controls.Add(lblStratHead);

            TableLayoutPanel rightCol = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Margin = new Padding(0)
            };
            rightCol.SuspendLayout();
            rightCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 92f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 92f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 92f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 92f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Panel fakeCard = RegisterCard(Theme.CreateCard(10));
            fakeCard.Dock = DockStyle.Fill;
            fakeCard.Margin = new Padding(0, 0, 0, 6);
            Label lblFakeTitle = RegisterPrimary(new Label { Text = "Fake-пакеты", Font = new Font("Segoe UI Semibold", 9.6f), Location = new Point(12, 6), AutoSize = true });
            fakeCard.Controls.Add(lblFakeTitle);
            HelpBadgeControl badgeFake = new HelpBadgeControl(
                "Fake-пакеты",
                "Фейковые QUIC/UDP-пакеты, которые отправляются перед реальным трафиком, чтобы сбить DPI провайдера с толку при установке голосового соединения в Discord и онлайн-играх.\n\nЕсли голос в Discord или игры не подключаются — попробуйте выбрать другой пакет и нажать «Применить».")
            {
                Location = new Point(lblFakeTitle.Left + lblFakeTitle.PreferredSize.Width + 6, 5)
            };
            fakeCard.Controls.Add(badgeFake);
            fakeCard.Controls.Add(RegisterSecondary(new Label { Text = "Discord UDP:", Location = new Point(12, 30), AutoSize = true }));
            cmbFakeDiscord = new ThemedComboBox { Location = new Point(108, 27), Width = 190 };
            cmbFakeDiscord.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbFakeDiscord);
            fakeCard.Controls.Add(cmbFakeDiscord);
            fakeCard.Controls.Add(RegisterSecondary(new Label { Text = "Game UDP:", Location = new Point(12, 60), AutoSize = true }));
            cmbFakeGame = new ThemedComboBox { Location = new Point(108, 57), Width = 190 };
            cmbFakeGame.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbFakeGame);
            fakeCard.Controls.Add(cmbFakeGame);
            btnApplyFakes = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnApplyFakes.Location = new Point(310, 26);
            btnApplyFakes.Size = new Size(106, 26);
            btnApplyFakes.Enabled = false;
            btnApplyFakes.Click += delegate { ApplyFakes(); };
            fakeCard.Controls.Add(btnApplyFakes);
            btnResetFakes = RegisterButton(Theme.CreateButton("Сбросить"));
            btnResetFakes.Location = new Point(310, 56);
            btnResetFakes.Size = new Size(106, 26);
            btnResetFakes.Click += delegate { ResetFakes(); };
            fakeCard.Controls.Add(btnResetFakes);
            fakeCard.Resize += delegate
            {
                badgeFake.Location = new Point(lblFakeTitle.Right + S(8), Math.Max(0, lblFakeTitle.Top - S(1)));
                int btnX = Math.Max(S(290), fakeCard.ClientSize.Width - btnApplyFakes.Width - S(14));
                btnApplyFakes.Location = new Point(btnX, S(26));
                btnResetFakes.Location = new Point(btnX, S(56));
                int cbX = cmbFakeDiscord.Left;
                int cbW = Math.Max(S(140), btnX - cbX - S(12));
                cmbFakeDiscord.Width = cbW;
                cmbFakeGame.Width = cbW;
            };

            Panel gameCard = RegisterCard(Theme.CreateCard(10));
            gameCard.Dock = DockStyle.Fill;
            gameCard.Margin = new Padding(0, 0, 0, 6);
            Label lblGameTitle = RegisterPrimary(new Label { Text = "Игровой фильтр портов", Font = new Font("Segoe UI Semibold", 9.6f), Location = new Point(12, 6), AutoSize = true });
            gameCard.Controls.Add(lblGameTitle);
            HelpBadgeControl badgeGame = new HelpBadgeControl(
                "Игровой фильтр портов",
                "Расширяет обход DPI на дополнительные диапазоны TCP и UDP портов (по умолчанию 1024–65535), используемые в онлайн-играх и лаунчерах.\n\nВключайте фильтр, если не заходит в матч, лобби или голосовой чат игры.")
            {
                Location = new Point(200, 5)
            };
            gameCard.Controls.Add(badgeGame);
            chkGameAll = RegisterCheck(new ThemedCheckBox { AutoSize = false, Text = "TCP + UDP", Location = new Point(12, 28), Size = new Size(92, 22) });
            chkGameTcp = RegisterCheck(new ThemedCheckBox { AutoSize = false, Text = "TCP", Location = new Point(116, 28), Size = new Size(54, 22) });
            chkGameUdp = RegisterCheck(new ThemedCheckBox { AutoSize = false, Text = "UDP", Location = new Point(182, 28), Size = new Size(56, 22) });
            bool syncingGameChecks = false;
            chkGameAll.CheckedChanged += delegate
            {
                if (syncingGameChecks) return;
                syncingGameChecks = true;
                chkGameTcp.Checked = chkGameAll.Checked;
                chkGameUdp.Checked = chkGameAll.Checked;
                syncingGameChecks = false;
                if (!suppressSettingEvents) UpdateFilterApplyButtons();
            };
            chkGameTcp.CheckedChanged += delegate
            {
                if (syncingGameChecks) return;
                syncingGameChecks = true;
                chkGameAll.Checked = chkGameTcp.Checked && chkGameUdp.Checked;
                syncingGameChecks = false;
                if (!suppressSettingEvents) UpdateFilterApplyButtons();
            };
            chkGameUdp.CheckedChanged += delegate
            {
                if (syncingGameChecks) return;
                syncingGameChecks = true;
                chkGameAll.Checked = chkGameTcp.Checked && chkGameUdp.Checked;
                syncingGameChecks = false;
                if (!suppressSettingEvents) UpdateFilterApplyButtons();
            };
            gameCard.Controls.Add(chkGameAll);
            gameCard.Controls.Add(chkGameTcp);
            gameCard.Controls.Add(chkGameUdp);
            gameCard.Controls.Add(RegisterSecondary(new Label { Text = "TCP:", Location = new Point(12, 58), AutoSize = true }));
            txtTcp = new TextBox { Location = new Point(52, 57), Width = 96, Height = 20, Text = "1024-65535", BorderStyle = BorderStyle.None, AutoSize = false };
            txtTcp.TextChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(txtTcp);
            gameCard.Controls.Add(txtTcp);
            gameCard.Controls.Add(RegisterSecondary(new Label { Text = "UDP:", Location = new Point(164, 58), AutoSize = true }));
            txtUdp = new TextBox { Location = new Point(206, 57), Width = 96, Height = 20, Text = "1024-65535", BorderStyle = BorderStyle.None, AutoSize = false };
            txtUdp.TextChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(txtUdp);
            gameCard.Controls.Add(txtUdp);
            btnGameApply = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnGameApply.Location = new Point(314, 26);
            btnGameApply.Size = new Size(106, 26);
            btnGameApply.Enabled = false;
            btnGameApply.Click += delegate { ApplyGameFilter(); };
            gameCard.Controls.Add(btnGameApply);
            btnGameReset = RegisterButton(Theme.CreateButton("Сбросить"));
            btnGameReset.Location = new Point(314, 56);
            btnGameReset.Size = new Size(106, 26);
            btnGameReset.Click += delegate { ResetGameFilter(); };
            gameCard.Controls.Add(btnGameReset);
            gameCard.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette cur = Theme.Current;
                Graphics g = e.Graphics;
                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float rad = S(5);
                foreach (TextBox tb in new[] { txtTcp, txtUdp })
                {
                    if (tb == null || tb.IsDisposed) continue;
                    Rectangle box = tb.Bounds;
                    box.Inflate(S(5), S(2));
                    RectangleF rf = new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1f, box.Height - 1f);
                    using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(rad, Math.Min(rf.Width, rf.Height) / 2f)))
                    {
                        using (SolidBrush br = new SolidBrush(cur.BgInput))
                            g.FillPath(br, gp);
                        using (Pen pen = new Pen(Theme.SecondaryButtonBorder(cur), 1f))
                            g.DrawPath(pen, gp);
                    }
                }
                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;
            };
            gameCard.Resize += delegate
            {
                badgeGame.Location = new Point(lblGameTitle.Right + S(8), Math.Max(0, lblGameTitle.Top - S(1)));
                if (chkGameAll != null && chkGameTcp != null && chkGameUdp != null)
                {
                    int cy = S(28);
                    int ch = S(22);
                    chkGameAll.Bounds = new Rectangle(S(12), cy, S(94), ch);
                    chkGameTcp.Bounds = new Rectangle(chkGameAll.Right + S(10), cy, S(54), ch);
                    chkGameUdp.Bounds = new Rectangle(chkGameTcp.Right + S(10), cy, S(58), ch);
                }
                int minBtnX = Math.Max(S(314), txtUdp.Right + S(12));
                int btnX = Math.Max(minBtnX, gameCard.ClientSize.Width - btnGameApply.Width - S(14));
                btnGameApply.Location = new Point(btnX, S(26));
                btnGameReset.Location = new Point(btnX, S(56));
                gameCard.Invalidate();
            };

            Panel ipsetCard = RegisterCard(Theme.CreateCard(10));
            ipsetCard.Dock = DockStyle.Fill;
            ipsetCard.Margin = new Padding(0, 0, 0, 6);
            Label lblIpsetTitle = RegisterPrimary(new Label { Text = "IPSet-фильтр", Font = new Font("Segoe UI Semibold", 9.6f), Location = new Point(12, 6), AutoSize = true });
            ipsetCard.Controls.Add(lblIpsetTitle);
            HelpBadgeControl badgeIpset = new HelpBadgeControl(
                "IPSet-фильтр",
                "Управляет фильтрацией трафика по спискам IP-адресов:\n• loaded — обход применяется только к IP из списка ipset-all.txt;\n• none — фильтрация по IP отключена (работает только по доменам);\n• any — обход применяется ко всем IP-адресам.")
            {
                Location = new Point(140, 5)
            };
            ipsetCard.Controls.Add(badgeIpset);
            cmbIpset = new ThemedComboBox { Location = new Point(12, 27), Width = 230 };
            cmbIpset.Items.AddRange(new object[] { "loaded — только из списка", "none — не фильтровать", "any — фильтровать всё" });
            cmbIpset.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbIpset);
            ipsetCard.Controls.Add(cmbIpset);
            btnIpsetApply = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnIpsetApply.Location = new Point(252, 26);
            btnIpsetApply.Size = new Size(106, 26);
            btnIpsetApply.Enabled = false;
            btnIpsetApply.Click += delegate { ApplyIpset(); };
            ipsetCard.Controls.Add(btnIpsetApply);
            btnIpsetReset = RegisterButton(Theme.CreateButton("Сбросить"));
            btnIpsetReset.Location = new Point(252, 56);
            btnIpsetReset.Size = new Size(106, 26);
            btnIpsetReset.Click += delegate { ResetIpset(); };
            ipsetCard.Controls.Add(btnIpsetReset);
            btnIpsetUpdate = RegisterButton(Theme.CreateButton("Обновить IPSet с GitHub"));
            btnIpsetUpdate.Location = new Point(12, 56);
            btnIpsetUpdate.Size = new Size(200, 26);
            btnIpsetUpdate.Click += delegate { RunTask(Zapret.UpdateIpset, "Обновление IPSet"); };
            ipsetCard.Controls.Add(btnIpsetUpdate);
            ipsetCard.Resize += delegate
            {
                badgeIpset.Location = new Point(lblIpsetTitle.Right + S(8), Math.Max(0, lblIpsetTitle.Top - S(1)));
                int btnX = Math.Max(S(252), ipsetCard.ClientSize.Width - btnIpsetApply.Width - S(14));
                btnIpsetApply.Location = new Point(btnX, S(26));
                btnIpsetReset.Location = new Point(btnX, S(56));
                cmbIpset.Width = Math.Max(S(180), btnX - cmbIpset.Left - S(12));
            };

            Panel ytWsCard = RegisterCard(Theme.CreateCard(10));
            ytWsCard.Dock = DockStyle.Fill;
            ytWsCard.Margin = new Padding(0, 0, 0, 6);
            Label lblYtWsTitle = RegisterPrimary(new Label { Text = "YouTube WS", Font = new Font("Segoe UI Semibold", 9.6f), Location = new Point(12, 6), AutoSize = true });
            ytWsCard.Controls.Add(lblYtWsTitle);
            HelpBadgeControl badgeYtWs = new HelpBadgeControl(
                "YouTube WS (Window Size для googlevideo.com)",
                "Настройка обхода замедления и блокировки видеопотока YouTube (googlevideo.com) в zapret-discord-youtube 2.0+:\n\n" +
                "• 1. disabled — функция отключена (если YouTube работает стандартно или мешает другому обходу).\n" +
                "• 2. ws-fake — отправляет fake-пакет с нулевым blob и режет TLS ClientHello (multidisorder: pos=1,midsld).\n" +
                "• 3. ws-disorder — режим по умолчанию: уменьшение TCP-окна (wssize=1) + multidisorder (pos=1,midsld-1).\n" +
                "• 4. ws-disorder2 — альтернативное разбиение ClientHello (pos=1,sld+2,midsld+2,endhost-3) без fake.\n\n" +
                "Если видео на YouTube не грузятся на одном режиме — переключите режим, нажмите «Применить» и перезапустите обход.")
            {
                Location = new Point(120, 5)
            };
            ytWsCard.Controls.Add(badgeYtWs);
            cmbYoutubeWs = new ThemedComboBox { Location = new Point(12, 27), Width = 230 };
            cmbYoutubeWs.Items.AddRange(new object[]
            {
                "1. disabled — отключён",
                "2. ws-fake — фейки + multidisorder",
                "3. ws-disorder — по умолчанию",
                "4. ws-disorder2 — альтернативный"
            });
            cmbYoutubeWs.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbYoutubeWs);
            ytWsCard.Controls.Add(cmbYoutubeWs);
            lblYoutubeWsStatus = RegisterSecondary(new Label
            {
                Text = "Текущий режим: [ws-disorder]",
                Location = new Point(12, 59),
                Size = new Size(240, 18),
                Font = new Font("Segoe UI", 8.4f)
            });
            ytWsCard.Controls.Add(lblYoutubeWsStatus);
            btnYoutubeWsApply = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnYoutubeWsApply.Location = new Point(252, 26);
            btnYoutubeWsApply.Size = new Size(106, 26);
            btnYoutubeWsApply.Enabled = false;
            btnYoutubeWsApply.Click += delegate { ApplyYoutubeWs(); };
            ytWsCard.Controls.Add(btnYoutubeWsApply);
            btnYoutubeWsReset = RegisterButton(Theme.CreateButton("Сбросить"));
            btnYoutubeWsReset.Location = new Point(252, 56);
            btnYoutubeWsReset.Size = new Size(106, 26);
            btnYoutubeWsReset.Click += delegate { ResetYoutubeWs(); };
            ytWsCard.Controls.Add(btnYoutubeWsReset);
            ytWsCard.Resize += delegate
            {
                badgeYtWs.Location = new Point(lblYtWsTitle.Right + S(8), Math.Max(0, lblYtWsTitle.Top - S(1)));
                int btnX = Math.Max(S(252), ytWsCard.ClientSize.Width - btnYoutubeWsApply.Width - S(14));
                btnYoutubeWsApply.Location = new Point(btnX, S(26));
                btnYoutubeWsReset.Location = new Point(btnX, S(56));
                int cw = Math.Max(S(180), btnX - cmbYoutubeWs.Left - S(12));
                cmbYoutubeWs.Width = cw;
                lblYoutubeWsStatus.Width = cw;
            };

            Panel dnsCard = RegisterCard(Theme.CreateCard(10));
            dnsCard.Dock = DockStyle.Fill;
            dnsCard.Margin = new Padding(0);
            dnsCard.MinimumSize = new Size(0, 90);
            Label lblDnsTitle = RegisterPrimary(new Label { Text = "DNS-сервер", Font = new Font("Segoe UI Semibold", 9.6f), Location = new Point(12, 6), AutoSize = true });
            dnsCard.Controls.Add(lblDnsTitle);
            HelpBadgeControl badgeDns = new HelpBadgeControl(
                "DNS-сервер",
                "Переключает DNS-сервер активного сетевого адаптера Windows (Ethernet / Wi-Fi) и очищает кэш DNS.\n\nПомогает, если провайдер блокирует разрешение доменов (ошибка «Этот хост неизвестен»). Выберите провайдера и нажмите «Применить», а «Сбросить» вернёт режим «Авто (DHCP)».")
            {
                Location = new Point(120, 5)
            };
            dnsCard.Controls.Add(badgeDns);
            cmbDnsPreset = new ThemedComboBox { Location = new Point(12, 27), Width = 230 };
            foreach (DnsPreset pr in DnsManager.Presets)
                cmbDnsPreset.Items.Add(pr.IsAuto ? pr.Name : (pr.Name + " (" + pr.Primary + ")"));
            if (cmbDnsPreset.Items.Count > 0) cmbDnsPreset.SelectedIndex = 0;
            cmbDnsPreset.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbDnsPreset);
            dnsCard.Controls.Add(cmbDnsPreset);
            lblDnsStatus = RegisterSecondary(new Label
            {
                Text = "Текущий DNS: …",
                Location = new Point(12, 59),
                Size = new Size(240, 18),
                Font = new Font("Segoe UI", 8.4f),
                AutoEllipsis = true
            });
            dnsCard.Controls.Add(lblDnsStatus);
            btnDnsApply = RegisterButton(Theme.CreateButton("Применить", primary: true));
            btnDnsApply.Location = new Point(252, 26);
            btnDnsApply.Size = new Size(106, 26);
            btnDnsApply.Enabled = false;
            btnDnsApply.Click += delegate { ApplyDnsFromCard(); };
            dnsCard.Controls.Add(btnDnsApply);
            btnDnsReset = RegisterButton(Theme.CreateButton("Сбросить"));
            btnDnsReset.Location = new Point(252, 56);
            btnDnsReset.Size = new Size(106, 26);
            btnDnsReset.Click += delegate { ResetDnsFromCard(); };
            dnsCard.Controls.Add(btnDnsReset);
            dnsCard.Resize += delegate
            {
                badgeDns.Location = new Point(lblDnsTitle.Right + S(8), Math.Max(0, lblDnsTitle.Top - S(1)));
                int btnX = Math.Max(S(252), dnsCard.ClientSize.Width - btnDnsApply.Width - S(14));
                btnDnsApply.Location = new Point(btnX, S(26));
                btnDnsReset.Location = new Point(btnX, S(56));
                int cw = Math.Max(S(180), btnX - cmbDnsPreset.Left - S(12));
                cmbDnsPreset.Width = cw;
                lblDnsStatus.Width = cw;
            };

            rightCol.Controls.Add(fakeCard, 0, 0);
            rightCol.Controls.Add(gameCard, 0, 1);
            rightCol.Controls.Add(ipsetCard, 0, 2);
            rightCol.Controls.Add(ytWsCard, 0, 3);
            rightCol.Controls.Add(dnsCard, 0, 4);
            rightCol.ResumeLayout(false);

            grid.Controls.Add(stratCard, 0, 0);
            grid.Controls.Add(rightCol, 1, 0);
            grid.ResumeLayout(false);

            presetsStrip = RegisterCard(Theme.CreateCard(10));
            presetsStrip.Dock = DockStyle.Top;
            presetsStrip.Height = 38;

            pnlPresetTrigger = new PresetTriggerPanel
            {
                Location = new Point(6, 4),
                Size = new Size(560, 30),
                Cursor = Cursors.Hand,
                BackColor = Theme.Current.BgCard
            };
            pnlPresetTrigger.Paint += OnPaintPresetTrigger;
            pnlPresetTrigger.MouseEnter += delegate
            {
                presetTriggerHovered = true;
                pnlPresetTrigger.Invalidate();
                if (presetDropdown == null || presetDropdown.IsDisposed)
                {
                    BypassPreset shown = GetDisplayPreset();
                    if (shown != null) ShowPresetTooltip(pnlPresetTrigger, shown);
                }
            };
            pnlPresetTrigger.MouseLeave += delegate
            {
                presetTriggerHovered = false;
                pnlPresetTrigger.Invalidate();
                ClosePresetTooltip();
            };
            pnlPresetTrigger.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ClosePresetTooltip();
                TogglePresetDropdown();
            };

            btnPresetsWizard = RegisterButton(Theme.CreateButton("Мастер настройки"));
            btnPresetsWizard.Size = new Size(144, 26);
            btnPresetsWizard.Font = new Font("Segoe UI Semibold", 8.2f);
            btnPresetsWizard.Click += delegate
            {
                ClosePresetTooltip();
                ClosePresetDropdown(immediate: true);
                ShowOnboardingOverlay(autoRun: false);
            };

            presetsStrip.Controls.Add(pnlPresetTrigger);
            presetsStrip.Controls.Add(btnPresetsWizard);
            presetsStrip.Resize += delegate
            {
                int stripH = presetsStrip.ClientSize.Height;
                int wizW = S(144);
                int wizH = S(26);
                if (btnPresetsWizard != null && !btnPresetsWizard.IsDisposed)
                {
                    btnPresetsWizard.Size = new Size(wizW, wizH);
                    btnPresetsWizard.Location = new Point(
                        Math.Max(S(240), presetsStrip.ClientSize.Width - wizW - S(10)),
                        Math.Max(S(4), (stripH - wizH) / 2));
                }
                if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed && btnPresetsWizard != null)
                {
                    pnlPresetTrigger.Bounds = new Rectangle(
                        S(6),
                        S(4),
                        Math.Max(S(160), btnPresetsWizard.Left - S(14)),
                        Math.Max(S(24), stripH - S(8)));
                }
            };

            Panel spacerPresets = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Color.Transparent };

            page.Controls.Add(grid);
            page.Controls.Add(presetsStrip);
            page.Controls.Add(spacerPresets);
            page.Controls.Add(heroCard);
            page.ResumeLayout(false);
            return page;
        }

        sealed class PresetTriggerPanel : Panel
        {
            public PresetTriggerPanel()
            {
                DoubleBuffered = true;
                TabStop = false;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }

        BypassPreset GetDisplayPreset()
        {
            if (cachedPresets.Count == 0) return null;
            string activeId = PresetManager.GetActivePresetId();
            if (!string.IsNullOrEmpty(activeId))
            {
                foreach (BypassPreset p in cachedPresets)
                {
                    if (string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase))
                        return p;
                }
            }
            return cachedPresets[0];
        }

        void OnPaintPresetTrigger(object sender, PaintEventArgs e)
        {
            if (pnlPresetTrigger == null || pnlPresetTrigger.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(p.BgCard);

            int w = pnlPresetTrigger.ClientSize.Width;
            int h = pnlPresetTrigger.ClientSize.Height;
            if (w <= 20 || h <= 12) return;

            bool isOpen = presetDropdown != null && !presetDropdown.IsDisposed;
            Color bg = isOpen ? p.BgSelected : (presetTriggerHovered ? p.BgHover : p.BgInput);
            Color bd = isOpen || presetTriggerHovered ? p.Accent : p.Border;

            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            RectangleF box = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            float rad = Math.Min(S(6), Math.Min(box.Width, box.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(box, rad))
            {
                using (SolidBrush br = new SolidBrush(bg))
                    g.FillPath(br, gp);
                using (Pen pen = new Pen(bd, 1f))
                    g.DrawPath(pen, gp);
            }
            g.PixelOffsetMode = prevOffset;

            BypassPreset shown = GetDisplayPreset();
            string activeId = PresetManager.GetActivePresetId();
            bool hasActive = shown != null && !string.IsNullOrEmpty(activeId)
                && string.Equals(shown.Id, activeId, StringComparison.OrdinalIgnoreCase);

            int dotSz = Math.Max(5, S(7));
            int dotY = (h - dotSz) / 2;
            Color dotCol = shown == null ? p.TextMuted : (shown.Verified ? p.Success : p.Warning);
            using (SolidBrush dbr = new SolidBrush(dotCol))
                g.FillEllipse(dbr, S(10), dotY, dotSz, dotSz);

            int leftX = S(24);
            string titleText = cachedPresets.Count > 0
                ? ("Пресеты (" + cachedPresets.Count + ")")
                : "Готовые пресеты";

            using (Font fTitle = new Font("Segoe UI Semibold", 8.8f))
            using (Font fBody = new Font("Segoe UI", 8.4f))
            using (Font fBold = new Font("Segoe UI Semibold", 8.5f))
            using (Font fMini = new Font("Segoe UI Semibold", 7.6f))
            {
                Size tSz = TextRenderer.MeasureText(g, titleText, fTitle, new Size(w, h), TextFormatFlags.NoPadding);
                int tW = Math.Min(tSz.Width + S(4), S(140));
                TextRenderer.DrawText(g, titleText, fTitle,
                    new Rectangle(leftX, 0, tW, h), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                leftX += tW + S(10);

                string chev = isOpen ? "▴" : "▾";
                int chevW = S(22);
                Rectangle chevRect = new Rectangle(w - chevW - S(6), 0, chevW, h);
                TextRenderer.DrawText(g, chev, fBold, chevRect,
                    isOpen || presetTriggerHovered ? p.Accent : p.TextSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                int rightEdge = chevRect.Left - S(4);

                if (shown == null)
                {
                    int emptyW = Math.Max(S(40), rightEdge - leftX);
                    TextRenderer.DrawText(g, "Запустите мастер настройки для автоподбора рабочих связок", fBody,
                        new Rectangle(leftX, 0, emptyW, h), p.TextSecondary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    return;
                }

                long shownPing = shown.VoiceOk && shown.VoicePingMs >= 0 ? shown.VoicePingMs : shown.AvgPingMs;
                string pingTxt = shownPing >= 0 ? (shownPing + " мс") : "—";
                Color pingCol = shownPing >= 0
                    ? (shownPing <= 80 ? p.Success : (shownPing <= 180 ? p.Accent : p.Warning))
                    : p.TextMuted;
                int pingW = S(46);
                Rectangle pingRect = new Rectangle(rightEdge - pingW, 0, pingW, h);
                TextRenderer.DrawText(g, pingTxt, fMini, pingRect, pingCol,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                rightEdge = pingRect.Left - S(6);

                if (rightEdge - leftX > S(180))
                {
                    rightEdge = DrawStripBadge(g, fMini, shown.YouTubeOk ? "YT OK" : "YT —", shown.YouTubeOk ? p.Success : p.Danger, rightEdge, h);
                    string vTxt = shown.VoiceTested ? (shown.VoiceOk ? "Голос OK" : "Голос —") : "Голос ?";
                    Color vCol = shown.VoiceTested ? (shown.VoiceOk ? p.Success : p.Danger) : p.TextMuted;
                    rightEdge = DrawStripBadge(g, fMini, vTxt, vCol, rightEdge - S(4), h);
                    rightEdge = DrawStripBadge(g, fMini, shown.DiscordOk ? "DC OK" : "DC —", shown.DiscordOk ? p.Success : p.Danger, rightEdge - S(4), h);
                    rightEdge -= S(8);
                }

                int stratW = Math.Max(S(60), rightEdge - leftX);
                string stratLabel = (hasActive ? "✓ " : "Лучший: ") + (shown.Name ?? shown.Strategy);
                TextRenderer.DrawText(g, stratLabel, fBold,
                    new Rectangle(leftX, 0, stratW, h), hasActive ? p.Success : p.Accent,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        int DrawStripBadge(Graphics g, Font font, string text, Color color, int rightEdge, int stripHeight)
        {
            Size sz = TextRenderer.MeasureText(g, text, font, new Size(S(110), stripHeight), TextFormatFlags.NoPadding);
            int w = sz.Width + S(8);
            int bh = Math.Min(stripHeight - S(8), S(17));
            int y = (stripHeight - bh) / 2;
            int x = rightEdge - w;
            Rectangle r = new Rectangle(x, y, w, bh);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(24, color)))
            using (Pen pen = new Pen(Color.FromArgb(90, color), 1f))
            {
                g.FillRectangle(bg, r);
                g.DrawRectangle(pen, r);
            }
            TextRenderer.DrawText(g, text, font, r, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return x;
        }

        void ClosePresetTooltip()
        {
            if (presetTooltipPopup != null)
            {
                try { presetTooltipPopup.Close(); presetTooltipPopup.Dispose(); } catch { }
                presetTooltipPopup = null;
            }
        }

        void ShowPresetTooltip(Control anchor, BypassPreset preset)
        {
            if (preset == null || anchor == null || anchor.IsDisposed || !anchor.IsHandleCreated)
                return;
            if (presetTooltipPopup != null && !presetTooltipPopup.IsDisposed)
                return;

            presetTooltipPopup = new HelpTooltipPopup("Пресет: " + (preset.Name ?? preset.Strategy), preset.FullTooltipBody());

            int gap = S(6);
            int margin = S(8);
            Point pt = anchor.PointToScreen(new Point(0, anchor.Height + gap));
            Rectangle wa = Screen.FromControl(anchor).WorkingArea;
            int x = Math.Max(wa.Left + margin, Math.Min(pt.X, wa.Right - presetTooltipPopup.Width - margin));
            int y = pt.Y;
            if (y + presetTooltipPopup.Height > wa.Bottom - margin)
                y = anchor.PointToScreen(Point.Empty).Y - presetTooltipPopup.Height - gap;
            if (y < wa.Top + margin)
                y = wa.Top + margin;

            presetTooltipPopup.ShowNoActivateAt(new Point(x, y));
        }

        void ClosePresetDropdown(bool immediate)
        {
            if (presetDropdown == null || presetDropdown.IsDisposed) return;
            if (immediate) presetDropdown.CloseImmediate();
            else presetDropdown.BeginClose();
        }

        void TogglePresetDropdown()
        {
            if (presetDropdown != null && !presetDropdown.IsDisposed)
            {
                ClosePresetDropdown(immediate: false);
                return;
            }

            long elapsedMs = (DateTime.UtcNow.Ticks - presetDropdownClosedAt) / TimeSpan.TicksPerMillisecond;
            if (elapsedMs >= 0 && elapsedMs < 180)
                return;

            ClosePresetTooltip();
            CloseBypassStrategyPopup();
            CloseUpdateDropdown(immediate: true);

            List<BypassPreset> list = PresetManager.GetAll();
            cachedPresets.Clear();
            cachedPresets.AddRange(list);

            string activeStrategy = "";
            BypassPreset active = GetDisplayPreset();
            string activeId = PresetManager.GetActivePresetId();
            if (active != null && !string.IsNullOrEmpty(activeId)
                && string.Equals(active.Id, activeId, StringComparison.OrdinalIgnoreCase))
            {
                activeStrategy = active.Strategy ?? "";
            }

            presetDropdown = new PresetDropdownPopup(
                list,
                activeStrategy,
                chosen => ApplyBypassPresetFromChip(chosen),
                deleted =>
                {
                    if (deleted != null) PresetManager.Remove(deleted.Id);
                    RefreshPresetsStrip();
                },
                () => ShowOnboardingOverlay(autoRun: false),
                () =>
                {
                    presetDropdownClosedAt = DateTime.UtcNow.Ticks;
                    presetDropdown = null;
                    if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed)
                        pnlPresetTrigger.Invalidate();
                });

            if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed && pnlPresetTrigger.IsHandleCreated)
            {
                Point screenPt = pnlPresetTrigger.PointToScreen(new Point(0, pnlPresetTrigger.Height + S(4)));
                presetDropdown.ShowAnimatedAt(this, screenPt);
                pnlPresetTrigger.Invalidate();
            }
        }

        void ApplyBypassPresetFromChip(BypassPreset preset)
        {
            if (preset == null || busy) return;
            ClosePresetTooltip();
            ClosePresetDropdown(immediate: true);
            busy = true;
            SetStatusText("Применение пресета: " + preset.Strategy + "…");
            Task.Run(delegate
            {
                string msg = "";
                bool ok = false;
                try { ok = PresetManager.ApplyPreset(preset, out msg); }
                catch (Exception ex) { msg = "Ошибка применения пресета: " + ex.Message; }

                BeginUi(delegate
                {
                    busy = false;
                    LoadAllUiState();
                    RefreshStatus();
                    SetStatusText(ok ? ("Пресет активен: " + preset.Strategy) : "Ошибка запуска пресета");
                    Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                    if (ok) StartProbe();
                });
            });
        }

        void RefreshPresetsStrip()
        {
            if (presetsStrip == null || presetsStrip.IsDisposed)
                return;

            ClosePresetTooltip();
            ThemePalette p = Theme.Current;
            presetsStrip.BackColor = p.BgCard;
            presetsStrip.Height = S(38);

            cachedPresets.Clear();
            cachedPresets.AddRange(PresetManager.GetAll());

            if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed)
            {
                pnlPresetTrigger.BackColor = p.BgCard;
                pnlPresetTrigger.Invalidate();
            }
        }

        const int StratColDcW = 28;
        const int StratColVoiceW = 42;
        const int StratColYtW = 28;
        const int StratColPingW = 48;
        const int StratColStabW = 42;
        const int StratColPadRight = 6;

        static void ComputeStratColX(
            int rightEdge, int wDc, int wVoice, int wYt, int wPing, int wStab,
            out int xDc, out int xVoice, out int xYt, out int xPing, out int xStab)
        {
            xStab = rightEdge - wStab;
            xPing = xStab - wPing;
            xYt = xPing - wYt;
            xVoice = xYt - wVoice;
            xDc = xVoice - wDc;
        }

        void OnPaintStrategyColsHeader(object sender, PaintEventArgs e)
        {
            if (pnlStratCols == null || pnlStratCols.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            int w = pnlStratCols.Width;
            int h = pnlStratCols.Height;
            if (w <= 2 || h <= 2) return;

            using (SolidBrush bg = new SolidBrush(p.BgSidebar))
                g.FillRectangle(bg, 0, 0, w, h);
            using (Pen borderPen = new Pen(p.Border))
                g.DrawLine(borderPen, 0, h - 1, w - 1, h - 1);

            int contentW = (listStrategies != null && !listStrategies.IsDisposed && listStrategies.ClientSize.Width > 0)
                ? listStrategies.ClientSize.Width
                : w;
            int borderOffset = (listStrategies != null && listStrategies.IsHandleCreated) ? 1 : 0;
            int wDc = S(StratColDcW);
            int wVoice = S(StratColVoiceW);
            int wYt = S(StratColYtW);
            int wPing = S(StratColPingW);
            int wStab = S(StratColStabW);
            int rightEdge = Math.Max(S(200), contentW - S(StratColPadRight) + borderOffset);
            int xDc, xVoice, xYt, xPing, xStab;
            ComputeStratColX(rightEdge, wDc, wVoice, wYt, wPing, wStab, out xDc, out xVoice, out xYt, out xPing, out xStab);

            using (Font hf = new Font("Segoe UI Semibold", 8.0f))
            {
                int nameX = S(22);
                int nameW = Math.Max(S(40), xDc - nameX - S(2));
                TextRenderer.DrawText(g, "Конфиг", hf, new Rectangle(nameX, 0, nameW, h - 1), p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, "DS", hf, new Rectangle(xDc, 0, wDc, h - 1), p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "Голос", hf, new Rectangle(xVoice, 0, wVoice, h - 1), p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "YT", hf, new Rectangle(xYt, 0, wYt, h - 1), p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "Пинг", hf, new Rectangle(xPing, 0, wPing, h - 1), p.TextMuted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "Стаб.", hf, new Rectangle(xStab, 0, wStab, h - 1), p.TextMuted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }

        void OnDrawStrategyListItem(object sender, DrawItemEventArgs e)
        {
            if (listStrategies == null || e.Index < 0 || e.Index >= listStrategies.Items.Count || e.Bounds.Width <= 0)
                return;

            string name = listStrategies.Items[e.Index] as string ?? "";
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool hovered = !selected && e.Index == hoveredStrategyIdx;

            Color bg = selected ? p.BgSelected : (hovered ? p.BgHover : p.BgInput);
            using (SolidBrush br = new SolidBrush(bg))
                g.FillRectangle(br, e.Bounds);

            if (selected)
            {
                using (SolidBrush acc = new SolidBrush(p.Accent))
                    g.FillRectangle(acc, e.Bounds.Left, e.Bounds.Top, S(3), e.Bounds.Height);
            }

            StrategyStatEntry st = StrategyStats.Get(name);
            bool hasData = st != null && st.HasData;

            int dotSz = S(7);
            int dotX = e.Bounds.Left + S(9);
            int dotY = e.Bounds.Top + (e.Bounds.Height - dotSz) / 2;
            SmoothingMode prevSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!hasData)
            {
                using (Pen pen = new Pen(p.TextMuted, 1.3f))
                    g.DrawEllipse(pen, dotX, dotY, dotSz, dotSz);
            }
            else
            {
                using (SolidBrush dotBr = new SolidBrush(StrategyTierColor(st.PriorityTier, st.VoiceTested)))
                    g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
            }
            g.SmoothingMode = prevSmooth;

            int wDc = S(StratColDcW);
            int wVoice = S(StratColVoiceW);
            int wYt = S(StratColYtW);
            int wPing = S(StratColPingW);
            int wStab = S(StratColStabW);
            int rightEdge = e.Bounds.Right - S(StratColPadRight);
            int xDc, xVoice, xYt, xPing, xStab;
            ComputeStratColX(rightEdge, wDc, wVoice, wYt, wPing, wStab, out xDc, out xVoice, out xYt, out xPing, out xStab);

            int nameX = e.Bounds.Left + S(22);
            int unprovW = S(92);
            int nameRight = hasData ? xDc : (rightEdge - unprovW);
            int nameW = Math.Max(S(40), nameRight - nameX - S(4));
            Rectangle nameRect = new Rectangle(nameX, e.Bounds.Top, nameW, e.Bounds.Height);
            Color nameCol = hasData ? p.TextPrimary : p.TextSecondary;
            using (Font nf = new Font("Segoe UI", 9.0f, selected ? FontStyle.Bold : FontStyle.Regular))
            {
                TextRenderer.DrawText(g, name, nf, nameRect, nameCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            if (hasData)
            {
                using (Font mf = new Font("Segoe UI Semibold", 8.2f))
                using (Font rf = new Font("Segoe UI", 8.2f))
                {
                    int stDot = S(8);
                    float dcX = xDc + (wDc - stDot) / 2f;
                    float ytX = xYt + (wYt - stDot) / 2f;
                    float stY = e.Bounds.Top + (e.Bounds.Height - stDot) / 2f;

                    SmoothingMode prevStSmooth = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Color dcCol = st.DiscordWorking ? p.Success : p.Danger;
                    using (SolidBrush dcBr = new SolidBrush(dcCol))
                        g.FillEllipse(dcBr, dcX, stY, stDot, stDot);

                    Color ytCol = st.YouTubeWorking ? p.Success : p.Danger;
                    using (SolidBrush ytBr = new SolidBrush(ytCol))
                        g.FillEllipse(ytBr, ytX, stY, stDot, stDot);
                    g.SmoothingMode = prevStSmooth;

                    Color voiceCol;
                    if (st.VoicePerfect) voiceCol = p.Success;
                    else if (st.VoiceWorking) voiceCol = p.Warning;
                    else if (st.VoiceTested && !st.VoiceWorking) voiceCol = p.Danger;
                    else if (st.VoiceUsedFallback && st.VoiceUdpSent > 0) voiceCol = st.VoiceUdpReplies > 0 ? p.Success : p.Danger;
                    else voiceCol = p.TextMuted;

                    TextRenderer.DrawText(g, st.FormatVoice(), mf,
                        new Rectangle(xVoice, e.Bounds.Top, wVoice, e.Bounds.Height), voiceCol,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                    string pingTxt = st.AvgPingMs >= 0 ? (st.AvgPingMs + " мс") : "—";
                    TextRenderer.DrawText(g, pingTxt, rf,
                        new Rectangle(xPing, e.Bounds.Top, wPing, e.Bounds.Height), p.TextSecondary,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                    Color stabCol;
                    if (st.StabilityPct < 0) stabCol = p.TextMuted;
                    else if (st.StabilityPct >= 67) stabCol = p.Success;
                    else if (st.StabilityPct >= 50) stabCol = p.Warning;
                    else stabCol = p.Danger;

                    string stabTxt = st.StabilityPct >= 0 ? (st.StabilityPct + "%") : "—";
                    TextRenderer.DrawText(g, stabTxt, mf,
                        new Rectangle(xStab, e.Bounds.Top, wStab, e.Bounds.Height), stabCol,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            }
            else
            {
                using (Font uf = new Font("Segoe UI", 8.0f))
                {
                    int unw = S(90);
                    TextRenderer.DrawText(g, "не проверен", uf,
                        new Rectangle(rightEdge - unw, e.Bounds.Top, unw, e.Bounds.Height), p.TextMuted,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            }
        }

        void ClearStrategyListHover()
        {
            int prev = hoveredStrategyIdx;
            if (prev < 0) return;
            hoveredStrategyIdx = -1;
            if (listStrategies != null && !listStrategies.IsDisposed && prev < listStrategies.Items.Count)
            {
                try { listStrategies.Invalidate(listStrategies.GetItemRectangle(prev)); } catch { }
            }
        }

        void CloseBypassStrategyPopup()
        {
            bypassStrategyPopupKey = null;
            if (bypassStrategyPopup != null)
            {
                try { bypassStrategyPopup.Close(); bypassStrategyPopup.Dispose(); } catch { }
                bypassStrategyPopup = null;
            }
        }

        void OnStrategyListMouseMove(object sender, MouseEventArgs e)
        {
            if (listStrategies == null || listStrategies.IsDisposed) return;
            int idx = listStrategies.IndexFromPoint(e.Location);
            if (idx < 0 || idx >= listStrategies.Items.Count)
            {
                ClearStrategyListHover();
                CloseBypassStrategyPopup();
                return;
            }

            Rectangle rowRect;
            try { rowRect = listStrategies.GetItemRectangle(idx); }
            catch
            {
                ClearStrategyListHover();
                CloseBypassStrategyPopup();
                return;
            }
            if (!rowRect.Contains(e.Location))
            {
                ClearStrategyListHover();
                CloseBypassStrategyPopup();
                return;
            }

            if (idx != hoveredStrategyIdx)
            {
                int prev = hoveredStrategyIdx;
                hoveredStrategyIdx = idx;
                if (prev >= 0 && prev < listStrategies.Items.Count)
                {
                    try { listStrategies.Invalidate(listStrategies.GetItemRectangle(prev)); } catch { }
                }
                listStrategies.Invalidate(rowRect);
            }

            string name = listStrategies.Items[idx] as string;
            if (string.IsNullOrEmpty(name))
            {
                CloseBypassStrategyPopup();
                return;
            }

            StrategyStatEntry st = StrategyStats.Get(name);
            string key = name + "|" + (st != null ? (st.TestedAt.Ticks + "|" + st.StabilityPct + "|" + st.VoiceUdpReplies + "|" + st.TotalOk) : "untested");
            if (bypassStrategyPopupKey == key && bypassStrategyPopup != null && !bypassStrategyPopup.IsDisposed)
                return;

            CloseBypassStrategyPopup();
            bypassStrategyPopupKey = key;

            StringBuilder sb = new StringBuilder();
            if (st != null && st.HasData)
            {
                sb.Append("• Discord: ").Append(st.DiscordWorking ? "OK" : "нет")
                  .Append(" (").Append(st.DiscordOk).Append('/').Append(st.DiscordTotal).Append(")\n");

                if (st.VoiceTested)
                {
                    sb.Append("• Голос UDP: ").Append(st.FormatVoice());
                    if (st.VoiceUdpMs >= 0) sb.Append(" (").Append(st.VoiceUdpMs).Append(" мс)");
                    sb.Append('\n');
                }
                else
                {
                    sb.Append("• Голос UDP: ").Append(st.FormatVoice()).Append('\n');
                }

                if (st.MediaWsTested)
                    sb.Append("• Media WS: ").Append(st.MediaWsOk ? "OK" : "сбой").Append('\n');

                sb.Append("• YouTube: ").Append(st.YouTubeWorking ? "OK" : "нет")
                  .Append(" (").Append(st.YouTubeOk).Append('/').Append(st.YouTubeTotal).Append(')');
                if (st.YouTubeVideoTested)
                    sb.Append(st.YouTubeVideoOk ? " — видео OK" : " — видео недоступно");
                sb.Append('\n');

                sb.Append("• Средний пинг: ").Append(st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—").Append('\n');
                sb.Append("• Стабильность: ").Append(st.FormatStability()).Append('\n');
                sb.Append("• Проверено: ").Append(st.TestedAt.ToString("dd.MM HH:mm"));

                List<ProbeResult> details = null;
                lock (compareRowDetails)
                {
                    compareRowDetails.TryGetValue(name, out details);
                }
                if (details != null && details.Count > 0)
                {
                    sb.Append("\n\nСерверы:");
                    foreach (ProbeResult r in details)
                    {
                        if (r == null || r.Target == null) continue;
                        bool good = ProbeReachable(r);
                        long ms = EffectivePingMs(r);
                        sb.Append("\n• ").Append(FriendlyProbeName(r.Target)).Append(" — ");
                        if (good)
                            sb.Append(ms >= 0 ? (ms + " мс") : "OK");
                        else
                            sb.Append(string.IsNullOrWhiteSpace(r.Detail) ? "нет ответа" : r.Detail);
                    }
                }
            }
            else
            {
                sb.Append("Стратегия ещё не проверялась.\nНажмите «Автоподбор» или «Протестировать стратегии» на вкладке «Тестирование».");
            }

            bypassStrategyPopup = new HelpTooltipPopup(name, sb.ToString());

            Point pt = listStrategies.PointToScreen(new Point(rowRect.Right + 6, rowRect.Top));
            Rectangle wa = Screen.FromControl(listStrategies).WorkingArea;
            int x = pt.X;
            int y = pt.Y;
            if (x + bypassStrategyPopup.Width > wa.Right - 8)
                x = Math.Max(wa.Left + 8, Math.Min(listStrategies.PointToScreen(new Point(rowRect.Left + 12, rowRect.Top)).X, wa.Right - bypassStrategyPopup.Width - 8));
            if (y + bypassStrategyPopup.Height > wa.Bottom - 8)
                y = Math.Max(wa.Top + 8, wa.Bottom - bypassStrategyPopup.Height - 8);
            if (y < wa.Top + 8) y = wa.Top + 8;

            bypassStrategyPopup.ShowNoActivateAt(new Point(x, y));
        }

        void RefreshStrategies()
        {
            string prev = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
            List<string> sorted = StrategyStats.SortStrategies(Zapret.Strategies());
            hoveredStrategyIdx = -1;
            listStrategies.BeginUpdate();
            listStrategies.Items.Clear();
            foreach (string s in sorted) listStrategies.Items.Add(s);
            listStrategies.EndUpdate();
            int idx = listStrategies.Items.IndexOf(prev);
            if (idx < 0 && listStrategies.Items.Count > 0) idx = 0;
            if (idx >= 0) listStrategies.SelectedIndex = idx;
            UpdateStrategyInfo();
            if (pnlStratCols != null) pnlStratCols.Invalidate();
        }

        void UpdateStrategyInfo()
        {
            if (lblStrategyPath == null || listStrategies == null) return;
            string s = listStrategies.SelectedItem as string;
            if (s == null)
            {
                lblStrategyPath.Text = "Стратегии не найдены";
                return;
            }
            int totalKey = KeyTargets().Count;
            StrategyStatEntry st = StrategyStats.Get(s);
            if (st != null && st.HasData)
            {
                int tot = st.YouTubeTotal + st.DiscordTotal;
                if (tot <= 0) tot = totalKey;
                lblStrategyPath.Text = string.Format(
                    "{0}.bat  •  DS: {1}  •  Голос: {2}  •  YT: {3}\nСерверов: {4}/{5}  •  Пинг: {6}  •  Стаб.: {7}  •  {8}",
                    s,
                    st.DiscordWorking ? "OK" : "нет",
                    st.FormatVoice(),
                    st.YouTubeWorking ? "OK" : "нет",
                    st.TotalOk,
                    tot,
                    st.AvgPingMs >= 0 ? (st.AvgPingMs + " мс") : "—",
                    st.FormatStability(),
                    st.TestedAt.ToString("dd.MM HH:mm"));
            }
            else
            {
                lblStrategyPath.Text = s + ".bat  •  ещё не проверялась\nЗапустите «Автоподбор» или «Тестирование» для оценки Discord, голоса и YouTube.";
            }
            listStrategies.Invalidate();
            if (pnlStratCols != null) pnlStratCols.Invalidate();
        }

        void StartParameterTuning()
        {
            if (busy || compareCts != null) return;
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            string strategy = listStrategies.SelectedItem as string;
            if (string.IsNullOrEmpty(strategy))
            {
                Warn("Выберите стратегию в списке слева.");
                return;
            }

            if (Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated())
            {
                Log.Write("Основной обход запущен без изоляции тестовых портов — для точного результата перезапустите обход.", LogKind.Warn);
                Notify("Основной обход запущен по старым правилам и может влиять на тест — нажмите «Перезапустить» на вкладке «Обход».", ToastKind.Warning);
            }

            using (ParamTuningDialog dlg = new ParamTuningDialog(strategy, NetworkProbe.AllTargets()))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    LoadAllUiState();
                    bool wasRunning = Zapret.IsWinwsRunning();
                    if (wasRunning)
                    {
                        RunTask(Zapret.Restart, "Перезапуск с подобранными параметрами");
                    }
                    else
                    {
                        Notify("Параметры применены (IPSet: " + (dlg.BestIpset ?? "—") +
                            (string.IsNullOrEmpty(dlg.BestYoutubeWs) ? "" : ", YouTube WS: " + dlg.BestYoutubeWs) +
                            (string.IsNullOrEmpty(dlg.BestDiscordFake) ? "" : ", Discord UDP: " + dlg.BestDiscordFake) + ").",
                            ToastKind.Success);
                    }
                }
            }
        }

        void StartSelectedStrategy()
        {
            string strat = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
            if (string.IsNullOrEmpty(strat))
            {
                Warn("Выберите стратегию в списке.");
                return;
            }
            Settings.Set("LastStrategy", strat);
            Settings.SetBool("BypassDesired", true);
            RunTask(() => Zapret.StartBypass(strat), "Запуск " + strat);
        }

        string CurrentUiGameMode()
        {
            if (chkGameAll.Checked || (chkGameTcp.Checked && chkGameUdp.Checked)) return "all";
            if (chkGameTcp.Checked) return "tcp";
            if (chkGameUdp.Checked) return "udp";
            return "disabled";
        }

        void UpdateFilterApplyButtons()
        {
            bool hasVer = Zapret.HasActiveVersion;
            bool isV2 = hasVer && Zapret.IsV2;

            string curD = cmbFakeDiscord != null ? (cmbFakeDiscord.SelectedItem as string ?? "") : "";
            string curG = cmbFakeGame != null ? (cmbFakeGame.SelectedItem as string ?? "") : "";
            bool fakeDirty = hasVer && (cmbFakeDiscord.Items.Count > 0 || cmbFakeGame.Items.Count > 0)
                && (!string.Equals(curD, savedFakeDiscord, StringComparison.Ordinal)
                 || !string.Equals(curG, savedFakeGame, StringComparison.Ordinal));
            if (btnApplyFakes != null) btnApplyFakes.Enabled = fakeDirty;
            if (btnResetFakes != null) btnResetFakes.Enabled = hasVer && (cmbFakeDiscord.Items.Count > 0 || cmbFakeGame.Items.Count > 0);

            string curTcp = txtTcp != null ? txtTcp.Text.Replace(" ", "") : "";
            string curUdp = txtUdp != null ? txtUdp.Text.Replace(" ", "") : "";
            bool gameDirty = hasVer && (
                !string.Equals(CurrentUiGameMode(), savedGameMode, StringComparison.Ordinal)
                || !string.Equals(curTcp, savedGameTcp, StringComparison.Ordinal)
                || !string.Equals(curUdp, savedGameUdp, StringComparison.Ordinal));
            if (btnGameApply != null) btnGameApply.Enabled = gameDirty;
            if (btnGameReset != null) btnGameReset.Enabled = hasVer;

            int curIpset = cmbIpset != null ? cmbIpset.SelectedIndex : 1;
            bool ipsetDirty = hasVer && curIpset >= 0 && curIpset != savedIpsetIndex;
            if (btnIpsetApply != null) btnIpsetApply.Enabled = ipsetDirty;
            if (btnIpsetReset != null) btnIpsetReset.Enabled = hasVer;

            int curWs = cmbYoutubeWs != null ? cmbYoutubeWs.SelectedIndex : 2;
            bool wsDirty = isV2 && curWs >= 0 && curWs != savedYoutubeWsIndex;
            if (btnYoutubeWsApply != null) btnYoutubeWsApply.Enabled = wsDirty;
            if (btnYoutubeWsReset != null) btnYoutubeWsReset.Enabled = isV2;

            int curDns = cmbDnsPreset != null ? cmbDnsPreset.SelectedIndex : 0;
            bool dnsDirty = curDns >= 0 && curDns != savedDnsIndex;
            if (btnDnsApply != null) btnDnsApply.Enabled = dnsDirty;
            if (btnDnsReset != null) btnDnsReset.Enabled = true;
        }

        void ApplyDnsCardState(string summary, string detectedId)
        {
            int idx = 0;
            for (int i = 0; i < DnsManager.Presets.Length; i++)
            {
                if (string.Equals(DnsManager.Presets[i].Id, detectedId, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            savedDnsIndex = idx;
            bool prevSuppress = suppressSettingEvents;
            suppressSettingEvents = true;
            try
            {
                if (cmbDnsPreset != null && idx >= 0 && idx < cmbDnsPreset.Items.Count)
                    cmbDnsPreset.SelectedIndex = idx;
                if (lblDnsStatus != null)
                    lblDnsStatus.Text = "Сейчас: " + (summary ?? "…");
            }
            finally
            {
                suppressSettingEvents = prevSuppress;
            }
            UpdateFilterApplyButtons();
        }

        void RefreshDnsCardState(string preloadedSummary = null, string preloadedDetectedId = null)
        {
            int seq = Interlocked.Increment(ref dnsRefreshSeq);
            if (preloadedSummary != null)
            {
                ApplyDnsCardState(preloadedSummary, preloadedDetectedId ?? "auto");
                return;
            }

            Task.Run(delegate
            {
                string detectedId;
                string summary = DnsManager.GetCurrentDnsSummary(out detectedId);
                if (IsDisposed) return;
                BeginUi(delegate
                {
                    if (IsDisposed || seq != dnsRefreshSeq) return;
                    ApplyDnsCardState(summary, detectedId);
                });
            });
        }

        void ApplyDnsFromCard()
        {
            if (cmbDnsPreset == null || cmbDnsPreset.SelectedIndex < 0 || cmbDnsPreset.SelectedIndex >= DnsManager.Presets.Length)
                return;
            DnsPreset chosen = DnsManager.Presets[cmbDnsPreset.SelectedIndex];
            if (btnDnsApply != null) btnDnsApply.Enabled = false;
            if (btnDnsReset != null) btnDnsReset.Enabled = false;
            SetStatusText("Применение DNS: " + chosen.Name + "…");
            Task.Run(delegate
            {
                string msg;
                bool ok = DnsManager.ApplyPreset(chosen, out msg);
                BeginUi(delegate
                {
                    RefreshDnsCardState();
                    SetStatusText(ok ? "DNS обновлён" : "Ошибка настройки DNS");
                    if (ok) FlashApplySuccess(btnDnsApply);
                    Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                });
            });
        }

        void ResetDnsFromCard()
        {
            DnsPreset autoPreset = DnsManager.Presets[0];
            if (btnDnsApply != null) btnDnsApply.Enabled = false;
            if (btnDnsReset != null) btnDnsReset.Enabled = false;
            SetStatusText("Сброс DNS на Авто (DHCP)…");
            Task.Run(delegate
            {
                string msg;
                bool ok = DnsManager.ApplyPreset(autoPreset, out msg);
                BeginUi(delegate
                {
                    RefreshDnsCardState();
                    SetStatusText(ok ? "DNS сброшен на Авто" : "Ошибка сброса DNS");
                    Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                });
            });
        }

        void FlashApplySuccess(Button btn, string flashText = "✓ Применено", string revertText = "Применить")
        {
            if (btn == null || btn.IsDisposed) return;
            btn.Text = flashText;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1400 };
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (!btn.IsDisposed) btn.Text = revertText;
            };
            t.Start();
        }

        void ApplyFakes()
        {
            string d = cmbFakeDiscord.SelectedItem as string;
            string g = cmbFakeGame.SelectedItem as string;
            if (d == null || g == null) return;
            bool ok = Zapret.ApplyFakePair("ACTIVE_DISCORD_UDP.bin", d, "ACTIVE_GAME_UDP.bin", g);
            if (ok)
            {
                savedFakeDiscord = d;
                savedFakeGame = g;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnApplyFakes);
                Log.Write("Fake-файлы применены. Перезапустите обход.", LogKind.Info);
                Notify("Fake-пакеты применены. Перезапустите обход для вступления в силу.", ToastKind.Success);
            }
            else
            {
                Notify("Не удалось применить Fake-пакеты — прежние файлы сохранены.", ToastKind.Warning);
            }
        }

        void ResetFakes()
        {
            if (!Zapret.HasActiveVersion || cmbFakeDiscord.Items.Count == 0 || cmbFakeGame.Items.Count == 0) return;
            int idx = cmbFakeDiscord.Items.IndexOf("quic_initial_www_google_com");
            if (idx < 0) idx = 0;
            int gIdx = cmbFakeGame.Items.IndexOf("quic_initial_www_google_com");
            if (gIdx < 0) gIdx = 0;

            suppressSettingEvents = true;
            cmbFakeDiscord.SelectedIndex = idx;
            cmbFakeGame.SelectedIndex = gIdx;
            suppressSettingEvents = false;

            string d = cmbFakeDiscord.SelectedItem as string;
            string g = cmbFakeGame.SelectedItem as string;
            if (d != null && g != null && Zapret.ApplyFakePair("ACTIVE_DISCORD_UDP.bin", d, "ACTIVE_GAME_UDP.bin", g))
            {
                savedFakeDiscord = d;
                savedFakeGame = g;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnResetFakes, "✓ Сброшено", "Сбросить");
                Notify("Fake-пакеты сброшены на значения по умолчанию. Перезапустите обход.", ToastKind.Success);
            }
        }

        void ApplyGameFilter()
        {
            string tcp = Zapret.ValidateRange(txtTcp.Text);
            string udp = Zapret.ValidateRange(txtUdp.Text);
            if (chkGameTcp.Checked && tcp == null) { Warn("Неверный диапазон TCP."); return; }
            if (chkGameUdp.Checked && udp == null) { Warn("Неверный диапазон UDP."); return; }
            GameFilter g = Zapret.LoadGameFilter();
            g.Mode = CurrentUiGameMode();
            if (tcp != null) g.TcpRange = tcp;
            if (udp != null) g.UdpRange = udp;
            try
            {
                Zapret.SaveGameFilter(g);
                suppressSettingEvents = true;
                txtTcp.Text = g.TcpRange;
                txtUdp.Text = g.UdpRange;
                suppressSettingEvents = false;
                savedGameMode = g.Mode;
                savedGameTcp = g.TcpRange;
                savedGameUdp = g.UdpRange;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnGameApply);
                Log.Write("Игровой фильтр сохранён: " + g.Mode + ", TCP " + g.TcpRange + ", UDP " + g.UdpRange, LogKind.Ok);
                Notify("Игровой фильтр сохранён (" + g.Mode + ").", ToastKind.Success);
            }
            catch (Exception ex) { Log.Write("Ошибка сохранения: " + ex.Message, LogKind.Err); }
        }

        void ResetGameFilter()
        {
            if (!Zapret.HasActiveVersion) return;
            GameFilter g = new GameFilter { Mode = "disabled", TcpRange = "1024-65535", UdpRange = "1024-65535" };
            try
            {
                Zapret.SaveGameFilter(g);
                suppressSettingEvents = true;
                chkGameAll.Checked = false;
                chkGameTcp.Checked = false;
                chkGameUdp.Checked = false;
                txtTcp.Text = g.TcpRange;
                txtUdp.Text = g.UdpRange;
                suppressSettingEvents = false;

                savedGameMode = g.Mode;
                savedGameTcp = g.TcpRange;
                savedGameUdp = g.UdpRange;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnGameReset, "✓ Сброшено", "Сбросить");
                Log.Write("Игровой фильтр сброшен: disabled, TCP 1024-65535, UDP 1024-65535", LogKind.Ok);
                Notify("Игровой фильтр сброшен (disabled). Перезапустите обход.", ToastKind.Success);
            }
            catch (Exception ex) { Log.Write("Ошибка сброса: " + ex.Message, LogKind.Err); }
        }

        void ApplyIpset()
        {
            int idx = cmbIpset.SelectedIndex;
            string status = idx == 0 ? "loaded" : idx == 1 ? "none" : "any";
            if (Zapret.SetIpset(status))
            {
                savedIpsetIndex = idx;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnIpsetApply);
                Log.Write("Режим IPSet изменён. Перезапустите обход.", LogKind.Info);
                Notify("Режим IPSet («" + status + "») применён.", ToastKind.Success);
            }
        }

        void ResetIpset()
        {
            if (!Zapret.HasActiveVersion) return;
            suppressSettingEvents = true;
            cmbIpset.SelectedIndex = 1;
            suppressSettingEvents = false;
            if (Zapret.SetIpset("none"))
            {
                savedIpsetIndex = 1;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnIpsetReset, "✓ Сброшено", "Сбросить");
                Notify("IPSet-фильтр сброшен (none — не фильтровать). Перезапустите обход.", ToastKind.Success);
            }
        }

        void ApplyYoutubeWs()
        {
            if (!Zapret.IsV2) return;
            int idx = cmbYoutubeWs != null ? cmbYoutubeWs.SelectedIndex : 2;
            if (idx < 0 || idx >= Zapret.YoutubeWsModes.Length) idx = 2;
            string mode = Zapret.YoutubeWsModes[idx];
            if (Zapret.SaveYoutubeWsMode(mode))
            {
                savedYoutubeWsIndex = idx;
                if (lblYoutubeWsStatus != null)
                    lblYoutubeWsStatus.Text = "Текущий режим: [" + mode + "]";
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnYoutubeWsApply);
                Notify("Режим YouTube WS («" + mode + "») применён. Перезапустите обход.", ToastKind.Success);
            }
        }

        void ResetYoutubeWs()
        {
            if (!Zapret.IsV2) return;
            const string defMode = "ws-disorder";
            const int defIdx = 2;
            suppressSettingEvents = true;
            if (cmbYoutubeWs != null) cmbYoutubeWs.SelectedIndex = defIdx;
            suppressSettingEvents = false;
            if (Zapret.SaveYoutubeWsMode(defMode))
            {
                savedYoutubeWsIndex = defIdx;
                if (lblYoutubeWsStatus != null)
                    lblYoutubeWsStatus.Text = "Текущий режим: [" + defMode + "]";
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnYoutubeWsReset, "✓ Сброшено", "Сбросить");
                Notify("Режим YouTube WS сброшен (ws-disorder). Перезапустите обход.", ToastKind.Success);
            }
        }
    }
}
