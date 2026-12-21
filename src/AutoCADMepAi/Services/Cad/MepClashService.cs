using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class MepClashItem
    {
        public int Index { get; set; }
        public string DeviceA { get; set; }
        public string DeviceB { get; set; }
        public double DistanceMm { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
    }

    public class MepClashReport
    {
        public string DrawingName { get; set; }
        public double ClearanceMm { get; set; }
        public int ScannedDevices { get; set; }
        public List<MepClashItem> Clashes { get; set; } = new List<MepClashItem>();
    }

    /// <summary>
    /// Kiểm tra Xung đột 2D nhanh (MEP Clash Check) trên mặt bằng trần:
    /// phát hiện đèn, đầu phun Sprinkler, miệng gió, đầu báo cháy, camera bị đặt đè lên nhau hoặc quá sát (< 300mm).
    /// </summary>
    public static class MepClashService
    {
        public const string ClashLayer = "MEP_AI_CLASH";

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n[PolaMEP] KIỂM TRA XUNG ĐỘT 2D THIẾT BỊ TRẦN (MEP CLASH)");
            ed.WriteMessage("\n=======================================================\n");

            var distOpt = new PromptDoubleOptions("\nNhập khoảng cách an toàn tối thiểu giữa 2 thiết bị (mm) <300>: ")
            {
                DefaultValue = 300,
                AllowNegative = false,
                AllowZero = false
            };
            var distRes = ed.GetDouble(distOpt);
            if (distRes.Status == PromptStatus.Cancel) return;

            var report = DetectAndMarkClashes(doc, distRes.Value);
            ed.WriteMessage($"\n[PolaMEP] Đã quét {report.ScannedDevices} thiết bị MEP/ELV (ngưỡng an toàn {report.ClearanceMm:0} mm):");
            if (report.Clashes.Count == 0)
            {
                ed.WriteMessage("\n  ✓ TUYỆT VỜI! Không phát hiện xung đột/đè chồng nào trên mặt bằng!\n");
            }
            else
            {
                ed.WriteMessage($"\n  ⚠ Phát hiện {report.Clashes.Count} vị trí xung đột — đã khoanh tròn màu cam trên Layer '{ClashLayer}':");
                foreach (var c in report.Clashes.Take(15))
                {
                    ed.WriteMessage($"\n    #{c.Index}: [{c.DeviceA}] ↔ [{c.DeviceB}] cách nhau {c.DistanceMm:0} mm (< {report.ClearanceMm:0} mm)");
                }
                ed.WriteMessage("\n  • Nhấn Ctrl+Z để xóa nhanh các khoanh cảnh báo.\n");
            }
        }

        public static MepClashReport DetectAndMarkClashes(Document doc, double minClearanceMm = 300.0)
        {
            var report = new MepClashReport
            {
                DrawingName = Path.GetFileName(doc.Name),
                ClearanceMm = minClearanceMm
            };

            var db = doc.Database;
            var cfg = BlockMappingService.Load();

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var devices = new List<(Point3d Pos, string Label)>();

                foreach (ObjectId id in ms)
                {
                    var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    if (br == null) continue;
                    if (IsExcludedLayer(br.Layer, cfg)) continue;

                    var defId = br.DynamicBlockTableRecord.IsValid ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                    var def = tr.GetObject(defId, OpenMode.ForRead) as BlockTableRecord;
                    string rawName = def?.Name ?? "";
                    if (string.IsNullOrWhiteSpace(rawName) || rawName.StartsWith("*")) continue;
                    if (IsExcludedBlock(rawName, cfg)) continue;

                    var rule = BlockMappingService.MatchBlock(cfg, rawName);
                    string label = rule != null && !string.IsNullOrWhiteSpace(rule.DisplayName) ? rule.DisplayName : rawName;
                    devices.Add((br.Position, label));
                }

                report.ScannedDevices = devices.Count;

                // Kiểm tra từng cặp thiết bị (O(n^2) với bộ lọc X nhanh)
                var sorted = devices.OrderBy(d => d.Pos.X).ToList();
                var clashes = new List<(Point3d Mid, string A, string B, double Dist)>();

                for (int i = 0; i < sorted.Count; i++)
                {
                    for (int j = i + 1; j < sorted.Count; j++)
                    {
                        if (sorted[j].Pos.X - sorted[i].Pos.X > minClearanceMm) break;
                        double d = sorted[i].Pos.DistanceTo(sorted[j].Pos);
                        if (d < minClearanceMm)
                        {
                            var mid = new Point3d(
                                (sorted[i].Pos.X + sorted[j].Pos.X) / 2.0,
                                (sorted[i].Pos.Y + sorted[j].Pos.Y) / 2.0, 0);
                            clashes.Add((mid, sorted[i].Label, sorted[j].Label, d));
                        }
                    }
                }

                if (clashes.Count > 0)
                {
                    EnsureLayer(db, tr, ClashLayer, 30); // Orange

                    for (int i = 0; i < clashes.Count; i++)
                    {
                        var c = clashes[i];
                        report.Clashes.Add(new MepClashItem
                        {
                            Index = i + 1,
                            DeviceA = c.A,
                            DeviceB = c.B,
                            DistanceMm = Math.Round(c.Dist, 1),
                            X = Math.Round(c.Mid.X, 1),
                            Y = Math.Round(c.Mid.Y, 1)
                        });

                        var circle = new Circle(c.Mid, Vector3d.ZAxis, Math.Max(280, minClearanceMm))
                        {
                            Layer = ClashLayer
                        };
                        var txt = new DBText
                        {
                            Position = new Point3d(c.Mid.X + Math.Max(300, minClearanceMm), c.Mid.Y, 0),
                            Height = 160,
                            TextString = $"CLASH #{i + 1}: {c.Dist:0}mm < {minClearanceMm:0}mm",
                            Layer = ClashLayer
                        };
                        ms.AppendEntity(circle);
                        tr.AddNewlyCreatedDBObject(circle, true);
                        ms.AppendEntity(txt);
                        tr.AddNewlyCreatedDBObject(txt, true);
                    }
                }

                tr.Commit();
            }

            return report;
        }

        private static readonly string[] ExcludedLayerKeys =
            { "DEFPOINTS", "ARCH", "KT-", "A-WALL", "A-DOOR", "A-FURN", "DIM", "TEXT", "TITLE", "KHUNG", "GRID", "AXIS", "TRUC", "HATCH" };

        private static readonly string[] ExcludedBlockKeys =
            { "KHUNG", "TITLE", "BORDER", "FRAME", "A0", "A1", "A2", "A3", "DOOR", "WINDOW", "CUA", "CHAIR", "TABLE", "TREE", "ARROW", "NORTH", "AXIS" };

        private static bool IsExcludedLayer(string layer, CompanyBoqConfig cfg)
        {
            if (string.IsNullOrWhiteSpace(layer)) return false;
            return ExcludedLayerKeys.Any(k => layer.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool IsExcludedBlock(string blk, CompanyBoqConfig cfg)
        {
            if (string.IsNullOrWhiteSpace(blk)) return false;
            return ExcludedBlockKeys.Any(k => blk.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void EnsureLayer(Database db, Transaction tr, string layerName, short colorIndex)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return;
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord
            {
                Name = layerName,
                Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex)
            };
            lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
        }
    }
}
