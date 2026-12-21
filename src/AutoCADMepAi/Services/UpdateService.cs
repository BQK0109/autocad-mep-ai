using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Newtonsoft.Json;

namespace AutoCADMepAi.Services
{
    public class UpdateManifest
    {
        [JsonProperty("version")]
        public string Version { get; set; } = "";

        [JsonProperty("downloadUrl")]
        public string DownloadUrl { get; set; } = "";

        [JsonProperty("sha256")]
        public string Sha256 { get; set; } = "";

        [JsonProperty("releaseNotes")]
        public string ReleaseNotes { get; set; } = "";
    }

    public class UpdateCheckResult
    {
        public bool HasUpdate { get; set; }
        public string CurrentVersion { get; set; }
        public UpdateManifest Manifest { get; set; }
        public string Message { get; set; }
    }

    public static class UpdateService
    {
        public const string CurrentVersion = "3.7.3";

        /// <summary>
        /// Đường dẫn file PolaMep.Core.dll đang chạy (do Loader truyền vào khi nạp từ RAM byte[]).
        /// </summary>
        public static string ActiveCoreDllPath { get; set; }

        /// <summary>
        /// Callback do PolaMepLoader đăng ký để nạp nóng PolaMep.Core.dll mới ngay lập tức không cần tắt AutoCAD.
        /// </summary>
        public static Action<string> OnHotReloadRequested { get; set; }

        private static readonly HttpClient Http;

        static UpdateService()
        {
#if NET48
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            Http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            Http.DefaultRequestHeaders.UserAgent.ParseAdd($"AutoCADMepAi/{CurrentVersion}");
        }

