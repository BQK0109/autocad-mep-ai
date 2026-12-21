using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using AutoCADMepAi.Services;

namespace AutoCADMepAi.UI
{
    public partial class FeedbackWindow : Window
    {
        public const string SupportEmail = "contact@polarisconsultants.com.vn";

        public FeedbackWindow()
        {
            InitializeComponent();
            StatusLabel.Text = $"Phiên bản hiện tại: PolaMEP Tool v{UpdateService.CurrentVersion} | Email hỗ trợ: {SupportEmail}";
            LoadBrandLogo();
        }

        private void LoadBrandLogo()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("AutoCADMepAi.Assets.polaris-brand.png"))
                {
                    if (stream == null) return;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    bmp.Freeze();
                    BrandLogoImage.Source = bmp;
                }
            }
            catch
            {
                // Ignore if logo fails to load
            }
        }

        private (string Subject, string Body) BuildEmailContent()
        {
            var topic = (TopicCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Góp ý PolaMEP Tool";
            var sender = string.IsNullOrWhiteSpace(SenderNameBox.Text) ? "(Chưa nhập)" : SenderNameBox.Text.Trim();
            var content = string.IsNullOrWhiteSpace(MessageBoxInput.Text)
                ? "(Nhập nội dung góp ý của bạn tại đây)"
                : MessageBoxInput.Text.Trim();

            string subject = $"[PolaMEP Tool v{UpdateService.CurrentVersion}] {topic}";
            string body =
                $"Người gửi: {sender}\n" +
                $"Phiên bản: PolaMEP Tool v{UpdateService.CurrentVersion}\n" +
                $"Chủ đề: {topic}\n" +
                $"----------------------------------------\n" +
                $"{content}\n";

            return (subject, body);
        }

        private void SendGmail_Click(object sender, RoutedEventArgs e)
        {
            var (subject, body) = BuildEmailContent();
            var gmailUrl =
                $"https://mail.google.com/mail/?view=cm&fs=1" +
                $"&to={Uri.EscapeDataString(SupportEmail)}" +
                $"&su={Uri.EscapeDataString(subject)}" +
                $"&body={Uri.EscapeDataString(body)}";
            OpenUrl(gmailUrl, "Đã mở trang soạn thảo Gmail tới " + SupportEmail);
        }

        private void SendMailto_Click(object sender, RoutedEventArgs e)
        {
            var (subject, body) = BuildEmailContent();
            var mailtoUrl =
                $"mailto:{SupportEmail}" +
                $"?subject={Uri.EscapeDataString(subject)}" +
                $"&body={Uri.EscapeDataString(body)}";
            OpenUrl(mailtoUrl, "Đã mở ứng dụng Mail mặc định gửi tới " + SupportEmail);
        }

        private void CopyEmail_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(SupportEmail);
                StatusLabel.Text = $"Đã copy địa chỉ: {SupportEmail}";
            }
            catch (Exception ex)
            {
                StatusLabel.Text = $"Không copy được: {ex.Message}";
            }
        }

        private void OpenUrl(string url, string successMsg)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                StatusLabel.Text = successMsg;
            }
            catch (Exception ex)
            {
                StatusLabel.Text = $"Không mở được trình duyệt/Mail: {ex.Message}";
            }
        }
    }
}
