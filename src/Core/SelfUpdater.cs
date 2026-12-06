using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    internal static class GitHubApiHelper
    {
        static string CacheDir
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "cache"); }
        }

        public static async Task<string> GetCachedJsonAsync(
            string url, string cacheKey, string userAgent, CancellationToken token)
        {
            string cacheDir = CacheDir;
            string jsonPath = Path.Combine(cacheDir, cacheKey + ".json");
            string etagPath = Path.Combine(cacheDir, cacheKey + ".etag");
            string cachedJson = null;
            string cachedEtag = null;

            try
            {
                if (File.Exists(jsonPath))
                    cachedJson = File.ReadAllText(jsonPath, Encoding.UTF8);
                if (File.Exists(etagPath))
                    cachedEtag = File.ReadAllText(etagPath, Encoding.UTF8).Trim();
            }
            catch { }

            using (HttpClientHandler handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = true })
            using (HttpClient client = new HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    if (!string.IsNullOrEmpty(cachedJson) && !string.IsNullOrEmpty(cachedEtag))
                        req.Headers.TryAddWithoutValidation("If-None-Match", cachedEtag);

                    using (HttpResponseMessage resp = await client.SendAsync(req, token).ConfigureAwait(false))
                    {
                        if (resp.StatusCode == HttpStatusCode.NotModified && !string.IsNullOrEmpty(cachedJson))
                            return cachedJson;

                        if ((resp.StatusCode == HttpStatusCode.Forbidden || (int)resp.StatusCode == 429) && !string.IsNullOrEmpty(cachedJson))
                        {
                            Log.Write("GitHub API вернул " + (int)resp.StatusCode + " (лимит запросов) — использован локальный кэш.", LogKind.Warn);
                            return cachedJson;
                        }

                        resp.EnsureSuccessStatusCode();
                        string fresh = await resp.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                        try
                        {
                            Directory.CreateDirectory(cacheDir);
                            File.WriteAllText(jsonPath, fresh, new UTF8Encoding(false));
                            string newEtag = resp.Headers.ETag != null ? resp.Headers.ETag.ToString() : null;
                            if (!string.IsNullOrEmpty(newEtag))
                                File.WriteAllText(etagPath, newEtag, new UTF8Encoding(false));
                        }
                        catch { }
                        return fresh;
                    }
                }
            }
        }

        public static string ExtractSha256(JsonElement asset)
        {
            if (asset.TryGetProperty("digest", out JsonElement dEl) && dEl.ValueKind == JsonValueKind.String)
            {
                string raw = (dEl.GetString() ?? "").Trim();
                if (raw.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                {
                    string hex = raw.Substring(7).Trim().ToLowerInvariant();
                    if (hex.Length == 64) return hex;
                }
            }
            return null;
        }

        public static long ExtractSize(JsonElement asset)
        {
            if (asset.TryGetProperty("size", out JsonElement sEl) && sEl.ValueKind == JsonValueKind.Number)
            {
                if (sEl.TryGetInt64(out long sz) && sz > 0) return sz;
            }
            return 0;
        }

        public static void VerifyDownloadedZip(string zipPath, string expectedSha256, long expectedSize, bool requireManagerBinaries)
        {
            FileInfo fi = new FileInfo(zipPath);
            if (!fi.Exists || fi.Length == 0)
                throw new InvalidDataException("Скачанный архив пуст или отсутствует.");

            if (expectedSize > 0 && fi.Length != expectedSize)
            {
                throw new InvalidDataException(string.Format(
                    "Размер скачанного архива не совпадает с ожидаемым ({0} вместо {1} байт). Повторите попытку.",
                    fi.Length, expectedSize));
            }

            if (!string.IsNullOrEmpty(expectedSha256))
            {
                string actualHex;
                using (FileStream fs = File.OpenRead(zipPath))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    actualHex = sb.ToString();
                }

                if (!string.Equals(actualHex, expectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "Контрольная сумма SHA-256 скачанного архива не совпадает с GitHub! Файл повреждён или был изменён.");
                }
                Log.Write("SHA-256 архива подтверждён: " + actualHex.Substring(0, 12) + "…", LogKind.Ok);
            }

            using (ZipArchive arc = ZipFile.OpenRead(zipPath))
            {
                if (arc.Entries.Count == 0)
                    throw new InvalidDataException("Скачанный .zip архив не содержит файлов.");

                if (requireManagerBinaries)
                {
                    bool hasExe = false;
                    bool hasDll = false;
                    foreach (ZipArchiveEntry entry in arc.Entries)
                    {
                        string fileName = Path.GetFileName(entry.FullName);
                        if (string.Equals(fileName, "ZapretManager.exe", StringComparison.OrdinalIgnoreCase) && entry.Length > 0)
                            hasExe = true;
                        else if (string.Equals(fileName, "ZapretManager.dll", StringComparison.OrdinalIgnoreCase) && entry.Length > 0)
                            hasDll = true;
                    }
                    if (!hasExe || !hasDll)
                    {
                        throw new InvalidDataException(
                            "Архив обновления повреждён или неполный (отсутствует ZapretManager.exe или ZapretManager.dll).");
                    }
                }
            }
        }
    }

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

        public static GitHubReleaseInfo ParseReleaseJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                JsonElement root = doc.RootElement;
                string tag = root.TryGetProperty("tag_name", out JsonElement tEl) ? (tEl.GetString() ?? "") : "";
                string htmlUrl = root.TryGetProperty("html_url", out JsonElement hEl) ? (hEl.GetString() ?? ReleasesUrl) : ReleasesUrl;
                string body = root.TryGetProperty("body", out JsonElement bEl) ? (bEl.GetString() ?? "") : "";
                DateTime pub = DateTime.MinValue;
                if (root.TryGetProperty("published_at", out JsonElement pEl))
                    DateTime.TryParse(pEl.GetString(), out pub);

                string zipUrl = null;
                string zipName = null;
                string sha256 = null;
                long expectedSize = 0;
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
                            sha256 = GitHubApiHelper.ExtractSha256(a);
                            expectedSize = GitHubApiHelper.ExtractSize(a);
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
                    ExpectedSha256 = sha256,
                    ExpectedSize = expectedSize,
                    PublishedAt = pub,
                    ReleaseNotes = body
                };
            }
        }

        public static string TryGetCachedReleaseNotes(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return null;
            string clean = version.TrimStart('v', 'V').Trim();
            string cacheDir = Path.Combine(Zapret.ManagerDataDir, "cache");
            string[] candidates = new[]
            {
                Path.Combine(cacheDir, "self_tag_v" + clean + ".json"),
                Path.Combine(cacheDir, "self_latest.json")
            };

            foreach (string path in candidates)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    GitHubReleaseInfo rel = ParseReleaseJson(raw);
                    if (rel != null &&
                        !string.IsNullOrWhiteSpace(rel.ReleaseNotes) &&
                        !string.IsNullOrWhiteSpace(rel.CleanVersion) &&
                        VersionManager.CompareVersions(rel.CleanVersion, clean) == 0)
                    {
                        return rel.ReleaseNotes;
                    }
                }
                catch { }
            }

            return null;
        }

        public static async Task<GitHubReleaseInfo> CheckLatestAsync(CancellationToken token = default)
        {
            string json = await GitHubApiHelper.GetCachedJsonAsync(
                LatestApiUrl,
                "self_latest",
                "ZapretManager/" + CurrentVersion,
                token).ConfigureAwait(false);

            return ParseReleaseJson(json);
        }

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

            try
            {
                if (status != null) status("Проверка целостности и SHA-256…");
                GitHubApiHelper.VerifyDownloadedZip(tempZip, rel.ExpectedSha256, rel.ExpectedSize, requireManagerBinaries: true);

                if (status != null) status("Распаковка обновления…");
                Directory.CreateDirectory(extractDir);
                ZipFile.ExtractToDirectory(tempZip, extractDir, true);
            }
            catch
            {
                try { if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true); } catch { }
                throw;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }

            string exeDir = FindExeDir(extractDir);
            if (exeDir == null || !File.Exists(Path.Combine(exeDir, "ZapretManager.dll")))
                throw new InvalidOperationException("В скачанном архиве не найдены ZapretManager.exe и ZapretManager.dll.");

            string appDir = Zapret.AppBaseDir.TrimEnd('\\');
            string backupDir = Path.Combine(Path.GetTempPath(), "zm_bak_" + id);
            string rollbackLog = Path.Combine(Zapret.LogsDir, "update_rollback.log");
            int pid = Process.GetCurrentProcess().Id;
            string scriptPath = Path.Combine(Path.GetTempPath(), "zm_apply_" + id + ".cmd");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("setlocal");
            sb.AppendLine("set /a tries=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq " + pid + "\" 2>nul | find \"" + pid + "\" >nul");
            sb.AppendLine("if not errorlevel 1 (");
            sb.AppendLine("  set /a tries+=1");
            sb.AppendLine("  if !tries! geq 30 goto cleanup_only");
            sb.AppendLine("  timeout /t 1 /nobreak >nul");
            sb.AppendLine("  goto waitloop");
            sb.AppendLine(")");
            sb.AppendLine("timeout /t 1 /nobreak >nul");
            sb.AppendLine("mkdir \"" + backupDir + "\" >nul 2>nul");
            sb.AppendLine("for %%F in (ZapretManager.exe ZapretManager.dll ZapretManager.deps.json ZapretManager.runtimeconfig.json) do (");
            sb.AppendLine("  if exist \"" + appDir + "\\%%F\" copy /Y \"" + appDir + "\\%%F\" \"" + backupDir + "\\%%F\" >nul");
            sb.AppendLine(")");
            sb.AppendLine("if not exist \"" + backupDir + "\\ZapretManager.exe\" goto cleanup_only");
            sb.AppendLine("xcopy /E /Y /Q \"" + exeDir.TrimEnd('\\') + "\\*\" \"" + appDir + "\\\" >nul");
            sb.AppendLine("if errorlevel 1 goto rollback");
            sb.AppendLine("if not exist \"" + appDir + "\\ZapretManager.exe\" goto rollback");
            sb.AppendLine("if not exist \"" + appDir + "\\ZapretManager.dll\" goto rollback");
            sb.AppendLine("rmdir /S /Q \"" + backupDir + "\" >nul 2>nul");
            sb.AppendLine("rmdir /S /Q \"" + extractDir + "\" >nul 2>nul");
            sb.AppendLine("start \"\" \"" + Path.Combine(appDir, "ZapretManager.exe") + "\"");
            sb.AppendLine("del \"%~f0\" >nul 2>nul");
            sb.AppendLine("exit /b 0");
            sb.AppendLine(":rollback");
            sb.AppendLine("xcopy /E /Y /Q \"" + backupDir + "\\*\" \"" + appDir + "\\\" >nul");
            sb.AppendLine("mkdir \"" + Zapret.LogsDir.TrimEnd('\\') + "\" >nul 2>nul");
            sb.AppendLine("echo [%DATE% %TIME%] Update failed, rolled back to previous version.>>\"" + rollbackLog + "\"");
            sb.AppendLine(":cleanup_only");
            sb.AppendLine("rmdir /S /Q \"" + backupDir + "\" >nul 2>nul");
            sb.AppendLine("rmdir /S /Q \"" + extractDir + "\" >nul 2>nul");
            sb.AppendLine("if exist \"" + Path.Combine(appDir, "ZapretManager.exe") + "\" start \"\" \"" + Path.Combine(appDir, "ZapretManager.exe") + "\"");
            sb.AppendLine("del \"%~f0\" >nul 2>nul");

            string scriptText = sb.ToString().Replace("setlocal", "setlocal enabledelayedexpansion");
            File.WriteAllText(scriptPath, scriptText, new UTF8Encoding(false));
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
