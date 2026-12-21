using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AutoCADMepAi.Services;
using AutoCADMepAi.Services.Cad;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCADMepAi.UI
{
    public class PipeSizingSummary
    {
        public string DrawingName { get; set; }
        public string BuildingType { get; set; }
        public double Alpha { get; set; }
        public int WcCount { get; set; }
        public int LavaboCount { get; set; }
        public int UrinalCount { get; set; }
        public int ShowerCount { get; set; }
        public int SinkCount { get; set; }
        public int FloorDrainCount { get; set; }
        public double TotalSupplyUnits { get; set; }
        public double SupplyFlowLs { get; set; }
        public double SupplyFlowM3h { get; set; }
        public string SupplyPprPipe { get; set; }
        public double SupplyVelocityMs { get; set; }
        public double DrainageFlowLs { get; set; }
        public string DrainageUpvcPipe { get; set; }
    }

    public partial class PipeSizerWindow : Window
    {
        private PipeSizingSummary _summary;

        public PipeSizerWindow()
        {
            InitializeComponent();
            ApplyLocalization();
            TryAutoCountFromDrawing();
            Recalculate();
        }

        private void ApplyLocalization()
        {
            Title = LocalizationService.T(
                "PolaMEP — Tính ống Cấp thoát nước (Pipe Sizer)",
                "PolaMEP — Plumbing Pipe Sizer");
            HeaderTitle.Text = LocalizationService.T(
                "Tính đường kính Ống Cấp PPR & Thoát uPVC (TCVN 4513 / 4474)",
                "Supply PPR & Drainage uPVC Pipe Sizer (TCVN 4513 / 4474)");
            BuildingLabel.Text = LocalizationService.T(
                "Loại công trình (Hệ số đồng thời α theo TCVN 4513):",
                "Building Type (Simultaneity factor α):");
            ResultTitle.Text = LocalizationService.T(
                "KẾT QUẢ TÍNH ỐNG CẤP & THOÁT NƯỚC",
                "SUPPLY & DRAINAGE PIPE SIZING RESULT");
            CopyBtn.Content = LocalizationService.T("Copy kết quả", "Copy Result");
            ExportBtn.Content = LocalizationService.T("Xuất Excel (.xlsx)", "Export Excel (.xlsx)");
            CloseBtn.Content = LocalizationService.T("Đóng", "Close");
        }

        private void TryAutoCountFromDrawing()
        {
            try
            {
                var doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;

                int wc = 0, lav = 0, uri = 0, shw = 0, snk = 0, fd = 0;
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                        if (br == null) continue;
                        var btrId = br.DynamicBlockTableRecord.IsValid ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                        var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                        var name = (btr?.Name ?? "").ToUpperInvariant();
                        if (string.IsNullOrEmpty(name)) continue;

                        if (name.Contains("WC") || name.Contains("TOILET") || name.Contains("BAN_CAU") || name.Contains("BON_CAU")) wc++;
                        else if (name.Contains("LAVABO") || name.Contains("BASIN") || name.Contains("CHAU_RUA_MAT")) lav++;
                        else if (name.Contains("URINAL") || name.Contains("TIEU")) uri++;
                        else if (name.Contains("SHOWER") || name.Contains("VOI_SEN") || name.Contains("SEN_TAM")) shw++;
                        else if (name.Contains("SINK") || name.Contains("CHAU_BEP") || name.Contains("KITCHEN")) snk++;
                        else if (name.Contains("PHEU") || name.Contains("FLOOR_DRAIN") || name.StartsWith("FD")) fd++;
                    }
                    tr.Commit();
                }

                int total = wc + lav + uri + shw + snk + fd;
                if (total > 0)
                {
                    WcBox.Text = wc.ToString();
                    LavaboBox.Text = lav.ToString();
                    UrinalBox.Text = uri.ToString();
                    ShowerBox.Text = shw.ToString();
                    SinkBox.Text = snk.ToString();
                    DrainBox.Text = fd.ToString();
                    AutoScanNote.Text = LocalizationService.T(
                        $"✓ Đã tự quét từ bản vẽ: {total} thiết bị vệ sinh (bạn có thể chỉnh lại số lượng).",
                        $"✓ Auto-detected {total} sanitary fixtures from drawing (editable).");
                }
                else
                {
                    AutoScanNote.Text = LocalizationService.T(
                        "ℹ Không tìm thấy Block thiết bị vệ sinh trên bản vẽ — đang dùng bộ số liệu mẫu.",
                        "ℹ No sanitary fixture blocks detected — using sample counts.");
                }
            }
            catch { }
        }

        private void Inputs_Changed(object sender, EventArgs e)
        {
            Recalculate();
        }

        private void Recalculate()
        {
            if (SupplyBigText == null || WcBox == null) return;

            int wc = ParseInt(WcBox.Text);
            int lav = ParseInt(LavaboBox.Text);
            int uri = ParseInt(UrinalBox.Text);
            int shw = ParseInt(ShowerBox.Text);
            int snk = ParseInt(SinkBox.Text);
            int fd = ParseInt(DrainBox.Text);

            var selItem = BuildingCombo.SelectedItem as ComboBoxItem;
            double alpha = 1.5;
            if (selItem?.Tag != null)
            {
                double.TryParse(selItem.Tag.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out alpha);
            }

            // Đương lượng cấp nước theo TCVN 4513:1988 (1 đơn vị ≈ 0.2 l/s):
            // WC (két xả): 0.5 | Lavabo: 0.33 | Tiểu nam: 0.5 | Sen tắm: 0.7 | Chậu bếp: 0.7
            double nSupply = wc * 0.5 + lav * 0.33 + uri * 0.5 + shw * 0.7 + snk * 0.7;
            double qSupplyLs = nSupply > 0 ? 0.2 * alpha * Math.Sqrt(nSupply) : 0;
            double qSupplyM3h = qSupplyLs * 3.6;

            // Chọn đường kính ống cấp PPR (PN16/PN20) giữ vận tốc tối ưu 0.8 - 1.5 m/s
            // (OD mm, ID mm gần đúng)
            var pprOptions = new[]
            {
                (Label: "PPR D25 (DN20)", IdMm: 18.0),
                (Label: "PPR D32 (DN25)", IdMm: 23.2),
                (Label: "PPR D40 (DN32)", IdMm: 29.0),
                (Label: "PPR D50 (DN40)", IdMm: 36.2),
                (Label: "PPR D63 (DN50)", IdMm: 45.8),
                (Label: "PPR D75 (DN65)", IdMm: 54.4),
                (Label: "PPR D90 (DN80)", IdMm: 65.4),
                (Label: "PPR D110 (DN100)", IdMm: 79.8)
            };

            string chosenPpr = pprOptions[0].Label;
            double chosenVel = 0;
            foreach (var p in pprOptions)
            {
                double areaM2 = Math.PI * Math.Pow(p.IdMm / 1000.0, 2) / 4.0;
                double vel = (qSupplyLs / 1000.0) / areaM2;
                chosenPpr = p.Label;
                chosenVel = vel;
                if (vel <= 1.5) break;
            }

            // Lưu lượng thoát nước theo TCVN 4474: q_t = q_c + q_max_device (WC = 1.6 l/s, chậu/sen = 0.6 l/s)
            double qMaxDevice = wc > 0 ? 1.6 : (shw > 0 || snk > 0 ? 0.6 : (lav > 0 || uri > 0 || fd > 0 ? 0.4 : 0));
            double qDrainLs = qSupplyLs + qMaxDevice + fd * 0.1;

            string chosenUpvc;
            if (wc > 0)
            {
                if (qDrainLs <= 4.0 && wc <= 15) chosenUpvc = "uPVC D110 (i ≥ 2%)";
                else if (qDrainLs <= 8.5) chosenUpvc = "uPVC D140 / D160 (i ≥ 1.5%)";
                else chosenUpvc = "uPVC D200 (i ≥ 1%)";
            }
            else
            {
                if (qDrainLs <= 0.8) chosenUpvc = "uPVC D60 (i ≥ 2.5%)";
                else if (qDrainLs <= 1.8) chosenUpvc = "uPVC D75 (i ≥ 2%)";
                else if (qDrainLs <= 3.2) chosenUpvc = "uPVC D90 (i ≥ 2%)";
                else chosenUpvc = "uPVC D110 (i ≥ 2%)";
            }

            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            _summary = new PipeSizingSummary
            {
                DrawingName = doc != null ? Path.GetFileName(doc.Name) : "Untitled.dwg",
                BuildingType = selItem?.Content?.ToString() ?? "",
                Alpha = alpha,
                WcCount = wc,
                LavaboCount = lav,
                UrinalCount = uri,
                ShowerCount = shw,
                SinkCount = snk,
                FloorDrainCount = fd,
                TotalSupplyUnits = Math.Round(nSupply, 2),
                SupplyFlowLs = Math.Round(qSupplyLs, 2),
                SupplyFlowM3h = Math.Round(qSupplyM3h, 2),
                SupplyPprPipe = chosenPpr,
                SupplyVelocityMs = Math.Round(chosenVel, 2),
                DrainageFlowLs = Math.Round(qDrainLs, 2),
                DrainageUpvcPipe = chosenUpvc
            };

            SupplyBigText.Text = LocalizationService.T(
                $"• Ống Cấp nước đề xuất: {chosenPpr}",
                $"• Recommended Supply Pipe: {chosenPpr}");
            DrainBigText.Text = LocalizationService.T(
                $"• Ống Thoát nước đề xuất: {chosenUpvc}",
                $"• Recommended Drainage Pipe: {chosenUpvc}");
            ResultDetailText.Text = LocalizationService.T(
                $"• Tổng đương lượng cấp N = {nSupply:0.00}  |  Lưu lượng cấp q_c = {qSupplyLs:0.00} l/s ({qSupplyM3h:0.00} m³/h)\n" +
                $"• Vận tốc nước trong ống cấp: {chosenVel:0.00} m/s (Tiêu chuẩn: 0.8 – 1.5 m/s)\n" +
                $"• Lưu lượng thoát tính toán q_t = {qDrainLs:0.00} l/s (TCVN 4474:1987)\n" +
                $"• Ghi chú: Nhánh thoát riêng WC tối thiểu D110, nhánh Lavabo/Phễu tối thiểu D60.",
                $"• Total Supply Units N = {nSupply:0.00}  |  Design Flow q_c = {qSupplyLs:0.00} l/s ({qSupplyM3h:0.00} m³/h)\n" +
                $"• Supply Water Velocity: {chosenVel:0.00} m/s (Target: 0.8 – 1.5 m/s)\n" +
                $"• Design Drainage Flow q_t = {qDrainLs:0.00} l/s (TCVN 4474)\n" +
                $"• Note: Minimum branch for WC is D110; Lavabo/Floor Drain minimum D60.");
        }

        private static int ParseInt(string text)
        {
            return int.TryParse(text?.Trim(), out int v) && v > 0 ? v : 0;
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (_summary == null) return;
            var txt = $"{SupplyBigText.Text}\n{DrainBigText.Text}\n{ResultDetailText.Text}";
            Clipboard.SetText(txt);
            MessageBox.Show(
                LocalizationService.T("Đã copy kết quả tính ống Cấp thoát nước!", "Pipe sizing summary copied to clipboard!"),
                "PolaMEP", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (_summary == null) return;
            try
            {
                string outDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                var doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc != null && !string.IsNullOrEmpty(doc.Name) && File.Exists(doc.Name))
                {
                    outDir = Path.GetDirectoryName(doc.Name) ?? outDir;
                }
                string filePath = Path.Combine(outDir, $"PIPE_SIZING_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
                var cfg = BlockMappingService.Load();
                ExcelXlsxWriter.ExportPipeSizingWorkbook(_summary, cfg, filePath);

                Process.Start(new ProcessStartInfo { FileName = filePath, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi xuất Excel: {ex.Message}", "PolaMEP", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
