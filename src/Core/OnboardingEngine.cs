using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    public sealed class OnboardingPortSlot
    {
        public int Start;
        public int End;
    }

    public sealed class StrategyScanOutcome
    {
        public string Strategy;
        public bool DiscordOk;
        public bool YouTubeOk;
        public bool YouTubeVideoOk;
        public int OkCount;
        public int TotalCount;
        public long AvgMs = -1;
        public string FailedState;
        public List<ProbeResult> Results;

        public bool IsFullEffective { get { return FailedState == null && DiscordOk && YouTubeOk; } }
        public bool IsPartialEffective { get { return FailedState == null && (DiscordOk || YouTubeOk); } }
    }

    public sealed class PrefetchedStrategyProcess : IDisposable
    {
        public string Strategy { get; private set; }
        public int PortStart { get; private set; }
        public int PortEnd { get; private set; }
        public long StartedAtMs { get; private set; }
        public Process Process { get; private set; }
        public string LaunchError { get; private set; }

        public PrefetchedStrategyProcess(string strategy, int portStart, int portEnd, Process process, long startedAtMs, string launchError = null)
        {
            Strategy = strategy;
            PortStart = portStart;
            PortEnd = portEnd;
            Process = process;
            StartedAtMs = startedAtMs;
            LaunchError = launchError;
        }

        public Process DetachProcess()
        {
            Process p = Process;
            Process = null;
            return p;
        }

        public void Dispose()
        {
            if (Process != null)
            {
                Zapret.UnregisterAndKillIsolatedTestProcess(Process);
                Process = null;
            }
        }
    }

    public static class OnboardingEngine
    {
        const int BlockSize = 100;
        const int DefaultStart = 58200;
        const int WarmupMs = 580;
        public const int PrimaryPortStart = 58200;
        public const int SecondaryPortStart = 58300;

        public static int NextAlternatingPortStart(int currentStart)
        {
            return currentStart == PrimaryPortStart ? SecondaryPortStart : PrimaryPortStart;
        }

        public static PrefetchedStrategyProcess StartPrefetch(string strategy, int minFreePorts, int excludePortStart, int preferredPortStart)
        {
            if (string.IsNullOrEmpty(strategy)) return null;
            try
            {
                var range = NetworkProbe.FindFreePortRange(BlockSize, preferredPortStart, minFreePorts, excludeStart: excludePortStart);
                Process proc = Zapret.StartIsolatedTestProcess(strategy, range.Start, range.End);
                if (proc == null) return null;
                return new PrefetchedStrategyProcess(strategy, range.Start, range.End, proc, Environment.TickCount64);
            }
            catch (IsolatedPortExhaustedException)
            {
                return null;
            }
            catch
            {
                return null;
            }
        }

        public static List<ProbeTarget> BuildKeyTargets()
        {
            List<ProbeTarget> list = new List<ProbeTarget>();
            foreach (ProbeTarget t in NetworkProbe.AllTargets())
            {
                if (t == null || string.Equals(t.Name, "YouTubeShort", StringComparison.OrdinalIgnoreCase)) continue;
                string g = t.Group ?? "";
                if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)
                    || g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                    list.Add(t);
            }
            return list;
        }

        static bool IsReachable(ProbeResult r)
        {
            return r != null && r.Target != null && (r.Target.PingOnly ? r.PingOk : r.HttpOk);
        }

        static long GetPingMs(ProbeResult r)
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

        static void EmitLog(Action<string, LogKind> onLog, string message, LogKind kind = LogKind.Info)
        {
            if (onLog != null && !string.IsNullOrEmpty(message))
                onLog(message, kind);
        }

        static void EmitTargetProbeLog(Action<string, LogKind> onLog, ProbeResult r)
        {
            if (onLog == null || r == null || r.Target == null) return;
            string kindTag = r.Target.PingOnly ? "PING" : "HTTP";
            if (IsReachable(r))
            {
                long m = GetPingMs(r);
                string msLabel = m >= 0 ? string.Format("{0} ms", m) : "OK";
                EmitLog(onLog, string.Format("  [{0}] {1,-22} OK   {2}", kindTag, r.Target.Name, msLabel), LogKind.Ok);
            }
            else
            {
                string err = string.IsNullOrEmpty(r.Detail) ? "timeout/blocked" : r.Detail;
                EmitLog(onLog, string.Format("  [{0}] {1,-22} FAIL {2}", kindTag, r.Target.Name, err), LogKind.Warn);
            }
        }

        static List<string> BuildServerPings(IList<ProbeResult> results)
        {
            List<string> list = new List<string>();
            if (results == null) return list;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ProbeResult r in results)
            {
                if (r == null || r.Target == null || string.IsNullOrEmpty(r.Target.Name)) continue;
                if (!seen.Add(r.Target.Name)) continue;
                if (IsReachable(r))
                {
                    long ms = GetPingMs(r);
                    list.Add(ms >= 0 ? string.Format("{0}: {1} мс", r.Target.Name, ms) : r.Target.Name + ": OK");
                }
                else
                {
                    list.Add(r.Target.Name + ": нет");
                }
                if (list.Count >= 8) break;
            }
            return list;
        }

        static void EnsurePortSlot(OnboardingPortSlot slot, int minFree, int excludeStart)
        {
            if (slot.Start > 0 && excludeStart <= 0 && NetworkProbe.HasEnoughFreePorts(slot.Start, slot.End, minFree))
                return;

            int preferred = slot.Start > 0 ? slot.Start + BlockSize : DefaultStart;
            var range = NetworkProbe.FindFreePortRange(BlockSize, preferred, minFree, excludeStart: excludeStart);
            slot.Start = range.Start;
            slot.End = range.End;
        }

        public static async Task<StrategyScanOutcome> ScanSingleStrategyAsync(
            string strategy,
            IList<ProbeTarget> keyTargets,
            OnboardingPortSlot slot,
            CancellationToken token,
            Action<string, LogKind> onLog = null,
            PrefetchedStrategyProcess prefetched = null,
            int timeoutMs = 3000)
        {
            int minFree = Math.Max(16, keyTargets.Count * 2);
            const int MaxAttempts = 3;

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                token.ThrowIfCancellationRequested();

                Process proc = null;
                try
                {
                    if (attempt == 0 && prefetched != null && string.Equals(prefetched.Strategy, strategy, StringComparison.OrdinalIgnoreCase))
                    {
                        Process detached = prefetched.DetachProcess();
                        if (detached != null)
                        {
                            if (!detached.HasExited)
                            {
                                slot.Start = prefetched.PortStart;
                                slot.End = prefetched.PortEnd;
                                long elapsed = Math.Max(0, Environment.TickCount64 - prefetched.StartedAtMs);
                                int remain = Math.Max(0, WarmupMs - (int)elapsed);
                                if (remain > 0)
                                {
                                    EmitLog(onLog, string.Format("  bind ports {0}-{1} -> warmup \"{2}\" ({3} ms)...", slot.Start, slot.End, strategy, remain), LogKind.Info);
                                    proc = detached;
                                    await Task.Delay(remain, token).ConfigureAwait(false);
                                }
                                else
                                {
                                    proc = detached;
                                }

                                if (proc.HasExited)
                                {
                                    Zapret.UnregisterAndKillIsolatedTestProcess(proc);
                                    proc = null;
                                }
                                else
                                {
                                    EmitLog(onLog, string.Format("  prewarmed {0}-{1} -> probing {2} targets...", slot.Start, slot.End, keyTargets.Count), LogKind.Info);
                                }
                            }
                            else
                            {
                                Zapret.UnregisterAndKillIsolatedTestProcess(detached);
                            }
                        }
                    }

                    if (proc == null)
                    {
                        EnsurePortSlot(slot, minFree, attempt == 0 ? 0 : slot.Start);
                        EmitLog(onLog, string.Format("  bind ports {0}-{1} -> start \"{2}\"", slot.Start, slot.End, strategy), LogKind.Info);

                        proc = Zapret.StartIsolatedTestProcess(strategy, slot.Start, slot.End);
                        if (proc == null)
                        {
                            EmitLog(onLog, "  winws launch failed (process null)", LogKind.Err);
                            return new StrategyScanOutcome { Strategy = strategy, TotalCount = keyTargets.Count, FailedState = "не запустился" };
                        }

                        await Task.Delay(WarmupMs, token).ConfigureAwait(false);
                        if (proc.HasExited)
                        {
                            EmitLog(onLog, "  winws exited prematurely during warmup", LogKind.Err);
                            return new StrategyScanOutcome { Strategy = strategy, TotalCount = keyTargets.Count, FailedState = "ошибка запуска" };
                        }

                        EmitLog(onLog, string.Format("  winws ready -> probing {0} targets...", keyTargets.Count), LogKind.Info);
                    }

                    List<ProbeResult> res = await NetworkProbe.QuickIsolatedAsync(
                        keyTargets,
                        slot.Start,
                        slot.End,
                        token,
                        timeoutMs: timeoutMs,
                        onTargetDone: r => EmitTargetProbeLog(onLog, r)).ConfigureAwait(false);

                    int ok = 0;
                    int dcOk = 0, dcTot = 0;
                    int ytOk = 0, ytTot = 0;
                    bool ytVidPresent = false, ytVidOk = false;
                    long sumMs = 0;
                    int msCount = 0;

                    foreach (ProbeResult r in res)
                    {
                        if (r == null || r.Target == null) continue;
                        bool good = IsReachable(r);
                        string grp = r.Target.Group ?? "";
                        if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                        {
                            dcTot++;
                            if (good) dcOk++;
                        }
                        else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                        {
                            ytTot++;
                            if (good) ytOk++;
                            if (string.Equals(r.Target.Name, "YouTubeVideoRedirect", StringComparison.OrdinalIgnoreCase))
                            {
                                ytVidPresent = true;
                                ytVidOk = good;
                            }
                        }
                        if (good)
                        {
                            ok++;
                            long m = GetPingMs(r);
                            if (m >= 0) { sumMs += m; msCount++; }
                        }
                    }

                    long avgMs = msCount > 0 ? sumMs / msCount : -1;
                    bool discordWorking = dcOk > 0;
                    bool youtubeWorking = ytVidPresent ? ytVidOk : (ytOk > 0);
                    string avgLabel = avgMs >= 0 ? avgMs + " ms" : "--";

                    if (discordWorking && youtubeWorking)
                    {
                        EmitLog(onLog, string.Format("  => effective (DC OK, YT OK, {0}) -> queued for tuning", avgLabel), LogKind.Ok);
                    }
                    else if (discordWorking || youtubeWorking)
                    {
                        EmitLog(onLog, string.Format("  => partial ({0}, {1}, {2}) -> skipped",
                            discordWorking ? "DC OK" : "DC FAIL",
                            youtubeWorking ? "YT OK" : "YT FAIL",
                            avgLabel), LogKind.Warn);
                    }
                    else
                    {
                        EmitLog(onLog, "  => ineffective (0 targets) -> skipped", LogKind.Err);
                    }

                    StrategyStats.Record(
                        strategy,
                        ytOk,
                        ytTot,
                        dcOk,
                        dcTot,
                        avgMs,
                        ytVideoOk: ytVidPresent ? (bool?)ytVidOk : null);

                    return new StrategyScanOutcome
                    {
                        Strategy = strategy,
                        DiscordOk = discordWorking,
                        YouTubeOk = youtubeWorking,
                        YouTubeVideoOk = ytVidOk,
                        OkCount = ok,
                        TotalCount = keyTargets.Count,
                        AvgMs = avgMs,
                        Results = res
                    };
                }
                catch (IsolatedPortExhaustedException)
                {
                    if (attempt == MaxAttempts - 1)
                    {
                        EmitLog(onLog, "  port range exhausted after retries", LogKind.Err);
                        return new StrategyScanOutcome { Strategy = strategy, TotalCount = keyTargets.Count, FailedState = "порты заняты" };
                    }
                    EmitLog(onLog, string.Format("  port range {0}-{1} busy -> reallocating...", slot.Start, slot.End), LogKind.Warn);
                    EnsurePortSlot(slot, minFree, slot.Start);
                }
                finally
                {
                    Zapret.UnregisterAndKillIsolatedTestProcess(proc);
                }
            }

            return new StrategyScanOutcome { Strategy = strategy, TotalCount = keyTargets.Count, FailedState = "не проверен" };
        }

        static async Task<ParamTuningDialog.TuningProbeOutcome> RunTuningProbeAsync(
            string strategy,
            IList<ProbeTarget> targets,
            bool testVoiceUdp,
            DiscordVoiceEndpointInfo voiceEp,
            OnboardingPortSlot slot,
            CancellationToken token)
        {
            const int MinFree = 24;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                token.ThrowIfCancellationRequested();
                EnsurePortSlot(slot, MinFree, attempt == 0 ? 0 : slot.Start);

                Process proc = null;
                try
                {
                    proc = Zapret.StartIsolatedTestProcess(strategy, slot.Start, slot.End);
                    if (proc == null)
                        return new ParamTuningDialog.TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "не запустился" };

                    await Task.Delay(580, token).ConfigureAwait(false);
                    if (proc.HasExited)
                        return new ParamTuningDialog.TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "ошибка запуска" };

                    Task<List<ProbeResult>> httpTask = NetworkProbe.QuickIsolatedAsync(targets, slot.Start, slot.End, token);
                    bool hasVoiceEp = voiceEp != null && voiceEp.HasVoiceUdp;
                    Task<(bool Ok, int Replies, int Sent, long AvgMs, bool UsedFallbackStun, string Detail)> voiceTask = testVoiceUdp
                        ? NetworkProbe.ProbeDiscordVoiceUdpIsolatedAsync(
                            slot.Start,
                            slot.End,
                            hasVoiceEp ? voiceEp.VoiceIp : null,
                            hasVoiceEp ? voiceEp.VoicePort : 0,
                            packets: 3,
                            delayMs: 320,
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
                        bool good = IsReachable(r);
                        if (good)
                        {
                            ok++;
                            long m = GetPingMs(r);
                            if (m >= 0) { sumMs += m; msCnt++; }
                        }
                    }

                    return new ParamTuningDialog.TuningProbeOutcome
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
                    if (attempt == 1)
                        return new ParamTuningDialog.TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "порты заняты" };
                    EnsurePortSlot(slot, MinFree, slot.Start);
                }
                finally
                {
                    Zapret.UnregisterAndKillIsolatedTestProcess(proc);
                }
            }

            return new ParamTuningDialog.TuningProbeOutcome { TotalCount = targets.Count, AvgMs = -1, VoiceMs = -1, Error = "порты заняты" };
        }

        public static async Task<BypassPreset> TuneStrategyToPresetAsync(
            StrategyScanOutcome scan,
            IList<ProbeTarget> allTargets,
            DiscordVoiceEndpointInfo voiceEp,
            OnboardingPortSlot slot,
            Action<string> onDetail,
            CancellationToken token,
            Action<string, LogKind> onLog = null)
        {
            string strategy = scan.Strategy;
            List<ProbeTarget> youtubeTargets = new List<ProbeTarget>();
            List<ProbeTarget> discordTargets = new List<ProbeTarget>();
            List<ProbeTarget> combinedTargets = new List<ProbeTarget>();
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

            EmitLog(onLog, "  starting parameter search (ipset / yt-ws / udp fake)...", LogKind.Info);

            string origIpset = Zapret.IpsetStatus();
            string origYtWs = Zapret.IsV2 ? Zapret.LoadYoutubeWsMode() : null;
            string origDiscordFakePath = string.IsNullOrEmpty(Zapret.Bin) ? null : Path.Combine(Zapret.Bin, "ACTIVE_DISCORD_UDP.bin");
            byte[] origDiscordFakeBytes = null;
            try
            {
                if (!string.IsNullOrEmpty(origDiscordFakePath) && File.Exists(origDiscordFakePath))
                    origDiscordFakeBytes = File.ReadAllBytes(origDiscordFakePath);
            }
            catch { origDiscordFakeBytes = null; }

            try
            {
                bool hasVoiceEp = voiceEp != null && voiceEp.HasVoiceUdp;
                string[] ipsetModes = new[] { "loaded", "none", "any" };
                string bestIpset = null;
                int bestIpsetScore = 0;
                long bestIpsetMs = long.MaxValue;

                foreach (string mode in ipsetModes)
                {
                    token.ThrowIfCancellationRequested();
                    if (onDetail != null) onDetail("IPSet: " + mode + "…");
                    Zapret.SetIpset(mode);

                    var r = await RunTuningProbeAsync(strategy, combinedTargets, true, voiceEp, slot, token).ConfigureAwait(false);
                    int score = ParamTuningDialog.ScoreIpsetCandidate(r);
                    long ms = r.AvgMs >= 0 ? r.AvgMs : long.MaxValue;
                    EmitLog(onLog, string.Format("  ipset={0,-7} -> ok={1}/{2}, ping={3}, score={4}",
                        mode, r.OkCount, r.TotalCount, r.AvgMs >= 0 ? r.AvgMs + " ms" : "--", score),
                        r.OkCount > 0 ? LogKind.Ok : LogKind.Warn);
                    if (ParamTuningDialog.IsBetterCandidate(score, ms, bestIpsetScore, bestIpsetMs))
                    {
                        bestIpsetScore = score;
                        bestIpsetMs = ms;
                        bestIpset = mode;
                    }
                }
                if (!string.IsNullOrEmpty(bestIpset))
                {
                    Zapret.SetIpset(bestIpset);
                    EmitLog(onLog, "  ipset selected: " + bestIpset, LogKind.Info);
                }
                else if (!string.IsNullOrEmpty(origIpset))
                {
                    Zapret.SetIpset(origIpset);
                }

                string bestYt = null;
                if (Zapret.IsV2 && youtubeTargets.Count > 0)
                {
                    int bestYtScore = 0;
                    long bestYtMs = long.MaxValue;
                    foreach (string mode in Zapret.YoutubeWsModes)
                    {
                        token.ThrowIfCancellationRequested();
                        if (onDetail != null) onDetail("YouTube WS: " + mode + "…");
                        Zapret.SaveYoutubeWsMode(mode);

                        var r = await RunTuningProbeAsync(strategy, youtubeTargets, false, voiceEp, slot, token).ConfigureAwait(false);
                        int score = ParamTuningDialog.ScoreYoutubeWsCandidate(r);
                        long ms = r.AvgMs >= 0 ? r.AvgMs : long.MaxValue;
                        EmitLog(onLog, string.Format("  yt-ws={0,-16} -> yt={1}/{2}, ping={3}, score={4}",
                            mode, r.OkCount, r.TotalCount, r.AvgMs >= 0 ? r.AvgMs + " ms" : "--", score),
                            r.OkCount > 0 ? LogKind.Ok : LogKind.Warn);
                        if (ParamTuningDialog.IsBetterCandidate(score, ms, bestYtScore, bestYtMs))
                        {
                            bestYtScore = score;
                            bestYtMs = ms;
                            bestYt = mode;
                        }
                    }
                    if (!string.IsNullOrEmpty(bestYt))
                    {
                        Zapret.SaveYoutubeWsMode(bestYt);
                        EmitLog(onLog, "  yt-ws selected: " + bestYt, LogKind.Info);
                    }
                    else if (!string.IsNullOrEmpty(origYtWs))
                    {
                        Zapret.SaveYoutubeWsMode(origYtWs);
                    }
                }

                string bestFake = null;
                List<string> fakeCandidates = ParamTuningDialog.FilterUdpFakeCandidates(Zapret.FakeFiles());
                if (hasVoiceEp && fakeCandidates.Count > 0 && discordTargets.Count > 0)
                {
                    int bestFakeScore = 0;
                    long bestFakeMs = long.MaxValue;
                    for (int fi = 0; fi < fakeCandidates.Count; fi++)
                    {
                        string fake = fakeCandidates[fi];
                        token.ThrowIfCancellationRequested();
                        if (onDetail != null) onDetail(string.Format("Fake ({0}/{1}): {2}", fi + 1, fakeCandidates.Count, fake));
                        Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", fake);

                        var r = await RunTuningProbeAsync(strategy, discordTargets, true, voiceEp, slot, token).ConfigureAwait(false);
                        int score = ParamTuningDialog.ScoreDiscordFakeCandidate(r);
                        long ms = r.VoiceReplies > 0 && r.VoiceMs >= 0 ? r.VoiceMs : (r.AvgMs >= 0 ? r.AvgMs : long.MaxValue);
                        string stunTag = r.UsedFallbackStun ? " [stun]" : "";
                        EmitLog(onLog, string.Format("  udp 3 pkt ({0}) -> {1}/{2}, ping={3}{4}",
                            fake, r.VoiceReplies, r.VoiceSent, r.VoiceMs >= 0 ? r.VoiceMs + " ms" : "--", stunTag),
                            r.VoiceReplies > 0 ? LogKind.Ok : LogKind.Warn);
                        if (ParamTuningDialog.IsBetterCandidate(score, ms, bestFakeScore, bestFakeMs))
                        {
                            bestFakeScore = score;
                            bestFakeMs = ms;
                            bestFake = fake;
                        }
                    }
                    if (!string.IsNullOrEmpty(bestFake))
                    {
                        Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", bestFake);
                        EmitLog(onLog, "  discord fake selected: " + bestFake, LogKind.Info);
                    }
                }

                token.ThrowIfCancellationRequested();
                if (onDetail != null) onDetail("Контрольная проверка…");
                EmitLog(onLog, "  verify combo -> launching final probe...", LogKind.Info);
                var vr = await RunTuningProbeAsync(strategy, combinedTargets, hasVoiceEp, voiceEp, slot, token).ConfigureAwait(false);
                bool voiceTested = hasVoiceEp && !vr.UsedFallbackStun && vr.VoiceSent > 0;
                bool voiceOk = voiceTested && vr.VoiceReplies > 0;
                bool voicePerfect = voiceTested && vr.VoiceReplies >= vr.VoiceSent;
                bool verified = vr.Error == null && vr.OkCount > 0 && (!hasVoiceEp || voiceOk);

                string voiceSummary = voiceTested
                    ? string.Format("voice={0}/{1} ({2})", vr.VoiceReplies, vr.VoiceSent, vr.VoiceMs >= 0 ? vr.VoiceMs + " ms" : "--")
                    : "voice=untested";
                EmitLog(onLog, string.Format("  verify combo -> http={0}/{1}, {2}, status={3}",
                    vr.OkCount, vr.TotalCount, voiceSummary, verified ? "VERIFIED" : "PARTIAL"),
                    verified ? LogKind.Ok : LogKind.Warn);

                if (voiceTested)
                    StrategyStats.RecordVoice(strategy, vr.VoiceReplies, vr.VoiceSent, vr.VoiceMs, vr.UsedFallbackStun, false, false);

                long finalAvgMs = vr.AvgMs >= 0 ? vr.AvgMs : scan.AvgMs;
                int tier = StrategyStats.ComputePriorityTier(
                    scan.DiscordOk,
                    scan.YouTubeOk,
                    voiceTested,
                    voiceOk,
                    voicePerfect);

                string curGameFake = Zapret.CurrentFake("ACTIVE_GAME_UDP.bin");
                return new BypassPreset
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = strategy,
                    Strategy = strategy,
                    IpsetMode = bestIpset ?? origIpset,
                    YoutubeWsMode = Zapret.IsV2 ? (bestYt ?? origYtWs) : null,
                    DiscordFake = bestFake,
                    GameFake = curGameFake,
                    DiscordOk = scan.DiscordOk,
                    VoiceOk = voiceOk,
                    VoiceTested = voiceTested,
                    YouTubeOk = scan.YouTubeOk,
                    AvgPingMs = finalAvgMs,
                    VoicePingMs = voiceOk ? vr.VoiceMs : -1,
                    PriorityTier = tier,
                    Verified = verified,
                    CreatedAt = DateTime.Now,
                    ServerPings = BuildServerPings(scan.Results)
                };
            }
            finally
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
                        Zapret.AtomicWriteBytes(origDiscordFakePath, origDiscordFakeBytes);
                }
                catch { }
            }
        }
    }
}
