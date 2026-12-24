using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace ZapretManager
{
    public enum LogKind { Info, Ok, Warn, Err, Head }

    public static class Log
    {
        public static event Action<string, LogKind> Message;

        public static void Write(string text, LogKind kind)
        {
            DiskLog.Append("[" + kind + "] " + text);
            Action<string, LogKind> h = Message;
            if (h != null) h(text, kind);
        }
    }

    public class StatusInfo
    {
        public bool ServiceInstalled;
        public string ServiceState;
        public string ServiceStrategy;
        public bool WinwsRunning;
        public string WinDivertState;
        public bool SysMissing;
    }

    public class GameFilter
    {
        public string Mode = "disabled";
        public string TcpRange = "1024-65535";
        public string UdpRange = "1024-65535";
    }

    class ServiceInfo
    {
        public string Name;
        public string Display;
    }

    public static class Settings
    {
        static readonly object gate = new object();
        static readonly Dictionary<string, string> data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static string FilePath { get { return Path.Combine(Zapret.ManagerDataDir, "manager.ini"); } }

        static Settings()
        {
            lock (gate)
            {
                LoadLocked();
            }
        }

        static void LoadLocked()
        {
            data.Clear();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        int i = line.IndexOf('=');
                        if (i <= 0) continue;
                        data[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                }
            }
            catch { }
        }

        public static void Reload()
        {
            lock (gate)
            {
                LoadLocked();
            }
        }

        public static string Get(string key, string def)
        {
            lock (gate)
            {
                string v;
                return data.TryGetValue(key, out v) ? v : def;
            }
        }

        public static bool GetBool(string key, bool def)
        {
            string v = Get(key, null);
            if (v == null) return def;
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public static void Set(string key, string value)
        {
            lock (gate)
            {
                data[key] = value ?? "";
                try
                {
                    Directory.CreateDirectory(Zapret.ManagerDataDir);
                    List<string> lines = new List<string>(data.Count);
                    foreach (KeyValuePair<string, string> kv in data)
                        lines.Add(kv.Key + "=" + kv.Value);
                    string tmp = FilePath + ".tmp";
                    File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
                    File.Move(tmp, FilePath, true);
                }
                catch { }
            }
        }

        public static void SetBool(string key, bool value) { Set(key, value ? "1" : "0"); }
    }

    public static class DiskLog
    {
        static readonly object gate = new object();

        public static void Append(string text)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Zapret.LogsDir);
                    File.AppendAllText(Zapret.LogFile,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }

        public static void AutoRotate()
        {
            try
            {
                string f = Zapret.LogFile;
                if (!File.Exists(f)) return;
                FileInfo fi = new FileInfo(f);
                if (fi.Length < 2 * 1024 * 1024) return;
                string[] lines = File.ReadAllLines(f);
                int keep = Math.Max(200, lines.Length / 2);
                File.WriteAllLines(f, SubArray(lines, lines.Length - keep), Encoding.UTF8);
            }
            catch { }
        }

        static string[] SubArray(string[] src, int start)
        {
            if (start < 0) start = 0;
            string[] r = new string[src.Length - start];
            Array.Copy(src, start, r, 0, r.Length);
            return r;
        }
    }

    public static class Sys
    {
        public static string Exe(string name) { return Path.Combine(Environment.SystemDirectory, name); }

        static Encoding Oem()
        {
            try { return Encoding.GetEncoding(CultureInfo.InstalledUICulture.TextInfo.OEMCodePage); }
            catch { return Encoding.Default; }
        }

        public static int Run(string file, string args, out string output, int timeoutMs)
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            Encoding enc = Oem();
            psi.StandardOutputEncoding = enc;
            psi.StandardErrorEncoding = enc;
            StringBuilder sb = new StringBuilder();
            try
            {
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    DataReceivedEventHandler h = delegate(object o, DataReceivedEventArgs ev)
                    {
                        if (ev.Data != null) { lock (sb) { sb.AppendLine(ev.Data); } }
                    };
                    p.OutputDataReceived += h;
                    p.ErrorDataReceived += h;
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        output = sb.ToString();
                        return -1;
                    }
                    p.WaitForExit();
                    output = sb.ToString();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -2;
            }
        }

        public static int Run(string file, string args)
        {
            string o;
            return Run(file, args, out o, 60000);
        }
    }

    public static class Zapret
    {
        public const string ServiceName = "zapret";
        public const string RegPath = @"HKEY_LOCAL_MACHINE\System\CurrentControlSet\Services\zapret";
        public const string RegValue = "zapret-discord-youtube";
        public const string TaskName = "ZapretManager";
        public const string DummyIp = "203.0.113.113/32";

        const string VersionUrl = "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/main/.service/version.txt";
        public const string RepoUrl = "https://github.com/Flowseal/zapret-discord-youtube";
        public const string ReleasesUrl = "https://github.com/Flowseal/zapret-discord-youtube/releases";
        public const string ReleaseUrl = "https://github.com/Flowseal/zapret-discord-youtube/releases/tag/";
        public const string DownloadUrl = "https://github.com/Flowseal/zapret-discord-youtube/releases/latest";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest";
        const string IpsetUrl = "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/.service/ipset-service.txt";
        const string HostsUrl = "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/.service/hosts";

        const string UserSettingsRegSubKey = @"Software\ZapretManager";
        const string DataDirRegValue = "DataDir";

        public static readonly string AppBaseDir = NormalizeDir(AppDomain.CurrentDomain.BaseDirectory);
        public static readonly string DefaultManagerDataDir = NormalizeDir(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretManager"));
        public static readonly string RecommendedAsciiDataDir = NormalizeDir(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ZapretManager"));

        static readonly object dataDirGate = new object();
        static string managerDataDir;

        public static string ManagerDataDir
        {
            get
            {
                lock (dataDirGate)
                {
                    if (managerDataDir == null)
                        managerDataDir = LoadSavedManagerDataDir();
                    return managerDataDir;
                }
            }
        }
        public static string VersionsDir { get { return ManagerDataDir + "versions\\"; } }
        public static string LogsDir { get { return ManagerDataDir + "logs\\"; } }
        public static string LogFile { get { return LogsDir + "zapret-manager.log"; } }

        static string activeRoot;
        public static string Root
        {
            get
            {
                if (activeRoot == null) activeRoot = VersionManager.ResolveInitialRoot();
                return activeRoot;
            }
        }
        public static bool HasActiveVersion { get { return !string.IsNullOrEmpty(Root) && VersionManager.IsValidZapretFolder(Root); } }
        public static string Bin { get { return string.IsNullOrEmpty(Root) ? "" : Root + "bin\\"; } }
        public static string Lists { get { return string.IsNullOrEmpty(Root) ? "" : Root + "lists\\"; } }
        public static string Lua { get { return string.IsNullOrEmpty(Root) ? "" : Root + "lua\\"; } }
        public static string Utils { get { return string.IsNullOrEmpty(Root) ? "" : Root + "utils\\"; } }
        public static bool IsV2 { get { return !string.IsNullOrEmpty(Bin) && File.Exists(Bin + "winws2.exe"); } }
        public static string WinwsExeName { get { return IsV2 ? "winws2.exe" : "winws.exe"; } }
        public static string WinwsLiveLogPath { get { return Path.Combine(LogsDir, "winws-live.log"); } }
        public static bool LastLaunchHadDebugLog { get; private set; }
        public static bool TerminalAdvancedMode
        {
            get { return Settings.GetBool("TerminalAdvancedMode", false); }
            set { Settings.SetBool("TerminalAdvancedMode", value); }
        }

        static void PrepareWinwsDebugLog()
        {
            if (!TerminalAdvancedMode) return;
            try
            {
                Directory.CreateDirectory(LogsDir);
                if (File.Exists(WinwsLiveLogPath))
                    File.WriteAllText(WinwsLiveLogPath, "", Encoding.UTF8);
            }
            catch { }
        }
        public static string WinwsExePath
        {
            get
            {
                if (string.IsNullOrEmpty(Bin)) return "";
                if (File.Exists(Bin + "winws2.exe")) return Bin + "winws2.exe";
                return Bin + "winws.exe";
            }
        }

        static Zapret()
        {
            try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072; }
            catch { }
        }

        public static string NormalizeDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return "";
            try { dir = Path.GetFullPath(dir.Trim()); } catch { dir = dir.Trim(); }
            if (!dir.EndsWith("\\")) dir += "\\";
            return dir;
        }

        static string LoadSavedManagerDataDir()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UserSettingsRegSubKey, false))
                {
                    if (key != null)
                    {
                        string raw = key.GetValue(DataDirRegValue) as string;
                        if (!string.IsNullOrWhiteSpace(raw) && Path.IsPathRooted(raw.Trim()))
                            return NormalizeDir(raw);
                    }
                }
            }
            catch { }
            return DefaultManagerDataDir;
        }

        public static bool PathContainsCyrillic(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            foreach (char c in path)
            {
                if (c > 127)
                    return true;
            }
            return false;
        }

        public static void ReloadRoot()
        {
            activeRoot = null;
        }

        static void CopyDirectorySafe(string srcDir, string dstDir)
        {
            if (string.IsNullOrEmpty(srcDir) || !Directory.Exists(srcDir)) return;
            Directory.CreateDirectory(dstDir);
            foreach (string file in Directory.GetFiles(srcDir))
            {
                string dstFile = Path.Combine(dstDir, Path.GetFileName(file));
                try
                {
                    if (!File.Exists(dstFile))
                        File.Copy(file, dstFile, false);
                }
                catch { }
            }
            foreach (string sub in Directory.GetDirectories(srcDir))
            {
                string subName = Path.GetFileName(sub);
                if (!string.IsNullOrEmpty(subName))
                    CopyDirectorySafe(sub, Path.Combine(dstDir, subName));
            }
        }

        static void RewriteMigratedIniPaths(string iniPath, string oldVersionsDir, string newVersionsDir)
        {
            if (!File.Exists(iniPath) || string.IsNullOrEmpty(oldVersionsDir) || string.IsNullOrEmpty(newVersionsDir))
                return;
            try
            {
                string[] lines = File.ReadAllLines(iniPath, Encoding.UTF8);
                bool changed = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = lines[i].Substring(0, eq).Trim();
                    string v = lines[i].Substring(eq + 1).Trim();
                    if (string.Equals(k, "ActiveVersionPath", StringComparison.OrdinalIgnoreCase)
                        && v.StartsWith(oldVersionsDir, StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = k + "=" + newVersionsDir + v.Substring(oldVersionsDir.Length);
                        changed = true;
                    }
                }
                if (changed)
                {
                    string tmp = iniPath + ".tmp." + Guid.NewGuid().ToString("N");
                    File.WriteAllLines(tmp, lines, new UTF8Encoding(false));
                    File.Move(tmp, iniPath, true);
                }
            }
            catch { }
        }

        public static bool SetManagerDataDir(string newDir, bool migrateExisting, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(newDir))
            {
                error = "Укажите непустой путь к папке данных.";
                return false;
            }
            string rawTrim = newDir.Trim();
            if (!Path.IsPathRooted(rawTrim))
            {
                error = "Укажите полный путь от буквы диска (например, C:\\ProgramData\\ZapretManager).";
                return false;
            }

            string norm;
            try
            {
                norm = NormalizeDir(rawTrim);
                Directory.CreateDirectory(norm);
                string probe = Path.Combine(norm, ".zm_write_" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch (Exception ex)
            {
                error = "Нет прав записи в выбранную папку: " + ex.Message;
                return false;
            }

            string oldDir = ManagerDataDir;
            string oldVersionsDir = VersionsDir;
            if (migrateExisting && !string.Equals(oldDir, norm, StringComparison.OrdinalIgnoreCase) && Directory.Exists(oldDir))
            {
                string[] topFiles = new[] { "manager.ini", "strategy_stats.json", "presets.json", "hosts.orig.bak", "hosts.bak" };
                foreach (string fname in topFiles)
                {
                    string src = Path.Combine(oldDir, fname);
                    string dst = Path.Combine(norm, fname);
                    try
                    {
                        if (File.Exists(src) && !File.Exists(dst))
                            File.Copy(src, dst, false);
                    }
                    catch { }
                }
                CopyDirectorySafe(oldVersionsDir, Path.Combine(norm, "versions"));
                CopyDirectorySafe(Path.Combine(oldDir, "logs"), Path.Combine(norm, "logs"));
                RewriteMigratedIniPaths(Path.Combine(norm, "manager.ini"), oldVersionsDir, Path.Combine(norm, "versions") + "\\");
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UserSettingsRegSubKey))
                {
                    if (key != null)
                        key.SetValue(DataDirRegValue, norm.TrimEnd('\\'), RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                error = "Не удалось сохранить путь в реестре: " + ex.Message;
                return false;
            }

            lock (dataDirGate)
            {
                managerDataDir = norm;
            }
            Settings.Reload();
            StrategyStats.Reload();
            PresetManager.Reload();
            ReloadRoot();
            Log.Write("Рабочая папка данных: " + norm.TrimEnd('\\'), LogKind.Ok);
            return true;
        }

        public static void SetActiveRoot(string dir)
        {
            activeRoot = NormalizeDir(dir);
            Settings.Set("ActiveVersionPath", activeRoot);
        }

        public static string LocalVersion
        {
            get
            {
                if (string.IsNullOrEmpty(Root)) return "не выбрана";
                try
                {
                    string f = Root + "service.bat";
                    if (File.Exists(f))
                    {
                        Match m = Regex.Match(File.ReadAllText(f), "set \"LOCAL_VERSION=([^\"]+)\"");
                        if (m.Success) return m.Groups[1].Value.Trim();
                    }
                }
                catch { }
                return "?";
            }
        }

        static string NatKey(string s)
        {
            return Regex.Replace(s, "\\d+", delegate(Match m) { return m.Value.PadLeft(8, '0'); });
        }

        public static List<string> Strategies()
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(Root) || !Directory.Exists(Root)) return list;
            try
            {
                foreach (string f in Directory.GetFiles(Root, "*.bat"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    if (n.StartsWith("service", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(n);
                }
            }
            catch { }
            list.Sort(delegate(string a, string b) { return string.Compare(NatKey(a), NatKey(b), StringComparison.OrdinalIgnoreCase); });
            return list;
        }

        public static string BatPath(string name) { return Root + name + ".bat"; }

        public static void LoadUserLists()
        {
            try
            {
                Directory.CreateDirectory(Lists);
                string p1 = Lists + "ipset-exclude-user.txt";
                if (!File.Exists(p1)) File.WriteAllText(p1, DummyIp + "\r\n", Encoding.ASCII);
                string p2 = Lists + "list-general-user.txt";
                if (!File.Exists(p2)) File.WriteAllText(p2, "# Never leave this file empty\r\ndomain.example.abc\r\n", Encoding.ASCII);
                string p3 = Lists + "list-exclude-user.txt";
                if (!File.Exists(p3)) File.WriteAllText(p3, "domain.example.abc\r\n", Encoding.ASCII);
            }
            catch (Exception ex) { Log.Write("Не удалось создать пользовательские списки: " + ex.Message, LogKind.Err); }
        }

        public static void EnableTcpTimestamps()
        {
            Sys.Run(Sys.Exe("netsh.exe"), "interface tcp set global timestamps=enabled");
        }

        static string GameFile { get { return Utils + "game_filter.enabled"; } }

        public static string ValidateRange(string input)
        {
            if (input == null) return null;
            input = input.Replace(" ", "");
            if (input.Length == 0) return null;
            foreach (string item in input.Split(','))
            {
                Match m = Regex.Match(item, "^([1-9][0-9]{0,4})(?:-([1-9][0-9]{0,4}))?$");
                if (!m.Success) return null;
                int a = int.Parse(m.Groups[1].Value);
                int b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : a;
                if (a > 65535 || b > 65535 || a > b) return null;
            }
            return input;
        }

        public static GameFilter LoadGameFilter()
        {
            GameFilter g = new GameFilter();
            if (!File.Exists(GameFile)) return g;
            string tcpCand = null, udpCand = null;
            try
            {
                foreach (string line in File.ReadAllLines(GameFile))
                {
                    int i = line.IndexOf('=');
                    if (i < 0) continue;
                    string k = line.Substring(0, i).Trim().ToLowerInvariant();
                    string v = line.Substring(i + 1).Trim();
                    if (k == "mode") g.Mode = v.ToLowerInvariant();
                    else if (k == "all") g.Mode = "all";
                    else if (k == "udp") { if (v.Length == 0) g.Mode = "udp"; else udpCand = v; }
                    else if (k == "tcp") { if (v.Length == 0) g.Mode = "tcp"; else tcpCand = v; }
                }
            }
            catch { }
            string r = ValidateRange(tcpCand);
            if (r != null) g.TcpRange = r;
            r = ValidateRange(udpCand);
            if (r != null) g.UdpRange = r;
            if (g.Mode != "all" && g.Mode != "tcp" && g.Mode != "udp") g.Mode = "disabled";
            return g;
        }

        public static void SaveGameFilter(GameFilter g)
        {
            Directory.CreateDirectory(Utils);
            File.WriteAllText(GameFile, "mode=" + g.Mode + "\r\ntcp=" + g.TcpRange + "\r\nudp=" + g.UdpRange + "\r\n", Encoding.ASCII);
        }

        static void GameValues(out string gf, out string tcp, out string udp)
        {
            GameFilter g = LoadGameFilter();
            gf = "12";
            tcp = "12";
            udp = "12";
            if (g.Mode == "all") { gf = g.TcpRange; tcp = g.TcpRange; udp = g.UdpRange; }
            else if (g.Mode == "tcp") { gf = g.TcpRange; tcp = g.TcpRange; }
            else if (g.Mode == "udp") { gf = g.UdpRange; udp = g.UdpRange; }
        }

        public static readonly string[] YoutubeWsModes = new[] { "disabled", "ws-fake", "ws-disorder", "ws-disorder2" };

        public static string LoadYoutubeWsMode()
        {
            string ytFile = Utils + "youtube_ws.enabled";
            string reqMode = "ws-disorder";
            try
            {
                if (File.Exists(ytFile))
                {
                    foreach (string raw in File.ReadAllLines(ytFile))
                    {
                        string t = raw.Trim();
                        if (t.StartsWith("mode=", StringComparison.OrdinalIgnoreCase))
                        {
                            string m = t.Substring(5).Trim().ToLowerInvariant();
                            if (Array.IndexOf(YoutubeWsModes, m) >= 0)
                                reqMode = m;
                        }
                    }
                }
                else if (IsV2 && !string.IsNullOrEmpty(Utils))
                {
                    Directory.CreateDirectory(Utils);
                    File.WriteAllText(ytFile, "mode=ws-disorder\r\n", Encoding.ASCII);
                }
            }
            catch { }
            return reqMode;
        }

        public static bool SaveYoutubeWsMode(string mode)
        {
            if (string.IsNullOrEmpty(Utils)) return false;
            string norm = (mode ?? "").Trim().ToLowerInvariant();
            if (Array.IndexOf(YoutubeWsModes, norm) < 0) norm = "ws-disorder";
            try
            {
                Directory.CreateDirectory(Utils);
                File.WriteAllText(Utils + "youtube_ws.enabled", "mode=" + norm + "\r\n", Encoding.ASCII);
                Log.Write("Режим YouTube WS: " + norm, LogKind.Ok);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка сохранения YouTube WS: " + ex.Message, LogKind.Err);
                return false;
            }
        }

        static void YoutubeWSValues(out string ytOpts, out string ytProf)
        {
            ytOpts = "";
            ytProf = "";
            if (!IsV2) return;

            string reqMode = LoadYoutubeWsMode();
            if (reqMode == "disabled") return;

            string actions;
            string extra = "";
            switch (reqMode)
            {
                case "ws-fake":
                    actions = "--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero";
                    extra = "--blob=gz:0x00000000";
                    break;
                case "ws-disorder2":
                    actions = "--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero";
                    break;
                default:
                    actions = "--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero";
                    break;
            }

            ytOpts = "--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"..\\lua\\wssize-compensate.lua\" --lua-init=@\"..\\lua\\wssize-retry.lua\""
                   + (extra.Length > 0 ? " " + extra : "");
            ytProf = "--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all --in-range=-s1 --lua-desync=wssize_first_retry --lua-desync=wssize_compensate --in-range=x --lua-desync=wssize:wsize=1:scale=1 --payload=tls_client_hello "
                   + actions + " --new";
        }

        static string ReplaceVar(string s, string name, string value)
        {
            return Regex.Replace(s, Regex.Escape("%" + name + "%"), delegate(Match m) { return value; }, RegexOptions.IgnoreCase);
        }

        public const int IsolatedPortPoolStart = 58200;
        public const int IsolatedPortPoolEnd = 58999;
        static bool mainBypassHasTestExclusion;

        public static string GetMainWinwsExclusionFilter()
        {
            return string.Format(
                "(!tcp or ((tcp.SrcPort < {0} or tcp.SrcPort > {1}) and (tcp.DstPort < {0} or tcp.DstPort > {1}))) and " +
                "(!udp or ((udp.SrcPort < {0} or udp.SrcPort > {1}) and (udp.DstPort < {0} or udp.DstPort > {1})))",
                IsolatedPortPoolStart, IsolatedPortPoolEnd);
        }

        public static bool IsMainBypassIsolated()
        {
            if (!IsWinwsRunning()) return true;
            if (!IsV2) return false;
            if (mainBypassHasTestExclusion) return true;
            try
            {
                string qcOut;
                if (Sys.Run(Sys.Exe("sc.exe"), "qc " + ServiceName, out qcOut, 5000) == 0 && !string.IsNullOrEmpty(qcOut))
                {
                    if (qcOut.IndexOf("--wf-raw-filter", StringComparison.OrdinalIgnoreCase) >= 0
                        && qcOut.IndexOf("tcp.SrcPort < " + IsolatedPortPoolStart, StringComparison.Ordinal) >= 0)
                    {
                        mainBypassHasTestExclusion = true;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static string BuildArgs(string name, bool forService = false, bool forIsolatedTest = false)
        {
            string gf, gt, gu;
            GameValues(out gf, out gt, out gu);
            string ytOpts, ytProf;
            YoutubeWSValues(out ytOpts, out ytProf);

            string[] lines = File.ReadAllLines(BatPath(name), Encoding.UTF8);
            StringBuilder sb = new StringBuilder();
            if (IsV2)
                sb.Append("--chdir");

            bool capture = false;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (!capture)
                {
                    int i2 = line.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase);
                    int i1 = line.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase);
                    int idx = i2 >= 0 ? i2 : i1;
                    int len = i2 >= 0 ? "winws2.exe".Length : "winws.exe".Length;
                    if (idx < 0) continue;
                    capture = true;
                    line = line.Substring(idx + len);
                    if (line.StartsWith("\"")) line = line.Substring(1);
                    line = line.Trim();
                }
                else
                {
                    if (line.Length == 0 || line.StartsWith("::") || line.StartsWith("rem ", StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                bool cont = line.EndsWith("^");
                if (cont) line = line.Substring(0, line.Length - 1).Trim();
                line = line.Replace("^!", "!");
                if (line.Length > 0)
                    sb.Append(' ').Append(line);
                if (!cont) break;
            }

            string args = sb.ToString().Trim();
            bool relPaths = IsV2;
            args = ReplaceVar(args, "BIN", relPaths ? ".\\" : Bin);
            args = ReplaceVar(args, "LISTS", relPaths ? "..\\lists\\" : Lists);
            args = ReplaceVar(args, "LUA", relPaths ? "..\\lua\\" : Lua);
            args = ReplaceVar(args, "GameFilter", gf);
            args = ReplaceVar(args, "GameFilterTCP", gt);
            args = ReplaceVar(args, "GameFilterUDP", gu);
            args = ReplaceVar(args, "YoutubeWSOptions", ytOpts);
            args = ReplaceVar(args, "YoutubeWSProfile", ytProf);
            args = args.Trim();
            if (IsV2 && !forIsolatedTest && args.Length > 0 && args.IndexOf("--wf-raw-filter", StringComparison.OrdinalIgnoreCase) < 0)
                args += " --wf-raw-filter=\"" + GetMainWinwsExclusionFilter() + "\"";
            if (!forIsolatedTest && TerminalAdvancedMode && args.Length > 0 && args.IndexOf("--debug", StringComparison.OrdinalIgnoreCase) < 0)
            {
                string dbgPath = WinwsLiveLogPath;
                string dbgArg = dbgPath.IndexOf(' ') >= 0 ? ("--debug=@\"" + dbgPath + "\"") : ("--debug=@" + dbgPath);
                args += " " + dbgArg;
            }
            return args;
        }

        static readonly object testProcGate = new object();
        static readonly HashSet<int> activeTestPids = new HashSet<int>();
        static bool testExitHooked;

        static void RegisterTestPid(int pid)
        {
            lock (testProcGate)
            {
                if (!testExitHooked)
                {
                    testExitHooked = true;
                    AppDomain.CurrentDomain.ProcessExit += delegate { KillAllIsolatedTestProcesses(); };
                }
                activeTestPids.Add(pid);
            }
        }

        public static void UnregisterAndKillIsolatedTestProcess(Process proc)
        {
            if (proc == null) return;
            int pid = -1;
            try { pid = proc.Id; } catch { }
            try { if (!proc.HasExited) proc.Kill(); } catch { }
            finally { proc.Dispose(); }
            if (pid > 0)
            {
                lock (testProcGate) activeTestPids.Remove(pid);
            }
        }

        public static void KillAllIsolatedTestProcesses()
        {
            List<int> pids;
            lock (testProcGate)
            {
                if (activeTestPids.Count == 0) return;
                pids = new List<int>(activeTestPids);
                activeTestPids.Clear();
            }
            foreach (int pid in pids)
            {
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                    {
                        if (!p.HasExited) p.Kill();
                    }
                }
                catch { }
            }
        }

        public static Process StartIsolatedTestProcess(string strategy, int portStart, int portEnd)
        {
            LoadUserLists();
            string exePath = WinwsExePath;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
            string args = BuildArgs(strategy, forService: false, forIsolatedTest: true);
            if (string.IsNullOrEmpty(args)) return null;

            string testArgs;
            if (IsV2)
            {
                string portFilter = string.Format(
                    "((outbound and ((tcp and tcp.SrcPort >= {0} and tcp.SrcPort <= {1}) or (udp and udp.SrcPort >= {0} and udp.SrcPort <= {1}))) or " +
                    "(inbound and ((tcp and tcp.DstPort >= {0} and tcp.DstPort <= {1}) or (udp and udp.DstPort >= {0} and udp.DstPort <= {1}))))",
                    portStart, portEnd);
                testArgs = args + " --wf-raw-filter=\"" + portFilter + "\" --wf-dup-check=0";
            }
            else
            {
                string cleaned = Regex.Replace(args, @"--wf-(?:tcp-out|udp-out|tcp-in|udp-in|tcp-empty|tcp|udp|raw-part|raw)=(?:""[^""]*""|\S+)", "", RegexOptions.IgnoreCase).Trim();
                string rawFilter = string.Format(
                    "((outbound and ((tcp and tcp.SrcPort >= {0} and tcp.SrcPort <= {1} and (tcp.DstPort == 80 or tcp.DstPort == 443 or tcp.DstPort == 2053 or tcp.DstPort == 2083 or tcp.DstPort == 2087 or tcp.DstPort == 2096 or tcp.DstPort == 8443)) or (udp and udp.SrcPort >= {0} and udp.SrcPort <= {1}))) or " +
                    "(inbound and ((tcp and tcp.DstPort >= {0} and tcp.DstPort <= {1} and (tcp.SrcPort == 80 or tcp.SrcPort == 443 or tcp.SrcPort == 2053 or tcp.SrcPort == 2083 or tcp.SrcPort == 2087 or tcp.SrcPort == 2096 or tcp.SrcPort == 8443)) or (udp and udp.DstPort >= {0} and udp.DstPort <= {1}))))",
                    portStart, portEnd);
                testArgs = "--wf-raw=\"" + rawFilter + "\" " + cleaned;
            }

            ProcessStartInfo psi = new ProcessStartInfo(exePath, testArgs)
            {
                WorkingDirectory = Bin,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            try
            {
                Process proc = Process.Start(psi);
                if (proc != null) RegisterTestPid(proc.Id);
                return proc;
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка запуска тестового winws для " + strategy + ": " + ex.Message, LogKind.Warn);
                return null;
            }
        }

        public static string ServiceState(string name)
        {
            string o;
            int rc = Sys.Run(Sys.Exe("sc.exe"), "query \"" + name + "\"", out o, 10000);
            if (rc != 0 || string.IsNullOrEmpty(o)) return null;
            foreach (string raw in o.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                string key = line.Substring(0, colon).Trim();
                bool isStateLine = key.Equals("STATE", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("СОСТОЯНИЕ", StringComparison.OrdinalIgnoreCase)
                    || line.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0
                    || line.IndexOf("STOPPED", StringComparison.OrdinalIgnoreCase) >= 0
                    || line.IndexOf("START_PENDING", StringComparison.OrdinalIgnoreCase) >= 0
                    || line.IndexOf("STOP_PENDING", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isStateLine) continue;

                string rest = line.Substring(colon + 1).Trim();
                string[] parts = rest.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;

                string last = parts[parts.Length - 1].ToUpperInvariant();
                switch (last)
                {
                    case "RUNNING": return "Running";
                    case "STOPPED": return "Stopped";
                    case "START_PENDING": return "StartPending";
                    case "STOP_PENDING": return "StopPending";
                    case "PAUSED": return "Paused";
                    case "PAUSE_PENDING": return "PausePending";
                    case "CONTINUE_PENDING": return "ContinuePending";
                }
                switch (parts[0])
                {
                    case "4": return "Running";
                    case "1": return "Stopped";
                    case "2": return "StartPending";
                    case "3": return "StopPending";
                    case "7": return "Paused";
                    case "6": return "PausePending";
                    case "5": return "ContinuePending";
                }
                return last;
            }
            return null;
        }

        public static StatusInfo GetStatus()
        {
            StatusInfo s = new StatusInfo();
            s.ServiceState = ServiceState(ServiceName);
            s.ServiceInstalled = s.ServiceState != null;
            if (s.ServiceInstalled)
            {
                try { s.ServiceStrategy = Registry.GetValue(RegPath, RegValue, null) as string; } catch { }
            }
            s.WinDivertState = ServiceState("WinDivert");
            s.WinwsRunning = IsWinwsRunning();
            try { s.SysMissing = Directory.GetFiles(Bin, "*.sys").Length == 0; } catch { s.SysMissing = true; }
            return s;
        }

        public static bool IsWinwsRunning()
        {
            Process[] ps1 = Process.GetProcessesByName("winws");
            Process[] ps2 = Process.GetProcessesByName("winws2");
            bool r = ps1.Length > 0 || ps2.Length > 0;
            foreach (Process p in ps1) p.Dispose();
            foreach (Process p in ps2) p.Dispose();
            return r;
        }

        public static string CurrentStrategy(StatusInfo st)
        {
            if (st != null && st.ServiceInstalled && !string.IsNullOrEmpty(st.ServiceStrategy)) return st.ServiceStrategy;
            return Settings.Get("LastStrategy", "");
        }

        public static void PrintStatus()
        {
            Log.Write("Статус", LogKind.Head);
            StatusInfo st = GetStatus();
            if (st.ServiceInstalled)
            {
                if (!string.IsNullOrEmpty(st.ServiceStrategy))
                    Log.Write("Служба установлена со стратегией \"" + st.ServiceStrategy + "\"", LogKind.Info);
                if (st.ServiceState == "Running") Log.Write("Служба zapret: РАБОТАЕТ", LogKind.Ok);
                else if (st.ServiceState == "StopPending") Log.Write("Служба zapret в состоянии STOP_PENDING — возможен конфликт с другим обходом. Запустите диагностику.", LogKind.Warn);
                else Log.Write("Служба zapret: НЕ работает (" + st.ServiceState + ")", LogKind.Warn);
            }
            else Log.Write("Служба zapret не установлена", LogKind.Info);

            if (st.WinDivertState == null) Log.Write("Служба WinDivert: не загружена", LogKind.Info);
            else if (st.WinDivertState == "Running") Log.Write("Служба WinDivert: работает", LogKind.Ok);
            else Log.Write("Служба WinDivert: " + st.WinDivertState, LogKind.Warn);

            if (st.SysMissing) Log.Write("Файл WinDivert64.sys НЕ найден в папке bin.", LogKind.Err);

            if (st.WinwsRunning) Log.Write("Обход (" + WinwsExeName + ") РАБОТАЕТ.", LogKind.Ok);
            else Log.Write("Обход (" + WinwsExeName + ") НЕ запущен.", LogKind.Err);
        }

        public static int KillWinws()
        {
            int n = 0;
            foreach (string procName in new[] { "winws", "winws2" })
            {
                foreach (Process p in Process.GetProcessesByName(procName))
                {
                    try { p.Kill(); p.WaitForExit(3000); n++; }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            return n;
        }

        static void CleanupWinDivert(bool verbose)
        {
            string o;
            if (ServiceState("WinDivert") != null)
            {
                Sys.Run(Sys.Exe("net.exe"), "stop WinDivert", out o, 20000);
                if (ServiceState("WinDivert") != null)
                {
                    Sys.Run(Sys.Exe("sc.exe"), "delete WinDivert", out o, 20000);
                }
                if (verbose) Log.Write("Драйвер WinDivert выгружен.", LogKind.Info);
            }
            Sys.Run(Sys.Exe("net.exe"), "stop WinDivert14", out o, 20000);
            Sys.Run(Sys.Exe("sc.exe"), "delete WinDivert14", out o, 20000);
        }

        static bool WaitWinws(int ms)
        {
            int waited = 0;
            while (waited < ms)
            {
                if (IsWinwsRunning()) return true;
                Thread.Sleep(250);
                waited += 250;
            }
            return IsWinwsRunning();
        }

        public static bool InstallService(string name)
        {
            Log.Write("Установка службы со стратегией: " + name, LogKind.Head);
            if (string.IsNullOrEmpty(name) || !File.Exists(BatPath(name)))
            {
                Log.Write("Файл стратегии не найден: " + name + ".bat", LogKind.Err);
                return false;
            }
            string exePath = WinwsExePath;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                Log.Write("Не найден bin\\" + WinwsExeName, LogKind.Err);
                return false;
            }
            LoadUserLists();
            string args;
            try { args = BuildArgs(name, forService: true); }
            catch (Exception ex) { Log.Write("Не удалось разобрать " + name + ".bat: " + ex.Message, LogKind.Err); return false; }
            if (args.Length == 0)
            {
                Log.Write("В " + name + ".bat не найдена команда запуска " + WinwsExeName, LogKind.Err);
                return false;
            }
            Log.Write("Аргументы: " + args, LogKind.Info);

            EnableTcpTimestamps();
            PrepareWinwsDebugLog();
            string o;
            if (ServiceState(ServiceName) != null)
            {
                Sys.Run(Sys.Exe("net.exe"), "stop " + ServiceName, out o, 30000);
                Sys.Run(Sys.Exe("sc.exe"), "delete " + ServiceName, out o, 30000);
            }
            KillWinws();

            string binPath = "\"" + exePath + "\" " + args;
            string scArgs = "create " + ServiceName + " binPath= \"" + binPath.Replace("\"", "\\\"") + "\" DisplayName= \"zapret\" start= auto";
            int rc = Sys.Run(Sys.Exe("sc.exe"), scArgs, out o, 30000);
            if (rc != 0)
            {
                Log.Write("Не удалось создать службу (код " + rc + "): " + o.Trim(), LogKind.Err);
                return false;
            }
            Sys.Run(Sys.Exe("sc.exe"), "description " + ServiceName + " \"Zapret DPI bypass software\"", out o, 15000);
            try { Registry.SetValue(RegPath, RegValue, name, RegistryValueKind.String); }
            catch (Exception ex) { Log.Write("Не удалось записать имя стратегии в реестр: " + ex.Message, LogKind.Warn); }
            Settings.Set("LastStrategy", name);

            Sys.Run(Sys.Exe("sc.exe"), "start " + ServiceName, out o, 30000);
            if (WaitWinws(6000))
            {
                Thread.Sleep(700);
                if (IsWinwsRunning())
                {
                    mainBypassHasTestExclusion = IsV2;
                    LastLaunchHadDebugLog = TerminalAdvancedMode;
                    Log.Write("Служба zapret установлена и запущена (автозапуск при загрузке Windows включён).", LogKind.Ok);
                    return true;
                }
            }

            mainBypassHasTestExclusion = false;
            Log.Write("Служба создана, но winws.exe не запустился. " + o.Trim(), LogKind.Err);
            Log.Write("Запустите диагностику — возможен конфликт с VPN/антивирусом/другим обходом.", LogKind.Warn);
            return false;
        }

        public static void RemoveServices()
        {
            mainBypassHasTestExclusion = false;
            Log.Write("Удаление служб", LogKind.Head);
            string o;
            if (ServiceState(ServiceName) != null)
            {
                Sys.Run(Sys.Exe("net.exe"), "stop " + ServiceName, out o, 30000);
                int rc = Sys.Run(Sys.Exe("sc.exe"), "delete " + ServiceName, out o, 30000);
                if (rc == 0) Log.Write("Служба zapret удалена.", LogKind.Ok);
                else Log.Write("Не удалось удалить службу zapret: " + o.Trim(), LogKind.Err);
            }
            else Log.Write("Служба zapret не установлена.", LogKind.Info);

            if (KillWinws() > 0) Log.Write("Процесс winws.exe завершён.", LogKind.Info);
            CleanupWinDivert(true);
            Log.Write("Готово.", LogKind.Ok);
        }

        public static bool StartStandalone(string name)
        {
            Log.Write("Запуск обхода (автономно): " + name, LogKind.Head);
            string state = ServiceState(ServiceName);
            if (state == "Running")
            {
                Log.Write("Служба zapret уже работает. Удалите службу, чтобы запускать обход автономно.", LogKind.Warn);
                return false;
            }
            if (string.IsNullOrEmpty(name) || !File.Exists(BatPath(name)))
            {
                Log.Write("Файл стратегии не найден: " + name + ".bat", LogKind.Err);
                return false;
            }
            string exePath = WinwsExePath;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                Log.Write("Не найден bin\\" + WinwsExeName, LogKind.Err);
                return false;
            }
            LoadUserLists();
            EnableTcpTimestamps();
            PrepareWinwsDebugLog();
            if (KillWinws() > 0) Thread.Sleep(500);
            string args;
            try { args = BuildArgs(name, forService: false); }
            catch (Exception ex) { Log.Write("Не удалось разобрать " + name + ".bat: " + ex.Message, LogKind.Err); return false; }
            Process startedProc = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exePath, args);
                psi.WorkingDirectory = Bin;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                startedProc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                if (startedProc != null) startedProc.Dispose();
                Log.Write("Не удалось запустить " + WinwsExeName + ": " + ex.Message, LogKind.Err);
                return false;
            }
            try
            {
                Settings.Set("LastStrategy", name);
                if (WaitWinws(4000))
                {
                    Thread.Sleep(700);
                    if (IsWinwsRunning())
                    {
                        mainBypassHasTestExclusion = IsV2;
                        LastLaunchHadDebugLog = TerminalAdvancedMode;
                        Log.Write("Обход запущен.", LogKind.Ok);
                        return true;
                    }
                }
                string exitInfo = "";
                try
                {
                    if (startedProc != null && startedProc.HasExited)
                        exitInfo = " (код " + startedProc.ExitCode + ")";
                }
                catch { }
                Log.Write("winws.exe завершился сразу после запуска" + exitInfo + ". Проверьте диагностику (конфликты, VPN, антивирус).", LogKind.Err);
                return false;
            }
            finally
            {
                if (startedProc != null) startedProc.Dispose();
            }
        }

        public static bool StartBypass(string name)
        {
            StatusInfo st = GetStatus();
            if (st.ServiceInstalled)
            {
                if (!string.IsNullOrEmpty(name)
                    && File.Exists(BatPath(name))
                    && !string.Equals(name, st.ServiceStrategy, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Write("Смена стратегии службы zapret: " + (string.IsNullOrEmpty(st.ServiceStrategy) ? "—" : st.ServiceStrategy) + " -> " + name, LogKind.Info);
                    return InstallService(name);
                }

                Log.Write("Запуск службы zapret", LogKind.Head);
                string o;
                Sys.Run(Sys.Exe("net.exe"), "start " + ServiceName, out o, 30000);
                if (WaitWinws(6000))
                {
                    Thread.Sleep(700);
                    if (IsWinwsRunning())
                    {
                        Log.Write("Служба запущена.", LogKind.Ok);
                        return true;
                    }
                }
                Log.Write("Служба не запустила winws.exe. " + o.Trim(), LogKind.Err);
                return false;
            }
            if (string.IsNullOrEmpty(name)) name = Settings.Get("LastStrategy", "");
            if (string.IsNullOrEmpty(name))
            {
                List<string> all = Strategies();
                if (all.Count > 0) name = all[0];
            }
            return StartStandalone(name);
        }

        public static void StopBypass()
        {
            mainBypassHasTestExclusion = false;
            LastLaunchHadDebugLog = false;
            Log.Write("Остановка обхода", LogKind.Head);
            string o;
            if (ServiceState(ServiceName) == "Running" || ServiceState(ServiceName) == "StartPending")
            {
                Sys.Run(Sys.Exe("net.exe"), "stop " + ServiceName, out o, 30000);
                Log.Write("Служба zapret остановлена (она останется установленной и запустится при загрузке Windows).", LogKind.Info);
            }
            int n = KillWinws();
            if (n > 0) Log.Write("Процесс winws.exe завершён.", LogKind.Info);
            CleanupWinDivert(false);
            Log.Write("Обход остановлен.", LogKind.Ok);
        }

        public static bool Restart()
        {
            StatusInfo st = GetStatus();
            if (st.ServiceInstalled && !string.IsNullOrEmpty(st.ServiceStrategy) && File.Exists(BatPath(st.ServiceStrategy)))
                return InstallService(st.ServiceStrategy);
            StopBypass();
            Thread.Sleep(500);
            return StartBypass(Settings.Get("LastStrategy", ""));
        }

        public static void SetGameMode(string mode)
        {
            GameFilter g = LoadGameFilter();
            g.Mode = mode;
            SaveGameFilter(g);
            Log.Write("Игровой фильтр: " + mode, LogKind.Ok);
        }

        public static void SetGamePorts(string tcp, string udp)
        {
            GameFilter g = LoadGameFilter();
            g.TcpRange = tcp;
            g.UdpRange = udp;
            SaveGameFilter(g);
            Log.Write("Порты игрового фильтра: TCP " + tcp + ", UDP " + udp, LogKind.Ok);
        }

        static string IpsetFile { get { return Lists + "ipset-all.txt"; } }
        static string IpsetBackup { get { return Lists + "ipset-all.txt.backup"; } }

        public static string IpsetStatus()
        {
            try
            {
                if (!File.Exists(IpsetFile)) return "none";
                string raw = File.ReadAllText(IpsetFile);
                if (string.IsNullOrWhiteSpace(raw)) return "any";
                if (raw.Contains(DummyIp)) return "none";
                return "loaded";
            }
            catch { return "none"; }
        }

        public static bool SetIpset(string target)
        {
            string cur = IpsetStatus();
            if (cur == target) { Log.Write("IPSet уже в режиме " + target, LogKind.Info); return true; }
            try
            {
                if (target == "none" || target == "any")
                {
                    if (cur == "loaded")
                    {
                        if (File.Exists(IpsetBackup)) File.Delete(IpsetBackup);
                        File.Move(IpsetFile, IpsetBackup);
                    }
                    File.WriteAllText(IpsetFile, target == "none" ? DummyIp + "\r\n" : "", Encoding.ASCII);
                }
                else
                {
                    if (!File.Exists(IpsetBackup))
                    {
                        Log.Write("Нет резервной копии списка. Сначала выполните «Обновить IPSet».", LogKind.Err);
                        return false;
                    }
                    if (File.Exists(IpsetFile)) File.Delete(IpsetFile);
                    File.Move(IpsetBackup, IpsetFile);
                }
                Log.Write("IPSet фильтр: " + target, LogKind.Ok);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка переключения IPSet: " + ex.Message, LogKind.Err);
                return false;
            }
        }

        public static byte[] Download(string url, int timeoutMs)
        {
            using (System.Net.Http.HttpClientHandler handler = new System.Net.Http.HttpClientHandler { UseProxy = false, AllowAutoRedirect = true })
            using (System.Net.Http.HttpClient client = new System.Net.Http.HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromMilliseconds(timeoutMs);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretManager/2.0");
                client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
                return client.GetByteArrayAsync(url).GetAwaiter().GetResult();
            }
        }

        public static bool UpdateIpset()
        {
            Log.Write("Обновление списка IPSet", LogKind.Head);
            try
            {
                byte[] data = Download(IpsetUrl, 20000);
                if (data.Length == 0) { Log.Write("Получен пустой файл.", LogKind.Err); return false; }
                Directory.CreateDirectory(Lists);
                File.WriteAllBytes(IpsetFile, data);
                Log.Write("ipset-all.txt обновлён (" + data.Length + " байт).", LogKind.Ok);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Не удалось скачать список: " + ex.Message, LogKind.Err);
                return false;
            }
        }

        public static bool UpdateHosts()
        {
            const string BeginMark = "# ZapretManager BEGIN";
            const string EndMark = "# ZapretManager END";

            Log.Write("Проверка файла hosts", LogKind.Head);
            string hostsFile = Path.Combine(Environment.SystemDirectory, "drivers\\etc\\hosts");
            string url = HostsUrl + "?t=" + Guid.NewGuid().ToString("N");
            string text;
            try { text = Encoding.UTF8.GetString(Download(url, 20000)).TrimStart('\uFEFF'); }
            catch (Exception ex)
            {
                Log.Write("Не удалось скачать hosts из репозитория: " + ex.Message, LogKind.Err);
                Log.Write("Скопируйте вручную: " + HostsUrl, LogKind.Warn);
                return false;
            }

            List<string> remoteLines = new List<string>();
            foreach (string l in text.Replace("\r", "").Split('\n'))
            {
                string t = l.Trim();
                if (t.Length > 0) remoteLines.Add(t);
            }
            if (remoteLines.Count == 0)
            {
                Log.Write("Скачанный файл hosts пуст.", LogKind.Err);
                return false;
            }

            string cur = "";
            try
            {
                if (File.Exists(hostsFile))
                    cur = File.ReadAllText(hostsFile, Encoding.UTF8);
            }
            catch { }

            string managedBody = BeginMark + "\r\n" + string.Join("\r\n", remoteLines) + "\r\n" + EndMark;
            bool allPresent = true;
            foreach (string rl in remoteLines)
            {
                if (cur.IndexOf(rl, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    allPresent = false;
                    break;
                }
            }
            if (allPresent)
            {
                Log.Write("Файл hosts уже актуален.", LogKind.Ok);
                return true;
            }

            try
            {
                Directory.CreateDirectory(ManagerDataDir);
                string origBak = Path.Combine(ManagerDataDir, "hosts.orig.bak");
                string lastBak = Path.Combine(ManagerDataDir, "hosts.bak");
                if (File.Exists(hostsFile))
                {
                    if (!File.Exists(origBak)) File.Copy(hostsFile, origBak, false);
                    File.Copy(hostsFile, lastBak, true);
                }

                List<string> cleaned = new List<string>();
                bool insideBlock = false;
                foreach (string raw in cur.Replace("\r", "").Split('\n'))
                {
                    string tr = raw.Trim();
                    if (tr.Equals(BeginMark, StringComparison.OrdinalIgnoreCase)) { insideBlock = true; continue; }
                    if (tr.Equals(EndMark, StringComparison.OrdinalIgnoreCase)) { insideBlock = false; continue; }
                    if (!insideBlock) cleaned.Add(raw);
                }
                while (cleaned.Count > 0 && string.IsNullOrWhiteSpace(cleaned[cleaned.Count - 1]))
                    cleaned.RemoveAt(cleaned.Count - 1);

                StringBuilder sb = new StringBuilder();
                if (cleaned.Count > 0)
                {
                    sb.Append(string.Join("\r\n", cleaned));
                    sb.Append("\r\n\r\n");
                }
                sb.Append(managedBody);
                sb.Append("\r\n");

                if (File.Exists(hostsFile))
                {
                    FileAttributes attrs = File.GetAttributes(hostsFile);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(hostsFile, attrs & ~FileAttributes.ReadOnly);
                }
                File.WriteAllText(hostsFile, sb.ToString(), new UTF8Encoding(false));
                string flushOut;
                Sys.Run(Sys.Exe("ipconfig.exe"), "/flushdns", out flushOut, 10000);
                Log.Write("Файл hosts автоматически обновлён (резервная копия: " + lastBak + ").", LogKind.Ok);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Не удалось автоматически записать hosts (" + ex.Message + ") — открываю файл для ручного копирования.", LogKind.Warn);
                try
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "zapret_hosts.txt");
                    File.WriteAllText(tmp, text, new UTF8Encoding(false));
                    Process.Start("notepad.exe", "\"" + tmp + "\"");
                    Process.Start("explorer.exe", "/select,\"" + hostsFile + "\"");
                }
                catch { }
                return false;
            }
        }

        public static int CheckUpdates(out string latest)
        {
            latest = null;
            try
            {
                latest = Encoding.UTF8.GetString(Download(VersionUrl, 6000)).Trim().TrimStart('\uFEFF');
            }
            catch { return -1; }
            if (string.IsNullOrEmpty(latest)) return -1;
            return string.Equals(latest, LocalVersion, StringComparison.Ordinal) ? 0 : 1;
        }

        static string UpdFlag { get { return Utils + "check_updates.enabled"; } }
        public static bool AutoUpdateEnabled() { return File.Exists(UpdFlag); }
        public static void SetAutoUpdate(bool on)
        {
            try
            {
                Directory.CreateDirectory(Utils);
                if (on) File.WriteAllText(UpdFlag, "ENABLED\r\n", Encoding.ASCII);
                else if (File.Exists(UpdFlag)) File.Delete(UpdFlag);
                Log.Write("Автопроверка обновлений: " + (on ? "включена" : "выключена"), LogKind.Ok);
            }
            catch (Exception ex) { Log.Write("Ошибка: " + ex.Message, LogKind.Err); }
        }

        public static List<string> FakeFiles()
        {
            List<string> l = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(Bin, "*.bin"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    if (n.StartsWith("ACTIVE_", StringComparison.OrdinalIgnoreCase)) continue;
                    l.Add(n);
                }
            }
            catch { }
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l;
        }

        static string Sha(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(fs));
            }
        }

        public static string CurrentFake(string activeFile)
        {
            try
            {
                string ap = Bin + activeFile;
                if (!File.Exists(ap)) return null;
                string h = Sha(ap);
                foreach (string n in FakeFiles())
                    if (Sha(Bin + n + ".bin") == h) return n;
            }
            catch { }
            return null;
        }

        public static bool AtomicCopyFile(string sourcePath, string destPath)
        {
            if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(destPath) || !File.Exists(sourcePath))
                return false;

            string tempPath = destPath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.Copy(sourcePath, tempPath, true);
                File.Move(tempPath, destPath, true);
                return true;
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }

        public static void AtomicWriteBytes(string destPath, byte[] data)
        {
            string tempPath = destPath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(tempPath, data);
                File.Move(tempPath, destPath, true);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }

        public static bool ApplyFake(string activeFile, string fakeName)
        {
            if (string.IsNullOrEmpty(Bin) || string.IsNullOrEmpty(activeFile) || string.IsNullOrEmpty(fakeName))
                return false;

            string ap = Bin + activeFile;
            string src = Bin + fakeName + ".bin";
            if (!File.Exists(src))
            {
                Log.Write("Не найден файл Fake-пакета: " + src, LogKind.Err);
                return false;
            }

            try
            {
                AtomicCopyFile(src, ap);
                Log.Write(activeFile + " ← " + fakeName + ".bin", LogKind.Ok);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Не удалось заменить " + activeFile + ": " + ex.Message, LogKind.Err);
                return false;
            }
        }

        public static bool ApplyFakePairInDir(
            string dir,
            string firstActiveFile,
            string firstFakeName,
            string secondActiveFile,
            string secondFakeName)
        {
            if (string.IsNullOrEmpty(dir)
                || string.IsNullOrEmpty(firstActiveFile)
                || string.IsNullOrEmpty(firstFakeName)
                || string.IsNullOrEmpty(secondActiveFile)
                || string.IsNullOrEmpty(secondFakeName))
                return false;

            string firstSrc = Path.Combine(dir, firstFakeName + ".bin");
            string secondSrc = Path.Combine(dir, secondFakeName + ".bin");
            if (!File.Exists(firstSrc) || !File.Exists(secondSrc))
            {
                Log.Write("Не найден исходный Fake-файл для пакетной замены.", LogKind.Err);
                return false;
            }

            string firstDest = Path.Combine(dir, firstActiveFile);
            string secondDest = Path.Combine(dir, secondActiveFile);
            bool firstExisted = File.Exists(firstDest);
            byte[] firstBackup = null;
            if (firstExisted)
            {
                try { firstBackup = File.ReadAllBytes(firstDest); }
                catch (Exception ex)
                {
                    Log.Write("Не удалось прочитать резервную копию " + firstActiveFile + ": " + ex.Message, LogKind.Err);
                    return false;
                }
            }

            try
            {
                AtomicCopyFile(firstSrc, firstDest);
            }
            catch (Exception ex)
            {
                Log.Write("Не удалось заменить " + firstActiveFile + ": " + ex.Message, LogKind.Err);
                return false;
            }

            try
            {
                AtomicCopyFile(secondSrc, secondDest);
            }
            catch (Exception ex)
            {
                try
                {
                    if (firstExisted && firstBackup != null)
                        AtomicWriteBytes(firstDest, firstBackup);
                    else if (!firstExisted && File.Exists(firstDest))
                        File.Delete(firstDest);
                }
                catch { }
                Log.Write("Не удалось заменить " + secondActiveFile + " — выполнен откат " + firstActiveFile + ": " + ex.Message, LogKind.Err);
                return false;
            }

            Log.Write(firstActiveFile + " ← " + firstFakeName + ".bin", LogKind.Ok);
            Log.Write(secondActiveFile + " ← " + secondFakeName + ".bin", LogKind.Ok);
            return true;
        }

        public static bool ApplyFakePair(
            string firstActiveFile,
            string firstFakeName,
            string secondActiveFile,
            string secondFakeName)
        {
            if (string.IsNullOrEmpty(Bin)) return false;
            return ApplyFakePairInDir(Bin, firstActiveFile, firstFakeName, secondActiveFile, secondFakeName);
        }

        public static void OpenTests()
        {
            string script = Utils + "test zapret.ps1";
            if (!File.Exists(script)) { Log.Write("Не найден utils\\test zapret.ps1", LogKind.Err); return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell\\v1.0\\powershell.exe"),
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"");
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Root;
                Process.Start(psi);
                Log.Write("Тесты запущены в отдельном окне PowerShell.", LogKind.Ok);
            }
            catch (Exception ex) { Log.Write("Не удалось запустить тесты: " + ex.Message, LogKind.Err); }
        }

        public static void WriteLogFile(string text)
        {
            DiskLog.Append(text);
        }

        static string XmlEsc(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        public static bool AutostartEnabled()
        {
            string o;
            return Sys.Run(Sys.Exe("schtasks.exe"), "/Query /TN \"" + TaskName + "\"", out o, 15000) == 0;
        }

        public static bool SetAutostart(bool on, string exePath)
        {
            string o;
            if (!on)
            {
                int rc0 = Sys.Run(Sys.Exe("schtasks.exe"), "/Delete /TN \"" + TaskName + "\" /F", out o, 15000);
                Log.Write(rc0 == 0 ? "Автозапуск приложения отключён." : "Автозапуск не был включён.", LogKind.Ok);
                return true;
            }
            string user = WindowsIdentity.GetCurrent().Name;
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>Zapret Manager (tray)</Description></RegistrationInfo>\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + XmlEsc(user) + "</UserId><Delay>PT5S</Delay></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + XmlEsc(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
                "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                "    <Enabled>true</Enabled>\r\n" +
                "    <Hidden>false</Hidden>\r\n" +
                "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                "    <Priority>7</Priority>\r\n" +
                "  </Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + XmlEsc(exePath) + "</Command><Arguments>--tray</Arguments><WorkingDirectory>" + XmlEsc(Root.TrimEnd('\\')) + "</WorkingDirectory></Exec></Actions>\r\n" +
                "</Task>\r\n";
            string tmp = Path.Combine(Path.GetTempPath(), "zapretmanager_task.xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                int rc = Sys.Run(Sys.Exe("schtasks.exe"), "/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F", out o, 20000);
                if (rc == 0)
                {
                    Log.Write("Автозапуск включён: приложение будет стартовать в трей при входе в Windows (с правами администратора, без запроса UAC).", LogKind.Ok);
                    return true;
                }
                Log.Write("Не удалось создать задачу автозапуска: " + o.Trim(), LogKind.Err);
                return false;
            }
            catch (Exception ex)
            {
                Log.Write("Не удалось создать задачу автозапуска: " + ex.Message, LogKind.Err);
                return false;
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }

        static List<ServiceInfo> ListServices()
        {
            List<ServiceInfo> l = new List<ServiceInfo>();
            string o;
            if (Sys.Run(Sys.Exe("sc.exe"), "query state= all", out o, 20000) != 0) return l;
            foreach (string raw in o.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (!line.StartsWith("SERVICE_NAME:", StringComparison.OrdinalIgnoreCase)) continue;
                ServiceInfo i = new ServiceInfo();
                i.Name = line.Substring("SERVICE_NAME:".Length).Trim();
                i.Display = i.Name;
                l.Add(i);
            }
            return l;
        }

        static bool Contains(string s, string part)
        {
            return s != null && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static int CountDoh(RegistryKey k)
        {
            int c = 0;
            try
            {
                object v = k.GetValue("DohFlags");
                if (v != null && Convert.ToInt64(v) > 0) c++;
            }
            catch { }
            foreach (string sub in k.GetSubKeyNames())
            {
                using (RegistryKey sk = k.OpenSubKey(sub))
                {
                    if (sk != null) c += CountDoh(sk);
                }
            }
            return c;
        }

        static void OkL(string t) { Log.Write(t, LogKind.Ok); }
        static void WarnL(string t) { Log.Write(t, LogKind.Warn); }
        static void ErrL(string t) { Log.Write(t, LogKind.Err); }

        public static void Diagnostics(Func<string, bool> ask)
        {
            Log.Write("Диагностика", LogKind.Head);
            OkL("Zapret установлен в: " + Root);

            List<ServiceInfo> svc = ListServices();

            if (ServiceState("BFE") == "Running") OkL("Base Filtering Engine: OK");
            else ErrL("[X] Base Filtering Engine не запущена. Эта служба необходима для работы zapret");

            try
            {
                object en = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxyEnable", 0);
                if (en != null && Convert.ToInt32(en) == 1)
                {
                    object ps = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxyServer", "");
                    WarnL("[?] Включён системный прокси: " + ps);
                    WarnL("Убедитесь, что он нужен, иначе отключите его");
                }
                else OkL("Системный прокси: не используется");
            }
            catch { OkL("Системный прокси: не используется"); }

            string nsOut;
            Sys.Run(Sys.Exe("netsh.exe"), "interface tcp set global timestamps=enabled", out nsOut, 15000);
            OkL("TCP timestamps: включены");

            if (Process.GetProcessesByName("AdguardSvc").Length > 0)
            {
                ErrL("[X] Найден процесс Adguard. Он может мешать Discord");
                ErrL("https://github.com/Flowseal/zapret-discord-youtube/issues/417");
            }
            else OkL("Adguard: не обнаружен");

            bool found = false;
            foreach (ServiceInfo s in svc) if (Contains(s.Name, "Killer") || Contains(s.Display, "Killer")) found = true;
            if (found)
            {
                ErrL("[X] Найдены службы Killer. Killer конфликтует с zapret");
                ErrL("https://github.com/Flowseal/zapret-discord-youtube/issues/2512#issuecomment-2821119513");
            }
            else OkL("Killer: не обнаружен");

            found = false;
            foreach (ServiceInfo s in svc)
            {
                string all = s.Name + " " + s.Display;
                if (Contains(all, "Intel") && Contains(all, "Connectivity") && Contains(all, "Network")) found = true;
            }
            if (found)
            {
                ErrL("[X] Найдена служба Intel Connectivity Network Service. Она конфликтует с zapret");
                ErrL("https://github.com/ValdikSS/GoodbyeDPI/issues/541#issuecomment-2661670982");
            }
            else OkL("Intel Connectivity: не обнаружен");

            found = false;
            foreach (ServiceInfo s in svc)
            {
                string all = s.Name + " " + s.Display;
                if (Contains(all, "TracSrvWrapper") || Contains(all, "EPWD")) found = true;
            }
            if (found) ErrL("[X] Найдены службы Check Point. Они конфликтуют с zapret — попробуйте удалить Check Point");
            else OkL("Check Point: не обнаружен");

            found = false;
            foreach (ServiceInfo s in svc) if (Contains(s.Name, "SmartByte") || Contains(s.Display, "SmartByte")) found = true;
            if (found) ErrL("[X] Найдены службы SmartByte. Они конфликтуют с zapret — удалите или отключите через services.msc");
            else OkL("SmartByte: не обнаружен");

            if (Regex.IsMatch(Root, "[\u0430-\u044F\u0410-\u042F\u0451\u0401]"))
            {
                WarnL("[?] Путь установки содержит кириллицу");
                WarnL("Если обход не работает, переместите папку, например, в C:\\zapret");
            }
            else OkL("Путь без кириллицы: OK");

            string od = Environment.GetEnvironmentVariable("OneDrive");
            if (!string.IsNullOrEmpty(od) && Root.StartsWith(od + "\\", StringComparison.OrdinalIgnoreCase))
            {
                ErrL("[X] Zapret находится в папке OneDrive");
                ErrL("Если обход не работает, переместите папку, например, в C:\\zapret");
            }
            else OkL("OneDrive: OK");

            try
            {
                if (Directory.GetFiles(Bin, "*.sys").Length == 0) ErrL("Файл WinDivert64.sys НЕ найден.");
            }
            catch { ErrL("Папка bin недоступна."); }

            List<string> vpn = new List<string>();
            foreach (ServiceInfo s in svc)
            {
                string all = s.Name + " " + s.Display;
                if (Contains(all, "VPN") || Contains(all, "HappService")) vpn.Add(s.Display);
            }
            if (vpn.Count > 0)
            {
                WarnL("[?] Найдены VPN-службы: " + string.Join(", ", vpn.ToArray()) + ". Некоторые VPN конфликтуют с zapret");
                WarnL("Убедитесь, что все VPN отключены");
            }
            else OkL("VPN: не обнаружены");

            int doh = 0;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters"))
                {
                    if (k != null) doh = CountDoh(k);
                }
            }
            catch { }
            if (doh == 0)
            {
                WarnL("[?] Настройте защищённый DNS в браузере (не провайдерский).");
                WarnL("В Windows 11 можно включить шифрованный DNS в Параметрах — тогда это предупреждение исчезнет");
            }
            else OkL("Защищённый DNS (DoH): настроен");

            try
            {
                string hosts = File.ReadAllText(Path.Combine(Environment.SystemDirectory, "drivers\\etc\\hosts"));
                if (Contains(hosts, "youtube.com") || Contains(hosts, "youtu.be"))
                    WarnL("[?] В файле hosts есть записи youtube.com / youtu.be — они могут мешать работе YouTube");
            }
            catch { }

            bool winws = IsWinwsRunning();
            string wd = ServiceState("WinDivert");
            if (!winws && (wd == "Running" || wd == "StopPending"))
            {
                WarnL("[?] winws.exe не запущен, но служба WinDivert активна. Пробую удалить WinDivert...");
                string o;
                Sys.Run(Sys.Exe("net.exe"), "stop WinDivert", out o, 20000);
                Sys.Run(Sys.Exe("sc.exe"), "delete WinDivert", out o, 20000);
                if (ServiceState("WinDivert") != null)
                {
                    ErrL("[X] Не удалось удалить WinDivert. Ищу конфликтующие службы...");
                    if (ServiceState("GoodbyeDPI") != null)
                    {
                        WarnL("[?] Найдена конфликтующая служба GoodbyeDPI. Останавливаю и удаляю...");
                        Sys.Run(Sys.Exe("net.exe"), "stop GoodbyeDPI", out o, 20000);
                        Sys.Run(Sys.Exe("sc.exe"), "delete GoodbyeDPI", out o, 20000);
                        Sys.Run(Sys.Exe("net.exe"), "stop WinDivert", out o, 20000);
                        Sys.Run(Sys.Exe("sc.exe"), "delete WinDivert", out o, 20000);
                        if (ServiceState("WinDivert") == null) OkL("WinDivert успешно удалён после удаления GoodbyeDPI");
                        else ErrL("[X] WinDivert всё ещё не удаётся удалить. Проверьте вручную, какой обход его использует.");
                    }
                    else ErrL("[X] Конфликтующие службы не найдены. Проверьте вручную, какой обход использует WinDivert.");
                }
                else OkL("WinDivert успешно удалён");
            }

            string[] conflicts = new string[] { "GoodbyeDPI", "discordfix_zapret", "winws1" };
            List<string> foundC = new List<string>();
            foreach (string c in conflicts) if (ServiceState(c) != null) foundC.Add(c);
            if (foundC.Count > 0)
            {
                ErrL("[X] Найдены конфликтующие службы обхода: " + string.Join(" ", foundC.ToArray()));
                if (ask != null && ask("Найдены конфликтующие службы: " + string.Join(", ", foundC.ToArray()) + ".\nУдалить их?"))
                {
                    string o;
                    foreach (string c in foundC)
                    {
                        WarnL("Останавливаю и удаляю службу: " + c);
                        Sys.Run(Sys.Exe("net.exe"), "stop " + c, out o, 20000);
                        int rc = Sys.Run(Sys.Exe("sc.exe"), "delete " + c, out o, 20000);
                        if (rc == 0) OkL("Служба удалена: " + c);
                        else ErrL("[X] Не удалось удалить службу: " + c);
                    }
                    Sys.Run(Sys.Exe("net.exe"), "stop WinDivert", out o, 20000);
                    Sys.Run(Sys.Exe("sc.exe"), "delete WinDivert", out o, 20000);
                    Sys.Run(Sys.Exe("net.exe"), "stop WinDivert14", out o, 20000);
                    Sys.Run(Sys.Exe("sc.exe"), "delete WinDivert14", out o, 20000);
                }
            }

            if (ask != null && ask("Очистить кэш Discord (Stable, PTB, Canary, Development)?\nDiscord будет закрыт, если запущен."))
                ClearDiscordCache();

            Log.Write("Диагностика завершена.", LogKind.Head);
        }

        public static void ClearDiscordCaches()
        {
            ClearDiscordCache();
        }

        static void ClearDiscordCache()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string[][] items = new string[][]
            {
                new string[] { "Discord", "Discord", "discord" },
                new string[] { "DiscordPTB", "Discord PTB", "discordptb" },
                new string[] { "DiscordCanary", "Discord Canary", "discordcanary" },
                new string[] { "DiscordDevelopment", "Discord Development", "discorddevelopment" }
            };
            bool any = false;
            foreach (string[] it in items)
            {
                string dir = Path.Combine(appData, it[2]);
                if (!Directory.Exists(dir)) continue;
                any = true;
                Process[] ps = Process.GetProcessesByName(it[0]);
                if (ps.Length > 0)
                {
                    Log.Write(it[1] + " запущен, закрываю...", LogKind.Info);
                    bool okKill = true;
                    foreach (Process p in ps)
                    {
                        try { p.Kill(); } catch { okKill = false; }
                        p.Dispose();
                    }
                    if (okKill) { OkL(it[1] + " закрыт"); Thread.Sleep(800); }
                    else ErrL("Не удалось закрыть " + it[1]);
                }
                foreach (string sub in new string[] { "Cache", "Code Cache", "GPUCache" })
                {
                    string p2 = Path.Combine(dir, sub);
                    if (!Directory.Exists(p2)) { ErrL(p2 + " не существует"); continue; }
                    try { Directory.Delete(p2, true); OkL("Удалено: " + p2); }
                    catch { ErrL("Не удалось удалить " + p2); }
                }
            }
            if (!any) ErrL("Установки Discord не найдены");
        }
    }
}
