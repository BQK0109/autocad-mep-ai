using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
            LoadBrandLogo();
            LoadSettingsToUi();
            ApplyLocalization();

            LocalizationService.LanguageChanged += OnExternalLanguageChanged;

            AddBubble("assistant", LocalizationService.T(
                $"### Xin chào! PolaMEP AI v{UpdateService.CurrentVersion} đã sẵn sàng.\n" +
                "Gõ yêu cầu trực tiếp bằng tiếng Việt hoặc dùng các nút chức năng trên thanh Ribbon **MEP/ELV AI**.",
                $"### Welcome! PolaMEP AI v{UpdateService.CurrentVersion} is ready.\n" +
                "Type your request here or use any command directly from the **MEP/ELV AI** Ribbon tab."));

            if (!string.IsNullOrWhiteSpace(_settings.UpdateManifestUrl))
            {
                CheckUpdateSilentlyAsync();
            }
        }

        private void OnExternalLanguageChanged(string lang)
        {
            Dispatcher.Invoke(() =>
            {
                _settings.Language = lang;
                _isLoadingUi = true;
                try { SelectComboByTag(LanguageComboBox, lang); } finally { _isLoadingUi = false; }
                ApplyLocalization();
            });
        }

        private void LoadBrandLogo()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("AutoCADMepAi.Assets.polaris-chat-logo.png"))
                {
                    if (stream == null) return;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    bmp.Freeze();
                    HeaderBrandLogo.Source = bmp;
                }
            }
            catch { }
        }

        private void ApplyLocalization()
        {
            bool en = LocalizationService.IsEnglish;
            HeaderTitleText.Text = $"PolaMEP AI";
            CurrentVersionBadge.Text = $"v{UpdateService.CurrentVersion}";
            LangToggleButton.Content = en ? "EN" : "VI";
            SettingsToggleButton.Content = en ? "Settings" : "Cài đặt";
            ClearChatButton.Content = en ? "New" : "Mới";
            SendButton.Content = _isBusy ? (en ? "Stop" : "Dừng") : (en ? "Send" : "Gửi");

            LblVersionTitle.Text = en ? "PolaMEP Tool Version" : "Phiên bản PolaMEP Tool";
            CheckUpdateButton.Content = en ? "Check for Latest Update" : "Kiểm tra cập nhật mới nhất";
            LblAiSection.Text = en ? "AI Provider & Drawing" : "Kết nối AI & Bản vẽ";
            LblProvider.Text = en ? "AI Provider:" : "Nhà cung cấp (Provider):";
            LblApiKey.Text = "API Key:";
            LblModel.Text = "Model:";
            LblUnit.Text = en ? "Drawing Unit (to meters):" : "Đơn vị bản vẽ (quy đổi mét):";
            LblTeamSection.Text = en ? "Language & Team Sync" : "Ngôn ngữ & Đồng bộ Team";
            LblLanguage.Text = en ? "Interface Language:" : "Ngôn ngữ giao diện (Language):";
            LblUpdateUrl.Text = en ? "Auto-Update URL (version.json):" : "URL cập nhật (version.json):";
            LblTeamUrl.Text = en ? "Team Mapping URL (optional):" : "URL Mapping Team (tùy chọn):";
            OpenMappingButton.Content = en ? "Block Mapping" : "Mapping Block";
            SyncMappingButton.Content = en ? "Sync Team" : "Đồng bộ Team";
            SaveSettingsButton.Content = en ? "Save Settings" : "Lưu cài đặt";
            InstallUpdateButton.Content = en ? "Update Now" : "Cập nhật ngay";

            if (_availableUpdate == null)
            {
                UpdateVersionStatusText.Text = en
                    ? $"Installed: v{UpdateService.CurrentVersion} — Click below to check latest release."
                    : $"Đang dùng: v{UpdateService.CurrentVersion} — Bấm để kiểm tra bản mới nhất.";
            }

            if (!_isBusy)
            {
                StatusText.Text = en ? "Ready." : "Sẵn sàng.";
            }

            UpdateProviderBadge();
        }

        private void LoadSettingsToUi()
        {
            _isLoadingUi = true;
            try
            {
                SelectComboByTag(ProviderComboBox, _settings.Provider.ToString());
                SelectComboByTag(UnitComboBox, _settings.DrawingUnitToMeters.ToString(CultureInfo.InvariantCulture));
                SelectComboByTag(LanguageComboBox, LocalizationService.CurrentLanguage);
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
            var keyStatus = hasKey
                ? _settings.GetActiveModel()
                : LocalizationService.T("Chưa nhập API Key", "Missing API Key");
            ProviderBadgeText.Text = $"{_settings.Provider} • {keyStatus} • v{UpdateService.CurrentVersion}";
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

        private void LangToggleButton_Click(object sender, RoutedEventArgs e)
        {
            LocalizationService.ToggleLanguage();
        }

        private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingUi) return;
            if (LanguageComboBox.SelectedItem is ComboBoxItem item && item.Tag is string lang)
            {
                LocalizationService.SetLanguage(lang);
            }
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

        private void OpenMappingButton_Click(object sender, RoutedEventArgs e)
        {
            BlockMappingService.Load();
            TryOpenPath(BlockMappingService.MappingFilePath);
            StatusText.Text = LocalizationService.T(
                "Đã mở file Mapping Block (block-mapping.json).",
                "Opened Block Mapping file (block-mapping.json).");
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
            _settings.Language = LocalizationService.CurrentLanguage;

            SettingsService.Save(_settings);
            UpdateProviderBadge();
            SettingsPanel.Visibility = Visibility.Collapsed;
            StatusText.Text = LocalizationService.T(
                $"Đã lưu cài đặt ({_settings.Provider} - {_settings.GetActiveModel()}).",
                $"Settings saved ({_settings.Provider} - {_settings.GetActiveModel()}).");
        }

        private async void SyncMappingButton_Click(object sender, RoutedEventArgs e)
        {
            var url = TeamMappingUrlBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                StatusText.Text = LocalizationService.T(
                    "Hãy nhập URL file block-mapping.json của Team trước.",
                    "Please enter your Team block-mapping.json URL first.");
                return;
            }

            SyncMappingButton.IsEnabled = false;
            StatusText.Text = LocalizationService.T("Đang đồng bộ Mapping Team...", "Syncing Team Mapping...");
            try
            {
                int count = await BlockMappingService.SyncFromTeamUrlAsync(url);
                _settings.TeamMappingUrl = url;
                SettingsService.Save(_settings);
                StatusText.Text = LocalizationService.T(
                    $"Đã đồng bộ {count} quy tắc Mapping Block!",
                    $"Synced {count} Block Mapping rules!");
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Lỗi: {ex.Message}";
                AddBubble("error", ex.Message);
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
                else if (res.Manifest != null)
                {
                    UpdateVersionStatusText.Text = LocalizationService.T(
                        $"Đang dùng bản mới nhất: v{UpdateService.CurrentVersion} (bản trên máy chủ: v{res.Manifest.Version}).",
                        $"Up to date: v{UpdateService.CurrentVersion} (latest on server: v{res.Manifest.Version}).");
                }
            }
            catch { }
        }

        private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            var url = UpdateUrlBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                UpdateVersionStatusText.Text = LocalizationService.T(
                    "Chưa nhập URL file version.json.",
                    "Please enter the version.json URL.");
                return;
            }

            CheckUpdateButton.IsEnabled = false;
            UpdateVersionStatusText.Text = LocalizationService.T("Đang kiểm tra phiên bản mới...", "Checking for latest release...");
            try
            {
                var res = await UpdateService.CheckForUpdateAsync(url);
                if (res.HasUpdate && res.Manifest != null)
                {
                    ShowUpdateBanner(res.Manifest);
                    UpdateVersionStatusText.Text = LocalizationService.T(
                        $"Có bản mới v{res.Manifest.Version} (hiện tại: v{UpdateService.CurrentVersion})!",
                        $"New update available: v{res.Manifest.Version} (current: v{UpdateService.CurrentVersion})!");
                }
                else
                {
                    string remoteVer = res.Manifest?.Version ?? UpdateService.CurrentVersion;
                    UpdateVersionStatusText.Text = LocalizationService.T(
                        $"✓ Đang dùng bản mới nhất: v{UpdateService.CurrentVersion} (mới nhất trên GitHub: v{remoteVer}).",
                        $"✓ You are on the latest version: v{UpdateService.CurrentVersion} (GitHub latest: v{remoteVer}).");
                }
                StatusText.Text = res.Message;
            }
            catch (Exception ex)
            {
                UpdateVersionStatusText.Text = $"Lỗi kiểm tra: {ex.Message}";
                StatusText.Text = $"Lỗi kiểm tra cập nhật: {ex.Message}";
            }
            finally
            {
                CheckUpdateButton.IsEnabled = true;
            }
        }

        private void ShowUpdateBanner(UpdateManifest manifest)
        {
            _availableUpdate = manifest;
            UpdateBannerTitle.Text = LocalizationService.T(
                $"Có bản cập nhật mới v{manifest.Version} (hiện tại v{UpdateService.CurrentVersion})",
                $"Update available: v{manifest.Version} (current v{UpdateService.CurrentVersion})");
            UpdateBannerNotes.Text = string.IsNullOrWhiteSpace(manifest.ReleaseNotes)
                ? LocalizationService.T("Bấm 'Cập nhật ngay' để nâng cấp tự động.", "Click 'Update Now' to upgrade automatically.")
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
            AddBubble("assistant", LocalizationService.T(
                "Đã bắt đầu cuộc hội thoại mới. Bạn cần mình hỗ trợ gì trên bản vẽ hiện tại?",
                "Started a new chat session. How can I help with your active drawing?"));
            StatusText.Text = LocalizationService.T("Sẵn sàng.", "Ready.");
        }

        public void TriggerPrompt(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt) || _isBusy) return;
            PromptInputBox.Text = prompt;
            SendPromptAsync();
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
            SendButton.Content = LocalizationService.T("Dừng", "Stop");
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
                StatusText.Text = LocalizationService.T("Hoàn tất.", "Done.");
            }
            catch (OperationCanceledException)
            {
                AddBubble("system", LocalizationService.T("Đã hủy yêu cầu.", "Request cancelled."));
                StatusText.Text = LocalizationService.T("Đã hủy.", "Cancelled.");
            }
            catch (Exception ex)
            {
                AddBubble("error", $"Lỗi: {ex.Message}");
                StatusText.Text = LocalizationService.T("Có lỗi xảy ra.", "Error occurred.");
            }
            finally
            {
                _isBusy = false;
                SendButton.Content = LocalizationService.T("Gửi", "Send");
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
                    bg = new LinearGradientBrush(Color.FromRgb(0x17, 0x43, 0x74), Color.FromRgb(0x2B, 0x6C, 0xB0), new Point(0, 0), new Point(1, 1));
                    border = new SolidColorBrush(Color.FromRgb(0x63, 0xB3, 0xED));
                    align = HorizontalAlignment.Right;
                    senderLabel = LocalizationService.T("Bạn", "You");
                    break;
                case "error":
                    bg = new SolidColorBrush(Color.FromRgb(127, 29, 29));
                    border = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                    align = HorizontalAlignment.Left;
                    senderLabel = LocalizationService.T("Cảnh báo", "Warning");
                    break;
                case "system":
                    bg = new SolidColorBrush(Color.FromRgb(45, 55, 72));
                    border = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                    align = HorizontalAlignment.Left;
                    senderLabel = LocalizationService.T("Hệ thống", "System");
                    break;
                default:
                    bg = new SolidColorBrush(Color.FromRgb(30, 36, 48));
                    border = new SolidColorBrush(Color.FromRgb(56, 68, 88));
                    align = HorizontalAlignment.Left;
                    senderLabel = "PolaMEP AI";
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
                var openExcelBtn = new Button { Content = LocalizationService.T("Mở file Excel (.xlsx)", "Open Excel (.xlsx)"), Style = chipStyle };
                openExcelBtn.Click += (s, e) => TryOpenPath(xlsxPath);
                panel.Children.Add(openExcelBtn);

                var openFolderBtn = new Button { Content = LocalizationService.T("Mở thư mục xuất", "Open Folder"), Style = chipStyle };
                openFolderBtn.Click += (s, e) => TryOpenPath(Path.GetDirectoryName(xlsxPath));
                panel.Children.Add(openFolderBtn);
            }

            if (!string.IsNullOrWhiteSpace(artifact.ExportedDocxPath) && File.Exists(artifact.ExportedDocxPath))
            {
                var docxPath = artifact.ExportedDocxPath;
                var openDocxBtn = new Button { Content = LocalizationService.T("Mở file Word (.docx)", "Open Word (.docx)"), Style = chipStyle };
                openDocxBtn.Click += (s, e) => TryOpenPath(docxPath);
                panel.Children.Add(openDocxBtn);
            }

            if (!string.IsNullOrWhiteSpace(artifact.MappingFilePath) && File.Exists(artifact.MappingFilePath))
            {
                var mapPath = artifact.MappingFilePath;
                var openMapBtn = new Button { Content = LocalizationService.T("Sửa Mapping Block", "Edit Mapping"), Style = chipStyle };
                openMapBtn.Click += (s, e) => TryOpenPath(mapPath);
                panel.Children.Add(openMapBtn);
            }

            if (artifact.QaIssues != null && artifact.QaIssues.Count > 0)
            {
                var issues = artifact.QaIssues;
                int currentIdx = 0;

                var zoomBtn = new Button { Content = LocalizationService.T($"Zoom lỗi 1/{issues.Count}", $"Zoom Issue 1/{issues.Count}"), Style = chipStyle };
                zoomBtn.Click += async (s, e) =>
                {
                    var issue = issues[currentIdx];
                    await _agentService.ToolRegistry.ZoomToIssueAsync(issue);
                    StatusText.Text = $"[{currentIdx + 1}/{issues.Count}]: {issue.Message}";
                    currentIdx = (currentIdx + 1) % issues.Count;
                    zoomBtn.Content = LocalizationService.T($"Zoom lỗi tiếp ({currentIdx + 1}/{issues.Count})", $"Next Issue ({currentIdx + 1}/{issues.Count})");
                };
                panel.Children.Add(zoomBtn);
            }

            if (artifact.SchematicBounds != null && artifact.SchematicBounds.Success)
            {
                var bounds = artifact.SchematicBounds;
                var label = string.Equals(bounds.SystemName, "LEGEND", StringComparison.OrdinalIgnoreCase)
                    ? LocalizationService.T("Zoom xem bảng Legend", "Zoom to Legend")
                    : LocalizationService.T("Zoom xem sơ đồ", "Zoom to Schematic");
                var zoomSchBtn = new Button { Content = label, Style = chipStyle };
                zoomSchBtn.Click += async (s, e) =>
                {
                    await _agentService.ToolRegistry.ZoomToSchematicAsync(bounds);
                    StatusText.Text = label;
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
