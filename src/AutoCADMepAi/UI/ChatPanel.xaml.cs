using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AutoCADMepAi.Models;
using AutoCADMepAi.Services;
using AutoCADMepAi.Services.Cad;
using AutoCADMepAi.Services.Llm;

namespace AutoCADMepAi.UI
{
    public partial class ChatPanel : UserControl
    {
        private AppSettings _settings;
        private readonly AiAgentService _agentService;
        private UpdateManifest _availableUpdate;
        private CancellationTokenSource _cts;
        private bool _isBusy;
        private bool _isLoadingUi;

        public ChatPanel()
        {
            InitializeComponent();

            var cadDispatcher = new CadDispatcher(Dispatcher);
            var toolRegistry = new CadToolRegistry(cadDispatcher);
            _agentService = new AiAgentService(toolRegistry);

            _settings = SettingsService.Load();
            LoadSettingsToUi();

            AddBubble("assistant",
                $"### Xin chào! Trợ lý MEP/ELV AI v{UpdateService.CurrentVersion} đã sẵn sàng.\n" +
                "- **Bóc BOQ chuẩn công ty (.xlsx):** Áp dụng Mapping Block công ty, xuất Excel 3 Sheet có công thức `SUM` & dự phòng `+10%`.\n" +
                "- **Auto-Tagging:** Tự đánh số thiết bị (`CAM-01`, `SD-01`, `LAN-01`...) theo thứ tự trên → dưới, trái → phải.\n" +
                "- **Auto-Legend:** Tự vẽ Bảng chú giải có chèn **Block ký hiệu thật** + tự Zoom.\n" +
                "- **Auto-Update:** Tự động kiểm tra bản cập nhật mới qua Internet/GitHub Releases.");

            // Tự động kiểm tra cập nhật ở chế độ nền nếu đã cấu hình URL
            if (!string.IsNullOrWhiteSpace(_settings.UpdateManifestUrl))
            {
                CheckUpdateSilentlyAsync();
            }
        }

        private void LoadSettingsToUi()
        {
            _isLoadingUi = true;
            try
            {
                SelectComboByTag(ProviderComboBox, _settings.Provider.ToString());
                SelectComboByTag(UnitComboBox, _settings.DrawingUnitToMeters.ToString(CultureInfo.InvariantCulture));
                UpdateUrlBox.Text = _settings.UpdateManifestUrl ?? "";
                TeamMappingUrlBox.Text = _settings.TeamMappingUrl ?? "";
                SyncProviderFieldsToUi();
                UpdateProviderBadge();
            }
            finally
            {
                _isLoadingUi = false;
            }
        }

        private void SyncProviderFieldsToUi()
        {
            switch (_settings.Provider)
            {
                case AiProviderType.Gemini:
                    ApiKeyBox.Password = _settings.GeminiApiKey ?? "";
                    ModelBox.Text = _settings.GeminiModel ?? "gemini-3.5-flash-lite";
                    break;
                case AiProviderType.OpenAI:
                    ApiKeyBox.Password = _settings.OpenAiApiKey ?? "";
                    ModelBox.Text = _settings.OpenAiModel ?? "gpt-4o-mini";
                    break;
                case AiProviderType.Claude:
                    ApiKeyBox.Password = _settings.ClaudeApiKey ?? "";
                    ModelBox.Text = _settings.ClaudeModel ?? "claude-3-5-sonnet-latest";
                    break;
            }
        }

        private void UpdateProviderBadge()
        {
            var hasKey = !string.IsNullOrWhiteSpace(_settings.GetActiveApiKey());
            var keyStatus = hasKey ? _settings.GetActiveModel() : "Chưa nhập API Key";
            ProviderBadgeText.Text = $"{_settings.Provider} • {keyStatus}";
        }