        private static string GetBundleRootDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Autodesk",
                "ApplicationPlugins",
                "AutoCADMepAi.bundle");
        }

        /// <summary>
        /// Dọn sạch các thư mục Contents_v* cũ không còn được sử dụng sau khi khởi động bản mới.
        /// </summary>
        public static void CleanupOldVersionFolders()
        {
            try
            {
                var bundleRoot = GetBundleRootDir();
                if (!Directory.Exists(bundleRoot)) return;

                var asmLoc = !string.IsNullOrWhiteSpace(ActiveCoreDllPath)
                    ? ActiveCoreDllPath
                    : Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrWhiteSpace(asmLoc)) return;
                var currentAsmPath = Path.GetFullPath(asmLoc);
                var pkgXmlPath = Path.Combine(bundleRoot, "PackageContents.xml");
                string activePkgXml = File.Exists(pkgXmlPath) ? File.ReadAllText(pkgXmlPath, Encoding.UTF8) : "";

                foreach (var dir in Directory.GetDirectories(bundleRoot, "Contents*"))
                {
                    var dirName = Path.GetFileName(dir);
                    // Tuyệt đối KHÔNG xóa thư mục đang được PackageContents.xml trỏ tới!
                    if (!string.IsNullOrEmpty(dirName) &&
                        activePkgXml.IndexOf($"/{dirName}/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    var fullDir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (currentAsmPath.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                    {
                        continue; // Đang chạy từ thư mục này, giữ lại
                    }

                    try { Directory.Delete(dir, true); } catch { }
                }
            }
            catch { }
        }

        public static async Task<UpdateCheckResult> CheckForUpdateAsync(string manifestUrl, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(manifestUrl))
            {
                return new UpdateCheckResult
                {
                    HasUpdate = false,
                    CurrentVersion = CurrentVersion,
                    Message = LocalizationService.T(
                        "Chưa cấu hình URL file version.json trong phần Cài đặt.",
                        "Update URL (version.json) is not configured in Settings.")
                };
            }

            string json;
            var trimmed = manifestUrl.Trim();
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                using (var resp = await Http.GetAsync(trimmed, ct))
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        throw new Exception($"Không tải được version.json (HTTP {(int)resp.StatusCode}).");
                    }
                    json = await resp.Content.ReadAsStringAsync();
                }
            }
            else if (File.Exists(trimmed))
            {
                json = File.ReadAllText(trimmed, Encoding.UTF8);
            }
            else
            {
                throw new FileNotFoundException($"Không tìm thấy file version.json tại: {trimmed}");
            }

            var manifest = JsonConvert.DeserializeObject<UpdateManifest>(json);
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version) || string.IsNullOrWhiteSpace(manifest.DownloadUrl))
            {
                throw new Exception("File version.json không đúng định dạng (thiếu version hoặc downloadUrl).");
            }

            if (!Version.TryParse(CurrentVersion, out var curVer) ||
                !Version.TryParse(manifest.Version.Trim().TrimStart('v', 'V'), out var remoteVer))
            {
                throw new Exception($"Định dạng phiên bản không hợp lệ: {manifest.Version}");
            }

            bool hasUpdate = remoteVer > curVer;
            return new UpdateCheckResult
            {
                HasUpdate = hasUpdate,
                CurrentVersion = CurrentVersion,
                Manifest = manifest,
                Message = hasUpdate
                    ? LocalizationService.T(
                        $"Đã có bản mới v{manifest.Version} (hiện tại v{CurrentVersion}).",
                        $"New version v{manifest.Version} available (current v{CurrentVersion}).")
                    : LocalizationService.T(
                        $"Bạn đang dùng phiên bản mới nhất (v{CurrentVersion}).",
                        $"You are on the latest version (v{CurrentVersion}).")
            };
        }

        /// <summary>
        /// Cập nhật ngầm không cần đóng AutoCAD:
        /// Giải nén vào thư mục phiên bản mới Contents_vX.Y.Z và cập nhật PackageContents.xml.
        /// Không mở cửa sổ CMD, không bị khóa file DLL đang chạy!
        /// </summary>
        public static async Task<string> DownloadAndLaunchUpdaterAsync(
            UpdateManifest manifest,
            Action<string> onProgress,
            CancellationToken ct = default)
        {
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.DownloadUrl))
            {
                throw new ArgumentException("Thiếu đường dẫn tải bản cập nhật.");
            }

            var stagingRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AutoCADMepAi",
                "PendingUpdate");

            if (Directory.Exists(stagingRoot))
            {
                try { Directory.Delete(stagingRoot, true); } catch { }
            }
            Directory.CreateDirectory(stagingRoot);

            var zipPath = Path.Combine(stagingRoot, "update.zip");
            var extractDir = Path.Combine(stagingRoot, "extracted");

            try
            {
                onProgress?.Invoke(LocalizationService.T(
                    $"Đang tải ngầm bản cập nhật v{manifest.Version}...",
                    $"Downloading v{manifest.Version} in background..."));

                var url = manifest.DownloadUrl.Trim();
                if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
                    {
                        resp.EnsureSuccessStatusCode();
                        using (var srcStream = await resp.Content.ReadAsStreamAsync())
                        using (var dstStream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            await srcStream.CopyToAsync(dstStream, 81920, ct);
                        }
                    }
                }
                else if (File.Exists(url))
                {
                    File.Copy(url, zipPath, true);
                }
                else
                {
                    throw new FileNotFoundException($"Không tìm thấy gói cập nhật tại: {url}");
                }

                if (!string.IsNullOrWhiteSpace(manifest.Sha256))
                {
                    onProgress?.Invoke(LocalizationService.T(
                        "Đang kiểm tra tính toàn vẹn SHA-256...",
                        "Verifying SHA-256 checksum..."));
                    var actualHash = ComputeSha256(zipPath);
                    if (!string.Equals(actualHash, manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        throw new Exception("Mã kiểm tra SHA-256 không khớp! File tải về bị lỗi, đã hủy cập nhật.");
                    }
                }

                onProgress?.Invoke(LocalizationService.T(
                    $"Đang cài ngầm bản v{manifest.Version}...",
                    $"Installing v{manifest.Version} side-by-side..."));

                ZipFile.ExtractToDirectory(zipPath, extractDir);

                string sourceBundleDir = Path.Combine(extractDir, "AutoCADMepAi.bundle");
                if (!Directory.Exists(sourceBundleDir))
                {
                    if (File.Exists(Path.Combine(extractDir, "PackageContents.xml")))
                    {
                        sourceBundleDir = extractDir;
                    }
                    else
                    {
                        throw new Exception("Gói .zip không chứa thư mục AutoCADMepAi.bundle hợp lệ.");
                    }
                }

                string sourceContentsDir = Path.Combine(sourceBundleDir, "Contents");
                string sourcePkgXmlPath = Path.Combine(sourceBundleDir, "PackageContents.xml");
                if (!Directory.Exists(sourceContentsDir) || !File.Exists(sourcePkgXmlPath))
                {
                    throw new Exception("Gói cập nhật thiếu thư mục Contents hoặc PackageContents.xml.");
                }

                var targetBundleRoot = GetBundleRootDir();
                Directory.CreateDirectory(targetBundleRoot);

                // Tạo thư mục phiên bản mới (không bị Windows khóa dù AutoCAD đang chạy!)
                string safeVer = manifest.Version.Trim().TrimStart('v', 'V').Replace(' ', '_');
                string versionedFolderName = $"Contents_v{safeVer}";
                string targetContentsDir = Path.Combine(targetBundleRoot, versionedFolderName);

                if (Directory.Exists(targetContentsDir))
                {
                    try { Directory.Delete(targetContentsDir, true); }
                    catch
                    {
                        versionedFolderName = $"Contents_v{safeVer}_{DateTime.Now:HHmmss}";
                        targetContentsDir = Path.Combine(targetBundleRoot, versionedFolderName);
                    }
                }

                CopyDirectory(sourceContentsDir, targetContentsDir);

                // Cập nhật PackageContents.xml trỏ sang thư mục Contents_vX.Y.Z mới
                string pkgXml = File.ReadAllText(sourcePkgXmlPath, Encoding.UTF8);
                pkgXml = pkgXml.Replace("./Contents/", $"./{versionedFolderName}/");

                // Xác thực XML hợp lệ trước khi ghi
                var xmlDoc = new XmlDocument();
                xmlDoc.LoadXml(pkgXml);

                string targetPkgXmlPath = Path.Combine(targetBundleRoot, "PackageContents.xml");
                File.WriteAllText(targetPkgXmlPath, pkgXml, new UTF8Encoding(false));

                // Kích hoạt Hot-Reload nạp nóng PolaMep.Core.dll mới ngay lập tức (không cần tắt AutoCAD)!
                string activeLoc = !string.IsNullOrWhiteSpace(ActiveCoreDllPath)
                    ? ActiveCoreDllPath
                    : Assembly.GetExecutingAssembly().Location;
                string currentSeriesFolder = !string.IsNullOrWhiteSpace(activeLoc)
                    ? new DirectoryInfo(Path.GetDirectoryName(activeLoc) ?? "").Name
                    : "2021-2024";
                string newCoreDllPath = Path.Combine(targetContentsDir, currentSeriesFolder, "PolaMep.Core.dll");

                if (OnHotReloadRequested != null && File.Exists(newCoreDllPath))
                {
                    onProgress?.Invoke(LocalizationService.T(
                        $"Đang nạp nóng PolaMEP v{manifest.Version} ngay lập tức...",
                        $"Hot-reloading PolaMEP v{manifest.Version} live..."));

                    OnHotReloadRequested(newCoreDllPath);

                    return LocalizationService.T(
                        $"⚡ Đã Hot-Reload thành công sang PolaMEP Tool v{manifest.Version} ngay lập tức (không cần tắt AutoCAD)!",
                        $"⚡ Hot-Reloaded live to PolaMEP Tool v{manifest.Version} instantly (no AutoCAD restart needed)!");
                }

                return LocalizationService.T(
                    $"✓ Đã cài đặt xong PolaMEP Tool v{manifest.Version} ngay trong nền (không cần tắt CAD ngay)! Lần sau mở lại AutoCAD sẽ chạy bản v{manifest.Version} (có hỗ trợ Hot-Reload tức thì cho mọi bản cập nhật về sau).",
                    $"✓ PolaMEP Tool v{manifest.Version} installed in background! Restart AutoCAD once to activate v{manifest.Version} (instant Hot-Reload enabled for all future updates).");
            }
            finally
            {
                try { if (Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, true); } catch { }
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool DeleteFile(string lpFileName);

        private static void CopyDirectory(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string dest = Path.Combine(targetDir, Path.GetFileName(file));
                File.Copy(file, dest, true);
                try { DeleteFile(dest + ":Zone.Identifier"); } catch { }
            }
            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                CopyDirectory(dir, Path.Combine(targetDir, Path.GetFileName(dir)));
            }
        }

        private static string ComputeSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(filePath))
            {
                var hash = sha.ComputeHash(stream);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
