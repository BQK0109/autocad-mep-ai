using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class DrawingListEntry
    {
        public string DrawingNo { get; set; } = "";
        public string DrawingTitle { get; set; } = "";
        public string Scale { get; set; } = "";
        public string Revision { get; set; } = "";
        public string SourceFile { get; set; } = "";
        public string BlockName { get; set; } = "";
        public double SortX { get; set; }
        public double SortY { get; set; }
    }

    public class DrawingListResult
    {
        public List<DrawingListEntry> Entries { get; set; } = new List<DrawingListEntry>();
        public string ExportedExcelPath { get; set; }
        public int ScannedFiles { get; set; }
        public bool DrawnOnCad { get; set; }
    }

    /// <summary>
    /// Tự tạo Danh mục Bản vẽ (Auto Drawing List) từ khung tên trong bản vẽ hiện tại
    /// hoặc toàn bộ thư mục chứa nhiều file .dwg → vẽ Bảng Mục lục trên CAD & xuất Excel (.xlsx).
    /// </summary>
    public static class DrawingListService
    {
        public const string TableLayer = "MEP_AI_DWGLIST";

        private static readonly string[] TitleBlockKeywords =
            { "KHUNG", "TITLE", "BORDER", "FRAME", "TB_", "_TB", "A0", "A1", "A2", "A3", "SHEET", "POLA_TB" };

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n[PolaMEP] TẠO DANH MỤC BẢN VẼ TỰ ĐỘNG (AUTO DRAWING LIST)");
            ed.WriteMessage("\n=======================================================\n");

            var modeOpt = new PromptKeywordOptions("\nChọn nguồn quét khung tên [BanVeHienTai/ThuMucDWG] <BanVeHienTai>: ");
            modeOpt.Keywords.Add("BanVeHienTai");
            modeOpt.Keywords.Add("ThuMucDWG");
            modeOpt.Keywords.Default = "BanVeHienTai";
            modeOpt.AllowNone = true;

            var modeRes = ed.GetKeywords(modeOpt);
            if (modeRes.Status == PromptStatus.Cancel) return;
            string mode = string.IsNullOrEmpty(modeRes.StringResult) ? "BanVeHienTai" : modeRes.StringResult;

            var entries = new List<DrawingListEntry>();
            int scannedFiles = 0;

            if (mode == "ThuMucDWG")
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Chọn thư mục chứa các file .dwg cần trích xuất Danh mục Bản vẽ";
                    if (!string.IsNullOrEmpty(doc.Name) && File.Exists(doc.Name))
                    {
                        dlg.SelectedPath = Path.GetDirectoryName(doc.Name);
                    }
                    if (dlg.ShowDialog() != DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath))
                    {
                        ed.WriteMessage("\nĐã hủy chọn thư mục.\n");
                        return;
                    }

                    var dwgFiles = Directory.GetFiles(dlg.SelectedPath, "*.dwg", SearchOption.TopDirectoryOnly)
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    ed.WriteMessage($"\nĐang quét {dwgFiles.Count} file .dwg trong '{dlg.SelectedPath}'...");

                    foreach (var file in dwgFiles)
                    {
                        scannedFiles++;
                        try
                        {
                            using (var sideDb = new Database(false, true))
                            {
                                sideDb.ReadDwgFile(file, FileShare.ReadWrite, true, "");
                                sideDb.CloseInput(true);
                                var fileEntries = ScanDatabaseTitleBlocks(sideDb, Path.GetFileName(file));
                                if (fileEntries.Count == 0)
                                {
                                    // Fallback: thêm tên file nếu không có khung tên chuẩn Attribute
                                    entries.Add(new DrawingListEntry
                                    {
                                        DrawingNo = Path.GetFileNameWithoutExtension(file),
                                        DrawingTitle = "(Không tìm thấy khung tên Attribute)",
                                        Scale = "1:100",
                                        Revision = "00",
                                        SourceFile = Path.GetFileName(file)
                                    });
                                }
                                else
                                {
                                    entries.AddRange(fileEntries);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            ed.WriteMessage($"\n  ⚠ Bỏ qua '{Path.GetFileName(file)}': {ex.Message}");
                        }
                    }
                }
            }
            else
            {
                scannedFiles = 1;
                entries = ScanDatabaseTitleBlocks(doc.Database, Path.GetFileName(doc.Name));
            }

            if (entries.Count == 0)
            {
                ed.WriteMessage("\n[PolaMEP] Không tìm thấy khung tên (Block có Attribute) nào. Hãy kiểm tra lại bản vẽ.\n");
                return;
            }

            // Xuất Excel (.xlsx)
            string outDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!string.IsNullOrEmpty(doc.Name) && File.Exists(doc.Name))
            {
                outDir = Path.GetDirectoryName(doc.Name) ?? outDir;
            }
            string excelPath = Path.Combine(outDir, $"DRAWING_LIST_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            var cfg = BlockMappingService.Load();
            ExcelXlsxWriter.ExportDrawingListWorkbook(entries, cfg, excelPath);

            // Hỏi điểm chèn bảng Danh mục Bản vẽ trên CAD
            var ptOpt = new PromptPointOptions($"\nTìm thấy {entries.Count} bản vẽ! Chọn điểm góc trên-trái để vẽ Bảng Danh mục trên CAD (Enter để bỏ qua vẽ CAD): ")
            {
                AllowNone = true
            };
            var ptRes = ed.GetPoint(ptOpt);
            if (ptRes.Status == PromptStatus.OK)
            {
                DrawDrawingListTable(doc, entries, ptRes.Value);
            }

            ed.WriteMessage($"\n[PolaMEP] Đã tạo Danh mục {entries.Count} bản vẽ (quét {scannedFiles} file).");
            ed.WriteMessage($"\n  • File Excel: {excelPath}\n");

            try
            {
                Process.Start(new ProcessStartInfo { FileName = excelPath, UseShellExecute = true });
            }
            catch { }
        }

        public static DrawingListResult ScanCurrentDrawingAndExport(Document doc, bool drawTableOnCad)
        {
            var entries = ScanDatabaseTitleBlocks(doc.Database, Path.GetFileName(doc.Name));
            string outDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!string.IsNullOrEmpty(doc.Name) && File.Exists(doc.Name))
            {
                outDir = Path.GetDirectoryName(doc.Name) ?? outDir;
            }
            string excelPath = Path.Combine(outDir, $"DRAWING_LIST_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            if (entries.Count > 0)
            {
                ExcelXlsxWriter.ExportDrawingListWorkbook(entries, BlockMappingService.Load(), excelPath);
            }

            bool drawn = false;
            if (drawTableOnCad && entries.Count > 0)
            {
                var insertPt = ComputeSafeInsertPoint(doc.Database);
                DrawDrawingListTable(doc, entries, insertPt);
                drawn = true;
            }

            return new DrawingListResult
            {
                Entries = entries,
                ExportedExcelPath = entries.Count > 0 ? excelPath : null,
                ScannedFiles = 1,
                DrawnOnCad = drawn
            };
        }

        public static List<DrawingListEntry> ScanDatabaseTitleBlocks(Database db, string sourceFileName)
        {
            var list = new List<DrawingListEntry>();
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                // Quét ModelSpace và tất cả PaperSpace Layout
                foreach (ObjectId btrId in bt)
                {
                    var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                    if (btr == null || (!btr.IsLayout)) continue;

                    foreach (ObjectId entId in btr)
                    {
                        var br = tr.GetObject(entId, OpenMode.ForRead) as BlockReference;
                        if (br == null || br.AttributeCollection.Count < 2) continue;

                        var defId = br.DynamicBlockTableRecord.IsValid ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                        var def = tr.GetObject(defId, OpenMode.ForRead) as BlockTableRecord;
                        string blkName = def?.Name ?? "";
                        string upper = blkName.ToUpperInvariant();

                        bool nameLooksLikeTb = TitleBlockKeywords.Any(k => upper.Contains(k));
                        bool sizeLooksLikeTb = false;
                        try
                        {
                            var ext = br.GeometricExtents;
                            double w = ext.MaxPoint.X - ext.MinPoint.X;
                            double h = ext.MaxPoint.Y - ext.MinPoint.Y;
                            if (w > 250 && h > 180) sizeLooksLikeTb = true;
                        }
                        catch { }

                        if (!nameLooksLikeTb && !sizeLooksLikeTb && br.AttributeCollection.Count < 4)
                            continue;

                        string dwgNo = "", dwgTitle = "", scale = "", rev = "";
                        foreach (ObjectId attId in br.AttributeCollection)
                        {
                            var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                            if (att == null || string.IsNullOrWhiteSpace(att.TextString)) continue;
                            string tag = (att.Tag ?? "").ToUpperInvariant().Trim();
                            string val = att.TextString.Trim();

                            if (string.IsNullOrEmpty(dwgNo) &&
                                (tag.Contains("DWG_NO") || tag.Contains("DRAWING_NO") || tag.Contains("SHBV") ||
                                 tag.Contains("SO_HIEU") || tag.Contains("KIHIEU") || tag.Contains("KY_HIEU") ||
                                 tag.Contains("SHEET") || tag == "NO" || tag == "NO." || tag.Contains("MA_BV") || tag.Contains("NUMBER")))
                            {
                                dwgNo = val;
                            }
                            else if (string.IsNullOrEmpty(dwgTitle) &&
                                (tag.Contains("TITLE") || tag.Contains("TEN_BV") || tag.Contains("TEN_BAN") ||
                                 tag.Contains("DWG_NAME") || tag.Contains("CONTENT") || tag.Contains("NOI_DUNG") ||
                                 tag.Contains("DESC") || tag == "NAME"))
                            {
                                dwgTitle = val;
                            }
                            else if (string.IsNullOrEmpty(scale) &&
                                (tag.Contains("SCALE") || tag.Contains("TY_LE") || tag == "TL"))
                            {
                                scale = val;
                            }
                            else if (string.IsNullOrEmpty(rev) &&
                                (tag.Contains("REV") || tag.Contains("PHIEN_BAN") || tag == "VER"))
                            {
                                rev = val;
                            }
                        }

                        if (!string.IsNullOrEmpty(dwgNo) || !string.IsNullOrEmpty(dwgTitle))
                        {
                            list.Add(new DrawingListEntry
                            {
                                DrawingNo = string.IsNullOrEmpty(dwgNo) ? Path.GetFileNameWithoutExtension(sourceFileName) : dwgNo,
                                DrawingTitle = string.IsNullOrEmpty(dwgTitle) ? blkName : dwgTitle,
                                Scale = string.IsNullOrEmpty(scale) ? "1:100" : scale,
                                Revision = string.IsNullOrEmpty(rev) ? "00" : rev,
                                SourceFile = sourceFileName,
                                BlockName = blkName,
                                SortX = br.Position.X,
                                SortY = br.Position.Y
                            });
                        }
                    }
                }
                tr.Commit();
            }

            return list
                .OrderBy(e => e.DrawingNo, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(e => Math.Round(e.SortY / 1000.0))
                .ThenBy(e => e.SortX)
                .ToList();
        }

        private static Point3d ComputeSafeInsertPoint(Database db)
        {
            try
            {
                db.UpdateExt(true);
                return new Point3d(db.Extmax.X + 3000, db.Extmax.Y, 0);
            }
            catch
            {
                return Point3d.Origin;
            }
        }

        public static void DrawDrawingListTable(Document doc, List<DrawingListEntry> entries, Point3d insertPt)
        {
            var db = doc.Database;
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (!lt.Has(TableLayer))
                {
                    lt.UpgradeOpen();
                    var ltr = new LayerTableRecord
                    {
                        Name = TableLayer,
                        Color = Color.FromColorIndex(ColorMethod.ByAci, 7)
                    };
                    lt.Add(ltr);
                    tr.AddNewlyCreatedDBObject(ltr, true);
                }

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var table = new Table
                {
                    TableStyle = db.Tablestyle,
                    Position = insertPt,
                    Layer = TableLayer
                };

                int totalRows = entries.Count + 2; // Title + Header + Data
                table.SetSize(totalRows, 5);
                table.SetRowHeight(700);

                table.Columns[0].Width = 1200; // STT
                table.Columns[1].Width = 3500; // Số hiệu BV
                table.Columns[2].Width = 9500; // Tên bản vẽ
                table.Columns[3].Width = 2200; // Tỷ lệ
                table.Columns[4].Width = 1800; // Rev

                table.Cells[0, 0].TextString = "DANH MỤC BẢN VẼ / DRAWING LIST";
                table.Cells[0, 0].TextHeight = 420;
                table.Cells[0, 0].Alignment = CellAlignment.MiddleCenter;

                string[] headers = { "STT", "SỐ HIỆU BẢN VẼ", "TÊN BẢN VẼ", "TỶ LỆ", "REV" };
                for (int c = 0; c < headers.Length; c++)
                {
                    table.Cells[1, c].TextString = headers[c];
                    table.Cells[1, c].TextHeight = 280;
                    table.Cells[1, c].Alignment = CellAlignment.MiddleCenter;
                }

                for (int i = 0; i < entries.Count; i++)
                {
                    int r = i + 2;
                    var e = entries[i];
                    table.Cells[r, 0].TextString = (i + 1).ToString();
                    table.Cells[r, 1].TextString = e.DrawingNo;
                    table.Cells[r, 2].TextString = e.DrawingTitle;
                    table.Cells[r, 3].TextString = e.Scale;
                    table.Cells[r, 4].TextString = e.Revision;

                    for (int c = 0; c < 5; c++)
                    {
                        table.Cells[r, c].TextHeight = 240;
                        table.Cells[r, c].Alignment = c == 2 ? CellAlignment.MiddleLeft : CellAlignment.MiddleCenter;
                    }
                }

                table.GenerateLayout();
                ms.AppendEntity(table);
                tr.AddNewlyCreatedDBObject(table, true);
                tr.Commit();
            }
        }
    }
}
