// Проверка доступности сервисов (аналог utils\test zapret.ps1).
// Только исходящие ping/HTTP-запросы — основной обход и подключение НЕ затрагиваются.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    public sealed class ProbeTarget
    {
        public string Name;
        public string Address;
        public bool PingOnly;
        public string Group;          // Discord / YouTube / Google / ...
    }

    public sealed class ProbeResult
    {
        public ProbeTarget Target;
        public long PingMs = -1;      // -1 = нет ответа
        public bool PingOk;
        public bool HttpOk;
        public long HttpMs = -1;
        public string Ip;
        public string Detail;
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

        // Удобные экземпляры: тот же HttpClient на весь прогон (не создаём сокеты пачками).
        static async Task<ProbeResult> RunOne(ProbeTarget target, HttpClient client, CancellationToken token)
        {
            ProbeResult item = new ProbeResult { Target = target, Detail = "" };
            string host;
            try
            {
                host = target.PingOnly ? target.Address.Substring(5).Trim() : new Uri(target.Address).Host;
            }
            catch (Exception ex) { item.Detail = "Неверный адрес: " + ex.Message; return item; }

            // DNS — отдельно, чтобы показать IP даже если ICMP закрыт.
            // Для сырых IP (например 1.1.1.1) не делаем лишний обратный DNS-запрос (PTR).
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
                        // Предпочитаем IPv4: на системах без IPv6-маршрутизации ICMP по IPv6 часто падает.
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

            // ICMP Ping (отправляем на разрешённый IPv4, если удалось его получить)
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

            // Если это только PING-цель — на этом заканчиваем
            if (target.PingOnly)
            {
                if (!item.PingOk && !string.IsNullOrEmpty(pingError))
                    item.Detail = pingError;
                return item;
            }

            // HTTPS-доступность
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using (HttpResponseMessage resp = await client.GetAsync(target.Address, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    sw.Stop();
                    item.HttpMs = sw.ElapsedMilliseconds;
                    item.HttpOk = (int)resp.StatusCode < 500;
                    if (item.HttpOk)
                    {
                        item.Detail = item.PingOk
                            ? "HTTP " + (int)resp.StatusCode
                            : "HTTP " + (int)resp.StatusCode + " (ICMP закрыт)";
                    }
                    else
                    {
                        item.Detail = "HTTP " + (int)resp.StatusCode;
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

        // Быстрый изолированный прогон по выбранным целям с привязкой сокетов к локальному диапазону портов
        // [portStart..portEnd], чтобы трафик шёл исключительно через тестовый winws.exe и не затрагивал основную сеть.
        public static async Task<List<ProbeResult>> QuickIsolatedAsync(
            IList<ProbeTarget> targets, int portStart, int portEnd, CancellationToken token)
        {
            List<ProbeResult> results = new List<ProbeResult>();
            int nextPort = portStart - 1;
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
                            try
                            {
                                socket.Bind(new IPEndPoint(IPAddress.Any, candidate));
                                bound = true;
                                break;
                            }
                            catch (SocketException) { }
                        }
                        if (!bound)
                            socket.Bind(new IPEndPoint(IPAddress.Any, 0));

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
                    client.Timeout = TimeSpan.FromSeconds(5);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZapretManager");
                    List<Task<ProbeResult>> tasks = new List<Task<ProbeResult>>(targets.Count);
                    foreach (ProbeTarget t in targets)
                    {
                        ProbeTarget target = t;
                        tasks.Add(Task.Run(async () =>
                        {
                            try { return await RunOne(target, client, token).ConfigureAwait(false); }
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
                }
            }
            return results;
        }

        // Быстрый однократный прогон по выбранным целям (для сравнения стратегий).
        // Возвращает «сколько целей доступно» и сумму латентности доступных целей.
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

        // Прогон всех целей параллельно. report вызывается из фонового потока на каждый результат.
        // Возвращает все результаты в порядке targets.txt. Главное подключение не затрагивается:
        // используются обычные Winsock-сокеты, фильтр WinDivert их не блокирует.
        public static async Task<List<ProbeResult>> RunAsync(
            IList<ProbeTarget> targets, Action<ProbeResult> report, CancellationToken token)
        {
            List<ProbeResult> results = new List<ProbeResult>();
            object gate = new object();
            using (HttpClientHandler handler = new HttpClientHandler())
            {
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                handler.UseProxy = false;          // не зависим от системного прокси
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

                    // Сортируем в исходном порядке (results получены по мере завершения)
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
