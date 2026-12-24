using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ZapretManager
{
    public sealed class DomainListEntry
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public List<string> Domains { get; set; } = new List<string>();
        public bool Enabled { get; set; }
        public bool IsBuiltIn { get; set; }
        public string PresetKey { get; set; }

        public string PreviewText()
        {
            if (Domains == null || Domains.Count == 0) return "—";
            if (Domains.Count <= 3) return string.Join(", ", Domains);
            return Domains[0] + ", " + Domains[1] + ", " + Domains[2] + "  (+" + (Domains.Count - 3) + ")";
        }

        public bool Matches(string query, string[] extraKeywords = null)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            string q = query.Trim();
            if (!string.IsNullOrEmpty(Title) && Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (Domains != null)
            {
                foreach (string d in Domains)
                {
                    if (!string.IsNullOrEmpty(d) && d.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            if (extraKeywords != null)
            {
                foreach (string kw in extraKeywords)
                {
                    if (!string.IsNullOrEmpty(kw) && kw.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            return false;
        }
    }

    public sealed class DomainListStoreData
    {
        public List<DomainListEntry> General { get; set; } = new List<DomainListEntry>();
        public List<DomainListEntry> Exclude { get; set; } = new List<DomainListEntry>();
    }

    public static class DomainListStore
    {
        public const string FlowsealEmptyFallback = "# Never leave this file empty\r\ndomain.example.abc\r\n";

        public static readonly ServicePreset[] ExclusionPresets = new[]
        {
            new ServicePreset
            {
                Title = "Госуслуги",
                Keywords = new[] { "госуслуги", "gosuslugi", "esia", "гос", "налоги", "nalog" },
                Domains = new[] { "gosuslugi.ru", "esia.gosuslugi.ru", "nalog.gov.ru", "gov.ru" }
            },
            new ServicePreset
            {
                Title = "Сбербанк",
                Keywords = new[] { "сбер", "сбербанк", "sber", "sberbank", "банк" },
                Domains = new[] { "sberbank.ru", "online.sberbank.ru", "sber.ru", "sberdevices.ru" }
            },
            new ServicePreset
            {
                Title = "Т-Банк (Тинькофф)",
                Keywords = new[] { "тбанк", "т-банк", "тинькофф", "tbank", "tinkoff", "банк" },
                Domains = new[] { "tbank.ru", "tinkoff.ru", "cdn-tinkoff.ru", "acdn.tinkoff.ru" }
            },
            new ServicePreset
            {
                Title = "ВТБ и Альфа-Банк",
                Keywords = new[] { "втб", "vtb", "альфа", "alfabank", "банк" },
                Domains = new[] { "vtb.ru", "online.vtb.ru", "alfabank.ru", "alfa.me" }
            },
            new ServicePreset
            {
                Title = "Яндекс",
                Keywords = new[] { "яндекс", "yandex", "ya.ru", "музыка", "такси", "почта" },
                Domains = new[] { "yandex.ru", "ya.ru", "yandex.net", "yastatic.net" }
            },
            new ServicePreset
            {
                Title = "VK и Mail.ru",
                Keywords = new[] { "вк", "vk", "вконтакте", "mail", "мейл", "почта" },
                Domains = new[] { "vk.com", "vk.ru", "userapi.com", "mail.ru", "ok.ru" }
            },
            new ServicePreset
            {
                Title = "Ozon и Wildberries",
                Keywords = new[] { "ozon", "озон", "wildberries", "вб", "wb", "маркетплейс" },
                Domains = new[] { "ozon.ru", "ozone.ru", "wildberries.ru", "wb.ru" }
            },
            new ServicePreset
            {
                Title = "Кинопоиск и Rutube",
                Keywords = new[] { "кинопоиск", "kinopoisk", "rutube", "рутуб", "видео" },
                Domains = new[] { "kinopoisk.ru", "rutube.ru", "hd.kinopoisk.ru" }
            },
            new ServicePreset
            {
                Title = "Steam (загрузки РФ)",
                Keywords = new[] { "steam", "стим", "игры", "valve", "загрузка" },
                Domains = new[] { "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com" }
            }
        };

        static string StorePath
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "domain_lists.json"); }
        }

        public static string NormalizeDomainToken(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) return null;

            int schemeIdx = s.IndexOf("://", StringComparison.Ordinal);
            if (schemeIdx >= 0)
                s = s.Substring(schemeIdx + 3);

            s = s.TrimStart('*');
            if (s.StartsWith(".", StringComparison.Ordinal))
                s = s.Substring(1);

            int cut = s.IndexOfAny(new[] { '/', '?', '#', '\\' });
            if (cut >= 0) s = s.Substring(0, cut);

            int atIdx = s.LastIndexOf('@');
            if (atIdx >= 0) s = s.Substring(atIdx + 1);

            int colonIdx = s.IndexOf(':');
            if (colonIdx > 0) s = s.Substring(0, colonIdx);

            s = s.Trim().Trim('.', ',', ';', '"', '\'').ToLowerInvariant();
            if (s.StartsWith("www.", StringComparison.Ordinal) && s.Length > 4)
                s = s.Substring(4);

            if (s.Length < 3 || !s.Contains(".")) return null;
            if (string.Equals(s, "domain.example.abc", StringComparison.OrdinalIgnoreCase)) return null;
            if (s.Contains("..") || s.Contains(" ") || s.Contains("\t")) return null;

            foreach (char c in s)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '.' || c == '_';
                if (!ok) return null;
            }
            return s;
        }

        public static List<string> ParseDomainInput(string raw)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrWhiteSpace(raw)) return result;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] parts = raw.Split(new[] { '\r', '\n', ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string norm = NormalizeDomainToken(part);
                if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
                    result.Add(norm);
            }
            return result;
        }

        public static ServicePreset[] PresetsFor(bool isExclude)
        {
            return isExclude ? ExclusionPresets : ServicePresets.All;
        }

        public static string[] GetKeywordsForEntry(DomainListEntry entry, bool isExclude)
        {
            if (entry == null || !entry.IsBuiltIn || string.IsNullOrEmpty(entry.PresetKey)) return null;
            foreach (ServicePreset sp in PresetsFor(isExclude))
            {
                if (string.Equals(sp.Title, entry.PresetKey, StringComparison.OrdinalIgnoreCase))
                    return sp.Keywords;
            }
            return null;
        }

        public static DomainListStoreData LoadStoreFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return new DomainListStoreData();
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                DomainListStoreData data = JsonSerializer.Deserialize<DomainListStoreData>(json);
                if (data == null) return new DomainListStoreData();
                if (data.General == null) data.General = new List<DomainListEntry>();
                if (data.Exclude == null) data.Exclude = new List<DomainListEntry>();
                return data;
            }
            catch
            {
                return new DomainListStoreData();
            }
        }

        public static void SaveStoreFile(string path, DomainListStoreData data)
        {
            if (string.IsNullOrWhiteSpace(path) || data == null) return;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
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

        public static List<DomainListEntry> BuildMergedEntries(bool isExclude, IList<DomainListEntry> savedEntries, string activeTxtContent)
        {
            ServicePreset[] catalog = PresetsFor(isExclude);
            HashSet<string> txtDomains = new HashSet<string>(ParseDomainInput(activeTxtContent), StringComparer.OrdinalIgnoreCase);

            List<DomainListEntry> result = new List<DomainListEntry>();
            HashSet<string> usedBuiltInKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> coveredDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (savedEntries != null)
            {
                foreach (DomainListEntry se in savedEntries)
                {
                    if (se == null) continue;
                    List<string> cleanDomains = new List<string>();
                    HashSet<string> localSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (se.Domains != null)
                    {
                        foreach (string d in se.Domains)
                        {
                            string norm = NormalizeDomainToken(d);
                            if (!string.IsNullOrEmpty(norm) && localSeen.Add(norm))
                                cleanDomains.Add(norm);
                        }
                    }
                    if (cleanDomains.Count == 0) continue;

                    DomainListEntry copy = new DomainListEntry
                    {
                        Id = string.IsNullOrWhiteSpace(se.Id) ? Guid.NewGuid().ToString("N") : se.Id,
                        Title = string.IsNullOrWhiteSpace(se.Title) ? cleanDomains[0] : se.Title.Trim(),
                        Domains = cleanDomains,
                        Enabled = se.Enabled,
                        IsBuiltIn = se.IsBuiltIn,
                        PresetKey = se.PresetKey
                    };

                    if (copy.IsBuiltIn && !string.IsNullOrEmpty(copy.PresetKey))
                        usedBuiltInKeys.Add(copy.PresetKey);

                    if (!copy.Enabled && copy.Domains.Count > 0 && AllPresent(copy.Domains, txtDomains))
                        copy.Enabled = true;

                    if (copy.Enabled)
                    {
                        foreach (string d in copy.Domains)
                            coveredDomains.Add(d);
                    }

                    result.Add(copy);
                }
            }

            List<DomainListEntry> newBuiltIns = new List<DomainListEntry>();
            foreach (ServicePreset sp in catalog)
            {
                if (usedBuiltInKeys.Contains(sp.Title)) continue;
                List<string> doms = new List<string>();
                foreach (string d in sp.Domains)
                {
                    string norm = NormalizeDomainToken(d);
                    if (!string.IsNullOrEmpty(norm))
                        doms.Add(norm);
                }
                bool activeInTxt = doms.Count > 0 && AllPresent(doms, txtDomains);
                DomainListEntry entry = new DomainListEntry
                {
                    Id = "builtin:" + (isExclude ? "exc:" : "gen:") + sp.Title.ToLowerInvariant(),
                    Title = sp.Title,
                    Domains = doms,
                    Enabled = activeInTxt,
                    IsBuiltIn = true,
                    PresetKey = sp.Title
                };
                if (activeInTxt)
                {
                    foreach (string d in doms) coveredDomains.Add(d);
                }
                newBuiltIns.Add(entry);
            }

            List<DomainListEntry> discovered = new List<DomainListEntry>();
            foreach (string d in ParseDomainInput(activeTxtContent))
            {
                if (coveredDomains.Contains(d)) continue;
                discovered.Add(new DomainListEntry
                {
                    Id = "custom:" + Guid.NewGuid().ToString("N"),
                    Title = d,
                    Domains = new List<string> { d },
                    Enabled = true,
                    IsBuiltIn = false
                });
            }

            if (discovered.Count > 0)
                result.InsertRange(0, discovered);
            if (newBuiltIns.Count > 0)
                result.AddRange(newBuiltIns);

            return result;
        }

        static bool AllPresent(IList<string> subset, HashSet<string> superset)
        {
            if (subset == null || subset.Count == 0 || superset == null || superset.Count == 0) return false;
            for (int i = 0; i < subset.Count; i++)
            {
                if (!superset.Contains(subset[i])) return false;
            }
            return true;
        }

        public static string BuildRawTxtFromEntries(IList<DomainListEntry> entries)
        {
            List<string> active = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entries != null)
            {
                foreach (DomainListEntry e in entries)
                {
                    if (e == null || !e.Enabled || e.Domains == null) continue;
                    foreach (string d in e.Domains)
                    {
                        string norm = NormalizeDomainToken(d);
                        if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
                            active.Add(norm);
                    }
                }
            }
            if (active.Count == 0)
                return FlowsealEmptyFallback;
            return string.Join("\r\n", active) + "\r\n";
        }

        public static List<DomainListEntry> LoadEntries(bool isExclude)
        {
            DomainListStoreData store = LoadStoreFile(StorePath);
            string listFile = isExclude ? ProfileManager.ExcludeUserList : ProfileManager.GeneralUserList;
            string txt = ProfileManager.ReadUserList(listFile);
            IList<DomainListEntry> saved = isExclude ? store.Exclude : store.General;
            return BuildMergedEntries(isExclude, saved, txt);
        }

        public static bool SaveAndSync(bool isExclude, IList<DomainListEntry> entries)
        {
            try
            {
                DomainListStoreData store = LoadStoreFile(StorePath);
                List<DomainListEntry> clean = entries != null ? new List<DomainListEntry>(entries) : new List<DomainListEntry>();
                if (isExclude) store.Exclude = clean;
                else store.General = clean;
                SaveStoreFile(StorePath, store);

                string listFile = isExclude ? ProfileManager.ExcludeUserList : ProfileManager.GeneralUserList;
                string raw = BuildRawTxtFromEntries(clean);
                return ProfileManager.SaveUserList(listFile, raw);
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка сохранения списка доменов: " + ex.Message, LogKind.Err);
                return false;
            }
        }

        public static List<DomainListEntry> SyncFromRawText(bool isExclude, string rawText)
        {
            DomainListStoreData store = LoadStoreFile(StorePath);
            IList<DomainListEntry> saved = isExclude ? store.Exclude : store.General;
            List<DomainListEntry> resetSaved = new List<DomainListEntry>();
            if (saved != null)
            {
                foreach (DomainListEntry se in saved)
                {
                    if (se == null) continue;
                    resetSaved.Add(new DomainListEntry
                    {
                        Id = se.Id,
                        Title = se.Title,
                        Domains = se.Domains != null ? new List<string>(se.Domains) : new List<string>(),
                        Enabled = false,
                        IsBuiltIn = se.IsBuiltIn,
                        PresetKey = se.PresetKey
                    });
                }
            }
            HashSet<string> txtDomains = new HashSet<string>(ParseDomainInput(rawText), StringComparer.OrdinalIgnoreCase);
            foreach (DomainListEntry se in resetSaved)
            {
                if (se.Domains.Count > 0 && AllPresent(se.Domains, txtDomains))
                    se.Enabled = true;
            }
            List<DomainListEntry> merged = BuildMergedEntries(isExclude, resetSaved, rawText);
            SaveAndSync(isExclude, merged);
            return merged;
        }
    }
}
