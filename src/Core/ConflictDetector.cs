using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ZapretManager
{
    public enum ConflictType
    {
        Service,
        Process,
        SystemProxy
    }

    public sealed class ConflictItem
    {
        public ConflictType Type;
        public string Name;
        public string TargetId;
        public string Detail;
        public string ProcessName;
        public string ExecutablePath;
        public string AppDisplayName;

        public string Key
        {
            get { return Type + ":" + (TargetId ?? Name ?? ""); }
        }

        public string DisplayLabel()
        {
            string app = !string.IsNullOrWhiteSpace(AppDisplayName) ? AppDisplayName : Name;
            if (!string.IsNullOrWhiteSpace(ProcessName))
            {
                if (string.Equals(app, Path.GetFileNameWithoutExtension(ProcessName), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(app, ProcessName, StringComparison.OrdinalIgnoreCase))
                    return app + " (" + ProcessName + ")";
                return app + " • " + ProcessName;
            }
            return ToString();
        }

        public override string ToString()
        {
            return Name + (string.IsNullOrEmpty(Detail) ? "" : " (" + Detail + ")");
        }
    }

    public static class ConflictDetector
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr hObject);

        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        static string TryGetProcessPath(Process p)
        {
            if (p == null) return null;
            try
            {
                string path = p.MainModule != null ? p.MainModule.FileName : null;
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) return path;
            }
            catch { }

            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                if (h != IntPtr.Zero)
                {
                    StringBuilder sb = new StringBuilder(1024);
                    int len = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref len) && len > 0)
                    {
                        string path = sb.ToString(0, len);
                        if (File.Exists(path)) return path;
                    }
                }
            }
            catch { }
            finally
            {
                if (h != IntPtr.Zero) CloseHandle(h);
            }
            return null;
        }

        static string TryGetAppDisplayName(string exePath, string fallback)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return fallback;
            try
            {
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                string prod = (fvi.ProductName ?? "").Trim();
                string desc = (fvi.FileDescription ?? "").Trim();
                if (prod.Length > 0 && !prod.Equals("Microsoft® Windows® Operating System", StringComparison.OrdinalIgnoreCase))
                    return prod;
                if (desc.Length > 0) return desc;
            }
            catch { }
            return fallback;
        }

        static readonly (string ServiceName, string DisplayName)[] KnownServices = new[]
        {
            ("GoodbyeDPI", "Служба GoodbyeDPI"),
            ("WinDivert14", "Устаревший драйвер WinDivert14"),
            ("ByeDPI", "Служба ByeDPI"),
            ("ciadpi", "Служба ciadpi"),
            ("AmneziaVPN", "Служба AmneziaVPN"),
            ("OpenVPNService", "Служба OpenVPN"),
            ("OpenVPNServiceInteractive", "Служба OpenVPN Interactive"),
            ("WireGuardManager", "Служба WireGuard")
        };

        static readonly (string ProcName, string DisplayName)[] KnownProcesses = new[]
        {
            ("goodbyedpi", "GoodbyeDPI"),
            ("ciadpi", "ByeDPI / ciadpi"),
            ("byedpi", "ByeDPI"),
            ("v2rayN", "v2rayN"),
            ("nekoray", "NekoRay"),
            ("nekobox", "NekoBox"),
            ("Hiddify", "Hiddify"),
            ("AmneziaVPN", "AmneziaVPN"),
            ("Happ", "Happ"),
            ("xray", "Xray-core"),
            ("sing-box", "sing-box"),
            ("clash-verge", "Clash Verge")
        };

        const string ProxyRegSubKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

        public static List<ConflictItem> Scan()
        {
            List<ConflictItem> found = new List<ConflictItem>();

            foreach (var svc in KnownServices)
            {
                try
                {
                    string state = Zapret.ServiceState(svc.ServiceName);
                    if (string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(state, "StartPending", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(state, "StopPending", StringComparison.OrdinalIgnoreCase))
                    {
                        found.Add(new ConflictItem
                        {
                            Type = ConflictType.Service,
                            Name = svc.DisplayName,
                            TargetId = svc.ServiceName,
                            Detail = state
                        });
                    }
                }
                catch { }
            }

            foreach (var pr in KnownProcesses)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(pr.ProcName);
                    int count = ps.Length;
                    string exePath = null;
                    string procFileName = pr.ProcName + ".exe";
                    foreach (Process p in ps)
                    {
                        if (exePath == null)
                        {
                            exePath = TryGetProcessPath(p);
                            if (!string.IsNullOrWhiteSpace(exePath))
                                procFileName = Path.GetFileName(exePath);
                        }
                        p.Dispose();
                    }
                    if (count > 0)
                    {
                        found.Add(new ConflictItem
                        {
                            Type = ConflictType.Process,
                            Name = pr.DisplayName,
                            TargetId = pr.ProcName,
                            Detail = count > 1 ? count + " проц." : "процесс",
                            ProcessName = procFileName,
                            ExecutablePath = exePath,
                            AppDisplayName = TryGetAppDisplayName(exePath, pr.DisplayName)
                        });
                    }
                }
                catch { }
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ProxyRegSubKey, false))
                {
                    if (key != null)
                    {
                        object enObj = key.GetValue("ProxyEnable");
                        int enabled = enObj is int i ? i : 0;
                        string server = key.GetValue("ProxyServer") as string ?? "";
                        if (enabled != 0)
                        {
                            found.Add(new ConflictItem
                            {
                                Type = ConflictType.SystemProxy,
                                Name = "Системный прокси Windows",
                                TargetId = "ProxyEnable",
                                Detail = string.IsNullOrWhiteSpace(server) ? "включён" : server
                            });
                        }
                    }
                }
            }
            catch { }

            return found;
        }

        public static bool UnloadItem(ConflictItem item)
        {
            if (item == null) return false;
            try
            {
                if (item.Type == ConflictType.Service)
                {
                    string o;
                    int rc = Sys.Run(Sys.Exe("net.exe"), "stop \"" + item.TargetId + "\"", out o, 15000);
                    if (rc != 0)
                        rc = Sys.Run(Sys.Exe("sc.exe"), "stop \"" + item.TargetId + "\"", out o, 10000);

                    string state = Zapret.ServiceState(item.TargetId);
                    if (string.Equals(state, "StopPending", StringComparison.OrdinalIgnoreCase))
                    {
                        System.Threading.Thread.Sleep(1500);
                        state = Zapret.ServiceState(item.TargetId);
                    }
                    bool stopped = state == null || string.Equals(state, "Stopped", StringComparison.OrdinalIgnoreCase);
                    if (stopped)
                    {
                        Log.Write("Остановлена служба: " + item.Name, LogKind.Ok);
                        return true;
                    }
                    Log.Write("Не удалось остановить службу " + item.Name + " (состояние: " + (state ?? "?") + ").", LogKind.Warn);
                    return false;
                }
                else if (item.Type == ConflictType.Process)
                {
                    Process[] ps = Process.GetProcessesByName(item.TargetId);
                    if (ps.Length == 0) return true;
                    foreach (Process p in ps)
                    {
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                        finally { p.Dispose(); }
                    }
                    Process[] remaining = Process.GetProcessesByName(item.TargetId);
                    int left = remaining.Length;
                    foreach (Process r in remaining) { try { r.Dispose(); } catch { } }
                    if (left == 0)
                    {
                        Log.Write("Завершён процесс: " + item.Name, LogKind.Ok);
                        return true;
                    }
                    Log.Write("Процесс " + item.Name + " не завершился (осталось: " + left + ").", LogKind.Warn);
                    return false;
                }
                else if (item.Type == ConflictType.SystemProxy)
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ProxyRegSubKey, true))
                    {
                        if (key != null)
                        {
                            key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                            Log.Write("Системный прокси Windows отключён.", LogKind.Ok);
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("Не удалось выгрузить " + item.Name + ": " + ex.Message, LogKind.Warn);
            }
            return false;
        }

        public static int UnloadSelected(IList<ConflictItem> items)
        {
            if (items == null || items.Count == 0) return 0;
            Log.Write(items.Count == 1
                ? "Выгрузка конфликтующего сервиса: " + items[0].DisplayLabel() + "…"
                : "Выгрузка выбранных конфликтующих сервисов (" + items.Count + ")…", LogKind.Head);
            int handled = 0;
            foreach (ConflictItem item in items)
            {
                if (UnloadItem(item)) handled++;
            }
            return handled;
        }

        public static int UnloadAll(IList<ConflictItem> items)
        {
            return UnloadSelected(items);
        }
    }
}
