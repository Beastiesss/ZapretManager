using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ZapretManager
{
    public sealed class DnsPreset
    {
        public string Id;
        public string Name;
        public string Primary;
        public string Secondary;
        public string Description;
        public bool IsAuto;

        public string ServersLabel
        {
            get { return IsAuto ? "DHCP / провайдер" : (Primary + "  /  " + Secondary); }
        }
    }

    public static class DnsManager
    {
        public static readonly DnsPreset[] Presets = new[]
        {
            new DnsPreset
            {
                Id = "auto",
                Name = "Авто (провайдер / DHCP)",
                Primary = "",
                Secondary = "",
                Description = "Сбросить DNS на стандартные настройки сети",
                IsAuto = true
            },
            new DnsPreset
            {
                Id = "cloudflare",
                Name = "Cloudflare DNS",
                Primary = "1.1.1.1",
                Secondary = "1.0.0.1",
                Description = "Быстрый и популярный публичный DNS"
            },
            new DnsPreset
            {
                Id = "google",
                Name = "Google Public DNS",
                Primary = "8.8.8.8",
                Secondary = "8.8.4.4",
                Description = "Надёжный резервный DNS от Google"
            },
            new DnsPreset
            {
                Id = "quad9",
                Name = "Quad9 DNS",
                Primary = "9.9.9.9",
                Secondary = "149.112.112.112",
                Description = "Публичный DNS с защитой от вредоносных доменов"
            },
            new DnsPreset
            {
                Id = "adguard",
                Name = "AdGuard DNS",
                Primary = "94.140.14.14",
                Secondary = "94.140.15.15",
                Description = "DNS с базовой блокировкой рекламы и трекеров"
            }
        };

        static bool IsVirtualOrTunnelAdapter(NetworkInterface ni)
        {
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                return true;

            string text = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
            string[] skip = new[]
            {
                "virtual", "vmware", "vbox", "hyper-v", "vethernet", "wsl",
                "wireguard", "wintun", "tap-", "tun", "zerotier", "tailscale",
                "radmin", "hamachi", "nordlynx", "amnezia", "sing-box", "xray", "outline", "loopback"
            };
            foreach (string s in skip)
            {
                if (text.Contains(s)) return true;
            }
            return false;
        }

        public static List<string> GetActiveAdapterNames()
        {
            List<string> result = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (IsVirtualOrTunnelAdapter(ni)) continue;
                    if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet)
                        continue;

                    IPInterfaceProperties ip = ni.GetIPProperties();
                    bool hasGateway = false;
                    foreach (GatewayIPAddressInformation gw in ip.GatewayAddresses)
                    {
                        if (gw.Address != null && gw.Address.AddressFamily == AddressFamily.InterNetwork && !gw.Address.ToString().Equals("0.0.0.0"))
                        {
                            hasGateway = true;
                            break;
                        }
                    }
                    if (!hasGateway) continue;
                    result.Add(ni.Name);
                }
            }
            catch { }
            return result;
        }

        public static string GetCurrentDnsSummary(out string detectedPresetId)
        {
            detectedPresetId = "auto";
            try
            {
                NetworkInterface primaryNi = null;
                IPInterfaceProperties primaryIp = null;
                int activeCount = 0;

                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (IsVirtualOrTunnelAdapter(ni)) continue;
                    if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet)
                        continue;

                    IPInterfaceProperties ip = ni.GetIPProperties();
                    bool hasGateway = false;
                    foreach (GatewayIPAddressInformation gw in ip.GatewayAddresses)
                    {
                        if (gw.Address != null && gw.Address.AddressFamily == AddressFamily.InterNetwork && !gw.Address.ToString().Equals("0.0.0.0"))
                        {
                            hasGateway = true;
                            break;
                        }
                    }
                    if (!hasGateway) continue;

                    activeCount++;
                    if (primaryNi == null)
                    {
                        primaryNi = ni;
                        primaryIp = ip;
                    }
                }

                if (primaryNi == null || primaryIp == null) return "Активный сетевой адаптер не найден";

                List<string> v4 = new List<string>();
                foreach (var addr in primaryIp.DnsAddresses)
                {
                    if (addr.AddressFamily == AddressFamily.InterNetwork)
                        v4.Add(addr.ToString());
                }
                string extra = activeCount > 1 ? (" (+" + (activeCount - 1) + " адапт.)") : "";
                if (v4.Count == 0) return primaryNi.Name + ": авто" + extra;

                foreach (DnsPreset p in Presets)
                {
                    if (!p.IsAuto && string.Equals(v4[0], p.Primary, StringComparison.OrdinalIgnoreCase))
                    {
                        detectedPresetId = p.Id;
                        break;
                    }
                }
                return primaryNi.Name + ": " + string.Join(", ", v4) + extra;
            }
            catch { }
            return "Не удалось определить текущий DNS";
        }

        public static bool ApplyPreset(DnsPreset preset, out string message)
        {
            message = "";
            if (preset == null) { message = "DNS-провайдер не выбран."; return false; }

            List<string> adapters = GetActiveAdapterNames();
            if (adapters.Count == 0)
            {
                message = "Не найдено активных сетевых адаптеров (Ethernet / Wi-Fi).";
                Log.Write("DNS: " + message, LogKind.Warn);
                return false;
            }

            string netsh = Sys.Exe("netsh.exe");
            int updated = 0;
            bool secondaryWarn = false;
            string lastErr = "";

            foreach (string iface in adapters)
            {
                string o;
                if (preset.IsAuto)
                {
                    int rc = Sys.Run(netsh, "interface ipv4 set dnsservers name=\"" + iface + "\" source=dhcp", out o, 15000);
                    if (rc == 0) updated++;
                    else lastErr = (o ?? "").Trim();
                }
                else
                {
                    int rc1 = Sys.Run(netsh, "interface ipv4 set dnsservers name=\"" + iface + "\" static " + preset.Primary + " primary", out o, 15000);
                    if (rc1 == 0)
                    {
                        if (!string.IsNullOrEmpty(preset.Secondary))
                        {
                            string o2;
                            int rc2 = Sys.Run(netsh, "interface ipv4 add dnsservers name=\"" + iface + "\" " + preset.Secondary + " index=2", out o2, 15000);
                            if (rc2 != 0)
                            {
                                secondaryWarn = true;
                                Log.Write("DNS: не удалось добавить резервный " + preset.Secondary + " для " + iface + ": " + (o2 ?? "").Trim(), LogKind.Warn);
                            }
                        }
                        updated++;
                    }
                    else
                    {
                        lastErr = (o ?? "").Trim();
                    }
                }
            }

            string flushOut;
            Sys.Run(Sys.Exe("ipconfig.exe"), "/flushdns", out flushOut, 10000);

            if (updated > 0)
            {
                message = preset.IsAuto
                    ? "DNS сброшен на «Авто (DHCP)» для адаптера: " + string.Join(", ", adapters)
                    : "Установлен " + preset.Name + " (" + preset.Primary + " / " + preset.Secondary + ") для: " + string.Join(", ", adapters)
                      + (secondaryWarn ? " (резервный DNS не применился)" : "");
                Log.Write(message, secondaryWarn ? LogKind.Warn : LogKind.Ok);
                return true;
            }

            message = "Не удалось изменить DNS" + (string.IsNullOrEmpty(lastErr) ? "." : ": " + lastErr);
            Log.Write(message, LogKind.Err);
            return false;
        }
    }
}
