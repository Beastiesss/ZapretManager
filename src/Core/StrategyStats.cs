using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ZapretManager
{
    public sealed class StrategyStatEntry
    {
        public string Name { get; set; }
        public int YouTubeOk { get; set; }
        public int YouTubeTotal { get; set; }
        public int DiscordOk { get; set; }
        public int DiscordTotal { get; set; }
        public long AvgPingMs { get; set; } = -1;
        public int StabilityPct { get; set; } = -1;
        public long JitterMs { get; set; } = -1;
        public int VoiceUdpReplies { get; set; } = -1;
        public int VoiceUdpSent { get; set; }
        public bool VoiceUsedFallback { get; set; }
        public long VoiceUdpMs { get; set; } = -1;
        public bool MediaWsTested { get; set; }
        public bool MediaWsOk { get; set; }
        public bool YouTubeVideoTested { get; set; }
        public bool YouTubeVideoOk { get; set; }
        public DateTime TestedAt { get; set; }

        public bool HasData
        {
            get { return YouTubeTotal > 0 || DiscordTotal > 0; }
        }

        public bool VoiceTested
        {
            get { return VoiceUdpReplies >= 0 && VoiceUdpSent > 0 && !VoiceUsedFallback; }
        }

        public bool VoiceWorking
        {
            get { return VoiceTested && VoiceUdpReplies > 0 && (!MediaWsTested || MediaWsOk); }
        }

        public bool VoicePerfect
        {
            get { return VoiceTested && VoiceUdpReplies == VoiceUdpSent && (!MediaWsTested || MediaWsOk); }
        }

        public bool DiscordWorking
        {
            get { return DiscordOk > 0; }
        }

        public bool YouTubeWorking
        {
            get { return YouTubeVideoTested ? YouTubeVideoOk : (YouTubeOk > 0); }
        }

        public bool BothWorking
        {
            get { return YouTubeWorking && DiscordWorking; }
        }

        public int PriorityTier
        {
            get { return StrategyStats.ComputePriorityTier(DiscordWorking, YouTubeWorking, VoiceTested, VoiceWorking, VoicePerfect); }
        }

        public int TotalOk
        {
            get { return YouTubeOk + DiscordOk; }
        }

        public string FormatVoice()
        {
            if (VoiceTested)
                return string.Format("{0}/{1}{2}", VoiceUdpReplies, VoiceUdpSent, (MediaWsTested && !MediaWsOk) ? " !WS" : "");
            if (VoiceUsedFallback && VoiceUdpSent > 0)
                return VoiceUdpReplies > 0 ? "STUN" : "нет";
            return "—";
        }

        public string FormatStability()
        {
            if (StabilityPct < 0) return "—";
            return JitterMs >= 0
                ? string.Format("{0}% (±{1} мс)", StabilityPct, JitterMs)
                : StabilityPct + "%";
        }

        public string FormatSummary(int fallbackTotal = 8)
        {
            int total = YouTubeTotal + DiscordTotal;
            if (total <= 0) total = fallbackTotal;
            if (!HasData) return "0/" + total + "  •  —";
            string p = AvgPingMs >= 0 ? AvgPingMs + " мс" : "—";
            string s = StabilityPct >= 0 ? "  •  " + StabilityPct + "%" : "";
            return TotalOk + "/" + total + "  •  " + p + s;
        }
    }

    public static class StrategyStats
    {
        static readonly object gate = new object();
        static Dictionary<string, StrategyStatEntry> cache;

        static string FilePath
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "strategy_stats.json"); }
        }

        public static void Reload()
        {
            lock (gate)
            {
                cache = null;
            }
        }

        static Dictionary<string, StrategyStatEntry> EnsureLoaded()
        {
            if (cache != null) return cache;
            cache = new Dictionary<string, StrategyStatEntry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FilePath))
                {
                    string json = File.ReadAllText(FilePath, Encoding.UTF8);
                    List<StrategyStatEntry> list = JsonSerializer.Deserialize<List<StrategyStatEntry>>(json);
                    if (list != null)
                    {
                        foreach (StrategyStatEntry e in list)
                        {
                            if (e != null && !string.IsNullOrWhiteSpace(e.Name))
                                cache[e.Name] = e;
                        }
                    }
                }
            }
            catch { }
            return cache;
        }

        public static StrategyStatEntry Get(string strategyName)
        {
            if (string.IsNullOrWhiteSpace(strategyName)) return null;
            lock (gate)
            {
                StrategyStatEntry e;
                return EnsureLoaded().TryGetValue(strategyName, out e) ? e : null;
            }
        }

        public static int ComputePriorityTier(
            bool discordWorking,
            bool youtubeWorking,
            bool voiceTested,
            bool voiceWorking,
            bool voicePerfect)
        {
            if (discordWorking && voicePerfect && youtubeWorking) return 6;
            if (discordWorking && voiceWorking && youtubeWorking) return 5;
            if (discordWorking && voiceWorking) return 4;
            if (discordWorking && youtubeWorking) return 3;
            if (discordWorking) return 2;
            if (youtubeWorking) return 1;
            return 0;
        }

        public static void Record(string strategyName, int ytOk, int ytTotal, int dcOk, int dcTotal, long avgPingMs, bool? ytVideoOk = null)
        {
            if (string.IsNullOrWhiteSpace(strategyName)) return;
            lock (gate)
            {
                Dictionary<string, StrategyStatEntry> map = EnsureLoaded();
                StrategyStatEntry prev;
                map.TryGetValue(strategyName, out prev);
                map[strategyName] = new StrategyStatEntry
                {
                    Name = strategyName,
                    YouTubeOk = ytOk,
                    YouTubeTotal = ytTotal,
                    DiscordOk = dcOk,
                    DiscordTotal = dcTotal,
                    AvgPingMs = avgPingMs,
                    StabilityPct = prev != null ? prev.StabilityPct : -1,
                    JitterMs = prev != null ? prev.JitterMs : -1,
                    VoiceUdpReplies = prev != null ? prev.VoiceUdpReplies : -1,
                    VoiceUdpSent = prev != null ? prev.VoiceUdpSent : 0,
                    VoiceUsedFallback = prev != null && prev.VoiceUsedFallback,
                    VoiceUdpMs = prev != null ? prev.VoiceUdpMs : -1,
                    MediaWsTested = prev != null && prev.MediaWsTested,
                    MediaWsOk = prev != null && prev.MediaWsOk,
                    YouTubeVideoTested = ytVideoOk.HasValue || (prev != null && prev.YouTubeVideoTested),
                    YouTubeVideoOk = ytVideoOk.HasValue ? ytVideoOk.Value : (prev != null && prev.YouTubeVideoOk),
                    TestedAt = DateTime.Now
                };
                SaveLocked(map);
            }
        }

        public static void RecordVoice(
            string strategyName,
            int voiceReplies,
            int voiceSent,
            long voiceMs,
            bool usedFallback,
            bool mediaWsTested,
            bool mediaWsOk)
        {
            if (string.IsNullOrWhiteSpace(strategyName)) return;
            lock (gate)
            {
                Dictionary<string, StrategyStatEntry> map = EnsureLoaded();
                StrategyStatEntry entry;
                if (!map.TryGetValue(strategyName, out entry) || entry == null)
                {
                    entry = new StrategyStatEntry { Name = strategyName };
                    map[strategyName] = entry;
                }
                entry.VoiceUdpReplies = voiceReplies;
                entry.VoiceUdpSent = voiceSent;
                entry.VoiceUdpMs = voiceMs;
                entry.VoiceUsedFallback = usedFallback;
                entry.MediaWsTested = mediaWsTested;
                entry.MediaWsOk = mediaWsOk;
                entry.TestedAt = DateTime.Now;
                SaveLocked(map);
            }
        }

        public static void RecordStability(string strategyName, int stabilityPct, long jitterMs, long avgPingMs = -1)
        {
            if (string.IsNullOrWhiteSpace(strategyName)) return;
            lock (gate)
            {
                Dictionary<string, StrategyStatEntry> map = EnsureLoaded();
                StrategyStatEntry entry;
                if (!map.TryGetValue(strategyName, out entry) || entry == null)
                {
                    entry = new StrategyStatEntry { Name = strategyName };
                    map[strategyName] = entry;
                }
                entry.StabilityPct = stabilityPct;
                entry.JitterMs = jitterMs;
                if (avgPingMs >= 0) entry.AvgPingMs = avgPingMs;
                entry.TestedAt = DateTime.Now;
                SaveLocked(map);
            }
        }

        public static void PenalizeStability(string strategyName, int penaltyPct = 35)
        {
            if (string.IsNullOrWhiteSpace(strategyName)) return;
            lock (gate)
            {
                Dictionary<string, StrategyStatEntry> map = EnsureLoaded();
                StrategyStatEntry entry;
                if (!map.TryGetValue(strategyName, out entry) || entry == null)
                {
                    entry = new StrategyStatEntry { Name = strategyName };
                    map[strategyName] = entry;
                }
                int baseVal = entry.StabilityPct >= 0 ? entry.StabilityPct : 75;
                entry.StabilityPct = Math.Max(0, Math.Min(60, baseVal - Math.Max(10, penaltyPct)));
                entry.TestedAt = DateTime.Now;
                SaveLocked(map);
            }
        }

        public static void Remove(string strategyName)
        {
            if (string.IsNullOrWhiteSpace(strategyName)) return;
            lock (gate)
            {
                Dictionary<string, StrategyStatEntry> map = EnsureLoaded();
                if (map.Remove(strategyName))
                    SaveLocked(map);
            }
        }

        public static List<string> SortStrategies(IList<string> strategies)
        {
            List<string> sorted = new List<string>(strategies);
            lock (gate)
            {
                Dictionary<string, StrategyStatEntry> map = EnsureLoaded();
                sorted.Sort((a, b) =>
                {
                    StrategyStatEntry sa, sb;
                    map.TryGetValue(a, out sa);
                    map.TryGetValue(b, out sb);

                    bool ha = sa != null && sa.HasData;
                    bool hb = sb != null && sb.HasData;
                    if (ha != hb) return hb.CompareTo(ha);
                    if (!ha && !hb) return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);

                    int tier = sb.PriorityTier.CompareTo(sa.PriorityTier);
                    if (tier != 0) return tier;

                    if (sa.VoiceTested && sb.VoiceTested)
                    {
                        int vr = sb.VoiceUdpReplies.CompareTo(sa.VoiceUdpReplies);
                        if (vr != 0) return vr;
                    }

                    int stab = sb.StabilityPct.CompareTo(sa.StabilityPct);
                    if (stab != 0) return stab;

                    int tot = sb.TotalOk.CompareTo(sa.TotalOk);
                    if (tot != 0) return tot;

                    long pa = sa.AvgPingMs < 0 ? long.MaxValue : sa.AvgPingMs;
                    long pb = sb.AvgPingMs < 0 ? long.MaxValue : sb.AvgPingMs;
                    int pingCmp = pa.CompareTo(pb);
                    if (pingCmp != 0) return pingCmp;

                    return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                });
            }
            return sorted;
        }

        static void SaveLocked(Dictionary<string, StrategyStatEntry> map)
        {
            try
            {
                Directory.CreateDirectory(Zapret.ManagerDataDir);
                List<StrategyStatEntry> list = new List<StrategyStatEntry>(map.Values);
                string json = JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true });
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, FilePath, true);
            }
            catch { }
        }
    }
}