        private static void SelectComboByTag(ComboBox combo, string tag)
        {
            foreach (ComboBoxItem item in combo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private void SettingsToggleButton_Click(object sender, RoutedEventArgs e)
        {
            SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void ProviderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingUi) return;
            if (ProviderComboBox.SelectedItem is ComboBoxItem item &&
                Enum.TryParse(item.Tag?.ToString(), out AiProviderType selected))
            {
                SaveCurrentProviderInputsToMemory();
                _settings.Provider = selected;
                SyncProviderFieldsToUi();
            }
        }

        private void SaveCurrentProviderInputsToMemory()
        {
            switch (_settings.Provider)
            {
                case AiProviderType.Gemini:
                    _settings.GeminiApiKey = ApiKeyBox.Password?.Trim() ?? "";
                    _settings.GeminiModel = string.IsNullOrWhiteSpace(ModelBox.Text) ? "gemini-3.5-flash-lite" : ModelBox.Text.Trim();
                    break;
                case AiProviderType.OpenAI:
                    _settings.OpenAiApiKey = ApiKeyBox.Password?.Trim() ?? "";
                    _settings.OpenAiModel = string.IsNullOrWhiteSpace(ModelBox.Text) ? "gpt-4o-mini" : ModelBox.Text.Trim();
                    break;
                case AiProviderType.Claude:
                    _settings.ClaudeApiKey = ApiKeyBox.Password?.Trim() ?? "";
                    _settings.ClaudeModel = string.IsNullOrWhiteSpace(ModelBox.Text) ? "claude-3-5-sonnet-latest" : ModelBox.Text.Trim();
                    break;
            }
        }

        private void ArrayDevices_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
            doc.SendStringToExecute("MEPAI_ARRAY ", true, false, false);
            StatusText.Text = "Đang chạy lệnh Rải đèn - làm theo hướng dẫn ở dòng lệnh AutoCAD.";
        }

        private void AutoWiring_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
            doc.SendStringToExecute("MEPAI_WIRE ", true, false, false);
            StatusText.Text = "Đang chạy lệnh Nối dây tự động - làm theo hướng dẫn ở dòng lệnh AutoCAD.";
        }

