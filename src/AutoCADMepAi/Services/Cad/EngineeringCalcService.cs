using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.ApplicationServices;

namespace AutoCADMepAi.Services.Cad
{
    public class LoadScheduleRow
    {
        public string Group { get; set; }
        public string DeviceName { get; set; }
        public int Quantity { get; set; }
        public double UnitPowerW { get; set; }
        public double DemandFactorKs { get; set; }
        public double PowerFactorCosPhi { get; set; }
        public double CalculatedCurrentA { get; set; }
        public string RecommendedBreaker { get; set; }
        public string RecommendedCable { get; set; }
    }

    public class LoadScheduleReport
    {
        public string DrawingName { get; set; }
        public double TotalInstalledKw { get; set; }
        public double TotalDemandKw { get; set; }
        public double MainCurrent3PhaseA { get; set; }
        public string MainBreaker { get; set; }
        public string MainCable { get; set; }
        public List<LoadScheduleRow> Rows { get; set; } = new List<LoadScheduleRow>();
        public string ExportedExcelPath { get; set; }
    }

    public class ElvSizingReport
    {
        public string DrawingName { get; set; }
        public int CameraCount { get; set; }
        public int WifiApCount { get; set; }
        public int LanPortCount { get; set; }
        public int PaSpeakerCount { get; set; }
        public int FireDeviceCount { get; set; }

        // CCTV
        public double BitratePerCamMbps { get; set; } = 4.0;
        public int StorageDays { get; set; } = 30;
        public double TotalBandwidthMbps { get; set; }
        public double RequiredStorageTb { get; set; }
        public string RecommendedNvr { get; set; }
        public int RecommendedHdd8TbCount { get; set; }

        // Switch PoE
        public int TotalPoePortsNeeded { get; set; }
        public int TotalPortsWithSpare { get; set; }
        public double TotalPoeWatts { get; set; }
        public string RecommendedSwitch { get; set; }

        // PA & UPS
        public double PaAmplifierWatts { get; set; }
        public string RecommendedPaAmp { get; set; }
        public double TotalElvRackWatts { get; set; }
        public string RecommendedUps { get; set; }

        public string ExportedExcelPath { get; set; }
    }

