using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class CableTrayCalcResult
    {
        public double TotalCableAreaMm2 { get; set; }
        public double MaxFillPercent { get; set; }
        public int TrayWidthMm { get; set; }
        public int TrayHeightMm { get; set; }
        public double ActualFillPercent { get; set; }
        public string SizeLabel => $"CT {TrayWidthMm}x{TrayHeightMm}";
    }

    /// <summary>
    /// Tính tiết diện Máng cáp / Thang cáp (TCVN 9207 / IEC — hệ số lấp đầy ≤ 40%)
    /// và vẽ máng cáp 2 nét + ghi chú kích thước trực tiếp trên AutoCAD.
    /// </summary>
    public static class CableTrayService
    {
        public const string TrayLayer = "MEP-ELEC-TRAY";
        public const string TrayTextLayer = "MEP-ELEC-TEXT";

        private static readonly int[] StandardWidths = { 50, 100, 150, 200, 250, 300, 400, 500, 600, 800, 1000 };

        public static CableTrayCalcResult Calculate(double totalCableAreaMm2, double maxFillPercent, int trayHeightMm)
        {
            double fillLimit = Math.Max(10.0, Math.Min(80.0, maxFillPercent));
            int h = Math.Max(50, trayHeightMm);
            double requiredTrayArea = totalCableAreaMm2 / (fillLimit / 100.0);
            double requiredW = requiredTrayArea / h;

            int chosenW = StandardWidths[StandardWidths.Length - 1];
            foreach (var w in StandardWidths)
            {
                if (w >= requiredW - 1.0)
                {
                    chosenW = w;
                    break;
                }
            }

            double trayArea = chosenW * h;
            double actualFill = trayArea > 0 ? (totalCableAreaMm2 / trayArea) * 100.0 : 0;

            return new CableTrayCalcResult
            {
                TotalCableAreaMm2 = Math.Round(totalCableAreaMm2, 1),
                MaxFillPercent = fillLimit,
                TrayWidthMm = chosenW,
                TrayHeightMm = h,
                ActualFillPercent = Math.Round(actualFill, 1)
            };
        }

        public static void DrawDoubleLineTrayInteractive(Document doc, CableTrayCalcResult calc)
        {
            if (doc == null || calc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage($"\n[PolaMEP] Vẽ máng cáp {calc.SizeLabel} (Fill {calc.ActualFillPercent:0.0}% ≤ {calc.MaxFillPercent:0}%).");

            var pts = new List<Point3d>();
            var pFirst = ed.GetPoint("\nChọn điểm bắt đầu tuyến máng cáp: ");
            if (pFirst.Status != PromptStatus.OK) return;
            pts.Add(pFirst.Value);

            while (true)
            {
                var pNextOpt = new PromptPointOptions("\nChọn điểm tiếp theo (Enter để kết thúc): ")
                {
                    UseBasePoint = true,
                    BasePoint = pts[pts.Count - 1],
                    AllowNone = true
                };
                var pNext = ed.GetPoint(pNextOpt);
                if (pNext.Status == PromptStatus.OK && pNext.Value.DistanceTo(pts[pts.Count - 1]) > 1.0)
                    pts.Add(pNext.Value);
                else
                    break;
            }

            if (pts.Count < 2) return;

            double halfW = calc.TrayWidthMm / 2.0;
            string label = $"{calc.SizeLabel} (Fill {calc.ActualFillPercent:0.0}%)";

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                EnsureLayer(db, tr, TrayLayer, 30);    // Orange
                EnsureLayer(db, tr, TrayTextLayer, 2); // Yellow

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                double totalLenM = 0;

                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var p1 = pts[i];
                    var p2 = pts[i + 1];
                    var dir = p2 - p1;
                    double len = dir.Length;
                    if (len < 1.0) continue;
                    totalLenM += len / 1000.0;

                    var unit = dir / len;
                    var normal = new Vector3d(-unit.Y, unit.X, 0);

                    // Hai cạnh máng cáp + thanh ngang thang cáp mỗi 300mm
                    var l1 = new Line(p1 + normal * halfW, p2 + normal * halfW) { Layer = TrayLayer };
                    var l2 = new Line(p1 - normal * halfW, p2 - normal * halfW) { Layer = TrayLayer };
                    var cap1 = new Line(p1 + normal * halfW, p1 - normal * halfW) { Layer = TrayLayer };
                    var cap2 = new Line(p2 + normal * halfW, p2 - normal * halfW) { Layer = TrayLayer };

                    foreach (Entity e in new Entity[] { l1, l2, cap1, cap2 })
                    {
                        ms.AppendEntity(e);
                        tr.AddNewlyCreatedDBObject(e, true);
                    }

                    // Vẽ các nấc thang cáp (rungs) mỗi 300mm
                    double step = 300.0;
                    for (double d = step; d < len - step * 0.5; d += step)
                    {
                        var rp = p1 + unit * d;
                        var rung = new Line(rp + normal * halfW, rp - normal * halfW) { Layer = TrayLayer };
                        ms.AppendEntity(rung);
                        tr.AddNewlyCreatedDBObject(rung, true);
                    }

                    // Nhãn kích thước máng cáp
                    var mid = new Point3d((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0, 0);
                    double angle = Math.Atan2(dir.Y, dir.X);
                    if (angle > Math.PI / 2.0 || angle < -Math.PI / 2.0) angle += Math.PI;
                    double textH = Math.Max(110, Math.Min(220, calc.TrayWidthMm * 0.55));
                    var textPos = mid + normal * (halfW + textH * 0.9);

                    var txt = new DBText
                    {
                        Position = textPos,
                        HorizontalMode = TextHorizontalMode.TextCenter,
                        VerticalMode = TextVerticalMode.TextVerticalMid,
                        AlignmentPoint = textPos,
                        Height = textH,
                        Rotation = angle,
                        TextString = label,
                        Layer = TrayTextLayer
                    };
                    txt.AdjustAlignment(db);
                    ms.AppendEntity(txt);
                    tr.AddNewlyCreatedDBObject(txt, true);
                }

                tr.Commit();
                ed.WriteMessage($"\n[PolaMEP] Đã vẽ máng cáp {calc.SizeLabel}, tổng chiều dài {totalLenM:0.00} m. Nhấn Ctrl+Z để hoàn tác.\n");
            }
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
