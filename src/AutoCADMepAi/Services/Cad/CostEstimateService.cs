using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;

namespace AutoCADMepAi.Services.Cad
{
    public class CostEstimateLine
    {
        public string SystemGroup { get; set; }
        public string DisplayName { get; set; }
        public string Unit { get; set; }
        public int Quantity { get; set; }
        public double MaterialUnitPriceVnd { get; set; }
        public double LaborUnitPriceVnd { get; set; }
    }

    public class CostEstimateReport
    {
        public string DrawingName { get; set; }
        public List<CostEstimateLine> Lines { get; set; } = new List<CostEstimateLine>();
        public double TotalMaterialVnd { get; set; }
        public double TotalLaborVnd { get; set; }
        public double VatPercent { get; set; } = 10.0;
        public double GrandTotalVnd { get; set; }
        public string ExportedExcelPath { get; set; }
    }

    /// <summary>
    /// Lập Dự toán Khái toán MEP/ELV 1-click (BOQ → Bảng Giá vật tư + nhân công + VAT 10% ra Excel .xlsx).
    /// </summary>
    public static class CostEstimateService
    {
        public static CostEstimateReport GenerateCostEstimate(Document doc, double vatPercent = 10.0)
        {
            var settings = SettingsService.Load();
            var cfg = BlockMappingService.Load();
            var boq = BoqService.ExtractBoq(doc, "all", "", "", false, settings.DrawingUnitToMeters, true, true);

            var report = new CostEstimateReport
            {
                DrawingName = boq.DrawingName,
                VatPercent = vatPercent
            };

            foreach (var b in boq.Blocks)
            {
                var rule = BlockMappingService.MatchBlock(cfg, b.BlockName);
                double matPrice = (rule != null && rule.MaterialUnitPriceVnd > 0)
                    ? rule.MaterialUnitPriceVnd
                    : InferDefaultMaterialPrice(b.DisplayName, b.SystemGroup);
                double labPrice = (rule != null && rule.LaborUnitPriceVnd > 0)
                    ? rule.LaborUnitPriceVnd
                    : Math.Round((matPrice * 0.20) / 1000.0) * 1000.0;

                report.Lines.Add(new CostEstimateLine
                {
                    SystemGroup = b.SystemGroup,
                    DisplayName = b.DisplayName,
                    Unit = string.IsNullOrWhiteSpace(b.Unit) ? "Bộ" : b.Unit,
                    Quantity = b.Count,
                    MaterialUnitPriceVnd = matPrice,
                    LaborUnitPriceVnd = labPrice
                });

                report.TotalMaterialVnd += b.Count * matPrice;
                report.TotalLaborVnd += b.Count * labPrice;
            }

            double subTotal = report.TotalMaterialVnd + report.TotalLaborVnd;
            report.GrandTotalVnd = subTotal * (1.0 + vatPercent / 100.0);

            string outDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!string.IsNullOrEmpty(doc.Name) && File.Exists(doc.Name))
                outDir = Path.GetDirectoryName(doc.Name) ?? outDir;

            string excelPath = Path.Combine(outDir, $"DU_TOAN_MEP_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            ExcelXlsxWriter.ExportCostEstimateWorkbook(report, cfg, excelPath);
            report.ExportedExcelPath = excelPath;

            doc.Editor.WriteMessage(
                $"\n[PolaMEP] ĐÃ LẬP DỰ TOÁN KHÁI TOÁN MEP/ELV ({report.Lines.Count} hạng mục):" +
                $"\n  • Tiền Vật tư: {report.TotalMaterialVnd:N0} VNĐ | Nhân công: {report.TotalLaborVnd:N0} VNĐ" +
                $"\n  • Tổng cộng (đã gồm VAT {vatPercent:0}%): {report.GrandTotalVnd:N0} VNĐ" +
                $"\n  • File Excel Dự toán: {excelPath}\n");

            try { Process.Start(new ProcessStartInfo { FileName = excelPath, UseShellExecute = true }); } catch { }
            return report;
        }

        private static double InferDefaultMaterialPrice(string name, string system)
        {
            string u = ((name ?? "") + " " + (system ?? "")).ToUpperInvariant();
            if (u.Contains("CAMERA") || u.Contains("CCTV")) return 2850000;
            if (u.Contains("NVR") || u.Contains("SWITCH")) return 8500000;
            if (u.Contains("WIFI") || u.Contains("AP")) return 2400000;
            if (u.Contains("LOA") || u.Contains("SPEAKER") || u.Contains("PA")) return 650000;
            if (u.Contains("KHÓI") || u.Contains("NHIỆT") || u.Contains("SMOKE") || u.Contains("BÁO CHÁY")) return 450000;
            if (u.Contains("SPRINKLER") || u.Contains("ĐẦU PHUN")) return 220000;
            if (u.Contains("TỦ ĐIỆN") || u.Contains("DB") || u.Contains("PANEL")) return 6500000;
            if (u.Contains("ĐÈN") || u.Contains("LED") || u.Contains("LIGHT")) return 480000;
            if (u.Contains("Ổ CẮM") || u.Contains("SOCKET") || u.Contains("CÔNG TẮC")) return 155000;
            return 350000;
        }
    }
}
