using System;
using System.Windows;
using System.Windows.Controls;
using AutoCADMepAi.Services;
using AutoCADMepAi.Services.Cad;

namespace AutoCADMepAi.UI
{
    public partial class CableTraySizerWindow : Window
    {
        public bool DrawRequested { get; private set; }
        public CableTrayCalcResult LastResult { get; private set; }

        public CableTraySizerWindow()
        {
            InitializeComponent();
            ApplyLocalization();
            Recalculate();
        }

        private void ApplyLocalization()
        {
            Title = LocalizationService.T(
                "PolaMEP — Tính tiết diện Máng cáp / Thang cáp (Cable Tray Sizer)",
                "PolaMEP — Cable Tray Sizer");
            HeaderTitle.Text = LocalizationService.T(
                "Tính kích thước Máng / Thang cáp (TCVN 9207 / IEC ≤ 40%)",
                "Cable Tray & Ladder Sizing (TCVN 9207 / IEC ≤ 40% Fill)");
            ResultTitle.Text = LocalizationService.T("KẾT QUẢ CHỌN MÁNG CÁP / THANG CÁP", "RECOMMENDED CABLE TRAY");
            CloseBtn.Content = LocalizationService.T("Đóng", "Close");
            DrawBtn.Content = LocalizationService.T("Vẽ máng cáp 2 nét trên CAD", "Draw 2-Line Tray on CAD");
        }

        private void Inputs_Changed(object sender, EventArgs e) => Recalculate();

        private void Recalculate()
        {
            if (SizeBigText == null || Cat6Box == null) return;

            int nCat6 = ParseInt(Cat6Box.Text);
            int nFire = ParseInt(FireBox.Text);
            int nFiber = ParseInt(FiberBox.Text);
            int n25 = ParseInt(Cxv25Box.Text);
            int n16 = ParseInt(Cxv16Box.Text);
            int n50 = ParseInt(Cxv50Box.Text);

            // Diện tích mặt cắt ngoài (mm²) = π * D² / 4 (tính kèm khoảng hở xếp bó × 1.15)
            double area =
                nCat6 * CircleArea(6.2) +
                nFire * CircleArea(8.5) +
                nFiber * CircleArea(9.0) +
                n25 * CircleArea(10.5) +
                n16 * CircleArea(21.0) +
                n50 * CircleArea(32.0);
            area *= 1.15;

            int h = 100;
            if (HeightCombo.SelectedItem is ComboBoxItem hi && int.TryParse(hi.Tag?.ToString(), out int ph)) h = ph;

            double maxFill = 40;
            if (FillCombo.SelectedItem is ComboBoxItem fi && double.TryParse(fi.Tag?.ToString(), out double pf)) maxFill = pf;

            LastResult = CableTrayService.Calculate(area, maxFill, h);
            int totalCables = nCat6 + nFire + nFiber + n25 + n16 + n50;

            SizeBigText.Text = $"CT {LastResult.TrayWidthMm} × {LastResult.TrayHeightMm} mm";
            ResultDetailText.Text = LocalizationService.T(
                $"• Tổng số sợi cáp: {totalCables} sợi  |  Tổng tiết diện bó cáp: {LastResult.TotalCableAreaMm2:0} mm²\n" +
                $"• Tỷ lệ lấp đầy thực tế: {LastResult.ActualFillPercent:0.0}% (Giới hạn cho phép ≤ {LastResult.MaxFillPercent:0}%)\n" +
                $"• Dự phòng mở rộng còn lại: {Math.Max(0, LastResult.MaxFillPercent - LastResult.ActualFillPercent):0.0}%  |  Layer vẽ: {CableTrayService.TrayLayer}",
                $"• Total Cables: {totalCables}  |  Total Bundle Area: {LastResult.TotalCableAreaMm2:0} mm²\n" +
                $"• Actual Fill Ratio: {LastResult.ActualFillPercent:0.0}% (Limit ≤ {LastResult.MaxFillPercent:0}%)\n" +
                $"• Spare Capacity: {Math.Max(0, LastResult.MaxFillPercent - LastResult.ActualFillPercent):0.0}%  |  CAD Layer: {CableTrayService.TrayLayer}");
        }

        private static double CircleArea(double d) => Math.PI * d * d / 4.0;
        private static int ParseInt(string s) => int.TryParse(s?.Trim(), out int v) && v > 0 ? v : 0;

        private void Draw_Click(object sender, RoutedEventArgs e)
        {
            Recalculate();
            DrawRequested = true;
            DialogResult = true;
            Close();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DrawRequested = false;
            DialogResult = false;
            Close();
        }
    }
}
