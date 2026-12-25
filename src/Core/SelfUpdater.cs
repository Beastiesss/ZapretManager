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
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    public static class GitHubApiHelper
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

            async Task<string> SendRequestAsync(bool useProxy)
            {
                using (HttpClientHandler handler = new HttpClientHandler { UseProxy = useProxy, AllowAutoRedirect = true })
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

            try
            {
                return await SendRequestAsync(useProxy: false).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                Log.Write("Прямой запрос к GitHub не удался (" + ex.Message + ") — повтор через системный прокси…", LogKind.Warn);
                return await SendRequestAsync(useProxy: true).ConfigureAwait(false);
            }
            catch (TaskCanceledException) when (!token.IsCancellationRequested)
            {
                Log.Write("Прямой запрос к GitHub завершился по таймауту — повтор через системный прокси…", LogKind.Warn);
                return await SendRequestAsync(useProxy: true).ConfigureAwait(false);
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

        public static void VerifyDownloadedZip(string zipPath, string expectedSha256, long expectedSize, bool requireManagerBinaries, bool requireManagedDll = true)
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
                    if (!hasExe || (requireManagedDll && !hasDll))
                    {
                        throw new InvalidDataException(requireManagedDll
                            ? "Архив обновления повреждён или неполный (отсутствует ZapretManager.exe или ZapretManager.dll)."
                            : "Архив обновления повреждён или неполный (отсутствует ZapretManager.exe).");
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
                if (v.Revision > 0)
                    return string.Format("{0}.{1}.{2}.{3}", v.Major, v.Minor, Math.Max(0, v.Build), v.Revision);
                return string.Format("{0}.{1}.{2}", v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static bool IsPortableBuild
        {
            get { return IsPortableInstallationDir(Zapret.AppBaseDir); }
        }

        public static bool IsPortableInstallationDir(string appDir)
        {
            if (string.IsNullOrWhiteSpace(appDir)) return false;
            string exe = Path.Combine(appDir, "ZapretManager.exe");
            string dll = Path.Combine(appDir, "ZapretManager.dll");
            return File.Exists(exe) && !File.Exists(dll);
        }

        public static bool IsPortableAssetName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            return fileName.IndexOf("portable", StringComparison.OrdinalIgnoreCase) >= 0
                || fileName.IndexOf("standalone", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static GitHubReleaseInfo ParseReleaseJson(string json)
        {
            return ParseReleaseJson(json, IsPortableBuild);
        }

        public static GitHubReleaseInfo ParseReleaseJson(string json, bool preferPortable)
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

                string portableUrl = null, portableName = null, portableSha = null;
                long portableSize = 0;
                string lightUrl = null, lightName = null, lightSha = null;
                long lightSize = 0;
                string firstUrl = null, firstName = null, firstSha = null;
                long firstSize = 0;

                if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement a in assets.EnumerateArray())
                    {
                        string name = a.TryGetProperty("name", out JsonElement nEl) ? (nEl.GetString() ?? "") : "";
                        string dl = a.TryGetProperty("browser_download_url", out JsonElement dEl) ? (dEl.GetString() ?? "") : "";
                        if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(dl))
                            continue;

                        string sha = GitHubApiHelper.ExtractSha256(a);
                        long sz = GitHubApiHelper.ExtractSize(a);

                        if (firstUrl == null)
                        {
                            firstUrl = dl;
                            firstName = name;
                            firstSha = sha;
                            firstSize = sz;
                        }

                        if (IsPortableAssetName(name))
                        {
                            if (portableUrl == null)
                            {
                                portableUrl = dl;
                                portableName = name;
                                portableSha = sha;
                                portableSize = sz;
                            }
                        }
                        else if (lightUrl == null)
                        {
                            lightUrl = dl;
                            lightName = name;
                            lightSha = sha;
                            lightSize = sz;
                        }
                    }
                }

                string zipUrl = preferPortable ? (portableUrl ?? firstUrl) : (lightUrl ?? firstUrl);
                string zipName = preferPortable ? (portableName ?? firstName) : (lightName ?? firstName);
                string sha256 = preferPortable ? (portableSha ?? firstSha) : (lightSha ?? firstSha);
                long expectedSize = preferPortable
                    ? (portableUrl != null ? portableSize : firstSize)
                    : (lightUrl != null ? lightSize : firstSize);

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
            async Task DownloadZipAsync(bool useProxy)
            {
                using (HttpClientHandler handler = new HttpClientHandler { UseProxy = useProxy, AllowAutoRedirect = true })
                using (HttpClient client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromMinutes(5);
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
            }

            try
            {
                await DownloadZipAsync(useProxy: false).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                Log.Write("Прямое скачивание обновления не удалось (" + ex.Message + ") — повтор через системный прокси…", LogKind.Warn);
                await DownloadZipAsync(useProxy: true).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                Log.Write("Прямое скачивание обновления завершилось по таймауту — повтор через системный прокси…", LogKind.Warn);
                await DownloadZipAsync(useProxy: true).ConfigureAwait(false);
            }

            bool expectPortableZip = IsPortableAssetName(rel.ZipFileName);
            try
            {
                if (status != null) status("Проверка целостности и SHA-256…");
                GitHubApiHelper.VerifyDownloadedZip(tempZip, rel.ExpectedSha256, rel.ExpectedSize, requireManagerBinaries: true, requireManagedDll: !expectPortableZip);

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
            bool extractedHasDll = exeDir != null && File.Exists(Path.Combine(exeDir, "ZapretManager.dll"));
            if (exeDir == null || (!expectPortableZip && !extractedHasDll))
            {
                try { if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true); } catch { }
                throw new InvalidOperationException(expectPortableZip
                    ? "В скачанном архиве не найден ZapretManager.exe."
                    : "В скачанном архиве не найдены ZapretManager.exe и ZapretManager.dll.");
            }
            bool scriptPortableMode = expectPortableZip || !extractedHasDll;

            string appDir = Zapret.AppBaseDir.TrimEnd('\\');
            bool currentIsPortable = IsPortableInstallationDir(appDir);
            string backupDir = Path.Combine(UpdateBackupRoot, id);
            string logsDir = Zapret.LogsDir.TrimEnd('\\');
            string updateLogPath = Path.Combine(logsDir, "update.log");
            string markerPath = PendingBackupMarkerPath;
            int pid = Process.GetCurrentProcess().Id;
            string scriptPath = Path.Combine(Path.GetTempPath(), "zm_apply_" + id + ".cmd");

            string scriptText = BuildUpdateScript(
                pid,
                appDir,
                exeDir,
                extractDir,
                backupDir,
                logsDir,
                updateLogPath,
                markerPath,
                rel.TagName ?? "",
                isPortable: scriptPortableMode,
                currentIsPortable: currentIsPortable);
            File.WriteAllText(scriptPath, scriptText, new UTF8Encoding(false));
            Log.Write("Обновление Zapret Manager " + rel.TagName + " подготовлено (лог: update.log), перезапуск…", LogKind.Ok);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c \"" + scriptPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        public static string UpdateBackupRoot
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "update_backup"); }
        }

        public static string PendingBackupMarkerPath
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "pending_update_backup.txt"); }
        }

        public static string BuildUpdateScript(
            int pid,
            string appDir,
            string exeDir,
            string extractDir,
            string backupDir,
            string logsDir,
            string updateLogPath,
            string markerPath,
            string targetTag,
            bool isPortable = false,
            bool? currentIsPortable = null)
        {
            string app = (appDir ?? "").TrimEnd('\\');
            string src = (exeDir ?? "").TrimEnd('\\');
            string ext = (extractDir ?? "").TrimEnd('\\');
            string bak = (backupDir ?? "").TrimEnd('\\');
            string logs = (logsDir ?? "").TrimEnd('\\');
            string logFile = updateLogPath ?? "";
            string marker = markerPath ?? "";
            string rawTag = string.IsNullOrWhiteSpace(targetTag) ? "unknown" : targetTag.Trim();
            string tag = Regex.Replace(rawTag, @"[^A-Za-z0-9.\-_+]", "");
            if (string.IsNullOrEmpty(tag)) tag = "unknown";
            bool backupRequiresDll = !(currentIsPortable ?? isPortable);
            string coreFiles = isPortable
                ? "ZapretManager.exe"
                : "ZapretManager.exe ZapretManager.dll ZapretManager.deps.json ZapretManager.runtimeconfig.json";
            string backupFiles = backupRequiresDll
                ? "ZapretManager.exe ZapretManager.dll ZapretManager.deps.json ZapretManager.runtimeconfig.json"
                : "ZapretManager.exe";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("setlocal");
            sb.AppendLine("set \"APP_DIR=" + app + "\"");
            sb.AppendLine("set \"SRC_DIR=" + src + "\"");
            sb.AppendLine("set \"EXTRACT_ROOT=" + ext + "\"");
            sb.AppendLine("set \"BAK_DIR=" + bak + "\"");
            sb.AppendLine("set \"LOGS_DIR=" + logs + "\"");
            sb.AppendLine("set \"LOG_FILE=" + logFile + "\"");
            sb.AppendLine("set \"MARKER_FILE=" + marker + "\"");
            sb.AppendLine("set \"TARGET_TAG=" + tag + "\"");
            sb.AppendLine("if not exist \"%LOGS_DIR%\" mkdir \"%LOGS_DIR%\" >nul 2>nul");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [START] Updating to %TARGET_TAG% (PID " + pid + ")");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [WAIT_EXIT] Waiting for process exit");
            sb.AppendLine("set /a tries=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq " + pid + "\" 2>nul | find \"" + pid + "\" >nul");
            sb.AppendLine("if errorlevel 1 goto waitdone");
            sb.AppendLine("set /a tries+=1");
            sb.AppendLine("if %tries% geq 30 goto abort_timeout");
            sb.AppendLine("timeout /t 1 /nobreak >nul");
            sb.AppendLine("goto waitloop");
            sb.AppendLine(":waitdone");
            sb.AppendLine("timeout /t 1 /nobreak >nul");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [BACKUP] Copying files to \"%BAK_DIR%\"");
            sb.AppendLine("mkdir \"%BAK_DIR%\" >nul 2>nul");
            sb.AppendLine("for %%F in (" + backupFiles + ") do (");
            sb.AppendLine("  if exist \"%APP_DIR%\\%%F\" (");
            sb.AppendLine("    copy /Y \"%APP_DIR%\\%%F\" \"%BAK_DIR%\\%%F\" >nul");
            sb.AppendLine("    if errorlevel 1 goto backup_failed");
            sb.AppendLine("    if not exist \"%BAK_DIR%\\%%F\" goto backup_failed");
            sb.AppendLine("  )");
            sb.AppendLine(")");
            sb.AppendLine("if not exist \"%BAK_DIR%\\ZapretManager.exe\" goto backup_failed");
            if (backupRequiresDll)
                sb.AppendLine("if not exist \"%BAK_DIR%\\ZapretManager.dll\" goto backup_failed");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [BACKUP_OK] All core files backed up");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [COPY] Deploying new files from \"%SRC_DIR%\"");
            sb.AppendLine("xcopy /E /Y /Q \"%SRC_DIR%\\*\" \"%APP_DIR%\\\" >nul");
            sb.AppendLine("if errorlevel 1 goto rollback");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [VERIFY] Checking all required runtime files");
            sb.AppendLine("for %%F in (" + coreFiles + ") do (");
            sb.AppendLine("  if not exist \"%APP_DIR%\\%%F\" goto rollback");
            sb.AppendLine("  for %%S in (\"%APP_DIR%\\%%F\") do if %%~zS LEQ 0 goto rollback");
            sb.AppendLine(")");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [VERIFY_OK] " + (isPortable ? "Portable EXE verified" : "All 4 files verified"));
            sb.AppendLine(">\"%MARKER_FILE%\" echo %BAK_DIR%");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [LAUNCH] Starting updated ZapretManager.exe");
            sb.AppendLine("start \"\" \"%APP_DIR%\\ZapretManager.exe\"");
            sb.AppendLine("timeout /t 4 /nobreak >nul");
            sb.AppendLine("tasklist /FI \"IMAGENAME eq ZapretManager.exe\" 2>nul | find /I \"ZapretManager.exe\" >nul");
            sb.AppendLine("if errorlevel 1 goto launch_failed");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [LAUNCH_OK] Updated version is running");
            sb.AppendLine("rmdir /S /Q \"%BAK_DIR%\" >nul 2>nul");
            sb.AppendLine("rmdir /S /Q \"%EXTRACT_ROOT%\" >nul 2>nul");
            sb.AppendLine("if exist \"%MARKER_FILE%\" del \"%MARKER_FILE%\" >nul 2>nul");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [DONE] Update completed cleanly");
            sb.AppendLine("del \"%~f0\" >nul 2>nul");
            sb.AppendLine("exit /b 0");
            sb.AppendLine(":launch_failed");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [LAUNCH_FAIL] New process exited early, rolling back");
            sb.AppendLine(":rollback");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [ROLLBACK] Restoring backup from \"%BAK_DIR%\"");
            sb.AppendLine("xcopy /E /Y /Q \"%BAK_DIR%\\*\" \"%APP_DIR%\\\" >nul");
            sb.AppendLine("if errorlevel 1 goto rollback_failed");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [ROLLBACK_DONE] Previous version restored");
            sb.AppendLine("rmdir /S /Q \"%BAK_DIR%\" >nul 2>nul");
            sb.AppendLine("if exist \"%MARKER_FILE%\" del \"%MARKER_FILE%\" >nul 2>nul");
            sb.AppendLine("goto finish_restore");
            sb.AppendLine(":rollback_failed");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [ROLLBACK_ERR] Backup restore failed, keeping \"%BAK_DIR%\"");
            sb.AppendLine("goto finish_restore");
            sb.AppendLine(":backup_failed");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [BACKUP_FAIL] Backup incomplete, aborting update");
            sb.AppendLine("rmdir /S /Q \"%BAK_DIR%\" >nul 2>nul");
            sb.AppendLine("goto finish_restore");
            sb.AppendLine(":abort_timeout");
            sb.AppendLine(">>\"%LOG_FILE%\" echo [%DATE% %TIME%] [TIMEOUT] Old process did not exit within 30s");
            sb.AppendLine("rmdir /S /Q \"%EXTRACT_ROOT%\" >nul 2>nul");
            sb.AppendLine("del \"%~f0\" >nul 2>nul");
            sb.AppendLine("exit /b 1");
            sb.AppendLine(":finish_restore");
            sb.AppendLine("rmdir /S /Q \"%EXTRACT_ROOT%\" >nul 2>nul");
            sb.AppendLine("if exist \"%APP_DIR%\\ZapretManager.exe\" start \"\" \"%APP_DIR%\\ZapretManager.exe\"");
            sb.AppendLine("del \"%~f0\" >nul 2>nul");
            sb.AppendLine("exit /b 1");
            return sb.ToString();
        }

        public static void CleanupPendingUpdateBackups()
        {
            try
            {
                string fullRoot = Path.GetFullPath(UpdateBackupRoot).TrimEnd('\\') + Path.DirectorySeparatorChar;
                string marker = PendingBackupMarkerPath;
                if (File.Exists(marker))
                {
                    try
                    {
                        string rawTarget = (File.ReadAllText(marker, Encoding.UTF8) ?? "").Trim();
                        if (!string.IsNullOrEmpty(rawTarget))
                        {
                            string fullTarget = Path.GetFullPath(rawTarget);
                            if (fullTarget.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) && Directory.Exists(fullTarget))
                                Directory.Delete(fullTarget, true);
                        }
                    }
                    catch { }
                    try { File.Delete(marker); } catch { }
                }

                if (Directory.Exists(UpdateBackupRoot))
                {
                    DateTime cutoff = DateTime.UtcNow.AddHours(-24);
                    foreach (string dir in Directory.GetDirectories(UpdateBackupRoot))
                    {
                        try
                        {
                            if (Directory.GetLastWriteTimeUtc(dir) < cutoff)
                                Directory.Delete(dir, true);
                        }
                        catch { }
                    }
                }
            }
            catch { }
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