        private void CoverageCheck_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
            doc.SendStringToExecute("MEPAI_COVERAGE ", true, false, false);
            StatusText.Text = "Đang chạy lệnh Kiểm tra vùng phủ - làm theo hướng dẫn ở dòng lệnh AutoCAD.";
        }

        private void OpenMappingButton_Click(object sender, RoutedEventArgs e)
        {
            BlockMappingService.Load();
            TryOpenPath(BlockMappingService.MappingFilePath);
            StatusText.Text = "Đã mở file Mapping Block chuẩn công ty (block-mapping.json).";
        }

        private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            SaveCurrentProviderInputsToMemory();

            if (UnitComboBox.SelectedItem is ComboBoxItem unitItem &&
                double.TryParse(unitItem.Tag?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var scale))
            {
                _settings.DrawingUnitToMeters = scale;
            }

            _settings.UpdateManifestUrl = UpdateUrlBox.Text?.Trim() ?? "";
            _settings.TeamMappingUrl = TeamMappingUrlBox.Text?.Trim() ?? "";

            SettingsService.Save(_settings);
            UpdateProviderBadge();
            SettingsPanel.Visibility = Visibility.Collapsed;
            StatusText.Text = $"Đã lưu cài đặt ({_settings.Provider} - {_settings.GetActiveModel()}).";
        }

        private async void SyncMappingButton_Click(object sender, RoutedEventArgs e)
        {
            var url = TeamMappingUrlBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                StatusText.Text = "Hãy nhập URL (hoặc đường dẫn LAN) file block-mapping.json của Team trước.";
                return;
            }

            SyncMappingButton.IsEnabled = false;
            StatusText.Text = "Đang đồng bộ Mapping Block từ Team...";
            try
            {
                int count = await BlockMappingService.SyncFromTeamUrlAsync(url);
                _settings.TeamMappingUrl = url;
                SettingsService.Save(_settings);
                StatusText.Text = $"Đã đồng bộ thành công {count} quy tắc Mapping Block từ Team!";
                AddBubble("system", $"Đã đồng bộ thành công **{count} quy tắc Mapping Block** dùng chung của Team.");
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Lỗi đồng bộ Mapping: {ex.Message}";
                AddBubble("error", $"Không đồng bộ được Mapping Team: {ex.Message}");
            }
            finally
            {
                SyncMappingButton.IsEnabled = true;
            }
        }

        private async void CheckUpdateSilentlyAsync()
        {
            try
            {
                var res = await UpdateService.CheckForUpdateAsync(_settings.UpdateManifestUrl);
                if (res.HasUpdate && res.Manifest != null)
                {
                    ShowUpdateBanner(res.Manifest);
                }
            }
            catch
            {
                // Bỏ qua lỗi mạng khi kiểm tra ngầm lúc khởi động
            }
        }

        private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            var url = UpdateUrlBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                StatusText.Text = "Hãy nhập URL file version.json (GitHub Releases / Web) trước.";
                return;
            }

            CheckUpdateButton.IsEnabled = false;
            StatusText.Text = "Đang kiểm tra bản cập nhật mới...";
            try
            {
                var res = await UpdateService.CheckForUpdateAsync(url);
                StatusText.Text = res.Message;
                if (res.HasUpdate && res.Manifest != null)
                {
                    ShowUpdateBanner(res.Manifest);
                }
                else
                {
                    AddBubble("system", res.Message);
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Lỗi kiểm tra cập nhật: {ex.Message}";
                AddBubble("error", $"Không kiểm tra được cập nhật: {ex.Message}");
            }
            finally
            {
                CheckUpdateButton.IsEnabled = true;
            }
        }

        private void ShowUpdateBanner(UpdateManifest manifest)
        {
            _availableUpdate = manifest;
            UpdateBannerTitle.Text = $"Có bản cập nhật mới v{manifest.Version} (hiện tại v{UpdateService.CurrentVersion})";
            UpdateBannerNotes.Text = string.IsNullOrWhiteSpace(manifest.ReleaseNotes)
                ? "Bấm 'Cập nhật ngay' để tải và nâng cấp tự động."
                : manifest.ReleaseNotes;
            UpdateBanner.Visibility = Visibility.Visible;
        }

        private async void InstallUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_availableUpdate == null) return;
            InstallUpdateButton.IsEnabled = false;
            BusyProgressBar.Visibility = Visibility.Visible;

            try
            {
                var msg = await UpdateService.DownloadAndLaunchUpdaterAsync(
                    _availableUpdate,
                    status => Dispatcher.Invoke(() => StatusText.Text = status));
                StatusText.Text = msg;
                AddBubble("system", msg);
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Lỗi cập nhật: {ex.Message}";
                AddBubble("error", $"Cập nhật thất bại: {ex.Message}");
            }
            finally
            {
                InstallUpdateButton.IsEnabled = true;
                BusyProgressBar.Visibility = Visibility.Collapsed;
            }
        }

        private void ClearChatButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            _agentService.ClearHistory();
            MessagesPanel.Children.Clear();
            AddBubble("assistant", "Đã bắt đầu cuộc hội thoại mới. Bạn cần mình hỗ trợ gì trên bản vẽ hiện tại?");
            StatusText.Text = "Sẵn sàng.";
        }

        public void TriggerPrompt(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt) || _isBusy) return;
            PromptInputBox.Text = prompt;
            SendPromptAsync();
        }

        private void QuickAction_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            if (sender is Button btn && btn.Tag is string prompt)
            {
                PromptInputBox.Text = prompt;
                SendPromptAsync();
            }
        }

        private void PromptInputBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                SendPromptAsync();
            }
        }

        private void SendButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
            {
                _cts?.Cancel();
                return;
            }

            SendPromptAsync();
        }

        private async void SendPromptAsync()
        {
            var text = PromptInputBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(text) || _isBusy) return;

            PromptInputBox.Text = "";
            AddBubble("user", text);

            _isBusy = true;
            SendButton.Content = "Dừng";
            BusyProgressBar.Visibility = Visibility.Visible;
            _cts = new CancellationTokenSource();

            try
            {
                var result = await _agentService.AskAsync(
                    text,
                    _settings,
                    status => Dispatcher.Invoke(() => StatusText.Text = status),
                    _cts.Token);

                AddBubble("assistant", result.Text, result.Artifact);
                StatusText.Text = "Hoàn tất.";
            }
            catch (OperationCanceledException)
            {
                AddBubble("system", "Đã hủy yêu cầu.");
                StatusText.Text = "Đã hủy.";
            }
            catch (Exception ex)
            {
                AddBubble("error", $"Lỗi: {ex.Message}");
                StatusText.Text = "Có lỗi xảy ra.";
            }
            finally
            {
                _isBusy = false;
                SendButton.Content = "Gửi";
                BusyProgressBar.Visibility = Visibility.Collapsed;
                _cts?.Dispose();
                _cts = null;
            }
        }

        private void AddBubble(string role, string message, ToolActionArtifact artifact = null)
        {
            Brush bg;
            Brush border;
            HorizontalAlignment align;
            string senderLabel;

            switch (role)
            {
                case "user":
                    bg = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                    border = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    align = HorizontalAlignment.Right;
                    senderLabel = "Bạn";
                    break;
                case "error":
                    bg = new SolidColorBrush(Color.FromRgb(127, 29, 29));
                    border = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                    align = HorizontalAlignment.Left;
                    senderLabel = "Cảnh báo";
                    break;
                case "system":
                    bg = new SolidColorBrush(Color.FromRgb(55, 65, 81));
                    border = new SolidColorBrush(Color.FromRgb(107, 114, 128));
                    align = HorizontalAlignment.Left;
                    senderLabel = "Hệ thống";
                    break;
                default:
                    bg = new SolidColorBrush(Color.FromRgb(38, 38, 46));
                    border = new SolidColorBrush(Color.FromRgb(64, 64, 78));
                    align = HorizontalAlignment.Left;
                    senderLabel = "AI MEP/ELV";
                    break;
            }

            var container = new Border
            {
                Background = bg,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 8),
                Margin = new Thickness(4, 4, 4, 6),
                HorizontalAlignment = align,
                MaxWidth = role == "assistant" ? 560 : 380
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = senderLabel,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                Margin = new Thickness(0, 0, 0, 3)
            });

            if (role == "assistant")
            {
                stack.Children.Add(MarkdownRenderer.CreateRichTextBox(message));
            }
            else
            {
                stack.Children.Add(new TextBox
                {
                    Text = message,
                    IsReadOnly = true,
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    Foreground = Brushes.White,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12.5,
                    Padding = new Thickness(0)
                });
            }

            // Nút hành động nhanh gắn ngay dưới bong bóng AI
            if (artifact != null)
            {
                var actionBar = BuildActionBar(artifact);
                if (actionBar != null)
                {
                    stack.Children.Add(actionBar);
                }
            }

            container.Child = stack;
            MessagesPanel.Children.Add(container);
            ChatScrollViewer.ScrollToEnd();
        }

        private WrapPanel BuildActionBar(ToolActionArtifact artifact)
        {
            var panel = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var chipStyle = TryFindResource("InlineActionChip") as Style;

            if (!string.IsNullOrWhiteSpace(artifact.ExportedExcelPath) && File.Exists(artifact.ExportedExcelPath))
            {
                var xlsxPath = artifact.ExportedExcelPath;
                var openExcelBtn = new Button { Content = "Mở file Excel (.xlsx)", Style = chipStyle };
                openExcelBtn.Click += (s, e) => TryOpenPath(xlsxPath);
                panel.Children.Add(openExcelBtn);

                var openFolderBtn = new Button { Content = "Mở thư mục xuất", Style = chipStyle };
                openFolderBtn.Click += (s, e) => TryOpenPath(Path.GetDirectoryName(xlsxPath));
                panel.Children.Add(openFolderBtn);
            }

            if (!string.IsNullOrWhiteSpace(artifact.ExportedDocxPath) && File.Exists(artifact.ExportedDocxPath))
            {
                var docxPath = artifact.ExportedDocxPath;
                var openDocxBtn = new Button { Content = "Mở file Word (.docx)", Style = chipStyle };
                openDocxBtn.Click += (s, e) => TryOpenPath(docxPath);
                panel.Children.Add(openDocxBtn);
            }

            if (!string.IsNullOrWhiteSpace(artifact.MappingFilePath) && File.Exists(artifact.MappingFilePath))
            {
                var mapPath = artifact.MappingFilePath;
                var openMapBtn = new Button { Content = "Sửa Mapping Block", Style = chipStyle };
                openMapBtn.Click += (s, e) => TryOpenPath(mapPath);
                panel.Children.Add(openMapBtn);
            }

            if (artifact.QaIssues != null && artifact.QaIssues.Count > 0)
            {
                var issues = artifact.QaIssues;
                int currentIdx = 0;

                var zoomBtn = new Button { Content = $"Zoom lỗi 1/{issues.Count}", Style = chipStyle };
                zoomBtn.Click += async (s, e) =>
                {
                    var issue = issues[currentIdx];
                    await _agentService.ToolRegistry.ZoomToIssueAsync(issue);
                    StatusText.Text = $"Đang xem lỗi [{currentIdx + 1}/{issues.Count}]: {issue.Message}";
                    currentIdx = (currentIdx + 1) % issues.Count;
                    zoomBtn.Content = $"Zoom lỗi tiếp ({currentIdx + 1}/{issues.Count})";
                };
                panel.Children.Add(zoomBtn);
            }

            if (artifact.SchematicBounds != null && artifact.SchematicBounds.Success)
            {
                var bounds = artifact.SchematicBounds;
                var label = string.Equals(bounds.SystemName, "LEGEND", StringComparison.OrdinalIgnoreCase)
                    ? "Zoom xem bảng Legend"
                    : "Zoom xem sơ đồ";
                var zoomSchBtn = new Button { Content = label, Style = chipStyle };
                zoomSchBtn.Click += async (s, e) =>
                {
                    await _agentService.ToolRegistry.ZoomToSchematicAsync(bounds);
                    StatusText.Text = $"Đã {label}.";
                };
                panel.Children.Add(zoomSchBtn);
            }

            return panel.Children.Count > 0 ? panel : null;
        }

        private void TryOpenPath(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Không mở được đường dẫn: {ex.Message}";
            }
        }
    }
}
