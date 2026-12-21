using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AutoCADMepAi.Services;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCADMepAi.UI
{
    public partial class VoltageDropWindow : Window
    {
        private static readonly double[] StandardSections =
            { 1.5, 2.5, 4, 6, 10, 16, 25, 35, 50, 70, 95, 120, 150, 185, 240 };

        public VoltageDropWindow()
        {
            InitializeComponent();
            ApplyLocalization();
            Recalculate();
        }

        private void ApplyLocalization()
        {
            Title = LocalizationService.T(
                "PolaMEP — Tính Sụt áp & Ngắn mạch tuyến cáp (TCVN 9206)",
                "PolaMEP — Voltage Drop & Short-Circuit Calculator");
            HeaderTitle.Text = LocalizationService.T(
                "Kiểm tra Sụt áp ΔU% & Ngắn mạch cuối tuyến (TCVN 9206)",
                "Voltage Drop ΔU% & End-of-Line Short-Circuit Check (IEC/TCVN 9206)");
            PickCadBtn.Content = LocalizationService.T("Đo chiều dài từ CAD", "Measure Length on CAD");
            CloseBtn.Content = LocalizationService.T("Đóng", "Close");
        }

        private void Inputs_Changed(object sender, EventArgs e) => Recalculate();

        private void Recalculate()
        {
            if (StatusBigText == null || PowerBox == null) return;

            bool is3Phase = (PhaseCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "3";
            double limitPct = ParseDouble((LoadTypeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), 5.0);
            double pKw = ParseDouble(PowerBox.Text, 25);
            double lenM = ParseDouble(LengthBox.Text, 65);
            double cosPhi = Math.Max(0.5, Math.Min(1.0, ParseDouble(CosPhiBox.Text, 0.85)));
            double sinPhi = Math.Sqrt(Math.Max(0, 1.0 - cosPhi * cosPhi));
            bool isCu = (MaterialCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() != "Al";
            double section = ParseDouble((SectionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), 10.0);

            double uNom = is3Phase ? 380.0 : 220.0;
            double rho = isCu ? 0.0225 : 0.036; // Ω.mm²/m ở 70°C
            double x0 = 0.00008; // Ω/m (cảm kháng cáp hạ thế)

            double iCalc = is3Phase
                ? (pKw * 1000.0) / (Math.Sqrt(3.0) * uNom * cosPhi)
                : (pKw * 1000.0) / (uNom * cosPhi);

            double CalcDeltaUPct(double sMm2)
            {
                double rLine = rho * lenM / sMm2;
                double xLine = x0 * lenM;
                double k = is3Phase ? Math.Sqrt(3.0) : 2.0;
                double duV = k * iCalc * (rLine * cosPhi + xLine * sinPhi);
                return (duV / uNom) * 100.0;
            }

            double duPct = CalcDeltaUPct(section);
            double duVolt = uNom * duPct / 100.0;
            bool pass = duPct <= limitPct;

            // Tìm tiết diện nhỏ nhất đạt chuẩn
            double recommendedS = StandardSections[StandardSections.Length - 1];
            foreach (var s in StandardSections)
            {
                if (CalcDeltaUPct(s) <= limitPct)
                {
                    recommendedS = s;
                    break;
                }
            }

            // Ước tính dòng ngắn mạch cuối tuyến (giả định trở kháng nguồn ~0.015 Ω)
            double rTotal = 0.015 + rho * lenM / section;
            double xTotal = 0.020 + x0 * lenM;
            double zTotal = Math.Sqrt(rTotal * rTotal + xTotal * xTotal);
            double iScKa = (uNom / (Math.Sqrt(3.0) * zTotal)) / 1000.0;

            StatusBigText.Text = pass
                ? LocalizationService.T($"✓ ĐẠT CHUẨN — ΔU = {duPct:0.00}% (≤ {limitPct:0}%)", $"✓ PASS — ΔU = {duPct:0.00}% (≤ {limitPct:0}%)")
                : LocalizationService.T($"✗ VƯỢT NGƯỠNG — ΔU = {duPct:0.00}% (> {limitPct:0}%)", $"✗ FAIL — ΔU = {duPct:0.00}% (> {limitPct:0}%)");
            StatusBigText.Foreground = pass
                ? new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99))
                : new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));

            string advice = pass
                ? LocalizationService.T("Tiết diện cáp đang chọn đạt yêu cầu sụt áp TCVN 9206.", "Selected cable section meets TCVN 9206 voltage drop limit.")
                : LocalizationService.T($"Đề xuất nâng tiết diện cáp lên tối thiểu: {recommendedS:0.#} mm²!", $"Recommend upgrading cable size to at least {recommendedS:0.#} mm²!");

            ResultDetailText.Text = LocalizationService.T(
                $"• Dòng điện tính toán Ib: {iCalc:0.1} A  |  Sụt áp tuyệt đối: {duVolt:0.2} V\n" +
                $"• Dòng ngắn mạch ước tính cuối tuyến Isc(3P): ≈ {iScKa:0.2} kA\n" +
                $"• Khuyến nghị: {advice}",
                $"• Design Current Ib: {iCalc:0.1} A  |  Voltage Drop: {duVolt:0.2} V\n" +
                $"• Est. End-of-Line 3P Short-Circuit Isc: ≈ {iScKa:0.2} kA\n" +
                $"• Advice: {advice}");
        }

        private void PickCadLength_Click(object sender, RoutedEventArgs e)
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            Hide();
            try
            {
                var ed = doc.Editor;
                var opt = new PromptEntityOptions("\nChọn tuyến cáp (Polyline / Line) trên bản vẽ để đo chiều dài: ");
                opt.SetRejectMessage("\nVui lòng chọn Polyline hoặc Line.");
                opt.AddAllowedClass(typeof(Curve), false);

                var res = ed.GetEntity(opt);
                if (res.Status == PromptStatus.OK)
                {
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var curve = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Curve;
                        if (curve != null)
                        {
                            double rawLen = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                            var settings = SettingsService.Load();
                            double meters = rawLen * settings.DrawingUnitToMeters;
                            LengthBox.Text = Math.Max(1.0, Math.Round(meters, 1)).ToString(CultureInfo.InvariantCulture);
                        }
                        tr.Commit();
                    }
                }
            }
            catch { }
            finally
            {
                Show();
                Activate();
                Recalculate();
            }
        }

        private static double ParseDouble(string s, double fallback)
        {
            if (double.TryParse(s?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out double v) && v > 0)
                return v;
            return fallback;
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
