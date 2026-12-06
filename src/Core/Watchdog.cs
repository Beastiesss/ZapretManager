using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZapretManager
{
    public enum WatchdogVerdict
    {
        AllHealthy,
        InternetDown,
        BypassFailureDiscord,
        BypassFailureDiscordLogs,
        BypassFailureYouTube
    }

    public sealed class WatchdogReport
    {
        public WatchdogVerdict Verdict;
        public string Reason;
    }

    public static class SmartWatchdog
    {
        static readonly string[] VoiceDisconnectTokens = new[]
        {
            "RTC_DISCONNECTED",
            "voice_connection",
            "ICE failed",
            "Disconnected from voice",
            "AWAITING_ENDPOINT"
        };

        static readonly string[] DiscordErrorTokens = new[]
        {
            "ERR_CONNECTION_RESET",
            "ERR_TIMED_OUT",
            "ERR_CONNECTION_CLOSED",
            "ERR_CONNECTION_REFUSED",
            "ECONNRESET",
            "ETIMEDOUT",
            "WebSocket connection",
            "gateway",
            "voice_connection",
            "RTC_DISCONNECTED",
            "Failed to connect"
        };

        public static WatchdogReport Evaluate(IList<ProbeResult> results)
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

            string discordLogHit = ScanRecentDiscordLogs(TimeSpan.FromMinutes(10));

            bool discordDown = dcTotal > 0 && dcOk == 0;
            bool youtubeDown = ytTotal > 0 && ytOk == 0;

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
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureYouTube,
                    Reason = "YouTube недоступен при рабочем интернете"
                };
            }

            if (dcTotal > 0 && dcOk < dcTotal && !string.IsNullOrEmpty(ScanRecentDiscordLogs(TimeSpan.FromMinutes(3))))
            {
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureDiscordLogs,
                    Reason = "Обрывы соединения в логах Discord"
                };
            }

            int voiceDrops = CountRecentVoiceDisconnects(TimeSpan.FromMinutes(2));
            if (voiceDrops >= 2)
            {
                return new WatchdogReport
                {
                    Verdict = WatchdogVerdict.BypassFailureDiscordLogs,
                    Reason = "Повторяющиеся разрывы голоса/RTC в логах Discord (" + voiceDrops + "x)"
                };
            }

            return new WatchdogReport { Verdict = WatchdogVerdict.AllHealthy };
        }

        static int CountRecentVoiceDisconnects(TimeSpan maxAge)
        {
            DateTime cutoff = DateTime.Now - maxAge;
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] dirs = new[]
            {
                Path.Combine(appData, "discord", "logs"),
                Path.Combine(appData, "discordptb", "logs"),
                Path.Combine(appData, "discordcanary", "logs"),
                Path.Combine(localApp, "Discord")
            };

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
                        if (string.IsNullOrEmpty(tail)) continue;
                        foreach (string line in tail.Split('\n'))
                        {
                            foreach (string tok in VoiceDisconnectTokens)
                            {
                                if (line.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    hits++;
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            return hits;
        }

        static string ScanRecentDiscordLogs(TimeSpan maxAge)
        {
            DateTime cutoff = DateTime.Now - maxAge;
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            string[] dirs = new[]
            {
                Path.Combine(appData, "discord", "logs"),
                Path.Combine(appData, "discordptb", "logs"),
                Path.Combine(appData, "discordcanary", "logs"),
                Path.Combine(localApp, "Discord")
            };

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
                    foreach (string tok in DiscordErrorTokens)
                    {
                        if (tail.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                            return tok;
                    }
                }
                catch { }
            }
            return null;
        }

        static string ReadTail(string path, int maxBytes)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                long start = Math.Max(0, fs.Length - maxBytes);
                fs.Seek(start, SeekOrigin.Begin);
                byte[] buf = new byte[fs.Length - start];
                int read = fs.Read(buf, 0, buf.Length);
                return Encoding.UTF8.GetString(buf, 0, read);
            }
        }
    }
}
