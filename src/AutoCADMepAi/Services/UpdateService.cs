using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        public const string CurrentVersion = "2.2.0";

        private static readonly HttpClient Http;

        static UpdateService()
        {
#if NET48
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            Http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            Http.DefaultRequestHeaders.UserAgent.ParseAdd($"AutoCADMepAi/{CurrentVersion}");
        }

        public static async Task<UpdateCheckResult> CheckForUpdateAsync(string manifestUrl, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(manifestUrl))
            {
                return new UpdateCheckResult
                {
                    HasUpdate = false,
                    CurrentVersion = CurrentVersion,
                    Message = "Chưa cấu hình URL file version.json trong phần Cài đặt."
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
                // Hỗ trợ thêm cả đường dẫn mạng LAN (\\Server\Share\version.json) nếu cần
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
                    ? $"Đã có bản mới v{manifest.Version} (hiện tại v{CurrentVersion})."
                    : $"Bạn đang dùng phiên bản mới nhất (v{CurrentVersion})."
            };
        }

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
                Directory.Delete(stagingRoot, true);
            }
            Directory.CreateDirectory(stagingRoot);

            var zipPath = Path.Combine(stagingRoot, "update.zip");
            var extractDir = Path.Combine(stagingRoot, "extracted");

            onProgress?.Invoke($"Đang tải bản cập nhật v{manifest.Version}...");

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

            // Kiểm tra SHA-256 nếu manifest có cung cấp
            if (!string.IsNullOrWhiteSpace(manifest.Sha256))
            {
                onProgress?.Invoke("Đang kiểm tra tính toàn vẹn SHA-256...");
                var actualHash = ComputeSha256(zipPath);
                if (!string.Equals(actualHash, manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception("Mã kiểm tra SHA-256 không khớp! File tải về có thể bị lỗi, đã hủy cập nhật.");
                }
            }

            onProgress?.Invoke("Đang giải nén gói cập nhật...");
            ZipFile.ExtractToDirectory(zipPath, extractDir);

            // Tìm thư mục AutoCADMepAi.bundle bên trong gói giải nén
            string sourceBundleDir = Path.Combine(extractDir, "AutoCADMepAi.bundle");
            if (!Directory.Exists(sourceBundleDir))
            {
                // Trường hợp nén trực tiếp bên trong bundle (có PackageContents.xml ở gốc)
                if (File.Exists(Path.Combine(extractDir, "PackageContents.xml")))
                {
                    sourceBundleDir = extractDir;
                }
                else
                {
                    throw new Exception("Gói .zip không chứa thư mục AutoCADMepAi.bundle hoặc PackageContents.xml hợp lệ.");
                }
            }

            var targetBundleDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Autodesk",
                "ApplicationPlugins",
                "AutoCADMepAi.bundle");

            // Tạo script chờ AutoCAD đóng rồi chép đè an toàn
            var scriptPath = Path.Combine(stagingRoot, "apply-update.bat");
            var script = $@"@echo off
chcp 65001 >nul
title Cap nhat AutoCAD MEP/ELV AI len v{manifest.Version}
echo ==========================================================
echo   TU DONG CAP NHAT - AutoCAD MEP/ELV AI len v{manifest.Version}
echo ==========================================================
echo.
echo Dang cho ban tat AutoCAD 2023 de tien hanh cap nhat...
echo (Hay luu ban ve va dong AutoCAD lai)

:WAIT_LOOP
tasklist /FI ""IMAGENAME eq acad.exe"" 2>NUL | find /I /N ""acad.exe"">NUL
if ""%ERRORLEVEL%""==""0"" (
    timeout /t 2 /nobreak >nul
    goto WAIT_LOOP
)

echo.
echo AutoCAD da dong. Dang cap nhat plugin len v{manifest.Version}...
timeout /t 1 /nobreak >nul

if exist ""{targetBundleDir}"" (
    rmdir /s /q ""{targetBundleDir}""
)
xcopy /e /i /y ""{sourceBundleDir}"" ""{targetBundleDir}"" >nul
if errorlevel 1 (
    echo [LOI] Khong the chep file cap nhat vao {targetBundleDir}
    pause
    exit /b 1
)

echo.
echo [THANH CONG] Da cap nhat xong AutoCAD MEP/ELV AI v{manifest.Version}!
echo Ban co the mo lai AutoCAD 2023 ngay bay gio.
echo.
pause
";
            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{scriptPath}\"\"",
                UseShellExecute = true
            });

            return $"Đã tải xong v{manifest.Version} và mở cửa sổ cập nhật. Hãy lưu bản vẽ và đóng AutoCAD để hoàn tất trong 2 giây!";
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
