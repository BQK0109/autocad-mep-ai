using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class OpeningItem
    {
        public string Code { get; set; }
        public string SystemType { get; set; }
        public string SizeText { get; set; }
        public string ElevationBop { get; set; }
        public string MepLayer { get; set; }
        public string WallLayer { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
    }

    public class SleeveOpeningReport
    {
        public string DrawingName { get; set; }
        public List<OpeningItem> Openings { get; set; } = new List<OpeningItem>();
        public string ExportedExcelPath { get; set; }
    }

    /// <summary>
    /// Tự động phát hiện vị trí ống gió HVAC, ống PCCC, máng cáp cắt qua tường/dầm kiến trúc →
    /// đặt ký hiệu lỗ mở xuyên tường (SL-01: 500x300, BOP=+2.6m) & xuất Bảng thống kê Lỗ mở (Excel .xlsx).
    /// </summary>
    public static class SleeveOpeningService
    {
        public const string OpeningLayer = "MEP_AI_OPENINGS";

        private static readonly string[] MepRouteKeys =
            { "HVAC", "DUCT", "PCCC", "FIRE", "PIPE", "TRAY", "CABLE", "PLUMB", "MEP-", "ELV-" };

        private static readonly string[] WallBeamKeys =
            { "WALL", "TUONG", "ARCH", "A-WALL", "KT-", "BEAM", "DAM", "STR", "S-BEAM", "KC-" };

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n[PolaMEP] TỰ TẠO BẢN VẼ ĐỤC LỖ MỞ XUYÊN TƯỜNG (AUTO SLEEVE)");
            ed.WriteMessage("\n=======================================================\n");

            var sizeOpt = new PromptStringOptions("\nNhập kích thước lỗ mở mặc định (VD: 500x300 hoặc D150) <400x250>: ")
            {
                AllowSpaces = false
            };
            var sizeRes = ed.GetString(sizeOpt);
            if (sizeRes.Status == PromptStatus.Cancel) return;
            string defaultSize = string.IsNullOrWhiteSpace(sizeRes.StringResult) ? "400x250" : sizeRes.StringResult.Trim();

            var bopOpt = new PromptStringOptions("\nNhập cao độ đáy lỗ mở BOP mặc định (VD: +2.6m) <+2.6m>: ")
            {
                AllowSpaces = false
            };
            var bopRes = ed.GetString(bopOpt);
            if (bopRes.Status == PromptStatus.Cancel) return;
            string defaultBop = string.IsNullOrWhiteSpace(bopRes.StringResult) ? "+2.6m" : bopRes.StringResult.Trim();

            var report = DetectAndMarkOpenings(doc, defaultSize, defaultBop);
            ed.WriteMessage($"\n[PolaMEP] Đã phát hiện & đánh dấu {report.Openings.Count} vị trí đục lỗ mở xuyên tường trên Layer '{OpeningLayer}'.");
            if (!string.IsNullOrEmpty(report.ExportedExcelPath))
            {
                ed.WriteMessage($"\n  • Bảng thống kê Lỗ mở (Excel): {report.ExportedExcelPath}\n");
                try { Process.Start(new ProcessStartInfo { FileName = report.ExportedExcelPath, UseShellExecute = true }); } catch { }
            }
            else
            {
                ed.WriteMessage("\n  • Không tìm thấy giao cắt giữa tuyến MEP (HVAC/PCCC/TRAY/PIPE) và nét tường/dầm (WALL/TUONG/ARCH/BEAM).\n");
            }
        }

        public static SleeveOpeningReport DetectAndMarkOpenings(Document doc, string defaultSize = "400x250", string defaultBop = "+2.6m")
        {
            var report = new SleeveOpeningReport
            {
                DrawingName = Path.GetFileName(doc.Name)
            };

            var db = doc.Database;
            var rawIntersections = new List<(Point3d Pt, string MepLayer, string WallLayer)>();

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var mepCurves = new List<(Curve Ent, string Layer)>();
                var wallCurves = new List<(Curve Ent, string Layer)>();

                foreach (ObjectId id in ms)
                {
                    var curve = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (curve == null || curve is Circle) continue;
                    string lay = (curve.Layer ?? "").ToUpperInvariant();
                    if (lay == OpeningLayer) continue;

                    if (MepRouteKeys.Any(k => lay.Contains(k)))
                        mepCurves.Add((curve, curve.Layer));
                    else if (WallBeamKeys.Any(k => lay.Contains(k)))
                        wallCurves.Add((curve, curve.Layer));
                }

                // Tìm giao điểm giữa tuyến MEP và nét tường/dầm (gom cụm giao điểm gần nhau < 400mm thành 1 lỗ mở)
                foreach (var m in mepCurves)
                {
                    Extents3d mExt;
                    try { mExt = m.Ent.GeometricExtents; } catch { continue; }

                    foreach (var w in wallCurves)
                    {
                        Extents3d wExt;
                        try { wExt = w.Ent.GeometricExtents; } catch { continue; }

                        if (mExt.MaxPoint.X < wExt.MinPoint.X - 10 || mExt.MinPoint.X > wExt.MaxPoint.X + 10 ||
                            mExt.MaxPoint.Y < wExt.MinPoint.Y - 10 || mExt.MinPoint.Y > wExt.MaxPoint.Y + 10)
                            continue;

                        var pts = new Point3dCollection();
                        try
                        {
                            m.Ent.IntersectWith(w.Ent, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                        }
                        catch { continue; }

                        foreach (Point3d p in pts)
                        {
                            bool duplicate = rawIntersections.Any(existing => existing.Pt.DistanceTo(p) < 400.0);
                            if (!duplicate)
                            {
                                rawIntersections.Add((p, m.Layer, w.Layer));
                            }
                        }
                    }
                }

                if (rawIntersections.Count > 0)
                {
                    EnsureLayer(db, tr, OpeningLayer, 6); // Magenta

                    var ordered = rawIntersections
                        .OrderByDescending(i => Math.Round(i.Pt.Y / 1000.0))
                        .ThenBy(i => i.Pt.X)
                        .ToList();

                    for (int i = 0; i < ordered.Count; i++)
                    {
                        var item = ordered[i];
                        string code = $"SL-{(i + 1):00}";
                        string sysType = InferSystemFromLayer(item.MepLayer);
                        string sizeTxt = InferSizeFromLayer(item.MepLayer, defaultSize);

                        report.Openings.Add(new OpeningItem
                        {
                            Code = code,
                            SystemType = sysType,
                            SizeText = sizeTxt,
                            ElevationBop = defaultBop,
                            MepLayer = item.MepLayer,
                            WallLayer = item.WallLayer,
                            X = Math.Round(item.Pt.X, 1),
                            Y = Math.Round(item.Pt.Y, 1)
                        });

                        // Vẽ ký hiệu lỗ mở: hình vuông 300x300 + gạch chéo X + ghi chú SL-01: 400x250, BOP=+2.6m
                        double hs = 150.0;
                        var p = item.Pt;
                        var box = new Polyline(4);
                        box.AddVertexAt(0, new Point2d(p.X - hs, p.Y - hs), 0, 0, 0);
                        box.AddVertexAt(1, new Point2d(p.X + hs, p.Y - hs), 0, 0, 0);
                        box.AddVertexAt(2, new Point2d(p.X + hs, p.Y + hs), 0, 0, 0);
                        box.AddVertexAt(3, new Point2d(p.X - hs, p.Y + hs), 0, 0, 0);
                        box.Closed = true;
                        box.Layer = OpeningLayer;

                        var x1 = new Line(new Point3d(p.X - hs, p.Y - hs, 0), new Point3d(p.X + hs, p.Y + hs, 0)) { Layer = OpeningLayer };
                        var x2 = new Line(new Point3d(p.X - hs, p.Y + hs, 0), new Point3d(p.X + hs, p.Y - hs, 0)) { Layer = OpeningLayer };

                        var lbl = new DBText
                        {
                            Position = new Point3d(p.X + hs + 100, p.Y + hs, 0),
                            Height = 160,
                            TextString = $"{code}: {sizeTxt}, BOP={defaultBop}",
                            Layer = OpeningLayer
                        };

                        foreach (Entity e in new Entity[] { box, x1, x2, lbl })
                        {
                            ms.AppendEntity(e);
                            tr.AddNewlyCreatedDBObject(e, true);
                        }
                    }
                }

                tr.Commit();
            }

            if (report.Openings.Count > 0)
            {
                string outDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                if (!string.IsNullOrEmpty(doc.Name) && File.Exists(doc.Name))
                    outDir = Path.GetDirectoryName(doc.Name) ?? outDir;

                string excelPath = Path.Combine(outDir, $"OPENING_SCHEDULE_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
                ExcelXlsxWriter.ExportOpeningScheduleWorkbook(report, BlockMappingService.Load(), excelPath);
                report.ExportedExcelPath = excelPath;
            }

            return report;
        }

        private static string InferSystemFromLayer(string layer)
        {
            string u = (layer ?? "").ToUpperInvariant();
            if (u.Contains("HVAC") || u.Contains("DUCT")) return "HVAC (Ống gió)";
            if (u.Contains("PCCC") || u.Contains("FIRE")) return "PCCC (Chữa cháy)";
            if (u.Contains("TRAY") || u.Contains("CABLE") || u.Contains("ELEC")) return "Điện / Máng cáp";
            if (u.Contains("ELV")) return "ELV (Điện nhẹ)";
            if (u.Contains("PIPE") || u.Contains("PLUMB")) return "Cấp thoát nước";
            return "MEP";
        }

        private static string InferSizeFromLayer(string layer, string fallback)
        {
            string u = (layer ?? "").ToUpperInvariant();
            if (u.Contains("PCCC") || u.Contains("FIRE")) return "Ø150";
            if (u.Contains("PIPE") || u.Contains("PLUMB")) return "Ø150";
            return fallback;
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
