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
        public bool FinalVerificationPassed { get; private set; }

        public sealed class TuningProbeOutcome
        {
            public int OkCount;
            public int TotalCount;
            public long AvgMs;
            public bool VoiceOk;
            public int VoiceReplies;
            public int VoiceSent;
            public long VoiceMs;
            public bool UsedFallbackStun;
            public string Error;
        }

        public static bool IsIpsetCandidateViable(TuningProbeOutcome r)
        {
            return r != null && r.Error == null && (r.OkCount > 0 || (!r.UsedFallbackStun && r.VoiceReplies > 0));
        }

        public static int ScoreIpsetCandidate(TuningProbeOutcome r)
        {
            if (!IsIpsetCandidateViable(r)) return 0;
            int realVoice = r.UsedFallbackStun ? 0 : r.VoiceReplies;
            return r.OkCount * 10 + realVoice * 15;
        }

        public static bool IsYoutubeWsCandidateViable(TuningProbeOutcome r)
        {
            return r != null && r.Error == null && r.OkCount > 0;
        }

        public static int ScoreYoutubeWsCandidate(TuningProbeOutcome r)
        {
            return IsYoutubeWsCandidateViable(r) ? r.OkCount * 10 : 0;
        }

        public static bool IsDiscordFakeCandidateViable(TuningProbeOutcome r)
        {
            return r != null && r.Error == null && !r.UsedFallbackStun && r.VoiceReplies > 0;
        }

        public static int ScoreDiscordFakeCandidate(TuningProbeOutcome r)
        {
            if (!IsDiscordFakeCandidateViable(r)) return 0;
            int fullReplyBonus = (r.VoiceSent > 0 && r.VoiceReplies >= r.VoiceSent) ? 50 : 0;
            return r.VoiceReplies * 100 + fullReplyBonus + r.OkCount * 10;
        }

        public static bool IsBetterCandidate(int score, long ms, int bestScore, long bestMs)
        {
            if (score <= 0) return false;
            if (score > bestScore) return true;
            return score == bestScore && ms < bestMs;
        }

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
            SuspendLayout();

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
            Theme.AttachFadeIn(this, 150);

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

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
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
                {
                    string tmp = origDiscordFakePath + ".tmp." + Guid.NewGuid().ToString("N");
                    try
                    {
                        File.WriteAllBytes(tmp, origDiscordFakeBytes);
                        File.Move(tmp, origDiscordFakePath, true);
                    }
                    catch
                    {
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                        throw;
                    }
                }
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

        async Task<TuningProbeOutcome> RunOneIsolatedTest(
            IList<ProbeTarget> targets, bool testVoiceUdp, DiscordVoiceEndpointInfo voiceEp, int portStart, int portEnd, CancellationToken token)
        {
            Process proc = null;
            try
            {
                proc = Zapret.StartIsolatedTestProcess(strategyName, portStart, portEnd);
                if (proc == null)
                    return new TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "не запустился" };
                await Task.Delay(650, token).ConfigureAwait(false);
                if (proc.HasExited)
                    return new TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "ошибка запуска" };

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
                return new TuningProbeOutcome
                {
                    OkCount = ok,
                    TotalCount = targets.Count,
                    AvgMs = msCnt > 0 ? sumMs / msCnt : -1,
                    VoiceOk = voice.Ok,
                    VoiceReplies = voice.Replies,
                    VoiceSent = voice.Sent,
                    VoiceMs = voice.AvgMs,
                    UsedFallbackStun = voice.UsedFallbackStun,
                    Error = null
                };
            }
            catch (IsolatedPortExhaustedException)
            {
                return new TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "порты заняты" };
            }
            finally
            {
                Zapret.UnregisterAndKillIsolatedTestProcess(proc);
            }
        }

        async Task<TuningProbeOutcome> RunTuningProbeAsync(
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

                TuningProbeOutcome r = await RunOneIsolatedTest(targets, testVoiceUdp, voiceEp, portRange.Start, portRange.End, token).ConfigureAwait(false);
                if (r.Error != "порты заняты" || attempt == 1)
                    return r;

                int oldStart = portRange.Start;
                var rotated = NetworkProbe.FindFreePortRange(100, oldStart + 100, MinFree, excludeStart: oldStart);
                portRange.Start = rotated.Start;
                portRange.End = rotated.End;
            }
            return new TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "порты заняты" };
        }

        void StartTuning()
        {
            if (running) return;
            running = true;
            cts = new CancellationTokenSource();
            CancellationToken token = cts.Token;
            BestIpset = null;
            BestYoutubeWs = null;
            BestDiscordFake = null;
            FinalVerificationPassed = false;

            Task.Run(async delegate
            {
                CaptureOriginalSnapshot();
                string[] ipsetModes = new[] { "loaded", "none", "any" };
                string[] ytModes = Zapret.IsV2 ? Zapret.YoutubeWsModes : Array.Empty<string>();
                List<string> fakeCandidates = SelectFakeCandidates();
                int doneSteps = 0;

                try
                {
                    DiscordVoiceEndpointInfo voiceEp = SmartWatchdog.FindRecentDiscordVoiceEndpoint();
                    bool hasVoiceEp = voiceEp != null && voiceEp.HasVoiceUdp;
                    int fakeSteps = (hasVoiceEp && discordTargets.Count > 0) ? fakeCandidates.Count : 0;
                    int totalSteps = Math.Max(1, ipsetModes.Length + (youtubeTargets.Count > 0 ? ytModes.Length : 0) + fakeSteps + 1);

                    if (hasVoiceEp)
                        Log.Write(string.Format("Подбор параметров «{0}»: голосовой сервер Discord {1}:{2}.", strategyName, voiceEp.VoiceIp, voiceEp.VoicePort), LogKind.Info);
                    else
                        Log.Write(string.Format("Подбор параметров «{0}»: лог Discord Voice не найден — UDP-тест через STUN (Fake Discord UDP не оценивается).", strategyName), LogKind.Warn);

                    bool bypassUnisolated = Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated();
                    Ui(delegate
                    {
                        if (bypassUnisolated)
                        {
                            lblSummary.Text = "Внимание: основной обход не изолирован — перезапустите его на вкладке «Обход» для точного подбора.";
                            lblSummary.ForeColor = Theme.Current.Warning;
                        }
                        else if (hasVoiceEp)
                        {
                            lblSummary.Text = string.Format("Изолированная проверка • голос Discord: {0}:{1}", voiceEp.VoiceIp, voiceEp.VoicePort);
                        }
                        else
                        {
                            lblSummary.Text = "Лог Discord Voice не найден — зайдите в голосовой канал Discord для точного подбора UDP Fake.";
                        }
                    });

                    var range = NetworkProbe.FindFreePortRange(100, 58200, 24);
                    TuningPortRange portRange = new TuningPortRange { Start = range.Start, End = range.End };

                    string bestIpset = null;
                    int bestIpsetScore = 0;
                    long bestIpsetMs = long.MaxValue;

                    foreach (string mode in ipsetModes)
                    {
                        token.ThrowIfCancellationRequested();
                        Ui(delegate { lblStep.Text = "Шаг 1/4 — IPSet-фильтр: " + mode + "…"; });
                        Zapret.SetIpset(mode);

                        TuningProbeOutcome r = await RunTuningProbeAsync(combinedTargets, true, voiceEp, portRange, token).ConfigureAwait(false);
                        doneSteps++;
                        int pct = (doneSteps * 100) / totalSteps;
                        Ui(delegate { pb.Value = Math.Min(100, pct); });

                        int score = ScoreIpsetCandidate(r);
                        long ms = r.AvgMs >= 0 ? r.AvgMs : long.MaxValue;
                        if (IsBetterCandidate(score, ms, bestIpsetScore, bestIpsetMs))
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

                        bool ipsetFull = r.OkCount == r.TotalCount && (!hasVoiceEp || (!r.UsedFallbackStun && r.VoiceReplies > 0));
                        Color col = (r.Error != null || !IsIpsetCandidateViable(r))
                            ? Theme.Current.Danger
                            : (ipsetFull ? Theme.Current.Success : Theme.Current.Warning);
                        AddRow("IPSet", mode, resText, r.AvgMs >= 0 ? r.AvgMs + " мс" : "—", col);
                    }
                    BestIpset = bestIpset;
                    if (!string.IsNullOrEmpty(bestIpset))
                        Zapret.SetIpset(bestIpset);
                    else if (!string.IsNullOrEmpty(origIpset))
                        Zapret.SetIpset(origIpset);

                    if (ytModes.Length > 0 && youtubeTargets.Count > 0)
                    {
                        string bestYt = null;
                        int bestYtScore = 0;
                        long bestYtMs = long.MaxValue;

                        foreach (string mode in ytModes)
                        {
                            token.ThrowIfCancellationRequested();
                            Ui(delegate { lblStep.Text = "Шаг 2/4 — YouTube WS: " + mode + "…"; });
                            Zapret.SaveYoutubeWsMode(mode);

                            TuningProbeOutcome r = await RunTuningProbeAsync(youtubeTargets, false, voiceEp, portRange, token).ConfigureAwait(false);
                            doneSteps++;
                            int pct = (doneSteps * 100) / totalSteps;
                            Ui(delegate { pb.Value = Math.Min(100, pct); });

                            int score = ScoreYoutubeWsCandidate(r);
                            long ms = r.AvgMs >= 0 ? r.AvgMs : long.MaxValue;
                            if (IsBetterCandidate(score, ms, bestYtScore, bestYtMs))
                            {
                                bestYtScore = score;
                                bestYtMs = ms;
                                bestYt = mode;
                            }

                            string resText = r.Error ?? string.Format("YouTube: {0}/{1}", r.OkCount, r.TotalCount);
                            Color col = (r.Error != null || !IsYoutubeWsCandidateViable(r))
                                ? Theme.Current.Danger
                                : (r.OkCount == r.TotalCount ? Theme.Current.Success : Theme.Current.Warning);
                            AddRow("YouTube WS", mode, resText, r.AvgMs >= 0 ? r.AvgMs + " мс" : "—", col);
                        }
                        BestYoutubeWs = bestYt;
                        if (!string.IsNullOrEmpty(bestYt))
                            Zapret.SaveYoutubeWsMode(bestYt);
                        else if (!string.IsNullOrEmpty(origYtWs))
                            Zapret.SaveYoutubeWsMode(origYtWs);
                    }

                    if (fakeCandidates.Count > 0 && discordTargets.Count > 0)
                    {
                        if (!hasVoiceEp)
                        {
                            Log.Write("Подбор Discord UDP пропущен: голосовой сервер Discord не найден в логах (STUN не используется для выбора Fake).", LogKind.Warn);
                            AddRow("Discord UDP", "пропущено", "Зайдите в голос Discord (STUN не оценивает Fake)", "—", Theme.Current.Warning);
                        }
                        else
                        {
                            string bestFake = null;
                            int bestFakeScore = 0;
                            long bestFakeMs = long.MaxValue;

                            for (int fi = 0; fi < fakeCandidates.Count; fi++)
                            {
                                string fake = fakeCandidates[fi];
                                token.ThrowIfCancellationRequested();
                                Ui(delegate { lblStep.Text = string.Format("Шаг 3/4 — Discord UDP fake ({0}/{1}): {2}…", fi + 1, fakeCandidates.Count, fake); });
                                Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", fake);

                                TuningProbeOutcome r = await RunTuningProbeAsync(discordTargets, true, voiceEp, portRange, token).ConfigureAwait(false);
                                doneSteps++;
                                int pct = (doneSteps * 100) / totalSteps;
                                Ui(delegate { pb.Value = Math.Min(100, pct); });

                                int score = ScoreDiscordFakeCandidate(r);
                                long ms = r.VoiceReplies > 0 && r.VoiceMs >= 0 ? r.VoiceMs : (r.AvgMs >= 0 ? r.AvgMs : long.MaxValue);
                                if (IsBetterCandidate(score, ms, bestFakeScore, bestFakeMs))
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
                                    resText = string.Format("STUN (не засчитано) • DC {0}/{1}", r.OkCount, r.TotalCount);

                                long showMs = r.VoiceReplies > 0 && r.VoiceMs >= 0 ? r.VoiceMs : r.AvgMs;
                                bool fullVoice = !r.UsedFallbackStun && r.VoiceSent > 0 && r.VoiceReplies >= r.VoiceSent && r.OkCount > 0;
                                Color col = (r.Error != null || !IsDiscordFakeCandidateViable(r))
                                    ? Theme.Current.Danger
                                    : (fullVoice ? Theme.Current.Success : Theme.Current.Warning);
                                AddRow("Discord UDP", fake, resText, showMs >= 0 ? showMs + " мс" : "—", col);
                            }
                            BestDiscordFake = bestFake;
                            if (!string.IsNullOrEmpty(bestFake))
                            {
                                Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", bestFake);
                            }
                            else if (!string.IsNullOrEmpty(origDiscordFakePath) && origDiscordFakeBytes != null && origDiscordFakeBytes.Length > 0)
                            {
                                string tmpOrig = origDiscordFakePath + ".tmp." + Guid.NewGuid().ToString("N");
                                try
                                {
                                    File.WriteAllBytes(tmpOrig, origDiscordFakeBytes);
                                    File.Move(tmpOrig, origDiscordFakePath, true);
                                }
                                catch
                                {
                                    try { if (File.Exists(tmpOrig)) File.Delete(tmpOrig); } catch { }
                                }
                            }
                        }
                    }

                    bool hasAny = !string.IsNullOrEmpty(BestIpset) || !string.IsNullOrEmpty(BestYoutubeWs) || !string.IsNullOrEmpty(BestDiscordFake);
                    string verifySummary = "";
                    if (hasAny)
                    {
                        token.ThrowIfCancellationRequested();
                        Ui(delegate { lblStep.Text = "Шаг 4/4 — Контрольная проверка итоговой конфигурации…"; });
                        TuningProbeOutcome vr = await RunTuningProbeAsync(combinedTargets, hasVoiceEp, voiceEp, portRange, token).ConfigureAwait(false);
                        doneSteps++;
                        bool serversOk = vr.Error == null && vr.OkCount > 0;
                        bool voiceVerified = !hasVoiceEp || (!vr.UsedFallbackStun && vr.VoiceReplies > 0);
                        FinalVerificationPassed = serversOk && voiceVerified;

                        string vResText;
                        if (vr.Error != null)
                            vResText = vr.Error;
                        else if (hasVoiceEp)
                            vResText = string.Format("Серверы {0}/{1} • Голос {2}/{3}", vr.OkCount, vr.TotalCount, vr.UsedFallbackStun ? 0 : vr.VoiceReplies, vr.VoiceSent);
                        else
                            vResText = string.Format("Серверы {0}/{1}", vr.OkCount, vr.TotalCount);

                        long vLatMs = (hasVoiceEp && !vr.UsedFallbackStun && vr.VoiceReplies > 0 && vr.VoiceMs >= 0) ? vr.VoiceMs : vr.AvgMs;
                        string vLatText = vLatMs >= 0 ? vLatMs + " мс" : "—";
                        Color vCol = vr.Error != null
                            ? Theme.Current.Danger
                            : (FinalVerificationPassed
                                ? Theme.Current.Success
                                : ((serversOk || (!vr.UsedFallbackStun && vr.VoiceReplies > 0)) ? Theme.Current.Warning : Theme.Current.Danger));
                        AddRow("Итог", "Комбинация", vResText, vLatText, vCol);
                        verifySummary = vResText;
                    }

                    RestoreOriginalSnapshot();

                    Ui(delegate
                    {
                        pb.Value = 100;
                        if (!hasAny)
                        {
                            lblStep.Text = "Рабочая конфигурация не найдена";
                            lblSummary.Text = "Ни один проверенный параметр не прошёл минимальный порог — прежние настройки сохранены.";
                            lblSummary.ForeColor = Theme.Current.Danger;
                            btnStop.Enabled = false;
                            btnApply.Enabled = false;
                            return;
                        }

                        List<string> chosen = new List<string>();
                        if (!string.IsNullOrEmpty(BestIpset)) chosen.Add("IPSet: " + BestIpset);
                        if (!string.IsNullOrEmpty(BestYoutubeWs)) chosen.Add("YouTube WS: " + BestYoutubeWs);
                        if (!string.IsNullOrEmpty(BestDiscordFake)) chosen.Add("Discord UDP: " + BestDiscordFake);
                        string parts = string.Join("  •  ", chosen);

                        if (FinalVerificationPassed)
                        {
                            lblStep.Text = "Подбор завершён — итоговая конфигурация подтверждена!";
                            lblSummary.Text = "Лучшая комбинация: " + parts + " (" + verifySummary + ")";
                            lblSummary.ForeColor = Theme.Current.Success;
                        }
                        else
                        {
                            lblStep.Text = "Подбор завершён — итоговая проверка не подтвердила полную работу";
                            lblSummary.Text = "Найдено: " + parts + " — итог: " + verifySummary;
                            lblSummary.ForeColor = Theme.Current.Warning;
                        }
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
