using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Collections.Concurrent;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    public sealed class ProbeTarget
    {
        public string Name;
        public string Address;
        public bool PingOnly;
        public string Group;
    }

    public sealed class ProbeResult
    {
        public ProbeTarget Target;
        public long PingMs = -1;
        public bool PingOk;
        public bool HttpOk;
        public long HttpMs = -1;
        public string Ip;
        public string Detail;
    }

    public sealed class IsolatedPortExhaustedException : IOException
    {
        public IsolatedPortExhaustedException(string message) : base(message) { }
    }

    public static class NetworkProbe
    {
        static List<ProbeTarget> LoadAll()
        {
            List<ProbeTarget> result = new List<ProbeTarget>();
            string path = string.IsNullOrEmpty(Zapret.Utils) ? "" : Path.Combine(Zapret.Utils, "targets.txt");
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                string localFallback = Path.Combine(Zapret.AppBaseDir, "utils", "targets.txt");
                if (File.Exists(localFallback)) path = localFallback;
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return BuiltInTargets();
            string group = "Прочее";
            try
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim().TrimStart('﻿');
                    if (line.StartsWith("###"))
                    {
                        string g = line.Substring(3).Trim();
                        if (g.Length > 0) group = g;
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";") || eq < 1) continue;
                    string name = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim().Trim('"');
                    if (name.Length == 0 || value.Length == 0) continue;
                    result.Add(new ProbeTarget
                    {
                        Name = name,
                        Address = value,
                        Group = group,
                        PingOnly = value.StartsWith("PING:", StringComparison.OrdinalIgnoreCase)
                    });
                }
            }
            catch { }
            return result.Count > 0 ? result : BuiltInTargets();
        }

        static List<ProbeTarget> BuiltInTargets()
        {
            return new List<ProbeTarget>
            {
                new ProbeTarget { Name = "DiscordMain", Address = "https://discord.com", Group = "Discord" },
                new ProbeTarget { Name = "DiscordGateway", Address = "https://gateway.discord.gg", Group = "Discord" },
                new ProbeTarget { Name = "DiscordCDN", Address = "https://cdn.discordapp.com", Group = "Discord" },
                new ProbeTarget { Name = "YouTubeWeb", Address = "https://www.youtube.com", Group = "YouTube" },
                new ProbeTarget { Name = "YouTubeImage", Address = "https://i.ytimg.com", Group = "YouTube" },
                new ProbeTarget { Name = "GoogleMain", Address = "https://www.google.com", Group = "Google" },
                new ProbeTarget { Name = "CloudflareWeb", Address = "https://www.cloudflare.com", Group = "Cloudflare" },
                new ProbeTarget { Name = "CloudflareDNS1111", Address = "PING:1.1.1.1", Group = "Public DNS (PING)", PingOnly = true },
                new ProbeTarget { Name = "GoogleDNS8888", Address = "PING:8.8.8.8", Group = "Public DNS (PING)", PingOnly = true }
            };
        }

        public static List<ProbeTarget> AllTargets()
        {
            return LoadAll();
        }

        public static List<string> Groups()
        {
            List<string> g = new List<string>();
            foreach (ProbeTarget t in LoadAll())
                if (!g.Contains(t.Group)) g.Add(t.Group);
            return g;
        }

        static readonly HttpClient LivePingClient = CreateLivePingClient();

        static HttpClient CreateLivePingClient()
        {
            SocketsHttpHandler handler = new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
                MaxConnectionsPerServer = 4
            };
            HttpClient client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(5);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZapretManager");
            return client;
        }

        static string GetTechnicalEndpointKind(string host, string targetName)
        {
            string h = (host ?? "").ToLowerInvariant();
            string n = (targetName ?? "").ToLowerInvariant();
            if (h.StartsWith("cdn.") || h == "i.ytimg.com" || h.Contains("googlevideo.com") || h.Contains("gstatic.com") || n.Contains("cdn") || n.Contains("image") || n.Contains("redirect"))
                return "CDN";
            if (h.StartsWith("gateway.") || h.StartsWith("updates.") || h.StartsWith("api.") || n.Contains("gateway") || n.Contains("updates") || n.Contains("api"))
                return "API";
            return null;
        }

        static async Task<ProbeResult> RunOne(ProbeTarget target, HttpClient client, CancellationToken token, bool useHead = false)
        {
            ProbeResult item = new ProbeResult { Target = target, Detail = "" };
            string host;
            try
            {
                host = target.PingOnly ? target.Address.Substring(5).Trim() : new Uri(target.Address).Host;
            }
            catch (Exception ex) { item.Detail = "Неверный адрес: " + ex.Message; return item; }

            IPAddress resolvedIp = null;
            if (IPAddress.TryParse(host, out IPAddress literalIp))
            {
                resolvedIp = literalIp;
                item.Ip = literalIp.ToString();
            }
            else
            {
                try
                {
                    IPAddress[] addrs = await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
                    if (addrs != null && addrs.Length > 0)
                    {
                        foreach (IPAddress a in addrs)
                        {
                            if (a.AddressFamily == AddressFamily.InterNetwork)
                            {
                                resolvedIp = a;
                                break;
                            }
                        }
                        if (resolvedIp == null) resolvedIp = addrs[0];
                        item.Ip = resolvedIp.ToString();
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch { }
            }

            if (target.PingOnly)
            {
                string pingError = null;
                using (Ping ping = new Ping())
                {
                    try
                    {
                        PingReply reply = resolvedIp != null
                            ? await ping.SendPingAsync(resolvedIp, 2500).ConfigureAwait(false)
                            : await ping.SendPingAsync(host, 2500).ConfigureAwait(false);
                        item.PingOk = reply.Status == IPStatus.Success;
                        if (item.PingOk)
                        {
                            item.PingMs = reply.RoundtripTime;
                            if (string.IsNullOrEmpty(item.Ip) && reply.Address != null)
                                item.Ip = reply.Address.ToString();
                        }
                        else
                        {
                            pingError = reply.Status.ToString();
                        }
                    }
                    catch (PingException) { pingError = "ICMP недоступен"; }
                    catch (SocketException) { pingError = "ICMP недоступен"; }
                    catch (Exception ex) { pingError = Shortest(ex); }
                }

                if (!item.PingOk && !string.IsNullOrEmpty(pingError))
                    item.Detail = pingError;
                return item;
            }

            bool isYtVideoProbe = !useHead && (string.Equals(target.Name, "YouTubeVideoRedirect", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "redirector.googlevideo.com", StringComparison.OrdinalIgnoreCase));
            string reqUrl = isYtVideoProbe ? "https://redirector.googlevideo.com/report_mapping" : target.Address;

            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(useHead ? HttpMethod.Head : HttpMethod.Get, reqUrl))
                using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    int code = (int)resp.StatusCode;
                    if (isYtVideoProbe && code == 200)
                    {
                        int totalRead = 0;
                        bool timedOutDuringRead = false;
                        int readMs = Math.Min(4500, Math.Max(1500, (int)client.Timeout.TotalMilliseconds));
                        using (CancellationTokenSource readCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                        {
                            readCts.CancelAfter(readMs);
                            try
                            {
                                using (Stream stream = await resp.Content.ReadAsStreamAsync(readCts.Token).ConfigureAwait(false))
                                {
                                    byte[] chunk = new byte[8192];
                                    while (totalRead < 65536)
                                    {
                                        int n = await stream.ReadAsync(chunk, 0, Math.Min(chunk.Length, 65536 - totalRead), readCts.Token).ConfigureAwait(false);
                                        if (n <= 0) break;
                                        totalRead += n;
                                    }
                                }
                            }
                            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                            catch (OperationCanceledException) { timedOutDuringRead = true; }
                        }

                        sw.Stop();
                        item.HttpMs = sw.ElapsedMilliseconds;
                        item.HttpOk = EvaluateYouTubeVideoProbeResponse(totalRead, timedOutDuringRead, out string ytDetail);
                        item.Detail = ytDetail;
                        return item;
                    }

                    sw.Stop();
                    item.HttpMs = sw.ElapsedMilliseconds;
                    string techKind = GetTechnicalEndpointKind(host, target.Name);
                    bool isTechnical = !string.IsNullOrEmpty(techKind);
                    item.HttpOk = isTechnical
                        ? (code >= 200 && code < 500)
                        : ((code >= 200 && code < 400) || (useHead && code == 405));

                    if (item.HttpOk)
                    {
                        string baseText = (isTechnical && code >= 400)
                            ? ("Доступен (" + techKind + " " + code + ")")
                            : ("HTTP " + code);
                        item.Detail = baseText;
                    }
                    else
                    {
                        item.Detail = code == 403
                            ? "HTTP 403 (отказ / блокировка)"
                            : ("HTTP " + code);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (TaskCanceledException) { item.Detail = "Таймаут HTTP"; }
            catch (HttpRequestException ex) { item.Detail = "HTTP: " + Shortest(ex); }
            catch (Exception ex) { item.Detail = "HTTP: " + Shortest(ex); }

            return item;
        }

        public static async Task<List<ProbeResult>> QuickLivePingAsync(IList<ProbeTarget> targets, CancellationToken token)
        {
            List<ProbeResult> results = new List<ProbeResult>(targets.Count);
            List<Task<ProbeResult>> tasks = new List<Task<ProbeResult>>(targets.Count);
            foreach (ProbeTarget t in targets)
            {
                ProbeTarget target = t;
                tasks.Add(Task.Run(async () =>
                {
                    try { return await RunOne(target, LivePingClient, token, useHead: true).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return new ProbeResult { Target = target, Detail = "Отменено" }; }
                    catch (Exception ex) { return new ProbeResult { Target = target, Detail = ex.Message }; }
                }, token));
            }
            try
            {
                ProbeResult[] arr = await Task.WhenAll(tasks).ConfigureAwait(false);
                results.AddRange(arr);
            }
            catch (OperationCanceledException) { }
            return results;
        }

        static HashSet<int> GetBusyTcpPorts()
        {
            HashSet<int> busy = new HashSet<int>();
            try
            {
                IPGlobalProperties props = IPGlobalProperties.GetIPGlobalProperties();
                foreach (IPEndPoint ep in props.GetActiveTcpListeners())
                    busy.Add(ep.Port);
                foreach (TcpConnectionInformation conn in props.GetActiveTcpConnections())
                    busy.Add(conn.LocalEndPoint.Port);
            }
            catch { }
            return busy;
        }

        public static bool IsTcpPortAvailable(int port, HashSet<int> busyPorts = null)
        {
            if (port < 1024 || port > 65535) return false;
            if (busyPorts != null && busyPorts.Contains(port)) return false;
            try
            {
                using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    s.ExclusiveAddressUse = true;
                    s.Bind(new IPEndPoint(IPAddress.Any, port));
                    return true;
                }
            }
            catch (SocketException) { return false; }
            catch { return false; }
        }

        public static bool HasEnoughFreePorts(int portStart, int portEnd, int minFreeRequired = 16)
        {
            if (portStart < 1024 || portEnd > 65535 || portEnd < portStart) return false;
            HashSet<int> busy = GetBusyTcpPorts();
            int free = 0;
            for (int p = portStart; p <= portEnd; p++)
            {
                if (IsTcpPortAvailable(p, busy))
                {
                    free++;
                    if (free >= minFreeRequired) return true;
                }
            }
            return false;
        }

        public static (int Start, int End) FindFreePortRange(
            int blockSize = 100, int preferredStart = 58200, int minFreeRequired = 24, int excludeStart = -1)
        {
            return FindFreePortRange(blockSize, preferredStart, minFreeRequired, excludeStart, null);
        }

        public static (int Start, int End) FindFreePortRange(
            int blockSize, int preferredStart, int minFreeRequired, int excludeStart, HashSet<int> busyPortsOverride)
        {
            int poolStart = Zapret.IsolatedPortPoolStart;
            int poolEnd = Zapret.IsolatedPortPoolEnd;
            int poolSpan = poolEnd - poolStart + 1;
            blockSize = Math.Max(20, Math.Min(poolSpan, blockSize));
            minFreeRequired = Math.Max(8, Math.Min(blockSize, minFreeRequired));

            HashSet<int> busy = busyPortsOverride ?? GetBusyTcpPorts();
            List<int> starts = new List<int>();

            if (preferredStart >= poolStart && preferredStart + blockSize - 1 <= poolEnd && preferredStart != excludeStart)
                starts.Add(preferredStart);

            for (int s = poolStart; s + blockSize - 1 <= poolEnd; s += blockSize)
            {
                if (s != excludeStart && !starts.Contains(s))
                    starts.Add(s);
            }

            foreach (int start in starts)
            {
                int end = start + blockSize - 1;
                int free = 0;
                for (int p = start; p <= end; p++)
                {
                    bool available = busyPortsOverride != null ? !busy.Contains(p) : IsTcpPortAvailable(p, busy);
                    if (available)
                    {
                        free++;
                        if (free >= minFreeRequired)
                            return (start, end);
                    }
                }
            }

            throw new IsolatedPortExhaustedException(string.Format("Выделенный пул тестовых портов {0}–{1} исчерпан.", poolStart, poolEnd));
        }

        public static async Task<List<ProbeResult>> QuickIsolatedAsync(
            IList<ProbeTarget> targets,
            int portStart,
            int portEnd,
            CancellationToken token,
            int timeoutMs = 5000,
            Action<ProbeResult> onTargetDone = null)
        {
            List<ProbeResult> results = new List<ProbeResult>();
            HashSet<int> busySnapshot = GetBusyTcpPorts();
            int nextPort = portStart - 1;
            int portExhausted = 0;

            using (SocketsHttpHandler handler = new SocketsHttpHandler())
            {
                handler.UseProxy = false;
                handler.AllowAutoRedirect = true;
                handler.PooledConnectionLifetime = TimeSpan.Zero;
                handler.ConnectCallback = async (context, ct) =>
                {
                    Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        socket.NoDelay = true;
                        bool bound = false;
                        int span = Math.Max(1, portEnd - portStart + 1);
                        for (int attempt = 0; attempt < span; attempt++)
                        {
                            int candidate = portStart + (Interlocked.Increment(ref nextPort) - portStart) % span;
                            if (busySnapshot.Contains(candidate)) continue;
                            try
                            {
                                socket.Bind(new IPEndPoint(IPAddress.Any, candidate));
                                bound = true;
                                break;
                            }
                            catch (SocketException) { }
                        }
                        if (!bound)
                        {
                            for (int attempt = 0; attempt < span; attempt++)
                            {
                                int candidate = portStart + (Interlocked.Increment(ref nextPort) - portStart) % span;
                                try
                                {
                                    socket.Bind(new IPEndPoint(IPAddress.Any, candidate));
                                    bound = true;
                                    break;
                                }
                                catch (SocketException) { }
                            }
                        }
                        if (!bound)
                        {
                            Interlocked.Exchange(ref portExhausted, 1);
                            throw new IsolatedPortExhaustedException(
                                string.Format("Нет свободных локальных портов в диапазоне {0}–{1}.", portStart, portEnd));
                        }

                        IPAddress[] addrs = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct).ConfigureAwait(false);
                        IPAddress targetIp = null;
                        foreach (IPAddress a in addrs)
                        {
                            if (a.AddressFamily == AddressFamily.InterNetwork) { targetIp = a; break; }
                        }
                        if (targetIp == null && addrs.Length > 0) targetIp = addrs[0];
                        if (targetIp == null) throw new SocketException((int)SocketError.HostNotFound);

                        await socket.ConnectAsync(new IPEndPoint(targetIp, context.DnsEndPoint.Port), ct).ConfigureAwait(false);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                };

                using (HttpClient client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromMilliseconds(Math.Max(1000, timeoutMs));
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZapretManager");
                    List<Task<ProbeResult>> tasks = new List<Task<ProbeResult>>(targets.Count);
                    foreach (ProbeTarget t in targets)
                    {
                        ProbeTarget target = t;
                        tasks.Add(Task.Run(async () =>
                        {
                            ProbeResult pr;
                            try { pr = await RunOne(target, client, token).ConfigureAwait(false); }
                            catch (OperationCanceledException) { pr = new ProbeResult { Target = target, Detail = "Отменено" }; }
                            catch (Exception ex) { pr = new ProbeResult { Target = target, Detail = ex.Message }; }
                            if (onTargetDone != null && !token.IsCancellationRequested)
                            {
                                try { onTargetDone(pr); } catch { }
                            }
                            return pr;
                        }, token));
                    }
                    try
                    {
                        ProbeResult[] arr = await Task.WhenAll(tasks).ConfigureAwait(false);
                        results.AddRange(arr);
                    }
                    catch (OperationCanceledException) { }
                }
            }

            if (Volatile.Read(ref portExhausted) != 0)
                throw new IsolatedPortExhaustedException(
                    string.Format("Диапазон портов {0}–{1} исчерпан во время изолированного теста.", portStart, portEnd));

            return results;
        }

        public static byte[] BuildDiscordIpDiscoveryPacket(uint ssrc)
        {
            byte[] req = new byte[74];
            req[0] = 0x00;
            req[1] = 0x01;
            req[2] = 0x00;
            req[3] = 0x46;
            req[4] = (byte)(ssrc >> 24);
            req[5] = (byte)(ssrc >> 16);
            req[6] = (byte)(ssrc >> 8);
            req[7] = (byte)(ssrc & 0xFF);
            return req;
        }

        public static bool IsValidDiscordIpDiscoveryResponse(byte[] buffer, int length, uint expectedSsrc)
        {
            if (buffer == null || length < 74) return false;
            if (buffer[0] != 0x00 || buffer[1] != 0x02 || buffer[2] != 0x00 || buffer[3] != 0x46)
                return false;
            uint respSsrc = ((uint)buffer[4] << 24)
                          | ((uint)buffer[5] << 16)
                          | ((uint)buffer[6] << 8)
                          | (uint)buffer[7];
            return respSsrc == expectedSsrc;
        }

        public static async Task<(bool Ok, int Replies, int Sent, long AvgMs, bool UsedFallbackStun, string Detail)> ProbeDiscordVoiceUdpIsolatedAsync(
            int portStart,
            int portEnd,
            string voiceIp,
            int voicePort,
            int packets = 3,
            int delayMs = 350,
            CancellationToken token = default)
        {
            packets = Math.Max(1, packets);

            IPAddress targetIp;
            if (string.IsNullOrEmpty(voiceIp)
                || !IPAddress.TryParse(voiceIp, out targetIp)
                || targetIp.AddressFamily != AddressFamily.InterNetwork
                || voicePort <= 0
                || voicePort > 65535)
            {
                var stun = await ProbeStunUdpIsolatedAsync(portStart, portEnd, token).ConfigureAwait(false);
                return (stun.Ok, stun.Ok ? 1 : 0, 1, stun.LatencyMs, true, stun.Ok ? "STUN OK (нет лога Discord)" : "STUN сбой (нет лога Discord)");
            }

            using (Socket udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                bool useIsolatedPorts = portStart > 0 && portEnd >= portStart;
                if (useIsolatedPorts)
                {
                    bool bound = false;
                    for (int p = portEnd; p >= portStart; p--)
                    {
                        try
                        {
                            udp.Bind(new IPEndPoint(IPAddress.Any, p));
                            bound = true;
                            break;
                        }
                        catch (SocketException) { }
                    }
                    if (!bound)
                        throw new IsolatedPortExhaustedException("Нет свободных UDP-портов для теста голоса Discord.");
                }

                uint baseSsrc = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
                EndPoint remote = new IPEndPoint(targetIp, voicePort);
                EndPoint anyRemote = new IPEndPoint(IPAddress.Any, 0);
                byte[] buf = new byte[256];
                int replies = 0;
                long totalMs = 0;

                for (int i = 0; i < packets; i++)
                {
                    token.ThrowIfCancellationRequested();
                    uint ssrc = unchecked(baseSsrc + (uint)i);
                    byte[] req = BuildDiscordIpDiscoveryPacket(ssrc);
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

                    try
                    {
                        await udp.SendToAsync(new ReadOnlyMemory<byte>(req), SocketFlags.None, remote, token).ConfigureAwait(false);

                        using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                        {
                            timeoutCts.CancelAfter(1200);
                            while (!timeoutCts.IsCancellationRequested)
                            {
                                SocketReceiveFromResult r = await udp.ReceiveFromAsync(new Memory<byte>(buf), SocketFlags.None, anyRemote, timeoutCts.Token).ConfigureAwait(false);
                                if (IsValidDiscordIpDiscoveryResponse(buf, r.ReceivedBytes, ssrc))
                                {
                                    sw.Stop();
                                    replies++;
                                    totalMs += sw.ElapsedMilliseconds;
                                    break;
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (OperationCanceledException) { }
                    catch (SocketException) { }

                    if (i + 1 < packets && delayMs > 0)
                        await Task.Delay(delayMs, token).ConfigureAwait(false);
                }

                long avgMs = replies > 0 ? totalMs / replies : -1;
                bool ok = (replies == packets);
                string detail = string.Format("Голос UDP {0}:{1} ({2}/{3})", voiceIp, voicePort, replies, packets);
                return (ok, replies, packets, avgMs, false, detail);
            }
        }

        public static async Task<(bool Ok, long LatencyMs)> ProbeStunUdpIsolatedAsync(
            int portStart, int portEnd, CancellationToken token)
        {
            string[] stunHosts = new[] { "stun.l.google.com", "stun1.l.google.com" };
            const int StunPort = 19302;

            byte[] req = new byte[20];
            req[0] = 0x00; req[1] = 0x01;
            req[2] = 0x00; req[3] = 0x00;
            req[4] = 0x21; req[5] = 0x12; req[6] = 0xA4; req[7] = 0x42;
            byte[] tx = Guid.NewGuid().ToByteArray();
            Buffer.BlockCopy(tx, 0, req, 8, 12);

            foreach (string host in stunHosts)
            {
                token.ThrowIfCancellationRequested();
                IPAddress ip = null;
                try
                {
                    IPAddress[] addrs = await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
                    foreach (IPAddress a in addrs)
                    {
                        if (a.AddressFamily == AddressFamily.InterNetwork) { ip = a; break; }
                    }
                }
                catch { }
                if (ip == null) continue;

                using (Socket udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    bool useIsolatedPorts = portStart > 0 && portEnd >= portStart;
                    if (useIsolatedPorts)
                    {
                        bool bound = false;
                        for (int p = portEnd; p >= portStart; p--)
                        {
                            try
                            {
                                udp.Bind(new IPEndPoint(IPAddress.Any, p));
                                bound = true;
                                break;
                            }
                            catch (SocketException) { }
                        }
                        if (!bound) continue;
                    }

                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        EndPoint remote = new IPEndPoint(ip, StunPort);
                        await udp.SendToAsync(new ArraySegment<byte>(req), SocketFlags.None, remote).ConfigureAwait(false);

                        byte[] buf = new byte[256];
                        using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                        {
                            timeoutCts.CancelAfter(1800);
                            Task<SocketReceiveFromResult> recvTask = udp.ReceiveFromAsync(new ArraySegment<byte>(buf), SocketFlags.None, new IPEndPoint(IPAddress.Any, 0));
                            Task delayTask = Task.Delay(Timeout.Infinite, timeoutCts.Token);
                            Task done = await Task.WhenAny(recvTask, delayTask).ConfigureAwait(false);
                            if (done == recvTask)
                            {
                                SocketReceiveFromResult r = await recvTask.ConfigureAwait(false);
                                sw.Stop();
                                if (r.ReceivedBytes >= 20 && buf[0] == 0x01 && buf[1] == 0x01)
                                    return (true, sw.ElapsedMilliseconds);
                            }
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch { }
                }
            }
            return (false, -1);
        }

        public static Task<(bool Ok, long LatencyMs, string Detail)> ProbeDiscordWebSocketIsolatedAsync(
            int portStart, int portEnd, int holdMs, CancellationToken token)
        {
            return ProbeWebSocketIsolatedAsync("wss://gateway.discord.gg/?v=10&encoding=json", portStart, portEnd, holdMs, token);
        }

        static readonly ConcurrentDictionary<string, long> untrustedCaHosts = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        static readonly HttpClient ServicePingClient = CreateServicePingClient();

        static HttpClient CreateServicePingClient()
        {
            SocketsHttpHandler handler = new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
                MaxConnectionsPerServer = 4,
                SslOptions = new SslClientAuthenticationOptions
                {
                    RemoteCertificateValidationCallback = delegate(object sender, System.Security.Cryptography.X509Certificates.X509Certificate cert,
                        System.Security.Cryptography.X509Certificates.X509Chain chain, SslPolicyErrors sslErrors)
                    {
                        if (sslErrors == SslPolicyErrors.None) return true;
                        if (sslErrors == SslPolicyErrors.RemoteCertificateChainErrors && cert != null)
                        {
                            string host = "";
                            if (sender is SslStream ssl && !string.IsNullOrEmpty(ssl.TargetHostName))
                                host = ssl.TargetHostName;
                            if (!string.IsNullOrEmpty(host))
                                untrustedCaHosts[host] = DateTime.UtcNow.Ticks;
                            return true;
                        }
                        return false;
                    }
                }
            };
            HttpClient client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(5)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            return client;
        }

        public static async Task<(bool Ok, long LatencyMs, string TestedDomain, string Detail)> PingServiceDomainAsync(
            IList<string> domains, CancellationToken token)
        {
            string domain = null;
            if (domains != null)
            {
                for (int i = 0; i < domains.Count; i++)
                {
                    string norm = DomainListStore.NormalizeDomainToken(domains[i]);
                    if (!string.IsNullOrEmpty(norm))
                    {
                        domain = norm;
                        break;
                    }
                }
            }
            if (string.IsNullOrEmpty(domain))
                return (false, -1, "", "Нет домена");

            long ignoredTick;
            untrustedCaHosts.TryRemove(domain, out ignoredTick);
            untrustedCaHosts.TryRemove("www." + domain, out ignoredTick);

            string url = "https://" + domain + "/";
            using (CancellationTokenSource opCts = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                opCts.CancelAfter(4800);
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                bool needGetFallback = false;
                try
                {
                    using (HttpRequestMessage headReq = new HttpRequestMessage(HttpMethod.Head, url))
                    using (HttpResponseMessage resp = await ServicePingClient.SendAsync(headReq, HttpCompletionOption.ResponseHeadersRead, opCts.Token).ConfigureAwait(false))
                    {
                        int code = (int)resp.StatusCode;
                        if (code == 405 || code == 403 || code == 400)
                        {
                            needGetFallback = true;
                        }
                        else
                        {
                            sw.Stop();
                            bool customCa = untrustedCaHosts.ContainsKey(domain) || untrustedCaHosts.ContainsKey("www." + domain);
                            return ClassifyServicePingStatus(code, sw.ElapsedMilliseconds, domain, customCa);
                        }
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException)
                {
                    return (false, -1, domain, "Таймаут");
                }
                catch (HttpRequestException)
                {
                    needGetFallback = true;
                }
                catch (Exception ex)
                {
                    return (false, -1, domain, Shortest(ex));
                }

                if (needGetFallback)
                {
                    try
                    {
                        using (HttpRequestMessage getReq = new HttpRequestMessage(HttpMethod.Get, url))
                        using (HttpResponseMessage getResp = await ServicePingClient.SendAsync(getReq, HttpCompletionOption.ResponseHeadersRead, opCts.Token).ConfigureAwait(false))
                        {
                            sw.Stop();
                            bool customCa = untrustedCaHosts.ContainsKey(domain) || untrustedCaHosts.ContainsKey("www." + domain);
                            return ClassifyServicePingStatus((int)getResp.StatusCode, sw.ElapsedMilliseconds, domain, customCa);
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (OperationCanceledException)
                    {
                        return (false, -1, domain, "Таймаут");
                    }
                    catch (HttpRequestException ex)
                    {
                        string msg = Shortest(ex);
                        string low = (msg ?? "").ToLowerInvariant();
                        if (low.Contains("ssl") || low.Contains("tls") || low.Contains("reset") || low.Contains("closed") || low.Contains("eof") || low.Contains("abort"))
                            return (false, -1, domain, "Сброс TLS / DPI");
                        if (low.Contains("no such host") || low.Contains("неизвест") || low.Contains("name or service"))
                            return (false, -1, domain, "Ошибка DNS");
                        return (false, -1, domain, msg);
                    }
                    catch (Exception ex)
                    {
                        return (false, -1, domain, Shortest(ex));
                    }
                }
                return (false, -1, domain, "Нет ответа");
            }
        }

        static (bool Ok, long LatencyMs, string TestedDomain, string Detail) ClassifyServicePingStatus(int code, long ms, string domain, bool customCa)
        {
            if (customCa && code < 500)
                return (true, ms, domain, "Доступен (сертификат РФ / нестанд. CA)");
            if (code >= 200 && code < 400)
                return (true, ms, domain, "HTTP " + code);
            if (code == 401 || code == 403 || code == 404 || code == 405 || code == 429)
                return (true, ms, domain, "Доступен (HTTP " + code + ")");
            if (code >= 500)
                return (false, ms, domain, "Ошибка сервера HTTP " + code);
            return (true, ms, domain, "HTTP " + code);
        }

        public static bool IsEphemeralDiscordMediaHttp404(string wsUrl, string detail)
        {
            if (string.IsNullOrEmpty(wsUrl) || string.IsNullOrEmpty(detail)) return false;
            if (wsUrl.IndexOf(".discord.media", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return detail.IndexOf("'404'", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf(" 404", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf("'403'", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf("'400'", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static async Task<(bool Ok, long LatencyMs, string Detail)> ProbeDiscordMediaWssIsolatedAsync(
            int portStart, int portEnd, string mediaWssUrl, int holdMs, CancellationToken token)
        {
            if (string.IsNullOrEmpty(mediaWssUrl))
                return await ProbeDiscordWebSocketIsolatedAsync(portStart, portEnd, holdMs, token).ConfigureAwait(false);

            var res = await ProbeWebSocketIsolatedAsync(mediaWssUrl, portStart, portEnd, holdMs, token).ConfigureAwait(false);
            if (!res.Ok && IsEphemeralDiscordMediaHttp404(mediaWssUrl, res.Detail))
            {
                var gw = await ProbeDiscordWebSocketIsolatedAsync(portStart, portEnd, holdMs, token).ConfigureAwait(false);
                if (gw.Ok)
                    return (true, gw.LatencyMs, "Голосовой TLS OK • Gateway WS OK");
                return gw;
            }
            return res;
        }

        public static Task<(bool Ok, int Replies, int Sent, long AvgMs, bool UsedFallbackStun, string Detail)> ProbeDiscordVoiceUdpDirectAsync(
            string voiceIp, int voicePort, int packets = 3, int delayMs = 300, CancellationToken token = default)
        {
            return ProbeDiscordVoiceUdpIsolatedAsync(0, 0, voiceIp, voicePort, packets, delayMs, token);
        }

        public static Task<(bool Ok, long LatencyMs, string Detail)> ProbeDiscordMediaWssDirectAsync(
            string mediaWssUrl, int holdMs = 1000, CancellationToken token = default)
        {
            return ProbeDiscordMediaWssIsolatedAsync(0, 0, mediaWssUrl, holdMs, token);
        }

        public static async Task<(bool Ok, long LatencyMs, string Detail)> ProbeWebSocketIsolatedAsync(
            string wsUrl, int portStart, int portEnd, int holdMs, CancellationToken token)
        {
            bool useIsolatedPorts = portStart > 0 && portEnd >= portStart;

            using (SocketsHttpHandler handler = new SocketsHttpHandler())
            {
                handler.UseProxy = false;
                handler.PooledConnectionLifetime = TimeSpan.Zero;
                if (useIsolatedPorts)
                {
                    HashSet<int> busySnapshot = GetBusyTcpPorts();
                    int nextPort = portStart - 1;
                    handler.ConnectCallback = async (context, ct) =>
                    {
                        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                        try
                        {
                            socket.NoDelay = true;
                            bool bound = false;
                            int span = Math.Max(1, portEnd - portStart + 1);
                            for (int attempt = 0; attempt < span; attempt++)
                            {
                                int candidate = portStart + (Interlocked.Increment(ref nextPort) - portStart) % span;
                                if (busySnapshot.Contains(candidate)) continue;
                                try
                                {
                                    socket.Bind(new IPEndPoint(IPAddress.Any, candidate));
                                    bound = true;
                                    break;
                                }
                                catch (SocketException) { }
                            }
                            if (!bound)
                            {
                                for (int attempt = 0; attempt < span; attempt++)
                                {
                                    int candidate = portStart + (Interlocked.Increment(ref nextPort) - portStart) % span;
                                    try
                                    {
                                        socket.Bind(new IPEndPoint(IPAddress.Any, candidate));
                                        bound = true;
                                        break;
                                    }
                                    catch (SocketException) { }
                                }
                            }
                            if (!bound)
                                throw new IsolatedPortExhaustedException("Нет свободных портов для WebSocket-теста.");

                            IPAddress[] addrs = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct).ConfigureAwait(false);
                            IPAddress targetIp = null;
                            foreach (IPAddress a in addrs)
                            {
                                if (a.AddressFamily == AddressFamily.InterNetwork) { targetIp = a; break; }
                            }
                            if (targetIp == null && addrs.Length > 0) targetIp = addrs[0];
                            if (targetIp == null) throw new SocketException((int)SocketError.HostNotFound);

                            await socket.ConnectAsync(new IPEndPoint(targetIp, context.DnsEndPoint.Port), ct).ConfigureAwait(false);
                            return new NetworkStream(socket, ownsSocket: true);
                        }
                        catch
                        {
                            socket.Dispose();
                            throw;
                        }
                    };
                }

                using (HttpMessageInvoker invoker = new HttpMessageInvoker(handler))
                using (ClientWebSocket ws = new ClientWebSocket())
                using (CancellationTokenSource opCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    opCts.CancelAfter(4500 + Math.Max(0, holdMs));
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        await ws.ConnectAsync(new Uri(wsUrl), invoker, opCts.Token).ConfigureAwait(false);
                        byte[] buf = new byte[4096];
                        WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), opCts.Token).ConfigureAwait(false);
                        sw.Stop();
                        if (r.MessageType == WebSocketMessageType.Close || r.Count == 0)
                            return (false, sw.ElapsedMilliseconds, "WS закрыт сервером");

                        string payload = Encoding.UTF8.GetString(buf, 0, r.Count);
                        bool gotHello = payload.Contains("\"op\":10")
                                     || payload.Contains("\"op\":8")
                                     || payload.Contains("heartbeat_interval");
                        if (!gotHello)
                            return (false, sw.ElapsedMilliseconds, "нет Hello от Gateway");

                        if (holdMs > 0)
                        {
                            System.Diagnostics.Stopwatch holdSw = System.Diagnostics.Stopwatch.StartNew();
                            while (holdSw.ElapsedMilliseconds < holdMs)
                            {
                                int remaining = Math.Max(1, holdMs - (int)holdSw.ElapsedMilliseconds);
                                using (CancellationTokenSource holdCts = CancellationTokenSource.CreateLinkedTokenSource(opCts.Token))
                                {
                                    Task<WebSocketReceiveResult> holdRecv = ws.ReceiveAsync(new ArraySegment<byte>(buf), holdCts.Token);
                                    Task waitTask = Task.Delay(remaining, opCts.Token);
                                    Task finished = await Task.WhenAny(holdRecv, waitTask).ConfigureAwait(false);
                                    if (finished == waitTask)
                                    {
                                        holdCts.Cancel();
                                        _ = holdRecv.ContinueWith(delegate(Task<WebSocketReceiveResult> t)
                                        {
                                            if (t.IsFaulted) { Exception ignored = t.Exception; }
                                        }, TaskContinuationOptions.ExecuteSynchronously);
                                        token.ThrowIfCancellationRequested();
                                        if (opCts.IsCancellationRequested)
                                            return (false, sw.ElapsedMilliseconds, "WS тайм-аут");
                                        break;
                                    }

                                    try
                                    {
                                        WebSocketReceiveResult r2 = await holdRecv.ConfigureAwait(false);
                                        if (r2.MessageType == WebSocketMessageType.Close)
                                            return (false, sw.ElapsedMilliseconds, "WS разорван при удержании");
                                    }
                                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                                    catch
                                    {
                                        return (false, sw.ElapsedMilliseconds, "WS разорван при удержании");
                                    }
                                }
                            }
                        }
                        else
                        {
                            try
                            {
                                using (CancellationTokenSource closeCts = new CancellationTokenSource(500))
                                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", closeCts.Token).ConfigureAwait(false);
                            }
                            catch { }
                        }

                        return (true, sw.ElapsedMilliseconds, "WS Hello OK");
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (IsolatedPortExhaustedException) { throw; }
                    catch (Exception ex)
                    {
                        return (false, -1, Shortest(ex));
                    }
                }
            }
        }

        public static async Task<List<ProbeResult>> QuickAsync(IList<ProbeTarget> targets, CancellationToken token)
        {
            List<ProbeResult> results = new List<ProbeResult>();
            using (HttpClientHandler handler = new HttpClientHandler())
            {
                handler.UseProxy = false;
                using (HttpClient client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(6);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZapretManager");
                    foreach (ProbeTarget t in targets)
                    {
                        token.ThrowIfCancellationRequested();
                        try { results.Add(await RunOne(t, client, token).ConfigureAwait(false)); }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex) { results.Add(new ProbeResult { Target = t, Detail = ex.Message }); }
                    }
                }
            }
            return results;
        }

        static string Shortest(Exception ex)
        {
            Exception e = ex;
            while (e.InnerException != null) e = e.InnerException;
            return e.Message;
        }

        public static bool EvaluateYouTubeVideoProbeResponse(int totalRead, bool timedOutDuringRead, out string detail)
        {
            if (!timedOutDuringRead && totalRead > 0)
            {
                detail = totalRead >= 1024
                    ? string.Format("Видео OK ({0} КБ)", totalRead / 1024)
                    : string.Format("Видео CDN OK ({0} Б)", totalRead);
                return true;
            }
            if (timedOutDuringRead)
            {
                detail = totalRead >= 1024
                    ? string.Format("Видео зависло ({0} КБ)", totalRead / 1024)
                    : string.Format("Видео зависло ({0} Б)", totalRead);
                return false;
            }
            detail = "Видео оборвалось (0 Б)";
            return false;
        }

        public static async Task<List<ProbeResult>> RunAsync(
            IList<ProbeTarget> targets, Action<ProbeResult> report, CancellationToken token)
        {
            List<ProbeResult> results = new List<ProbeResult>();
            object gate = new object();
            using (HttpClientHandler handler = new HttpClientHandler())
            {
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                handler.UseProxy = false;
                handler.AllowAutoRedirect = true;
                using (HttpClient client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(8);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZapretManager");

                    List<Task> tasks = new List<Task>(targets.Count);
                    foreach (ProbeTarget t in targets)
                    {
                        ProbeTarget target = t;
                        tasks.Add(Task.Run(async () =>
                        {
                            if (token.IsCancellationRequested) return;
                            ProbeResult r;
                            try { r = await RunOne(target, client, token).ConfigureAwait(false); }
                            catch (OperationCanceledException) { return; }
                            catch (Exception ex) { r = new ProbeResult { Target = target, Detail = ex.Message }; }

                            if (token.IsCancellationRequested || r.Target == null) return;
                            lock (gate) { results.Add(r); }
                            if (report != null)
                            {
                                try { report(r); } catch { }
                            }
                        }, token));
                    }

                    try { await Task.WhenAll(tasks).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }

                    if (token.IsCancellationRequested) return results;

                    results.Sort(delegate(ProbeResult a, ProbeResult b)
                    {
                        return targets.IndexOf(a.Target).CompareTo(targets.IndexOf(b.Target));
                    });
                }
            }
            return results;
        }
    }
}
