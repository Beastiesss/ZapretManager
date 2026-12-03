using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        public override string ToString()
        {
            return Name + (string.IsNullOrEmpty(Detail) ? "" : " (" + Detail + ")");
        }
    }

    /// <summary>
    /// Обнаружение и безопасная выгрузка сторонних DPI-обходов, VPN/прокси-клиентов
    /// и системного прокси Windows, которые могут конфликтовать с Zapret / WinDivert.
    /// </summary>
    public static class ConflictDetector
    {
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
            ("xray", "Xray-core"),
            ("sing-box", "sing-box"),
            ("clash-verge", "Clash Verge")
        };

        const string ProxyRegSubKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

        public static List<ConflictItem> Scan()
        {
            List<ConflictItem> found = new List<ConflictItem>();

            // 1. Конфликтующие службы Windows / драйверы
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

            // 2. Конфликтующие процессы
            foreach (var pr in KnownProcesses)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(pr.ProcName);
                    int count = ps.Length;
                    foreach (Process p in ps) p.Dispose();
                    if (count > 0)
                    {
                        found.Add(new ConflictItem
                        {
                            Type = ConflictType.Process,
                            Name = pr.DisplayName,
                            TargetId = pr.ProcName,
                            Detail = count > 1 ? count + " проц." : "процесс"
                        });
                    }
                }
                catch { }
            }

            // 3. Включённый системный прокси Windows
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

        public static int UnloadAll(IList<ConflictItem> items)
        {
            if (items == null || items.Count == 0) return 0;
            Log.Write("Выгрузка сторонних конфликтующих сервисов…", LogKind.Head);
            int handled = 0;

            foreach (ConflictItem item in items)
            {
                try
                {
                    if (item.Type == ConflictType.Service)
                    {
                        string o;
                        int rc = Sys.Run(Sys.Exe("net.exe"), "stop \"" + item.TargetId + "\"", out o, 15000);
                        if (rc != 0)
                            Sys.Run(Sys.Exe("sc.exe"), "stop \"" + item.TargetId + "\"", out o, 10000);
                        Log.Write("Остановлена служба: " + item.Name, LogKind.Ok);
                        handled++;
                    }
                    else if (item.Type == ConflictType.Process)
                    {
                        Process[] ps = Process.GetProcessesByName(item.TargetId);
                        foreach (Process p in ps)
                        {
                            try { p.Kill(); p.WaitForExit(3000); } catch { }
                            finally { p.Dispose(); }
                        }
                        if (ps.Length > 0)
                        {
                            Log.Write("Завершён процесс: " + item.Name, LogKind.Ok);
                            handled++;
                        }
                    }
                    else if (item.Type == ConflictType.SystemProxy)
                    {
                        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ProxyRegSubKey, true))
                        {
                            if (key != null)
                            {
                                key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                                Log.Write("Системный прокси Windows отключён.", LogKind.Ok);
                                handled++;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("Не удалось выгрузить " + item.Name + ": " + ex.Message, LogKind.Warn);
                }
            }

            return handled;
        }
    }
}
