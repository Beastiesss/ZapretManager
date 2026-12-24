using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    public static class FaviconService
    {
        const int MaxDownloadBytes = 256 * 1024;
        static readonly TimeSpan FailCooldown = TimeSpan.FromMinutes(15);

        static readonly ConcurrentDictionary<string, Bitmap> rawCache = new ConcurrentDictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        static readonly ConcurrentDictionary<string, Bitmap> tintedCache = new ConcurrentDictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        static readonly ConcurrentDictionary<string, DateTime> failedAt = new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        static readonly ConcurrentDictionary<string, byte> inFlight = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        static readonly SemaphoreSlim downloadGate = new SemaphoreSlim(4, 4);

        static readonly HttpClient proxyClient = CreateClient(useProxy: true);
        static readonly HttpClient directClient = CreateClient(useProxy: false);

        static HttpClient CreateClient(bool useProxy)
        {
            SocketsHttpHandler handler = new SocketsHttpHandler
            {
                UseProxy = useProxy,
                AllowAutoRedirect = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(3),
                SslOptions = new SslClientAuthenticationOptions
                {
                    RemoteCertificateValidationCallback = (sender, cert, chain, errs) =>
                        errs == SslPolicyErrors.None || (errs == SslPolicyErrors.RemoteCertificateChainErrors && cert != null)
                }
            };
            HttpClient c = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(4.5)
            };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            return c;
        }

        static string CacheDir
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "cache", "favicons"); }
        }

        static string CacheFileFor(string domain)
        {
            string safe = (domain ?? "").Trim().ToLowerInvariant();
            foreach (char bad in Path.GetInvalidFileNameChars())
                safe = safe.Replace(bad, '_');
            return Path.Combine(CacheDir, safe + ".png");
        }

        public static Bitmap GetOrRequestAccentIcon(string rawDomain, Color accent, int size, Action onReady)
        {
            string domain = DomainListStore.NormalizeDomainToken(rawDomain);
            if (string.IsNullOrEmpty(domain) || size < 8) return null;

            string tintKey = domain + "|" + accent.ToArgb() + "|" + size;
            Bitmap cached;
            if (tintedCache.TryGetValue(tintKey, out cached))
                return cached;

            Bitmap raw;
            if (rawCache.TryGetValue(domain, out raw) && raw != null)
            {
                Bitmap tinted = TintToAccentContour(raw, accent, size);
                if (tinted != null)
                {
                    if (tintedCache.Count > 240)
                        ClearTintedCache();
                    tintedCache[tintKey] = tinted;
                }
                return tinted;
            }

            DateTime lastFail;
            if (failedAt.TryGetValue(domain, out lastFail) && (DateTime.UtcNow - lastFail) < FailCooldown)
                return null;

            if (inFlight.TryAdd(domain, 1))
            {
                Task.Run(async delegate
                {
                    bool loaded = false;
                    try
                    {
                        string diskPath = CacheFileFor(domain);
                        if (File.Exists(diskPath))
                        {
                            try
                            {
                                byte[] diskBytes = File.ReadAllBytes(diskPath);
                                Bitmap diskBmp = DecodeBitmapBytes(diskBytes, isIcoHint: false);
                                if (diskBmp != null)
                                {
                                    if (!rawCache.TryAdd(domain, diskBmp))
                                        diskBmp.Dispose();
                                    loaded = true;
                                }
                            }
                            catch { }
                        }

                        if (!loaded)
                        {
                            await downloadGate.WaitAsync().ConfigureAwait(false);
                            try
                            {
                                byte[] data = await DownloadFaviconBytesAsync(domain).ConfigureAwait(false);
                                if (data != null && data.Length > 16)
                                {
                                    Bitmap decoded = DecodeBitmapBytes(data, isIcoHint: true);
                                    if (decoded != null)
                                    {
                                        try
                                        {
                                            Directory.CreateDirectory(CacheDir);
                                            string tmp = diskPath + ".tmp";
                                            decoded.Save(tmp, ImageFormat.Png);
                                            File.Move(tmp, diskPath, true);
                                        }
                                        catch { }
                                        if (!rawCache.TryAdd(domain, decoded))
                                            decoded.Dispose();
                                        loaded = true;
                                    }
                                }
                            }
                            finally
                            {
                                downloadGate.Release();
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        if (!loaded)
                            failedAt[domain] = DateTime.UtcNow;
                        byte ignored;
                        inFlight.TryRemove(domain, out ignored);
                    }

                    if (loaded && onReady != null)
                    {
                        try { onReady(); } catch { }
                    }
                });
            }

            return null;
        }

        public static void ClearTintedCache()
        {
            List<Bitmap> toDispose = new List<Bitmap>();
            foreach (string key in tintedCache.Keys)
            {
                Bitmap bmp;
                if (tintedCache.TryRemove(key, out bmp) && bmp != null)
                    toDispose.Add(bmp);
            }
            foreach (Bitmap bmp in toDispose)
            {
                try { bmp.Dispose(); } catch { }
            }
        }

        static async Task<byte[]> DownloadFaviconBytesAsync(string domain)
        {
            string[] urls = new[]
            {
                "https://www.google.com/s2/favicons?domain=" + Uri.EscapeDataString(domain) + "&sz=64",
                "https://icons.duckduckgo.com/ip3/" + Uri.EscapeDataString(domain) + ".ico",
                "https://" + domain + "/favicon.ico"
            };

            foreach (string url in urls)
            {
                byte[] res = await TryFetchAsync(proxyClient, url).ConfigureAwait(false);
                if (res != null && res.Length > 16) return res;
                res = await TryFetchAsync(directClient, url).ConfigureAwait(false);
                if (res != null && res.Length > 16) return res;
            }
            return null;
        }

        static async Task<byte[]> TryFetchAsync(HttpClient client, string url)
        {
            try
            {
                using (HttpResponseMessage resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    if (resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > MaxDownloadBytes)
                        return null;
                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes == null || bytes.Length <= 16 || bytes.Length > MaxDownloadBytes) return null;
                    return bytes;
                }
            }
            catch
            {
                return null;
            }
        }

        static Bitmap DecodeBitmapBytes(byte[] data, bool isIcoHint)
        {
            if (data == null || data.Length < 16) return null;

            if (isIcoHint && data.Length >= 22 && data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0)
            {
                Bitmap icoBmp = TryDecodeLargestIcoFrame(data);
                if (icoBmp != null) return NormalizeTo48(icoBmp);
            }

            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                using (Image img = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: false))
                {
                    if (img.Width < 4 || img.Height < 4) return null;
                    return NormalizeTo48(img);
                }
            }
            catch
            {
                return null;
            }
        }

        static Bitmap TryDecodeLargestIcoFrame(byte[] data)
        {
            try
            {
                int count = data[4] | (data[5] << 8);
                if (count <= 0 || count > 32) return null;
                int bestArea = -1;
                int bestOff = 0;
                int bestLen = 0;
                for (int i = 0; i < count; i++)
                {
                    int entry = 6 + i * 16;
                    if (entry + 16 > data.Length) break;
                    int w = data[entry] == 0 ? 256 : data[entry];
                    int h = data[entry + 1] == 0 ? 256 : data[entry + 1];
                    int len = BitConverter.ToInt32(data, entry + 8);
                    int off = BitConverter.ToInt32(data, entry + 12);
                    if (len <= 0 || off < 0 || off + len > data.Length) continue;
                    int area = w * h;
                    if (area > bestArea)
                    {
                        bestArea = area;
                        bestOff = off;
                        bestLen = len;
                    }
                }
                if (bestLen > 8)
                {
                    if (data[bestOff] == 0x89 && data[bestOff + 1] == 0x50 && data[bestOff + 2] == 0x4E && data[bestOff + 3] == 0x47)
                    {
                        using (MemoryStream pms = new MemoryStream(data, bestOff, bestLen))
                        using (Image png = Image.FromStream(pms))
                            return new Bitmap(png);
                    }
                }
                using (MemoryStream ms = new MemoryStream(data))
                using (Icon ico = new Icon(ms, new Size(48, 48)))
                    return ico.ToBitmap();
            }
            catch
            {
                return null;
            }
        }

        static Bitmap NormalizeTo48(Image src)
        {
            Bitmap dst = new Bitmap(48, 48, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, 48, 48);
            }
            if (src is Bitmap) { try { src.Dispose(); } catch { } }
            return dst;
        }

        public static Bitmap TintToAccentContour(Bitmap source, Color accent, int outputSize = 22)
        {
            const int Work = 32;
            if (source == null || outputSize < 4) return null;

            Bitmap work = new Bitmap(Work, Work, PixelFormat.Format32bppArgb);
            try
            {
                lock (source)
                {
                    using (Graphics g = Graphics.FromImage(work))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(source, 0, 0, Work, Work);
                    }
                }

                BitmapData bd = work.LockBits(new Rectangle(0, 0, Work, Work), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                byte[] buf = new byte[bd.Stride * Work];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

                int stride = bd.Stride;
                int transparentCount = 0;
                float[,] lum = new float[Work, Work];
                float[,] alp = new float[Work, Work];
                float[,] br = new float[Work, Work];
                float[,] bg = new float[Work, Work];
                float[,] bb = new float[Work, Work];

                for (int y = 0; y < Work; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < Work; x++)
                    {
                        int off = row + x * 4;
                        float b = buf[off] / 255f;
                        float gCh = buf[off + 1] / 255f;
                        float r = buf[off + 2] / 255f;
                        float a = buf[off + 3] / 255f;
                        br[x, y] = r;
                        bg[x, y] = gCh;
                        bb[x, y] = b;
                        alp[x, y] = a;
                        lum[x, y] = 0.299f * r + 0.587f * gCh + 0.114f * b;
                        if (a < 0.16f) transparentCount++;
                    }
                }

                bool hasTransparency = transparentCount >= (int)(Work * Work * 0.12f);

                float bgR = 0f, bgG = 0f, bgB = 0f;
                if (!hasTransparency)
                {
                    int[] cx = { 0, 1, Work - 2, Work - 1 };
                    int cnt = 0;
                    foreach (int px in cx)
                    {
                        foreach (int py in cx)
                        {
                            bgR += br[px, py];
                            bgG += bg[px, py];
                            bgB += bb[px, py];
                            cnt++;
                        }
                    }
                    bgR /= Math.Max(1, cnt);
                    bgG /= Math.Max(1, cnt);
                    bgB /= Math.Max(1, cnt);
                }

                float[,] fgMask = new float[Work, Work];
                for (int y = 0; y < Work; y++)
                {
                    for (int x = 0; x < Work; x++)
                    {
                        if (hasTransparency)
                        {
                            fgMask[x, y] = alp[x, y];
                        }
                        else
                        {
                            float dr = br[x, y] - bgR;
                            float dg = bg[x, y] - bgG;
                            float db = bb[x, y] - bgB;
                            float dist = (float)Math.Sqrt(dr * dr + dg * dg + db * db);
                            fgMask[x, y] = dist <= 0.14f ? 0f : Math.Min(1f, (dist - 0.14f) / 0.28f);
                        }
                    }
                }

                byte[] outBuf = new byte[buf.Length];
                for (int y = 0; y < Work; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < Work; x++)
                    {
                        float gxA = 0f, gyA = 0f, gxL = 0f, gyL = 0f;
                        for (int ky = -1; ky <= 1; ky++)
                        {
                            int sy = Math.Max(0, Math.Min(Work - 1, y + ky));
                            for (int kx = -1; kx <= 1; kx++)
                            {
                                int sx = Math.Max(0, Math.Min(Work - 1, x + kx));
                                int wx = kx == 0 ? 0 : (ky == 0 ? kx * 2 : kx);
                                int wy = ky == 0 ? 0 : (kx == 0 ? ky * 2 : ky);
                                float m = fgMask[sx, sy];
                                float l = lum[sx, sy] * m;
                                gxA += m * wx;
                                gyA += m * wy;
                                gxL += l * wx;
                                gyL += l * wy;
                            }
                        }

                        float edgeA = (float)Math.Sqrt(gxA * gxA + gyA * gyA) * 0.65f;
                        float edgeL = (float)Math.Sqrt(gxL * gxL + gyL * gyL) * 0.85f;
                        float edge = Math.Min(1f, Math.Max(edgeA, edgeL));
                        float interior = fgMask[x, y] * (hasTransparency ? 0.34f : 0.24f);
                        float finalAlphaF = Math.Max(0f, Math.Min(1f, Math.Max(edge, interior)));
                        byte outA = (byte)Math.Round(finalAlphaF * 255f);

                        int off = row + x * 4;
                        outBuf[off] = accent.B;
                        outBuf[off + 1] = accent.G;
                        outBuf[off + 2] = accent.R;
                        outBuf[off + 3] = outA;
                    }
                }

                Marshal.Copy(outBuf, 0, bd.Scan0, outBuf.Length);
                work.UnlockBits(bd);

                if (outputSize == Work)
                    return work;

                Bitmap result = new Bitmap(outputSize, outputSize, PixelFormat.Format32bppArgb);
                using (Graphics gd = Graphics.FromImage(result))
                {
                    gd.Clear(Color.Transparent);
                    gd.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gd.SmoothingMode = SmoothingMode.AntiAlias;
                    gd.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gd.DrawImage(work, 0, 0, outputSize, outputSize);
                }
                work.Dispose();

                BitmapData rbd = result.LockBits(new Rectangle(0, 0, outputSize, outputSize), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                byte[] rbuf = new byte[rbd.Stride * outputSize];
                Marshal.Copy(rbd.Scan0, rbuf, 0, rbuf.Length);
                for (int y = 0; y < outputSize; y++)
                {
                    int row = y * rbd.Stride;
                    for (int x = 0; x < outputSize; x++)
                    {
                        int off = row + x * 4;
                        if (rbuf[off + 3] > 0)
                        {
                            rbuf[off] = accent.B;
                            rbuf[off + 1] = accent.G;
                            rbuf[off + 2] = accent.R;
                        }
                        else
                        {
                            rbuf[off] = 0;
                            rbuf[off + 1] = 0;
                            rbuf[off + 2] = 0;
                        }
                    }
                }
                Marshal.Copy(rbuf, 0, rbd.Scan0, rbuf.Length);
                result.UnlockBits(rbd);
                return result;
            }
            catch
            {
                work.Dispose();
                return null;
            }
        }
    }
}
