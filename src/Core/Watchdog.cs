using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace ZapretManager
{
    public sealed class DiscordVoiceEndpointInfo
    {
        public string MediaWssUrl;
        public string VoiceIp;
        public int VoicePort;

        public bool HasMediaWss { get { return !string.IsNullOrEmpty(MediaWssUrl); } }
        public bool HasVoiceUdp { get { return !string.IsNullOrEmpty(VoiceIp) && VoicePort > 0 && VoicePort <= 65535; } }
    }

    public enum WatchdogVerdict
    {
        AllHealthy,
        InternetDown,
        BypassFailureDiscord,
        BypassFailureDiscordLogs,
        BypassFailureYouTube,
        ExternalServiceOutage
    }

    public sealed class WatchdogReport
    {
        public WatchdogVerdict Verdict;
        public string Reason;
    }

    public static class SmartWatchdog
    {
        static readonly string[] VoiceFailureTokens = new[]
        {
            "ICE failed",
            "NO_ROUTE",
            "ICE_CHECKING => DISCONNECTED",
            "ICE_CHECKING => RTC_DISCONNECTED",
            "RTC_CONNECTING => DISCONNECTED",
            "RTC_CONNECTING => RTC_DISCONNECTED",
            "RTC_CONNECTING => NO_ROUTE",
            "AWAITING_ENDPOINT => DISCONNECTED",
            "AWAITING_ENDPOINT => RTC_DISCONNECTED",
            "RTCControlSocket] [CLOSE] code: 40",
            "voice_connection_error"
        };

        static readonly string[] DiscordErrorTokens = new[]
        {
            "ERR_CONNECTION_RESET",
            "ERR_TIMED_OUT",
            "ERR_CONNECTION_CLOSED",
            "ERR_CONNECTION_REFUSED",
            "ECONNRESET",
            "ETIMEDOUT",
            "ICE failed",
            "NO_ROUTE",
            "Failed to connect"
        };

        static readonly Regex RxLogTimestamp = new Regex(
            @"^\[?(\d{4}-\d{2}-\d{2})[ T](\d{2}:\d{2}:\d{2})(?:\.\d+)?(Z|[+-]\d{2}:?\d{2})?\]?",
            RegexOptions.Compiled);

        static bool TryParseLogLineTime(string line, out DateTime ts)
        {
            ts = DateTime.MinValue;
            if (string.IsNullOrEmpty(line)) return false;
            Match m = RxLogTimestamp.Match(line);
            if (!m.Success) return false;
            if (m.Groups[3].Success)
            {
                string tz = m.Groups[3].Value;
                string iso = m.Groups[1].Value + "T" + m.Groups[2].Value + tz;
                if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset dto))
                {
                    ts = dto.LocalDateTime;
                    return true;
                }
            }
            return DateTime.TryParseExact(
                m.Groups[1].Value + " " + m.Groups[2].Value,
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal,
                out ts);
        }

        static readonly Regex RxDiscordMediaWss = new Regex(
            @"wss://[a-z0-9][a-z0-9\-]*\.discord\.media:(?:2053|2083|2087|2096|8443|443)(?:/[a-z0-9_\-]+)*/?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex RxDiscordVoiceUdp = new Regex(
            @"(?:media server:|Creating connection to)\s+(\d{1,3}(?:\.\d{1,3}){3}):(\d{4,5})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static WatchdogReport Evaluate(IList<ProbeResult> results, OutageSnapshot externalOutage = null)
        {
            if (results == null || results.Count == 0)
                return new WatchdogReport { Verdict = WatchdogVerdict.AllHealthy };

            int dnsTotal = 0, dnsOk = 0;
            int baseTotal = 0, baseOk = 0;
            int dcTotal = 0, dcOk = 0;
            int ytTotal = 0, ytOk = 0;

            foreach (ProbeResult r in results)
            {
                if (r == null || r.Target == null) continue;
                bool ok = r.Target.PingOnly ? r.PingOk : r.HttpOk;
                string grp = r.Target.Group ?? "";

                if (r.Target.PingOnly || grp.IndexOf("DNS", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    dnsTotal++;
                    if (ok) dnsOk++;
                }
                else if (grp.StartsWith("Cloudflare", StringComparison.OrdinalIgnoreCase)
                      || grp.StartsWith("Google", StringComparison.OrdinalIgnoreCase))
                {
                    baseTotal++;
                    if (ok) baseOk++;
                }
                else if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                {
                    dcTotal++;
                    if (ok) dcOk++;
                }
                else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                {
                    ytTotal++;
                    if (ok) ytOk++;
                }
            }

            bool internetAlive = (dnsOk > 0) || (baseOk > 0) || (dcOk > 0) || (ytOk > 0);
            if (!internetAlive && (dnsTotal > 0 || baseTotal > 0))
            {
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.InternetDown,
                    Reason = "Общий сбой интернета (DNS и базовые хосты недоступны)"
                };
            }

            bool extDiscordDown = externalOutage != null && externalOutage.Discord != null && externalOutage.Discord.IsGlobalServerOutage;
            bool extYouTubeDown = externalOutage != null && externalOutage.YouTube != null && externalOutage.YouTube.IsGlobalServerOutage;
            string extDiscordReason = "Внешний сбой на серверах Discord"
                + (externalOutage != null && externalOutage.Discord != null && !string.IsNullOrWhiteSpace(externalOutage.Discord.OfficialSummary)
                    ? (" (" + externalOutage.Discord.OfficialSummary + ")")
                    : "");

            string discordLogHit = ScanRecentDiscordLogs(TimeSpan.FromMinutes(10));

            bool discordDown = dcTotal > 0 && dcOk == 0;
            bool youtubeDown = ytTotal > 0 && ytOk == 0;

            if (discordDown && extDiscordDown)
            {
                if (youtubeDown && !extYouTubeDown)
                {
                    return new WatchdogReport
                    {
                        Verdict = WatchdogVerdict.BypassFailureYouTube,
                        Reason = "YouTube недоступен при рабочем интернете"
                    };
                }
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.ExternalServiceOutage,
                    Reason = extDiscordReason
                };
            }

            if (discordDown && !string.IsNullOrEmpty(discordLogHit))
            {
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureDiscordLogs,
                    Reason = "Сбой Discord (подтверждено по логам Discord: " + discordLogHit + ")"
                };
            }

            if (discordDown)
            {
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureDiscord,
                    Reason = "Discord недоступен при рабочем интернете"
                };
            }

            if (youtubeDown)
            {
                if (extYouTubeDown)
                {
                    return new WatchdogReport
                    {
                        Verdict = WatchdogVerdict.ExternalServiceOutage,
                        Reason = "Внешний сбой на серверах YouTube"
                    };
                }
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureYouTube,
                    Reason = "YouTube недоступен при рабочем интернете"
                };
            }

            if (dcTotal > 0 && dcOk < dcTotal && !string.IsNullOrEmpty(ScanRecentDiscordLogs(TimeSpan.FromMinutes(3))))
            {
                if (extDiscordDown)
                {
                    return new WatchdogReport
                    {
                        Verdict = WatchdogVerdict.ExternalServiceOutage,
                        Reason = extDiscordReason
                    };
                }
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureDiscordLogs,
                    Reason = "Обрывы соединения в логах Discord"
                };
            }

            int voiceDrops = CountRecentVoiceDisconnects(TimeSpan.FromMinutes(2));
            if (voiceDrops >= 2)
            {
                if (extDiscordDown)
                {
                    return new WatchdogReport
                    {
                        Verdict = WatchdogVerdict.ExternalServiceOutage,
                        Reason = extDiscordReason
                    };
                }
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureDiscordLogs,
                    Reason = "Повторяющиеся разрывы голоса/RTC в логах Discord (" + voiceDrops + "x)"
                };
            }

            return new WatchdogReport { Verdict = WatchdogVerdict.AllHealthy };
        }

        static string[] GetDiscordLogDirs()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new[]
            {
                Path.Combine(appData, "discord", "logs"),
                Path.Combine(appData, "discordptb", "logs"),
                Path.Combine(appData, "discordcanary", "logs"),
                Path.Combine(localApp, "Discord")
            };
        }

        public static DiscordVoiceEndpointInfo ParseDiscordVoiceEndpointFromLog(string logText)
        {
            return ParseDiscordVoiceEndpointFromLog(logText, null, null);
        }

        public static DiscordVoiceEndpointInfo ParseDiscordVoiceEndpointFromLog(string logText, DateTime? referenceNow, TimeSpan? maxMediaWssAge)
        {
            DiscordVoiceEndpointInfo info = new DiscordVoiceEndpointInfo();
            if (string.IsNullOrEmpty(logText)) return info;

            if (referenceNow.HasValue && maxMediaWssAge.HasValue)
            {
                DateTime cutoff = referenceNow.Value - maxMediaWssAge.Value;
                DateTime maxFuture = referenceNow.Value.AddMinutes(5);
                DateTime currentTime = DateTime.MinValue;
                bool hasTime = false;
                string latestFreshWss = null;
                foreach (string rawLine in logText.Split('\n'))
                {
                    string trimmed = rawLine.TrimStart();
                    if (TryParseLogLineTime(trimmed, out DateTime parsedTs))
                    {
                        currentTime = parsedTs;
                        hasTime = true;
                    }
                    Match m = RxDiscordMediaWss.Match(trimmed);
                    if (m.Success && (!hasTime || (currentTime >= cutoff && currentTime <= maxFuture)))
                    {
                        string raw = m.Value.TrimEnd('/');
                        latestFreshWss = raw + "/?v=8";
                    }
                }
                if (!string.IsNullOrEmpty(latestFreshWss))
                    info.MediaWssUrl = latestFreshWss;
            }
            else
            {
                MatchCollection wssMatches = RxDiscordMediaWss.Matches(logText);
                if (wssMatches.Count > 0)
                {
                    string raw = wssMatches[wssMatches.Count - 1].Value.TrimEnd('/');
                    info.MediaWssUrl = raw + "/?v=8";
                }
            }

            string fallbackIp = null;
            int fallbackPort = 0;
            bool filterUdpByAge = referenceNow.HasValue && maxMediaWssAge.HasValue;
            List<string> candidateUdpLines = new List<string>();
            if (filterUdpByAge)
            {
                DateTime cutoff = referenceNow.Value - maxMediaWssAge.Value;
                DateTime maxFuture = referenceNow.Value.AddMinutes(5);
                DateTime currentTime = DateTime.MinValue;
                bool hasTime = false;
                foreach (string rawLine in logText.Split('\n'))
                {
                    string trimmed = rawLine.TrimStart();
                    if (TryParseLogLineTime(trimmed, out DateTime parsedTs))
                    {
                        currentTime = parsedTs;
                        hasTime = true;
                    }
                    if (!hasTime || (currentTime >= cutoff && currentTime <= maxFuture))
                        candidateUdpLines.Add(trimmed);
                }
            }
            else
            {
                candidateUdpLines.Add(logText);
            }

            for (int li = candidateUdpLines.Count - 1; li >= 0; li--)
            {
                MatchCollection udpMatches = RxDiscordVoiceUdp.Matches(candidateUdpLines[li]);
                for (int i = udpMatches.Count - 1; i >= 0; i--)
                {
                    Match m = udpMatches[i];
                    IPAddress ip;
                    int port;
                    if (!IPAddress.TryParse(m.Groups[1].Value, out ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                        continue;
                    if (!int.TryParse(m.Groups[2].Value, out port) || port < 1024 || port > 65535)
                        continue;

                    bool inDiscordRange = (port >= 19294 && port <= 19344) || (port >= 50000 && port <= 50100);
                    if (inDiscordRange)
                    {
                        info.VoiceIp = ip.ToString();
                        info.VoicePort = port;
                        return info;
                    }

                    if (fallbackIp == null)
                    {
                        fallbackIp = ip.ToString();
                        fallbackPort = port;
                    }
                }
            }

            if (fallbackIp != null)
            {
                info.VoiceIp = fallbackIp;
                info.VoicePort = fallbackPort;
            }
            return info;
        }

        public static DiscordVoiceEndpointInfo FindRecentDiscordVoiceEndpoint()
        {
            DiscordVoiceEndpointInfo result = new DiscordVoiceEndpointInfo();
            List<FileInfo> files = new List<FileInfo>();

            foreach (string dir in GetDiscordLogDirs())
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(dir, "*.log"))
                    {
                        FileInfo fi = new FileInfo(f);
                        if (fi.Length > 0) files.Add(fi);
                    }
                }
                catch { }
            }

            files.Sort(delegate(FileInfo a, FileInfo b)
            {
                bool aRenderer = string.Equals(a.Name, "renderer_js.log", StringComparison.OrdinalIgnoreCase);
                bool bRenderer = string.Equals(b.Name, "renderer_js.log", StringComparison.OrdinalIgnoreCase);
                if (aRenderer != bRenderer) return aRenderer ? -1 : 1;
                return b.LastWriteTime.CompareTo(a.LastWriteTime);
            });

            int checkedCount = 0;
            foreach (FileInfo fi in files)
            {
                if (checkedCount++ >= 6) break;
                try
                {
                    string tail = ReadTail(fi.FullName, 262144);
                    DiscordVoiceEndpointInfo parsed = ParseDiscordVoiceEndpointFromLog(tail, DateTime.Now, TimeSpan.FromMinutes(15));
                    if (!result.HasMediaWss && parsed.HasMediaWss)
                        result.MediaWssUrl = parsed.MediaWssUrl;
                    if (!result.HasVoiceUdp && parsed.HasVoiceUdp)
                    {
                        result.VoiceIp = parsed.VoiceIp;
                        result.VoicePort = parsed.VoicePort;
                    }
                    if (result.HasMediaWss && result.HasVoiceUdp) break;
                }
                catch { }
            }

            return result;
        }

        public static int CountRecentVoiceFailuresInLogText(string logText, DateTime now, TimeSpan maxAge)
        {
            if (string.IsNullOrEmpty(logText)) return 0;
            DateTime cutoff = now - maxAge;
            DateTime maxFuture = now.AddMinutes(5);
            bool hasCurrentTime = false;
            DateTime currentLineTime = DateTime.MinValue;
            DateTime lastCountedEvent = DateTime.MinValue;
            int hits = 0;

            foreach (string rawLine in logText.Split('\n'))
            {
                string trimmed = rawLine.TrimStart();
                if (TryParseLogLineTime(trimmed, out DateTime parsed))
                {
                    currentLineTime = parsed;
                    hasCurrentTime = true;
                }
                if (!hasCurrentTime || currentLineTime < cutoff || currentLineTime > maxFuture)
                    continue;

                bool matched = false;
                foreach (string tok in VoiceFailureTokens)
                {
                    if (trimmed.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        matched = true;
                        break;
                    }
                }
                if (matched && (lastCountedEvent == DateTime.MinValue || (currentLineTime - lastCountedEvent).TotalSeconds >= 5.0))
                {
                    hits++;
                    lastCountedEvent = currentLineTime;
                }
            }
            return hits;
        }

        public static string FindRecentDiscordErrorInLogText(string logText, DateTime now, TimeSpan maxAge)
        {
            if (string.IsNullOrEmpty(logText)) return null;
            DateTime cutoff = now - maxAge;
            DateTime maxFuture = now.AddMinutes(5);
            bool hasCurrentTime = false;
            DateTime currentLineTime = DateTime.MinValue;

            foreach (string rawLine in logText.Split('\n'))
            {
                string trimmed = rawLine.TrimStart();
                if (TryParseLogLineTime(trimmed, out DateTime parsed))
                {
                    currentLineTime = parsed;
                    hasCurrentTime = true;
                }
                if (!hasCurrentTime || currentLineTime < cutoff || currentLineTime > maxFuture)
                    continue;

                foreach (string tok in DiscordErrorTokens)
                {
                    if (trimmed.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                        return tok;
                }
            }
            return null;
        }

        static int CountRecentVoiceDisconnects(TimeSpan maxAge)
        {
            DateTime now = DateTime.Now;
            DateTime cutoff = now - maxAge;
            string[] dirs = GetDiscordLogDirs();

            int hits = 0;
            foreach (string dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(dir, "*.log"))
                    {
                        FileInfo fi = new FileInfo(f);
                        if (fi.LastWriteTime < cutoff || fi.Length == 0) continue;
                        string tail = ReadTail(fi.FullName, 32768);
                        hits += CountRecentVoiceFailuresInLogText(tail, now, maxAge);
                    }
                }
                catch { }
            }
            return hits;
        }

        static string ScanRecentDiscordLogs(TimeSpan maxAge)
        {
            DateTime now = DateTime.Now;
            DateTime cutoff = now - maxAge;
            string[] dirs = GetDiscordLogDirs();

            List<FileInfo> recentFiles = new List<FileInfo>();
            foreach (string dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(dir, "*.log"))
                    {
                        FileInfo fi = new FileInfo(f);
                        if (fi.LastWriteTime >= cutoff && fi.Length > 0)
                            recentFiles.Add(fi);
                    }
                }
                catch { }
            }

            recentFiles.Sort((a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
            int checkedCount = 0;
            foreach (FileInfo fi in recentFiles)
            {
                if (checkedCount++ >= 4) break;
                try
                {
                    string tail = ReadTail(fi.FullName, 16384);
                    string hit = FindRecentDiscordErrorInLogText(tail, now, maxAge);
                    if (!string.IsNullOrEmpty(hit))
                        return hit;
                }
                catch { }
            }
            return null;
        }

        static string ReadTail(string path, int maxBytes)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                long start = Math.Max(0, len - maxBytes);
                int toRead = (int)Math.Max(0, len - start);
                if (toRead <= 0) return "";
                fs.Seek(start, SeekOrigin.Begin);
                byte[] buf = new byte[toRead];
                int read = fs.Read(buf, 0, toRead);
                return Encoding.UTF8.GetString(buf, 0, read);
            }
        }
    }
}
