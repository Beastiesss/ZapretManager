using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    /// <summary>
    /// Автообновление самого приложения Zapret Manager напрямую из GitHub Releases
    /// (https://github.com/Beastiesss/ZapretManager/releases).
    /// </summary>
    public static class SelfUpdater
    {
        public const string RepoUrl = "https://github.com/Beastiesss/ZapretManager";
        public const string ReleasesUrl = "https://github.com/Beastiesss/ZapretManager/releases";
        public const string LatestApiUrl = "https://api.github.com/repos/Beastiesss/ZapretManager/releases/latest";

        public static string CurrentVersion
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v == null) return "1.0.0";
                return string.Format("{0}.{1}.{2}", v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static async Task<GitHubReleaseInfo> CheckLatestAsync(CancellationToken token = default)
        {
            using (HttpClientHandler handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = true })
            using (HttpClient client = new HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretManager/" + CurrentVersion);
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

                string json = await client.GetStringAsync(LatestApiUrl, token).ConfigureAwait(false);
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    JsonElement root = doc.RootElement;
                    string tag = root.TryGetProperty("tag_name", out JsonElement tEl) ? (tEl.GetString() ?? "") : "";
                    string htmlUrl = root.TryGetProperty("html_url", out JsonElement hEl) ? (hEl.GetString() ?? ReleasesUrl) : ReleasesUrl;
                    DateTime pub = DateTime.MinValue;
                    if (root.TryGetProperty("published_at", out JsonElement pEl))
                        DateTime.TryParse(pEl.GetString(), out pub);

                    string zipUrl = null;
                    string zipName = null;
                    if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement a in assets.EnumerateArray())
                        {
                            string name = a.TryGetProperty("name", out JsonElement nEl) ? (nEl.GetString() ?? "") : "";
                            string dl = a.TryGetProperty("browser_download_url", out JsonElement dEl) ? (dEl.GetString() ?? "") : "";
                            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(dl))
                            {
                                zipUrl = dl;
                                zipName = name;
                                break;
                            }
                        }
                    }

                    return new GitHubReleaseInfo
                    {
                        TagName = tag,
                        CleanVersion = tag.TrimStart('v', 'V').Trim(),
                        HtmlUrl = htmlUrl,
                        ZipDownloadUrl = zipUrl,
                        ZipFileName = zipName ?? ("ZapretManager-" + tag + ".zip"),
                        PublishedAt = pub
                    };
                }
            }
        }

        /// <summary>
        /// Скачивает .zip релиза Zapret Manager, распаковывает во временную папку и запускает
        /// скрипт безопасной замены файлов после закрытия текущего процесса с автоперезапуском.
        /// </summary>
        public static async Task DownloadAndStageUpdateAsync(
            GitHubReleaseInfo rel,
            IProgress<int> progress = null,
            Action<string> status = null,
            CancellationToken token = default)
        {
            if (rel == null || string.IsNullOrEmpty(rel.ZipDownloadUrl))
                throw new InvalidOperationException("В релизе на GitHub не найден .zip архив ZapretManager.");

            string id = Guid.NewGuid().ToString("N");
            string tempZip = Path.Combine(Path.GetTempPath(), "zm_upd_" + id + ".zip");
            string extractDir = Path.Combine(Path.GetTempPath(), "zm_ext_" + id);

            if (status != null) status("Скачивание " + rel.ZipFileName + "…");
            using (HttpClientHandler handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = true })
            using (HttpClient client = new HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromMinutes(2);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretManager/" + CurrentVersion);

                using (HttpResponseMessage resp = await client.GetAsync(rel.ZipDownloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    long? total = resp.Content.Headers.ContentLength;
                    using (Stream src = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                    using (FileStream dst = new FileStream(tempZip, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        byte[] buf = new byte[81920];
                        long readTotal = 0;
                        int n;
                        while ((n = await src.ReadAsync(buf, 0, buf.Length, token).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buf, 0, n, token).ConfigureAwait(false);
                            readTotal += n;
                            if (progress != null && total.HasValue && total.Value > 0)
                                progress.Report((int)Math.Min(100, (readTotal * 100L) / total.Value));
                        }
                    }
                }
            }

            if (status != null) status("Распаковка обновления…");
            Directory.CreateDirectory(extractDir);
            ZipFile.ExtractToDirectory(tempZip, extractDir, true);
            try { File.Delete(tempZip); } catch { }

            string exeDir = FindExeDir(extractDir);
            if (exeDir == null)
                throw new InvalidOperationException("В скачанном архиве не найден ZapretManager.exe.");

            string appDir = Zapret.AppBaseDir.TrimEnd('\\');
            int pid = Process.GetCurrentProcess().Id;
            string scriptPath = Path.Combine(Path.GetTempPath(), "zm_apply_" + id + ".cmd");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("setlocal");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq " + pid + "\" 2>nul | find \"" + pid + "\" >nul");
            sb.AppendLine("if not errorlevel 1 (");
            sb.AppendLine("  timeout /t 1 /nobreak >nul");
            sb.AppendLine("  goto waitloop");
            sb.AppendLine(")");
            sb.AppendLine("timeout /t 1 /nobreak >nul");
            sb.AppendLine("xcopy /E /Y /Q \"" + exeDir.TrimEnd('\\') + "\\*\" \"" + appDir + "\\\" >nul");
            sb.AppendLine("start \"\" \"" + Path.Combine(appDir, "ZapretManager.exe") + "\"");
            sb.AppendLine("rmdir /S /Q \"" + extractDir + "\" >nul 2>nul");
            sb.AppendLine("del \"%~f0\" >nul 2>nul");

            File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(false));
            Log.Write("Обновление Zapret Manager " + rel.TagName + " подготовлено, перезапуск…", LogKind.Ok);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c \"" + scriptPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        static string FindExeDir(string dir)
        {
            if (File.Exists(Path.Combine(dir, "ZapretManager.exe"))) return dir;
            try
            {
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    if (File.Exists(Path.Combine(sub, "ZapretManager.exe"))) return sub;
                }
            }
            catch { }
            return null;
        }
    }
}
