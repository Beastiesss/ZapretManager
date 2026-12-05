using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretManager
{
    public sealed class ZapretVersionInfo
    {
        public string DisplayName;
        public string Version;
        public string Path;
        public bool IsManaged;
        public bool IsLocalAdjacent;
        public int StrategyCount;
        public DateTime AddedAt;

        public bool IsActive
        {
            get
            {
                return !string.IsNullOrEmpty(Zapret.Root) &&
                       string.Equals(Zapret.NormalizeDir(Path), Zapret.NormalizeDir(Zapret.Root), StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    public sealed class GitHubReleaseInfo
    {
        public string TagName;
        public string CleanVersion;
        public string HtmlUrl;
        public string ZipDownloadUrl;
        public string ZipFileName;
        public string ExpectedSha256;
        public long ExpectedSize;
        public DateTime PublishedAt;
    }

    /// <summary>
    /// Независимый менеджер версий zapret-discord-youtube (Flowseal):
    /// хранение версий в %LocalAppData%\ZapretManager\versions\, импорт из архивов (.zip/.rar/.7z) и папок,
    /// переключение активной версии и автообновление напрямую с GitHub Releases.
    /// </summary>
    public static class VersionManager
    {
        const string ExternalVersionsKey = "ExternalVersions";

        public static string ResolveInitialRoot()
        {
            string saved = Settings.Get("ActiveVersionPath", "");
            if (!string.IsNullOrEmpty(saved) && IsValidZapretFolder(saved))
                return Zapret.NormalizeDir(saved);

            if (IsValidZapretFolder(Zapret.AppBaseDir))
                return Zapret.NormalizeDir(Zapret.AppBaseDir);

            List<ZapretVersionInfo> all = ListVersions();
            if (all.Count > 0)
                return Zapret.NormalizeDir(all[0].Path);

            return "";
        }

        public static bool IsValidZapretFolder(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
            try
            {
                string winws1 = Path.Combine(dir, "bin", "winws.exe");
                string winws2 = Path.Combine(dir, "bin", "winws2.exe");
                if (!File.Exists(winws1) && !File.Exists(winws2)) return false;
                foreach (string f in Directory.GetFiles(dir, "*.bat"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    if (!n.StartsWith("service", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }
            return false;
        }

        public static string ReadVersionFromFolder(string dir)
        {
            try
            {
                string f = Path.Combine(dir, "service.bat");
                if (File.Exists(f))
                {
                    Match m = Regex.Match(File.ReadAllText(f), "set \"LOCAL_VERSION=([^\"]+)\"");
                    if (m.Success) return m.Groups[1].Value.Trim();
                }
            }
            catch { }

            string trimmed = dir.TrimEnd('\\', '/');
            string folderName = Path.GetFileName(trimmed);
            Match fm = Regex.Match(folderName ?? "", @"(\d+\.\d+(?:\.\d+)*)");
            if (fm.Success) return fm.Groups[1].Value;
            return string.IsNullOrEmpty(folderName) ? "?" : folderName;
        }

        static int CountStrategies(string dir)
        {
            int count = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.bat"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    if (!n.StartsWith("service", StringComparison.OrdinalIgnoreCase))
                        count++;
                }
            }
            catch { }
            return count;
        }

        public static List<ZapretVersionInfo> ListVersions()
        {
            List<ZapretVersionInfo> list = new List<ZapretVersionInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Управляемые версии в %LocalAppData%\ZapretManager\versions\
            try
            {
                if (Directory.Exists(Zapret.VersionsDir))
                {
                    foreach (string sub in Directory.GetDirectories(Zapret.VersionsDir))
                    {
                        string norm = Zapret.NormalizeDir(sub);
                        if (!IsValidZapretFolder(norm) || !seen.Add(norm)) continue;
                        string ver = ReadVersionFromFolder(norm);
                        string folderName = Path.GetFileName(norm.TrimEnd('\\'));
                        list.Add(new ZapretVersionInfo
                        {
                            DisplayName = "zapret " + ver + (string.Equals(folderName, "zapret-" + ver, StringComparison.OrdinalIgnoreCase) ? "" : " (" + folderName + ")"),
                            Version = ver,
                            Path = norm,
                            IsManaged = true,
                            IsLocalAdjacent = false,
                            StrategyCount = CountStrategies(norm),
                            AddedAt = Directory.GetCreationTime(norm)
                        });
                    }
                }
            }
            catch { }

            // 2. Локальная папка рядом с ZapretManager.exe (обратная совместимость)
            string localNorm = Zapret.NormalizeDir(Zapret.AppBaseDir);
            if (IsValidZapretFolder(localNorm) && seen.Add(localNorm))
            {
                string ver = ReadVersionFromFolder(localNorm);
                list.Add(new ZapretVersionInfo
                {
                    DisplayName = "zapret " + ver + " (локальная папка)",
                    Version = ver,
                    Path = localNorm,
                    IsManaged = false,
                    IsLocalAdjacent = true,
                    StrategyCount = CountStrategies(localNorm),
                    AddedAt = Directory.GetCreationTime(localNorm)
                });
            }

            // 3. Внешние подключённые папки
            foreach (string ext in LoadExternalPaths())
            {
                string norm = Zapret.NormalizeDir(ext);
                if (!IsValidZapretFolder(norm) || !seen.Add(norm)) continue;
                string ver = ReadVersionFromFolder(norm);
                list.Add(new ZapretVersionInfo
                {
                    DisplayName = "zapret " + ver + " (внешняя)",
                    Version = ver,
                    Path = norm,
                    IsManaged = false,
                    IsLocalAdjacent = false,
                    StrategyCount = CountStrategies(norm),
                    AddedAt = Directory.GetCreationTime(norm)
                });
            }

            list.Sort((a, b) => CompareVersions(b.Version, a.Version));
            return list;
        }

        public static void SelectVersion(ZapretVersionInfo ver)
        {
            if (ver == null || !IsValidZapretFolder(ver.Path))
                throw new InvalidOperationException("Выбранная папка не содержит корректной версии Zapret.");
            Zapret.SetActiveRoot(ver.Path);
            Log.Write("Активная версия Zapret: " + ver.DisplayName + " (" + ver.Path + ")", LogKind.Ok);
        }

        public static ZapretVersionInfo ImportFromArchive(string archivePath, Action<string> status = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
                throw new FileNotFoundException("Архив не найден.", archivePath);

            string ext = Path.GetExtension(archivePath).ToLowerInvariant();
            string tempDir = Path.Combine(Path.GetTempPath(), "zapret_import_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                if (status != null) status("Распаковка архива…");
                if (ext == ".zip")
                {
                    ZipFile.ExtractToDirectory(archivePath, tempDir, true);
                }
                else if (ext == ".rar" || ext == ".7z")
                {
                    ExtractWithSystemTar(archivePath, tempDir);
                }
                else
                {
                    throw new NotSupportedException("Неподдерживаемый формат архива: " + ext + ". Скачайте .zip архив со страницы релизов Flowseal.");
                }

                string detectedRoot = FindZapretRootInTree(tempDir, 3);
                if (detectedRoot == null)
                    throw new InvalidOperationException("В архиве не найдена структура zapret-discord-youtube (отсутствует bin\\winws2.exe / bin\\winws.exe или файлы general*.bat).");

                if (status != null) status("Установка версии…");
                return InstallManagedCopy(detectedRoot);
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
        }

        public static ZapretVersionInfo ImportFromFolder(string sourceFolder, bool copyToManaged = true)
        {
            if (string.IsNullOrWhiteSpace(sourceFolder) || !Directory.Exists(sourceFolder))
                throw new DirectoryNotFoundException("Папка не найдена.");

            string detectedRoot = FindZapretRootInTree(sourceFolder, 2);
            if (detectedRoot == null)
                throw new InvalidOperationException("В выбранной папке не найден zapret-discord-youtube (нужны bin\\winws2.exe или bin\\winws.exe и general*.bat).");

            if (copyToManaged)
                return InstallManagedCopy(detectedRoot);

            string norm = Zapret.NormalizeDir(detectedRoot);
            AddExternalPath(norm);
            string ver = ReadVersionFromFolder(norm);
            ZapretVersionInfo info = new ZapretVersionInfo
            {
                DisplayName = "zapret " + ver + " (внешняя)",
                Version = ver,
                Path = norm,
                IsManaged = false,
                IsLocalAdjacent = false,
                StrategyCount = CountStrategies(norm),
                AddedAt = DateTime.Now
            };
            Log.Write("Подключена внешняя версия Zapret: " + norm, LogKind.Ok);
            return info;
        }

        public static bool DeleteVersion(ZapretVersionInfo ver)
        {
            if (ver == null) return false;
            if (ver.IsLocalAdjacent)
            {
                Log.Write("Локальную папку рядом с программой удалить из менеджера нельзя.", LogKind.Warn);
                return false;
            }

            bool wasActive = ver.IsActive;
            try
            {
                if (ver.IsManaged && Directory.Exists(ver.Path))
                {
                    Directory.Delete(ver.Path, true);
                    Log.Write("Удалена версия Zapret: " + ver.DisplayName, LogKind.Ok);
                }
                else
                {
                    RemoveExternalPath(ver.Path);
                    Log.Write("Отключена внешняя версия Zapret: " + ver.DisplayName, LogKind.Ok);
                }

                if (wasActive)
                {
                    List<ZapretVersionInfo> rest = ListVersions();
                    Zapret.SetActiveRoot(rest.Count > 0 ? rest[0].Path : "");
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Не удалось удалить версию: " + ex.Message, LogKind.Err);
                return false;
            }
        }

        public static async Task<GitHubReleaseInfo> GetLatestReleaseAsync(CancellationToken token = default)
        {
            string json = await GitHubApiHelper.GetCachedJsonAsync(
                Zapret.LatestReleaseApiUrl,
                "flowseal_latest",
                "ZapretManager/" + SelfUpdater.CurrentVersion,
                token).ConfigureAwait(false);

            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                JsonElement root = doc.RootElement;
                string tag = root.TryGetProperty("tag_name", out JsonElement tEl) ? (tEl.GetString() ?? "") : "";
                string htmlUrl = root.TryGetProperty("html_url", out JsonElement hEl) ? (hEl.GetString() ?? Zapret.DownloadUrl) : Zapret.DownloadUrl;
                string zipball = root.TryGetProperty("zipball_url", out JsonElement zbEl) ? (zbEl.GetString() ?? "") : "";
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
                            if (name.IndexOf("zapret", StringComparison.OrdinalIgnoreCase) >= 0)
                                break;
                        }
                    }
                }

                if (string.IsNullOrEmpty(zipUrl) && !string.IsNullOrEmpty(zipball))
                {
                    zipUrl = zipball;
                    zipName = "zapret-" + tag + ".zip";
                }

                return new GitHubReleaseInfo
                {
                    TagName = tag,
                    CleanVersion = tag.TrimStart('v', 'V').Trim(),
                    HtmlUrl = htmlUrl,
                    ZipDownloadUrl = zipUrl,
                    ZipFileName = zipName ?? ("zapret-" + tag + ".zip"),
                    ExpectedSha256 = sha256,
                    ExpectedSize = expectedSize,
                    PublishedAt = pub
                };
            }
        }

        public static async Task<ZapretVersionInfo> DownloadAndInstallLatestAsync(
            IProgress<int> progress = null,
            Action<string> status = null,
            CancellationToken token = default)
        {
            if (status != null) status("Запрос последнего релиза с GitHub…");
            GitHubReleaseInfo rel = await GetLatestReleaseAsync(token).ConfigureAwait(false);
            if (string.IsNullOrEmpty(rel.ZipDownloadUrl))
                throw new InvalidOperationException("В последнем релизе на GitHub не найден .zip архив для скачивания.");

            string tempZip = Path.Combine(Path.GetTempPath(), "zapret_release_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                if (status != null) status("Скачивание " + rel.ZipFileName + "…");
                using (HttpClientHandler handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = true })
                using (HttpClient client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromMinutes(3);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretManager/2.0");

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
                                {
                                    int pct = (int)Math.Min(100, (readTotal * 100L) / total.Value);
                                    progress.Report(pct);
                                }
                            }
                        }
                    }
                }

                if (progress != null) progress.Report(100);
                if (status != null) status("Проверка целостности и SHA-256…");
                GitHubApiHelper.VerifyDownloadedZip(tempZip, rel.ExpectedSha256, rel.ExpectedSize, requireManagerBinaries: false);
                ZapretVersionInfo installed = ImportFromArchive(tempZip, status);
                SelectVersion(installed);
                Log.Write("Автообновление завершено: установлена версия " + installed.Version, LogKind.Ok);
                return installed;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        public static bool IsNewerVersion(string remoteVersion, string localVersion)
        {
            if (string.IsNullOrWhiteSpace(remoteVersion)) return false;
            if (string.IsNullOrWhiteSpace(localVersion) || localVersion == "?" || localVersion == "не выбрана") return true;
            return CompareVersions(remoteVersion, localVersion) > 0;
        }

        public static int CompareVersions(string a, string b)
        {
            string ca = (a ?? "").TrimStart('v', 'V').Trim();
            string cb = (b ?? "").TrimStart('v', 'V').Trim();
            Version va, vb;
            if (Version.TryParse(NormalizeVerString(ca), out va) && Version.TryParse(NormalizeVerString(cb), out vb))
                return va.CompareTo(vb);
            return string.Compare(ca, cb, StringComparison.OrdinalIgnoreCase);
        }

        static string NormalizeVerString(string v)
        {
            Match m = Regex.Match(v ?? "", @"^\d+(?:\.\d+){1,3}");
            return m.Success ? m.Value : v;
        }

        static ZapretVersionInfo InstallManagedCopy(string sourceRoot)
        {
            Directory.CreateDirectory(Zapret.VersionsDir);
            string ver = ReadVersionFromFolder(sourceRoot);
            string safeVer = Regex.Replace(ver, @"[^a-zA-Z0-9._-]", "_");
            if (string.IsNullOrEmpty(safeVer)) safeVer = DateTime.Now.ToString("yyyyMMdd-HHmmss");

            string baseName = "zapret-" + safeVer;
            string destDir = Path.Combine(Zapret.VersionsDir, baseName);
            int suffix = 2;
            while (Directory.Exists(destDir))
            {
                destDir = Path.Combine(Zapret.VersionsDir, baseName + "-" + suffix);
                suffix++;
            }

            string previousRoot = Zapret.HasActiveVersion ? Zapret.Root : null;
            CopyDirectory(sourceRoot, destDir);
            string norm = Zapret.NormalizeDir(destDir);
            if (!string.IsNullOrEmpty(previousRoot))
                ProfileManager.MigrateUserLists(previousRoot, norm);
            Log.Write("Версия Zapret " + ver + " добавлена в " + norm, LogKind.Ok);
            return new ZapretVersionInfo
            {
                DisplayName = "zapret " + ver,
                Version = ver,
                Path = norm,
                IsManaged = true,
                IsLocalAdjacent = false,
                StrategyCount = CountStrategies(norm),
                AddedAt = DateTime.Now
            };
        }

        static string FindZapretRootInTree(string dir, int maxDepth)
        {
            if (IsValidZapretFolder(dir)) return dir;
            if (maxDepth <= 0) return null;
            try
            {
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string found = FindZapretRootInTree(sub, maxDepth - 1);
                    if (found != null) return found;
                }
            }
            catch { }
            return null;
        }

        static void ExtractWithSystemTar(string archivePath, string destDir)
        {
            string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
            if (!File.Exists(tar))
                throw new NotSupportedException("Системная утилита tar.exe не найдена. Используйте .zip архив с GitHub Releases.");
            string output;
            int code = Sys.Run(tar, "-xf \"" + archivePath + "\" -C \"" + destDir + "\"", out output, 60000);
            if (code != 0)
                throw new InvalidOperationException("Не удалось распаковать архив (" + Path.GetExtension(archivePath) + "). Скачайте .zip архив с GitHub.\n" + output);
        }

        static void CopyDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                File.Copy(file, Path.Combine(destDir, name), true);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
            {
                string name = Path.GetFileName(sub);
                CopyDirectory(sub, Path.Combine(destDir, name));
            }
        }

        static List<string> LoadExternalPaths()
        {
            List<string> list = new List<string>();
            string raw = Settings.Get(ExternalVersionsKey, "");
            if (string.IsNullOrWhiteSpace(raw)) return list;
            foreach (string p in raw.Split('|'))
            {
                string t = p.Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list;
        }

        static void AddExternalPath(string normPath)
        {
            List<string> list = LoadExternalPaths();
            foreach (string p in list)
                if (string.Equals(Zapret.NormalizeDir(p), normPath, StringComparison.OrdinalIgnoreCase))
                    return;
            list.Add(normPath);
            Settings.Set(ExternalVersionsKey, string.Join("|", list));
        }

        static void RemoveExternalPath(string normPath)
        {
            List<string> list = LoadExternalPaths();
            list.RemoveAll(p => string.Equals(Zapret.NormalizeDir(p), normPath, StringComparison.OrdinalIgnoreCase));
            Settings.Set(ExternalVersionsKey, string.Join("|", list));
        }
    }
}
