using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AutoCADMepAi.Services;
using AutoCADMepAi.Services.Cad;

namespace AutoCADMepAi.UI
{
    public partial class RiserDiagramWindow : Window
    {
        public RiserSpec ResultSpec { get; private set; }

        public RiserDiagramWindow()
        {
            InitializeComponent();
            Title = LocalizationService.T(
                "PolaMEP — Tự vẽ Sơ đồ Trục đứng (Auto Riser Diagram)",
                "PolaMEP — Auto Riser Diagram");
            HeaderTitle.Text = LocalizationService.T(
                "Dựng nhanh Sơ đồ Nguyên lý Trục đứng (Auto Riser)",
                "Generate Vertical MEP/ELV Riser Diagram");
            CloseBtn.Content = LocalizationService.T("Đóng", "Close");
            DrawBtn.Content = LocalizationService.T("Chọn điểm & Vẽ trên CAD", "Pick Point & Draw on CAD");
        }

        private void Draw_Click(object sender, RoutedEventArgs e)
        {
            int basements = int.TryParse(BasementBox.Text?.Trim(), out int b) && b >= 0 ? b : 2;
            int floors = int.TryParse(FloorBox.Text?.Trim(), out int f) && f >= 1 ? f : 15;
            double fh = double.TryParse(HeightBox.Text?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out double h) && h > 1 ? h : 3.3;
            string sys = (SystemCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ELEC";

            ResultSpec = new RiserSpec
            {
                Title = string.IsNullOrWhiteSpace(TitleBox.Text) ? "SƠ ĐỒ NGUYÊN LÝ TRỤC ĐỨNG MEP" : TitleBox.Text.Trim(),
                SystemCode = sys,
                Basements = basements,
                Floors = floors,
                FloorHeightM = fh
            };
            DialogResult = true;
            Close();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
