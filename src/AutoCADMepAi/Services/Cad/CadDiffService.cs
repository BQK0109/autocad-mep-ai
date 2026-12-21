using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class DiffDetailItem
    {
        public string ChangeType { get; set; } // "THEM_MOI", "BI_XOA", "DICH_VI_TRI"
        public string SystemGroup { get; set; }
        public string DisplayName { get; set; }
        public string BlockName { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public string Note { get; set; }
    }

    public class DiffSummaryRow
    {
        public string SystemGroup { get; set; }
        public string DisplayName { get; set; }
        public string BlockName { get; set; }
        public string Unit { get; set; }
        public int Rev1Count { get; set; }
        public int Rev2Count { get; set; }
    }

    public class CadDiffReport
    {
        public string Rev1Drawing { get; set; }
        public string Rev2Drawing { get; set; }
        public int AddedCount { get; set; }
        public int RemovedCount { get; set; }
        public int MovedCount { get; set; }
        public int UnchangedCount { get; set; }
        public List<DiffSummaryRow> SummaryRows { get; set; } = new List<DiffSummaryRow>();
        public List<DiffDetailItem> Details { get; set; } = new List<DiffDetailItem>();
        public string ExportedExcelPath { get; set; }
    }

    /// <summary>
    /// So sánh 2 phiên bản bản vẽ (Rev 1 cũ vs Rev 2 đang mở):
    /// Tô màu Xanh (thêm mới), Đỏ (bị xóa), Vàng (dịch vị trí) và xuất Excel chênh lệch khối lượng.
    /// </summary>
    public static class CadDiffService
    {
        public const string LayerAdded = "MEP_AI_DIFF_ADDED";
        public const string LayerRemoved = "MEP_AI_DIFF_REMOVED";
        public const string LayerMoved = "MEP_AI_DIFF_MOVED";

        private class BlockSnapshot
        {
            public string BlockName;
            public string Layer;
            public Point3d Position;
            public bool Matched;
        }

        public static CadDiffReport RunInteractiveDiff(Document doc, string rev1FilePath = null)
        {
            if (doc == null) throw new InvalidOperationException("Không có bản vẽ AutoCAD nào đang mở.");

            string oldPath = rev1FilePath;
            if (string.IsNullOrWhiteSpace(oldPath) || !File.Exists(oldPath))
            {
                using (var dlg = new OpenFileDialog
                {
                    Title = "PolaMEP - Chọn file bản vẽ CŨ (Rev 1) để so sánh với bản vẽ đang mở (Rev 2)",
                    Filter = "AutoCAD Drawing (*.dwg)|*.dwg",
                    CheckFileExists = true
                })
                {
                    if (dlg.ShowDialog() != DialogResult.OK)
                    {
                        return null;
                    }
                    oldPath = dlg.FileName;
                }
            }

            return CompareWithRev1(doc, oldPath);
        }

        public static CadDiffReport CompareWithRev1(Document currentDoc, string rev1DwgPath)
        {
            var mapping = BlockMappingService.Load();

            // 1. Đọc danh sách Block từ bản vẽ CŨ (Rev 1) bằng side-database (không cần mở tab)
            var rev1Blocks = new List<BlockSnapshot>();
            using (var oldDb = new Database(false, true))
            {
                oldDb.ReadDwgFile(rev1DwgPath, FileShare.ReadWrite, true, "");
                using (var tr = oldDb.TransactionManager.StartTransaction())
                {
                    ReadBlocksFromDb(oldDb, tr, rev1Blocks);
                    tr.Commit();
                }
            }

            // 2. Đọc danh sách Block từ bản vẽ HIỆN TẠI (Rev 2)
            var rev2Blocks = new List<BlockSnapshot>();
            var curDb = currentDoc.Database;
            using (var tr = curDb.TransactionManager.StartTransaction())
            {
                ReadBlocksFromDb(curDb, tr, rev2Blocks);
                tr.Commit();
            }

            const double sameTol = 50.0;      // <= 50mm coi như giữ nguyên vị trí
            const double movedMaxDist = 5000.0; // <= 5m coi là dịch chuyển vị trí

            var report = new CadDiffReport
            {
                Rev1Drawing = Path.GetFileName(rev1DwgPath),
                Rev2Drawing = Path.GetFileName(currentDoc.Name)
            };

            var movedPairs = new List<(Point3d From, Point3d To, string BlockName)>();

            // Ghép cặp 1: Khớp vị trí giữ nguyên (<= 50mm)
            foreach (var b2 in rev2Blocks)
            {
                var match = rev1Blocks.FirstOrDefault(b1 =>
                    !b1.Matched &&
                    string.Equals(b1.BlockName, b2.BlockName, StringComparison.OrdinalIgnoreCase) &&
                    b1.Position.DistanceTo(b2.Position) <= sameTol);
                if (match != null)
                {
                    match.Matched = true;
                    b2.Matched = true;
                    report.UnchangedCount++;
                }
            }

            // Ghép cặp 2: Khớp các Block cùng tên bị dịch chuyển vị trí (50mm < d <= 5000mm)
            foreach (var b2 in rev2Blocks.Where(x => !x.Matched))
            {
                BlockSnapshot nearest = null;
                double bestDist = movedMaxDist;
                foreach (var b1 in rev1Blocks)
                {
                    if (b1.Matched) continue;
                    if (!string.Equals(b1.BlockName, b2.BlockName, StringComparison.OrdinalIgnoreCase)) continue;
                    double d = b1.Position.DistanceTo(b2.Position);
                    if (d <= bestDist)
                    {
                        bestDist = d;
                        nearest = b1;
                    }
                }

                if (nearest != null)
                {
                    nearest.Matched = true;
                    b2.Matched = true;
                    report.MovedCount++;
                    movedPairs.Add((nearest.Position, b2.Position, b2.BlockName));

                    var rule = BlockMappingService.MatchBlock(mapping, b2.BlockName);
                    report.Details.Add(new DiffDetailItem
                    {
                        ChangeType = "DICH_VI_TRI",
                        SystemGroup = rule?.SystemGroup ?? "Khác",
                        DisplayName = rule?.DisplayName ?? b2.BlockName,
                        BlockName = b2.BlockName,
                        X = Math.Round(b2.Position.X, 1),
                        Y = Math.Round(b2.Position.Y, 1),
                        Note = $"Dịch chuyển {Math.Round(bestDist, 0)} đơn vị từ ({Math.Round(nearest.Position.X, 0)}, {Math.Round(nearest.Position.Y, 0)})"
                    });
                }
            }

            var addedBlocks = rev2Blocks.Where(x => !x.Matched).ToList();
            var removedBlocks = rev1Blocks.Where(x => !x.Matched).ToList();
            report.AddedCount = addedBlocks.Count;
            report.RemovedCount = removedBlocks.Count;

            foreach (var b in addedBlocks)
            {
                var rule = BlockMappingService.MatchBlock(mapping, b.BlockName);
                report.Details.Add(new DiffDetailItem
                {
                    ChangeType = "THEM_MOI",
                    SystemGroup = rule?.SystemGroup ?? "Khác",
                    DisplayName = rule?.DisplayName ?? b.BlockName,
                    BlockName = b.BlockName,
                    X = Math.Round(b.Position.X, 1),
                    Y = Math.Round(b.Position.Y, 1),
                    Note = "Thiết bị thêm mới ở Rev 2"
                });
            }

            foreach (var b in removedBlocks)
            {
                var rule = BlockMappingService.MatchBlock(mapping, b.BlockName);
                report.Details.Add(new DiffDetailItem
                {
                    ChangeType = "BI_XOA",
                    SystemGroup = rule?.SystemGroup ?? "Khác",
                    DisplayName = rule?.DisplayName ?? b.BlockName,
                    BlockName = b.BlockName,
                    X = Math.Round(b.Position.X, 1),
                    Y = Math.Round(b.Position.Y, 1),
                    Note = "Thiết bị có ở Rev 1 nhưng đã xóa ở Rev 2"
                });
            }

            // 3. Tô màu đánh dấu trực tiếp lên bản vẽ hiện tại (Xanh = Thêm mới, Đỏ = Bị xóa, Vàng = Dịch vị trí)
            using (var tr = curDb.TransactionManager.StartTransaction())
            {
                ClearDiffInTransaction(curDb, tr);
                CadDispatcher.EnsureLayer(curDb, tr, LayerAdded, 3);    // Xanh lá
                CadDispatcher.EnsureLayer(curDb, tr, LayerRemoved, 1);  // Đỏ
                CadDispatcher.EnsureLayer(curDb, tr, LayerMoved, 2);    // Vàng

                var bt = (BlockTable)tr.GetObject(curDb.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                double r = 350.0;

                foreach (var b in addedBlocks)
                {
                    AddMarker(ms, tr, b.Position, r, LayerAdded, "+MOI");
                }

                foreach (var b in removedBlocks)
                {
                    AddMarker(ms, tr, b.Position, r, LayerRemoved, "-XOA");
                    // Vẽ dấu X đỏ tại vị trí thiết bị đã bị xóa
                    var x1 = new Line(
                        new Point3d(b.Position.X - r * 0.7, b.Position.Y - r * 0.7, 0),
                        new Point3d(b.Position.X + r * 0.7, b.Position.Y + r * 0.7, 0)) { Layer = LayerRemoved };
                    var x2 = new Line(
                        new Point3d(b.Position.X - r * 0.7, b.Position.Y + r * 0.7, 0),
                        new Point3d(b.Position.X + r * 0.7, b.Position.Y - r * 0.7, 0)) { Layer = LayerRemoved };
                    ms.AppendEntity(x1); tr.AddNewlyCreatedDBObject(x1, true);
                    ms.AppendEntity(x2); tr.AddNewlyCreatedDBObject(x2, true);
                }

                foreach (var pair in movedPairs)
                {
                    AddMarker(ms, tr, pair.To, r, LayerMoved, "~DICH");
                    var arrow = new Line(pair.From, pair.To) { Layer = LayerMoved };
                    ms.AppendEntity(arrow);
                    tr.AddNewlyCreatedDBObject(arrow, true);
                }

                tr.Commit();
            }

            currentDoc.Editor.UpdateScreen();

            // 4. Tổng hợp bảng chênh lệch theo từng loại thiết bị & xuất Excel .xlsx
            var allBlockNames = rev1Blocks.Select(b => b.BlockName)
                .Concat(rev2Blocks.Select(b => b.BlockName))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var name in allBlockNames)
            {
                int c1 = rev1Blocks.Count(b => string.Equals(b.BlockName, name, StringComparison.OrdinalIgnoreCase));
                int c2 = rev2Blocks.Count(b => string.Equals(b.BlockName, name, StringComparison.OrdinalIgnoreCase));
                var rule = BlockMappingService.MatchBlock(mapping, name);
                report.SummaryRows.Add(new DiffSummaryRow
                {
                    SystemGroup = rule?.SystemGroup ?? "Khác",
                    DisplayName = rule?.DisplayName ?? name,
                    BlockName = name,
                    Unit = rule?.Unit ?? "Cái",
                    Rev1Count = c1,
                    Rev2Count = c2
                });
            }

            report.SummaryRows = report.SummaryRows
                .OrderByDescending(x => Math.Abs(x.Rev2Count - x.Rev1Count))
                .ThenBy(x => x.SystemGroup)
                .ToList();

            var exportDir = SettingsService.GetExportDirectory();
            var safeName = Path.GetFileNameWithoutExtension(report.Rev2Drawing);
            foreach (var ch in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(ch, '_');
            var xlsxPath = Path.Combine(exportDir, $"DIFF_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            report.ExportedExcelPath = ExcelXlsxWriter.ExportDiffWorkbook(report, mapping, xlsxPath);

            return report;
        }

        public static int ClearDiffHighlights(Document doc)
        {
            int removed;
            var db = doc.Database;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                removed = ClearDiffInTransaction(db, tr);
                tr.Commit();
            }
            doc.Editor.UpdateScreen();
            return removed;
        }

        private static int ClearDiffInTransaction(Database db, Transaction tr)
        {
            int removed = 0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId objId in ms)
            {
                var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                if (string.Equals(ent.Layer, LayerAdded, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ent.Layer, LayerRemoved, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ent.Layer, LayerMoved, StringComparison.OrdinalIgnoreCase))
                {
                    ent.UpgradeOpen();
                    ent.Erase();
                    removed++;
                }
            }
            return removed;
        }

        private static void ReadBlocksFromDb(Database db, Transaction tr, List<BlockSnapshot> list)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                if (br == null) continue;
                var name = CadDispatcher.GetEffectiveBlockName(br, tr);
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith("*")) continue;
                var layer = br.Layer ?? "0";
                if (layer.StartsWith("MEP_AI_", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(new BlockSnapshot { BlockName = name, Layer = layer, Position = br.Position });
            }
        }

        private static void AddMarker(BlockTableRecord ms, Transaction tr, Point3d pos, double r, string layer, string tag)
        {
            var c = new Circle(pos, Vector3d.ZAxis, r) { Layer = layer };
            ms.AppendEntity(c);
            tr.AddNewlyCreatedDBObject(c, true);

            var t = new DBText
            {
                Position = new Point3d(pos.X + r * 1.05, pos.Y, 0),
                Height = r * 0.45,
                TextString = tag,
                Layer = layer
            };
            ms.AppendEntity(t);
            tr.AddNewlyCreatedDBObject(t, true);
        }
    }
}
