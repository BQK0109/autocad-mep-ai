using System;
using System.Collections.Generic;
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
    /// Xuất file Microsoft Word (.docx) chuẩn OpenXML trực tiếp (không cần thư viện bên ngoài),
    /// hỗ trợ tiêu đề, đoạn văn, bảng có đường kẻ và tiếng Việt Unicode đầy đủ.
    /// </summary>
    public static class WordDocxWriter
    {
        public static string ExportDesignSpecDocx(
            BoqSummaryResult boq,
            LoadScheduleReport load,
            ElvSizingReport elv,
            CompanyBoqConfig config,
            string filePath)
        {
            if (File.Exists(filePath)) File.Delete(filePath);

            string companyName = string.IsNullOrWhiteSpace(config?.CompanyName)
                ? "CÔNG TY TƯ VẤN THIẾT KẾ MEP / ELV"
                : config.CompanyName;

            var body = new StringBuilder();

            // Tiêu đề chính
            AppendParagraph(body, companyName.ToUpperInvariant(), bold: true, fontSizeHalfPt: 26, colorHex: "1E3A8A", center: true, spaceAfter: 80);
            AppendParagraph(body, "THUYẾT MINH THIẾT KẾ KỸ THUẬT HỆ THỐNG MEP / ELV", bold: true, fontSizeHalfPt: 32, colorHex: "1E3A8A", center: true, spaceAfter: 120);
            AppendParagraph(body, $"Bản vẽ nguồn: {boq.DrawingName}   |   Ngày lập: {DateTime.Now:dd/MM/yyyy HH:mm}", italic: true, fontSizeHalfPt: 20, colorHex: "475569", center: true, spaceAfter: 240);

            // CHƯƠNG 1
            AppendHeading(body, "1. CƠ SỞ THIẾT KẾ VÀ TIÊU CHUẨN ÁP DỤNG");
            AppendBullet(body, "TCVN 9206:2012 — Đặt thiết bị điện trong nhà ở và công trình công cộng (Tiêu chuẩn thiết kế).");
            AppendBullet(body, "TCVN 9207:2012 — Đặt đường dẫn điện trong nhà ở và công trình công cộng.");
            AppendBullet(body, "TCVN 7114-1:2008 — Ecgônômi — Chiếu sáng nơi làm việc trong nhà.");
            AppendBullet(body, "TCVN 5738:2021 — Phòng cháy và chữa cháy — Hệ thống báo cháy tự động — Yêu cầu kỹ thuật.");
            AppendBullet(body, "QCVN 06:2022/BXD — Quy chuẩn kỹ thuật quốc gia về An toàn cháy cho nhà và công trình.");
            AppendBullet(body, "TCVN 10251:2013 — Thiết kế, lắp đặt hệ thống cáp thông tin trong các tòa nhà (LAN / ELV).");

            // CHƯƠNG 2
            AppendHeading(body, "2. BẢNG THỐNG KÊ KHỐI LƯỢNG THIẾT BỊ CHÍNH (BOQ)");
            AppendParagraph(body, $"Tổng số thiết bị đã bóc tách tự động từ bản vẽ AutoCAD: {boq.TotalBlocks} thiết bị ({boq.Blocks.Count} chủng loại), {boq.LinearLengths.Count} tuyến dây/ống.");

            var boqRows = new List<string[]>
            {
                new[] { "STT", "Hệ thống", "Tên thiết bị chuẩn", "ĐVT", "SL", "Ghi chú / Cáp" }
            };
            int idx = 1;
            foreach (var b in boq.Blocks.Take(60))
            {
                boqRows.Add(new[]
                {
                    (idx++).ToString(),
                    b.SystemGroup ?? "MEP/ELV",
                    b.DisplayName ?? b.BlockName,
                    b.Unit ?? "Cái",
                    b.Count.ToString(),
                    string.IsNullOrWhiteSpace(b.DefaultCable) ? b.Layer : b.DefaultCable
                });
            }
            AppendTable(body, boqRows, new[] { 600, 1400, 3200, 700, 700, 2400 });

            // CHƯƠNG 3
            AppendHeading(body, "3. TÍNH TOÁN PHỤ TẢI ĐIỆN & LỰA CHỌN THIẾT BỊ ĐÓNG CẮT (TCVN 9206)");
            AppendBullet(body, $"Tổng công suất đặt (P đặt): {load.TotalInstalledKw:0.##} kW.");
            AppendBullet(body, $"Tổng công suất tính toán (P tt): {load.TotalDemandKw:0.##} kW.");
            AppendBullet(body, $"Dòng điện tính toán tổng 3 pha (380V, Cos φ = 0.85): {load.MainCurrent3PhaseA:0.##} A.");
            AppendBullet(body, $"Đề xuất Aptomat tổng: {load.MainBreaker}.");
            AppendBullet(body, $"Đề xuất Cáp nguồn tổng: {load.MainCable}.");

            if (load.Rows.Count > 0)
            {
                var loadRows = new List<string[]>
                {
                    new[] { "STT", "Nhóm tải", "Thiết bị", "SL", "P (W)", "Ks", "I_tt (A)", "Đề xuất CB & Cáp" }
                };
                int li = 1;
                foreach (var r in load.Rows.Take(40))
                {
                    loadRows.Add(new[]
                    {
                        (li++).ToString(),
                        r.Group,
                        r.DeviceName,
                        r.Quantity.ToString(),
                        r.UnitPowerW.ToString("0"),
                        r.DemandFactorKs.ToString("0.##"),
                        r.CalculatedCurrentA.ToString("0.##"),
                        $"{r.RecommendedBreaker} / {r.RecommendedCable}"
                    });
                }
                AppendTable(body, loadRows, new[] { 500, 1100, 2100, 550, 750, 550, 850, 2600 });
            }

            // CHƯƠNG 4
            AppendHeading(body, "4. TÍNH TOÁN CẤU HÌNH HỆ THỐNG ĐIỆN NHẸ (ELV)");
            AppendBullet(body, $"Hệ thống Camera CCTV: {elv.CameraCount} Camera IP (Bitrate {elv.BitratePerCamMbps:0.#} Mbps/cam) → Tổng băng thông {elv.TotalBandwidthMbps:0.#} Mbps.");
            AppendBullet(body, $"Lưu trữ NVR ({elv.StorageDays} ngày, dự phòng 15%): cần {elv.RequiredStorageTb:0.##} TB → Đề xuất: {elv.RecommendedNvr} + {elv.RecommendedHdd8TbCount} ổ cứng chuyên dụng 8TB.");
            AppendBullet(body, $"Hệ thống Mạng LAN & Wi-Fi: {elv.WifiApCount} Wi-Fi AP + {elv.LanPortCount} ổ mạng → Tổng port (+20% dự phòng): {elv.TotalPortsWithSpare} ports, nguồn PoE {elv.TotalPoeWatts:0}W → Đề xuất: {elv.RecommendedSwitch}.");
            AppendBullet(body, $"Hệ thống Âm thanh PA: {elv.PaSpeakerCount} loa (6W/loa) → Đề xuất: {elv.RecommendedPaAmp}.");
            AppendBullet(body, $"Hệ thống UPS dự phòng tủ Rack ELV (tổng tải ước tính {elv.TotalElvRackWatts:0}W): Đề xuất {elv.RecommendedUps}.");

            AppendParagraph(body, "", spaceAfter: 120);
            AppendParagraph(body, "Tài liệu được khởi tạo tự động bởi PolaMEP Tool v3.1 (đồng bộ 100% số liệu từ bản vẽ AutoCAD).", italic: true, fontSizeHalfPt: 18, colorHex: "64748B", center: false, spaceAfter: 0);

            string docXml =
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                "<w:body>" + body +
                "<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1417\"/></w:sectPr>" +
                "</w:body></w:document>";

            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
                    "</Types>");

                WriteEntry(zip, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
                    "</Relationships>");

                WriteEntry(zip, "word/document.xml", docXml);
            }

            return filePath;
        }

        private static void AppendHeading(StringBuilder sb, string text)
        {
            AppendParagraph(sb, text, bold: true, fontSizeHalfPt: 26, colorHex: "1D4ED8", center: false, spaceBefore: 200, spaceAfter: 100);
        }

        private static void AppendBullet(StringBuilder sb, string text)
        {
            AppendParagraph(sb, "•  " + text, bold: false, fontSizeHalfPt: 22, colorHex: "111827", center: false, spaceBefore: 0, spaceAfter: 60, indentLeft: 360);
        }

        private static void AppendParagraph(
            StringBuilder sb, string text, bool bold = false, bool italic = false,
            int fontSizeHalfPt = 22, string colorHex = "111827", bool center = false,
            int spaceBefore = 0, int spaceAfter = 100, int indentLeft = 0)
        {
            sb.Append("<w:p><w:pPr>");
            if (center) sb.Append("<w:jc w:val=\"center\"/>");
            sb.Append($"<w:spacing w:before=\"{spaceBefore}\" w:after=\"{spaceAfter}\"/>");
            if (indentLeft > 0) sb.Append($"<w:ind w:left=\"{indentLeft}\"/>");
            sb.Append("</w:pPr><w:r><w:rPr>");
            sb.Append("<w:rFonts w:ascii=\"Times New Roman\" w:hAnsi=\"Times New Roman\" w:cs=\"Times New Roman\"/>");
            if (bold) sb.Append("<w:b/>");
            if (italic) sb.Append("<w:i/>");
            sb.Append($"<w:color w:val=\"{colorHex}\"/>");
            sb.Append($"<w:sz w:val=\"{fontSizeHalfPt}\"/><w:szCs w:val=\"{fontSizeHalfPt}\"/>");
            sb.Append("</w:rPr><w:t xml:space=\"preserve\">");
            sb.Append(SecurityElement.Escape(text ?? ""));
            sb.Append("</w:t></w:r></w:p>");
        }

        private static void AppendTable(StringBuilder sb, List<string[]> rows, int[] colWidthsDxa)
        {
            sb.Append("<w:tbl><w:tblPr>");
            sb.Append("<w:tblW w:w=\"9000\" w:type=\"dxa\"/>");
            sb.Append("<w:tblBorders>" +
                      "<w:top w:val=\"single\" w:sz=\"6\" w:color=\"94A3B8\"/>" +
                      "<w:left w:val=\"single\" w:sz=\"6\" w:color=\"94A3B8\"/>" +
                      "<w:bottom w:val=\"single\" w:sz=\"6\" w:color=\"94A3B8\"/>" +
                      "<w:right w:val=\"single\" w:sz=\"6\" w:color=\"94A3B8\"/>" +
                      "<w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"CBD5E1\"/>" +
                      "<w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"CBD5E1\"/>" +
                      "</w:tblBorders></w:tblPr>");

            for (int r = 0; r < rows.Count; r++)
            {
                bool isHeader = r == 0;
                sb.Append("<w:tr>");
                for (int c = 0; c < rows[r].Length; c++)
                {
                    int w = c < colWidthsDxa.Length ? colWidthsDxa[c] : 1200;
                    sb.Append("<w:tc><w:tcPr>");
                    sb.Append($"<w:tcW w:w=\"{w}\" w:type=\"dxa\"/>");
                    if (isHeader) sb.Append("<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"1D4ED8\"/>");
                    else if (r % 2 == 0) sb.Append("<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"F8FAFC\"/>");
                    sb.Append("</w:tcPr>");

                    AppendParagraph(sb, rows[r][c],
                        bold: isHeader,
                        fontSizeHalfPt: 19,
                        colorHex: isHeader ? "FFFFFF" : "111827",
                        center: isHeader || c == 0,
                        spaceBefore: 40,
                        spaceAfter: 40);

                    sb.Append("</w:tc>");
                }
                sb.Append("</w:tr>");
            }

            sb.Append("</w:tbl>");
            AppendParagraph(sb, "", spaceAfter: 80);
        }

        private static void WriteEntry(ZipArchive zip, string path, string content)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                sw.Write(content);
            }
        }
    }
}
