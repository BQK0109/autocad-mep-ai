using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;

namespace PolaMepInstaller
{
    internal static class Program
    {
        private const string AppTitle = "PolaMEP Tool v3.7.0 — Cài đặt cho AutoCAD 2020-2026";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var targetBundleDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Autodesk",
                "ApplicationPlugins",
                "AutoCADMepAi.bundle");

            // Xác nhận trước khi cài
            var confirm = MessageBox.Show(
                "Bạn có muốn cài đặt (hoặc cập nhật) PolaMEP Tool v3.7.0 cho AutoCAD 2020 - 2026?\n\n" +
                "• Hỗ trợ tự động AutoCAD 2020, 2021-2024 và 2025-2026\n" +
                "• Tự động nạp mỗi khi mở AutoCAD (không cần NETLOAD)\n" +
                "• Tự tạo Tab 'MEP/ELV AI' trên thanh Ribbon\n" +
                "• Hỗ trợ tự động cập nhật bản mới qua Internet\n\n" +
                "Bấm YES để bắt đầu cài đặt.",
                AppTitle,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (confirm != DialogResult.Yes) return;

            // Kiểm tra xem AutoCAD có đang mở không
            while (IsAutoCadRunning())
            {
                var retry = MessageBox.Show(
                    "AutoCAD đang mở trên máy bạn!\n\n" +
                    "Hãy lưu bản vẽ và ĐÓNG AutoCAD lại, sau đó bấm 'Retry' (Thử lại) để tiếp tục cài đặt.",
                    AppTitle,
                    MessageBoxButtons.RetryCancel,
                    MessageBoxIcon.Warning);

                if (retry != DialogResult.Retry) return;
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "PolaMepInstall_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                string tempZip = Path.Combine(tempDir, "bundle.zip");
                string extractDir = Path.Combine(tempDir, "extracted");

                using (var resStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PolaMepBundle.zip"))
                {
                    if (resStream == null)
                    {
                        throw new InvalidOperationException("Không tìm thấy gói plugin nhúng bên trong file cài đặt.");
                    }

                    using (var fs = File.Create(tempZip))
                    {
                        resStream.CopyTo(fs);
                    }
                }

                ZipFile.ExtractToDirectory(tempZip, extractDir);

                string sourceBundle = Path.Combine(extractDir, "AutoCADMepAi.bundle");
                if (!Directory.Exists(sourceBundle))
                {
                    sourceBundle = extractDir;
                }

                var parentDir = Path.GetDirectoryName(targetBundleDir);
                if (!string.IsNullOrEmpty(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                }

                if (Directory.Exists(targetBundleDir))
                {
                    Directory.Delete(targetBundleDir, true);
                }

                CopyDirectory(sourceBundle, targetBundleDir);

                MessageBox.Show(
                    "Cài đặt PolaMEP Tool v3.7.0 thành công!\n\n" +
                    "Thư mục cài đặt:\n" + targetBundleDir + "\n\n" +
                    "Bây giờ bạn hãy mở AutoCAD (2020 - 2026), nếu hỏi bảo mật lần đầu chọn 'Always Load', " +
                    "sau đó chọn Tab 'MEP/ELV AI' trên thanh Ribbon hoặc gõ lệnh MEPAI.",
                    AppTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Cài đặt gặp lỗi:\n" + ex.Message + "\n\nHãy đảm bảo đã đóng hoàn toàn AutoCAD rồi thử lại.",
                    AppTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                }
                catch
                {
                    // Ignore temp cleanup failure
                }
            }
        }

        private static bool IsAutoCadRunning()
        {
            try
            {
                return Process.GetProcessesByName("acad").Length > 0;
            }
            catch
            {
                return false;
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
    }
}
