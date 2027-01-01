using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace YTDLPPortable
{
    public class YtDlpService
    {
        private const string GitHubLatestReleaseApi = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest";
        private const string FfmpegLatestReleaseApi = "https://api.github.com/repos/yt-dlp/FFmpeg-Builds/releases/latest";
        private const string FfmpegFallbackZipUrl = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";
        private const string DenoLatestReleaseApi = "https://api.github.com/repos/denoland/deno/releases/latest";
        private const string DenoFallbackZipUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";
        private const string ConfigFileName = "mixtape.config.json";
        private const string LegacyConfigFileName = "ytdlp-portable.config.json";

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            ServicePointManager.SecurityProtocol =
                SecurityProtocolType.Tls12 |
                (SecurityProtocolType)3072 |
                (SecurityProtocolType)12288; // TLS 1.2 / 1.3 when supported
            HttpClientHandler handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            HttpClient client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(45);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mixtape/1.3");
            return client;
        }

        public string AppDir
        {
            get
            {
                string asmLoc = typeof(YtDlpService).Assembly.Location;
                if (!string.IsNullOrEmpty(asmLoc))
                {
                    return Path.GetDirectoryName(asmLoc).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }
                return AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
        }

        public string YtDlpPath
        {
            get { return Path.Combine(AppDir, "yt-dlp.exe"); }
        }

        public string InternalDir
        {
            get { return Path.Combine(AppDir, "_internal"); }
        }

        public string DefaultOutputDir
        {
            get { return Path.Combine(AppDir, "Descargas"); }
        }

        public string ConfigPath
        {
            get { return Path.Combine(AppDir, ConfigFileName); }
        }

        public bool HasYtDlp
        {
            get { return File.Exists(YtDlpPath); }
        }

        public bool UsesOnedirLayout
        {
            get { return Directory.Exists(InternalDir); }
        }

        public string ResolveFfmpegLocation(out string sourceLabel)
        {
            string subFfmpeg = Path.Combine(AppDir, "ffmpeg");
            if (File.Exists(Path.Combine(subFfmpeg, "ffmpeg.exe")))
            {
                sourceLabel = "Portable (./ffmpeg)";
                return subFfmpeg;
            }
            if (File.Exists(Path.Combine(AppDir, "ffmpeg.exe")))
            {
                sourceLabel = "Portable (raíz)";
                return AppDir;
            }
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] parts = pathEnv.Split(Path.PathSeparator);
            for (int i = 0; i < parts.Length; i++)
            {
                string dir = parts[i].Trim();
                if (dir.Length == 0) continue;
                try
                {
                    if (File.Exists(Path.Combine(dir, "ffmpeg.exe")))
                    {
                        sourceLabel = "Sistema (PATH)";
                        return null;
                    }
                }
                catch { }
            }
            sourceLabel = "No encontrado";
            return null;
        }

        public string ResolveJsRuntimeFlag(out string runtimeLabel)
        {
            string localDeno = Path.Combine(AppDir, "deno.exe");
            if (File.Exists(localDeno))
            {
                runtimeLabel = "Deno portable";
                return string.Format("--js-runtimes \"deno:{0}\"", EscapeArg(localDeno));
            }
            if (ExistsOnPath("deno.exe"))
            {
                runtimeLabel = "Deno (PATH)";
                return "--js-runtimes deno";
            }
            if (ExistsOnPath("node.exe"))
            {
                runtimeLabel = "Node (PATH)";
                return "--js-runtimes node";
            }
            runtimeLabel = "No encontrado";
            return null;
        }

        private static bool ExistsOnPath(string exeName)
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] parts = pathEnv.Split(Path.PathSeparator);
            for (int i = 0; i < parts.Length; i++)
            {
                string dir = parts[i].Trim();
                if (dir.Length == 0) continue;
                try
                {
                    if (File.Exists(Path.Combine(dir, exeName))) return true;
                }
                catch { }
            }
            return false;
        }

        public void CleanupLeftoverUpdateArtifacts()
        {
            TryDeleteDirectory(Path.Combine(AppDir, ".update_staging"));
            TryDeleteDirectory(Path.Combine(AppDir, "_internal.bak"));
            TryDeleteFile(Path.Combine(AppDir, "yt-dlp.exe.bak"));
        }

        public AppConfig LoadConfig()
        {
            AppConfig config = new AppConfig();
            config.OutputDir = DefaultOutputDir;
            try
            {
                string cfg = File.Exists(ConfigPath) ? ConfigPath : Path.Combine(AppDir, LegacyConfigFileName);
                if (!File.Exists(cfg)) return config;
                string json = File.ReadAllText(cfg, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict != null)
                {
                    if (dict.ContainsKey("outputDir") && dict["outputDir"] != null)
                    {
                        string raw = dict["outputDir"].ToString().Trim();
                        if (!string.IsNullOrEmpty(raw))
                        {
                            config.OutputDir = !Path.IsPathRooted(raw)
                                ? Path.GetFullPath(Path.Combine(AppDir, raw))
                                : raw;
                        }
                    }
                    if (dict.ContainsKey("autoMoveEnabled") && dict["autoMoveEnabled"] != null)
                    {
                        bool b;
                        if (bool.TryParse(Convert.ToString(dict["autoMoveEnabled"], CultureInfo.InvariantCulture), out b))
                        {
                            config.AutoMoveEnabled = b;
                        }
                    }
                    if (dict.ContainsKey("autoMoveDir") && dict["autoMoveDir"] != null)
                    {
                        config.AutoMoveDir = dict["autoMoveDir"].ToString().Trim();
                    }
                    if (dict.ContainsKey("normalizeTagsEnabled") && dict["normalizeTagsEnabled"] != null)
                    {
                        bool b;
                        if (bool.TryParse(Convert.ToString(dict["normalizeTagsEnabled"], CultureInfo.InvariantCulture), out b))
                        {
                            config.NormalizeTagsEnabled = b;
                        }
                    }
                }
            }
            catch { }
            return config;
        }

        public void SaveConfig(AppConfig config)
        {
            if (config == null) return;
            try
            {
                string outputDir = string.IsNullOrWhiteSpace(config.OutputDir) ? DefaultOutputDir : config.OutputDir;
                string fullOut = Path.GetFullPath(outputDir).TrimEnd('\\');
                string fullApp = Path.GetFullPath(AppDir).TrimEnd('\\');
                string stored = fullOut;
                // Keep path relative if inside pendrive folder so drive letter changes don't break it
                if (fullOut.StartsWith(fullApp + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    stored = fullOut.Substring(fullApp.Length + 1);
                }
                else if (string.Equals(fullOut, DefaultOutputDir, StringComparison.OrdinalIgnoreCase))
                {
                    stored = "Descargas";
                }

                Dictionary<string, object> dict = new Dictionary<string, object>();
                dict["outputDir"] = stored;
                dict["autoMoveEnabled"] = config.AutoMoveEnabled;
                dict["autoMoveDir"] = config.AutoMoveDir ?? string.Empty;
                dict["normalizeTagsEnabled"] = config.NormalizeTagsEnabled;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(ConfigPath, ser.Serialize(dict), Encoding.UTF8);
            }
            catch { }
        }

        public string LoadOutputDirectory()
        {
            return LoadConfig().OutputDir;
        }

        public void SaveOutputDirectory(string outputDir)
        {
            AppConfig cfg = LoadConfig();
            cfg.OutputDir = outputDir;
            SaveConfig(cfg);
        }

        public Task<string> GetInstalledVersionAsync()
        {
            return Task.Run(delegate
            {
                if (!HasYtDlp) return null;
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = YtDlpPath,
                        Arguments = "--version",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                        StandardOutputEncoding = Encoding.UTF8
                    };
                    using (Process p = Process.Start(psi))
                    {
                        string output = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(15000);
                        if (p.ExitCode == 0 && !string.IsNullOrWhiteSpace(output))
                        {
                            return output.Trim();
                        }
                    }
                }
                catch { }
                return null;
            });
        }

        public async Task<UpdateCheckResult> CheckForUpdateAsync(string currentVersion)
        {
            if (string.IsNullOrWhiteSpace(currentVersion))
            {
                currentVersion = await GetInstalledVersionAsync();
            }

            HttpResponseMessage resp = await Http.GetAsync(GitHubLatestReleaseApi);
            resp.EnsureSuccessStatusCode();
            string body = await resp.Content.ReadAsStringAsync();

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(body);

            string latestTag = GetString(root, "tag_name");
            if (string.IsNullOrWhiteSpace(latestTag))
            {
                throw new InvalidOperationException("No se pudo leer la versión más reciente desde GitHub.");
            }

            bool preferZip = UsesOnedirLayout;
            string desiredAsset = preferZip ? "yt-dlp_win.zip" : "yt-dlp.exe";
            string fallbackAsset = "yt-dlp.exe";

            string downloadUrl = null;
            string selectedAssetName = null;
            string digest = null;
            long size = 0;
            string shaUrl = null;

            object[] assets = GetArray(root, "assets");
            if (assets != null)
            {
                for (int i = 0; i < assets.Length; i++)
                {
                    Dictionary<string, object> asset = assets[i] as Dictionary<string, object>;
                    if (asset == null) continue;
                    string name = GetString(asset, "name");
                    if (string.Equals(name, "SHA2-256SUMS", StringComparison.OrdinalIgnoreCase))
                    {
                        shaUrl = GetString(asset, "browser_download_url");
                    }
                    if (string.Equals(name, desiredAsset, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedAssetName = name;
                        downloadUrl = GetString(asset, "browser_download_url");
                        digest = GetString(asset, "digest");
                        size = GetLong(asset, "size");
                    }
                }
                if (downloadUrl == null)
                {
                    for (int i = 0; i < assets.Length; i++)
                    {
                        Dictionary<string, object> asset = assets[i] as Dictionary<string, object>;
                        if (asset == null) continue;
                        string name = GetString(asset, "name");
                        if (string.Equals(name, fallbackAsset, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedAssetName = name;
                            downloadUrl = GetString(asset, "browser_download_url");
                            digest = GetString(asset, "digest");
                            size = GetLong(asset, "size");
                            break;
                        }
                    }
                }
            }

            bool isNewer = IsVersionNewer(currentVersion, latestTag);

            return new UpdateCheckResult
            {
                CurrentVersion = currentVersion ?? "Desconocida",
                LatestVersion = latestTag,
                UpdateAvailable = isNewer,
                AssetName = selectedAssetName,
                DownloadUrl = downloadUrl,
                Sha256SumsUrl = shaUrl,
                ExpectedDigest = digest,
                AssetSize = size,
                IsZipPackage = selectedAssetName != null && selectedAssetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            };
        }

        public async Task<string> DownloadAndApplyUpdateAsync(
            UpdateCheckResult update,
            IProgress<UpdateProgressInfo> progress,
            CancellationToken ct)
        {
            if (update == null || string.IsNullOrWhiteSpace(update.DownloadUrl))
            {
                throw new InvalidOperationException("No hay URL de descarga válida para la actualización.");
            }

            string stagingDir = Path.Combine(AppDir, ".update_staging");
            CleanupLeftoverUpdateArtifacts();
            Directory.CreateDirectory(stagingDir);

            try
            {
                string targetFile = Path.Combine(stagingDir, update.AssetName);
                ReportUpdate(progress, "Descargando " + update.AssetName + "...", 0, false);

                using (HttpResponseMessage resp = await Http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    resp.EnsureSuccessStatusCode();
                    long totalBytes = resp.Content.Headers.ContentLength ?? update.AssetSize;
                    using (Stream remote = await resp.Content.ReadAsStreamAsync())
                    using (FileStream local = new FileStream(targetFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
                    {
                        byte[] buffer = new byte[65536];
                        long readTotal = 0;
                        int read;
                        while ((read = await remote.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                        {
                            await local.WriteAsync(buffer, 0, read, ct);
                            readTotal += read;
                            if (totalBytes > 0)
                            {
                                double pct = (double)readTotal / totalBytes * 100.0;
                                ReportUpdate(
                                    progress,
                                    string.Format("Descargando {0} ({1:0.0} / {2:0.0} MB)...",
                                        update.AssetName,
                                        readTotal / (1024.0 * 1024.0),
                                        totalBytes / (1024.0 * 1024.0)),
                                    pct,
                                    false);
                            }
                        }
                    }
                }

                // Verify SHA-256 checksum
                ReportUpdate(progress, "Verificando integridad SHA-256...", 100, true);
                string expectedHash = ExtractSha256FromDigest(update.ExpectedDigest);
                if (string.IsNullOrEmpty(expectedHash) && !string.IsNullOrEmpty(update.Sha256SumsUrl))
                {
                    expectedHash = await FetchSha256ForAssetAsync(update.Sha256SumsUrl, update.AssetName, ct);
                }
                if (!string.IsNullOrEmpty(expectedHash))
                {
                    string actualHash = ComputeSha256(targetFile);
                    if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("La verificación SHA-256 falló. Se canceló la actualización por seguridad.");
                    }
                }

                if (update.IsZipPackage)
                {
                    ReportUpdate(progress, "Extrayendo paquete portable...", 100, true);
                    string extractDir = Path.Combine(stagingDir, "extracted");
                    ZipFile.ExtractToDirectory(targetFile, extractDir);

                    string newExe = FindFileRecursive(extractDir, "yt-dlp.exe");
                    if (string.IsNullOrEmpty(newExe))
                    {
                        throw new InvalidOperationException("El paquete descargado no contiene yt-dlp.exe.");
                    }
                    string packageRoot = Path.GetDirectoryName(newExe);
                    string newInternal = Path.Combine(packageRoot, "_internal");

                    ReportUpdate(progress, "Instalando nueva versión...", 100, true);
                    SwapPortableBinaries(newExe, Directory.Exists(newInternal) ? newInternal : null);
                }
                else
                {
                    ReportUpdate(progress, "Instalando nueva versión...", 100, true);
                    SwapPortableBinaries(targetFile, null);
                }

                string verifiedVersion = await GetInstalledVersionAsync();
                return verifiedVersion ?? update.LatestVersion;
            }
            finally
            {
                TryDeleteDirectory(stagingDir);
                TryDeleteDirectory(Path.Combine(AppDir, "_internal.bak"));
                TryDeleteFile(Path.Combine(AppDir, "yt-dlp.exe.bak"));
            }
        }

        public async Task<string> DownloadInitialYtDlpAsync(
            IProgress<UpdateProgressInfo> progress,
            CancellationToken ct)
        {
            ReportUpdate(progress, "Consultando última versión de yt-dlp en GitHub...", 0, true);
            HttpResponseMessage resp = await Http.GetAsync(GitHubLatestReleaseApi, ct);
            resp.EnsureSuccessStatusCode();
            string body = await resp.Content.ReadAsStringAsync();

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(body);

            string latestTag = GetString(root, "tag_name");
            string downloadUrl = null;
            string assetName = null;
            string shaUrl = null;
            string digest = null;
            long size = 0;

            object[] assets = GetArray(root, "assets");
            if (assets != null)
            {
                for (int i = 0; i < assets.Length; i++)
                {
                    Dictionary<string, object> asset = assets[i] as Dictionary<string, object>;
                    if (asset == null) continue;
                    string name = GetString(asset, "name");
                    if (string.Equals(name, "SHA2-256SUMS", StringComparison.OrdinalIgnoreCase))
                    {
                        shaUrl = GetString(asset, "browser_download_url");
                    }
                    if (string.Equals(name, "yt-dlp_win.zip", StringComparison.OrdinalIgnoreCase))
                    {
                        assetName = name;
                        downloadUrl = GetString(asset, "browser_download_url");
                        digest = GetString(asset, "digest");
                        size = GetLong(asset, "size");
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                throw new InvalidOperationException("No se encontró yt-dlp_win.zip en GitHub.");
            }

            UpdateCheckResult pkg = new UpdateCheckResult
            {
                CurrentVersion = null,
                LatestVersion = latestTag,
                UpdateAvailable = true,
                AssetName = assetName,
                DownloadUrl = downloadUrl,
                Sha256SumsUrl = shaUrl,
                ExpectedDigest = digest,
                AssetSize = size,
                IsZipPackage = true
            };
            return await DownloadAndApplyUpdateAsync(pkg, progress, ct);
        }

        public async Task DownloadPortableFfmpegAsync(
            IProgress<UpdateProgressInfo> progress,
            CancellationToken ct)
        {
            ReportUpdate(progress, "Consultando compilación portable de FFmpeg en GitHub...", 0, true);

            string downloadUrl = FfmpegFallbackZipUrl;
            long expectedSize = 0;
            try
            {
                using (HttpResponseMessage apiResp = await Http.GetAsync(FfmpegLatestReleaseApi, ct))
                {
                    if (apiResp.IsSuccessStatusCode)
                    {
                        string json = await apiResp.Content.ReadAsStringAsync();
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        ser.MaxJsonLength = int.MaxValue;
                        Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                        object[] assets = GetArray(root, "assets");
                        if (assets != null)
                        {
                            for (int i = 0; i < assets.Length; i++)
                            {
                                Dictionary<string, object> a = assets[i] as Dictionary<string, object>;
                                if (a == null) continue;
                                if (string.Equals(GetString(a, "name"), "ffmpeg-master-latest-win64-gpl.zip", StringComparison.OrdinalIgnoreCase))
                                {
                                    string u = GetString(a, "browser_download_url");
                                    if (!string.IsNullOrWhiteSpace(u)) downloadUrl = u;
                                    expectedSize = GetLong(a, "size");
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }

            string stagingDir = Path.Combine(AppDir, ".update_staging");
            TryDeleteDirectory(stagingDir);
            Directory.CreateDirectory(stagingDir);
            string zipPath = Path.Combine(stagingDir, "ffmpeg-win64.zip");
            string ffmpegDestDir = Path.Combine(AppDir, "ffmpeg");

            try
            {
                using (HttpResponseMessage resp = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    resp.EnsureSuccessStatusCode();
                    long totalBytes = resp.Content.Headers.ContentLength ?? expectedSize;
                    using (Stream remote = await resp.Content.ReadAsStreamAsync())
                    using (FileStream local = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
                    {
                        byte[] buffer = new byte[65536];
                        long readTotal = 0;
                        int read;
                        while ((read = await remote.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                        {
                            await local.WriteAsync(buffer, 0, read, ct);
                            readTotal += read;
                            if (totalBytes > 0)
                            {
                                double pct = (double)readTotal / totalBytes * 100.0;
                                ReportUpdate(
                                    progress,
                                    string.Format("Descargando FFmpeg ({0:0.0} / {1:0.0} MB)...",
                                        readTotal / (1024.0 * 1024.0),
                                        totalBytes / (1024.0 * 1024.0)),
                                    pct,
                                    false);
                            }
                        }
                    }
                }

                ct.ThrowIfCancellationRequested();
                ReportUpdate(progress, "Extrayendo ffmpeg.exe y ffprobe.exe...", 100, true);

                Directory.CreateDirectory(ffmpegDestDir);
                bool gotFfmpeg = false;
                bool gotFfprobe = false;

                await Task.Run(delegate
                {
                    using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                    {
                        for (int i = 0; i < archive.Entries.Count; i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            ZipArchiveEntry entry = archive.Entries[i];
                            if (string.Equals(entry.Name, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                entry.ExtractToFile(Path.Combine(ffmpegDestDir, "ffmpeg.exe"), true);
                                gotFfmpeg = true;
                            }
                            else if (string.Equals(entry.Name, "ffprobe.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                entry.ExtractToFile(Path.Combine(ffmpegDestDir, "ffprobe.exe"), true);
                                gotFfprobe = true;
                            }
                            if (gotFfmpeg && gotFfprobe) break;
                        }
                    }
                }, ct);

                if (!gotFfmpeg)
                {
                    throw new InvalidOperationException("No se encontró ffmpeg.exe dentro del archivo descargado.");
                }
            }
            finally
            {
                TryDeleteDirectory(stagingDir);
            }
        }

        public async Task DownloadPortableDenoAsync(
            IProgress<UpdateProgressInfo> progress,
            CancellationToken ct)
        {
            ReportUpdate(progress, "Consultando Deno portable en GitHub...", 0, true);

            string downloadUrl = DenoFallbackZipUrl;
            long expectedSize = 0;
            try
            {
                using (HttpResponseMessage apiResp = await Http.GetAsync(DenoLatestReleaseApi, ct))
                {
                    if (apiResp.IsSuccessStatusCode)
                    {
                        string json = await apiResp.Content.ReadAsStringAsync();
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        ser.MaxJsonLength = int.MaxValue;
                        Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                        object[] assets = GetArray(root, "assets");
                        if (assets != null)
                        {
                            for (int i = 0; i < assets.Length; i++)
                            {
                                Dictionary<string, object> a = assets[i] as Dictionary<string, object>;
                                if (a == null) continue;
                                if (string.Equals(GetString(a, "name"), "deno-x86_64-pc-windows-msvc.zip", StringComparison.OrdinalIgnoreCase))
                                {
                                    string u = GetString(a, "browser_download_url");
                                    if (!string.IsNullOrWhiteSpace(u)) downloadUrl = u;
                                    expectedSize = GetLong(a, "size");
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }

            string stagingDir = Path.Combine(AppDir, ".update_staging");
            TryDeleteDirectory(stagingDir);
            Directory.CreateDirectory(stagingDir);
            string zipPath = Path.Combine(stagingDir, "deno-win64.zip");
            string denoDest = Path.Combine(AppDir, "deno.exe");

            try
            {
                using (HttpResponseMessage resp = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    resp.EnsureSuccessStatusCode();
                    long totalBytes = resp.Content.Headers.ContentLength ?? expectedSize;
                    using (Stream remote = await resp.Content.ReadAsStreamAsync())
                    using (FileStream local = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
                    {
                        byte[] buffer = new byte[65536];
                        long readTotal = 0;
                        int read;
                        while ((read = await remote.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                        {
                            await local.WriteAsync(buffer, 0, read, ct);
                            readTotal += read;
                            if (totalBytes > 0)
                            {
                                double pct = (double)readTotal / totalBytes * 100.0;
                                ReportUpdate(
                                    progress,
                                    string.Format("Descargando Deno ({0:0.0} / {1:0.0} MB)...",
                                        readTotal / (1024.0 * 1024.0),
                                        totalBytes / (1024.0 * 1024.0)),
                                    pct,
                                    false);
                            }
                        }
                    }
                }

                ct.ThrowIfCancellationRequested();
                ReportUpdate(progress, "Extrayendo deno.exe...", 100, true);

                bool gotDeno = false;
                await Task.Run(delegate
                {
                    using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                    {
                        for (int i = 0; i < archive.Entries.Count; i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            ZipArchiveEntry entry = archive.Entries[i];
                            if (string.Equals(entry.Name, "deno.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                entry.ExtractToFile(denoDest, true);
                                gotDeno = true;
                                break;
                            }
                        }
                    }
                }, ct);

                if (!gotDeno)
                {
                    throw new InvalidOperationException("No se encontró deno.exe dentro del archivo descargado.");
                }
            }
            finally
            {
                TryDeleteDirectory(stagingDir);
            }
        }

        private void SwapPortableBinaries(string newExePath, string newInternalDir)
        {
            string exeBak = Path.Combine(AppDir, "yt-dlp.exe.bak");
            string internalBak = Path.Combine(AppDir, "_internal.bak");
            bool movedOldExe = false;
            bool movedOldInternal = false;

            try
            {
                if (File.Exists(YtDlpPath))
                {
                    File.Move(YtDlpPath, exeBak);
                    movedOldExe = true;
                }
                if (newInternalDir != null && Directory.Exists(InternalDir))
                {
                    Directory.Move(InternalDir, internalBak);
                    movedOldInternal = true;
                }

                File.Move(newExePath, YtDlpPath);
                if (newInternalDir != null)
                {
                    Directory.Move(newInternalDir, InternalDir);
                }
            }
            catch
            {
                // Rollback on failure
                try
                {
                    if (movedOldExe && !File.Exists(YtDlpPath) && File.Exists(exeBak))
                    {
                        File.Move(exeBak, YtDlpPath);
                    }
                    if (movedOldInternal && !Directory.Exists(InternalDir) && Directory.Exists(internalBak))
                    {
                        Directory.Move(internalBak, InternalDir);
                    }
                }
                catch { }
                throw;
            }
        }

        public async Task<AlbumInfo> InspectUrlAsync(string url, CancellationToken ct)
        {
            if (!HasYtDlp)
            {
                throw new FileNotFoundException("No se encontró yt-dlp.exe en la carpeta de la aplicación.", YtDlpPath);
            }

            string jsonText = await RunYtDlpJsonAsync(
                string.Format("--dump-single-json --flat-playlist --lazy-playlist --no-warnings \"{0}\"", EscapeArg(url)),
                ct);

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(jsonText);
            if (root == null)
            {
                throw new InvalidOperationException("yt-dlp no devolvió información válida para esta URL.");
            }

            AlbumInfo info = ParseAlbumFromJson(root, url);

            // Download best working cover in memory (zero temp files; try candidates from highest res down)
            List<ThumbnailCandidate> coverCandidates = BuildThumbnailCandidates(root, GetArray(root, "entries"));
            for (int i = 0; i < coverCandidates.Count; i++)
            {
                BitmapImage bmp = await FetchCoverImageAsync(coverCandidates[i].Url, ct);
                if (bmp != null)
                {
                    info.CoverUrl = coverCandidates[i].Url;
                    info.CoverResolution = coverCandidates[i].Resolution;
                    info.CoverImage = bmp;
                    break;
                }
            }

            // If it's a playlist/album and root release_year was missing, enrich quickly from track 1
            bool missingReleaseYear = string.IsNullOrWhiteSpace(GetString(root, "release_year"));
            if (info.Tracks.Count > 0 && (missingReleaseYear || LooksLikeRawYouTubeAlbumPrefix(GetString(root, "title"))))
            {
                try
                {
                    string enrichJson = await RunYtDlpJsonAsync(
                        string.Format("--dump-single-json --playlist-items 1 --no-warnings \"{0}\"", EscapeArg(url)),
                        ct);
                    Dictionary<string, object> enrichRoot = ser.Deserialize<Dictionary<string, object>>(enrichJson);
                    EnrichAlbumMetadata(info, enrichRoot);
                }
                catch
                {
                    // Enrichment is best-effort; flat metadata already succeeded
                }
            }

            return info;
        }

        private AlbumInfo ParseAlbumFromJson(Dictionary<string, object> root, string url)
        {
            AlbumInfo info = new AlbumInfo();
            info.SourceUrl = url;

            object[] entries = GetArray(root, "entries");
            bool isPlaylist = entries != null && entries.Length > 0;

            string rawTitle = FirstNonEmpty(
                GetString(root, "album"),
                GetString(root, "playlist_title"),
                GetString(root, "title")) ?? "Álbum desconocido";

            info.KindLabel = isPlaylist
                ? (rawTitle.StartsWith("Album - ", StringComparison.OrdinalIgnoreCase) ? "ÁLBUM" : "PLAYLIST")
                : "PISTA";

            info.Title = CleanAlbumTitle(rawTitle);

            string rootArtist = FirstNonEmpty(
                GetString(root, "album_artist"),
                GetString(root, "artist"),
                GetString(root, "playlist_uploader"),
                GetString(root, "channel"),
                GetString(root, "uploader"));

            info.Year = ExtractYear(
                GetString(root, "release_year"),
                GetString(root, "upload_date"));

            if (isPlaylist)
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    Dictionary<string, object> e = entries[i] as Dictionary<string, object>;
                    if (e == null) continue;

                    string tArtist = FirstNonEmpty(
                        GetString(e, "artist"),
                        GetString(e, "channel"),
                        GetString(e, "uploader"));
                    if (string.IsNullOrWhiteSpace(rootArtist) && !string.IsNullOrWhiteSpace(tArtist))
                    {
                        rootArtist = tArtist;
                    }

                    TrackItem item = new TrackItem
                    {
                        Number = i + 1,
                        Title = FirstNonEmpty(GetString(e, "title"), GetString(e, "track")) ?? ("Pista " + (i + 1)),
                        Artist = CleanArtistName(tArtist),
                        DurationSeconds = GetDouble(e, "duration"),
                        Url = FirstNonEmpty(GetString(e, "url"), GetString(e, "webpage_url")),
                        State = TrackState.Pending,
                        StatusText = "Pendiente",
                        Progress = 0
                    };
                    info.Tracks.Add(item);
                }
            }
            else
            {
                TrackItem single = new TrackItem
                {
                    Number = 1,
                    Title = FirstNonEmpty(GetString(root, "title"), GetString(root, "track")) ?? CleanAlbumTitle(rawTitle),
                    Artist = CleanArtistName(rootArtist),
                    DurationSeconds = GetDouble(root, "duration"),
                    Url = url,
                    State = TrackState.Pending,
                    StatusText = "Pendiente",
                    Progress = 0
                };
                info.Tracks.Add(single);
            }

            info.Artist = CleanArtistName(rootArtist) ?? "Desconocido";

            return info;
        }

        private class ThumbnailCandidate
        {
            public string Url;
            public string Resolution;
            public int Score;
        }

        private static List<ThumbnailCandidate> BuildThumbnailCandidates(Dictionary<string, object> root, object[] entries)
        {
            List<ThumbnailCandidate> list = new List<ThumbnailCandidate>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddThumbnailsFromArray(GetArray(root, "thumbnails"), 100000, list, seen);
            string singleThumb = GetString(root, "thumbnail");
            if (!string.IsNullOrWhiteSpace(singleThumb) && seen.Add(singleThumb))
            {
                list.Add(new ThumbnailCandidate { Url = singleThumb, Resolution = null, Score = 50000 });
            }

            if (entries != null && entries.Length > 0)
            {
                Dictionary<string, object> first = entries[0] as Dictionary<string, object>;
                if (first != null)
                {
                    AddThumbnailsFromArray(GetArray(first, "thumbnails"), 0, list, seen);
                }
            }

            list.Sort(delegate(ThumbnailCandidate a, ThumbnailCandidate b)
            {
                return b.Score.CompareTo(a.Score);
            });
            return list;
        }

        private static void AddThumbnailsFromArray(object[] thumbnails, int baseBonus, List<ThumbnailCandidate> list, HashSet<string> seen)
        {
            if (thumbnails == null) return;
            for (int i = 0; i < thumbnails.Length; i++)
            {
                Dictionary<string, object> t = thumbnails[i] as Dictionary<string, object>;
                if (t == null) continue;
                string url = GetString(t, "url");
                if (string.IsNullOrWhiteSpace(url) || !seen.Add(url)) continue;

                int w = (int)GetLong(t, "width");
                int h = (int)GetLong(t, "height");
                bool isSquare = w > 0 && w == h;
                int score = baseBonus + (w * h) + (isSquare ? 500000 : 0);
                if (url.IndexOf("maxresdefault", StringComparison.OrdinalIgnoreCase) >= 0) score += 200000;

                list.Add(new ThumbnailCandidate
                {
                    Url = url,
                    Resolution = (w > 0 && h > 0) ? string.Format("{0}×{1}", w, h) : null,
                    Score = score
                });
            }
        }

        private void EnrichAlbumMetadata(AlbumInfo info, Dictionary<string, object> root)
        {
            if (root == null) return;
            Dictionary<string, object> target = root;
            object[] entries = GetArray(root, "entries");
            if (entries != null && entries.Length > 0)
            {
                Dictionary<string, object> first = entries[0] as Dictionary<string, object>;
                if (first != null) target = first;
            }

            string betterAlbum = GetString(target, "album");
            if (!string.IsNullOrWhiteSpace(betterAlbum))
            {
                info.Title = CleanAlbumTitle(betterAlbum);
                info.KindLabel = "ÁLBUM";
            }

            string betterArtist = FirstNonEmpty(
                GetString(target, "album_artist"),
                GetString(target, "artist"),
                GetString(target, "channel"),
                GetString(target, "uploader"));
            if (!string.IsNullOrWhiteSpace(betterArtist))
            {
                info.Artist = CleanArtistName(betterArtist);
            }

            string year = ExtractYear(
                GetString(target, "release_year"),
                GetString(target, "upload_date"));
            if (!string.IsNullOrWhiteSpace(year))
            {
                info.Year = year;
            }
        }

        private async Task<BitmapImage> FetchCoverImageAsync(string imageUrl, CancellationToken ct)
        {
            try
            {
                using (HttpResponseMessage resp = await Http.GetAsync(imageUrl, ct))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync();
                    if (bytes == null || bytes.Length == 0) return null;

                    using (MemoryStream ms = new MemoryStream(bytes))
                    {
                        BitmapImage bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.DecodePixelWidth = 360;
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public async Task<int> DownloadAlbumAsync(
            AlbumInfo album,
            string outputDir,
            IProgress<DownloadProgressInfo> progress,
            Action<string> logLine,
            CancellationToken ct)
        {
            if (!HasYtDlp)
            {
                throw new FileNotFoundException("No se encontró yt-dlp.exe.", YtDlpPath);
            }
            Directory.CreateDirectory(outputDir);

            string ffmpegSrc;
            string ffmpegDir = ResolveFfmpegLocation(out ffmpegSrc);
            string jsLabel;
            string jsFlag = ResolveJsRuntimeFlag(out jsLabel);

            StringBuilder args = new StringBuilder();
            if (!string.IsNullOrEmpty(ffmpegDir))
            {
                args.AppendFormat("--ffmpeg-location \"{0}\" ", EscapeArg(ffmpegDir));
            }
            if (!string.IsNullOrEmpty(jsFlag))
            {
                args.Append(jsFlag).Append(" ");
            }

            string fixedFolderName = BuildSafeAlbumFolderName(album.Artist, album.Title, album.Year);
            string fixedFolderFull = Path.Combine(outputDir, fixedFolderName);
            Directory.CreateDirectory(fixedFolderFull);

            // --newline & --encoding utf-8 for reliable UI tracking; single fixed folder prevents compilation tracks splitting by year
            args.Append("--newline --encoding utf-8 ");
            args.Append("-x --audio-format mp3 --audio-quality 0 --format \"ba/b\" --lazy-playlist ");
            args.Append("--convert-thumbnails jpg ");
            args.Append("--ppa \"ffmpeg: -c:v mjpeg -vf crop=ih:ih\" ");
            args.Append("--embed-thumbnail --add-metadata ");
            args.Append("--autonumber-size 2 --autonumber-start 1 ");
            args.Append("--parse-metadata \"playlist_index:%(track_number)s\" ");
            args.Append("--parse-metadata \"%(album_artist,playlist_uploader,channel,uploader)s:%(album_artist)s\" ");
            args.Append("--write-thumbnail ");
            args.AppendFormat("-o \"{0}/%(autonumber)s - %(title)s.%(ext)s\" ", EscapeArg(fixedFolderName));
            args.AppendFormat("-o \"thumbnail:{0}/cover\" ", EscapeArg(fixedFolderName));
            args.AppendFormat("\"{0}\"", EscapeArg(album.SourceUrl));

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = YtDlpPath,
                Arguments = args.ToString(),
                WorkingDirectory = outputDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

            int totalTracks = Math.Max(1, album.Tracks.Count);
            int currentTrack = totalTracks == 1 ? 1 : 0;
            bool currentTrackHadError = false;
            string detectedFolder = fixedFolderFull;
            HashSet<string> playlistThumbDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Regex itemRx = new Regex(@"\[download\]\s+Downloading\s+item\s+(\d+)\s+of\s+(\d+|N/A)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
            Regex pctRx = new Regex(@"\[download\]\s+(\d+(?:\.\d+)?)%\s+of\s+([^\r\n]+)", RegexOptions.Compiled);
            Regex destRx = new Regex(@"Destination:\s+(.+\.mp3)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
            Regex alreadyRx = new Regex(@"\[download\]\s+(.+)\s+has already been downloaded", RegexOptions.Compiled | RegexOptions.IgnoreCase);
            Regex plThumbRx = new Regex(@"\[info\]\s+Writing\s+playlist\s+thumbnail\s+\d+\s+to:\s+(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

            using (Process proc = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                if (!proc.Start())
                {
                    throw new InvalidOperationException("No se pudo iniciar yt-dlp.exe.");
                }

                CancellationTokenRegistration reg = ct.Register(delegate
                {
                    KillProcessTree(proc.Id);
                });

                object sync = new object();

                Action<string, bool> handleLine = delegate(string line, bool isErr)
                {
                    if (string.IsNullOrWhiteSpace(line)) return;
                    if (logLine != null) logLine(line);

                    lock (sync)
                    {
                        Match mPlThumb = plThumbRx.Match(line);
                        if (mPlThumb.Success)
                        {
                            string thumbFile = mPlThumb.Groups[1].Value.Trim().Trim('"');
                            string fullThumb = Path.IsPathRooted(thumbFile) ? thumbFile : Path.Combine(outputDir, thumbFile);
                            string thumbDir = Path.GetDirectoryName(fullThumb);
                            if (!string.IsNullOrWhiteSpace(thumbDir))
                            {
                                playlistThumbDirs.Add(Path.GetFullPath(thumbDir).TrimEnd('\\'));
                            }
                            return;
                        }

                        Match mItem = itemRx.Match(line);
                        if (mItem.Success)
                        {
                            int idx = int.Parse(mItem.Groups[1].Value, CultureInfo.InvariantCulture);
                            int tot;
                            if (int.TryParse(mItem.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out tot))
                            {
                                totalTracks = Math.Max(1, tot);
                            }
                            else
                            {
                                totalTracks = Math.Max(totalTracks, idx);
                            }

                            if (currentTrack > 0 && currentTrack != idx)
                            {
                                progress.Report(new DownloadProgressInfo
                                {
                                    CurrentTrackIndex = currentTrack,
                                    TotalTracks = totalTracks,
                                    TrackPercent = currentTrackHadError ? 0 : 100,
                                    OverallPercent = ((double)currentTrack / totalTracks) * 100.0,
                                    TrackStateUpdate = currentTrackHadError ? TrackState.Error : TrackState.Completed,
                                    StatusMessage = string.Format("Preparando pista {0} de {1}...", idx, totalTracks)
                                });
                            }

                            currentTrack = idx;
                            currentTrackHadError = false;
                            progress.Report(new DownloadProgressInfo
                            {
                                CurrentTrackIndex = currentTrack,
                                TotalTracks = totalTracks,
                                TrackPercent = 0,
                                OverallPercent = ((double)(currentTrack - 1) / totalTracks) * 100.0,
                                TrackStateUpdate = TrackState.Downloading,
                                StatusMessage = string.Format("Obteniendo pista {0} de {1}...", currentTrack, totalTracks)
                            });
                            return;
                        }

                        Match mPct = pctRx.Match(line);
                        if (mPct.Success)
                        {
                            double pct;
                            if (double.TryParse(mPct.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out pct))
                            {
                                if (currentTrack == 0) currentTrack = 1;
                                double overall = ((currentTrack - 1) + (pct / 100.0)) / totalTracks * 100.0;
                                string rest = mPct.Groups[2].Value.Trim();
                                progress.Report(new DownloadProgressInfo
                                {
                                    CurrentTrackIndex = currentTrack,
                                    TotalTracks = totalTracks,
                                    TrackPercent = pct,
                                    OverallPercent = overall,
                                    TrackStateUpdate = TrackState.Downloading,
                                    StatusMessage = string.Format("Pista {0}/{1} · {2}% ({3})", currentTrack, totalTracks, pct.ToString("0.0", CultureInfo.InvariantCulture), rest)
                                });
                            }
                            return;
                        }

                        Match mAlready = alreadyRx.Match(line);
                        if (mAlready.Success)
                        {
                            if (currentTrack == 0) currentTrack = 1;
                            TryCaptureFolder(mAlready.Groups[1].Value.Trim(), outputDir, ref detectedFolder);
                            progress.Report(new DownloadProgressInfo
                            {
                                CurrentTrackIndex = currentTrack,
                                TotalTracks = totalTracks,
                                TrackPercent = 100,
                                OverallPercent = ((double)currentTrack / totalTracks) * 100.0,
                                TrackStateUpdate = TrackState.Skipped,
                                DetectedOutputFolder = detectedFolder,
                                StatusMessage = string.Format("Pista {0}/{1} ya existente", currentTrack, totalTracks)
                            });
                            return;
                        }

                        if (line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                        {
                            if (currentTrack == 0) currentTrack = 1;
                            currentTrackHadError = true;
                            progress.Report(new DownloadProgressInfo
                            {
                                CurrentTrackIndex = currentTrack,
                                TotalTracks = totalTracks,
                                TrackPercent = 0,
                                OverallPercent = ((double)currentTrack / totalTracks) * 100.0,
                                TrackStateUpdate = TrackState.Error,
                                StatusMessage = line.Trim()
                            });
                            return;
                        }

                        if (line.IndexOf("[ExtractAudio]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            line.IndexOf("[EmbedThumbnail]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            line.IndexOf("[Metadata]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            line.IndexOf("[ThumbnailsConvertor]", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (currentTrack == 0) currentTrack = 1;
                            Match mDest = destRx.Match(line);
                            if (mDest.Success)
                            {
                                TryCaptureFolder(mDest.Groups[1].Value.Trim(), outputDir, ref detectedFolder);
                            }
                            progress.Report(new DownloadProgressInfo
                            {
                                CurrentTrackIndex = currentTrack,
                                TotalTracks = totalTracks,
                                TrackPercent = 100,
                                OverallPercent = ((currentTrack - 0.15) / totalTracks) * 100.0,
                                TrackStateUpdate = TrackState.Processing,
                                DetectedOutputFolder = detectedFolder,
                                StatusMessage = string.Format("Convirtiendo y etiquetando pista {0}/{1}...", currentTrack, totalTracks)
                            });
                        }
                    }
                };

                Task readOut = ReadStreamLinesAsync(proc.StandardOutput, delegate(string l) { handleLine(l, false); });
                Task readErr = ReadStreamLinesAsync(proc.StandardError, delegate(string l) { handleLine(l, true); });

                await Task.WhenAll(readOut, readErr, Task.Run(delegate { proc.WaitForExit(); }));
                reg.Dispose();

                CleanupTemporaryPlaylistCoverFolders(outputDir, detectedFolder, playlistThumbDirs, logLine);

                if (proc.ExitCode == 0 && currentTrack > 0 && !currentTrackHadError)
                {
                    progress.Report(new DownloadProgressInfo
                    {
                        CurrentTrackIndex = currentTrack,
                        TotalTracks = totalTracks,
                        TrackPercent = 100,
                        OverallPercent = 100,
                        TrackStateUpdate = TrackState.Completed,
                        DetectedOutputFolder = detectedFolder,
                        StatusMessage = "Descarga completada"
                    });
                }

                return proc.ExitCode;
            }
        }

        private async Task<string> RunYtDlpJsonAsync(string arguments, CancellationToken ct)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = YtDlpPath,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

            using (Process proc = new Process { StartInfo = psi })
            {
                if (!proc.Start())
                {
                    throw new InvalidOperationException("No se pudo iniciar yt-dlp.exe.");
                }

                CancellationTokenRegistration reg = ct.Register(delegate
                {
                    KillProcessTree(proc.Id);
                });

                Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
                Task<string> errTask = proc.StandardError.ReadToEndAsync();
                await Task.Run(delegate { proc.WaitForExit(); });
                string stdout = await outTask;
                string stderr = await errTask;
                reg.Dispose();

                ct.ThrowIfCancellationRequested();

                if (proc.ExitCode != 0 && string.IsNullOrWhiteSpace(stdout))
                {
                    string msg = string.IsNullOrWhiteSpace(stderr) ? "Error desconocido de yt-dlp." : stderr.Trim();
                    throw new InvalidOperationException(msg);
                }

                return stdout;
            }
        }

        private static async Task ReadStreamLinesAsync(StreamReader reader, Action<string> onLine)
        {
            while (true)
            {
                string line = await reader.ReadLineAsync();
                if (line == null) break;
                onLine(line);
            }
        }

        private static void KillProcessTree(int pid)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "taskkill",
                    Arguments = string.Format("/PID {0} /T /F", pid),
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(3000);
                }
            }
            catch { }
        }

        private static void CleanupTemporaryPlaylistCoverFolders(
            string outputDir,
            string detectedFolder,
            HashSet<string> trackedDirs,
            Action<string> logLine)
        {
            try
            {
                string normDetected = string.IsNullOrWhiteSpace(detectedFolder)
                    ? null
                    : Path.GetFullPath(detectedFolder).TrimEnd('\\');

                HashSet<string> candidates = new HashSet<string>(trackedDirs, StringComparer.OrdinalIgnoreCase);

                if (Directory.Exists(outputDir))
                {
                    string[] subDirs = Directory.GetDirectories(outputDir, "Desconocido - *(NA)", SearchOption.TopDirectoryOnly);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        candidates.Add(Path.GetFullPath(subDirs[i]).TrimEnd('\\'));
                    }
                }

                foreach (string dir in candidates)
                {
                    if (!Directory.Exists(dir)) continue;
                    if (normDetected != null && string.Equals(dir, normDetected, StringComparison.OrdinalIgnoreCase)) continue;
                    if (DirectoryContainsAudioFiles(dir)) continue;

                    try
                    {
                        Directory.Delete(dir, true);
                        if (logLine != null)
                        {
                            logLine("[cleanup] Carpeta temporal eliminada: " + Path.GetFileName(dir));
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static bool DirectoryContainsAudioFiles(string dir)
        {
            string[] audioExts = new[] { ".mp3", ".m4a", ".opus", ".ogg", ".flac", ".wav", ".aac", ".webm" };
            string[] files = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string ext = Path.GetExtension(files[i]);
                for (int j = 0; j < audioExts.Length; j++)
                {
                    if (string.Equals(ext, audioExts[j], StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void TryCaptureFolder(string filePath, string baseOutputDir, ref string detectedFolder)
        {
            try
            {
                string full = Path.IsPathRooted(filePath) ? filePath : Path.Combine(baseOutputDir, filePath);
                string dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    detectedFolder = dir;
                }
            }
            catch { }
        }

        private static bool LooksLikeRawYouTubeAlbumPrefix(string title)
        {
            return !string.IsNullOrEmpty(title) &&
                   title.StartsWith("Album - ", StringComparison.OrdinalIgnoreCase);
        }

        private static string CleanAlbumTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "Álbum desconocido";
            string s = title.Trim();
            if (s.StartsWith("Album - ", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(8).Trim();
            }
            return s;
        }

        private static string CleanArtistName(string artist)
        {
            if (string.IsNullOrWhiteSpace(artist)) return null;
            string s = artist.Trim();
            if (s.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 8).Trim();
            }
            return s;
        }

        private static string ExtractYear(params string[] candidates)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (string.IsNullOrWhiteSpace(c)) continue;
                c = c.Trim();
                if (c.Length >= 4)
                {
                    string y = c.Substring(0, 4);
                    int parsed;
                    if (int.TryParse(y, out parsed) && parsed >= 1900 && parsed <= 2100)
                    {
                        return y;
                    }
                }
            }
            return null;
        }

        private static bool IsVersionNewer(string current, string latest)
        {
            if (string.IsNullOrWhiteSpace(latest)) return false;
            if (string.IsNullOrWhiteSpace(current)) return true;
            return string.Compare(latest.Trim(), current.Trim(), StringComparison.OrdinalIgnoreCase) > 0;
        }

        private static string ExtractSha256FromDigest(string digest)
        {
            if (string.IsNullOrWhiteSpace(digest)) return null;
            if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                return digest.Substring(7).Trim();
            }
            return null;
        }

        private async Task<string> FetchSha256ForAssetAsync(string shaUrl, string assetName, CancellationToken ct)
        {
            try
            {
                using (HttpResponseMessage resp = await Http.GetAsync(shaUrl, ct))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    string txt = await resp.Content.ReadAsStringAsync();
                    string[] lines = txt.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string[] parts = lines[i].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 && string.Equals(parts[1].Trim(), assetName, StringComparison.OrdinalIgnoreCase))
                        {
                            return parts[0].Trim();
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static string ComputeSha256(string filePath)
        {
            using (FileStream fs = File.OpenRead(filePath))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static string FindFileRecursive(string rootDir, string fileName)
        {
            string[] files = Directory.GetFiles(rootDir, fileName, SearchOption.AllDirectories);
            return files.Length > 0 ? files[0] : null;
        }

        private static void ReportUpdate(IProgress<UpdateProgressInfo> progress, string stage, double pct, bool indeterminate)
        {
            if (progress != null)
            {
                progress.Report(new UpdateProgressInfo
                {
                    Stage = stage,
                    Percent = pct,
                    IsIndeterminate = indeterminate
                });
            }
        }

        private static string EscapeArg(string s)
        {
            if (s == null) return "";
            return s.Replace("\"", "\\\"");
        }

        private static string FirstNonEmpty(params string[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(values[i])) return values[i].Trim();
            }
            return null;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val, CultureInfo.InvariantCulture);
            }
            return null;
        }

        private static long GetLong(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                long r;
                if (long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out r)) return r;
            }
            return 0;
        }

        private static double GetDouble(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                double r;
                if (double.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out r))
                {
                    return r;
                }
            }
            return 0;
        }

        private static object[] GetArray(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val))
            {
                object[] arr = val as object[];
                if (arr != null) return arr;
                System.Collections.ArrayList list = val as System.Collections.ArrayList;
                if (list != null) return list.ToArray();
            }
            return null;
        }

        public async Task<string> MoveAlbumFolderAsync(
            string sourceAlbumDir,
            string targetRootDir,
            Action<string> logLine,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(sourceAlbumDir) || !Directory.Exists(sourceAlbumDir))
            {
                throw new DirectoryNotFoundException("No se encontró la carpeta del álbum descargado.");
            }
            if (string.IsNullOrWhiteSpace(targetRootDir))
            {
                throw new ArgumentException("La ruta de destino en red está vacía.");
            }

            string cleanSource = Path.GetFullPath(sourceAlbumDir).TrimEnd('\\', '/');
            string cleanTargetRoot = targetRootDir.Trim().TrimEnd('\\', '/');
            string albumFolderName = Path.GetFileName(cleanSource);
            string destAlbumDir = Path.Combine(cleanTargetRoot, albumFolderName);

            if (string.Equals(cleanSource, destAlbumDir, StringComparison.OrdinalIgnoreCase))
            {
                if (logLine != null) logLine("[move] El álbum ya está en la carpeta de destino.");
                return destAlbumDir;
            }

            return await Task.Run(delegate
            {
                ct.ThrowIfCancellationRequested();

                if (!Directory.Exists(cleanTargetRoot))
                {
                    Directory.CreateDirectory(cleanTargetRoot);
                }

                if (!Directory.Exists(destAlbumDir))
                {
                    Directory.CreateDirectory(destAlbumDir);
                }

                string[] allDirs = Directory.GetDirectories(cleanSource, "*", SearchOption.AllDirectories);
                for (int i = 0; i < allDirs.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    string rel = allDirs[i].Substring(cleanSource.Length).TrimStart('\\', '/');
                    string subDest = Path.Combine(destAlbumDir, rel);
                    if (!Directory.Exists(subDest))
                    {
                        Directory.CreateDirectory(subDest);
                    }
                }

                string[] allFiles = Directory.GetFiles(cleanSource, "*.*", SearchOption.AllDirectories);
                for (int i = 0; i < allFiles.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    string srcFile = allFiles[i];
                    string rel = srcFile.Substring(cleanSource.Length).TrimStart('\\', '/');
                    string dstFile = Path.Combine(destAlbumDir, rel);
                    string tmpDst = dstFile + ".part";

                    File.Copy(srcFile, tmpDst, true);
                    FileInfo srcInfo = new FileInfo(srcFile);
                    FileInfo dstInfo = new FileInfo(tmpDst);
                    if (!dstInfo.Exists || dstInfo.Length != srcInfo.Length)
                    {
                        try { if (File.Exists(tmpDst)) File.Delete(tmpDst); } catch { }
                        throw new IOException("Error al verificar la copia de: " + rel);
                    }

                    if (File.Exists(dstFile))
                    {
                        File.Delete(dstFile);
                    }
                    File.Move(tmpDst, dstFile);

                    if (logLine != null)
                    {
                        logLine("[move] Copiado: " + rel);
                    }
                }

                Directory.Delete(cleanSource, true);
                if (logLine != null)
                {
                    logLine("[move] Carpeta movida correctamente a: " + destAlbumDir);
                }

                return destAlbumDir;
            }, ct);
        }

        private static string BuildSafeAlbumFolderName(string artist, string title, string year)
        {
            string a = MetadataService.CleanPathComponent(MetadataService.NormalizeAllCapsName(artist));
            if (string.IsNullOrWhiteSpace(a)) a = "Desconocido";

            string t = MetadataService.CleanPathComponent(title);
            if (string.IsNullOrWhiteSpace(t)) t = "Álbum desconocido";

            string folder = a + " - " + t;
            if (!string.IsNullOrWhiteSpace(year))
            {
                string y = MetadataService.CleanPathComponent(year);
                if (!string.IsNullOrWhiteSpace(y))
                {
                    folder += " (" + y + ")";
                }
            }
            return folder;
        }

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
