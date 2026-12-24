using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ZapretManager
{
    public sealed class WinwsLogEntry
    {
        public string Text;
        public LogKind Kind;
    }

    internal static class LocalPortProcessResolver
    {
        const int AF_INET = 2;
        const int TCP_TABLE_OWNER_PID_ALL = 5;
        const int UDP_TABLE_OWNER_PID = 1;
        const int CacheTtlMs = 1500;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved);

        [DllImport("iphlpapi.dll", SetLastError = true)]
        static extern uint GetExtendedUdpTable(IntPtr pUdpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved);

        static readonly object gate = new object();
        static readonly Dictionary<int, string> tcpMap = new Dictionary<int, string>();
        static readonly Dictionary<int, string> udpMap = new Dictionary<int, string>();
        static readonly Dictionary<int, string> pidNameCache = new Dictionary<int, string>();
        static long lastRefreshMs;

        public static string ResolveProcessName(bool isUdp, int localPort)
        {
            if (localPort <= 0 || localPort > 65535) return "";
            lock (gate)
            {
                long now = Environment.TickCount64;
                if (lastRefreshMs == 0 || now - lastRefreshMs >= CacheTtlMs)
                {
                    RefreshTablesNoThrow();
                    lastRefreshMs = now;
                }
                string name;
                Dictionary<int, string> map = isUdp ? udpMap : tcpMap;
                return map.TryGetValue(localPort, out name) ? name : "";
            }
        }

        static string GetProcessExeName(int pid)
        {
            if (pid <= 0) return "";
            if (pid == 4) return "System";
            string cached;
            if (pidNameCache.TryGetValue(pid, out cached)) return cached;
            string name = "";
            try
            {
                using (Process proc = Process.GetProcessById(pid))
                {
                    string pn = proc.ProcessName;
                    if (!string.IsNullOrWhiteSpace(pn))
                        name = pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? pn : (pn + ".exe");
                }
            }
            catch { name = ""; }
            if (pidNameCache.Count > 512) pidNameCache.Clear();
            pidNameCache[pid] = name;
            return name;
        }

        static int ReadNetworkPort(int rawPort)
        {
            return ((rawPort & 0xFF) << 8) | ((rawPort >> 8) & 0xFF);
        }

        static void RefreshTablesNoThrow()
        {
            tcpMap.Clear();
            udpMap.Clear();
            RefreshTcpTable();
            RefreshUdpTable();
        }

        static void RefreshTcpTable()
        {
            IntPtr buf = IntPtr.Zero;
            try
            {
                int size = 0;
                GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (size <= 4) return;
                buf = Marshal.AllocHGlobal(size);
                if (GetExtendedTcpTable(buf, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0) != 0) return;
                int count = Marshal.ReadInt32(buf, 0);
                IntPtr rowPtr = IntPtr.Add(buf, 4);
                const int rowSize = 24;
                for (int i = 0; i < count; i++)
                {
                    int localPort = ReadNetworkPort(Marshal.ReadInt32(rowPtr, 8));
                    int pid = Marshal.ReadInt32(rowPtr, 20);
                    if (localPort > 0 && pid > 0 && !tcpMap.ContainsKey(localPort))
                    {
                        string name = GetProcessExeName(pid);
                        if (!string.IsNullOrEmpty(name)) tcpMap[localPort] = name;
                    }
                    rowPtr = IntPtr.Add(rowPtr, rowSize);
                }
            }
            catch { }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
            }
        }

        static void RefreshUdpTable()
        {
            IntPtr buf = IntPtr.Zero;
            try
            {
                int size = 0;
                GetExtendedUdpTable(IntPtr.Zero, ref size, false, AF_INET, UDP_TABLE_OWNER_PID, 0);
                if (size <= 4) return;
                buf = Marshal.AllocHGlobal(size);
                if (GetExtendedUdpTable(buf, ref size, false, AF_INET, UDP_TABLE_OWNER_PID, 0) != 0) return;
                int count = Marshal.ReadInt32(buf, 0);
                IntPtr rowPtr = IntPtr.Add(buf, 4);
                const int rowSize = 12;
                for (int i = 0; i < count; i++)
                {
                    int localPort = ReadNetworkPort(Marshal.ReadInt32(rowPtr, 4));
                    int pid = Marshal.ReadInt32(rowPtr, 8);
                    if (localPort > 0 && pid > 0 && !udpMap.ContainsKey(localPort))
                    {
                        string name = GetProcessExeName(pid);
                        if (!string.IsNullOrEmpty(name)) udpMap[localPort] = name;
                    }
                    rowPtr = IntPtr.Add(rowPtr, rowSize);
                }
            }
            catch { }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
            }
        }
    }

    public sealed class WinwsPacketContextTracker
    {
        const int MaxTrackedPackets = 512;
        const int ContextTtlMs = 15000;

        sealed class PacketContext
        {
            public string PacketId;
            public string SrcIp;
            public int SrcPort;
            public string DstIp;
            public int DstPort;
            public bool IsUdp;
            public string Hostname;
            public bool HadDesync;
            public long LastSeenMs;
        }

        static readonly Regex PacketIdRx = new Regex(@"packet:\s*id=(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex PacketDropRx = new Regex(@"packet:\s*id=(\d+)\b.*\bdrop\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex Ip4Rx = new Regex(@"IP4:\s*([0-9.]+):(\d+)\s*(?:=>|->)\s*([0-9.]+):(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex ProtoRx = new Regex(@"\bproto=(\d+|tcp|udp)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex HostKvRx = new Regex(@"\b(?:hostname|sni)=([^\s,;]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex HostlistRx = new Regex(@"hostlist\s+check\s+for\s+([^\s:]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex DesyncHintRx = new Regex(@"\b(rawsend|desync|multisplit|disorder|sending\s+fake|split|fakedsplit|fake)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        readonly Dictionary<string, PacketContext> byId = new Dictionary<string, PacketContext>(StringComparer.Ordinal);
        readonly Queue<string> insertionOrder = new Queue<string>();
        readonly Dictionary<string, string> ipToHost = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Func<bool, int, string> processResolver;
        PacketContext lastContext;

        public WinwsPacketContextTracker()
            : this(LocalPortProcessResolver.ResolveProcessName)
        {
        }

        public WinwsPacketContextTracker(Func<bool, int, string> resolver)
        {
            processResolver = resolver;
        }

        public void Reset()
        {
            byId.Clear();
            insertionOrder.Clear();
            ipToHost.Clear();
            lastContext = null;
        }

        PacketContext GetOrCreate(string id, long now)
        {
            PacketContext ctx;
            if (!byId.TryGetValue(id, out ctx))
            {
                ctx = new PacketContext { PacketId = id, LastSeenMs = now };
                byId[id] = ctx;
                insertionOrder.Enqueue(id);
                while (insertionOrder.Count > MaxTrackedPackets)
                {
                    string oldest = insertionOrder.Dequeue();
                    PacketContext oldCtx;
                    if (byId.TryGetValue(oldest, out oldCtx) && (now - oldCtx.LastSeenMs >= ContextTtlMs || byId.Count > MaxTrackedPackets))
                        byId.Remove(oldest);
                }
            }
            ctx.LastSeenMs = now;
            return ctx;
        }

        static bool IsContextFresh(PacketContext ctx, long now)
        {
            return ctx != null && (now - ctx.LastSeenMs) <= ContextTtlMs;
        }

        public static string IdentifyService(string host, string dstIp)
        {
            string h = (host ?? "").ToLowerInvariant();
            if (h.Length > 0)
            {
                if (h.Contains("discord") || h.Contains("discordapp") || h.Contains("discord.gg")) return "Discord";
                if (h.Contains("youtube") || h.Contains("googlevideo") || h.Contains("ytimg") || h.Contains("youtu.be")) return "YouTube";
                if (h.Contains("telegram") || h.Contains("t.me") || h.Contains("tdesktop")) return "Telegram";
                if (h.Contains("warthunder") || h.Contains("gaijin")) return "War Thunder";
                if (h.Contains("steampowered") || h.Contains("steamcommunity") || h.Contains("steamstatic")) return "Steam";
                if (h.Contains("twitch") || h.Contains("ttvnw")) return "Twitch";
                if (h.Contains("cloudflare")) return "Cloudflare";
                if (h.Contains("instagram") || h.Contains("cdninstagram")) return "Instagram";
                if (h.Contains("twitter") || h.Contains("twimg") || h.Contains("x.com")) return "X/Twitter";
            }

            string ip = dstIp ?? "";
            if (ip.StartsWith("149.154.") || ip.StartsWith("91.108.") || ip.StartsWith("95.161.76.")) return "Telegram";
            if (ip.StartsWith("162.159.")) return "Cloudflare/Discord";
            return "";
        }

        string BuildSuffix(PacketContext ctx)
        {
            if (ctx == null) return "";
            string host = ctx.Hostname;
            if (string.IsNullOrEmpty(host) && !string.IsNullOrEmpty(ctx.DstIp))
                ipToHost.TryGetValue(ctx.DstIp, out host);

            string service = IdentifyService(host, ctx.DstIp);
            string target = "";
            if (!string.IsNullOrEmpty(host))
            {
                target = ctx.DstPort > 0 ? (host + ":" + ctx.DstPort) : host;
                if (!string.IsNullOrEmpty(service) && host.IndexOf(service, StringComparison.OrdinalIgnoreCase) < 0)
                    target += " (" + service + ")";
            }
            else if (!string.IsNullOrEmpty(ctx.DstIp))
            {
                target = ctx.DstPort > 0 ? (ctx.DstIp + ":" + ctx.DstPort) : ctx.DstIp;
                if (!string.IsNullOrEmpty(service))
                    target += " (" + service + ")";
            }
            else if (!string.IsNullOrEmpty(service))
            {
                target = service;
            }

            string proc = "";
            if (processResolver != null && ctx.SrcPort > 0)
            {
                try { proc = processResolver(ctx.IsUdp, ctx.SrcPort) ?? ""; }
                catch { proc = ""; }
            }

            if (string.IsNullOrEmpty(proc) && ctx.IsUdp && ctx.DstPort > 0 && string.IsNullOrEmpty(target))
                target = ctx.DstPort + "/UDP";

            List<string> parts = new List<string>(2);
            if (!string.IsNullOrEmpty(target)) parts.Add(target);
            if (!string.IsNullOrEmpty(proc)) parts.Add(proc);
            return parts.Count > 0 ? (" • " + string.Join(" • ", parts)) : "";
        }

        public WinwsLogEntry EnrichLine(string rawLine)
        {
            string line = rawLine ?? "";
            long now = Environment.TickCount64;
            string low = line.ToLowerInvariant();

            Match mId = PacketIdRx.Match(line);
            PacketContext active = null;
            if (mId.Success)
            {
                active = GetOrCreate(mId.Groups[1].Value, now);
                lastContext = active;
            }
            else if (IsContextFresh(lastContext, now))
            {
                active = lastContext;
            }

            Match mIp = Ip4Rx.Match(line);
            if (mIp.Success)
            {
                if (active == null)
                {
                    active = new PacketContext { PacketId = "", LastSeenMs = now };
                    lastContext = active;
                }
                active.SrcIp = mIp.Groups[1].Value;
                int sp, dp;
                if (int.TryParse(mIp.Groups[2].Value, out sp)) active.SrcPort = sp;
                active.DstIp = mIp.Groups[3].Value;
                if (int.TryParse(mIp.Groups[4].Value, out dp)) active.DstPort = dp;
                active.LastSeenMs = now;
            }

            Match mProto = ProtoRx.Match(line);
            if (mProto.Success && active != null)
            {
                string pv = mProto.Groups[1].Value.ToLowerInvariant();
                if (pv == "udp" || pv == "17") active.IsUdp = true;
                else if (pv == "tcp" || pv == "6") active.IsUdp = false;
            }

            string foundHost = null;
            Match mHost = HostKvRx.Match(line);
            if (mHost.Success) foundHost = mHost.Groups[1].Value.Trim();
            else
            {
                Match mHl = HostlistRx.Match(line);
                if (mHl.Success) foundHost = mHl.Groups[1].Value.Trim();
            }
            if (!string.IsNullOrEmpty(foundHost) && active != null)
            {
                active.Hostname = foundHost;
                if (!string.IsNullOrEmpty(active.DstIp))
                {
                    if (ipToHost.Count > 512) ipToHost.Clear();
                    ipToHost[active.DstIp] = foundHost;
                }
            }

            if (active != null && !low.Contains("drop") && DesyncHintRx.IsMatch(line))
                active.HadDesync = true;

            Match mDrop = PacketDropRx.Match(line);
            if (mDrop.Success)
            {
                string id = mDrop.Groups[1].Value;
                PacketContext ctx;
                if (!byId.TryGetValue(id, out ctx) || !IsContextFresh(ctx, now))
                    ctx = IsContextFresh(lastContext, now) ? lastContext : null;

                string suffix = BuildSuffix(ctx);
                if (ctx != null && ctx.HadDesync)
                {
                    return new WinwsLogEntry
                    {
                        Text = line + " — оригинал заменён DPI-обходом (штатно)" + suffix,
                        Kind = LogKind.Info
                    };
                }
                return new WinwsLogEntry
                {
                    Text = line + " — пакет отброшен фильтром" + suffix,
                    Kind = LogKind.Warn
                };
            }

            if (low.Contains("dropping replay packet because reasm was already sent"))
            {
                PacketContext ctx = IsContextFresh(lastContext, now) ? lastContext : null;
                return new WinwsLogEntry
                {
                    Text = line + " — повторный пакет отброшен (фрагменты уже отправлены обходом)" + BuildSuffix(ctx),
                    Kind = LogKind.Info
                };
            }

            if (low.Contains("dropping delayed packet"))
            {
                PacketContext ctx = IsContextFresh(lastContext, now) ? lastContext : null;
                string suffix = BuildSuffix(ctx);
                if (ctx != null && ctx.IsUdp && ctx.DstPort > 0 && !suffix.Contains("/UDP"))
                    suffix += " (" + ctx.DstPort + "/UDP)";
                return new WinwsLogEntry
                {
                    Text = line + " — отложенный пакет отброшен (переполнение/таймаут очереди winws)" + suffix,
                    Kind = LogKind.Warn
                };
            }

            return new WinwsLogEntry
            {
                Text = line,
                Kind = WinwsLogTailer.ClassifyWinwsLine(line)
            };
        }
    }

    public sealed class WinwsLogTailer
    {
        public const long MaxTrackedFileBytes = 5L * 1024L * 1024L;

        static readonly Regex UsersPathRegex = new Regex(
            @"([A-Za-z]:\\Users\\)[^\\/\r\n""'<>|:*?]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        static readonly Regex UsersSlashPathRegex = new Regex(
            @"([A-Za-z]:/Users/)[^\\/\r\n""'<>|:*?]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        static readonly Regex WarnWordRegex = new Regex(
            @"\b(rst|reset|drop|dropped|dropping|timeout|warn|warning|retrans\w*)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        readonly object gate = new object();
        readonly string filePath;
        readonly WinwsPacketContextTracker tracker = new WinwsPacketContextTracker();
        Decoder utf8Decoder = Encoding.UTF8.GetDecoder();
        long lastOffset;
        string carry = "";

        public WinwsLogTailer(string logFilePath)
        {
            filePath = logFilePath ?? "";
        }

        public void Reset()
        {
            lock (gate)
            {
                lastOffset = 0;
                carry = "";
                utf8Decoder = Encoding.UTF8.GetDecoder();
                tracker.Reset();
            }
        }

        public List<WinwsLogEntry> ReadNewEnrichedLines(int maxLines = 24)
        {
            List<string> raw = ReadNewLines(maxLines: 0);
            List<WinwsLogEntry> result = new List<WinwsLogEntry>();
            lock (gate)
            {
                int cap = Math.Max(1, maxLines);
                int emitFrom = Math.Max(0, raw.Count - cap);
                for (int i = 0; i < raw.Count; i++)
                {
                    WinwsLogEntry entry = tracker.EnrichLine(raw[i]);
                    if (i >= emitFrom)
                        result.Add(entry);
                }
            }
            return result;
        }

        public List<string> ReadNewLines(int maxLines = 250)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return result;

            lock (gate)
            {
                try
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        long len = fs.Length;
                        if (len < lastOffset)
                        {
                            lastOffset = 0;
                            carry = "";
                            utf8Decoder = Encoding.UTF8.GetDecoder();
                        }

                        if (len - lastOffset > MaxTrackedFileBytes)
                        {
                            lastOffset = Math.Max(0, len - 65536);
                            carry = "";
                            utf8Decoder = Encoding.UTF8.GetDecoder();
                        }

                        if (len == lastOffset) return result;

                        fs.Seek(lastOffset, SeekOrigin.Begin);
                        int toRead = (int)Math.Min(65536, len - lastOffset);
                        byte[] buf = new byte[toRead];
                        int read = fs.Read(buf, 0, toRead);
                        if (read <= 0) return result;
                        lastOffset += read;

                        char[] chars = new char[utf8Decoder.GetCharCount(buf, 0, read, flush: false)];
                        int charCount = utf8Decoder.GetChars(buf, 0, read, chars, 0, flush: false);
                        string chunk = carry + new string(chars, 0, charCount);
                        string[] parts = chunk.Replace("\r", "").Split('\n');
                        carry = parts[parts.Length - 1];
                        int start = maxLines > 0 ? Math.Max(0, parts.Length - 1 - maxLines) : 0;
                        for (int i = start; i < parts.Length - 1; i++)
                        {
                            string line = parts[i].TrimEnd();
                            if (line.Length > 0) result.Add(line);
                        }
                    }
                }
                catch { }
            }

            return result;
        }

        public static LogKind ClassifyWinwsLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return LogKind.Info;
            string low = line.ToLowerInvariant();
            if (low.Contains("error") || low.Contains("fail") || low.Contains("unable")
                || low.Contains("denied") || low.Contains("cannot") || low.Contains("fatal")
                || low.Contains("exception") || low.Contains("[err]"))
                return LogKind.Err;

            if (WarnWordRegex.IsMatch(line))
                return LogKind.Warn;

            if (low.Contains("connected") || low.Contains("windivert initialized")
                || low.Contains("started") || low.Contains("[ok]"))
                return LogKind.Ok;

            return LogKind.Info;
        }

        public static string AnonymizeUserPaths(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string s = text;

            try
            {
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrWhiteSpace(userProfile))
                {
                    int sep = Math.Max(userProfile.LastIndexOf('\\'), userProfile.LastIndexOf('/'));
                    if (sep > 0)
                    {
                        string masked = userProfile.Substring(0, sep + 1) + "<USER>";
                        s = ReplaceOrdinalIgnoreCase(s, userProfile, masked);
                    }
                }
            }
            catch { }

            s = UsersPathRegex.Replace(s, "$1<USER>");
            s = UsersSlashPathRegex.Replace(s, "$1<USER>");

            try
            {
                string userName = Environment.UserName;
                if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 2)
                {
                    string escaped = Regex.Escape(userName);
                    s = Regex.Replace(s, @"([\\/])Users([\\/])" + escaped + @"(?=[\\/""'\s]|$)",
                        "$1Users$2<USER>", RegexOptions.IgnoreCase);
                }
            }
            catch { }

            return s;
        }

        static string ReplaceOrdinalIgnoreCase(string input, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(oldValue)) return input;
            int idx = input.IndexOf(oldValue, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return input;
            StringBuilder sb = new StringBuilder(input.Length);
            int prev = 0;
            while (idx >= 0)
            {
                sb.Append(input, prev, idx - prev);
                sb.Append(newValue);
                prev = idx + oldValue.Length;
                idx = input.IndexOf(oldValue, prev, StringComparison.OrdinalIgnoreCase);
            }
            sb.Append(input, prev, input.Length - prev);
            return sb.ToString();
        }
    }
}
