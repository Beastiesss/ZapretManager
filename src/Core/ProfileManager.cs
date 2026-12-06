using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace ZapretManager
{
    public sealed class ZapretProfileData
    {
        public int FormatVersion { get; set; } = 1;
        public string ExportedAt { get; set; }
        public string Theme { get; set; }
        public string LastStrategy { get; set; }
        public bool ProbeEvery5Min { get; set; }
        public string GameFilterMode { get; set; }
        public string GameFilterTcp { get; set; }
        public string GameFilterUdp { get; set; }
        public string IpsetMode { get; set; }
        public string ListGeneralUser { get; set; }
        public string ListExcludeUser { get; set; }
    }

    public static class ProfileManager
    {
        public const string GeneralUserList = "list-general-user.txt";
        public const string ExcludeUserList = "list-exclude-user.txt";
        public const string IpsetExcludeUserList = "ipset-exclude-user.txt";

        static readonly string[] UserListFiles = new[]
        {
            GeneralUserList,
            ExcludeUserList,
            IpsetExcludeUserList
        };

        public static string GetListPath(string fileName)
        {
            if (string.IsNullOrEmpty(Zapret.Lists)) return "";
            return Path.Combine(Zapret.Lists, fileName);
        }

        public static string ReadUserList(string fileName)
        {
            try
            {
                string path = GetListPath(fileName);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                return File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка чтения " + fileName + ": " + ex.Message, LogKind.Err);
                return "";
            }
        }

        public static bool SaveUserList(string fileName, string content)
        {
            try
            {
                if (string.IsNullOrEmpty(Zapret.Lists))
                {
                    Log.Write("Нет активной версии Zapret для сохранения " + fileName, LogKind.Warn);
                    return false;
                }
                Directory.CreateDirectory(Zapret.Lists);
                string path = Path.Combine(Zapret.Lists, fileName);
                string normalized = (content ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
                string[] lines = normalized.Split('\n');
                List<string> clean = new List<string>(lines.Length);
                foreach (string raw in lines)
                {
                    string t = raw.Trim();
                    clean.Add(t);
                }
                while (clean.Count > 0 && clean[clean.Count - 1].Length == 0)
                    clean.RemoveAt(clean.Count - 1);

                string finalText = clean.Count > 0 ? string.Join("\r\n", clean) + "\r\n" : "";
                File.WriteAllText(path, finalText, new UTF8Encoding(false));
                Log.Write("Список сохранён: " + fileName + " (" + clean.Count + " строк)", LogKind.Ok);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка сохранения " + fileName + ": " + ex.Message, LogKind.Err);
                return false;
            }
        }

        public static int MigrateUserLists(string fromRoot, string toRoot)
        {
            if (string.IsNullOrWhiteSpace(fromRoot) || string.IsNullOrWhiteSpace(toRoot)) return 0;
            if (string.Equals(Zapret.NormalizeDir(fromRoot), Zapret.NormalizeDir(toRoot), StringComparison.OrdinalIgnoreCase))
                return 0;

            int copied = 0;
            string srcLists = Path.Combine(fromRoot, "lists");
            string dstLists = Path.Combine(toRoot, "lists");
            if (!Directory.Exists(srcLists)) return 0;

            try
            {
                Directory.CreateDirectory(dstLists);
                foreach (string file in UserListFiles)
                {
                    string src = Path.Combine(srcLists, file);
                    if (!File.Exists(src)) continue;
                    string text = File.ReadAllText(src, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(text)) continue;

                    string dst = Path.Combine(dstLists, file);
                    File.WriteAllText(dst, text, new UTF8Encoding(false));
                    copied++;
                }
                if (copied > 0)
                    Log.Write("Перенесено пользовательских списков в новую версию: " + copied, LogKind.Ok);
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка переноса пользовательских списков: " + ex.Message, LogKind.Warn);
            }
            return copied;
        }

        public static int MigrateFilterSettings(string fromRoot, string toRoot)
        {
            if (string.IsNullOrWhiteSpace(fromRoot) || string.IsNullOrWhiteSpace(toRoot)) return 0;
            if (string.Equals(Zapret.NormalizeDir(fromRoot), Zapret.NormalizeDir(toRoot), StringComparison.OrdinalIgnoreCase))
                return 0;

            List<string> migrated = new List<string>();
            try
            {
                string srcUtils = Path.Combine(fromRoot, "utils");
                string dstUtils = Path.Combine(toRoot, "utils");
                string srcBin = Path.Combine(fromRoot, "bin");
                string dstBin = Path.Combine(toRoot, "bin");
                string srcLists = Path.Combine(fromRoot, "lists");
                string dstLists = Path.Combine(toRoot, "lists");

                string srcGame = Path.Combine(srcUtils, "game_filter.enabled");
                if (File.Exists(srcGame))
                {
                    Directory.CreateDirectory(dstUtils);
                    File.Copy(srcGame, Path.Combine(dstUtils, "game_filter.enabled"), true);
                    migrated.Add("Game Filter");
                }

                string srcYtWs = Path.Combine(srcUtils, "youtube_ws.enabled");
                bool targetIsV2 = File.Exists(Path.Combine(dstBin, "winws2.exe"));
                if (targetIsV2 && File.Exists(srcYtWs))
                {
                    Directory.CreateDirectory(dstUtils);
                    File.Copy(srcYtWs, Path.Combine(dstUtils, "youtube_ws.enabled"), true);
                    migrated.Add("YouTube WS");
                }

                int fakesCopied = 0;
                foreach (string fakeFile in new[] { "ACTIVE_DISCORD_UDP.bin", "ACTIVE_GAME_UDP.bin" })
                {
                    string srcFake = Path.Combine(srcBin, fakeFile);
                    if (File.Exists(srcFake) && new FileInfo(srcFake).Length > 0 && Directory.Exists(dstBin))
                    {
                        File.Copy(srcFake, Path.Combine(dstBin, fakeFile), true);
                        fakesCopied++;
                    }
                }
                if (fakesCopied > 0) migrated.Add("Fake-пакеты");

                string srcIpset = Path.Combine(srcLists, "ipset-all.txt");
                string dstIpset = Path.Combine(dstLists, "ipset-all.txt");
                if (File.Exists(srcIpset) && Directory.Exists(dstLists))
                {
                    string raw = File.ReadAllText(srcIpset, Encoding.UTF8).Trim();
                    bool isNone = raw.Contains("203.0.113.113/32");
                    bool isAny = raw.Length == 0;
                    if (isNone || isAny)
                    {
                        string dstBackup = dstIpset + ".backup";
                        if (File.Exists(dstIpset) && !File.Exists(dstBackup))
                        {
                            string dstRaw = File.ReadAllText(dstIpset, Encoding.UTF8).Trim();
                            if (dstRaw.Length > 0 && !dstRaw.Contains("203.0.113.113/32"))
                                File.Copy(dstIpset, dstBackup, true);
                        }
                        File.WriteAllText(dstIpset, isNone ? "203.0.113.113/32\r\n" : "", Encoding.ASCII);
                        migrated.Add("IPSet (" + (isNone ? "none" : "any") + ")");
                    }
                }

                if (migrated.Count > 0)
                    Log.Write("Перенесены настройки фильтров в новую версию: " + string.Join(", ", migrated), LogKind.Ok);
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка переноса настроек фильтров: " + ex.Message, LogKind.Warn);
            }
            return migrated.Count;
        }

        public static void ExportProfile(string jsonFilePath)
        {
            GameFilter gf = Zapret.HasActiveVersion ? Zapret.LoadGameFilter() : new GameFilter();
            ZapretProfileData data = new ZapretProfileData
            {
                FormatVersion = 1,
                ExportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                Theme = Settings.Get("Theme", "dark"),
                LastStrategy = Settings.Get("LastStrategy", ""),
                ProbeEvery5Min = Settings.GetBool("ProbeEvery5Min", false),
                GameFilterMode = gf.Mode,
                GameFilterTcp = gf.TcpRange,
                GameFilterUdp = gf.UdpRange,
                IpsetMode = Zapret.HasActiveVersion ? Zapret.IpsetStatus() : "loaded",
                ListGeneralUser = ReadUserList(GeneralUserList),
                ListExcludeUser = ReadUserList(ExcludeUserList)
            };

            JsonSerializerOptions opts = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(data, opts);
            File.WriteAllText(jsonFilePath, json, new UTF8Encoding(false));
            Log.Write("Профиль экспортирован: " + jsonFilePath, LogKind.Ok);
        }

        public static ZapretProfileData ImportProfile(string jsonFilePath)
        {
            string json = File.ReadAllText(jsonFilePath, Encoding.UTF8);
            ZapretProfileData data = JsonSerializer.Deserialize<ZapretProfileData>(json);
            if (data == null)
                throw new InvalidOperationException("Файл профиля пуст или повреждён.");

            if (!string.IsNullOrWhiteSpace(data.Theme))
                Settings.Set("Theme", data.Theme);
            if (!string.IsNullOrWhiteSpace(data.LastStrategy))
                Settings.Set("LastStrategy", data.LastStrategy);
            Settings.SetBool("ProbeEvery5Min", data.ProbeEvery5Min);

            if (Zapret.HasActiveVersion)
            {
                if (!string.IsNullOrWhiteSpace(data.GameFilterMode))
                {
                    GameFilter gf = new GameFilter
                    {
                        Mode = data.GameFilterMode,
                        TcpRange = string.IsNullOrWhiteSpace(data.GameFilterTcp) ? "1024-65535" : data.GameFilterTcp,
                        UdpRange = string.IsNullOrWhiteSpace(data.GameFilterUdp) ? "1024-65535" : data.GameFilterUdp
                    };
                    Zapret.SaveGameFilter(gf);
                }

                if (!string.IsNullOrWhiteSpace(data.IpsetMode))
                    Zapret.SetIpset(data.IpsetMode);

                if (data.ListGeneralUser != null)
                    SaveUserList(GeneralUserList, data.ListGeneralUser);
                if (data.ListExcludeUser != null)
                    SaveUserList(ExcludeUserList, data.ListExcludeUser);
            }

            Log.Write("Профиль импортирован: " + jsonFilePath, LogKind.Ok);
            return data;
        }

        public static bool RestartDiscord()
        {
            Log.Write("Перезапуск Discord…", LogKind.Head);
            string[] procNames = new[] { "Discord", "DiscordPTB", "DiscordCanary", "DiscordDevelopment" };
            string launchedVariant = null;

            foreach (string name in procNames)
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName(name);
                    if (procs.Length > 0 && launchedVariant == null)
                        launchedVariant = name;
                    foreach (Process p in procs)
                    {
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch { }
            }

            Thread.Sleep(700);

            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(launchedVariant)) candidates.Add(launchedVariant);
            foreach (string v in procNames)
                if (!candidates.Contains(v)) candidates.Add(v);

            foreach (string variant in candidates)
            {
                string updateExe = Path.Combine(localApp, variant, "Update.exe");
                if (File.Exists(updateExe))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = updateExe,
                            Arguments = "--processStart " + variant + ".exe",
                            UseShellExecute = true
                        });
                        Log.Write("Discord запущен заново (" + variant + ").", LogKind.Ok);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        Log.Write("Не удалось запустить " + variant + ": " + ex.Message, LogKind.Err);
                    }
                }
            }

            Log.Write("Не найден установленный клиент Discord в " + localApp, LogKind.Warn);
            return false;
        }
    }
}
