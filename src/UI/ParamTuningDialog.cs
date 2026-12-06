using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class ParamTuningDialog : Form
    {
        readonly string strategyName;
        readonly List<ProbeTarget> allTargets;
        readonly List<ProbeTarget> youtubeTargets = new List<ProbeTarget>();
        readonly List<ProbeTarget> discordTargets = new List<ProbeTarget>();
        readonly List<ProbeTarget> combinedTargets = new List<ProbeTarget>();

        readonly Label lblStep;
        readonly ProgressBar pb;
        readonly ListView lv;
        readonly Label lblSummary;
        readonly Button btnStop;
        readonly Button btnApply;
        readonly Button btnCancel;

        CancellationTokenSource cts;
        bool running;

        string origIpset;
        string origYtWs;
        byte[] origDiscordFakeBytes;
        string origDiscordFakePath;

        public string BestIpset { get; private set; }
        public string BestYoutubeWs { get; private set; }
        public string BestDiscordFake { get; private set; }

        public ParamTuningDialog(string strategy, IList<ProbeTarget> targets)
        {
            strategyName = strategy;
            allTargets = targets != null ? new List<ProbeTarget>(targets) : NetworkProbe.AllTargets();
            foreach (ProbeTarget t in allTargets)
            {
                if (t == null || t.PingOnly) continue;
                string g = t.Group ?? "";
                if (g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                {
                    youtubeTargets.Add(t);
                    if (t.Name == "YouTubeWeb" || t.Name == "YouTubeVideoRedirect")
                        combinedTargets.Add(t);
                }
                else if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                {
                    discordTargets.Add(t);
                    if (t.Name == "DiscordMain" || t.Name == "DiscordGateway" || t.Name == "DiscordCDN")
                        combinedTargets.Add(t);
                }
            }
            if (combinedTargets.Count == 0)
            {
                foreach (ProbeTarget t in allTargets)
                    if (!t.PingOnly && combinedTargets.Count < 6) combinedTargets.Add(t);
            }

            ThemePalette p = Theme.Current;

            Text = "Подбор параметров — " + strategyName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(620, 470);
            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            Font = new Font("Segoe UI", 9.2f);
            DoubleBuffered = true;
            HandleCreated += delegate { Theme.ApplyTitleBar(this, Theme.Current); };

            Label lblTitle = new Label
            {
                Text = "Пошаговый подбор параметров",
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Location = new Point(20, 14),
                AutoSize = true
            };

            lblStep = new Label
            {
                Text = "Стратегия: " + strategyName + " — подготовка…",
                Font = new Font("Segoe UI", 8.9f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                Location = new Point(20, 42),
                Size = new Size(580, 20),
                AutoEllipsis = true
            };

            pb = new ProgressBar
            {
                Location = new Point(20, 68),
                Size = new Size(580, 10),
                Style = ProgressBarStyle.Continuous,
                Minimum = 0,
                Maximum = 100
            };

            lv = new ListView
            {
                Location = new Point(20, 88),
                Size = new Size(580, 266),
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                BorderStyle = BorderStyle.FixedSingle,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BackColor = p.BgInput,
                ForeColor = p.TextPrimary
            };
            lv.Columns.Add("Этап", 96);
            lv.Columns.Add("Параметр", 204);
            lv.Columns.Add("Результат", 184);
            lv.Columns.Add("Задержка", 74);
            Theme.ConfigureThemedListView(lv);

            lblSummary = new Label
            {
                Text = "Идёт изолированная проверка без разрыва текущего подключения…",
                Font = new Font("Segoe UI Semibold", 8.9f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                Location = new Point(20, 362),
                Size = new Size(580, 38)
            };

            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = p.BgSidebar
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border, 1f))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            btnStop = Theme.CreateButton("Остановить");
            btnStop.Size = new Size(116, 34);
            btnStop.Location = new Point(20, 11);
            btnStop.Click += delegate { if (cts != null) cts.Cancel(); };

            btnCancel = Theme.CreateButton("Отмена");
            btnCancel.Size = new Size(104, 34);
            btnCancel.Location = new Point(318, 11);
            btnCancel.Click += delegate
            {
                if (cts != null) cts.Cancel();
                DialogResult = DialogResult.Cancel;
                Close();
            };

            btnApply = Theme.CreateButton("Применить", primary: true);
            btnApply.Size = new Size(170, 34);
            btnApply.Location = new Point(430, 11);
            btnApply.Enabled = false;
            btnApply.Click += delegate
            {
                ApplyWinningSettings();
                DialogResult = DialogResult.OK;
                Close();
            };

            footer.Controls.Add(btnStop);
            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnApply);

            Controls.Add(lblTitle);
            Controls.Add(lblStep);
            Controls.Add(pb);
            Controls.Add(lv);
            Controls.Add(lblSummary);
            Controls.Add(footer);

            Shown += delegate { StartTuning(); };
            FormClosing += delegate
            {
                if (cts != null) cts.Cancel();
                Zapret.KillAllIsolatedTestProcesses();
            };
        }

        void CaptureOriginalSnapshot()
        {
            origIpset = Zapret.IpsetStatus();
            origYtWs = Zapret.IsV2 ? Zapret.LoadYoutubeWsMode() : null;
            origDiscordFakePath = string.IsNullOrEmpty(Zapret.Bin) ? null : Path.Combine(Zapret.Bin, "ACTIVE_DISCORD_UDP.bin");
            try
            {
                if (!string.IsNullOrEmpty(origDiscordFakePath) && File.Exists(origDiscordFakePath))
                    origDiscordFakeBytes = File.ReadAllBytes(origDiscordFakePath);
            }
            catch { origDiscordFakeBytes = null; }
        }

        void RestoreOriginalSnapshot()
        {
            try
            {
                if (!string.IsNullOrEmpty(origIpset))
                    Zapret.SetIpset(origIpset);
            }
            catch { }
            try
            {
                if (Zapret.IsV2 && !string.IsNullOrEmpty(origYtWs))
                    Zapret.SaveYoutubeWsMode(origYtWs);
            }
            catch { }
            try
            {
                if (!string.IsNullOrEmpty(origDiscordFakePath) && origDiscordFakeBytes != null && origDiscordFakeBytes.Length > 0)
                    File.WriteAllBytes(origDiscordFakePath, origDiscordFakeBytes);
            }
            catch { }
        }

        void ApplyWinningSettings()
        {
            if (!string.IsNullOrEmpty(BestIpset))
                Zapret.SetIpset(BestIpset);
            if (Zapret.IsV2 && !string.IsNullOrEmpty(BestYoutubeWs))
                Zapret.SaveYoutubeWsMode(BestYoutubeWs);
            if (!string.IsNullOrEmpty(BestDiscordFake))
                Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", BestDiscordFake);
        }

        public static List<string> FilterUdpFakeCandidates(IList<string> allFakes)
        {
            List<string> result = new List<string>();
            if (allFakes == null || allFakes.Count == 0) return result;

            List<string> udpOnly = new List<string>();
            List<string> fallbackNonActive = new List<string>();
            HashSet<string> seenInput = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string raw in allFakes)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string name = raw.Trim();
                if (!seenInput.Add(name)) continue;
                if (name.StartsWith("ACTIVE_", StringComparison.OrdinalIgnoreCase)) continue;

                fallbackNonActive.Add(name);
                if (name.StartsWith("tls_", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("http_", StringComparison.OrdinalIgnoreCase))
                    continue;

                udpOnly.Add(name);
            }

            List<string> pool = udpOnly.Count > 0 ? udpOnly : fallbackNonActive;
            if (pool.Count == 0) return result;

            string[] preferred = new[]
            {
                "quic_initial_www_google_com",
                "quic_initial_www_google_com_2",
                "quic_initial_www_google_com_3",
                "quic_initial_rutube_ru",
                "quic_initial_5ka_ru",
                "quic_initial_4pda_to",
                "stun",
                "stun2"
            };

            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string pref in preferred)
            {
                foreach (string cand in pool)
                {
                    if (string.Equals(cand, pref, StringComparison.OrdinalIgnoreCase) && added.Add(cand))
                        result.Add(cand);
                }
            }

            List<string> remaining = new List<string>();
            foreach (string cand in pool)
            {
                if (added.Add(cand))
                    remaining.Add(cand);
            }
            remaining.Sort(StringComparer.OrdinalIgnoreCase);
            result.AddRange(remaining);

            return result;
        }

        List<string> SelectFakeCandidates()
        {
            return FilterUdpFakeCandidates(Zapret.FakeFiles());
        }

        void Ui(Action action)
        {
            if (IsDisposed) return;
            try { BeginInvoke(action); } catch { }
        }

        void AddRow(string stage, string param, string result, string latency, Color color)
        {
            Ui(delegate
            {
                ListViewItem it = new ListViewItem(new[] { stage, param, result, latency });
                it.ForeColor = color;
                lv.Items.Add(it);
                it.EnsureVisible();
            });
        }

        sealed class TuningPortRange
        {
            public int Start;
            public int End;
        }

        async Task<(int OkCount, int TotalCount, long AvgMs, bool VoiceOk, int VoiceReplies, int VoiceSent, long VoiceMs, bool UsedFallbackStun, string Error)> RunOneIsolatedTest(
            IList<ProbeTarget> targets, bool testVoiceUdp, DiscordVoiceEndpointInfo voiceEp, int portStart, int portEnd, CancellationToken token)
        {
            Process proc = null;
            try
            {
                proc = Zapret.StartIsolatedTestProcess(strategyName, portStart, portEnd);
                if (proc == null) return (0, targets.Count, -1, false, 0, 0, -1, false, "не запустился");
                await Task.Delay(650, token).ConfigureAwait(false);
                if (proc.HasExited) return (0, targets.Count, -1, false, 0, 0, -1, false, "ошибка запуска");

                Task<List<ProbeResult>> httpTask = NetworkProbe.QuickIsolatedAsync(targets, portStart, portEnd, token);
                bool hasVoiceEp = voiceEp != null && voiceEp.HasVoiceUdp;
                Task<(bool Ok, int Replies, int Sent, long AvgMs, bool UsedFallbackStun, string Detail)> voiceTask = testVoiceUdp
                    ? NetworkProbe.ProbeDiscordVoiceUdpIsolatedAsync(
                        portStart,
                        portEnd,
                        hasVoiceEp ? voiceEp.VoiceIp : null,
                        hasVoiceEp ? voiceEp.VoicePort : 0,
                        packets: 3,
                        delayMs: 350,
                        token: token)
                    : Task.FromResult((false, 0, 0, -1L, false, ""));

                await Task.WhenAll(httpTask, voiceTask).ConfigureAwait(false);
                List<ProbeResult> res = httpTask.Result;
                var voice = voiceTask.Result;

                int ok = 0;
                long sumMs = 0;
                int msCnt = 0;
                foreach (ProbeResult r in res)
                {
                    bool good = r.Target.PingOnly ? r.PingOk : r.HttpOk;
                    if (good)
                    {
                        ok++;
                        long m = r.HttpMs >= 0 ? r.HttpMs : r.PingMs;
                        if (m >= 0) { sumMs += m; msCnt++; }
                    }
                }
                return (ok, targets.Count, msCnt > 0 ? sumMs / msCnt : -1, voice.Ok, voice.Replies, voice.Sent, voice.AvgMs, voice.UsedFallbackStun, null);
            }
            catch (IsolatedPortExhaustedException)
            {
                return (0, targets.Count, -1, false, 0, 0, -1, false, "порты заняты");
            }
            finally
            {
                Zapret.UnregisterAndKillIsolatedTestProcess(proc);
            }
        }

        async Task<(int OkCount, int TotalCount, long AvgMs, bool VoiceOk, int VoiceReplies, int VoiceSent, long VoiceMs, bool UsedFallbackStun, string Error)> RunTuningProbeAsync(
            IList<ProbeTarget> targets, bool testVoiceUdp, DiscordVoiceEndpointInfo voiceEp, TuningPortRange portRange, CancellationToken token)
        {
            const int MinFree = 24;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!NetworkProbe.HasEnoughFreePorts(portRange.Start, portRange.End, MinFree))
                {
                    var nextRange = NetworkProbe.FindFreePortRange(100, portRange.Start + 100, MinFree, excludeStart: portRange.Start);
                    portRange.Start = nextRange.Start;
                    portRange.End = nextRange.End;
                }

                var r = await RunOneIsolatedTest(targets, testVoiceUdp, voiceEp, portRange.Start, portRange.End, token).ConfigureAwait(false);
                if (r.Error != "порты заняты" || attempt == 1)
                    return r;

                int oldStart = portRange.Start;
                var rotated = NetworkProbe.FindFreePortRange(100, oldStart + 100, MinFree, excludeStart: oldStart);
                portRange.Start = rotated.Start;
                portRange.End = rotated.End;
            }
            return (0, targets.Count, -1, false, 0, 0, -1, false, "порты заняты");
        }

        void StartTuning()
        {
            if (running) return;
            running = true;
            cts = new CancellationTokenSource();
            CancellationToken token = cts.Token;

            Task.Run(async delegate
            {
                CaptureOriginalSnapshot();
                string[] ipsetModes = new[] { "loaded", "none", "any" };
                string[] ytModes = Zapret.IsV2 ? Zapret.YoutubeWsModes : Array.Empty<string>();
                List<string> fakeCandidates = SelectFakeCandidates();
                int totalSteps = ipsetModes.Length + ytModes.Length + fakeCandidates.Count;
                int doneSteps = 0;

                try
                {
                    DiscordVoiceEndpointInfo voiceEp = SmartWatchdog.FindRecentDiscordVoiceEndpoint();
                    if (voiceEp.HasVoiceUdp)
                        Log.Write(string.Format("Подбор параметров «{0}»: голосовой сервер Discord {1}:{2}.", strategyName, voiceEp.VoiceIp, voiceEp.VoicePort), LogKind.Info);
                    else
                        Log.Write(string.Format("Подбор параметров «{0}»: лог Discord Voice не найден, UDP-тест через STUN.", strategyName), LogKind.Warn);

                    bool bypassUnisolated = Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated();
                    Ui(delegate
                    {
                        if (bypassUnisolated)
                        {
                            lblSummary.Text = "Внимание: основной обход не изолирован — перезапустите его на вкладке «Обход» для точного подбора.";
                            lblSummary.ForeColor = Theme.Current.Warning;
                        }
                        else if (voiceEp.HasVoiceUdp)
                        {
                            lblSummary.Text = string.Format("Изолированная проверка • голос Discord: {0}:{1}", voiceEp.VoiceIp, voiceEp.VoicePort);
                        }
                        else
                        {
                            lblSummary.Text = "Лог Discord Voice не найден — UDP-тест через STUN (зайдите в голосовой канал Discord для точного подбора).";
                        }
                    });

                    var range = NetworkProbe.FindFreePortRange(100, 58200, 24);
                    TuningPortRange portRange = new TuningPortRange { Start = range.Start, End = range.End };

                    string bestIpset = origIpset;
                    int bestIpsetScore = -1;
                    long bestIpsetMs = long.MaxValue;

                    foreach (string mode in ipsetModes)
                    {
                        token.ThrowIfCancellationRequested();
                        Ui(delegate { lblStep.Text = "Шаг 1/3 — IPSet-фильтр: " + mode + "…"; });
                        Zapret.SetIpset(mode);

                        var r = await RunTuningProbeAsync(combinedTargets, true, voiceEp, portRange, token).ConfigureAwait(false);
                        doneSteps++;
                        int pct = totalSteps > 0 ? (doneSteps * 100) / totalSteps : 100;
                        Ui(delegate { pb.Value = Math.Min(100, pct); });

                        int score = r.OkCount * 10 + r.VoiceReplies * 15;
                        long ms = r.AvgMs >= 0 ? r.AvgMs : long.MaxValue;
                        if (r.Error == null && (score > bestIpsetScore || (score == bestIpsetScore && ms < bestIpsetMs)))
                        {
                            bestIpsetScore = score;
                            bestIpsetMs = ms;
                            bestIpset = mode;
                        }

                        string resText;
                        if (r.Error != null)
                            resText = r.Error;
                        else if (!r.UsedFallbackStun)
                            resText = string.Format("{0}/{1} • Голос {2}/{3}", r.OkCount, r.TotalCount, r.VoiceReplies, r.VoiceSent);
                        else
                            resText = string.Format("{0}/{1} • STUN: {2}", r.OkCount, r.TotalCount, r.VoiceOk ? "OK" : "нет");

                        Color col = r.Error != null
                            ? Theme.Current.Danger
                            : (r.OkCount == r.TotalCount && r.VoiceOk
                                ? Theme.Current.Success
                                : (r.OkCount > 0 || r.VoiceReplies > 0 ? Theme.Current.Warning : Theme.Current.Danger));
                        AddRow("IPSet", mode, resText, r.AvgMs >= 0 ? r.AvgMs + " мс" : "—", col);
                    }
                    BestIpset = bestIpset;
                    Zapret.SetIpset(bestIpset);

                    if (ytModes.Length > 0 && youtubeTargets.Count > 0)
                    {
                        string bestYt = origYtWs;
                        int bestYtOk = -1;
                        long bestYtMs = long.MaxValue;

                        foreach (string mode in ytModes)
                        {
                            token.ThrowIfCancellationRequested();
                            Ui(delegate { lblStep.Text = "Шаг 2/3 — YouTube WS: " + mode + "…"; });
                            Zapret.SaveYoutubeWsMode(mode);

                            var r = await RunTuningProbeAsync(youtubeTargets, false, voiceEp, portRange, token).ConfigureAwait(false);
                            doneSteps++;
                            int pct = totalSteps > 0 ? (doneSteps * 100) / totalSteps : 100;
                            Ui(delegate { pb.Value = Math.Min(100, pct); });

                            long ms = r.AvgMs >= 0 ? r.AvgMs : long.MaxValue;
                            if (r.Error == null && (r.OkCount > bestYtOk || (r.OkCount == bestYtOk && ms < bestYtMs)))
                            {
                                bestYtOk = r.OkCount;
                                bestYtMs = ms;
                                bestYt = mode;
                            }

                            string resText = r.Error ?? string.Format("YouTube: {0}/{1}", r.OkCount, r.TotalCount);
                            Color col = r.Error != null ? Theme.Current.Danger : (r.OkCount == r.TotalCount ? Theme.Current.Success : (r.OkCount > 0 ? Theme.Current.Warning : Theme.Current.Danger));
                            AddRow("YouTube WS", mode, resText, r.AvgMs >= 0 ? r.AvgMs + " мс" : "—", col);
                        }
                        BestYoutubeWs = bestYt;
                        Zapret.SaveYoutubeWsMode(bestYt);
                    }

                    if (fakeCandidates.Count > 0 && discordTargets.Count > 0)
                    {
                        string bestFake = fakeCandidates[0];
                        int bestFakeScore = -1;
                        long bestFakeMs = long.MaxValue;

                        for (int fi = 0; fi < fakeCandidates.Count; fi++)
                        {
                            string fake = fakeCandidates[fi];
                            token.ThrowIfCancellationRequested();
                            Ui(delegate { lblStep.Text = string.Format("Шаг 3/3 — Discord UDP fake ({0}/{1}): {2}…", fi + 1, fakeCandidates.Count, fake); });
                            Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", fake);

                            var r = await RunTuningProbeAsync(discordTargets, true, voiceEp, portRange, token).ConfigureAwait(false);
                            doneSteps++;
                            int pct = totalSteps > 0 ? (doneSteps * 100) / totalSteps : 100;
                            Ui(delegate { pb.Value = Math.Min(100, pct); });

                            int score = r.VoiceReplies * 100 + (r.VoiceOk ? 50 : 0) + r.OkCount * 10;
                            long ms = r.VoiceReplies > 0 && r.VoiceMs >= 0 ? r.VoiceMs : (r.AvgMs >= 0 ? r.AvgMs : long.MaxValue);
                            if (r.Error == null && (score > bestFakeScore || (score == bestFakeScore && ms < bestFakeMs)))
                            {
                                bestFakeScore = score;
                                bestFakeMs = ms;
                                bestFake = fake;
                            }

                            string resText;
                            if (r.Error != null)
                                resText = r.Error;
                            else if (!r.UsedFallbackStun)
                                resText = string.Format("Голос UDP: {0}/{1} • DC {2}/{3}", r.VoiceReplies, r.VoiceSent, r.OkCount, r.TotalCount);
                            else
                                resText = string.Format("STUN: {0} • DC {1}/{2}", r.VoiceOk ? "OK" : "нет", r.OkCount, r.TotalCount);

                            long showMs = r.VoiceReplies > 0 && r.VoiceMs >= 0 ? r.VoiceMs : r.AvgMs;
                            Color col = r.Error != null
                                ? Theme.Current.Danger
                                : (r.VoiceOk && r.OkCount > 0
                                    ? Theme.Current.Success
                                    : (r.VoiceReplies > 0 || r.OkCount > 0 ? Theme.Current.Warning : Theme.Current.Danger));
                            AddRow("Discord UDP", fake, resText, showMs >= 0 ? showMs + " мс" : "—", col);
                        }
                        BestDiscordFake = bestFake;
                    }

                    RestoreOriginalSnapshot();

                    Ui(delegate
                    {
                        pb.Value = 100;
                        lblStep.Text = "Подбор завершён!";
                        string parts = "IPSet: " + (BestIpset ?? "—");
                        if (!string.IsNullOrEmpty(BestYoutubeWs)) parts += "  •  YouTube WS: " + BestYoutubeWs;
                        if (!string.IsNullOrEmpty(BestDiscordFake)) parts += "  •  Discord UDP: " + BestDiscordFake;
                        lblSummary.Text = "Лучшая комбинация: " + parts;
                        lblSummary.ForeColor = Theme.Current.Success;
                        btnStop.Enabled = false;
                        btnApply.Enabled = true;
                    });
                }
                catch (OperationCanceledException)
                {
                    RestoreOriginalSnapshot();
                    Ui(delegate
                    {
                        lblStep.Text = "Подбор остановлен — прежние настройки сохранены.";
                        lblSummary.Text = "Изменения отменены.";
                        btnStop.Enabled = false;
                    });
                }
                catch (Exception ex)
                {
                    RestoreOriginalSnapshot();
                    Ui(delegate
                    {
                        lblStep.Text = "Ошибка подбора параметров";
                        lblSummary.Text = ex.Message;
                        lblSummary.ForeColor = Theme.Current.Danger;
                        btnStop.Enabled = false;
                    });
                }
                finally
                {
                    running = false;
                }
            });
        }
    }
}