    /// <summary>
    /// Nhóm Tính toán Kỹ thuật MEP/ELV từ dữ liệu BOQ mặt bằng:
    /// 1. Bảng phụ tải Tủ điện (Load Schedule - TCVN 9206) + chọn CB & tiết diện cáp.
    /// 2. Tính cấu hình hệ ELV (CCTV NVR 30 ngày, Switch PoE, Amply PA, UPS dự phòng).
    /// </summary>
    public static class EngineeringCalcService
    {
        public static LoadScheduleReport CalculateLoadSchedule(Document doc, string scope = "all")
        {
            var mapping = BlockMappingService.Load();
            var boq = BoqService.ExtractBoq(doc, scope, "", "", exportCsv: false, unitToMeters: 0.001, excludeNonMep: true, includeNestedBlocks: true);

            var report = new LoadScheduleReport
            {
                DrawingName = Path.GetFileName(doc.Name)
            };

            foreach (var b in boq.Blocks)
            {
                EstimateElectricalSpec(b, out double unitW, out double ks, out double cosPhi, out string group);
                double pInstalledKw = b.Count * unitW / 1000.0;
                double pDemandKw = pInstalledKw * ks;
                double current1P = pDemandKw * 1000.0 / (220.0 * cosPhi);

                report.Rows.Add(new LoadScheduleRow
                {
                    Group = group,
                    DeviceName = b.DisplayName,
                    Quantity = b.Count,
                    UnitPowerW = unitW,
                    DemandFactorKs = ks,
                    PowerFactorCosPhi = cosPhi,
                    CalculatedCurrentA = Math.Round(current1P, 2),
                    RecommendedBreaker = SelectMcb1Phase(current1P),
                    RecommendedCable = SelectCable1Phase(current1P)
                });
            }

            report.TotalInstalledKw = Math.Round(report.Rows.Sum(r => r.Quantity * r.UnitPowerW / 1000.0), 2);
            report.TotalDemandKw = Math.Round(report.Rows.Sum(r => r.Quantity * r.UnitPowerW * r.DemandFactorKs / 1000.0), 2);

            double avgCosPhi = 0.85;
            report.MainCurrent3PhaseA = report.TotalDemandKw > 0
                ? Math.Round(report.TotalDemandKw * 1000.0 / (1.732 * 380.0 * avgCosPhi), 2)
                : 0;
            report.MainBreaker = SelectMccb3Phase(report.MainCurrent3PhaseA);
            report.MainCable = SelectCable3Phase(report.MainCurrent3PhaseA);

            var exportDir = SettingsService.GetExportDirectory();
            var safeName = Path.GetFileNameWithoutExtension(report.DrawingName);
            foreach (var c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');
            var xlsxPath = Path.Combine(exportDir, $"LOAD_SCHEDULE_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            report.ExportedExcelPath = ExcelXlsxWriter.ExportLoadScheduleWorkbook(report, mapping, xlsxPath);

            return report;
        }

        public static ElvSizingReport CalculateElvSizing(
            Document doc,
            int storageDays = 30,
            double bitrateMbps = 4.0,
            int? overrideCameras = null,
            int? overrideWifiAps = null,
            int? overridePaSpeakers = null)
        {
            var mapping = BlockMappingService.Load();
            var boq = BoqService.ExtractBoq(doc, "all", "", "", exportCsv: false, unitToMeters: 0.001, excludeNonMep: true, includeNestedBlocks: true);

            int cams = 0, wifi = 0, lan = 0, pa = 0, fire = 0;
            foreach (var b in boq.Blocks)
            {
                var uSys = (b.SystemGroup ?? "").ToUpperInvariant();
                var uName = $"{b.BlockName} {b.DisplayName}".ToUpperInvariant();

                if (uSys.Contains("CCTV") || uName.Contains("CAM"))
                {
                    if (!uName.Contains("NVR")) cams += b.Count;
                }
                else if (uName.Contains("WIFI") || uName.Contains("WI-FI") || uName.Contains("AP"))
                {
                    wifi += b.Count;
                }
                else if (uSys.Contains("LAN") || uName.Contains("RJ45") || uName.Contains("LAN"))
                {
                    if (!uName.Contains("SW") && !uName.Contains("RACK")) lan += b.Count;
                }
                else if (uSys.Contains("PA") || uSys.Contains("ÂM THANH") || uName.Contains("SPK") || uName.Contains("LOA"))
                {
                    pa += b.Count;
                }
                else if (uSys.Contains("CHÁY") || uName.Contains("SMOKE") || uName.Contains("HEAT") || uName.Contains("MCP") || uName.Contains("BELL"))
                {
                    fire += b.Count;
                }
            }

            if (overrideCameras.HasValue) cams = overrideCameras.Value;
            if (overrideWifiAps.HasValue) wifi = overrideWifiAps.Value;
            if (overridePaSpeakers.HasValue) pa = overridePaSpeakers.Value;

            int days = storageDays > 0 ? storageDays : 30;
            double br = bitrateMbps > 0 ? bitrateMbps : 4.0;

            var report = new ElvSizingReport
            {
                DrawingName = Path.GetFileName(doc.Name),
                CameraCount = cams,
                WifiApCount = wifi,
                LanPortCount = lan,
                PaSpeakerCount = pa,
                FireDeviceCount = fire,
                StorageDays = days,
                BitratePerCamMbps = br
            };

            // 1. CCTV & NVR (dự phòng 15% định dạng ổ cứng & overhead)
            report.TotalBandwidthMbps = Math.Round(cams * br, 1);
            report.RequiredStorageTb = Math.Round(cams * br * 3600.0 * 24.0 * days / (8.0 * 1024.0 * 1024.0) * 1.15, 2);
            report.RecommendedHdd8TbCount = report.RequiredStorageTb > 0 ? (int)Math.Ceiling(report.RequiredStorageTb / 7.2) : 0;
            report.RecommendedNvr = SelectNvr(cams);

            // 2. Switch PoE (+20% port dự phòng, 12W/Camera, 18W/Wi-Fi AP, headroom 25%)
            report.TotalPoePortsNeeded = cams + wifi;
            report.TotalPortsWithSpare = (int)Math.Ceiling((cams + wifi + lan) * 1.2);
            report.TotalPoeWatts = Math.Round((cams * 12.0 + wifi * 18.0) * 1.25, 0);
            report.RecommendedSwitch = SelectSwitchPoe(report.TotalPortsWithSpare, report.TotalPoeWatts);

            // 3. PA & UPS (6W/loa + 25% dự phòng; UPS Online 30-60 phút)
            report.PaAmplifierWatts = Math.Round(pa * 6.0 * 1.25, 0);
            report.RecommendedPaAmp = SelectPaAmp(report.PaAmplifierWatts);

            double nvrW = cams > 0 ? 60.0 + report.RecommendedHdd8TbCount * 10.0 : 0;
            double swW = report.TotalPoeWatts + (report.TotalPortsWithSpare > 0 ? 35.0 : 0);
            double fireW = fire > 0 ? 50.0 : 0;
            report.TotalElvRackWatts = Math.Round(nvrW + swW + report.PaAmplifierWatts + fireW, 0);
            report.RecommendedUps = SelectUps(report.TotalElvRackWatts);

            var exportDir = SettingsService.GetExportDirectory();
            var safeName = Path.GetFileNameWithoutExtension(report.DrawingName);
            foreach (var c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');
            var xlsxPath = Path.Combine(exportDir, $"ELV_SIZING_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            report.ExportedExcelPath = ExcelXlsxWriter.ExportElvSizingWorkbook(report, mapping, xlsxPath);

            return report;
        }

        private static void EstimateElectricalSpec(BlockCountItem b, out double unitW, out double ks, out double cosPhi, out string group)
        {
            var s = $"{b.SystemGroup} {b.BlockName} {b.DisplayName}".ToUpperInvariant();
            if (s.Contains("CHIẾU SÁNG") || s.Contains("LED") || s.Contains("ĐÈN") || s.Contains("EXIT") || s.Contains("LIGHT"))
            {
                group = "Chiếu sáng"; unitW = s.Contains("EXIT") ? 5.0 : 18.0; ks = 0.85; cosPhi = 0.90;
            }
            else if (s.Contains("Ổ CẮM") || s.Contains("SOCKET") || s.Contains("OC"))
            {
                group = "Ổ cắm"; unitW = 250.0; ks = 0.60; cosPhi = 0.85;
            }
            else if (s.Contains("ĐIỀU HÒA") || s.Contains("AC") || s.Contains("FCU") || s.Contains("FAN") || s.Contains("PUMP"))
            {
                group = "Động lực / HVAC"; unitW = 1500.0; ks = 0.80; cosPhi = 0.85;
            }
            else
            {
                group = string.IsNullOrWhiteSpace(b.SystemGroup) ? "Phụ tải khác" : b.SystemGroup;
                unitW = 20.0; ks = 0.80; cosPhi = 0.85;
            }
        }

        private static string SelectMcb1Phase(double currentA)
        {
            int[] ratings = { 6, 10, 16, 20, 25, 32, 40, 50, 63 };
            double required = currentA * 1.25;
            foreach (var r in ratings) if (r >= required) return $"MCB 1P-{r}A (6kA)";
            return "MCCB 2P-100A";
        }

        private static string SelectMccb3Phase(double currentA)
        {
            if (currentA <= 0) return "MCB 3P-32A";
            int[] ratings = { 16, 20, 25, 32, 40, 50, 63, 80, 100, 125, 160, 200, 250, 320, 400 };
            double required = currentA * 1.25;
            foreach (var r in ratings) if (r >= required) return (r <= 63 ? $"MCB 3P-{r}A" : $"MCCB 3P-{r}A (25kA)");
            return "MCCB 3P-630A (36kA)";
        }

        private static string SelectCable1Phase(double currentA)
        {
            if (currentA <= 10) return "Cu/PVC 2x1.5mm2 + E1.5";
            if (currentA <= 16) return "Cu/PVC 2x2.5mm2 + E2.5";
            if (currentA <= 25) return "Cu/PVC 2x4mm2 + E4";
            if (currentA <= 35) return "Cu/PVC 2x6mm2 + E6";
            return "Cu/XLPE/PVC 2x10mm2 + E10";
        }

        private static string SelectCable3Phase(double currentA)
        {
            if (currentA <= 25) return "Cu/XLPE/PVC 4x4mm2 + E4";
            if (currentA <= 35) return "Cu/XLPE/PVC 4x6mm2 + E6";
            if (currentA <= 50) return "Cu/XLPE/PVC 4x10mm2 + E10";
            if (currentA <= 75) return "Cu/XLPE/PVC 4x16mm2 + E16";
            if (currentA <= 100) return "Cu/XLPE/PVC 4x25mm2 + E16";
            if (currentA <= 130) return "Cu/XLPE/PVC 4x35mm2 + E16";
            if (currentA <= 170) return "Cu/XLPE/PVC 4x50mm2 + E25";
            return "Cu/XLPE/PVC 4x70mm2 + E35";
        }

        private static string SelectNvr(int cams)
        {
            if (cams <= 0) return "Không có Camera";
            if (cams <= 8) return "1 x NVR 8 kênh (2 HDD bays)";
            if (cams <= 16) return "1 x NVR 16 kênh (4 HDD bays)";
            if (cams <= 32) return "1 x NVR 32 kênh (4-8 HDD bays)";
            if (cams <= 64) return "1 x NVR 64 kênh (8 HDD bays)";
            int count = (int)Math.Ceiling(cams / 64.0);
            return $"{count} x NVR 64 kênh (8 HDD bays)";
        }

        private static string SelectSwitchPoe(int ports, double watts)
        {
            if (ports <= 0) return "Không có thiết bị mạng";
            if (ports <= 8) return $"1 x Switch PoE 8-port (nguồn >= {Math.Max(120, (int)watts)}W)";
            if (ports <= 16) return $"1 x Switch PoE 16-port (nguồn >= {Math.Max(250, (int)watts)}W)";
            if (ports <= 24) return $"1 x Switch PoE 24-port (nguồn >= {Math.Max(370, (int)watts)}W)";
            int n24 = (int)Math.Ceiling(ports / 24.0);
            return $"{n24} x Switch PoE 24-port (370W/switch)";
        }

        private static string SelectPaAmp(double watts)
        {
            if (watts <= 0) return "Không có loa PA";
            int[] std = { 60, 120, 240, 360, 480, 650, 1000 };
            foreach (var w in std) if (w >= watts) return $"1 x Amply PA {w}W";
            return $"{(int)Math.Ceiling(watts / 500.0)} x Amply PA 500W";
        }

        private static string SelectUps(double watts)
        {
            if (watts <= 0) return "1 x UPS Online 1kVA";
            double va = watts / 0.8 * 1.25;
            if (va <= 1000) return "1 x UPS Online 1kVA (900W)";
            if (va <= 2000) return "1 x UPS Online 2kVA (1800W)";
            if (va <= 3000) return "1 x UPS Online 3kVA (2700W)";
            if (va <= 6000) return "1 x UPS Online 6kVA (5400W)";
            return "1 x UPS Online 10kVA (9000W)";
        }
    }
}
