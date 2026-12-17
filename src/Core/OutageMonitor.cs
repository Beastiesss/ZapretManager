using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    public enum OutageSeverity
    {
        Normal = 0,
        ElevatedComplaints = 1,
        RegionalMassSpike = 2,
        GlobalServerOutage = 3
    }

    public sealed class ServiceOutageStatus
    {
        public string ServiceName = "";
        public OutageSeverity Severity = OutageSeverity.Normal;
        public bool OfficialChecked;
        public bool OfficialOperational = true;
        public string OfficialIndicator = "none";
        public string OfficialSummary = "";
        public string AffectedComponents = "";
        public bool RegionalChecked;
        public bool RegionalNetworkUnavailable;
        public bool RegionalHighComplaints;
        public int RegionalDownCities;
        public string RegionalLevelLabel = "";
        public string RegionalDescription = "";
        public DateTime LastOutageLocal = DateTime.MinValue;
        public string DetailsUrl = "";
        public DateTime CheckedAtUtc = DateTime.MinValue;

        public bool HasAnyData
        {
            get { return OfficialChecked || RegionalChecked; }
        }

        public bool IsGlobalServerOutage
        {
            get { return Severity == OutageSeverity.GlobalServerOutage; }
        }

        public bool IsRegionalMassSpike
        {
            get { return Severity == OutageSeverity.RegionalMassSpike; }
        }

        public bool NeedsAlertBanner
        {
            get { return Severity >= OutageSeverity.RegionalMassSpike; }
        }

        public ServiceOutageStatus Clone()
        {
            return (ServiceOutageStatus)MemberwiseClone();
        }

        public string IncidentSignature()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3}|{4}",
                ServiceName ?? "",
                (int)Severity,
                OfficialSummary ?? "",
                RegionalHighComplaints ? "1" : "0",
                RegionalDownCities >= 3 ? "cities" : "0");
        }

        public string BuildBannerText()
        {
            if (Severity == OutageSeverity.GlobalServerOutage)
            {
                if (string.Equals(ServiceName, "Discord", StringComparison.OrdinalIgnoreCase)
                    && OfficialChecked
                    && !OfficialOperational)
                {
                    string det = !string.IsNullOrWhiteSpace(OfficialSummary)
                        ? OfficialSummary
                        : "перебои в работе серверов";
                    return "Глобальный сбой на серверах Discord: " + det + " — менять стратегию обхода не нужно";
                }
                return "Внешний сбой " + ServiceName + ": серверы сервиса сейчас недоступны — проблема не в стратегии обхода";
            }

            if (Severity == OutageSeverity.RegionalMassSpike)
            {
                string cities = RegionalDownCities > 0
                    ? (" (городов со сбоями: " + RegionalDownCities + ")")
                    : "";
                string tail = OfficialChecked && OfficialOperational
                    ? " — серверы работают, возможна волна блокировок"
                    : " — фиксируются массовые перебои";
                return "Массовый всплеск жалоб в РФ: " + ServiceName + cities + tail;
            }

            return "";
        }

        public string BuildTooltipBody(bool localReady, bool localOk, long localPingMs)
        {
            StringBuilder sb = new StringBuilder();
            string localText = !localReady
                ? "проверка ещё не выполнялась"
                : (localOk
                    ? ("доступен" + (localPingMs >= 0 ? (" (" + localPingMs + " мс)") : ""))
                    : "недоступен");
            sb.Append("• Ваше подключение: ").Append(localText);

            if (string.Equals(ServiceName, "Discord", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine();
                string offText = !OfficialChecked
                    ? "данные загружаются…"
                    : (OfficialOperational
                        ? "работают штатно"
                        : ("СБОЙ — " + (!string.IsNullOrWhiteSpace(OfficialSummary) ? OfficialSummary : "перебои на стороне Discord")));
                sb.Append("• Серверы Discord (Discord Status): ").Append(offText);
            }

            sb.AppendLine();
            string regText = !RegionalChecked
                ? "данные загружаются…"
                : (!string.IsNullOrWhiteSpace(RegionalDescription)
                    ? RegionalDescription
                    : (!string.IsNullOrWhiteSpace(RegionalLevelLabel)
                        ? RegionalLevelLabel
                        : "массовых сбоев не зафиксировано"));
            sb.Append("• Мониторинг сбоев РФ (Detector404): ").Append(regText);

            if (RegionalChecked)
            {
                sb.AppendLine();
                sb.Append("• Городов со сбоями: ").Append(RegionalDownCities);
                if (LastOutageLocal > DateTime.MinValue)
                    sb.Append("  •  Последний сбой: ").Append(LastOutageLocal.ToString("dd.MM.yyyy"));
            }

            if (CheckedAtUtc > DateTime.MinValue)
            {
                sb.AppendLine();
                sb.Append("• Обновлено: ").Append(CheckedAtUtc.ToLocalTime().ToString("HH:mm"));
            }

            return sb.ToString();
        }
    }

    public sealed class OutageSnapshot
    {
        public ServiceOutageStatus Discord = new ServiceOutageStatus
        {
            ServiceName = "Discord",
            DetailsUrl = "https://detector404.ru/discord"
        };

        public ServiceOutageStatus YouTube = new ServiceOutageStatus
        {
            ServiceName = "YouTube",
            DetailsUrl = "https://detector404.ru/youtube"
        };

        public DateTime UpdatedAtUtc = DateTime.MinValue;

        public OutageSnapshot Clone()
        {
            return new OutageSnapshot
            {
                Discord = Discord != null ? Discord.Clone() : new ServiceOutageStatus { ServiceName = "Discord" },
                YouTube = YouTube != null ? YouTube.Clone() : new ServiceOutageStatus { ServiceName = "YouTube" },
                UpdatedAtUtc = UpdatedAtUtc
            };
        }

        public bool TryBuildActiveBanner(
            HashSet<string> dismissedSignatures,
            out string text,
            out bool isDanger,
            out string detailsUrl,
            out List<string> activeSignatures)
        {
            text = "";
            isDanger = false;
            detailsUrl = "";
            activeSignatures = new List<string>();

            List<ServiceOutageStatus> active = new List<ServiceOutageStatus>();
            foreach (ServiceOutageStatus s in new[] { Discord, YouTube })
            {
                if (s == null || !s.NeedsAlertBanner) continue;
                string sig = s.IncidentSignature();
                if (dismissedSignatures != null && dismissedSignatures.Contains(sig)) continue;
                active.Add(s);
                activeSignatures.Add(sig);
            }

            if (active.Count == 0)
                return false;

            if (active.Count >= 2)
            {
                isDanger = Discord.IsGlobalServerOutage || YouTube.IsGlobalServerOutage;
                ServiceOutageStatus primary = Discord.Severity >= YouTube.Severity ? Discord : YouTube;
                detailsUrl = primary.DetailsUrl;
                text = isDanger
                    ? "Внешний сбой сервисов Discord и YouTube — подробности при наведении на индикаторы пинга сверху"
                    : "Массовый всплеск жалоб в РФ на Discord и YouTube — подробности при наведении на индикаторы сверху";
                return true;
            }

            ServiceOutageStatus single = active[0];
            isDanger = single.IsGlobalServerOutage;
            detailsUrl = single.DetailsUrl;
            text = single.BuildBannerText();
            return !string.IsNullOrWhiteSpace(text);
        }
    }

    public static class OutageMonitor
    {
        const string DiscordOfficialApiUrl = "https://discordstatus.com/api/v2/summary.json";
        const string Detector404DiscordUrl = "https://detector404.ru/discord";
        const string Detector404YouTubeUrl = "https://detector404.ru/youtube";

        static readonly string[] CoreDiscordComponents = new[]
        {
            "API",
            "Gateway",
            "Media Proxy",
            "Voice",
            "CloudFlare"
        };

        static readonly string[] EuVoiceRegions = new[]
        {
            "Frankfurt",
            "Rotterdam",
            "Stockholm",
            "Finland",
            "Russia",
            "Warsaw"
        };

        static readonly Regex RxJsonLd = new Regex(
            "<script[^>]*type=[\"']application/ld\\+json[\"'][^>]*>([\\s\\S]*?)</script>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex RxSocialSpan = new Regex(
            "<span[^>]*class=[\"'][^\"']*\\bsocial\\b[^\"']*[\"'][^>]*data-state=[\"']([^\"']+)[\"'][^>]*>([^<(]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex RxLeadingDetector = new Regex(
            @"^По\s+данным\s+Detector404\s*,?\s*(?:на\s+\d{2}\.\d{2}\.\d{4}\s*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly SemaphoreSlim refreshLock = new SemaphoreSlim(1, 1);
        static volatile OutageSnapshot current = new OutageSnapshot();

        public static OutageSnapshot Current
        {
            get { return current; }
        }

        public static void SetSnapshotForTesting(OutageSnapshot snap)
        {
            current = snap ?? new OutageSnapshot();
        }

        static string CachePath
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "cache", "outage_snapshot.json"); }
        }

        static bool ContainsName(string[] list, string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return false;
            foreach (string item in list)
            {
                if (string.Equals(item, candidate, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static string LocalizeComponentName(string name)
        {
            if (string.Equals(name, "Media Proxy", StringComparison.OrdinalIgnoreCase)) return "Media Proxy";
            if (string.Equals(name, "Voice", StringComparison.OrdinalIgnoreCase)) return "Голос";
            return name;
        }

        public static void ParseDiscordStatusJson(string json, ServiceOutageStatus target)
        {
            if (target == null || string.IsNullOrWhiteSpace(json)) return;

            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                JsonElement root = doc.RootElement;
                string indicator = "none";
                string statusDesc = "";

                if (root.TryGetProperty("status", out JsonElement statusEl) && statusEl.ValueKind == JsonValueKind.Object)
                {
                    if (statusEl.TryGetProperty("indicator", out JsonElement indEl) && indEl.ValueKind == JsonValueKind.String)
                        indicator = (indEl.GetString() ?? "none").Trim();
                    if (statusEl.TryGetProperty("description", out JsonElement descEl) && descEl.ValueKind == JsonValueKind.String)
                        statusDesc = (descEl.GetString() ?? "").Trim();
                }

                string activeIncidentName = "";
                if (root.TryGetProperty("incidents", out JsonElement incArr) && incArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement inc in incArr.EnumerateArray())
                    {
                        string st = inc.TryGetProperty("status", out JsonElement stEl) ? (stEl.GetString() ?? "").Trim() : "";
                        if (string.Equals(st, "resolved", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(st, "postmortem", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string incName = inc.TryGetProperty("name", out JsonElement nEl) ? (nEl.GetString() ?? "").Trim() : "";
                        if (!string.IsNullOrEmpty(incName))
                        {
                            activeIncidentName = incName;
                            break;
                        }
                    }
                }

                bool coreDegraded = false;
                int euOutageCount = 0;
                List<string> affectedList = new List<string>();

                if (root.TryGetProperty("components", out JsonElement compArr) && compArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement comp in compArr.EnumerateArray())
                    {
                        string name = comp.TryGetProperty("name", out JsonElement cnEl) ? (cnEl.GetString() ?? "").Trim() : "";
                        string st = comp.TryGetProperty("status", out JsonElement csEl) ? (csEl.GetString() ?? "").Trim() : "";
                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(st)) continue;
                        if (string.Equals(st, "operational", StringComparison.OrdinalIgnoreCase)) continue;

                        if (ContainsName(CoreDiscordComponents, name))
                        {
                            coreDegraded = true;
                            if (affectedList.Count < 4)
                                affectedList.Add(LocalizeComponentName(name));
                        }
                        else if (ContainsName(EuVoiceRegions, name)
                            && (string.Equals(st, "partial_outage", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(st, "major_outage", StringComparison.OrdinalIgnoreCase)))
                        {
                            euOutageCount++;
                            if (affectedList.Count < 4)
                                affectedList.Add("Голос " + name);
                        }
                    }
                }

                bool indicatorIssue = !string.Equals(indicator, "none", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(indicator);
                bool hasGlobalIssue = indicatorIssue
                    || !string.IsNullOrEmpty(activeIncidentName)
                    || coreDegraded
                    || euOutageCount >= 2;

                target.OfficialChecked = true;
                target.OfficialIndicator = string.IsNullOrEmpty(indicator) ? "none" : indicator;
                target.OfficialOperational = !hasGlobalIssue;
                target.AffectedComponents = string.Join(", ", affectedList);

                if (!hasGlobalIssue)
                    target.OfficialSummary = "работают штатно";
                else if (!string.IsNullOrEmpty(activeIncidentName))
                    target.OfficialSummary = affectedList.Count > 0
                        ? (activeIncidentName + " [" + target.AffectedComponents + "]")
                        : activeIncidentName;
                else if (affectedList.Count > 0)
                    target.OfficialSummary = "перебои компонентов: " + target.AffectedComponents;
                else
                    target.OfficialSummary = !string.IsNullOrEmpty(statusDesc) ? statusDesc : "зафиксированы перебои";
            }

            ComputeSeverity(target);
        }

        static bool ReadJsonBool(JsonElement valEl)
        {
            if (valEl.ValueKind == JsonValueKind.True) return true;
            if (valEl.ValueKind == JsonValueKind.False) return false;
            if (valEl.ValueKind == JsonValueKind.String)
                return string.Equals((valEl.GetString() ?? "").Trim(), "true", StringComparison.OrdinalIgnoreCase);
            if (valEl.ValueKind == JsonValueKind.Number && valEl.TryGetInt32(out int num))
                return num != 0;
            return false;
        }

        static int ReadJsonInt(JsonElement valEl)
        {
            if (valEl.ValueKind == JsonValueKind.Number && valEl.TryGetInt32(out int n))
                return n;
            if (valEl.ValueKind == JsonValueKind.String
                && int.TryParse((valEl.GetString() ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s))
                return s;
            return 0;
        }

        static long ReadJsonLong(JsonElement valEl)
        {
            if (valEl.ValueKind == JsonValueKind.Number && valEl.TryGetInt64(out long n))
                return n;
            if (valEl.ValueKind == JsonValueKind.String
                && long.TryParse((valEl.GetString() ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long s))
                return s;
            return 0;
        }

        static bool TryExtractDatasetElement(JsonElement el, out JsonElement datasetEl)
        {
            datasetEl = default(JsonElement);
            if (el.ValueKind != JsonValueKind.Object) return false;

            if (el.TryGetProperty("@type", out JsonElement typeEl)
                && typeEl.ValueKind == JsonValueKind.String
                && string.Equals(typeEl.GetString(), "Dataset", StringComparison.OrdinalIgnoreCase))
            {
                datasetEl = el;
                return true;
            }

            if (el.TryGetProperty("@graph", out JsonElement graphEl) && graphEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in graphEl.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && item.TryGetProperty("@type", out JsonElement gType)
                        && gType.ValueKind == JsonValueKind.String
                        && string.Equals(gType.GetString(), "Dataset", StringComparison.OrdinalIgnoreCase))
                    {
                        datasetEl = item;
                        return true;
                    }
                }
            }
            return false;
        }

        static string CleanDetectorDescription(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string cleaned = RxLeadingDetector.Replace(raw.Trim(), "").Trim();
            if (cleaned.Length > 1 && char.IsLower(cleaned[0]))
                cleaned = char.ToUpper(cleaned[0], CultureInfo.GetCultureInfo("ru-RU")) + cleaned.Substring(1);
            return cleaned;
        }

        public static void ParseDetector404Html(string html, ServiceOutageStatus target)
        {
            if (target == null || string.IsNullOrWhiteSpace(html)) return;

            bool parsedDataset = false;
            foreach (Match m in RxJsonLd.Matches(html))
            {
                string jsonBlock = m.Groups[1].Value;
                if (string.IsNullOrWhiteSpace(jsonBlock)) continue;
                try
                {
                    using (JsonDocument doc = JsonDocument.Parse(jsonBlock))
                    {
                        JsonElement dsEl;
                        if (!TryExtractDatasetElement(doc.RootElement, out dsEl))
                            continue;

                        if (dsEl.TryGetProperty("description", out JsonElement descEl) && descEl.ValueKind == JsonValueKind.String)
                            target.RegionalDescription = CleanDetectorDescription(descEl.GetString());

                        if (dsEl.TryGetProperty("variableMeasured", out JsonElement vmArr) && vmArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (JsonElement varEl in vmArr.EnumerateArray())
                            {
                                if (varEl.ValueKind != JsonValueKind.Object) continue;
                                string propId = varEl.TryGetProperty("propertyID", out JsonElement pEl)
                                    ? (pEl.GetString() ?? "").Trim()
                                    : "";
                                if (!varEl.TryGetProperty("value", out JsonElement vEl))
                                    continue;

                                if (string.Equals(propId, "network_unavailable", StringComparison.OrdinalIgnoreCase))
                                    target.RegionalNetworkUnavailable = ReadJsonBool(vEl);
                                else if (string.Equals(propId, "high_complaint_volume", StringComparison.OrdinalIgnoreCase))
                                    target.RegionalHighComplaints = ReadJsonBool(vEl);
                                else if (string.Equals(propId, "down_cities_count", StringComparison.OrdinalIgnoreCase))
                                    target.RegionalDownCities = Math.Max(0, ReadJsonInt(vEl));
                                else if (string.Equals(propId, "last_outage", StringComparison.OrdinalIgnoreCase))
                                {
                                    long unixSec = ReadJsonLong(vEl);
                                    if (unixSec > 1000000000L && unixSec < 4102444800L)
                                        target.LastOutageLocal = DateTimeOffset.FromUnixTimeSeconds(unixSec).LocalDateTime;
                                }
                            }
                        }
                        parsedDataset = true;
                        break;
                    }
                }
                catch
                {
                }
            }

            Match socialMatch = RxSocialSpan.Match(html);
            if (socialMatch.Success)
            {
                string state = socialMatch.Groups[1].Value.Trim();
                string rawLabel = WebUtility.HtmlDecode(socialMatch.Groups[2].Value);
                rawLabel = rawLabel.Replace('\u2013', '—').Replace('\u2014', '—');
                rawLabel = Regex.Replace(rawLabel, @"\s+", " ").Trim();
                if (!string.IsNullOrEmpty(rawLabel))
                    target.RegionalLevelLabel = rawLabel;
                if (string.Equals(state, "bad", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(state, "down", StringComparison.OrdinalIgnoreCase))
                    target.RegionalHighComplaints = true;
            }

            if (parsedDataset || !string.IsNullOrEmpty(target.RegionalLevelLabel))
            {
                target.RegionalChecked = true;
                ComputeSeverity(target);
            }
        }

        public static void ComputeSeverity(ServiceOutageStatus s)
        {
            if (s == null) return;
            string slug = string.IsNullOrEmpty(s.ServiceName) ? "discord" : s.ServiceName.Trim().ToLowerInvariant();
            bool officialDown = s.OfficialChecked && !s.OfficialOperational;
            bool netDown = s.RegionalChecked && s.RegionalNetworkUnavailable;

            if (officialDown || netDown)
            {
                s.Severity = OutageSeverity.GlobalServerOutage;
                s.DetailsUrl = (string.Equals(slug, "discord", StringComparison.OrdinalIgnoreCase) && officialDown)
                    ? "https://discordstatus.com"
                    : ("https://detector404.ru/" + slug);
                return;
            }

            if (s.RegionalChecked && (s.RegionalHighComplaints || s.RegionalDownCities >= 3))
            {
                s.Severity = OutageSeverity.RegionalMassSpike;
                s.DetailsUrl = "https://detector404.ru/" + slug;
                return;
            }

            if (s.RegionalChecked
                && (s.RegionalDownCities > 0
                    || (s.RegionalLevelLabel != null && s.RegionalLevelLabel.IndexOf("умеренно", StringComparison.OrdinalIgnoreCase) >= 0)
                    || (s.RegionalDescription != null && s.RegionalDescription.IndexOf("больше обычного", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                s.Severity = OutageSeverity.ElevatedComplaints;
                s.DetailsUrl = "https://detector404.ru/" + slug;
                return;
            }

            s.Severity = OutageSeverity.Normal;
            s.DetailsUrl = "https://detector404.ru/" + slug;
        }

        static async Task<string> FetchTextOnceAsync(string url, bool useProxy, int timeoutSec, CancellationToken token)
        {
            using (HttpClientHandler handler = new HttpClientHandler
            {
                UseProxy = useProxy,
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            })
            using (HttpClient client = new HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromSeconds(timeoutSec);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretManager/2.5 (+https://github.com/Beastiesss/ZapretManager)");

                using (HttpResponseMessage resp = await client.GetAsync(url, token).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                        return null;
                    return await resp.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                }
            }
        }

        static async Task<string> FetchTextSafeAsync(string url, int timeoutSec, CancellationToken token)
        {
            try
            {
                return await FetchTextOnceAsync(url, useProxy: true, timeoutSec, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested)
                    return null;
            }
            catch (HttpRequestException)
            {
            }
            catch
            {
                return null;
            }

            try
            {
                return await FetchTextOnceAsync(url, useProxy: false, timeoutSec, token).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }

        static bool IsStale(OutageSnapshot snap, TimeSpan minInterval)
        {
            if (snap == null || snap.UpdatedAtUtc == DateTime.MinValue)
                return true;
            if (!snap.Discord.HasAnyData && !snap.YouTube.HasAnyData)
                return true;
            return (DateTime.UtcNow - snap.UpdatedAtUtc) >= minInterval;
        }

        public static async Task<OutageSnapshot> RefreshIfStaleAsync(TimeSpan minInterval, CancellationToken token)
        {
            OutageSnapshot snapshotRef = current;
            if (!IsStale(snapshotRef, minInterval))
                return snapshotRef;

            await refreshLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                snapshotRef = current;
                if (!IsStale(snapshotRef, minInterval))
                    return snapshotRef;

                Task<string> dsOfficialTask = FetchTextSafeAsync(DiscordOfficialApiUrl, 7, token);
                Task<string> dsRegionalTask = FetchTextSafeAsync(Detector404DiscordUrl, 7, token);
                Task<string> ytRegionalTask = FetchTextSafeAsync(Detector404YouTubeUrl, 7, token);

                await Task.WhenAll(dsOfficialTask, dsRegionalTask, ytRegionalTask).ConfigureAwait(false);

                string dsOfficial = dsOfficialTask.Result;
                string dsRegional = dsRegionalTask.Result;
                string ytRegional = ytRegionalTask.Result;

                if (string.IsNullOrEmpty(dsOfficial) && string.IsNullOrEmpty(dsRegional) && string.IsNullOrEmpty(ytRegional))
                    return snapshotRef;

                OutageSnapshot next = snapshotRef.Clone();
                DateTime nowUtc = DateTime.UtcNow;

                if (!string.IsNullOrEmpty(dsOfficial))
                {
                    ParseDiscordStatusJson(dsOfficial, next.Discord);
                    next.Discord.CheckedAtUtc = nowUtc;
                }
                if (!string.IsNullOrEmpty(dsRegional))
                {
                    ParseDetector404Html(dsRegional, next.Discord);
                    next.Discord.CheckedAtUtc = nowUtc;
                }
                if (!string.IsNullOrEmpty(ytRegional))
                {
                    ParseDetector404Html(ytRegional, next.YouTube);
                    next.YouTube.CheckedAtUtc = nowUtc;
                }

                next.UpdatedAtUtc = nowUtc;
                current = next;
                SaveCached(next);
                return next;
            }
            catch
            {
                return current;
            }
            finally
            {
                refreshLock.Release();
            }
        }

        static void SaveCached(OutageSnapshot snap)
        {
            if (snap == null) return;
            try
            {
                string path = CachePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (MemoryStream ms = new MemoryStream())
                using (Utf8JsonWriter w = new Utf8JsonWriter(ms))
                {
                    w.WriteStartObject();
                    w.WriteString("updatedAtUtc", snap.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
                    WriteServiceJson(w, "discord", snap.Discord);
                    WriteServiceJson(w, "youtube", snap.YouTube);
                    w.WriteEndObject();
                    w.Flush();
                    File.WriteAllBytes(path, ms.ToArray());
                }
            }
            catch
            {
            }
        }

        static void WriteServiceJson(Utf8JsonWriter w, string key, ServiceOutageStatus s)
        {
            w.WriteStartObject(key);
            w.WriteString("serviceName", s.ServiceName ?? "");
            w.WriteNumber("severity", (int)s.Severity);
            w.WriteBoolean("officialChecked", s.OfficialChecked);
            w.WriteBoolean("officialOperational", s.OfficialOperational);
            w.WriteString("officialIndicator", s.OfficialIndicator ?? "none");
            w.WriteString("officialSummary", s.OfficialSummary ?? "");
            w.WriteString("affectedComponents", s.AffectedComponents ?? "");
            w.WriteBoolean("regionalChecked", s.RegionalChecked);
            w.WriteBoolean("regionalNetworkUnavailable", s.RegionalNetworkUnavailable);
            w.WriteBoolean("regionalHighComplaints", s.RegionalHighComplaints);
            w.WriteNumber("regionalDownCities", s.RegionalDownCities);
            w.WriteString("regionalLevelLabel", s.RegionalLevelLabel ?? "");
            w.WriteString("regionalDescription", s.RegionalDescription ?? "");
            w.WriteString("detailsUrl", s.DetailsUrl ?? "");
            w.WriteString("lastOutageLocal", s.LastOutageLocal > DateTime.MinValue ? s.LastOutageLocal.ToString("O", CultureInfo.InvariantCulture) : "");
            w.WriteString("checkedAtUtc", s.CheckedAtUtc > DateTime.MinValue ? s.CheckedAtUtc.ToString("O", CultureInfo.InvariantCulture) : "");
            w.WriteEndObject();
        }

        static ServiceOutageStatus ReadServiceJson(JsonElement obj, string fallbackName)
        {
            ServiceOutageStatus s = new ServiceOutageStatus { ServiceName = fallbackName };
            if (obj.ValueKind != JsonValueKind.Object) return s;

            s.OfficialChecked = obj.TryGetProperty("officialChecked", out JsonElement oc) && oc.ValueKind == JsonValueKind.True;
            s.OfficialOperational = !obj.TryGetProperty("officialOperational", out JsonElement oo) || oo.ValueKind == JsonValueKind.True;
            s.OfficialIndicator = obj.TryGetProperty("officialIndicator", out JsonElement oi) ? (oi.GetString() ?? "none") : "none";
            s.OfficialSummary = obj.TryGetProperty("officialSummary", out JsonElement os) ? (os.GetString() ?? "") : "";
            s.AffectedComponents = obj.TryGetProperty("affectedComponents", out JsonElement ac) ? (ac.GetString() ?? "") : "";
            s.RegionalChecked = obj.TryGetProperty("regionalChecked", out JsonElement rc) && rc.ValueKind == JsonValueKind.True;
            s.RegionalNetworkUnavailable = obj.TryGetProperty("regionalNetworkUnavailable", out JsonElement rn) && rn.ValueKind == JsonValueKind.True;
            s.RegionalHighComplaints = obj.TryGetProperty("regionalHighComplaints", out JsonElement rh) && rh.ValueKind == JsonValueKind.True;
            s.RegionalDownCities = obj.TryGetProperty("regionalDownCities", out JsonElement rdc) && rdc.TryGetInt32(out int cnt) ? cnt : 0;
            s.RegionalLevelLabel = obj.TryGetProperty("regionalLevelLabel", out JsonElement rll) ? (rll.GetString() ?? "") : "";
            s.RegionalDescription = obj.TryGetProperty("regionalDescription", out JsonElement rdesc) ? (rdesc.GetString() ?? "") : "";
            s.DetailsUrl = obj.TryGetProperty("detailsUrl", out JsonElement du) ? (du.GetString() ?? "") : "";

            if (obj.TryGetProperty("lastOutageLocal", out JsonElement lo) && lo.ValueKind == JsonValueKind.String)
            {
                if (DateTime.TryParse(lo.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dt))
                    s.LastOutageLocal = dt;
            }
            if (obj.TryGetProperty("checkedAtUtc", out JsonElement cu) && cu.ValueKind == JsonValueKind.String)
            {
                if (DateTime.TryParse(cu.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime cuDt))
                    s.CheckedAtUtc = cuDt;
            }

            ComputeSeverity(s);
            return s;
        }

        public static void LoadCached()
        {
            try
            {
                string path = CachePath;
                if (!File.Exists(path)) return;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(raw)) return;

                using (JsonDocument doc = JsonDocument.Parse(raw))
                {
                    JsonElement root = doc.RootElement;
                    if (!root.TryGetProperty("updatedAtUtc", out JsonElement updEl) || updEl.ValueKind != JsonValueKind.String)
                        return;
                    if (!DateTime.TryParse(updEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime upd))
                        return;
                    if ((DateTime.UtcNow - upd) > TimeSpan.FromMinutes(30))
                        return;

                    OutageSnapshot loaded = new OutageSnapshot { UpdatedAtUtc = upd };
                    if (root.TryGetProperty("discord", out JsonElement dsEl))
                        loaded.Discord = ReadServiceJson(dsEl, "Discord");
                    if (root.TryGetProperty("youtube", out JsonElement ytEl))
                        loaded.YouTube = ReadServiceJson(ytEl, "YouTube");
                    current = loaded;
                }
            }
            catch
            {
            }
        }
    }
}
