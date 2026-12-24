using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ZapretManager
{
    public sealed class BypassPreset
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Strategy { get; set; }
        public string IpsetMode { get; set; }
        public string YoutubeWsMode { get; set; }
        public string DiscordFake { get; set; }
        public string GameFake { get; set; }
        public bool DiscordOk { get; set; }
        public bool VoiceOk { get; set; }
        public bool VoiceTested { get; set; }
        public bool YouTubeOk { get; set; }
        public long AvgPingMs { get; set; } = -1;
        public long VoicePingMs { get; set; } = -1;
        public int PriorityTier { get; set; }
        public bool Verified { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<string> ServerPings { get; set; }

        public string WorksSummary()
        {
            List<string> parts = new List<string>();
            if (DiscordOk)
            {
                if (VoiceTested && VoiceOk)
                    parts.Add(VoicePingMs >= 0 ? ("Discord + Голос (" + VoicePingMs + " мс)") : "Discord + Голос");
                else
                    parts.Add("Discord");
            }
            if (YouTubeOk)
                parts.Add("YouTube");
            if (parts.Count == 0)
                parts.Add("Частичная работа");
            string head = string.Join(" + ", parts);
            if (AvgPingMs >= 0)
                return head + "  •  " + AvgPingMs + " мс";
            return head;
        }

        public string ShortBadges()
        {
            List<string> parts = new List<string>();
            if (DiscordOk) parts.Add("DS");
            if (VoiceTested && VoiceOk) parts.Add("Голос");
            if (YouTubeOk) parts.Add("YT");
            if (parts.Count == 0) parts.Add("Тест");
            return string.Join(" • ", parts);
        }

        public string ParamsSummary()
        {
            List<string> p = new List<string>();
            if (!string.IsNullOrEmpty(IpsetMode))
                p.Add("IPSet: " + IpsetMode);
            if (!string.IsNullOrEmpty(YoutubeWsMode))
                p.Add("YT WS: " + YoutubeWsMode);
            if (!string.IsNullOrEmpty(DiscordFake))
                p.Add("Fake: " + DiscordFake);
            return p.Count > 0 ? string.Join("  •  ", p) : "Стандартные параметры";
        }

        public string FullTooltipBody()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Стратегия: " + (Strategy ?? "—"));
            sb.AppendLine("Работает: " + WorksSummary());
            if (!string.IsNullOrEmpty(IpsetMode))
                sb.AppendLine("IPSet-фильтр: " + IpsetMode);
            if (!string.IsNullOrEmpty(YoutubeWsMode))
                sb.AppendLine("YouTube WS: " + YoutubeWsMode);
            if (!string.IsNullOrEmpty(DiscordFake))
                sb.AppendLine("Discord UDP Fake: " + DiscordFake);
            if (!string.IsNullOrEmpty(GameFake))
                sb.AppendLine("Game UDP Fake: " + GameFake);
            if (ServerPings != null && ServerPings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Серверы:");
                for (int i = 0; i < ServerPings.Count; i++)
                {
                    if (!string.IsNullOrEmpty(ServerPings[i]))
                        sb.AppendLine("  • " + ServerPings[i]);
                }
            }
            sb.Append(Verified
                ? "Статус: итоговая комбинация подтверждена контрольной проверкой."
                : "Статус: сохранён на основе подбора параметров.");
            return sb.ToString();
        }
    }

    public enum PresetSyncState
    {
        None,
        ExactMatch,
        ModifiedParams,
        DifferentStrategy
    }

    public static class PresetManager
    {
        public static PresetSyncState EvaluateSyncState(
            BypassPreset preset,
            string currentStrategy,
            string currentIpset,
            string currentYoutubeWs,
            string currentDiscordFake,
            string currentGameFake,
            bool isV2)
        {
            if (preset == null || string.IsNullOrWhiteSpace(preset.Strategy))
                return PresetSyncState.None;
            if (!string.Equals(preset.Strategy, currentStrategy, StringComparison.OrdinalIgnoreCase))
                return PresetSyncState.DifferentStrategy;

            if (!string.IsNullOrEmpty(preset.IpsetMode) &&
                !string.Equals(preset.IpsetMode, currentIpset ?? "", StringComparison.OrdinalIgnoreCase))
                return PresetSyncState.ModifiedParams;
            if (isV2 && !string.IsNullOrEmpty(preset.YoutubeWsMode) &&
                !string.Equals(preset.YoutubeWsMode, currentYoutubeWs ?? "", StringComparison.OrdinalIgnoreCase))
                return PresetSyncState.ModifiedParams;
            if (!string.IsNullOrEmpty(preset.DiscordFake) &&
                !string.Equals(preset.DiscordFake, currentDiscordFake ?? "", StringComparison.OrdinalIgnoreCase))
                return PresetSyncState.ModifiedParams;
            if (!string.IsNullOrEmpty(preset.GameFake) &&
                !string.Equals(preset.GameFake, currentGameFake ?? "", StringComparison.OrdinalIgnoreCase))
                return PresetSyncState.ModifiedParams;

            return PresetSyncState.ExactMatch;
        }
        static readonly object gate = new object();
        static List<BypassPreset> cache;

        static string FilePath
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "presets.json"); }
        }

        public static void Reload()
        {
            lock (gate)
            {
                cache = null;
            }
        }

        public static List<BypassPreset> LoadFromFile(string path)
        {
            List<BypassPreset> list = new List<BypassPreset>();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return list;
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                List<BypassPreset> parsed = JsonSerializer.Deserialize<List<BypassPreset>>(json);
                if (parsed != null)
                {
                    foreach (BypassPreset p in parsed)
                    {
                        if (p == null || string.IsNullOrWhiteSpace(p.Strategy)) continue;
                        if (string.IsNullOrWhiteSpace(p.Id))
                            p.Id = Guid.NewGuid().ToString("N");
                        if (string.IsNullOrWhiteSpace(p.Name))
                            p.Name = p.Strategy;
                        list.Add(p);
                    }
                }
            }
            catch { }
            return SortPresets(list);
        }

        public static void SaveToFile(string path, IList<BypassPreset> items)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            List<BypassPreset> clean = SortPresets(items);
            string json = JsonSerializer.Serialize(clean, new JsonSerializerOptions { WriteIndented = true });
            string tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, path, true);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        public static List<BypassPreset> SortPresets(IEnumerable<BypassPreset> source)
        {
            List<BypassPreset> list = new List<BypassPreset>();
            if (source != null)
            {
                foreach (BypassPreset p in source)
                {
                    if (p != null && !string.IsNullOrWhiteSpace(p.Strategy))
                        list.Add(p);
                }
            }
            list.Sort(delegate(BypassPreset a, BypassPreset b)
            {
                int tierCmp = b.PriorityTier.CompareTo(a.PriorityTier);
                if (tierCmp != 0) return tierCmp;
                int verCmp = b.Verified.CompareTo(a.Verified);
                if (verCmp != 0) return verCmp;
                int voiceCmp = b.VoiceOk.CompareTo(a.VoiceOk);
                if (voiceCmp != 0) return voiceCmp;
                long pa = a.AvgPingMs >= 0 ? a.AvgPingMs : long.MaxValue;
                long pb = b.AvgPingMs >= 0 ? b.AvgPingMs : long.MaxValue;
                int pingCmp = pa.CompareTo(pb);
                if (pingCmp != 0) return pingCmp;
                return string.Compare(a.Name ?? a.Strategy, b.Name ?? b.Strategy, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        static List<BypassPreset> EnsureLoaded()
        {
            if (cache == null)
                cache = LoadFromFile(FilePath);
            return cache;
        }

        public static List<BypassPreset> GetAll()
        {
            lock (gate)
            {
                return new List<BypassPreset>(EnsureLoaded());
            }
        }

        public static void SaveAll(IList<BypassPreset> items)
        {
            lock (gate)
            {
                List<BypassPreset> sorted = SortPresets(items);
                SaveToFile(FilePath, sorted);
                cache = sorted;
            }
        }

        public static void AddOrUpdate(BypassPreset preset)
        {
            if (preset == null || string.IsNullOrWhiteSpace(preset.Strategy)) return;
            if (string.IsNullOrWhiteSpace(preset.Id))
                preset.Id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(preset.Name))
                preset.Name = preset.Strategy;
            if (preset.CreatedAt == DateTime.MinValue)
                preset.CreatedAt = DateTime.Now;

            lock (gate)
            {
                List<BypassPreset> cur = new List<BypassPreset>(EnsureLoaded());
                int idx = cur.FindIndex(delegate(BypassPreset x)
                {
                    return string.Equals(x.Id, preset.Id, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.Strategy, preset.Strategy, StringComparison.OrdinalIgnoreCase);
                });
                if (idx >= 0) cur[idx] = preset;
                else cur.Add(preset);
                List<BypassPreset> sorted = SortPresets(cur);
                SaveToFile(FilePath, sorted);
                cache = sorted;
            }
        }

        public static void Remove(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            lock (gate)
            {
                List<BypassPreset> cur = new List<BypassPreset>(EnsureLoaded());
                cur.RemoveAll(delegate(BypassPreset x)
                {
                    return string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase);
                });
                SaveToFile(FilePath, cur);
                cache = cur;
            }
            if (string.Equals(GetActivePresetId(), id, StringComparison.OrdinalIgnoreCase))
                SetActivePresetId("");
        }

        public static string GetActivePresetId()
        {
            return Settings.Get("ActivePresetId", "");
        }

        public static void SetActivePresetId(string id)
        {
            Settings.Set("ActivePresetId", id ?? "");
        }

        public static bool ApplyPreset(BypassPreset preset, out string summary)
        {
            summary = "";
            if (preset == null || string.IsNullOrWhiteSpace(preset.Strategy))
            {
                summary = "Пресет не выбран.";
                return false;
            }
            if (!Zapret.HasActiveVersion)
            {
                summary = "Не выбрана активная версия Zapret.";
                return false;
            }
            if (!File.Exists(Zapret.BatPath(preset.Strategy)))
            {
                summary = "Стратегия «" + preset.Strategy + "» отсутствует в текущей версии Zapret.";
                return false;
            }

            if (!string.IsNullOrEmpty(preset.IpsetMode))
                Zapret.SetIpset(preset.IpsetMode);
            if (Zapret.IsV2 && !string.IsNullOrEmpty(preset.YoutubeWsMode))
                Zapret.SaveYoutubeWsMode(preset.YoutubeWsMode);
            if (!string.IsNullOrEmpty(preset.DiscordFake) && !string.IsNullOrEmpty(preset.GameFake))
                Zapret.ApplyFakePair("ACTIVE_DISCORD_UDP.bin", preset.DiscordFake, "ACTIVE_GAME_UDP.bin", preset.GameFake);
            else if (!string.IsNullOrEmpty(preset.DiscordFake))
                Zapret.ApplyFake("ACTIVE_DISCORD_UDP.bin", preset.DiscordFake);
            else if (!string.IsNullOrEmpty(preset.GameFake))
                Zapret.ApplyFake("ACTIVE_GAME_UDP.bin", preset.GameFake);

            Settings.Set("LastStrategy", preset.Strategy);
            Settings.SetBool("BypassDesired", true);
            SetActivePresetId(preset.Id);

            bool ok = Zapret.StartBypass(preset.Strategy);
            summary = ok
                ? ("Применён пресет «" + preset.Strategy + "» (" + preset.ParamsSummary() + ")")
                : ("Параметры «" + preset.Strategy + "» применены, но запуск обхода завершился ошибкой.");
            return ok;
        }
    }
}
