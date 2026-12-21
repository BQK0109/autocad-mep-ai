using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class FireAuditRuleResult
    {
        public string Category { get; set; }
        public string StandardRef { get; set; }
        public int DeviceCount { get; set; }
        public double MaxAllowedSpacingM { get; set; }
        public double MaxFoundSpacingM { get; set; }
        public int Violations { get; set; }
        public string Status => DeviceCount == 0 ? "KHÔNG CÓ" : (Violations == 0 ? "ĐẠT" : "KHÔNG ĐẠT");
    }

    public class FireSafetyAuditReport
    {
        public string DrawingName { get; set; }
        public List<FireAuditRuleResult> Rules { get; set; } = new List<FireAuditRuleResult>();
        public string ExportedExcelPath { get; set; }
    }

    /// <summary>
    /// Tự động kiểm tra Hồ sơ Thẩm duyệt PCCC theo QCVN 06, TCVN 5738 (Báo cháy), TCVN 7336 (Sprinkler), TCVN 2622 (Họng nước):
    /// kiểm tra khoảng cách tối đa giữa các đầu báo cháy, đầu phun Sprinkler, nút nhấn khẩn cấp (≤ 45m), họng nước chữa cháy (≤ 60m).
    /// </summary>
    public static class FireSafetyAuditService
    {
        public const string AuditLayer = "MEP_AI_FIRE_AUDIT";

        public static FireSafetyAuditReport RunAudit(Document doc)
        {
            var report = new FireSafetyAuditReport
            {
                DrawingName = Path.GetFileName(doc.Name)
            };

            var db = doc.Database;
            var settings = SettingsService.Load();
            double toMeters = settings.DrawingUnitToMeters > 0 ? settings.DrawingUnitToMeters : 0.001;

            var detectors = new List<Point3d>();
            var sprinklers = new List<Point3d>();
            var callPoints = new List<Point3d>();
            var hydrants = new List<Point3d>();

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                foreach (ObjectId id in ms)
                {
                    var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    if (br == null) continue;
                    var defId = br.DynamicBlockTableRecord.IsValid ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                    var def = tr.GetObject(defId, OpenMode.ForRead) as BlockTableRecord;
                    string name = ((def?.Name ?? "") + " " + (br.Layer ?? "")).ToUpperInvariant();

                    if (name.Contains("SMOKE") || name.Contains("HEAT") || name.Contains("BAO_CHAY") || name.Contains("DAU_BAO") || name.StartsWith("SD"))
                        detectors.Add(br.Position);
                    else if (name.Contains("SPRINKLER") || name.Contains("SPK"))
                        sprinklers.Add(br.Position);
                    else if (name.Contains("MCP") || name.Contains("NUT_NHAN") || name.Contains("BREAK_GLASS") || name.Contains("MANUAL_CALL"))
                        callPoints.Add(br.Position);
                    else if (name.Contains("HYDRANT") || name.Contains("HONG_NUOC") || name.Contains("FHC") || name.Contains("VACH_TUONG"))
                        hydrants.Add(br.Position);
                }

                var violationPoints = new List<(Point3d Pt, string Note)>();

                report.Rules.Add(EvaluateGroup("Đầu báo cháy (Khói / Nhiệt)", "TCVN 5738:2021 (≤ 9.0m)", detectors, 9.0, toMeters, violationPoints));
                report.Rules.Add(EvaluateGroup("Đầu phun Sprinkler chữa cháy", "TCVN 7336:2021 (≤ 4.0m)", sprinklers, 4.0, toMeters, violationPoints));
                report.Rules.Add(EvaluateGroup("Nút nhấn báo cháy khẩn cấp (MCP)", "TCVN 5738:2021 (≤ 45.0m)", callPoints, 45.0, toMeters, violationPoints));
                report.Rules.Add(EvaluateGroup("Họng nước chữa cháy vách tường", "TCVN 2622 / QCVN 06 (≤ 60.0m)", hydrants, 60.0, toMeters, violationPoints));

                if (violationPoints.Count > 0)
                {
                    EnsureLayer(db, tr, AuditLayer, 1); // Red
                    foreach (var vp in violationPoints)
                    {
                        var circle = new Circle(vp.Pt, Vector3d.ZAxis, 500) { Layer = AuditLayer };
                        var txt = new DBText
                        {
                            Position = new Point3d(vp.Pt.X + 550, vp.Pt.Y, 0),
                            Height = 180,
                            TextString = vp.Note,
                            Layer = AuditLayer
                        };
                        ms.AppendEntity(circle);
                        tr.AddNewlyCreatedDBObject(circle, true);
                        ms.AppendEntity(txt);
                        tr.AddNewlyCreatedDBObject(txt, true);
                    }
                }

                tr.Commit();
            }

            string outDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!string.IsNullOrEmpty(doc.Name) && File.Exists(doc.Name))
                outDir = Path.GetDirectoryName(doc.Name) ?? outDir;

            string excelPath = Path.Combine(outDir, $"FIRE_SAFETY_AUDIT_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            ExcelXlsxWriter.ExportFireAuditWorkbook(report, BlockMappingService.Load(), excelPath);
            report.ExportedExcelPath = excelPath;

            var ed = doc.Editor;
            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n[PolaMEP] KẾT QUẢ THẨM DUYỆT PCCC (QCVN 06 / TCVN 5738 & 7336)");
            ed.WriteMessage("\n=======================================================");
            foreach (var r in report.Rules)
            {
                ed.WriteMessage($"\n  • {r.Category}: {r.DeviceCount} thiết bị | Max thực tế: {r.MaxFoundSpacingM:0.0}m / Chuẩn ≤ {r.MaxAllowedSpacingM:0.0}m → [{r.Status}]");
            }
            ed.WriteMessage($"\n  • Báo cáo Excel chi tiết: {excelPath}\n");

            try { Process.Start(new ProcessStartInfo { FileName = excelPath, UseShellExecute = true }); } catch { }
            return report;
        }

        private static FireAuditRuleResult EvaluateGroup(
            string category,
            string stdRef,
            List<Point3d> pts,
            double maxAllowedM,
            double toMeters,
            List<(Point3d Pt, string Note)> violationPoints)
        {
            var res = new FireAuditRuleResult
            {
                Category = category,
                StandardRef = stdRef,
                DeviceCount = pts.Count,
                MaxAllowedSpacingM = maxAllowedM
            };

            if (pts.Count < 2) return res;

            double worstNearestM = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                double nearestM = double.MaxValue;
                for (int j = 0; j < pts.Count; j++)
                {
                    if (i == j) continue;
                    double dM = pts[i].DistanceTo(pts[j]) * toMeters;
                    if (dM < nearestM) nearestM = dM;
                }

                if (nearestM > worstNearestM) worstNearestM = nearestM;
                if (nearestM > maxAllowedM + 0.05)
                {
                    res.Violations++;
                    violationPoints.Add((pts[i], $"PCCC FAIL: {nearestM:0.1}m > {maxAllowedM:0.0}m"));
                }
            }

            res.MaxFoundSpacingM = Math.Round(worstNearestM, 2);
            return res;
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
