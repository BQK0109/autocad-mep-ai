using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AutoCADMepAi.Services;
using AutoCADMepAi.Services.Cad;

namespace AutoCADMepAi.UI
{
    public partial class DuctSizerWindow : Window
    {
        public bool DrawRequested { get; private set; }
        public DuctCalculationResult LastResult { get; private set; }

        public DuctSizerWindow()
        {
            InitializeComponent();
            ApplyLocalization();
            Recalculate();
        }

        private void ApplyLocalization()
        {
            Title = LocalizationService.T(
                "PolaMEP — Tính nhanh Ống gió HVAC (Duct Sizer)",
                "PolaMEP — HVAC Duct Sizer");
            HeaderTitle.Text = LocalizationService.T(
                "Tính nhanh Kích thước Ống gió HVAC (ASHRAE / TCVN 5687)",
                "HVAC Duct Sizing Calculator (ASHRAE / TCVN 5687)");
            AirflowLabel.Text = LocalizationService.T("Lưu lượng gió Q (CMH / m³/h):", "Airflow Q (CMH / m³/h):");
            VelocityLabel.Text = LocalizationService.T("Vận tốc thiết kế v (m/s):", "Target Velocity v (m/s):");
            ShapeLabel.Text = LocalizationService.T("Tiết diện ống gió:", "Duct Cross-Section:");
            HeightLabel.Text = LocalizationService.T("Chiều cao ống H (mm):", "Duct Height H (mm):");
            ResultTitle.Text = LocalizationService.T("KẾT QUẢ CHỌN ỐNG GIÓ", "DUCT SIZING RESULT");
            CloseBtn.Content = LocalizationService.T("Đóng", "Close");
            DrawBtn.Content = LocalizationService.T("Vẽ ống gió 2 nét trên CAD", "Draw 2-Line Duct on CAD");
        }

        private void PresetVel_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string v)
            {
                VelocityBox.Text = v;
            }
        }

        private void Inputs_Changed(object sender, EventArgs e)
        {
            Recalculate();
        }

        private void Recalculate()
        {
            if (SizeBigText == null || AirflowBox == null || VelocityBox == null) return;

            double q = ParseDouble(AirflowBox.Text, 2500);
            double v = ParseDouble(VelocityBox.Text, 6.0);
            bool isRound = (ShapeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "round";
            int fixedH = 250;
            if (HeightCombo.SelectedItem is ComboBoxItem hItem && int.TryParse(hItem.Tag?.ToString(), out int parsedH))
            {
                fixedH = parsedH;
            }

            if (HeightPanel != null)
            {
                HeightPanel.IsEnabled = !isRound;
                HeightPanel.Opacity = isRound ? 0.45 : 1.0;
            }

            LastResult = HvacDuctService.Calculate(q, v, isRound, fixedH);

            SizeBigText.Text = isRound
                ? $"Ø{LastResult.DiameterMm} mm"
                : $"{LastResult.WidthMm} × {LastResult.HeightMm} mm";

            string aspectWarn = (!isRound && LastResult.AspectRatio > 4.0)
                ? LocalizationService.T("\n⚠ Tỷ lệ cạnh W/H > 4:1 — nên tăng chiều cao H!", "\n⚠ Aspect ratio W/H > 4:1 — increase height H!")
                : "";

            string lossStatus = LastResult.FrictionLossPaPerM <= 1.2
                ? LocalizationService.T("Đạt chuẩn (≤ 1.2 Pa/m)", "OK (≤ 1.2 Pa/m)")
                : LocalizationService.T("Tổn thất cao — nên tăng tiết diện", "High friction — consider larger duct");

            ResultDetailText.Text = LocalizationService.T(
                $"• Vận tốc thực tế: {LastResult.ActualVelocityMs:0.00} m/s  |  Đường kính tương đương De: {LastResult.EquivalentDiameterMm:0} mm\n" +
                $"• Tổn thất áp suất ma sát: {LastResult.FrictionLossPaPerM:0.00} Pa/m ({lossStatus})\n" +
                $"• Tỷ lệ cạnh W/H: {LastResult.AspectRatio:0.0}:1  |  Layer vẽ: {HvacDuctService.DuctLayer}{aspectWarn}",
                $"• Actual Velocity: {LastResult.ActualVelocityMs:0.00} m/s  |  Equiv. Dia De: {LastResult.EquivalentDiameterMm:0} mm\n" +
                $"• Friction Loss: {LastResult.FrictionLossPaPerM:0.00} Pa/m ({lossStatus})\n" +
                $"• Aspect Ratio W/H: {LastResult.AspectRatio:0.0}:1  |  CAD Layer: {HvacDuctService.DuctLayer}{aspectWarn}");
        }

        private static double ParseDouble(string text, double fallback)
        {
            if (double.TryParse(text?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out double val) && val > 0)
                return val;
            return fallback;
        }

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
