using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using AutoCADMepAi.Models;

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
