using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using AutoCADMepAi.Models;
using AutoCADMepAi.Services.Cad;

namespace AutoCADMepAi.Services
{
    /// <summary>
    /// Xuất file Microsoft Excel (.xlsx) chuẩn OpenXML trực tiếp (không cần thư viện bên ngoài),
    /// hỗ trợ nhiều Sheet, công thức SUM, hệ số dự phòng, tiêu đề in đậm màu xanh và tiếng Việt Unicode.
    /// </summary>
    public static class ExcelXlsxWriter
    {
        public static string ExportBoqWorkbook(
            BoqSummaryResult boq,
            CompanyBoqConfig config,
            string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);

            double cableReserve = Math.Max(0, config?.CableReservePercent ?? 10.0) / 100.0;
            double deviceReserve = Math.Max(0, config?.DeviceReservePercent ?? 0.0) / 100.0;
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName)
                ? "CÔNG TY TƯ VẤN THIẾT KẾ MEP/ELV"
                : config.CompanyName;

            var sheets = new List<(string Name, string Xml)>
            {
                ("1. TONG HOP BOQ", BuildSummarySheet(boq, companyName, deviceReserve, cableReserve)),
                ("2. CHI TIET THIET BI", BuildDevicesSheet(boq, companyName, deviceReserve)),
                ("3. TUYEN DAY VA ONG", BuildLinearSheet(boq, companyName, cableReserve))
            };

            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "[Content_Types].xml", BuildContentTypes(sheets.Count));
                WriteEntry(zip, "_rels/.rels", BuildRootRels());
                WriteEntry(zip, "xl/workbook.xml", BuildWorkbookXml(sheets.Select(s => s.Name).ToList()));
                WriteEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRels(sheets.Count));
                WriteEntry(zip, "xl/styles.xml", BuildStylesXml());

                for (int i = 0; i < sheets.Count; i++)
                {
                    WriteEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", sheets[i].Xml);
                }
            }

            return filePath;
        }

        public static string ExportDiffWorkbook(CadDiffReport diff, CompanyBoqConfig config, string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName)
                ? "CÔNG TY TƯ VẤN THIẾT KẾ MEP/ELV"
                : config.CompanyName;

            var sheets = new List<(string Name, string Xml)>
            {
                ("1. CHENH LECH BOQ", BuildDiffSummarySheet(diff, companyName)),
                ("2. CHI TIET VI TRI", BuildDiffDetailSheet(diff, companyName))
            };

            WriteWorkbookZip(filePath, sheets);
            return filePath;
        }

        public static string ExportDrawingListWorkbook(
            List<DrawingListEntry> entries,
            CompanyBoqConfig config,
            string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName)
                ? "POLARIS CONSULTANTS — MEP/ELV"
                : config.CompanyName;

            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 22.0, 48.0, 12.0, 10.0, 28.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — DANH MỤC BẢN VẼ (DRAWING LIST)", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm} | Tổng số bản vẽ: {entries.Count}", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2),
                CellStr("SỐ HIỆU BẢN VẼ", 2),
                CellStr("TÊN BẢN VẼ", 2),
                CellStr("TỶ LỆ", 2),
                CellStr("REV", 2),
                CellStr("FILE NGUỒN (.DWG)", 2)
            });

            int idx = 1;
            foreach (var e in entries)
            {
                AppendRow(sb, row++, new[]
                {
                    CellNum(idx++, 3),
                    CellStr(e.DrawingNo, 3),
                    CellStr(e.DrawingTitle, 3),
                    CellStr(e.Scale, 3),
                    CellStr(e.Revision, 3),
                    CellStr(e.SourceFile, 3)
                });
            }

            AppendRow(sb, row++, new[]
            {
                CellStr("", 4),
                CellStr("TỔNG CỘNG", 4),
                CellStr($"{entries.Count} bản vẽ", 4),
                CellStr("", 4),
                CellStr("", 4),
                CellStr("", 4)
            });

            AppendSheetEnd(sb);
            WriteWorkbookZip(filePath, new List<(string, string)> { ("DANH MUC BAN VE", sb.ToString()) });
            return filePath;
        }

        public static string ExportPipeSizingWorkbook(
            UI.PipeSizingSummary summary,
            CompanyBoqConfig config,
            string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName)
                ? "POLARIS CONSULTANTS — MEP/ELV"
                : config.CompanyName;

            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 32.0, 14.0, 18.0, 28.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — BẢNG TÍNH ỐNG CẤP THOÁT NƯỚC (PIPE SIZER)", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Bản vẽ: {summary.DrawingName} | Công trình: {summary.BuildingType} | Ngày: {DateTime.Now:dd/MM/yyyy HH:mm}", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2), CellStr("Hạng mục / Thiết bị vệ sinh", 2), CellStr("Số lượng", 2),
                CellStr("Đương lượng / Giá trị", 2), CellStr("Ghi chú", 2)
            });

            AppendRow(sb, row++, new[] { CellNum(1, 3), CellStr("Bồn cầu (WC)", 3), CellNum(summary.WcCount, 3), CellNum(0.5, 3), CellStr("Nhánh thoát tối thiểu D110", 3) });
            AppendRow(sb, row++, new[] { CellNum(2, 3), CellStr("Chậu rửa mặt (Lavabo)", 3), CellNum(summary.LavaboCount, 3), CellNum(0.33, 3), CellStr("Nhánh thoát tối thiểu D60", 3) });
            AppendRow(sb, row++, new[] { CellNum(3, 3), CellStr("Bồn tiểu nam (Urinal)", 3), CellNum(summary.UrinalCount, 3), CellNum(0.5, 3), CellStr("Nhánh thoát tối thiểu D60", 3) });
            AppendRow(sb, row++, new[] { CellNum(4, 3), CellStr("Vòi sen tắm (Shower)", 3), CellNum(summary.ShowerCount, 3), CellNum(0.7, 3), CellStr("Cấp PPR D20/D25", 3) });
            AppendRow(sb, row++, new[] { CellNum(5, 3), CellStr("Chậu rửa bếp (Sink)", 3), CellNum(summary.SinkCount, 3), CellNum(0.7, 3), CellStr("Có bẫy mỡ / D60", 3) });
            AppendRow(sb, row++, new[] { CellNum(6, 3), CellStr("Phễu thu sàn (Floor Drain)", 3), CellNum(summary.FloorDrainCount, 3), CellNum(0.1, 3), CellStr("Thoát uPVC D60", 3) });
            row++;

            AppendRow(sb, row++, new[] { CellStr("", 4), CellStr("TỔNG ĐƯƠNG LƯỢNG CẤP N", 4), CellStr("", 4), CellNum(summary.TotalSupplyUnits, 4), CellStr($"Hệ số α = {summary.Alpha:0.0}", 4) });
            AppendRow(sb, row++, new[] { CellStr("", 4), CellStr("LƯU LƯỢNG CẤP TÍNH TOÁN (l/s)", 4), CellStr("", 4), CellNum(summary.SupplyFlowLs, 4), CellStr($"{summary.SupplyFlowM3h:0.00} m³/h (TCVN 4513)", 4) });
            AppendRow(sb, row++, new[] { CellStr("", 4), CellStr("ỐNG CẤP NƯỚC ĐỀ XUẤT", 4), CellStr("", 4), CellStr(summary.SupplyPprPipe, 4), CellStr($"Vận tốc v = {summary.SupplyVelocityMs:0.00} m/s", 4) });
            AppendRow(sb, row++, new[] { CellStr("", 4), CellStr("LƯU LƯỢNG THOÁT TÍNH TOÁN (l/s)", 4), CellStr("", 4), CellNum(summary.DrainageFlowLs, 4), CellStr("TCVN 4474:1987", 4) });
            AppendRow(sb, row++, new[] { CellStr("", 4), CellStr("ỐNG THOÁT NƯỚC ĐỀ XUẤT", 4), CellStr("", 4), CellStr(summary.DrainageUpvcPipe, 4), CellStr("Độ dốc tiêu chuẩn", 4) });

            AppendSheetEnd(sb);
            WriteWorkbookZip(filePath, new List<(string, string)> { ("TINH ONG CAP THOAT", sb.ToString()) });
            return filePath;
        }

        public static string ExportOpeningScheduleWorkbook(
            SleeveOpeningReport report,
            CompanyBoqConfig config,
            string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName) ? "POLARIS CONSULTANTS" : config.CompanyName;

            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 12.0, 22.0, 16.0, 14.0, 22.0, 22.0, 14.0, 14.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — BẢNG THỐNG KÊ LỖ MỞ XUYÊN TƯỜNG / SÀN (OPENING SCHEDULE)", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Bản vẽ: {report.DrawingName} | Ngày: {DateTime.Now:dd/MM/yyyy HH:mm} | Tổng số lỗ mở: {report.Openings.Count}", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2), CellStr("MÃ LỖ MỞ", 2), CellStr("HỆ THỐNG MEP", 2),
                CellStr("KÍCH THƯỚC", 2), CellStr("CAO ĐỘ BOP", 2), CellStr("LAYER MEP", 2),
                CellStr("LAYER TƯỜNG/DẦM", 2), CellStr("TỌA ĐỘ X", 2), CellStr("TỌA ĐỘ Y", 2)
            });

            int idx = 1;
            foreach (var o in report.Openings)
            {
                AppendRow(sb, row++, new[]
                {
                    CellNum(idx++, 3), CellStr(o.Code, 3), CellStr(o.SystemType, 3),
                    CellStr(o.SizeText, 3), CellStr(o.ElevationBop, 3), CellStr(o.MepLayer, 3),
                    CellStr(o.WallLayer, 3), CellNum(o.X, 3), CellNum(o.Y, 3)
                });
            }

            AppendSheetEnd(sb);
            WriteWorkbookZip(filePath, new List<(string, string)> { ("BANG LO MO", sb.ToString()) });
            return filePath;
        }

        public static string ExportCostEstimateWorkbook(
            CostEstimateReport report,
            CompanyBoqConfig config,
            string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName) ? "POLARIS CONSULTANTS" : config.CompanyName;

            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 16.0, 34.0, 8.0, 10.0, 16.0, 16.0, 18.0, 18.0, 20.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — BẢNG KHÁI TOÁN DỰ TOÁN MEP/ELV (COST ESTIMATE)", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Bản vẽ: {report.DrawingName} | Ngày: {DateTime.Now:dd/MM/yyyy HH:mm} | Đơn vị tiền tệ: VNĐ", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2), CellStr("Hệ thống", 2), CellStr("Tên thiết bị / Hạng mục", 2),
                CellStr("ĐVT", 2), CellStr("SL", 2), CellStr("ĐG Vật tư", 2),
                CellStr("ĐG Nhân công", 2), CellStr("Thành tiền VT", 2), CellStr("Thành tiền NC", 2),
                CellStr("Tổng cộng", 2)
            });

            int startRow = row;
            int idx = 1;
            foreach (var l in report.Lines)
            {
                int ri = row++;
                AppendRow(sb, ri, new[]
                {
                    CellNum(idx++, 3), CellStr(l.SystemGroup, 3), CellStr(l.DisplayName, 3),
                    CellStr(l.Unit, 3), CellNum(l.Quantity, 3), CellNum(l.MaterialUnitPriceVnd, 3),
                    CellNum(l.LaborUnitPriceVnd, 3),
                    CellFormula($"E{ri}*F{ri}", 3),
                    CellFormula($"E{ri}*G{ri}", 3),
                    CellFormula($"H{ri}+I{ri}", 3)
                });
            }

            if (report.Lines.Count > 0)
            {
                int endRow = row - 1;
                int subRow = row++;
                AppendRow(sb, subRow, new[]
                {
                    CellStr("", 4), CellStr("", 4), CellStr("CỘNG TRƯỚC THUẾ VAT", 4),
                    CellStr("", 4), CellFormula($"SUM(E{startRow}:E{endRow})", 4), CellStr("", 4), CellStr("", 4),
                    CellFormula($"SUM(H{startRow}:H{endRow})", 4),
                    CellFormula($"SUM(I{startRow}:I{endRow})", 4),
                    CellFormula($"SUM(J{startRow}:J{endRow})", 4)
                });

                int vatRow = row++;
                double vatRate = report.VatPercent / 100.0;
                AppendRow(sb, vatRow, new[]
                {
                    CellStr("", 3), CellStr("", 3), CellStr($"Thuế GTGT (VAT {report.VatPercent:0}%)", 3),
                    CellStr("", 3), CellStr("", 3), CellStr("", 3), CellStr("", 3), CellStr("", 3), CellStr("", 3),
                    CellFormula($"ROUND(J{subRow}*{vatRate.ToString(CultureInfo.InvariantCulture)},0)", 3)
                });

                int grandRow = row++;
                AppendRow(sb, grandRow, new[]
                {
                    CellStr("", 4), CellStr("", 4), CellStr("TỔNG CỘNG GIÁ TRỊ DỰ TOÁN (ĐÃ GỒM VAT)", 4),
                    CellStr("", 4), CellStr("", 4), CellStr("", 4), CellStr("", 4), CellStr("", 4), CellStr("", 4),
                    CellFormula($"J{subRow}+J{vatRow}", 4)
                });
            }

            AppendSheetEnd(sb);
            WriteWorkbookZip(filePath, new List<(string, string)> { ("DU TOAN MEP ELV", sb.ToString()) });
            return filePath;
        }

        public static string ExportFireAuditWorkbook(
            FireSafetyAuditReport report,
            CompanyBoqConfig config,
            string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName) ? "POLARIS CONSULTANTS" : config.CompanyName;

            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 32.0, 28.0, 12.0, 18.0, 18.0, 12.0, 16.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — BÁO CÁO KIỂM TRA THẨM DUYỆT PCCC (QCVN 06 / TCVN 5738 & 7336)", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Bản vẽ: {report.DrawingName} | Ngày: {DateTime.Now:dd/MM/yyyy HH:mm}", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2), CellStr("Hạng mục kiểm tra PCCC", 2), CellStr("Tiêu chuẩn áp dụng", 2),
                CellStr("Số lượng", 2), CellStr("Khoảng cách chuẩn (m)", 2), CellStr("Max thực tế (m)", 2),
                CellStr("Số điểm vượt", 2), CellStr("KẾT LUẬN", 2)
            });

            int idx = 1;
            foreach (var r in report.Rules)
            {
                AppendRow(sb, row++, new[]
                {
                    CellNum(idx++, 3), CellStr(r.Category, 3), CellStr(r.StandardRef, 3),
                    CellNum(r.DeviceCount, 3), CellNum(r.MaxAllowedSpacingM, 3), CellNum(r.MaxFoundSpacingM, 3),
                    CellNum(r.Violations, 3), CellStr(r.Status, 4)
                });
            }

            AppendSheetEnd(sb);
            WriteWorkbookZip(filePath, new List<(string, string)> { ("THAM DUYET PCCC", sb.ToString()) });
            return filePath;
        }

        public static string ExportLoadScheduleWorkbook(LoadScheduleReport report, CompanyBoqConfig config, string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName)
                ? "CÔNG TY TƯ VẤN THIẾT KẾ MEP/ELV"
                : config.CompanyName;

            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 16.0, 28.0, 8.0, 12.0, 12.0, 10.0, 12.0, 9.0, 12.0, 20.0, 24.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — BẢNG TÍNH PHỤ TẢI TỦ ĐIỆN (LOAD SCHEDULE)", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Bản vẽ: {report.DrawingName} | Ngày: {DateTime.Now:dd/MM/yyyy HH:mm} | Tiêu chuẩn tham khảo: TCVN 9206", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2), CellStr("Nhóm tải", 2), CellStr("Tên thiết bị", 2),
                CellStr("SL", 2), CellStr("P đ/v (W)", 2), CellStr("P đặt (kW)", 2),
                CellStr("Ks", 2), CellStr("P tt (kW)", 2), CellStr("Cos φ", 2),
                CellStr("I tt 1P (A)", 2), CellStr("Đề xuất CB", 2), CellStr("Đề xuất Cáp", 2)
            });

            int startRow = row;
            int idx = 1;
            foreach (var r in report.Rows)
            {
                int ri = row++;
                AppendRow(sb, ri, new[]
                {
                    CellNum(idx++, 3), CellStr(r.Group, 3), CellStr(r.DeviceName, 3),
                    CellNum(r.Quantity, 3), CellNum(r.UnitPowerW, 3),
                    CellFormula($"ROUND(D{ri}*E{ri}/1000,3)", 3),
                    CellNum(r.DemandFactorKs, 3),
                    CellFormula($"ROUND(F{ri}*G{ri},3)", 3),
                    CellNum(r.PowerFactorCosPhi, 3),
                    CellFormula($"ROUND(H{ri}*1000/(220*I{ri}),2)", 3),
                    CellStr(r.RecommendedBreaker, 3), CellStr(r.RecommendedCable, 3)
                });
            }

            if (report.Rows.Count > 0)
            {
                int endRow = row - 1;
                int totRow = row++;
                AppendRow(sb, totRow, new[]
                {
                    CellStr("", 4), CellStr("TỔNG CỘNG (3P-380V)", 4), CellStr("", 4),
                    CellFormula($"SUM(D{startRow}:D{endRow})", 4), CellStr("", 4),
                    CellFormula($"ROUND(SUM(F{startRow}:F{endRow}),2)", 4), CellStr("", 4),
                    CellFormula($"ROUND(SUM(H{startRow}:H{endRow}),2)", 4), CellNum(0.85, 4),
                    CellFormula($"ROUND(H{totRow}*1000/(1.732*380*I{totRow}),2)", 4),
                    CellStr(report.MainBreaker, 4), CellStr(report.MainCable, 4)
                });
            }

            AppendSheetEnd(sb);
            WriteWorkbookZip(filePath, new List<(string, string)> { ("BANG PHU TAI TU DIEN", sb.ToString()) });
            return filePath;
        }

        public static string ExportElvSizingWorkbook(ElvSizingReport r, CompanyBoqConfig config, string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);
            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName)
                ? "CÔNG TY TƯ VẤN THIẾT KẾ MEP/ELV"
                : config.CompanyName;

            var sb1 = new StringBuilder();
            AppendSheetStart(sb1, new[] { 38.0, 22.0, 34.0 });
            int row = 1;
            AppendRow(sb1, row++, new[] { CellStr($"{companyName} — TÍNH TOÁN CẤU HÌNH HỆ THỐNG ELV", 1) });
            AppendRow(sb1, row++, new[] { CellStr($"Bản vẽ: {r.DrawingName} | Ngày: {DateTime.Now:dd/MM/yyyy HH:mm}", 0) });
            row++;

            AppendRow(sb1, row++, new[] { CellStr("HẠNG MỤC TÍNH TOÁN", 2), CellStr("GIÁ TRỊ / KẾT QUẢ", 2), CellStr("GHI CHÚ / ĐỀ XUẤT CẤU HÌNH", 2) });

            // CCTV
            AppendRow(sb1, row++, new[] { CellStr("1. HỆ THỐNG CCTV & LƯU TRỮ NVR", 4), CellStr("", 4), CellStr("", 4) });
            int rCam = row++; AppendRow(sb1, rCam, new[] { CellStr("Số lượng Camera IP", 3), CellNum(r.CameraCount, 3), CellStr("Đếm tự động từ mặt bằng", 3) });
            int rBr = row++; AppendRow(sb1, rBr, new[] { CellStr("Bitrate trung bình mỗi Camera (Mbps)", 3), CellNum(r.BitratePerCamMbps, 3), CellStr("Chuẩn 4MP H.265 (có thể sửa trực tiếp)", 3) });
            int rDays = row++; AppendRow(sb1, rDays, new[] { CellStr("Số ngày lưu trữ yêu cầu (ngày)", 3), CellNum(r.StorageDays, 3), CellStr("Mặc định 30 ngày", 3) });
            AppendRow(sb1, row++, new[] { CellStr("Tổng băng thông Camera (Mbps)", 3), CellFormula($"ROUND(B{rCam}*B{rBr},1)", 3), CellStr("Dùng chọn băng thông đầu ghi NVR", 3) });
            AppendRow(sb1, row++, new[] { CellStr("Tổng dung lượng ổ cứng cần thiết (TB)", 3), CellFormula($"ROUND(B{rCam}*B{rBr}*3600*24*B{rDays}/(8*1024*1024)*1.15,2)", 3), CellStr($"Đề xuất: {r.RecommendedNvr} + {r.RecommendedHdd8TbCount} ổ HDD 8TB", 3) });

            // Switch PoE
            row++;
            AppendRow(sb1, row++, new[] { CellStr("2. HỆ THỐNG MẠNG LAN & SWITCH PoE", 4), CellStr("", 4), CellStr("", 4) });
            int rWifi = row++; AppendRow(sb1, rWifi, new[] { CellStr("Số lượng Wi-Fi Access Point", 3), CellNum(r.WifiApCount, 3), CellStr("18W PoE / AP", 3) });
            int rLan = row++; AppendRow(sb1, rLan, new[] { CellStr("Số lượng ổ cắm mạng LAN RJ45", 3), CellNum(r.LanPortCount, 3), CellStr("Không dùng nguồn PoE", 3) });
            AppendRow(sb1, row++, new[] { CellStr("Tổng số Port cần (+20% dự phòng)", 3), CellFormula($"CEILING((B{rCam}+B{rWifi}+B{rLan})*1.2,1)", 3), CellStr($"Đề xuất: {r.RecommendedSwitch}", 3) });
            AppendRow(sb1, row++, new[] { CellStr("Tổng công suất nguồn PoE (+25% dự phòng) (W)", 3), CellFormula($"ROUND((B{rCam}*12+B{rWifi}*18)*1.25,0)", 3), CellStr("12W/Camera + 18W/Wi-Fi AP", 3) });

            // PA & UPS
            row++;
            AppendRow(sb1, row++, new[] { CellStr("3. HỆ THỐNG ÂM THANH PA & UPS DỰ PHÒNG", 4), CellStr("", 4), CellStr("", 4) });
            int rPa = row++; AppendRow(sb1, rPa, new[] { CellStr("Số lượng Loa thông báo PA (6W/loa)", 3), CellNum(r.PaSpeakerCount, 3), CellStr("Đếm tự động từ mặt bằng", 3) });
            AppendRow(sb1, row++, new[] { CellStr("Công suất Amply PA yêu cầu (+25%) (W)", 3), CellFormula($"ROUND(B{rPa}*6*1.25,0)", 3), CellStr($"Đề xuất: {r.RecommendedPaAmp}", 3) });
            AppendRow(sb1, row++, new[] { CellStr("Tổng công suất tủ Rack ELV ước tính (W)", 3), CellNum(r.TotalElvRackWatts, 3), CellStr($"Đề xuất UPS dự phòng 30-60p: {r.RecommendedUps}", 3) });

            AppendSheetEnd(sb1);
            WriteWorkbookZip(filePath, new List<(string, string)> { ("CAU HINH HE ELV", sb1.ToString()) });
            return filePath;
        }

        private static string BuildDiffSummarySheet(CadDiffReport diff, string companyName)
        {
            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 16.0, 32.0, 20.0, 10.0, 12.0, 12.0, 14.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — BẢNG SO SÁNH CHÊNH LỆCH KHỐI LƯỢNG (CAD DIFF)", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Rev 1 (Cũ): {diff.Rev1Drawing}  |  Rev 2 (Mới): {diff.Rev2Drawing}  |  Thêm: +{diff.AddedCount} | Xóa: -{diff.RemovedCount} | Dịch vị trí: {diff.MovedCount}", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2), CellStr("Hệ thống", 2), CellStr("Tên thiết bị", 2),
                CellStr("Block CAD", 2), CellStr("ĐVT", 2), CellStr("SL Rev 1", 2),
                CellStr("SL Rev 2", 2), CellStr("Chênh lệch (+/-)", 2)
            });

            int startRow = row;
            int idx = 1;
            foreach (var r in diff.SummaryRows)
            {
                int ri = row++;
                AppendRow(sb, ri, new[]
                {
                    CellNum(idx++, 3), CellStr(r.SystemGroup, 3), CellStr(r.DisplayName, 3),
                    CellStr(r.BlockName, 3), CellStr(r.Unit, 3), CellNum(r.Rev1Count, 3),
                    CellNum(r.Rev2Count, 3), CellFormula($"G{ri}-F{ri}", 3)
                });
            }

            if (diff.SummaryRows.Count > 0)
            {
                int endRow = row - 1;
                AppendRow(sb, row++, new[]
                {
                    CellStr("", 4), CellStr("", 4), CellStr("TỔNG CỘNG", 4),
                    CellStr("", 4), CellStr("", 4),
                    CellFormula($"SUM(F{startRow}:F{endRow})", 4),
                    CellFormula($"SUM(G{startRow}:G{endRow})", 4),
                    CellFormula($"SUM(H{startRow}:H{endRow})", 4)
                });
            }

            AppendSheetEnd(sb);
            return sb.ToString();
        }

        private static string BuildDiffDetailSheet(CadDiffReport diff, string companyName)
        {
            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 16.0, 16.0, 30.0, 12.0, 12.0, 36.0 });
            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — CHI TIẾT VỊ TRÍ THAY ĐỔI TRÊN BẢN VẼ", 1) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2), CellStr("Loại thay đổi", 2), CellStr("Hệ thống", 2),
                CellStr("Tên thiết bị", 2), CellStr("Tọa độ X", 2), CellStr("Tọa độ Y", 2), CellStr("Ghi chú", 2)
            });

            int idx = 1;
            foreach (var d in diff.Details)
            {
                AppendRow(sb, row++, new[]
                {
                    CellNum(idx++, 3), CellStr(d.ChangeType, 3), CellStr(d.SystemGroup, 3),
                    CellStr(d.DisplayName, 3), CellNum(d.X, 3), CellNum(d.Y, 3), CellStr(d.Note, 3)
                });
            }

            AppendSheetEnd(sb);
            return sb.ToString();
        }

        private static void WriteWorkbookZip(string filePath, List<(string Name, string Xml)> sheets)
        {
            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "[Content_Types].xml", BuildContentTypes(sheets.Count));
                WriteEntry(zip, "_rels/.rels", BuildRootRels());
                WriteEntry(zip, "xl/workbook.xml", BuildWorkbookXml(sheets.Select(s => s.Name).ToList()));
                WriteEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRels(sheets.Count));
                WriteEntry(zip, "xl/styles.xml", BuildStylesXml());

                for (int i = 0; i < sheets.Count; i++)
                {
                    WriteEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", sheets[i].Xml);
                }
            }
        }

        private static string BuildSummarySheet(BoqSummaryResult boq, string companyName, double deviceReserve, double cableReserve)
        {
            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 8.0, 26.0, 18.0, 18.0, 20.0 });

            int row = 1;
            AppendRow(sb, row++, new[] { CellStr(companyName, 1) });
            AppendRow(sb, row++, new[] { CellStr($"TỔNG HỢP KHỐI LƯỢNG BOQ - BẢN VẼ: {boq.DrawingName}", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm} | Phạm vi: {boq.Scope} | Dự phòng dây: {cableReserve * 100:0}%", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2),
                CellStr("Hệ thống MEP/ELV", 2),
                CellStr("Số loại thiết bị", 2),
                CellStr("Tổng SL thiết bị", 2),
                CellStr("Tổng SL (có dự phòng)", 2)
            });

            var bySystem = boq.Blocks
                .GroupBy(b => string.IsNullOrWhiteSpace(b.SystemGroup) ? "Khác (Chưa map)" : b.SystemGroup)
                .OrderBy(g => g.Key)
                .ToList();

            int startDataRow = row;
            int idx = 1;
            foreach (var grp in bySystem)
            {
                int rawSum = grp.Sum(x => x.Count);
                int rIdx = row++;
                AppendRow(sb, rIdx, new[]
                {
                    CellNum(idx++, 3),
                    CellStr(grp.Key, 3),
                    CellNum(grp.Count(), 3),
                    CellNum(rawSum, 3),
                    CellFormula($"CEILING(D{rIdx}*(1+{deviceReserve.ToString(CultureInfo.InvariantCulture)}),1)", 3)
                });
            }

            if (bySystem.Count > 0)
            {
                int endDataRow = row - 1;
                AppendRow(sb, row++, new[]
                {
                    CellStr("", 4),
                    CellStr("TỔNG CỘNG THIẾT BỊ", 4),
                    CellFormula($"SUM(C{startDataRow}:C{endDataRow})", 4),
                    CellFormula($"SUM(D{startDataRow}:D{endDataRow})", 4),
                    CellFormula($"SUM(E{startDataRow}:E{endDataRow})", 4)
                });
            }

            row++;
            AppendRow(sb, row++, new[]
            {
                CellStr("Ghi chú:", 1),
                CellStr("Xem chi tiết từng thiết bị ở Sheet 2 và chiều dài tuyến dây/ống ở Sheet 3.", 0)
            });

            AppendSheetEnd(sb);
            return sb.ToString();
        }

        private static string BuildDevicesSheet(BoqSummaryResult boq, string companyName, double deviceReserve)
        {
            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 16.0, 34.0, 22.0, 18.0, 10.0, 12.0, 15.0, 24.0 });

            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — BẢNG CHI TIẾT THIẾT BỊ MEP/ELV", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Bản vẽ: {boq.DrawingName} | Ngày: {DateTime.Now:dd/MM/yyyy HH:mm}", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2),
                CellStr("Hệ thống", 2),
                CellStr("Tên thiết bị chuẩn (BOQ)", 2),
                CellStr("Tên Block CAD", 2),
                CellStr("Layer", 2),
                CellStr("ĐVT", 2),
                CellStr("SL Đếm", 2),
                CellStr("SL Dự toán", 2),
                CellStr("Ghi chú / Cáp mặc định", 2)
            });

            int startDataRow = row;
            int idx = 1;
            foreach (var b in boq.Blocks.OrderBy(x => x.SystemGroup).ThenBy(x => x.DisplayName))
            {
                int rIdx = row++;
                string note = !string.IsNullOrWhiteSpace(b.DefaultCable)
                    ? $"Cáp: {b.DefaultCable}"
                    : string.Join("; ", b.SampleAttributes.Select(kv => $"{kv.Key}={kv.Value}"));

                AppendRow(sb, rIdx, new[]
                {
                    CellNum(idx++, 3),
                    CellStr(string.IsNullOrWhiteSpace(b.SystemGroup) ? "Khác" : b.SystemGroup, 3),
                    CellStr(string.IsNullOrWhiteSpace(b.DisplayName) ? b.BlockName : b.DisplayName, 3),
                    CellStr(b.BlockName, 3),
                    CellStr(b.Layer, 3),
                    CellStr(string.IsNullOrWhiteSpace(b.Unit) ? "Cái" : b.Unit, 3),
                    CellNum(b.Count, 3),
                    CellFormula($"CEILING(G{rIdx}*(1+{deviceReserve.ToString(CultureInfo.InvariantCulture)}),1)", 3),
                    CellStr(note, 3)
                });
            }

            if (boq.Blocks.Count > 0)
            {
                int endDataRow = row - 1;
                AppendRow(sb, row++, new[]
                {
                    CellStr("", 4),
                    CellStr("", 4),
                    CellStr("TỔNG CỘNG", 4),
                    CellStr("", 4),
                    CellStr("", 4),
                    CellStr("", 4),
                    CellFormula($"SUM(G{startDataRow}:G{endDataRow})", 4),
                    CellFormula($"SUM(H{startDataRow}:H{endDataRow})", 4),
                    CellStr("", 4)
                });
            }

            AppendSheetEnd(sb);
            return sb.ToString();
        }

        private static string BuildLinearSheet(BoqSummaryResult boq, string companyName, double cableReserve)
        {
            var sb = new StringBuilder();
            AppendSheetStart(sb, new[] { 6.0, 28.0, 12.0, 18.0, 16.0, 18.0 });

            int row = 1;
            AppendRow(sb, row++, new[] { CellStr($"{companyName} — THỐNG KÊ CHIỀU DÀI TUYẾN DÂY / ỐNG", 1) });
            AppendRow(sb, row++, new[] { CellStr($"Bản vẽ: {boq.DrawingName} | Hệ số dự phòng: +{cableReserve * 100:0}%", 0) });
            row++;

            AppendRow(sb, row++, new[]
            {
                CellStr("STT", 2),
                CellStr("Layer tuyến dây / ống", 2),
                CellStr("Số đoạn", 2),
                CellStr("Chiều dài đo (m)", 2),
                CellStr("Hệ số dự phòng", 2),
                CellStr("Tổng dự toán (m)", 2)
            });

            int startDataRow = row;
            int idx = 1;
            foreach (var l in boq.LinearLengths)
            {
                int rIdx = row++;
                AppendRow(sb, rIdx, new[]
                {
                    CellNum(idx++, 3),
                    CellStr(l.Layer, 3),
                    CellNum(l.SegmentCount, 3),
                    CellNum(l.TotalMeters, 3),
                    CellNum(cableReserve, 3),
                    CellFormula($"ROUND(D{rIdx}*(1+E{rIdx}),2)", 3)
                });
            }

            if (boq.LinearLengths.Count > 0)
            {
                int endDataRow = row - 1;
                AppendRow(sb, row++, new[]
                {
                    CellStr("", 4),
                    CellStr("TỔNG CHIỀU DÀI (m)", 4),
                    CellFormula($"SUM(C{startDataRow}:C{endDataRow})", 4),
                    CellFormula($"SUM(D{startDataRow}:D{endDataRow})", 4),
                    CellStr("", 4),
                    CellFormula($"SUM(F{startDataRow}:F{endDataRow})", 4)
                });
            }

            AppendSheetEnd(sb);
            return sb.ToString();
        }

        private static void AppendSheetStart(StringBuilder sb, double[] colWidths)
        {
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            sb.Append("<cols>");
            for (int i = 0; i < colWidths.Length; i++)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "<col min=\"{0}\" max=\"{0}\" width=\"{1:0.#}\" customWidth=\"1\"/>",
                    i + 1, colWidths[i]);
            }
            sb.Append("</cols><sheetData>");
        }

        private static void AppendSheetEnd(StringBuilder sb)
        {
            sb.Append("</sheetData></worksheet>");
        }

        private static void AppendRow(StringBuilder sb, int rowIndex, (string Type, string Value, int Style)[] cells)
        {
            sb.Append($"<row r=\"{rowIndex}\">");
            for (int c = 0; c < cells.Length; c++)
            {
                string colLetter = GetColumnLetter(c + 1);
                string cellRef = $"{colLetter}{rowIndex}";
                var cell = cells[c];

                if (cell.Type == "s")
                {
                    sb.Append($"<c r=\"{cellRef}\" t=\"inlineStr\" s=\"{cell.Style}\"><is><t>{EscapeXml(cell.Value)}</t></is></c>");
                }
                else if (cell.Type == "n")
                {
                    sb.Append($"<c r=\"{cellRef}\" s=\"{cell.Style}\"><v>{cell.Value}</v></c>");
                }
                else if (cell.Type == "f")
                {
                    sb.Append($"<c r=\"{cellRef}\" s=\"{cell.Style}\"><f>{EscapeXml(cell.Value)}</f></c>");
                }
            }
            sb.Append("</row>");
        }

        private static (string, string, int) CellStr(string v, int style) => ("s", v ?? "", style);
        private static (string, string, int) CellNum(double v, int style) => ("n", v.ToString(CultureInfo.InvariantCulture), style);
        private static (string, string, int) CellFormula(string f, int style) => ("f", f, style);

        private static string GetColumnLetter(int colIndex)
        {
            var sb = new StringBuilder();
            while (colIndex > 0)
            {
                int rem = (colIndex - 1) % 26;
                sb.Insert(0, (char)('A' + rem));
                colIndex = (colIndex - 1) / 26;
            }
            return sb.ToString();
        }

        private static string EscapeXml(string s) => SecurityElement.Escape(s ?? "") ?? "";

        private static void WriteEntry(ZipArchive zip, string path, string content)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                sw.Write(content);
            }
        }

        private static string BuildContentTypes(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (int i = 1; i <= sheetCount; i++)
            {
                sb.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            }
            sb.Append("</Types>");
            return sb.ToString();
        }

        private static string BuildRootRels()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                   "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                   "</Relationships>";
        }

        private static string BuildWorkbookXml(List<string> sheetNames)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            sb.Append("<sheets>");
            for (int i = 0; i < sheetNames.Count; i++)
            {
                sb.Append($"<sheet name=\"{EscapeXml(sheetNames[i])}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
            }
            sb.Append("</sheets></workbook>");
            return sb.ToString();
        }

        private static string BuildWorkbookRels(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 1; i <= sheetCount; i++)
            {
                sb.Append($"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>");
            }
            sb.Append($"<Relationship Id=\"rId{sheetCount + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string BuildStylesXml()
        {
            // Style 0: Normal | Style 1: Title Bold Blue | Style 2: Table Header White on Dark Blue | Style 3: Data Bordered | Style 4: Total Row Bold Gray
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                   "<fonts count=\"4\">" +
                   "<font><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
                   "<font><b/><sz val=\"13\"/><color rgb=\"FF1E3A8A\"/><name val=\"Calibri\"/></font>" +
                   "<font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font>" +
                   "<font><b/><sz val=\"11\"/><color rgb=\"FF111827\"/><name val=\"Calibri\"/></font>" +
                   "</fonts>" +
                   "<fills count=\"4\">" +
                   "<fill><patternFill patternType=\"none\"/></fill>" +
                   "<fill><patternFill patternType=\"gray125\"/></fill>" +
                   "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF1D4ED8\"/></patternFill></fill>" +
                   "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFE2E8F0\"/></patternFill></fill>" +
                   "</fills>" +
                   "<borders count=\"2\">" +
                   "<border><left/><right/><top/><bottom/><diagonal/></border>" +
                   "<border><left style=\"thin\"><color rgb=\"FFCBD5E1\"/></left><right style=\"thin\"><color rgb=\"FFCBD5E1\"/></right><top style=\"thin\"><color rgb=\"FFCBD5E1\"/></top><bottom style=\"thin\"><color rgb=\"FFCBD5E1\"/></bottom><diagonal/></border>" +
                   "</borders>" +
                   "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                   "<cellXfs count=\"5\">" +
                   "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
                   "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
                   "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\"/>" +
                   "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyBorder=\"1\"/>" +
                   "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"3\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\"/>" +
                   "</cellXfs>" +
                   "</styleSheet>";
        }
    }
}
