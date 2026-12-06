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
        public DateTime TestedAt { get; set; }

        public bool HasData
        {
            get { return YouTubeTotal > 0 || DiscordTotal > 0; }
        }

        public bool BothWorking
        {
            get { return YouTubeOk > 0 && DiscordOk > 0; }
        }

        public int TotalOk
        {
            get { return YouTubeOk + DiscordOk; }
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

        public static void Record(string strategyName, int ytOk, int ytTotal, int dcOk, int dcTotal, long avgPingMs)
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
                    TestedAt = DateTime.Now
                };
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

                    int both = sb.BothWorking.CompareTo(sa.BothWorking);
                    if (both != 0) return both;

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
