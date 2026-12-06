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
        Panel BuildProbePage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel topBar = RegisterCard(Theme.CreateCard(10));
            topBar.Dock = DockStyle.Top;
            topBar.Height = 64;

            btnProbeRun = RegisterButton(Theme.CreateButton("Проверить сейчас", primary: true));
            btnProbeRun.Location = new Point(12, 14);
            btnProbeRun.Size = new Size(162, 34);
            btnProbeRun.Click += delegate { StartProbe(); };

            btnProbeCancel = RegisterButton(Theme.CreateButton("Отмена"));
            btnProbeCancel.Location = new Point(182, 14);
            btnProbeCancel.Size = new Size(92, 34);
            btnProbeCancel.Enabled = false;
            btnProbeCancel.Click += delegate { StopProbe(); };

            lblProbeSummary = RegisterPrimary(new Label
            {
                Text = "Готово к проверке",
                Font = new Font("Segoe UI Semibold", 9.5f),
                Location = new Point(286, 21),
                AutoSize = true
            });

            topBar.Controls.Add(btnProbeRun);
            topBar.Controls.Add(btnProbeCancel);
            topBar.Controls.Add(lblProbeSummary);

            Panel compareCard = RegisterCard(Theme.CreateCard(12));
            compareCard.Dock = DockStyle.Bottom;
            compareCard.Height = 224;

            btnCompareRun = RegisterButton(Theme.CreateButton("Протестировать стратегии", primary: true));
            btnCompareRun.Location = new Point(12, 10);
            btnCompareRun.Size = new Size(194, 32);
            btnCompareRun.Click += delegate { StartSmartAutoSelect(fromWizard: false); };

            btnCompareCancel = RegisterButton(Theme.CreateButton("Остановить"));
            btnCompareCancel.Location = new Point(212, 10);
            btnCompareCancel.Size = new Size(96, 32);
            btnCompareCancel.Enabled = false;
            btnCompareCancel.Click += delegate { if (compareCts != null) compareCts.Cancel(); };

            btnCompareApply = RegisterButton(Theme.CreateButton("Применить выбранную", primary: true));
            btnCompareApply.Location = new Point(314, 10);
            btnCompareApply.Size = new Size(164, 32);
            btnCompareApply.Enabled = false;
            btnCompareApply.Click += delegate { ApplySelectedBenchmarkedStrategy(); };

            btnCompareStability = RegisterButton(Theme.CreateButton("Стабильность"));
            btnCompareStability.Location = new Point(484, 10);
            btnCompareStability.Size = new Size(122, 32);
            btnCompareStability.Enabled = false;
            btnCompareStability.Click += delegate { StartSelectedStabilityTest(); };
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnCompareStability, "Проверить стабильность выбранной стратегии (6 раундов по всем серверам + WebSocket Discord)");

            cmbCompareVersion = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Size = new Size(188, 28),
                Font = new Font("Segoe UI", 9.2f),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            cmbCompareVersion.SelectedIndexChanged += OnCompareVersionChanged;
            inputControls.Add(cmbCompareVersion);

            lvStrategies = new ListView
            {
                Location = new Point(12, 52),
                Size = new Size(760, 158),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                BorderStyle = BorderStyle.FixedSingle,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            lvStrategies.Columns.Add("#", 34);
            lvStrategies.Columns.Add("Стратегия", 196);
            lvStrategies.Columns.Add("Discord", 66);
            lvStrategies.Columns.Add("YouTube", 70);
            lvStrategies.Columns.Add("Задержка", 104);
            lvStrategies.Columns.Add("Стабильность", 122);
            lvStrategies.Columns.Add("Состояние", 146);
            lvStrategies.SelectedIndexChanged += delegate
            {
                bool hasSel = lvStrategies.SelectedItems.Count > 0 && !busy;
                btnCompareApply.Enabled = hasSel;
                if (btnCompareStability != null) btnCompareStability.Enabled = hasSel;
            };
            lvStrategies.DoubleClick += delegate { ApplySelectedBenchmarkedStrategy(); };
            lvStrategies.MouseMove += OnCompareListMouseMove;
            lvStrategies.MouseLeave += delegate { CloseCompareDetailPopup(); };
            Theme.ConfigureThemedListView(lvStrategies);
            inputControls.Add(lvStrategies);

            compareCard.Resize += delegate
            {
                cmbCompareVersion.Location = new Point(Math.Max(614, compareCard.ClientSize.Width - cmbCompareVersion.Width - 12), 12);
            };

            compareCard.Controls.Add(btnCompareRun);
            compareCard.Controls.Add(btnCompareCancel);
            compareCard.Controls.Add(btnCompareApply);
            compareCard.Controls.Add(btnCompareStability);
            compareCard.Controls.Add(cmbCompareVersion);
            compareCard.Controls.Add(lvStrategies);

            Panel probeWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 10), BackColor = Color.Transparent };
            lvProbe = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                ShowGroups = false,
                BorderStyle = BorderStyle.FixedSingle,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            lvProbe.Columns.Add("Сервис", 165);
            lvProbe.Columns.Add("Адрес", 225);
            lvProbe.Columns.Add("IP", 120);
            lvProbe.Columns.Add("Ping", 118);
            lvProbe.Columns.Add("Детали", 180);
            Theme.ConfigureThemedListView(lvProbe);
            lvProbe.MouseMove += OnProbeListMouseMove;
            lvProbe.MouseLeave += delegate { CloseProbeDetailPopup(); };
            inputControls.Add(lvProbe);
            probeWrap.Controls.Add(lvProbe);

            Panel sparkWrap = new Panel { Dock = DockStyle.Top, Height = 124, Padding = new Padding(0, 10, 0, 0), BackColor = Color.Transparent };
            sparkline = new PingSparklineControl { Dock = DockStyle.Fill };
            sparkWrap.Controls.Add(sparkline);

            page.Controls.Add(probeWrap);
            page.Controls.Add(compareCard);
            page.Controls.Add(sparkWrap);
            page.Controls.Add(topBar);
            return page;
        }

        void BuildProbeList(IList<ProbeTarget> targets = null)
        {
            if (targets == null) targets = NetworkProbe.AllTargets();
            lvProbe.BeginUpdate();
            lvProbe.Items.Clear();
            lvProbe.Groups.Clear();
            probeRowResults.Clear();
            string lastGroup = null;
            foreach (ProbeTarget t in targets)
            {
                if (!string.Equals(lastGroup, t.Group, StringComparison.Ordinal))
                {
                    lastGroup = t.Group;
                    ListViewItem hdr = new ListViewItem(new string[] { t.Group, "", "", "", "" });
                    hdr.Tag = "__group__";
                    lvProbe.Items.Add(hdr);
                }
                ListViewItem it = new ListViewItem(new string[] { t.Name, t.Address, "", "…", "" });
                it.Tag = t;
                lvProbe.Items.Add(it);
            }
            lvProbe.EndUpdate();
        }

        void StartProbe()
        {
            if (probeCts != null) return;
            List<ProbeTarget> targets = NetworkProbe.AllTargets();
            if (targets.Count == 0) return;

            BuildProbeList(targets);
            probeCts = new CancellationTokenSource();
            CancellationToken token = probeCts.Token;
            btnProbeRun.Enabled = false;
            btnProbeCancel.Enabled = true;
            lblProbeSummary.Text = "Проверка… 0 / " + targets.Count;
            lblProbeSummary.ForeColor = Theme.Current.TextPrimary;

            int total = targets.Count;
            int ok = 0, done = 0;

            Action<ProbeResult> report = delegate(ProbeResult r)
            {
                if (IsDisposed) return;
                BeginUi(delegate
                {
                    if (token.IsCancellationRequested) return;
                    ApplyProbeResult(r);
                    done++;
                    if (ProbeReachable(r)) ok++;
                    lblProbeSummary.Text = "Проверка… " + done + " / " + total + "  (доступно: " + ok + ")";
                });
            };

            Task.Run(async delegate
            {
                List<ProbeResult> all;
                try { all = await NetworkProbe.RunAsync(targets, report, token).ConfigureAwait(false); }
                catch { all = null; }
                BeginUi(delegate { EndProbe(all, total); });
            });
        }

        static long EffectivePingMs(ProbeResult r)
        {
            if (r == null) return -1;
            if (r.HttpOk && r.HttpMs > 0 && (!r.PingOk || r.PingMs <= 2))
                return r.HttpMs;
            if (r.PingOk && r.PingMs > 0)
                return r.PingMs;
            if (r.HttpOk && r.HttpMs >= 0)
                return r.HttpMs;
            return r.PingOk ? r.PingMs : -1;
        }

        void CloseProbeDetailPopup()
        {
            probeDetailLastKey = null;
            if (probeDetailPopup != null)
            {
                try { probeDetailPopup.Close(); probeDetailPopup.Dispose(); } catch { }
                probeDetailPopup = null;
            }
        }

        static void ExplainProbeDetail(string detail, out string title, out string body)
        {
            string d = (detail ?? "").Trim();
            string low = d.ToLowerInvariant();
            title = d;

            if (low.Contains("200"))
                body = "Сервер ответил успешно (200 OK). Соединение проходит свободно, блокировок нет.";
            else if (low.Contains("204"))
                body = "Сервер ответил успешно (204 No Content). Для служебных адресов проверки подключения это нормальный рабочий ответ.";
            else if (low.Contains("301") || low.Contains("302") || low.Contains("307") || low.Contains("308"))
                body = "Сервер перенаправил запрос (HTTP-редирект). Это значит, что соединение успешно дошло до сервера и обход работает.";
            else if (low.Contains("доступен (api") || low.Contains("доступен (cdn"))
                body = "Технический сервер (API/CDN/Gateway) успешно ответил после TLS-рукопожатия. На корневом адресе «/» у него нет веб-страницы, поэтому коды 403/404 для него нормальны и подтверждают, что обход работает.";
            else if (low.Contains("403"))
                body = "Сервер вернул 403 Forbidden (отказ в доступе или блокировка). Для обычной веб-страницы это считается ошибкой — попробуйте другую стратегию или проверьте настройки DNS / IPSet.";
            else if (low.Contains("404"))
                body = "Сервер вернул 404 Not Found. Для обычного сайта это означает некорректный ответ или подмену страницы — попробуйте другую стратегию.";
            else if (low.Contains("400") || low.Contains("405"))
                body = "Сервер доступен и ответил на HTTPS-запрос (400/405). Соединение установлено, обход работает.";
            else if (low.Contains("429"))
                body = "Сервер доступен, но временно ограничил частоту проверок (429 Too Many Requests). Блокировки нет.";
            else if (low.Contains("500") || low.Contains("502") || low.Contains("503") || low.Contains("504"))
                body = "Соединение дошло до сервера, но на стороне самого сервиса временная ошибка (5xx).";
            else if (low.Contains("таймаут") || low.Contains("timeout") || low.Contains("timed out"))
                body = "Сервер не ответил за отведённое время. Вероятна блокировка DPI или провайдера — попробуйте другую стратегию на вкладке «Обход».";
            else if (low.Contains("tls") || low.Contains("ssl") || low.Contains("reset") || low.Contains("сброш") || low.Contains("eof") || low.Contains("closed"))
                body = "Соединение разорвано на этапе HTTPS/TLS-рукопожатия — типичный признак DPI-блокировки.\n\nЗапустите «Протестировать стратегии» или выберите другой конфиг.";
            else if (low.Contains("dns") || low.Contains("host") || low.Contains("неизвест"))
            {
                title = "Ошибка DNS — сайт не найден";
                body = "Провайдер не выдал IP-адрес для этого сайта (или мешает старая запись в файле hosts).\n\nВыберите Cloudflare (1.1.1.1) или Google (8.8.8.8) в блоке «DNS-сервер» на вкладке «Обход», либо включите «Безопасный DNS» в настройках браузера.";
            }
            else if (low.Contains("ping") || low.Contains("пинг"))
                body = "Проверка доступности узла по протоколу ICMP (Ping).";
            else
                body = "Результат проверки подключения к узлу: " + d + ". Если строка подсвечена красным — узел недоступен, попробуйте другую стратегию.";
        }

        static string FormatCombinedPing(ProbeResult r)
        {
            if (r == null || r.Target == null) return "—";
            if (r.Target.PingOnly)
                return r.PingOk ? (r.PingMs + " / — мс") : "нет";
            string icmp = r.PingOk ? r.PingMs.ToString() : "—";
            string http = r.HttpOk ? r.HttpMs.ToString() : "нет";
            if (!r.PingOk && !r.HttpOk) return "нет";
            return icmp + " / " + http + (r.HttpOk ? " мс" : "");
        }

        void OnProbeListMouseMove(object sender, MouseEventArgs e)
        {
            if (lvProbe == null || lvProbe.IsDisposed) return;
            ListViewHitTestInfo hit = lvProbe.HitTest(e.Location);
            if (hit.Item == null || hit.SubItem == null || hit.Item.SubItems.Count < 5)
            {
                CloseProbeDetailPopup();
            CloseCompareDetailPopup();
                return;
            }

            bool isPingCol = hit.SubItem == hit.Item.SubItems[3];
            bool isDetailCol = hit.SubItem == hit.Item.SubItems[4];
            if (!isPingCol && !isDetailCol)
            {
                CloseProbeDetailPopup();
            CloseCompareDetailPopup();
                return;
            }

            string cellText = (hit.SubItem.Text ?? "").Trim();
            if (cellText.Length == 0 || cellText == "…" || cellText == "—")
            {
                CloseProbeDetailPopup();
            CloseCompareDetailPopup();
                return;
            }

            string key = (isPingCol ? "P|" : "D|") + hit.Item.Text + "|" + cellText;
            if (probeDetailLastKey == key && probeDetailPopup != null && !probeDetailPopup.IsDisposed)
                return;

            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            probeDetailLastKey = key;

            string title, body;
            if (isPingCol)
            {
                ProbeResult pr;
                probeRowResults.TryGetValue(hit.Item, out pr);
                string icmpStr = (pr != null && pr.PingOk) ? (pr.PingMs + " мс") : "нет ответа";
                string httpStr = (pr != null && pr.Target != null && pr.Target.PingOnly)
                    ? "не проверяется (только ICMP)"
                    : ((pr != null && pr.HttpOk) ? (pr.HttpMs + " мс") : "нет ответа");
                title = hit.Item.Text + " — Ping (ICMP / HTTPS)";
                body = "Формат: первое число — ICMP, второе — HTTPS.\n" +
                       "• ICMP Ping: " + icmpStr + " (базовый сетевой отклик; при работе через TUN/VPN/Xray часто равен 0–1 мс).\n" +
                       "• HTTPS: " + httpStr + " (реальная задержка открытия защищённого соединения через обход).";
            }
            else
            {
                ExplainProbeDetail(cellText, out title, out body);
                title = hit.Item.Text + " — " + title;
            }

            probeDetailPopup = new HelpTooltipPopup(title, body);

            Rectangle cell = hit.SubItem.Bounds;
            Point pt = lvProbe.PointToScreen(new Point(cell.Left, cell.Bottom + 4));
            Rectangle wa = Screen.FromControl(lvProbe).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(pt.X, wa.Right - probeDetailPopup.Width - 8));
            int y = pt.Y;
            if (y + probeDetailPopup.Height > wa.Bottom - 8)
                y = lvProbe.PointToScreen(new Point(cell.Left, cell.Top)).Y - probeDetailPopup.Height - 4;
            if (y < wa.Top + 8) y = wa.Top + 8;

            probeDetailPopup.ShowNoActivateAt(new Point(x, y));
        }

        void TickLivePing()
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return;
            if (!Settings.GetBool("LivePingEnabled", true)) return;
            if (livePingBusy || probeCts != null || compareCts != null || busy) return;

            List<ProbeTarget> all = NetworkProbe.AllTargets();
            List<ProbeTarget> pair = new List<ProbeTarget>(2);
            foreach (ProbeTarget t in all)
            {
                if (t.Name == "DiscordMain" || t.Name == "YouTubeWeb")
                    pair.Add(t);
            }
            if (pair.Count == 0) return;

            livePingBusy = true;
            Task.Run(async delegate
            {
                try
                {
                    List<ProbeResult> res = await NetworkProbe.QuickLivePingAsync(pair, CancellationToken.None).ConfigureAwait(false);
                    long dcMs = -1, ytMs = -1;
                    bool dcOk = false, ytOk = false;
                    foreach (ProbeResult r in res)
                    {
                        bool good = ProbeReachable(r);
                        long ms = EffectivePingMs(r);
                        if (r.Target.Name == "DiscordMain") { dcOk = good; dcMs = ms; }
                        else if (r.Target.Name == "YouTubeWeb") { ytOk = good; ytMs = ms; }
                    }
                    BeginUi(delegate
                    {
                        hasPingSnapshot = true;
                        lastDiscordOk = dcOk;
                        lastDiscordMs = dcMs;
                        lastYouTubeOk = ytOk;
                        lastYouTubeMs = ytMs;
                        UpdatePingPills();
                        if (sparkline != null) sparkline.AddSample(dcMs, dcOk, ytMs, ytOk);
                    });
                }
                catch { }
                finally { livePingBusy = false; }
            });
        }

        void StopProbe()
        {
            if (probeCts != null) probeCts.Cancel();
        }

        static bool ProbeReachable(ProbeResult r)
        {
            return r.Target != null && (r.Target.PingOnly ? r.PingOk : r.HttpOk);
        }

        void ApplyProbeResult(ProbeResult r)
        {
            if (r == null || r.Target == null) return;
            ListViewItem it = null;
            foreach (ListViewItem i in lvProbe.Items)
            {
                if (ReferenceEquals(i.Tag, r.Target)) { it = i; break; }
                ProbeTarget t = i.Tag as ProbeTarget;
                if (t != null && string.Equals(t.Name, r.Target.Name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t.Address, r.Target.Address, StringComparison.OrdinalIgnoreCase))
                {
                    it = i;
                    break;
                }
            }
            if (it == null) return;
            probeRowResults[it] = r;
            it.SubItems[2].Text = r.Ip ?? "";
            it.SubItems[3].Text = FormatCombinedPing(r);
            it.SubItems[4].Text = r.Detail ?? "";
            bool good = ProbeReachable(r);
            it.ForeColor = good ? Theme.Current.Success : Theme.Current.Danger;
        }

        void EndProbe(List<ProbeResult> all, int total)
        {
            if (probeCts != null) { probeCts.Dispose(); probeCts = null; }
            btnProbeRun.Enabled = true;
            btnProbeCancel.Enabled = false;

            if (all == null)
            {
                lblProbeSummary.Text = "Проверка прервана";
                return;
            }

            int ok = 0, okDiscord = 0, nDiscord = 0, okYouTube = 0, nYouTube = 0, okGoogle = 0, nGoogle = 0;
            bool discordBad = false, googleBad = false;
            long dcMs = -1, ytMs = -1;
            long pingSum = 0; int pingCnt = 0;
            bool dcOk = false, ytOk = false;

            foreach (ProbeResult r in all)
            {
                ApplyProbeResult(r);
                bool good = ProbeReachable(r);
                if (good)
                {
                    ok++;
                    long m = EffectivePingMs(r);
                    if (m >= 0) { pingSum += m; pingCnt++; }
                }
                string g = r.Target.Group ?? "";
                if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                {
                    nDiscord++;
                    if (good) okDiscord++;
                    if (r.Target.Name == "DiscordMain")
                    {
                        dcOk = good;
                        dcMs = EffectivePingMs(r);
                    }
                    if (r.Target.Name == "DiscordMain" || r.Target.Name == "DiscordCDN") { if (!good) discordBad = true; }
                }
                else if (g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                {
                    nYouTube++;
                    nGoogle++;
                    if (good) { okYouTube++; okGoogle++; }
                    if (r.Target.Name == "YouTubeWeb")
                    {
                        ytOk = good;
                        ytMs = EffectivePingMs(r);
                    }
                    if (r.Target.Name == "YouTubeWeb") { if (!good) googleBad = true; }
                }
                else if (g.StartsWith("Google", StringComparison.OrdinalIgnoreCase))
                {
                    nGoogle++;
                    if (good) okGoogle++;
                    if (r.Target.Name == "GoogleMain") { if (!good) googleBad = true; }
                }
            }

            string activeStrat = Settings.Get("LastStrategy", "");
            if (!string.IsNullOrEmpty(activeStrat) && Zapret.IsWinwsRunning())
            {
                long avg = pingCnt > 0 ? pingSum / pingCnt : -1;
                StrategyStats.Record(activeStrat, okYouTube, nYouTube, okDiscord, nDiscord, avg);
                UpdateStrategyInfo();
            }

            hasPingSnapshot = true;
            lastDiscordOk = dcOk || okDiscord > 0;
            lastDiscordMs = dcMs;
            lastYouTubeOk = ytOk || okGoogle > 0;
            lastYouTubeMs = ytMs;
            UpdatePingPills();
            if (sparkline != null) sparkline.AddSample(lastDiscordMs, lastDiscordOk, lastYouTubeMs, lastYouTubeOk);

            ThemePalette p = Theme.Current;
            lblProbeSummary.Text = string.Format("Доступно: {0}/{1}   •   Discord: {2}/{3}   •   YouTube/Google: {4}/{5}",
                ok, all.Count, okDiscord, nDiscord, okGoogle, nGoogle);
            lblProbeSummary.ForeColor = ok == all.Count ? p.Success : (ok == 0 ? p.Danger : p.Warning);
            if (lvProbe != null) lvProbe.Invalidate();

            DateTime now = DateTime.Now;
            if (chkProbeAuto.Checked && lastProbeTotal > 0)
            {
                if (lastProbeOk > 0) NotifyIfBecameUnavailable("Discord", discordBad, now);
                NotifyIfBecameUnavailable("YouTube/Google", googleBad, now);
            }
            lastProbeOk = ok;
            lastProbeTotal = all.Count;

            List<string> dnsFailed = new List<string>();
            foreach (ProbeResult r in all)
            {
                if (ProbeReachable(r)) continue;
                string det = (r.Detail ?? "").ToLowerInvariant();
                if (det.Contains("неизвест") || det.Contains("no such host") || det.Contains("name or service not known"))
                {
                    if (r.Target != null && !string.IsNullOrEmpty(r.Target.Name))
                        dnsFailed.Add(r.Target.Name);
                }
            }
            if (dnsFailed.Count > 0 && toasts != null)
            {
                string sample = dnsFailed.Count <= 2
                    ? string.Join(", ", dnsFailed)
                    : dnsFailed[0] + ", " + dnsFailed[1] + " и др.";
                toasts.Show(
                    "Проблема с DNS (" + sample + "): провайдер не отдал IP сайта. Переключите DNS на 1.1.1.1 или 8.8.8.8.",
                    ToastKind.Warning,
                    11000,
                    "Настроить DNS",
                    delegate { ShowDnsPickerDialog(); });
            }

            EvaluateWatchdog(all);
            RefreshStatus();
        }

        void EvaluateWatchdog(List<ProbeResult> all)
        {
            if (chkWatchdog == null || !chkWatchdog.Checked) return;
            if (!Zapret.HasActiveVersion || busy || watchdogRunning) return;

            WatchdogReport rep = SmartWatchdog.Evaluate(all);
            if (rep.Verdict == WatchdogVerdict.InternetDown)
            {
                watchdogFailStreak = 0;
                Log.Write("Детектор падений: " + rep.Reason + " — смена стратегии не предлагается.", LogKind.Info);
                return;
            }
            if (rep.Verdict == WatchdogVerdict.AllHealthy)
            {
                watchdogFailStreak = 0;
                return;
            }

            watchdogFailStreak++;
            bool confirmedByDiscordLogs = rep.Verdict == WatchdogVerdict.BypassFailureDiscordLogs;
            if (!confirmedByDiscordLogs && watchdogFailStreak < 2) return;
            if ((DateTime.Now - lastWatchdogNotify).TotalMinutes < 20) return;

            watchdogRunning = true;
            lastWatchdogNotify = DateTime.Now;
            Log.Write("Детектор падений: " + rep.Reason + " — тихий поиск рабочей стратегии…", LogKind.Warn);

            Task.Run(async delegate
            {
                string active = Settings.Get("LastStrategy", "");
                if (!string.IsNullOrEmpty(active))
                {
                    StrategyStats.PenalizeStability(active, confirmedByDiscordLogs ? 40 : 25);
                    Log.Write("Детектор падений: снижена стабильность стратегии «" + active + "» из-за сбоя.", LogKind.Warn);
                    BeginUi(PopulateCompareStrategiesList);
                }
                List<string> candidates = StrategyStats.SortStrategies(Zapret.Strategies());
                List<ProbeTarget> keyTargets = KeyTargets();
                string bestFound = null;
                IsolatedPortSlot portSlot = new IsolatedPortSlot();

                try
                {
                    int tried = 0;
                    foreach (string name in candidates)
                    {
                        if (string.Equals(name, active, StringComparison.OrdinalIgnoreCase)) continue;
                        if (tried++ >= 8) break;

                        try
                        {
                            var probe = await RunIsolatedStrategyProbeAsync(name, keyTargets, portSlot, 650, CancellationToken.None).ConfigureAwait(false);
                            if (probe.Results == null) continue;
                            List<ProbeResult> res = probe.Results;
                            int dcOk = 0, dcTot = 0, ytOk = 0, ytTot = 0;
                            long sumMs = 0; int msCnt = 0;
                            foreach (ProbeResult r in res)
                            {
                                bool g = ProbeReachable(r);
                                string grp = r.Target.Group ?? "";
                                if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { dcTot++; if (g) dcOk++; }
                                else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) { ytTot++; if (g) ytOk++; }
                                if (g)
                                {
                                    long m = EffectivePingMs(r);
                                    if (m >= 0) { sumMs += m; msCnt++; }
                                }
                            }
                            StrategyStats.Record(name, ytOk, ytTot, dcOk, dcTot, msCnt > 0 ? sumMs / msCnt : -1);
                            if (dcOk > 0 && ytOk > 0)
                            {
                                bestFound = name;
                                break;
                            }
                        }
                        catch { }
                    }
                }
                finally
                {
                    watchdogRunning = false;
                }

                if (!string.IsNullOrEmpty(bestFound))
                {
                    string suggested = bestFound;
                    BeginUi(delegate
                    {
                        pendingSuggestedStrategy = suggested;
                        Log.Write("Детектор падений предлагает переключиться на стратегию: " + suggested, LogKind.Ok);
                        if (toasts != null)
                        {
                            toasts.Show(
                                rep.Reason + " — рекомендуется переключить на «" + suggested + "».",
                                ToastKind.Warning,
                                12000,
                                "Переключить",
                                delegate { ApplyStrategyByName(suggested); });
                        }
                        tray.ShowBalloonTip(
                            12000,
                            "Zapret Manager — найден рабочий конфиг",
                            rep.Reason + "\nРекомендуется: " + suggested + "\nНажмите на это уведомление, чтобы переключиться.",
                            ToolTipIcon.Info);
                    });
                }
            });
        }

        void NotifyIfBecameUnavailable(string name, bool bad, DateTime now)
        {
            if (!bad) { trayAlerted.Remove(name); return; }
            DateTime prev;
            if (trayAlerted.TryGetValue(name, out prev) && (now - prev).TotalMinutes < 15) return;
            trayAlerted[name] = now;
            tray.ShowBalloonTip(8000, "Zapret Manager", name + ": сервисы недоступны.\nПопробуйте автоподбор стратегии.", ToolTipIcon.Warning);
        }

        sealed class IsolatedPortSlot
        {
            public int Start;
            public int End;
        }

        static async Task<(List<ProbeResult> Results, string FailedState)> RunIsolatedStrategyProbeAsync(
            string strategy,
            IList<ProbeTarget> targets,
            IsolatedPortSlot portSlot,
            int startupDelayMs,
            CancellationToken token)
        {
            const int BlockSize = 100;
            const int DefaultStart = 58200;
            const int MaxPortRetries = 3;

            int minFree = Math.Max(16, targets.Count * 2);

            for (int attempt = 0; attempt < MaxPortRetries; attempt++)
            {
                token.ThrowIfCancellationRequested();

                if (portSlot.Start <= 0 || !NetworkProbe.HasEnoughFreePorts(portSlot.Start, portSlot.End, minFree))
                {
                    int prevStart = portSlot.Start;
                    int preferred = prevStart > 0 ? prevStart + BlockSize : DefaultStart;
                    var range = NetworkProbe.FindFreePortRange(BlockSize, preferred, minFree, excludeStart: prevStart);
                    portSlot.Start = range.Start;
                    portSlot.End = range.End;
                    if (prevStart > 0 || range.Start != DefaultStart)
                    {
                        Log.Write(string.Format("Изолированный тест: выбран свободный диапазон портов {0}–{1}.",
                            portSlot.Start, portSlot.End), LogKind.Info);
                    }
                }

                Process testProc = null;
                try
                {
                    testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                    if (testProc == null)
                        return (null, "не запустился");

                    await Task.Delay(startupDelayMs, token).ConfigureAwait(false);
                    if (testProc.HasExited)
                        return (null, "завершился с ошибкой");

                    List<ProbeResult> res = await NetworkProbe.QuickIsolatedAsync(targets, portSlot.Start, portSlot.End, token).ConfigureAwait(false);
                    return (res, null);
                }
                catch (IsolatedPortExhaustedException)
                {
                    int exhaustedStart = portSlot.Start;
                    var nextRange = NetworkProbe.FindFreePortRange(BlockSize, exhaustedStart + BlockSize, minFree, excludeStart: exhaustedStart);
                    portSlot.Start = nextRange.Start;
                    portSlot.End = nextRange.End;
                    Log.Write(string.Format("Порты {0}–{1} заняты при тесте «{2}» — повтор на новом диапазоне {3}–{4}.",
                        exhaustedStart, exhaustedStart + BlockSize - 1, strategy, portSlot.Start, portSlot.End), LogKind.Warn);
                }
                finally
                {
                    Zapret.UnregisterAndKillIsolatedTestProcess(testProc);
                }
            }

            return (null, "порты заняты");
        }

        sealed class StabilityCheckResult
        {
            public int StabilityPct = -1;
            public long JitterMs = -1;
            public long AvgMs = -1;
            public int OkRounds;
            public int TotalRounds;
            public int LastOkCount;
            public bool LastDcOk;
            public bool LastYtOk;
            public bool DiscordWsOk;
            public string DiscordWsDetail;
            public bool DiscordMediaWsTested;
            public bool DiscordMediaWsOk;
            public string DiscordMediaWsDetail;
            public bool DiscordVoiceUdpOk;
            public int DiscordVoiceUdpReplies;
            public int DiscordVoiceUdpSent;
            public long DiscordVoiceUdpMs = -1;
            public bool DiscordVoiceUsedFallback;
            public string DiscordVoiceUdpDetail;
            public List<ProbeResult> LastResults;
            public string FailedState;
        }

        static async Task<StabilityCheckResult> RunStabilityCheckAsync(
            string strategy,
            IList<ProbeTarget> targets,
            IsolatedPortSlot portSlot,
            int rounds,
            int delayBetweenRoundsMs,
            Action<int, int> onRoundProgress,
            CancellationToken token)
        {
            const int BlockSize = 100;
            const int DefaultStart = 58200;
            int minFree = Math.Max(16, targets.Count * 2);

            StabilityCheckResult res = new StabilityCheckResult { TotalRounds = rounds };
            DiscordVoiceEndpointInfo voiceEp = SmartWatchdog.FindRecentDiscordVoiceEndpoint();
            List<long> roundLatencies = new List<long>(rounds);
            int okRounds = 0;
            int totalChecks = 0;
            int totalHits = 0;

            if (portSlot.Start <= 0 || !NetworkProbe.HasEnoughFreePorts(portSlot.Start, portSlot.End, minFree))
            {
                var range = NetworkProbe.FindFreePortRange(BlockSize, portSlot.Start > 0 ? portSlot.Start + BlockSize : DefaultStart, minFree, excludeStart: portSlot.Start);
                portSlot.Start = range.Start;
                portSlot.End = range.End;
            }

            Process testProc = null;
            try
            {
                testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                if (testProc == null) { res.FailedState = "не запустился"; return res; }
                await Task.Delay(700, token).ConfigureAwait(false);
                if (testProc.HasExited) { res.FailedState = "завершился с ошибкой"; return res; }

                for (int r = 0; r < rounds; r++)
                {
                    token.ThrowIfCancellationRequested();
                    if (onRoundProgress != null) onRoundProgress(r + 1, rounds);

                    List<ProbeResult> probe = null;
                    for (int portTry = 0; portTry < 2; portTry++)
                    {
                        try
                        {
                            probe = await NetworkProbe.QuickIsolatedAsync(targets, portSlot.Start, portSlot.End, token).ConfigureAwait(false);
                            break;
                        }
                        catch (IsolatedPortExhaustedException)
                        {
                            Zapret.UnregisterAndKillIsolatedTestProcess(testProc);
                            testProc = null;
                            int oldStart = portSlot.Start;
                            var next = NetworkProbe.FindFreePortRange(BlockSize, oldStart + BlockSize, minFree, excludeStart: oldStart);
                            portSlot.Start = next.Start;
                            portSlot.End = next.End;
                            Log.Write(string.Format("Тест стабильности «{0}»: переключение портов {1}–{2} -> {3}–{4}.",
                                strategy, oldStart, oldStart + BlockSize - 1, portSlot.Start, portSlot.End), LogKind.Warn);

                            testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                            if (testProc == null) { res.FailedState = "не запустился"; return res; }
                            await Task.Delay(700, token).ConfigureAwait(false);
                            if (testProc.HasExited) { res.FailedState = "завершился с ошибкой"; return res; }
                        }
                    }

                    if (probe == null)
                    {
                        res.FailedState = "порты заняты";
                        return res;
                    }

                    res.LastResults = probe;
                    int okCount = 0, dcCnt = 0, ytCnt = 0;
                    long sumMs = 0;
                    int msCount = 0;
                    foreach (ProbeResult pr in probe)
                    {
                        bool good = ProbeReachable(pr);
                        string grp = pr.Target.Group ?? "";
                        if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { if (good) dcCnt++; }
                        else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) { if (good) ytCnt++; }
                        if (good)
                        {
                            okCount++;
                            long m = EffectivePingMs(pr);
                            if (m >= 0) { sumMs += m; msCount++; }
                        }
                    }

                    res.LastOkCount = okCount;
                    res.LastDcOk = dcCnt > 0;
                    res.LastYtOk = ytCnt > 0;
                    totalChecks += targets.Count;
                    totalHits += okCount;
                    if (dcCnt > 0 && ytCnt > 0)
                    {
                        okRounds++;
                        if (msCount > 0) roundLatencies.Add(sumMs / msCount);
                    }

                    if (r + 1 < rounds && delayBetweenRoundsMs > 0)
                        await Task.Delay(delayBetweenRoundsMs, token).ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                try
                {
                    var wsCheck = await NetworkProbe.ProbeDiscordWebSocketIsolatedAsync(portSlot.Start, portSlot.End, 1200, token).ConfigureAwait(false);
                    res.DiscordWsOk = wsCheck.Ok;
                    res.DiscordWsDetail = wsCheck.Detail;
                }
                catch (IsolatedPortExhaustedException)
                {
                    res.DiscordWsOk = false;
                    res.DiscordWsDetail = "порты заняты";
                }
                totalChecks += 2;
                if (res.DiscordWsOk) totalHits += 2;

                if (voiceEp != null && voiceEp.HasMediaWss)
                {
                    res.DiscordMediaWsTested = true;
                    try
                    {
                        var mediaWs = await NetworkProbe.ProbeDiscordMediaWssIsolatedAsync(portSlot.Start, portSlot.End, voiceEp.MediaWssUrl, 1200, token).ConfigureAwait(false);
                        res.DiscordMediaWsOk = mediaWs.Ok;
                        res.DiscordMediaWsDetail = mediaWs.Detail;
                    }
                    catch (IsolatedPortExhaustedException)
                    {
                        res.DiscordMediaWsOk = false;
                        res.DiscordMediaWsDetail = "порты заняты";
                    }
                    totalChecks += 3;
                    if (res.DiscordMediaWsOk) totalHits += 3;
                }
                else
                {
                    res.DiscordMediaWsTested = false;
                    res.DiscordMediaWsOk = res.DiscordWsOk;
                    res.DiscordMediaWsDetail = "нет лога Discord";
                }

                bool hasVoiceEp = voiceEp != null && voiceEp.HasVoiceUdp;
                try
                {
                    var voiceUdp = await NetworkProbe.ProbeDiscordVoiceUdpIsolatedAsync(
                        portSlot.Start,
                        portSlot.End,
                        hasVoiceEp ? voiceEp.VoiceIp : null,
                        hasVoiceEp ? voiceEp.VoicePort : 0,
                        packets: 4,
                        delayMs: 350,
                        token: token).ConfigureAwait(false);
                    res.DiscordVoiceUdpOk = voiceUdp.Ok;
                    res.DiscordVoiceUdpReplies = voiceUdp.Replies;
                    res.DiscordVoiceUdpSent = voiceUdp.Sent;
                    res.DiscordVoiceUdpMs = voiceUdp.AvgMs;
                    res.DiscordVoiceUsedFallback = voiceUdp.UsedFallbackStun;
                    res.DiscordVoiceUdpDetail = voiceUdp.Detail;
                }
                catch (IsolatedPortExhaustedException)
                {
                    res.DiscordVoiceUdpOk = false;
                    res.DiscordVoiceUdpReplies = 0;
                    res.DiscordVoiceUdpSent = hasVoiceEp ? 4 : 1;
                    res.DiscordVoiceUdpMs = -1;
                    res.DiscordVoiceUsedFallback = !hasVoiceEp;
                    res.DiscordVoiceUdpDetail = "порты заняты";
                }

                if (!res.DiscordVoiceUsedFallback)
                {
                    totalChecks += res.DiscordVoiceUdpSent;
                    totalHits += res.DiscordVoiceUdpReplies;
                }
                else
                {
                    totalChecks += 2;
                    if (res.DiscordVoiceUdpOk) totalHits += 2;
                }
            }
            finally
            {
                Zapret.UnregisterAndKillIsolatedTestProcess(testProc);
            }

            res.OkRounds = okRounds;
            int pct = totalChecks > 0 ? (int)Math.Round(100.0 * totalHits / totalChecks) : 0;
            if (!res.DiscordWsOk && pct > 60) pct = 60;
            if (res.DiscordMediaWsTested && !res.DiscordMediaWsOk && pct > 50) pct = 50;
            if (!res.DiscordVoiceUsedFallback && res.DiscordVoiceUdpSent > 0)
            {
                if (res.DiscordVoiceUdpReplies == 0 && pct > 45) pct = 45;
                else if (res.DiscordVoiceUdpReplies < res.DiscordVoiceUdpSent && pct > 65) pct = 65;
            }
            res.StabilityPct = pct;
            if (roundLatencies.Count > 0)
            {
                long totalMs = 0;
                foreach (long v in roundLatencies) totalMs += v;
                long avg = totalMs / roundLatencies.Count;
                res.AvgMs = avg;
                if (roundLatencies.Count >= 2)
                {
                    long diffSum = 0;
                    for (int idx = 1; idx < roundLatencies.Count; idx++)
                        diffSum += Math.Abs(roundLatencies[idx] - roundLatencies[idx - 1]);
                    res.JitterMs = diffSum / (roundLatencies.Count - 1);
                }
                else
                {
                    res.JitterMs = 0;
                }
            }

            string mediaLog = res.DiscordMediaWsTested
                ? ((res.DiscordMediaWsOk ? "OK" : res.DiscordMediaWsDetail) + " [" + voiceEp.MediaWssUrl + "]")
                : "нет лога";
            string voiceLog = string.Format("{0}/{1}{2} ({3})",
                res.DiscordVoiceUdpReplies,
                res.DiscordVoiceUdpSent,
                res.DiscordVoiceUdpMs >= 0 ? " " + res.DiscordVoiceUdpMs + " мс" : "",
                res.DiscordVoiceUdpDetail);
            Log.Write(string.Format("Стабильность «{0}»: {1}% • Gateway WS: {2} • Media WS: {3} • {4}",
                strategy,
                res.StabilityPct,
                res.DiscordWsOk ? "OK" : res.DiscordWsDetail,
                mediaLog,
                voiceLog),
                res.StabilityPct >= 67 ? LogKind.Ok : LogKind.Warn);

            return res;
        }

        void StartSelectedStabilityTest()
        {
            if (busy || compareCts != null) return;
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            if (lvStrategies == null || lvStrategies.SelectedItems.Count == 0)
            {
                Notify("Выберите стратегию в таблице для проверки стабильности.", ToastKind.Info);
                return;
            }

            ListViewItem selItem = lvStrategies.SelectedItems[0];
            string strategy = selItem.Tag as string;
            if (string.IsNullOrEmpty(strategy)) return;

            if (Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated())
            {
                Log.Write("Основной обход запущен без изоляции тестовых портов — для точного результата перезапустите обход.", LogKind.Warn);
                Notify("Основной обход запущен по старым правилам и может влиять на тест — нажмите «Перезапустить» на вкладке «Обход».", ToastKind.Warning);
            }

            const int Rounds = 6;
            busy = true;
            compareCts = new CancellationTokenSource();
            CancellationToken token = compareCts.Token;
            btnCompareRun.Enabled = false;
            btnSmartSelect.Enabled = false;
            btnCompareCancel.Enabled = true;
            btnCompareApply.Enabled = false;
            if (btnCompareStability != null) btnCompareStability.Enabled = false;
            if (cmbCompareVersion != null) cmbCompareVersion.Enabled = false;
            CloseCompareDetailPopup();

            Task.Run(async delegate
            {
                List<ProbeTarget> keyTargets = KeyTargets();
                IsolatedPortSlot portSlot = new IsolatedPortSlot();
                StabilityCheckResult stab = null;
                try
                {
                    stab = await RunStabilityCheckAsync(
                        strategy,
                        keyTargets,
                        portSlot,
                        Rounds,
                        800,
                        delegate(int cur, int tot)
                        {
                            BeginUi(delegate
                            {
                                SetStatusText(string.Format("Проверка стабильности «{0}»: раунд {1}/{2}…", strategy, cur, tot));
                                if (!selItem.ListView.IsDisposed && selItem.Index >= 0 && selItem.SubItems.Count > 6)
                                {
                                    selItem.SubItems[5].Text = string.Format("раунд {0}/{1}…", cur, tot);
                                    selItem.ForeColor = Theme.Current.TextMuted;
                                }
                            });
                        },
                        token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    stab = new StabilityCheckResult { TotalRounds = Rounds, FailedState = "ошибка: " + ex.Message };
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (compareCts != null) { compareCts.Dispose(); compareCts = null; }
                        busy = false;
                        btnCompareRun.Enabled = true;
                        btnSmartSelect.Enabled = Zapret.HasActiveVersion;
                        btnCompareCancel.Enabled = false;
                        bool hasSel = lvStrategies.SelectedItems.Count > 0;
                        btnCompareApply.Enabled = hasSel;
                        if (btnCompareStability != null) btnCompareStability.Enabled = hasSel;
                        if (cmbCompareVersion != null) cmbCompareVersion.Enabled = compareVersionItems.Count > 0;

                        if (token.IsCancellationRequested)
                        {
                            SetStatusText("Проверка стабильности остановлена.");
                            return;
                        }
                        if (stab == null) return;

                        if (stab.LastResults != null)
                        {
                            lock (compareRowDetails) compareRowDetails[strategy] = stab.LastResults;
                        }

                        if (!string.IsNullOrEmpty(stab.FailedState))
                        {
                            if (selItem.ListView != null && selItem.Index >= 0 && selItem.SubItems.Count > 6)
                            {
                                selItem.SubItems[5].Text = "—";
                                selItem.SubItems[6].Text = stab.FailedState;
                                selItem.ForeColor = Theme.Current.Danger;
                            }
                            SetStatusText("Стабильность «" + strategy + "»: " + stab.FailedState);
                            Notify("Не удалось проверить стабильность «" + strategy + "»: " + stab.FailedState, ToastKind.Warning);
                            return;
                        }

                        string stabText = stab.JitterMs >= 0
                            ? string.Format("{0}% (±{1} мс)", stab.StabilityPct, stab.JitterMs)
                            : stab.StabilityPct + "%";
                        StrategyStats.RecordStability(strategy, stab.StabilityPct, stab.JitterMs, stab.AvgMs);
                        bool isGood = stab.StabilityPct >= 67;
                        string voicePart = stab.DiscordVoiceUsedFallback
                            ? ("STUN: " + (stab.DiscordVoiceUdpOk ? "OK" : "сбой"))
                            : string.Format("Голос UDP: {0}/{1}{2}",
                                stab.DiscordVoiceUdpReplies,
                                stab.DiscordVoiceUdpSent,
                                stab.DiscordVoiceUdpMs >= 0 ? " (" + stab.DiscordVoiceUdpMs + " мс)" : "");
                        string mediaPart = stab.DiscordMediaWsTested
                            ? (", Media WS: " + (stab.DiscordMediaWsOk ? "OK" : "сбой"))
                            : "";

                        if (selItem.ListView != null && selItem.Index >= 0 && selItem.SubItems.Count > 6)
                        {
                            selItem.SubItems[2].Text = stab.LastDcOk ? "OK" : "нет";
                            selItem.SubItems[3].Text = stab.LastYtOk ? "OK" : "нет";
                            selItem.SubItems[4].Text = stab.AvgMs >= 0 ? stab.AvgMs + " мс" : "—";
                            selItem.SubItems[5].Text = stabText;
                            if (stab.DiscordMediaWsTested && !stab.DiscordMediaWsOk)
                                selItem.SubItems[6].Text = string.Format("{0}/{1} • Media WS сбой", stab.OkRounds, stab.TotalRounds);
                            else if (!stab.DiscordVoiceUsedFallback && stab.DiscordVoiceUdpSent > 0)
                                selItem.SubItems[6].Text = string.Format("{0}/{1} • Голос {2}/{3}", stab.OkRounds, stab.TotalRounds, stab.DiscordVoiceUdpReplies, stab.DiscordVoiceUdpSent);
                            else
                                selItem.SubItems[6].Text = string.Format("{0}/{1} раундов", stab.OkRounds, stab.TotalRounds);
                            selItem.ForeColor = isGood ? Theme.Current.Success : (stab.OkRounds > 0 ? Theme.Current.Warning : Theme.Current.Danger);
                        }

                        string summary = string.Format(
                            "«{0}»: стабильность {1} ({2}/{3} раундов, Gateway WS: {4}{5}, {6}{7})",
                            strategy, stabText, stab.OkRounds, stab.TotalRounds,
                            stab.DiscordWsOk ? "OK" : "сбой",
                            mediaPart,
                            voicePart,
                            stab.AvgMs >= 0 ? ", ср. " + stab.AvgMs + " мс" : "");
                        SetStatusText(summary);
                        Notify(summary, isGood ? ToastKind.Success : ToastKind.Warning);
                    });
                }
            });
        }

        void StartSmartAutoSelect(bool fromWizard)
        {
            if (busy || compareCts != null) return;
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            List<string> all = Zapret.Strategies();
            if (all.Count == 0)
            {
                Warn("Стратегии не найдены в активной версии Zapret.");
                return;
            }

            SwitchPage(1);
            if (Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated())
            {
                Log.Write("Основной обход запущен без изоляции тестовых портов — для точного результата перезапустите обход.", LogKind.Warn);
                Notify("Основной обход запущен по старым правилам и может влиять на тест — нажмите «Перезапустить» на вкладке «Обход».", ToastKind.Warning);
            }
            busy = true;
            compareCts = new CancellationTokenSource();
            CancellationToken token = compareCts.Token;
            btnCompareRun.Enabled = false;
            btnSmartSelect.Enabled = false;
            btnCompareCancel.Enabled = true;
            btnCompareApply.Enabled = false;
            if (btnCompareStability != null) btnCompareStability.Enabled = false;
            if (cmbCompareVersion != null) cmbCompareVersion.Enabled = false;
            lock (compareRowDetails) compareRowDetails.Clear();
            CloseCompareDetailPopup();

            int totalKeyTargets = KeyTargets().Count;
            lvStrategies.BeginUpdate();
            lvStrategies.Items.Clear();
            for (int k = 0; k < all.Count; k++)
            {
                ListViewItem initItem = new ListViewItem(new string[]
                {
                    (k + 1) + ".",
                    all[k],
                    "—",
                    "—",
                    "—",
                    "—",
                    string.Format("0/{0} серверов", totalKeyTargets)
                });
                initItem.Tag = all[k];
                initItem.ForeColor = Theme.Current.TextSecondary;
                lvStrategies.Items.Add(initItem);
            }
            lvStrategies.EndUpdate();
            SetStatusText("Подбор стратегии…");

            Task.Run(async delegate
            {
                List<ProbeTarget> keyTargets = KeyTargets();
                List<CompareRow> rows = new List<CompareRow>();
                IsolatedPortSlot portSlot = new IsolatedPortSlot();

                try
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (token.IsCancellationRequested) break;
                        string name = all[i];
                        int rowIdx = i;
                        BeginUi(delegate
                        {
                            SetStatusText(string.Format("Тестирование ({0}/{1}): {2}", rowIdx + 1, all.Count, name));
                            if (rowIdx < lvStrategies.Items.Count)
                            {
                                ListViewItem live = lvStrategies.Items[rowIdx];
                                live.SubItems[2].Text = "…";
                                live.SubItems[3].Text = "…";
                                live.SubItems[4].Text = "…";
                                live.SubItems[5].Text = "—";
                                live.SubItems[6].Text = "проверка…";
                                live.ForeColor = Theme.Current.TextMuted;
                                live.EnsureVisible();
                            }
                        });

                        CompareRow finishedRow = null;
                        try
                        {
                            var probe = await RunIsolatedStrategyProbeAsync(name, keyTargets, portSlot, 700, token).ConfigureAwait(false);
                            if (probe.Results == null)
                            {
                                finishedRow = new CompareRow { Name = name, State = probe.FailedState ?? "не запустился" };
                                rows.Add(finishedRow);
                                continue;
                            }

                            List<ProbeResult> res = probe.Results;
                            lock (compareRowDetails) compareRowDetails[name] = res;

                            int okCount = 0, dcCnt = 0, dcTot = 0, ytCnt = 0, ytTot = 0;
                            long sumMs = 0;
                            int msCount = 0;
                            foreach (ProbeResult r in res)
                            {
                                bool good = ProbeReachable(r);
                                string grp = r.Target.Group ?? "";
                                if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { dcTot++; if (good) dcCnt++; }
                                else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) { ytTot++; if (good) ytCnt++; }

                                if (good)
                                {
                                    okCount++;
                                    long m = EffectivePingMs(r);
                                    if (m >= 0) { sumMs += m; msCount++; }
                                }
                            }
                            long avgMs = msCount > 0 ? sumMs / msCount : -1;
                            StrategyStats.Record(name, ytCnt, ytTot, dcCnt, dcTot, avgMs);
                            bool dcOk = dcCnt > 0;
                            bool ytOk = ytCnt > 0;
                            finishedRow = new CompareRow
                            {
                                Name = name,
                                Ok = dcOk && ytOk,
                                DiscordOk = dcOk,
                                YouTubeOk = ytOk,
                                OkCount = okCount,
                                AvgMs = avgMs,
                                State = string.Format("{0}/{1} серверов", okCount, keyTargets.Count)
                            };
                            rows.Add(finishedRow);
                        }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex)
                        {
                            finishedRow = new CompareRow { Name = name, State = "ошибка: " + ex.Message };
                            rows.Add(finishedRow);
                        }
                        finally
                        {
                            if (finishedRow != null)
                            {
                                CompareRow rSnap = finishedRow;
                                BeginUi(delegate
                                {
                                    if (rowIdx < lvStrategies.Items.Count)
                                    {
                                        ListViewItem it = lvStrategies.Items[rowIdx];
                                        it.SubItems[2].Text = rSnap.DiscordOk ? "OK" : "нет";
                                        it.SubItems[3].Text = rSnap.YouTubeOk ? "OK" : "нет";
                                        it.SubItems[4].Text = rSnap.AvgMs >= 0 ? rSnap.AvgMs + " мс" : "—";
                                        it.SubItems[5].Text = rSnap.StabilityText;
                                        it.SubItems[6].Text = rSnap.State;
                                        it.ForeColor = rSnap.Ok ? Theme.Current.Success : (rSnap.OkCount > 0 ? Theme.Current.Warning : Theme.Current.Danger);
                                    }
                                });
                            }
                        }
                    }

                    if (!token.IsCancellationRequested)
                    {
                        List<CompareRow> topCandidates = new List<CompareRow>();
                        foreach (CompareRow r in rows)
                        {
                            if (r.Ok) topCandidates.Add(r);
                        }
                        topCandidates.Sort(delegate(CompareRow a, CompareRow b)
                        {
                            int cnt = b.OkCount.CompareTo(a.OkCount);
                            if (cnt != 0) return cnt;
                            long pa = a.AvgMs < 0 ? long.MaxValue : a.AvgMs;
                            long pb = b.AvgMs < 0 ? long.MaxValue : b.AvgMs;
                            return pa.CompareTo(pb);
                        });
                        if (topCandidates.Count > 3)
                            topCandidates.RemoveRange(3, topCandidates.Count - 3);

                        const int TopStabilityRounds = 3;
                        for (int tIdx = 0; tIdx < topCandidates.Count; tIdx++)
                        {
                            if (token.IsCancellationRequested) break;
                            CompareRow cand = topCandidates[tIdx];
                            int candNo = tIdx + 1;
                            int candTotal = topCandidates.Count;
                            int listIdx = all.IndexOf(cand.Name);

                            try
                            {
                                StabilityCheckResult stab = await RunStabilityCheckAsync(
                                    cand.Name,
                                    keyTargets,
                                    portSlot,
                                    TopStabilityRounds,
                                    700,
                                    delegate(int cur, int tot)
                                    {
                                        BeginUi(delegate
                                        {
                                            SetStatusText(string.Format("Проверка стабильности ({0}/{1}): {2} — раунд {3}/{4}",
                                                candNo, candTotal, cand.Name, cur, tot));
                                            if (listIdx >= 0 && listIdx < lvStrategies.Items.Count)
                                                lvStrategies.Items[listIdx].SubItems[5].Text = string.Format("раунд {0}/{1}…", cur, tot);
                                        });
                                    },
                                    token).ConfigureAwait(false);

                                if (string.IsNullOrEmpty(stab.FailedState))
                                {
                                    cand.StabilityPct = stab.StabilityPct;
                                    cand.JitterMs = stab.JitterMs;
                                    if (stab.AvgMs >= 0) cand.AvgMs = stab.AvgMs;
                                    StrategyStats.RecordStability(cand.Name, stab.StabilityPct, stab.JitterMs, cand.AvgMs);
                                    if (stab.LastResults != null)
                                    {
                                        lock (compareRowDetails) compareRowDetails[cand.Name] = stab.LastResults;
                                    }
                                    if (stab.StabilityPct < 50) cand.Ok = false;

                                    BeginUi(delegate
                                    {
                                        if (listIdx >= 0 && listIdx < lvStrategies.Items.Count)
                                        {
                                            ListViewItem it = lvStrategies.Items[listIdx];
                                            it.SubItems[4].Text = cand.AvgMs >= 0 ? cand.AvgMs + " мс" : "—";
                                            it.SubItems[5].Text = cand.StabilityText;
                                            it.ForeColor = cand.Ok ? Theme.Current.Success : Theme.Current.Warning;
                                        }
                                    });
                                }
                            }
                            catch (OperationCanceledException) { break; }
                            catch { }
                        }
                    }

                    rows.Sort(delegate(CompareRow a, CompareRow b)
                    {
                        int both = b.Ok.CompareTo(a.Ok);
                        if (both != 0) return both;
                        int stabCmp = b.StabilityPct.CompareTo(a.StabilityPct);
                        if (stabCmp != 0) return stabCmp;
                        int cnt = b.OkCount.CompareTo(a.OkCount);
                        if (cnt != 0) return cnt;
                        long pa = a.AvgMs < 0 ? long.MaxValue : a.AvgMs;
                        long pb = b.AvgMs < 0 ? long.MaxValue : b.AvgMs;
                        int pingCmp = pa.CompareTo(pb);
                        if (pingCmp != 0) return pingCmp;
                        long ja = a.JitterMs < 0 ? long.MaxValue : a.JitterMs;
                        long jb = b.JitterMs < 0 ? long.MaxValue : b.JitterMs;
                        return ja.CompareTo(jb);
                    });
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (compareCts != null) { compareCts.Dispose(); compareCts = null; }
                        busy = false;
                        btnCompareRun.Enabled = true;
                        btnSmartSelect.Enabled = Zapret.HasActiveVersion;
                        btnCompareCancel.Enabled = false;
                        if (cmbCompareVersion != null) cmbCompareVersion.Enabled = compareVersionItems.Count > 0;

                        HashSet<string> tested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        lvStrategies.BeginUpdate();
                        lvStrategies.Items.Clear();
                        int rank = 1;
                        foreach (CompareRow r in rows)
                        {
                            tested.Add(r.Name);
                            ListViewItem it = new ListViewItem(new string[]
                            {
                                rank++ + ".",
                                r.Name,
                                r.DiscordOk ? "OK" : "нет",
                                r.YouTubeOk ? "OK" : "нет",
                                r.AvgMs >= 0 ? r.AvgMs + " мс" : "—",
                                r.StabilityText,
                                r.State
                            });
                            it.Tag = r.Name;
                            it.ForeColor = r.Ok ? Theme.Current.Success : (r.OkCount > 0 ? Theme.Current.Warning : Theme.Current.Danger);
                            lvStrategies.Items.Add(it);
                        }
                        foreach (string rem in all)
                        {
                            if (tested.Contains(rem)) continue;
                            ListViewItem it = new ListViewItem(new string[]
                            {
                                rank++ + ".",
                                rem,
                                "—",
                                "—",
                                "—",
                                "—",
                                string.Format("0/{0} серверов", keyTargets.Count)
                            });
                            it.Tag = rem;
                            it.ForeColor = Theme.Current.TextSecondary;
                            lvStrategies.Items.Add(it);
                        }
                        lvStrategies.EndUpdate();

                        if (rows.Count > 0)
                        {
                            lvStrategies.Items[0].Selected = true;
                            btnCompareApply.Enabled = true;
                            if (btnCompareStability != null) btnCompareStability.Enabled = true;
                        }

                        RefreshStrategies();
                        RefreshStatus();
                        CompareRow best = rows.Count > 0 ? rows[0] : null;
                        if (best != null && (best.Ok || best.OkCount > 0) && !token.IsCancellationRequested)
                        {
                            string bestInfo = best.AvgMs >= 0 ? best.AvgMs + " мс" : "";
                            if (best.StabilityPct >= 0)
                                bestInfo += (bestInfo.Length > 0 ? " • " : "") + "стабильность " + best.StabilityText;
                            SetStatusText("Лучшая стратегия: " + best.Name + (bestInfo.Length > 0 ? " (" + bestInfo + ")" : ""));
                            if (Confirm("Лучшая стратегия: " + best.Name +
                                "\nDiscord: " + (best.DiscordOk ? "доступен" : "нет") +
                                "   •   YouTube: " + (best.YouTubeOk ? "доступен" : "нет") +
                                (best.AvgMs >= 0 ? "\nСредний отклик: " + best.AvgMs + " мс" : "") +
                                "\n\nПрименить и запустить эту стратегию сейчас?"))
                            {
                                ApplyStrategyByName(best.Name);
                            }
                        }
                        else if (token.IsCancellationRequested)
                        {
                            SetStatusText("Автоподбор остановлен пользователем.");
                        }
                        else
                        {
                            SetStatusText("Автоподбор завершён — рабочая стратегия не найдена.");
                        }
                    });
                }
            });
        }

        void ApplySelectedBenchmarkedStrategy()
        {
            if (lvStrategies.SelectedItems.Count == 0) return;
            string name = lvStrategies.SelectedItems[0].Tag as string;
            if (!string.IsNullOrEmpty(name)) ApplyStrategyByName(name);
        }

        void ApplyStrategyByName(string name)
        {
            int idx = listStrategies.Items.IndexOf(name);
            if (idx >= 0) listStrategies.SelectedIndex = idx;
            Settings.Set("LastStrategy", name);
            Settings.SetBool("BypassDesired", true);
            RunTask(() => Zapret.StartBypass(name), "Запуск " + name);
        }

        List<ProbeTarget> KeyTargets()
        {
            List<ProbeTarget> l = new List<ProbeTarget>();
            foreach (ProbeTarget t in NetworkProbe.AllTargets())
            {
                string g = t.Group ?? "";
                if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)
                    || g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                    l.Add(t);
            }
            return l;
        }

        void RefreshCompareVersionCombo(List<ZapretVersionInfo> list = null)
        {
            if (cmbCompareVersion == null || cmbCompareVersion.IsDisposed) return;
            if (list == null) list = VersionManager.ListVersions();
            suppressCompareVersionEvent = true;
            try
            {
                compareVersionItems = list;
                cmbCompareVersion.Items.Clear();
                int activeIdx = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    ZapretVersionInfo v = list[i];
                    cmbCompareVersion.Items.Add("Zapret: " + v.DisplayName);
                    if (v.IsActive) activeIdx = i;
                }
                if (cmbCompareVersion.Items.Count == 0)
                {
                    cmbCompareVersion.Items.Add("Версия не выбрана");
                    cmbCompareVersion.SelectedIndex = 0;
                    cmbCompareVersion.Enabled = false;
                }
                else
                {
                    cmbCompareVersion.Enabled = !busy && compareCts == null;
                    cmbCompareVersion.SelectedIndex = activeIdx >= 0 ? activeIdx : 0;
                }
            }
            finally
            {
                suppressCompareVersionEvent = false;
            }
        }

        void OnCompareVersionChanged(object sender, EventArgs e)
        {
            if (suppressCompareVersionEvent || busy || compareCts != null) return;
            int idx = cmbCompareVersion.SelectedIndex;
            if (idx < 0 || idx >= compareVersionItems.Count) return;
            ZapretVersionInfo v = compareVersionItems[idx];
            if (v == null || v.IsActive) return;
            try
            {
                VersionManager.SelectVersion(v);
                lock (compareRowDetails) compareRowDetails.Clear();
                CloseCompareDetailPopup();
                LoadAllUiState();
                RefreshStatus();
                SetStatusText("Активная версия: " + v.DisplayName);
                Notify("Активная версия переключена на " + v.DisplayName, ToastKind.Success);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                RefreshCompareVersionCombo();
            }
        }

        void PopulateCompareStrategiesList()
        {
            if (lvStrategies == null || lvStrategies.IsDisposed || compareCts != null) return;
            List<string> strats = Zapret.HasActiveVersion
                ? StrategyStats.SortStrategies(Zapret.Strategies())
                : new List<string>();
            int totalServers = KeyTargets().Count;
            string currentSelected = lvStrategies.SelectedItems.Count > 0 ? lvStrategies.SelectedItems[0].Tag as string : null;

            lvStrategies.BeginUpdate();
            lvStrategies.Items.Clear();
            ThemePalette p = Theme.Current;
            for (int i = 0; i < strats.Count; i++)
            {
                string name = strats[i];
                StrategyStatEntry st = StrategyStats.Get(name);
                ListViewItem it;
                if (st != null && st.HasData)
                {
                    int tot = st.YouTubeTotal + st.DiscordTotal;
                    if (tot <= 0) tot = totalServers;
                    it = new ListViewItem(new string[]
                    {
                        (i + 1) + ".",
                        name,
                        st.DiscordOk > 0 ? "OK" : "нет",
                        st.YouTubeOk > 0 ? "OK" : "нет",
                        st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—",
                        st.FormatStability(),
                        string.Format("{0}/{1} серверов", st.TotalOk, tot)
                    });
                    it.ForeColor = st.BothWorking ? p.Success : (st.TotalOk > 0 ? p.Warning : p.Danger);
                }
                else
                {
                    it = new ListViewItem(new string[]
                    {
                        (i + 1) + ".",
                        name,
                        "—",
                        "—",
                        "—",
                        "—",
                        string.Format("0/{0} серверов", totalServers)
                    });
                    it.ForeColor = p.TextSecondary;
                }
                it.Tag = name;
                if (!string.IsNullOrEmpty(currentSelected) && string.Equals(name, currentSelected, StringComparison.OrdinalIgnoreCase))
                    it.Selected = true;
                lvStrategies.Items.Add(it);
            }
            lvStrategies.EndUpdate();
            bool hasSelected = lvStrategies.SelectedItems.Count > 0 && !busy;
            btnCompareApply.Enabled = hasSelected;
            if (btnCompareStability != null) btnCompareStability.Enabled = hasSelected;
        }

        void CloseCompareDetailPopup()
        {
            if (compareDetailPopup != null)
            {
                try { compareDetailPopup.Close(); compareDetailPopup.Dispose(); } catch { }
                compareDetailPopup = null;
            }
            compareDetailLastKey = null;
        }

        void OnCompareListMouseMove(object sender, MouseEventArgs e)
        {
            if (lvStrategies == null || lvStrategies.IsDisposed) return;
            ListViewHitTestInfo hit = lvStrategies.HitTest(e.Location);
            if (hit.Item == null || hit.SubItem == null || hit.Item.SubItems.Count < 6)
            {
                CloseCompareDetailPopup();
                return;
            }

            if (hit.SubItem != hit.Item.SubItems[5])
            {
                CloseCompareDetailPopup();
                return;
            }

            string stratName = hit.Item.Tag as string;
            string cellText = (hit.SubItem.Text ?? "").Trim();
            if (string.IsNullOrEmpty(stratName) || cellText.Length == 0)
            {
                CloseCompareDetailPopup();
                return;
            }

            string key = stratName + "|" + cellText;
            if (compareDetailLastKey == key && compareDetailPopup != null && !compareDetailPopup.IsDisposed)
                return;

            CloseCompareDetailPopup();
            compareDetailLastKey = key;

            List<ProbeResult> details = null;
            lock (compareRowDetails)
            {
                compareRowDetails.TryGetValue(stratName, out details);
            }

            string title = stratName + " — " + cellText;
            StringBuilder sb = new StringBuilder();
            if (details != null && details.Count > 0)
            {
                foreach (ProbeResult r in details)
                {
                    if (r == null || r.Target == null) continue;
                    bool good = ProbeReachable(r);
                    long ms = EffectivePingMs(r);
                    sb.Append("• ").Append(r.Target.Name).Append(" — ");
                    if (good)
                        sb.Append(ms >= 0 ? (ms + " мс") : "OK");
                    else
                        sb.Append(string.IsNullOrWhiteSpace(r.Detail) ? "нет ответа" : r.Detail);
                    sb.Append('\n');
                }
            }
            else
            {
                StrategyStatEntry st = StrategyStats.Get(stratName);
                if (st != null && st.HasData)
                {
                    sb.Append("Сохранённый результат (").Append(st.TestedAt.ToString("dd.MM HH:mm")).Append("):\n");
                    sb.Append("• Discord: ").Append(st.DiscordOk).Append('/').Append(st.DiscordTotal).Append('\n');
                    sb.Append("• YouTube: ").Append(st.YouTubeOk).Append('/').Append(st.YouTubeTotal).Append('\n');
                    sb.Append("• Средний пинг: ").Append(st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—").Append("\n\n");
                    sb.Append("Нажмите «Протестировать стратегии», чтобы увидеть пинг по каждому серверу.");
                }
                else
                {
                    sb.Append("Стратегия ещё не проверялась.\nПроверяемые серверы:\n");
                    foreach (ProbeTarget t in KeyTargets())
                        sb.Append("• ").Append(t.Name).Append(" — не проверен\n");
                }
            }

            string body = sb.ToString().TrimEnd('\r', '\n');
            compareDetailPopup = new HelpTooltipPopup(title, body);

            Rectangle cell = hit.SubItem.Bounds;
            Point pt = lvStrategies.PointToScreen(new Point(cell.Left, cell.Bottom + 4));
            Rectangle wa = Screen.FromControl(lvStrategies).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(pt.X, wa.Right - compareDetailPopup.Width - 8));
            int y = pt.Y;
            if (y + compareDetailPopup.Height > wa.Bottom - 8)
                y = lvStrategies.PointToScreen(new Point(cell.Left, cell.Top)).Y - compareDetailPopup.Height - 4;
            if (y < wa.Top + 8) y = wa.Top + 8;

            compareDetailPopup.ShowNoActivateAt(new Point(x, y));
        }

        ZapretVersionInfo SelectedVersionInfo()
        {
            if (lvVersions.SelectedItems.Count == 0) return null;
            return lvVersions.SelectedItems[0].Tag as ZapretVersionInfo;
        }
    }
}
